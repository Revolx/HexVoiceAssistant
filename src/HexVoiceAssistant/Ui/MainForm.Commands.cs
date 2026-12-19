using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal sealed partial class MainForm
{
    private readonly ModernButton _addCommandButton = new() { Text = "Add command", Kind = ButtonKind.Primary, Size = new Size(164, 38), Margin = new Padding(0, 0, 8, 0), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _restoreCommandsButton = new() { Text = "Restore defaults", Kind = ButtonKind.Secondary, Size = new Size(160, 38), Margin = new Padding(0, 0, 8, 0), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private FlowLayoutPanel _commandRows = null!;
    private Panel _commandScrollHost = null!;
    private ModernScrollBar _commandScrollBar = null!;
    private bool _syncingCommandScroll;
    private Label _commandsStatus = null!;
    private TextBox _commandFilterBox = null!;
    private ToolTip? _commandToolTip;
    private bool _commandsLoadFailed;

    private void BuildCommandsPage()
    {
        var page = CreatePage("Commands");

        var mappings = new CardPanel { Height = 646, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        var mappingsLayout = NewCardLayout(mappings);
        AddCardTitle(mappingsLayout, "Your commands", "Add phrases and choose what they open. Changes are validated in the app and reloaded before your next spoken command.");

        var tip = MakeLabel("Tip: \"open <app>\" already works for Start Menu apps such as Brave without a command. Add commands for custom phrases, folders, URLs, or to close an app as well.", 8.75F, FontStyle.Regular, "muted");
        tip.AutoSize = false;
        tip.Dock = DockStyle.Fill;
        tip.Height = 34;
        tip.Margin = new Padding(0, 0, 0, 4);
        AddAutoRow(mappingsLayout, tip);

        _commandFilterBox = new TextBox
        {
            PlaceholderText = "Search commands by phrase, target, alias, or close process",
            AccessibleName = "Search commands",
            Font = new Font("Segoe UI", 9.25F, FontStyle.Regular, GraphicsUnit.Point),
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = _palette.CardBackground,
            ForeColor = _palette.TextPrimary,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 6),
        };
        _commandFilterBox.TextChanged += (_, _) => RefreshCommandsList();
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

        _commandScrollHost = new Panel { Dock = DockStyle.Fill, Height = 306, Margin = new Padding(0, 0, 0, 2), Padding = new Padding(0), BackColor = _palette.CardBackground };
        _commandRows = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Dock = DockStyle.Fill,
            Height = 306,
            Margin = new Padding(0, 0, 0, 2),
            Padding = new Padding(0),
            AccessibleName = "Command list",
        };
        _commandRows.Resize += (_, _) => ResizeCommandRows();
        _commandRows.Scroll += (_, _) => SyncCommandScrollBar();
        _commandRows.HandleCreated += (_, _) => NativeScrollBars.Hide(_commandRows);
        _commandScrollBar = new ModernScrollBar { Dock = DockStyle.Right, Width = 16, TabStop = false, Text = "Command list scroll", AccessibleName = "Command list scroll" };
        _commandScrollBar.ValueChanged += (_, _) => ScrollCommandsFromBar();
        _commandScrollHost.Controls.Add(_commandRows);
        _commandScrollHost.Controls.Add(_commandScrollBar);
        _commandScrollBar.BringToFront();
        AddAutoRow(mappingsLayout, _commandScrollHost);

        _addCommandButton.AccessibleName = "Add command";
        _addCommandButton.Click += (_, _) => OpenCommandEditor(null);
        _restoreCommandsButton.AccessibleName = "Restore defaults";
        _restoreCommandsButton.Click += (_, _) => RestoreDefaultCommands();
        AddAutoRow(mappingsLayout, MakeButtonRow(_addCommandButton, _restoreCommandsButton));

        var pathNote = MakeLabel("Stored for this Windows user in " + AppPaths.ConfigPath + " — the app writes and validates it for you, so there is no JSON to edit by hand.", 8.25F, FontStyle.Regular, "muted");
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

        RefreshCommandsList();
    }

    private void RefreshCommandsList(string? status = null, string? tag = "muted")
    {
        if (IsDisposed || _commandRows is null || _commandsStatus is null) return;
        _commandRows.SuspendLayout();
        try
        {
            ClearCommandRows();
            IReadOnlyList<CommandMapping> allMappings;
            try
            {
                allMappings = CommandMappings.List();
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                AppLog.Error("COMMANDS_LOAD_FAILED: " + ex.Message);
                _commandsLoadFailed = true;
                _addCommandButton.Enabled = false;
                _restoreCommandsButton.Enabled = true;
                SetCommandsStatus("Could not read your commands: " + ex.Message + " Use Restore defaults to recover the file.", "danger");
                return;
            }

            _commandsLoadFailed = false;
            _addCommandButton.Enabled = !_maintenanceBusy && !_shutdownStarted;
            _restoreCommandsButton.Enabled = !_maintenanceBusy && !_shutdownStarted;
            var filter = _commandFilterBox?.Text?.Trim() ?? string.Empty;
            var mappings = filter.Length == 0 ? allMappings : CommandMappings.Filter(allMappings, filter);
            foreach (var mapping in mappings) _commandRows.Controls.Add(BuildCommandRow(mapping));
            if (mappings.Count == 0)
            {
                var empty = MakeLabel("No commands match \"" + filter + "\". Clear the search to see all commands.", 9F, FontStyle.Regular, "muted");
                empty.AutoSize = false;
                empty.Width = 420;
                empty.Height = 44;
                empty.TextAlign = ContentAlignment.MiddleLeft;
                empty.Margin = new Padding(4, 8, 4, 4);
                _commandRows.Controls.Add(empty);
            }
            ResizeCommandRows();
            if (!string.IsNullOrEmpty(status))
            {
                SetCommandsStatus(status, tag ?? "muted");
            }
            else if (filter.Length > 0)
            {
                SetCommandsStatus("Showing " + mappings.Count + " of " + allMappings.Count + (allMappings.Count == 1 ? " command" : " commands") + " for \"" + filter + "\".", "muted");
            }
            else
            {
                SetCommandsStatus(allMappings.Count == 1 ? "1 command configured." : allMappings.Count + " commands configured.", "muted");
            }
        }
        finally
        {
            _commandRows.ResumeLayout();
            NativeScrollBars.HideAndRepaint(_commandRows);
            SyncCommandScrollBar();
        }
    }

    private Panel BuildCommandRow(CommandMapping mapping)
    {
        var row = new Panel { Height = 58, Width = 420, Margin = new Padding(0, 0, 0, 6), BackColor = _palette.CardBackground };
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = new Padding(0), Padding = new Padding(4, 0, 2, 0), BackColor = _palette.CardBackground };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var textCell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0), Padding = new Padding(0), BackColor = _palette.CardBackground };
        textCell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        textCell.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        textCell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var nameLabel = MakeLabel(mapping.Name, 9.75F, FontStyle.Bold);
        nameLabel.AutoSize = false;
        nameLabel.Dock = DockStyle.Fill;
        nameLabel.AutoEllipsis = true;
        nameLabel.TextAlign = ContentAlignment.MiddleLeft;
        nameLabel.Margin = new Padding(0, 3, 8, 0);
        nameLabel.AccessibleName = "Command " + mapping.Name;
        var detailText = DescribeCommand(mapping);
        var detailLabel = MakeLabel(detailText, 8.5F, FontStyle.Regular, "muted");
        detailLabel.AutoSize = false;
        detailLabel.Dock = DockStyle.Fill;
        detailLabel.AutoEllipsis = true;
        detailLabel.TextAlign = ContentAlignment.MiddleLeft;
        detailLabel.Margin = new Padding(0, 0, 8, 2);
        detailLabel.AccessibleName = "Command details " + mapping.Name;
        textCell.Controls.Add(nameLabel, 0, 0);
        textCell.Controls.Add(detailLabel, 0, 1);
        table.Controls.Add(textCell, 0, 0);

        var editButton = new ModernButton { Text = "Edit", Kind = ButtonKind.Secondary, Size = new Size(62, 30), Font = new Font("Segoe UI", 8.75F, FontStyle.Bold), Margin = new Padding(4, 13, 6, 0) };
        editButton.AccessibleName = "Edit command " + mapping.Name;
        editButton.ApplyTheme(_palette, _palette.CardBackground);
        editButton.Click += (_, _) => OpenCommandEditor(mapping);
        table.Controls.Add(editButton, 1, 0);

        var removeButton = new ModernButton { Text = "Remove", Kind = ButtonKind.DangerSubtle, Size = new Size(82, 30), Font = new Font("Segoe UI", 8.75F, FontStyle.Bold), Margin = new Padding(0, 13, 0, 0) };
        removeButton.AccessibleName = "Remove command " + mapping.Name;
        removeButton.ApplyTheme(_palette, _palette.CardBackground);
        removeButton.Click += (_, _) => RemoveCommand(mapping);
        table.Controls.Add(removeButton, 2, 0);
        row.Controls.Add(table);

        _commandToolTip ??= new ToolTip();
        _commandToolTip.SetToolTip(row, "Say \"" + mapping.Name + "\" or \"open " + mapping.Name + "\"\nOpens: " + mapping.Target + (mapping.Aliases.Count > 0 ? "\nAlso: " + string.Join(", ", mapping.Aliases) : string.Empty) + (mapping.ProcessNames.Count > 0 ? "\nClose processes: " + string.Join(", ", mapping.ProcessNames) : string.Empty));
        _commandToolTip.SetToolTip(detailLabel, mapping.Target);
        return row;
    }

    private static string DescribeCommand(CommandMapping mapping)
    {
        var text = "Opens: " + mapping.Target;
        if (mapping.Aliases.Count > 0) text += "  •  Also: " + string.Join(", ", mapping.Aliases);
        if (mapping.ProcessNames.Count > 0) text += "  •  Close: " + string.Join(", ", mapping.ProcessNames);
        return text;
    }

    private void ResizeCommandRows()
    {
        if (_commandRows is null || _commandRows.IsDisposed) return;
        NativeScrollBars.Hide(_commandRows);
        var width = Math.Max(240, _commandRows.ClientSize.Width - 2);
        foreach (Control row in _commandRows.Controls)
        {
            if (row.Width != width) row.Width = width;
        }
        SyncCommandScrollBar();
    }

    private int CommandListContentHeight()
    {
        var height = _commandRows.Padding.Vertical;
        foreach (Control child in _commandRows.Controls)
            if (child.Visible) height += child.Height + child.Margin.Vertical;
        return height;
    }

    private void SyncCommandScrollBar()
    {
        if (_layoutInProgress || _syncingCommandScroll || _commandRows is null || _commandRows.IsDisposed || _commandScrollBar is null || _commandScrollBar.IsDisposed) return;
        var contentHeight = CommandListContentHeight();
        var viewport = Math.Max(0, _commandRows.ClientSize.Height);
        var maxScroll = Math.Max(0, contentHeight - viewport);
        _syncingCommandScroll = true;
        try
        {
            _commandScrollBar.SetRange(contentHeight, viewport);
            _commandScrollBar.SetValue(Math.Clamp(-_commandRows.AutoScrollPosition.Y, 0, maxScroll));
        }
        finally
        {
            _syncingCommandScroll = false;
        }
    }

    private void ScrollCommandsFromBar()
    {
        if (_syncingCommandScroll || _commandRows is null || _commandRows.IsDisposed || _commandScrollBar is null || _commandScrollBar.IsDisposed) return;
        _syncingCommandScroll = true;
        try
        {
            _commandRows.AutoScrollPosition = new Point(0, _commandScrollBar.Value);
            NativeScrollBars.Hide(_commandRows);
        }
        finally
        {
            _syncingCommandScroll = false;
        }
    }

    private void ClearCommandRows()
    {
        if (_commandRows is null) return;
        var rows = _commandRows.Controls.Cast<Control>().ToArray();
        _commandRows.Controls.Clear();
        foreach (var row in rows) row.Dispose();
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

    private IReadOnlyList<InstalledAppChoice> DiscoverInstalledAppsForEditor()
    {
        try { return InstalledAppSearch.Discover(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            AppLog.Warn("INSTALLED_APPS_DISCOVERY_FAILED: " + ex.Message);
            return Array.Empty<InstalledAppChoice>();
        }
    }

    private void OpenCommandEditor(CommandMapping? existing)
    {
        if (IsDisposed || _maintenanceBusy || _shutdownStarted) return;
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
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                AppLog.Error("COMMAND_SAVE_FAILED: " + ex.Message);
                return ex.Message;
            }
        }, DiscoverInstalledAppsForEditor());
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Result is null) return;
        var verb = existing is null ? "Added" : "Updated";
        if (_commandFilterBox is not null && _commandFilterBox.Text.Length > 0) _commandFilterBox.Text = string.Empty;
        RefreshCommandsList(verb + " \"" + dialog.Result.Name + "\". It is active before your next spoken command.", "success");
    }

    private void RemoveCommand(CommandMapping mapping)
    {
        if (IsDisposed || _maintenanceBusy || _shutdownStarted) return;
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
        string current;
        try
        {
            var count = CommandMappings.List().Count;
            current = count == 1 ? "your 1 current command" : "your " + count + " current commands";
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