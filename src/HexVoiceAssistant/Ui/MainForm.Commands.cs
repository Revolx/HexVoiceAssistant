using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal sealed partial class MainForm
{
    private readonly ModernButton _addCommandButton = new() { Text = "Add command", Kind = ButtonKind.Primary, Size = new Size(164, 38), Margin = new Padding(0, 0, 8, 0), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _restoreCommandsButton = new() { Text = "Restore defaults", Kind = ButtonKind.Secondary, Size = new Size(160, 38), Margin = new Padding(0, 0, 8, 0), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    // Inline, auto-sizing rows inside the Your commands card: the page's ModernScrollPage scrollbar scrolls them.
    private TableLayoutPanel _commandList = null!;
    private readonly List<CommandRowPanel> _commandRowPanels = new();
    private Label _commandEmpty = null!;
    private Label _commandsStatus = null!;
    // 0.40 free-tier cap note: "N of 20 applications used..." (FreeTierPolicy.FreeApplicationLimit) plus a See Pro link, shown only on the free tier.
    private TableLayoutPanel _commandsLimitRow = null!;
    private Label _commandsLimitNote = null!;
    private ModernSearchBox _commandFilterBox = null!;
    private ToolTip? _commandToolTip;
    private bool _commandsLoadFailed;
    // In-memory cache of the last loaded command file. Search only filters this cache; the disk is read again
    // only when RefreshCommandsList runs after a data change (add/edit/remove/restore/recover/external change).
    private IReadOnlyList<CommandMapping> _commandMappings = Array.Empty<CommandMapping>();
    // 0.44: entries saved in the file vs. entries this tier may use. Free sees/uses only the first 20 configured
    // applications; the rest stay untouched in the file and show up when Pro is unlocked.
    private int _commandsConfiguredCount;
    private bool _commandsListIsPro;
    // One shared icon cache for the Commands rows: the installed-app index is scanned once and each bitmap is loaded
    // once, then reused across row rebuilds. It is disposed with the form.
    private AppIconCache? _commandIconCache;

    private void BuildCommandsPage()
    {
        var page = CreatePage("Commands");
        _commandIconCache = new AppIconCache();
        Disposed += (_, _) =>
        {
            _commandIconCache?.Dispose();
            _commandIconCache = null;
        };

        var mappings = new CardPanel { Height = 646, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        var mappingsLayout = NewCardLayout(mappings);
        AddCardTitle(mappingsLayout, "Your commands", "Add phrases and choose what they open. Changes are validated in the app and reloaded before your next spoken command.");

        var tip = MakeLabel("Tip: \"open <app>\" already works for Start Menu apps such as Brave without a command. Add commands for custom phrases, folders, URLs, or to close an app as well.", 8.75F, FontStyle.Regular, "muted");
        tip.AutoSize = false;
        tip.Dock = DockStyle.Fill;
        tip.Height = 34;
        tip.Margin = new Padding(0, 0, 0, 4);
        AddAutoRow(mappingsLayout, tip);

        _commandFilterBox = new ModernSearchBox
        {
            PlaceholderText = "Search commands by phrase, target, alias, or close process",
            AccessibleName = "Search commands",
            Height = 46,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 8),
        };
        _commandFilterBox.ApplyTheme(_palette, _palette.CardBackground);
        // Typing only filters the cached rows (visibility + counts + page relayout) — no rebuild, no disk read.
        _commandFilterBox.TextChanged += (_, _) => ApplyCommandFilter();
        _commandFilterBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape && _commandFilterBox.Text.Length > 0)
            {
                _commandFilterBox.Text = string.Empty;
                e.SuppressKeyPress = true;
            }
        };
        AddAutoRow(mappingsLayout, _commandFilterBox);

        _commandsStatus = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, "muted");
        _commandsStatus.AutoSize = false;
        _commandsStatus.Dock = DockStyle.Fill;
        _commandsStatus.Height = 42;
        _commandsStatus.Margin = new Padding(0, 0, 0, 4);
        AddAutoRow(mappingsLayout, _commandsStatus);

        _commandsLimitRow = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, 6), Padding = new Padding(0), Visible = false };
        _commandsLimitRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _commandsLimitRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _commandsLimitRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _commandsLimitNote = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, "muted");
        _commandsLimitNote.AutoSize = true;
        _commandsLimitNote.MaximumSize = new Size(560, 0);
        _commandsLimitNote.Margin = new Padding(0, 4, 12, 0);
        _commandsLimitRow.Controls.Add(_commandsLimitNote, 0, 0);
        var commandsSeePro = new ModernButton { Text = "See Pro", Kind = ButtonKind.Link, Size = new Size(90, 28), Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point), Margin = new Padding(0) };
        commandsSeePro.AccessibleName = "See Pro";
        commandsSeePro.AccessibleDescription = "Open the Pro page to unlock unlimited applications.";
        commandsSeePro.Click += (_, _) => ShowPage("Pro");
        _commandsLimitRow.Controls.Add(commandsSeePro, 1, 0);
        AddAutoRow(mappingsLayout, _commandsLimitRow);

        // Every (filtered) command lives directly in the card: no fixed-height viewport and no nested scrollbar.
        // AutoSize rows make the card grow with the command set; the page scrollbar handles the overflow.
        _commandList = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 0,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 2),
            Padding = new Padding(0),
            BackColor = _palette.CardBackground,
            AccessibleName = "Command list",
        };
        _commandList.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddAutoRow(mappingsLayout, _commandList);

        _commandEmpty = MakeLabel(string.Empty, 9F, FontStyle.Regular, "muted");
        _commandEmpty.AutoSize = false;
        _commandEmpty.Dock = DockStyle.Fill;
        _commandEmpty.Height = 52;
        _commandEmpty.TextAlign = ContentAlignment.MiddleLeft;
        _commandEmpty.Margin = new Padding(4, 4, 4, 8);
        _commandEmpty.Visible = false;
        AddAutoRow(mappingsLayout, _commandEmpty);

        _addCommandButton.AccessibleName = "Add command";
        _addCommandButton.Click += (_, _) => OpenCommandEditor(null);
        _restoreCommandsButton.AccessibleName = "Restore defaults";
        _restoreCommandsButton.Click += (_, _) => RestoreDefaultCommands();
        AddAutoRow(mappingsLayout, MakeButtonRow(_addCommandButton, _restoreCommandsButton));

        var pathNote = MakeLabel("Your commands are saved for this Windows user. The app writes and validates them for you, so there is nothing to edit by hand.", 8.25F, FontStyle.Regular, "muted");
        pathNote.AutoSize = false;
        pathNote.Dock = DockStyle.Fill;
        pathNote.Height = 40;
        pathNote.Margin = new Padding(0, 4, 0, 0);
        pathNote.AutoEllipsis = true;
        AddAutoRow(mappingsLayout, pathNote);
        page.Controls.Add(mappings);

        var builtins = new CardPanel { Height = 274, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        var builtinsLayout = NewCardLayout(builtins);
        AddCardTitle(builtinsLayout, "Built-in commands", "These phrases work without configuration.");
        var grid = new TableLayoutPanel { ColumnCount = 2, RowCount = 5, Height = 152, Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0) };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        for (var row = 0; row < 5; row++) grid.RowStyles.Add(new RowStyle(SizeType.Percent, 20));
        var phrases = new[]
        {
            "•  Show desktop",
            "•  Minimize all windows",
            "•  Restore all windows",
            "•  Minimize this window",
            "•  Lock my computer",
            "•  Open Downloads",
            "•  Open File Explorer",
            "•  Open Task Manager",
            "•  Open Settings",
            "•  Close an app (asks first)",
        };
        for (var i = 0; i < phrases.Length; i++)
        {
            var item = MakeLabel(phrases[i], 9.25F, FontStyle.Regular);
            item.Margin = new Padding(0);
            grid.Controls.Add(item, i % 2, i / 2);
        }
        AddAutoRow(builtinsLayout, grid);
        page.Controls.Add(builtins);

        // Read-only reference card for the built-in media, volume, power and app phrases. It is not a list of editable
        // mappings and is never touched by the Your commands search filter.
        page.Controls.Add(ControlsReferenceCard.Build(_palette));

        RefreshCommandsList();
    }

    /// <summary>
    /// Data path: re-reads applications.json, rebuilds the inline rows once, then applies the current search.
    /// Only add/edit/remove/restore, corrupt-file recovery and an external file change call this; search text
    /// changes go through <see cref="ApplyCommandFilter"/> alone.
    /// </summary>
    private void RefreshCommandsList(string? status = null, string? tag = "muted")
    {
        if (IsDisposed || _commandList is null || _commandsStatus is null) return;
        IReadOnlyList<CommandMapping> allMappings;
        try
        {
            allMappings = CommandMappings.List();
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            AppLog.Error("COMMANDS_LOAD_FAILED: " + ex.Message);
            ShowCommandsUnavailable("Could not read your commands: " + ex.Message + " Use Restore defaults to recover.");
            return;
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            // 0.55: an unexpected load failure is contained too - the Commands page shows the recoverable error state
            // instead of throwing out of ShowPage and aborting the page switch.
            AppLog.Error("COMMANDS_REFRESH_FAILED: " + UiResilience.Describe(ex));
            ShowCommandsUnavailable("Could not refresh your commands. Use Restore defaults to recover.");
            return;
        }

        try
        {
            _commandsLoadFailed = false;
            _addCommandButton.Enabled = !_maintenanceBusy && !_shutdownStarted;
            _restoreCommandsButton.Enabled = !_maintenanceBusy && !_shutdownStarted;
            var isPro = ProEntitlement.IsPro;
            _commandsConfiguredCount = allMappings.Count;
            _commandsListIsPro = isPro;
            // 0.44 runtime cap: on free the Commands page lists/counts only the first 20 configured applications.
            _commandMappings = FreeTierPolicy.EffectiveApplications(allMappings, isPro);
            RefreshCommandsLimitUi();
            RebuildCommandRows();
            ApplyCommandFilter(status, tag ?? "muted");
            // Keep the external-change stamp in step with what is on screen so returning to the page does not
            // trigger a redundant re-read/rebuild; a later hand edit still changes the stamp and reloads.
            _commandsSourceStamp = ReadCommandsSourceStamp();
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            // 0.55: a transient failure while building/filtering rows must not escape into ShowPage: log it and leave
            // the Commands page in its recoverable error state (rows that were built stay usable).
            AppLog.Error("COMMANDS_REFRESH_FAILED: " + UiResilience.Describe(ex));
            try
            {
                _commandsLoadFailed = true;
                SetCommandsStatus("Could not refresh your commands. Use Restore defaults to recover.", "danger");
                _commandsSourceStamp = ReadCommandsSourceStamp();
            }
            catch (Exception statusEx) when (UiResilience.IsNonFatal(statusEx))
            {
                AppLog.Warn("COMMANDS_REFRESH_ERROR_UI_FAILED: " + UiResilience.Describe(statusEx));
            }
        }
    }

    /// <summary>
    /// 0.55: best-effort recoverable "commands unavailable" state for the Commands page (unreadable or unexpectedly
    /// failing command data). Each step is individually guarded so a secondary failure cannot escape into ShowPage;
    /// the known-good navigation path stays usable (Restore defaults / other pages).
    /// </summary>
    private void ShowCommandsUnavailable(string message)
    {
        try
        {
            _commandsLoadFailed = true;
            _commandMappings = Array.Empty<CommandMapping>();
            try { _addCommandButton.Enabled = false; }
            catch (Exception ex) when (UiResilience.IsNonFatal(ex)) { AppLog.Warn("COMMANDS_UNAVAILABLE_UI_FAILED: " + UiResilience.Describe(ex)); }
            try { _restoreCommandsButton.Enabled = !_maintenanceBusy && !_shutdownStarted; }
            catch (Exception ex) when (UiResilience.IsNonFatal(ex)) { AppLog.Warn("COMMANDS_UNAVAILABLE_UI_FAILED: " + UiResilience.Describe(ex)); }
            try { RefreshCommandsLimitUi(); }
            catch (Exception ex) when (UiResilience.IsNonFatal(ex)) { AppLog.Warn("COMMANDS_UNAVAILABLE_UI_FAILED: " + UiResilience.Describe(ex)); }
            try { RebuildCommandRows(); }
            catch (Exception ex) when (UiResilience.IsNonFatal(ex)) { AppLog.Warn("COMMANDS_UNAVAILABLE_UI_FAILED: " + UiResilience.Describe(ex)); }
            try { if (_commandEmpty is not null) _commandEmpty.Visible = false; }
            catch (Exception ex) when (UiResilience.IsNonFatal(ex)) { AppLog.Warn("COMMANDS_UNAVAILABLE_UI_FAILED: " + UiResilience.Describe(ex)); }
            try { SetCommandsStatus(message, "danger"); }
            catch (Exception ex) when (UiResilience.IsNonFatal(ex)) { AppLog.Warn("COMMANDS_UNAVAILABLE_UI_FAILED: " + UiResilience.Describe(ex)); }
            _commandsSourceStamp = ReadCommandsSourceStamp();
            try { RelayoutCurrentPage(); }
            catch (Exception ex) when (UiResilience.IsNonFatal(ex)) { AppLog.Warn("COMMANDS_UNAVAILABLE_UI_FAILED: " + UiResilience.Describe(ex)); }
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            AppLog.Error("COMMANDS_UNAVAILABLE_UI_FAILED: " + UiResilience.Describe(ex));
        }
    }

    /// <summary>Search path (every keystroke): toggle the cached rows' visibility, update counts/empty state and
    /// relayout the page. Never touches disk and never disposes or recreates a control. 0.55: failures while toggling
    /// rows (which fires each row's OnVisibleChanged) or relaying out are logged and contained - the page stays usable.</summary>
    private void ApplyCommandFilter(string? status = null, string? tag = "muted")
    {
        if (IsDisposed || _commandList is null || _commandsStatus is null || _commandsLoadFailed) return;
        try
        {
            ApplyCommandFilterCore(status, tag);
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            AppLog.Warn("COMMANDS_FILTER_FAILED: " + UiResilience.Describe(ex));
            try { SetCommandsStatus("Could not filter your commands. Clear the search and try again.", "danger"); }
            catch (Exception statusEx) when (UiResilience.IsNonFatal(statusEx)) { AppLog.Warn("COMMANDS_FILTER_STATUS_FAILED: " + UiResilience.Describe(statusEx)); }
        }
    }

    private void ApplyCommandFilterCore(string? status = null, string? tag = "muted")
    {
        var filter = _commandFilterBox?.Text?.Trim() ?? string.Empty;
        HashSet<string>? visibleNames = null;
        if (filter.Length > 0)
        {
            visibleNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var mapping in CommandMappings.Filter(_commandMappings, filter)) visibleNames.Add(mapping.Name);
        }

        var shown = 0;
        var lastVisible = -1;
        _commandList.SuspendLayout();
        try
        {
            for (var i = 0; i < _commandRowPanels.Count; i++)
            {
                var row = _commandRowPanels[i];
                var visible = visibleNames is null || visibleNames.Contains(row.Mapping.Name);
                // Assign unconditionally: Control.Visible reads false while an ancestor page is hidden, so an
                // equality check would skip hiding rows if the filter ever changed off-screen.
                row.Visible = visible;
                if (visible)
                {
                    shown++;
                    lastVisible = i;
                }
            }
            for (var i = 0; i < _commandRowPanels.Count; i++) _commandRowPanels[i].ShowSeparator = i < lastVisible;
        }
        finally
        {
            _commandList.ResumeLayout(true);
        }

        if (_commandEmpty.Visible != (shown == 0)) _commandEmpty.Visible = shown == 0;
        if (shown == 0)
        {
            _commandEmpty.Text = filter.Length > 0
                ? "No commands match \"" + filter + "\". Clear the search to see all commands."
                : "No commands configured yet. Add a command or restore the defaults.";
        }

        if (!string.IsNullOrEmpty(status))
        {
            SetCommandsStatus(status, tag ?? "muted");
        }
        else if (filter.Length > 0)
        {
            SetCommandsStatus("Showing " + shown + " of " + _commandMappings.Count + (_commandMappings.Count == 1 ? " command" : " commands") + " for \"" + filter + "\".", "muted");
        }
        else
        {
            SetCommandsStatus(_commandMappings.Count == 1 ? "1 command configured." : _commandMappings.Count + " commands configured.", "muted");
        }

        RelayoutCurrentPage();
    }

    private void RebuildCommandRows()
    {
        if (IsDisposed || _commandList is null || _commandList.IsDisposed) return;
        var rows = new List<CommandRowPanel>();
        _commandList.SuspendLayout();
        try
        {
            var old = _commandList.Controls.Cast<Control>().ToArray();
            _commandList.Controls.Clear();
            _commandList.RowCount = 0;
            _commandList.RowStyles.Clear();
            _commandRowPanels.Clear();
            foreach (var control in old)
            {
                try { control.Dispose(); }
                catch (Exception ex) when (UiResilience.IsNonFatal(ex)) { AppLog.Warn("COMMANDS_ROW_DISPOSE_FAILED: " + UiResilience.Describe(ex)); }
            }

            _commandToolTip ??= new ToolTip();
            // 0.55: build rows defensively. One malformed mapping or failing row control must not lose the whole
            // Commands list or abort the page switch: the bad row is logged and skipped, the rest still show.
            for (var i = 0; i < _commandMappings.Count; i++)
            {
                var mapping = _commandMappings[i];
                try
                {
                    var row = new CommandRowPanel(mapping, _palette, OpenCommandEditor, RemoveCommand, _commandIconCache);
                    _commandToolTip.SetToolTip(row, CommandToolTipText(mapping));
                    _commandToolTip.SetToolTip(row.NameLabel, CommandToolTipText(mapping));
                    _commandToolTip.SetToolTip(row.DetailLabel, mapping.Target);
                    rows.Add(row);
                }
                catch (Exception ex) when (UiResilience.IsNonFatal(ex))
                {
                    AppLog.Warn("COMMANDS_ROW_BUILD_FAILED: index=" + i + "; " + UiResilience.Describe(ex));
                }
            }
            for (var i = 0; i < rows.Count; i++)
            {
                _commandList.RowCount = i + 1;
                _commandList.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                _commandList.Controls.Add(rows[i], 0, i);
                _commandRowPanels.Add(rows[i]);
            }
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            AppLog.Warn("COMMANDS_ROWS_REBUILD_FAILED: " + UiResilience.Describe(ex));
            foreach (var row in rows)
            {
                try { if (!row.IsDisposed && !_commandRowPanels.Contains(row)) row.Dispose(); }
                catch (Exception disposeEx) when (UiResilience.IsNonFatal(disposeEx)) { }
            }
        }
        finally
        {
            try { _commandList.ResumeLayout(true); }
            catch (Exception ex) when (UiResilience.IsNonFatal(ex)) { AppLog.Warn("COMMANDS_ROWS_LAYOUT_FAILED: " + UiResilience.Describe(ex)); }
        }
    }

    private static string CommandToolTipText(CommandMapping mapping)
    {
        return "Say \"" + mapping.Name + "\" or \"open " + mapping.Name + "\"\nOpens: " + mapping.Target
            + (mapping.Aliases.Count > 0 ? "\nAlso: " + string.Join(", ", mapping.Aliases) : string.Empty)
            + (mapping.ProcessNames.Count > 0 ? "\nClose processes: " + string.Join(", ", mapping.ProcessNames) : string.Empty);
    }

    private void SetCommandsStatus(string text, string tag)
    {
        if (_commandsStatus is null || _commandsStatus.IsDisposed) return;
        _commandsStatus.Text = text;
        _commandsStatus.Tag = tag;
        _commandsStatus.ForeColor = tag switch
        {
            "danger" => _palette.Danger,
            "success" => _palette.Success,
            "warning" => _palette.Warning,
            "accent" => _palette.Accent,
            _ => _palette.TextSecondary,
        };
    }

    /// <summary>Refreshes the free-tier application-limit note under the Commands status line (hidden for Pro, or
    /// when the commands file could not be read). Called from RefreshCommandsList and on entitlement changes.</summary>
    private void RefreshCommandsLimitUi()
    {
        if (IsDisposed || _commandsLimitNote is null || _commandsLimitRow is null) return;
        if (_commandsLoadFailed)
        {
            _commandsLimitRow.Visible = false;
            return;
        }
        // Entitlement changed since the list was built: rebuild it for the new tier's effective entries (all saved
        // entries on Pro, first 20 on free). RefreshCommandsList calls this again with the matching tier flag.
        if (_commandsListIsPro != ProEntitlement.IsPro)
        {
            RefreshCommandsList();
            return;
        }
        if (ProEntitlement.IsPro)
        {
            _commandsLimitRow.Visible = false;
            return;
        }
        var count = _commandsConfiguredCount;
        _commandsLimitNote.Text = FreeTierPolicy.ApplicationLimitSummary(count, false);
        _commandsLimitNote.ForeColor = FreeTierPolicy.IsApplicationLimitReached(count, false) ? _palette.Warning : _palette.TextSecondary;
        _commandsLimitRow.Visible = true;
    }

    private IReadOnlyList<InstalledAppChoice> DiscoverInstalledAppsForEditor()
    {
        try { return InstalledAppSearch.Discover(); }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            AppLog.Warn("INSTALLED_APPS_DISCOVERY_FAILED: " + UiResilience.Describe(ex));
            return Array.Empty<InstalledAppChoice>();
        }
    }

    private void OpenCommandEditor(CommandMapping? existing)
    {
        if (IsDisposed || _maintenanceBusy || _shutdownStarted) return;
        try
        {
            OpenCommandEditorCore(existing);
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            // 0.55: a failure opening/running the editor must not abort the Commands page click or the app.
            AppLog.Error("COMMAND_EDITOR_FAILED: " + UiResilience.Describe(ex));
            try { SetCommandsStatus("Could not open the command editor. Please try again.", "danger"); }
            catch (Exception statusEx) when (UiResilience.IsNonFatal(statusEx)) { AppLog.Warn("COMMANDS_STATUS_FAILED: " + UiResilience.Describe(statusEx)); }
        }
    }

    private void OpenCommandEditorCore(CommandMapping? existing)
    {
        if (existing is null)
        {
            // 0.40 free cap: adding a new application/command beyond FreeTierPolicy.FreeApplicationLimit (20 since 0.43)
            // needs Pro. Editing, removing and restoring defaults stay available. 0.44: a profile with more than 20
            // saved entries is capped rather than grandfathered - only the first 20 are usable on free, so adding is
            // blocked until Pro is unlocked (or enough saved entries are removed to get below 20).
            int count;
            try
            {
                count = CommandMappings.List().Count;
            }
            catch (Exception ex) when (UiResilience.IsNonFatal(ex))
            {
                // Let the normal list refresh surface the unreadable-file error; never open the editor on bad data.
                if (ex is not (InvalidDataException or IOException or UnauthorizedAccessException))
                    AppLog.Warn("COMMAND_EDITOR_LIST_FAILED: " + UiResilience.Describe(ex));
                RefreshCommandsList();
                return;
            }
            if (!FreeTierPolicy.CanAddApplication(count, ProEntitlement.IsPro))
            {
                var effectiveCount = FreeTierPolicy.EffectiveApplicationCount(count, false);
                var lockedCount = FreeTierPolicy.LockedApplicationCount(count, false);
                AppLog.Info("FREE_APP_LIMIT_REACHED count=" + effectiveCount + " limit=" + FreeTierPolicy.FreeApplicationLimit
                    + (lockedCount > 0 ? " saved=" + lockedCount : string.Empty));
                using var limitDialog = new ConfirmActionDialog(
                    _palette,
                    FreeTierPolicy.ApplicationLimitTitle,
                    FreeTierPolicy.ApplicationLimitDialogMessage(count),
                    FreeTierPolicy.SeeProText,
                    danger: false,
                    cancelText: FreeTierPolicy.NotNowText);
                if (limitDialog.ShowDialog(this) == DialogResult.OK)
                {
                    AppLog.Info("FREE_APP_LIMIT_SEE_PRO");
                    ShowPage("Pro");
                }
                return;
            }
        }
        using var dialog = new CommandEditorDialog(_palette, existing, draft =>
        {
            try
            {
                if (existing is null)
                {
                    var saved = CommandMappings.Add(draft);
                    AppLog.Info("COMMAND_ADDED: " + saved.Name);
                }
                else
                {
                    var saved = CommandMappings.Update(existing.Name, draft);
                    AppLog.Info("COMMAND_UPDATED: " + existing.Name + (string.Equals(saved.Name, existing.Name, StringComparison.Ordinal) ? string.Empty : " -> " + saved.Name));
                }
                return null;
            }
            catch (Exception ex) when (UiResilience.IsNonFatal(ex))
            {
                AppLog.Error("COMMAND_SAVE_FAILED: " + UiResilience.Describe(ex));
                return ex.Message;
            }
        }, DiscoverInstalledAppsForEditor(), _commandIconCache);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Result is null) return;
        var verb = existing is null ? "Added" : "Updated";
        if (_commandFilterBox is not null && _commandFilterBox.Text.Length > 0) _commandFilterBox.Text = string.Empty;
        RefreshCommandsList(verb + " \"" + dialog.Result.Name + "\". It is active before your next spoken command.", "success");
    }

    private void RemoveCommand(CommandMapping mapping)
    {
        if (IsDisposed || _maintenanceBusy || _shutdownStarted) return;
        try
        {
            RemoveCommandCore(mapping);
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            // 0.55: unexpected failure while confirming/removing a command: log it and return to a consistent list.
            AppLog.Error("COMMAND_REMOVE_FAILED: " + UiResilience.Describe(ex));
            RefreshCommandsList();
            try { SetCommandsStatus("Could not remove \"" + mapping.Name + "\". Please try again.", "danger"); }
            catch (Exception statusEx) when (UiResilience.IsNonFatal(statusEx)) { AppLog.Warn("COMMANDS_STATUS_FAILED: " + UiResilience.Describe(statusEx)); }
        }
    }

    private void RemoveCommandCore(CommandMapping mapping)
    {
        using var confirm = new ConfirmActionDialog(_palette, "Remove command?", "Remove \"" + mapping.Name + "\"? You can add it again or restore the default commands later.", "Remove command");
        if (confirm.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            CommandMappings.Delete(mapping.Name);
            AppLog.Info("COMMAND_REMOVED: " + mapping.Name);
            RefreshCommandsList("Removed \"" + mapping.Name + "\".", "success");
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            AppLog.Error("COMMAND_REMOVE_FAILED: " + ex.Message);
            RefreshCommandsList();
            SetCommandsStatus(ex.Message, "danger");
        }
    }

    private void RestoreDefaultCommands()
    {
        if (IsDisposed || _maintenanceBusy || _shutdownStarted) return;
        try
        {
            RestoreDefaultCommandsCore();
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            // 0.55: unexpected failure while confirming/restoring defaults: log it and return to a consistent list.
            AppLog.Error("COMMANDS_RESTORE_FAILED: " + UiResilience.Describe(ex));
            RefreshCommandsList();
            try { SetCommandsStatus("Could not restore defaults. Please try again.", "danger"); }
            catch (Exception statusEx) when (UiResilience.IsNonFatal(statusEx)) { AppLog.Warn("COMMANDS_STATUS_FAILED: " + UiResilience.Describe(statusEx)); }
        }
    }

    private void RestoreDefaultCommandsCore()
    {
        string current;
        try
        {
            // 0.44: report what the user can actually use, and mention hidden saved entries explicitly because
            // Restore defaults replaces the whole saved set (including entries that only Pro can see).
            var configured = CommandMappings.List().Count;
            var count = FreeTierPolicy.EffectiveApplicationCount(configured, ProEntitlement.IsPro);
            var locked = FreeTierPolicy.LockedApplicationCount(configured, ProEntitlement.IsPro);
            current = count == 1 ? "your 1 current command" : "your " + count + " current commands";
            if (locked > 0)
                current += " and " + locked + (locked == 1 ? " saved entry that needs Pro" : " saved entries that need Pro");
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            current = "the unreadable command file";
        }
        using var confirm = new ConfirmActionDialog(_palette, "Restore default commands?", "This replaces " + current + " with the built-in commands (Discord, Steam, Chrome, Edge, Notepad, Calculator, VS Code, Task Manager, and OP Auto Clicker).", "Restore defaults");
        if (confirm.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            CommandMappings.ResetToDefaults();
            AppLog.Info("COMMANDS_RESTORED_DEFAULTS");
            if (_commandFilterBox is not null && _commandFilterBox.Text.Length > 0) _commandFilterBox.Text = string.Empty;
            RefreshCommandsList("Default commands restored. They are active before your next spoken command.", "success");
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            AppLog.Error("COMMANDS_RESTORE_FAILED: " + ex.Message);
            RefreshCommandsList();
            SetCommandsStatus("Could not restore defaults: " + ex.Message, "danger");
        }
    }
}
