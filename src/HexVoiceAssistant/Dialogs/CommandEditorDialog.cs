using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>In-app add/edit dialog for a command mapping, with installed-app search instead of JSON editing.</summary>
internal sealed class CommandEditorDialog : Form
{
    private readonly ThemePalette _palette;
    private readonly CommandMapping? _existing;
    private readonly Func<CommandMapping, string?> _save;
    private readonly IReadOnlyList<InstalledAppChoice> _installedApps;
    private readonly ModernTextBox _phraseBox = new();
    private readonly ModernSearchBox _searchBox = new();
    private readonly CommandAppListBox _appList = new();
    private Panel? _appListHost;
    private ModernScrollBar? _appScrollBar;
    private bool _syncingAppScroll;
    private readonly Label _appPreview;
    private readonly ModernTextBox _targetBox = new();
    private readonly ModernTextBox _aliasesBox = new();
    private readonly ModernTextBox _processesBox = new();
    private readonly Label _errorLabel;
    private readonly ModernButton _saveButton;
    private readonly ModernButton _cancelButton;
    private bool _updatingAppList;

    public CommandMapping? Result { get; private set; }

    public CommandEditorDialog(ThemePalette palette, CommandMapping? existing, Func<CommandMapping, string?> save, IReadOnlyList<InstalledAppChoice>? installedApps = null, AppIconCache? icons = null)
    {
        _palette = palette;
        _existing = existing;
        _save = save;
        try
        {
            _installedApps = installedApps ?? InstalledAppSearch.Discover();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _installedApps = Array.Empty<InstalledAppChoice>();
        }

        Text = (existing is null ? "Add command" : "Edit command") + " - " + AppInfo.Name;
        Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = FormStartPosition.CenterParent;
        if (UiTestMode.Quiet)
        {
            StartPosition = FormStartPosition.Manual;
            Location = UiTestMode.Offscreen;
            ShowInTaskbar = false;
        }
        TopMost = true;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        BackColor = palette.CardBackground;
        ForeColor = palette.TextPrimary;
        ClientSize = new Size(700, 690);
        AutoScroll = true;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 0, Padding = new Padding(26, 14, 26, 12), Margin = new Padding(0), BackColor = palette.CardBackground, AutoSize = true };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var heading = MakeLabel(existing is null ? "Add command" : "Edit command", 17F, FontStyle.Bold, palette.TextPrimary);
        heading.Margin = new Padding(0, 0, 0, 2);
        AddRow(root, heading);
        AddRow(root, MakeLabel("Choose what you say and what it opens. Launch words like open, launch, or start are handled automatically.", 9.25F, FontStyle.Regular, palette.TextSecondary));

        AddRow(root, MakeFieldLabel("When I say", palette));
        ConfigureBox(_phraseBox, "Command phrase", "e.g., open Brave, or my browser", palette);
        AddRow(root, _phraseBox);
        AddRow(root, MakeHint("Enter the app or thing after the action word: \"open Brave\" is stored as \"Brave\" and works with or without \"open\".", palette));

        AddRow(root, MakeFieldLabel("Find an installed app", palette));
        _searchBox.AccessibleName = "Search installed apps";
        _searchBox.PlaceholderText = "Search installed apps (e.g., brave, spotify, browser)";
        _searchBox.Font = new Font("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point);
        _searchBox.Height = 46;
        _searchBox.Dock = DockStyle.Fill;
        _searchBox.Margin = new Padding(0, 2, 0, 4);
        _searchBox.ApplyTheme(palette, palette.CardBackground);
        _searchBox.TextChanged += (_, _) => FilterApps();
        AddRow(root, _searchBox);
        _appList.AccessibleName = "Installed apps";
        _appList.SetIconProvider(icons);
        _appList.DisplayMember = nameof(InstalledAppChoice.Name);
        _appList.Dock = DockStyle.Fill;
        _appList.ApplyTheme(palette, palette.CardBackground);
        _appList.SelectedIndexChanged += (_, _) => OnAppSelected();
        _appList.HandleCreated += (_, _) => { NativeScrollBars.HideAndRepaint(_appList); SyncAppScrollBar(); };
        _appList.ScrollChanged += (_, _) => { NativeScrollBars.HideAndRepaint(_appList); SyncAppScrollBar(); };
        _appList.Resize += (_, _) => { NativeScrollBars.Hide(_appList); SyncAppScrollBar(); };
        _appScrollBar = new ModernScrollBar { Dock = DockStyle.Right, Width = 16, TabStop = false, Text = "Installed apps scroll", AccessibleName = "Installed apps scroll" };
        _appScrollBar.ApplyTheme(palette, palette.CardBackground);
        _appScrollBar.ValueChanged += (_, _) => ScrollAppsFromBar();
        _appListHost = new Panel { Dock = DockStyle.Fill, Height = 116, Padding = new Padding(1), BackColor = palette.CardBorder, Margin = new Padding(0, 3, 0, 3), AccessibleName = "Installed apps list" };
        _appListHost.Resize += (_, _) => { ApplyRoundedRegion(_appListHost, 10f); NativeScrollBars.Hide(_appList); SyncAppScrollBar(); };
        _appListHost.Controls.Add(_appList);
        _appListHost.Controls.Add(_appScrollBar);
        _appScrollBar.BringToFront();
        AddRow(root, _appListHost);
        _appPreview = MakeHint(_installedApps.Count == 0 ? "No installed apps were found. Browse for an EXE or shortcut, or type what to open below." : "Pick an app to fill what it opens and its close process, or type what to open below.", palette);
        _appPreview.AutoSize = false;
        _appPreview.Dock = DockStyle.Fill;
        _appPreview.Height = 20;
        _appPreview.AutoEllipsis = true;
        _appPreview.AccessibleName = "Selected app";
        _appPreview.Margin = new Padding(0, 0, 0, 6);
        AddRow(root, _appPreview);

        AddRow(root, MakeFieldLabel("Opens", palette));
        var targetRow = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0, 1, 0, 0), Padding = new Padding(0), BackColor = palette.CardBackground };
        targetRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        targetRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        targetRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        ConfigureBox(_targetBox, "Open target", "App, shortcut, folder, URL, or shell target", palette);
        _targetBox.Dock = DockStyle.Fill;
        _targetBox.Margin = new Padding(0, 2, 10, 0);
        var browseButton = new ModernButton { Text = "Browse...", Kind = ButtonKind.Secondary, Size = new Size(104, 42), Font = new Font("Segoe UI", 9F, FontStyle.Bold) };
        browseButton.AccessibleName = "Browse for an app or shortcut";
        browseButton.ApplyTheme(palette, palette.CardBackground);
        browseButton.Click += (_, _) => BrowseForTarget();
        targetRow.Controls.Add(_targetBox, 0, 0);
        targetRow.Controls.Add(browseButton, 1, 0);
        AddRow(root, targetRow);
        AddRow(root, MakeHint("An app, shortcut, folder, URL (https://...), or shell target (shell:AppsFolder\\...). Script files are not allowed.", palette));

        var extras = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 0), Padding = new Padding(0), BackColor = palette.CardBackground };
        extras.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        extras.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        extras.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var aliasesCell = MakeFieldCell("Also accept", "Optional, comma-separated: my browser, brave browser", _aliasesBox, "Also accept phrases", palette);
        var processesCell = MakeFieldCell("Close process names", "Optional for \"close <phrase>\". Filled in when you pick an app; edit if needed.", _processesBox, "Close process names", palette);
        aliasesCell.Margin = new Padding(0, 0, 10, 0);
        extras.Controls.Add(aliasesCell, 0, 0);
        extras.Controls.Add(processesCell, 1, 0);
        AddRow(root, extras);

        _errorLabel = new Label { AutoSize = false, Dock = DockStyle.Fill, Height = 34, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = palette.Danger, BackColor = palette.CardBackground, UseMnemonic = false, Margin = new Padding(0, 4, 0, 2), Text = string.Empty };
        AddRow(root, _errorLabel);

        _saveButton = new ModernButton { Text = "Save command", Kind = ButtonKind.Primary, Size = new Size(150, 38), Font = new Font("Segoe UI", 9F, FontStyle.Bold) };
        _cancelButton = new ModernButton { Text = "Cancel", Kind = ButtonKind.Secondary, Size = new Size(100, 38), Font = new Font("Segoe UI", 9F, FontStyle.Bold), DialogResult = DialogResult.Cancel };
        _saveButton.ApplyTheme(palette, palette.CardBackground);
        _cancelButton.ApplyTheme(palette, palette.CardBackground);
        _saveButton.Click += (_, _) => TrySave();
        _cancelButton.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        AcceptButton = _saveButton;
        CancelButton = _cancelButton;
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 0), Padding = new Padding(0), BackColor = palette.CardBackground };
        buttons.Controls.Add(_saveButton);
        buttons.Controls.Add(_cancelButton);
        AddRow(root, buttons);
        Controls.Add(root);

        if (existing is not null)
        {
            _phraseBox.Text = existing.Name;
            _targetBox.Text = existing.Target;
            _aliasesBox.Text = string.Join(", ", existing.Aliases);
            _processesBox.Text = string.Join(", ", existing.ProcessNames);
            _appPreview.Text = "Current: " + existing.Name;
        }
        FilterApps();
    }

    private void FilterApps()
    {
        _updatingAppList = true;
        try
        {
            // An empty query returns every installed app; the list's themed scrollbar handles the full set.
            var results = InstalledAppSearch.Search(_installedApps, _searchBox.Text);
            _appList.BeginUpdate();
            _appList.Items.Clear();
            foreach (var choice in results) _appList.Items.Add(choice);
            _appList.EndUpdate();
            NativeScrollBars.HideAndRepaint(_appList);
            SyncAppScrollBar();
            if (results.Count == 0 && string.IsNullOrWhiteSpace(_searchBox.Text))
                _appPreview.Text = "No installed apps were found. Browse for an EXE or shortcut, or type what to open below.";
            else if (results.Count == 0)
                _appPreview.Text = "No installed app matched \"" + Shorten(_searchBox.Text.Trim(), 30) + "\". Browse for an EXE or shortcut, or type what to open below.";
        }
        finally
        {
            _updatingAppList = false;
        }
    }

    private void SyncAppScrollBar()
    {
        if (_syncingAppScroll || _appList.IsDisposed || _appScrollBar is null || _appScrollBar.IsDisposed) return;
        NativeScrollBars.Hide(_appList);
        var itemHeight = Math.Max(1, _appList.ItemHeight);
        var items = _appList.Items.Count;
        var visible = Math.Max(1, _appList.ClientSize.Height / itemHeight);
        var maxTop = Math.Max(0, items - visible);
        var viewport = Math.Max(1, _appList.ClientSize.Height);
        var maxScroll = maxTop * itemHeight;
        var top = Math.Clamp(Math.Max(0, _appList.TopIndex), 0, maxTop);
        _syncingAppScroll = true;
        try
        {
            _appScrollBar.SetRange(maxScroll + viewport, viewport);
            _appScrollBar.SetValue(top * itemHeight);
            _appList.AccessibleDescription = items == 0
                ? "No installed apps"
                : "Showing apps " + (top + 1) + " to " + Math.Min(items, top + visible) + " of " + items;
        }
        finally
        {
            _syncingAppScroll = false;
        }
    }

    private void ScrollAppsFromBar()
    {
        if (_syncingAppScroll || _appList.IsDisposed || _appScrollBar is null || _appScrollBar.IsDisposed) return;
        var itemHeight = Math.Max(1, _appList.ItemHeight);
        var items = _appList.Items.Count;
        var visible = Math.Max(1, _appList.ClientSize.Height / itemHeight);
        var maxTop = Math.Max(0, items - visible);
        var top = Math.Clamp(_appScrollBar.Value / itemHeight, 0, maxTop);
        _syncingAppScroll = true;
        try
        {
            if (_appList.TopIndex != top) _appList.TopIndex = top;
            NativeScrollBars.HideAndRepaint(_appList);
        }
        finally
        {
            _syncingAppScroll = false;
        }
        SyncAppScrollBar();
    }

    private void OnAppSelected()
    {
        if (_updatingAppList || _appList.SelectedItem is not InstalledAppChoice choice) return;
        _targetBox.Text = choice.Target;
        if (string.IsNullOrWhiteSpace(_phraseBox.Text)) _phraseBox.Text = choice.Name;
        if (string.IsNullOrWhiteSpace(_processesBox.Text))
        {
            var process = InstalledAppSearch.SuggestProcessName(choice);
            if (!string.IsNullOrWhiteSpace(process)) _processesBox.Text = process;
        }
        _appPreview.Text = "Selected: " + choice.Name;
        SetError(string.Empty);
    }

    private void BrowseForTarget()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Choose what this command opens",
            Filter = "Apps and shortcuts (*.exe;*.lnk;*.url)|*.exe;*.lnk;*.url|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        _targetBox.Text = dialog.FileName;
        if (string.IsNullOrWhiteSpace(_phraseBox.Text)) _phraseBox.Text = Path.GetFileNameWithoutExtension(dialog.FileName);
        if (string.IsNullOrWhiteSpace(_processesBox.Text))
        {
            var process = InstalledAppSearch.SuggestProcessNameForTarget(dialog.FileName);
            if (!string.IsNullOrWhiteSpace(process)) _processesBox.Text = process;
        }
        _appPreview.Text = "Selected: " + Path.GetFileNameWithoutExtension(dialog.FileName);
        SetError(string.Empty);
    }

    private void TrySave()
    {
        SetError(string.Empty);
        CommandMapping draft;
        try
        {
            draft = CommandMappings.NormalizeDraft(_phraseBox.Text, CommandMappings.SplitList(_aliasesBox.Text), _targetBox.Text, CommandMappings.SplitList(_processesBox.Text));
        }
        catch (InvalidDataException ex)
        {
            SetError(ex.Message);
            return;
        }

        string? error;
        try
        {
            error = _save(draft);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            error = ex.Message;
        }
        if (!string.IsNullOrWhiteSpace(error))
        {
            SetError(error);
            return;
        }
        Result = draft;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void SetError(string message)
    {
        _errorLabel.Text = message;
        if (message.Length > 0) _errorLabel.ForeColor = _palette.Danger;
    }

    private static void ConfigureBox(ModernTextBox box, string accessibleName, string placeholder, ThemePalette palette)
    {
        box.AccessibleName = accessibleName;
        box.PlaceholderText = placeholder;
        box.Font = new Font("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point);
        box.Height = 42;
        box.Margin = new Padding(0, 2, 0, 2);
        box.Dock = DockStyle.Fill;
        box.ApplyTheme(palette, palette.CardBackground);
    }

    private static TableLayoutPanel MakeFieldCell(string title, string hint, ModernTextBox box, string accessibleName, ThemePalette palette)
    {
        var cell = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0), BackColor = palette.CardBackground };
        cell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var titleLabel = MakeFieldLabel(title, palette);
        titleLabel.Margin = new Padding(0, 2, 0, 2);
        AddRow(cell, titleLabel);
        ConfigureBox(box, accessibleName, string.Empty, palette);
        box.Dock = DockStyle.Fill;
        box.Margin = new Padding(0, 2, 0, 2);
        AddRow(cell, box);
        var hintLabel = MakeHint(hint, palette);
        hintLabel.AutoSize = false;
        hintLabel.Dock = DockStyle.Fill;
        hintLabel.Height = 34;
        AddRow(cell, hintLabel);
        return cell;
    }

    private static Label MakeFieldLabel(string text, ThemePalette palette) => new()
    {
        Text = text,
        AutoSize = true,
        Font = new Font("Segoe UI", 9.25F, FontStyle.Bold),
        ForeColor = palette.TextPrimary,
        UseMnemonic = false,
        Margin = new Padding(0, 8, 0, 2),
        BackColor = palette.CardBackground,
    };

    private static Label MakeHint(string text, ThemePalette palette) => new()
    {
        Text = text,
        AutoSize = true,
        Font = new Font("Segoe UI", 8.5F, FontStyle.Regular),
        ForeColor = palette.TextSecondary,
        UseMnemonic = false,
        MaximumSize = new Size(640, 0),
        Margin = new Padding(0, 0, 0, 2),
        BackColor = palette.CardBackground,
    };

    private static Label MakeLabel(string text, float size, FontStyle style, Color color) => new()
    {
        Text = text,
        AutoSize = true,
        Font = new Font("Segoe UI", size, style),
        ForeColor = color,
        UseMnemonic = false,
        MaximumSize = new Size(640, 0),
        Margin = new Padding(0, 0, 0, 4),
        BackColor = Color.Transparent,
    };

    private static void AddRow(TableLayoutPanel table, Control control)
    {
        var row = table.RowCount;
        table.RowCount = row + 1;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(control, 0, row);
    }

    private static string Shorten(string text, int max) => text.Length <= max ? text : text[..(max - 3)] + "...";

    private static void ApplyRoundedRegion(Control control, float radius)
    {
        if (control.Width <= 0 || control.Height <= 0) return;
        using var path = UiDrawing.RoundedRect(new RectangleF(0, 0, control.Width, control.Height), radius);
        var old = control.Region;
        control.Region = new Region(path);
        old?.Dispose();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowChrome.Apply(Handle, _palette);
    }

    protected override bool ShowWithoutActivation => UiTestMode.Quiet || base.ShowWithoutActivation;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            return UiTestMode.ApplyNoActivate(cp);
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _phraseBox.Focus();
        if (_existing is not null) _phraseBox.SelectAll();
    }
}
