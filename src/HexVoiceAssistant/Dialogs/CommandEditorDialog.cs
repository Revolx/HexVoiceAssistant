using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// The modal Add/Edit command editor. Edit opens this as its own restored, focused, topmost dialog centered on the
/// owner window's current monitor — never as inline editing on the Commands page. The dialog is split into
/// "What you say" and "What it opens" cards and the app picker supports category filters, grouped sections and a
/// dense compact tile view alongside the classic list.
/// </summary>
internal sealed class CommandEditorDialog : Form
{
    private readonly ThemePalette _palette;
    private readonly CommandMapping? _existing;
    private readonly Func<CommandMapping, string?> _save;
    private readonly IReadOnlyList<InstalledAppChoice> _installedApps;
    private readonly AppIconCache? _icons;
    private readonly ModernTextBox _phraseBox = new();
    private readonly ModernTextBox _aliasesBox = new();
    private readonly ModernTextBox _processesBox = new();
    private readonly ModernTextBox _targetBox = new();
    private readonly ModernSearchBox _searchBox = new();
    private readonly CommandAppListBox _appList = new();
    private CommandAppTileGrid? _appGrid;
    private ToolTip? _appToolTip;
    private Panel? _appListHost;
    private ModernScrollBar? _appScrollBar;
    private Label _appPreview = null!;
    private Label _appCountLabel = null!;
    private Label _errorLabel = null!;
    private ModernButton _saveButton = null!;
    private ModernButton _cancelButton = null!;
    private PickerChipButton _listViewButton = null!;
    private PickerChipButton _compactViewButton = null!;
    private readonly List<PickerChipButton> _categoryChips = new();
    private bool _syncingAppScroll;
    private bool _updatingAppList;
    private bool _compactView;
    private AppCategory? _selectedCategory;

    public CommandMapping? Result { get; private set; }

    public CommandEditorDialog(ThemePalette palette, CommandMapping? existing, Func<CommandMapping, string?> save, IReadOnlyList<InstalledAppChoice>? installedApps = null, AppIconCache? icons = null)
    {
        _palette = palette;
        _existing = existing;
        _save = save;
        _icons = icons;
        try
        {
            _installedApps = installedApps ?? InstalledAppSearch.Discover();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _installedApps = Array.Empty<InstalledAppChoice>();
        }

        Text = (existing is null ? "Add command" : "Edit command") + " - " + AppInfo.Name;
        AccessibleName = existing is null ? "Add command" : "Edit command " + existing.Name;
        Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        AutoScaleMode = AutoScaleMode.Font;
        // Positioned in OnLoad on the owner's current monitor (or off-screen in quiet UI tests).
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        BackColor = palette.WindowBackground;
        ForeColor = palette.TextPrimary;
        ClientSize = new Size(960, 820);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0), Padding = new Padding(0), BackColor = palette.WindowBackground };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 4));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(CreateAccentStrip(), 0, 0);

        var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Margin = new Padding(0), Padding = new Padding(28, 14, 28, 12), BackColor = palette.WindowBackground };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.Controls.Add(BuildHeader(), 0, 0);
        var divider = new Panel { Height = 1, Dock = DockStyle.Fill, BackColor = palette.Divider, Margin = new Padding(0, 0, 0, 10) };
        content.Controls.Add(divider, 0, 1);
        content.Controls.Add(BuildBody(), 0, 2);

        _errorLabel = new Label
        {
            AutoSize = false,
            Dock = DockStyle.Fill,
            Height = 26,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = palette.Danger,
            BackColor = palette.WindowBackground,
            UseMnemonic = false,
            Margin = new Padding(0, 8, 0, 0),
            Text = string.Empty,
        };
        content.Controls.Add(_errorLabel, 0, 3);
        content.Controls.Add(BuildFooter(), 0, 4);
        root.Controls.Add(content, 0, 1);
        Controls.Add(root);

        if (existing is not null)
        {
            _phraseBox.Text = existing.Name;
            _targetBox.Text = existing.Target;
            _aliasesBox.Text = string.Join(", ", existing.Aliases);
            _processesBox.Text = string.Join(", ", existing.ProcessNames);
        }
        UpdateCategoryChips();
        UpdateViewToggle();
        ReloadAppPicker();
        if (existing is not null) _appPreview.Text = "Current: " + existing.Name;
    }

    // ---- Layout -------------------------------------------------------------------------------------------------

    private Control CreateAccentStrip()
    {
        var strip = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0), BackColor = _palette.WindowBackground, TabStop = false, AccessibleRole = AccessibleRole.StaticText, AccessibleName = "" };
        strip.Paint += (_, e) =>
        {
            if (strip.Width <= 0 || strip.Height <= 0) return;
            var end = _palette.HasAccentGradient ? _palette.AccentGradient : _palette.Accent;
            using var brush = new LinearGradientBrush(new Rectangle(0, 0, strip.Width + 1, strip.Height + 1), _palette.Accent, end, LinearGradientMode.Horizontal);
            e.Graphics.FillRectangle(brush, strip.ClientRectangle);
        };
        return strip;
    }

    private Control BuildHeader()
    {
        var header = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 2,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 8),
            Padding = new Padding(0),
            BackColor = _palette.WindowBackground,
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var iconHost = new Panel
        {
            Size = new Size(48, 48),
            Margin = new Padding(0, 4, 16, 0),
            BackColor = _palette.WindowBackground,
            TabStop = false,
            AccessibleName = "Command icon",
            AccessibleRole = AccessibleRole.Graphic,
        };
        iconHost.Paint += (_, e) => PaintHeaderIcon(e.Graphics, iconHost.ClientRectangle);
        header.Controls.Add(iconHost, 0, 0);
        header.SetRowSpan(iconHost, 2);

        var heading = new Label
        {
            Text = _existing is null ? "Add command" : "Edit command — " + _existing.Name,
            AutoSize = false,
            AutoEllipsis = true,
            Height = 36,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 18F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = _palette.TextPrimary,
            BackColor = _palette.WindowBackground,
            UseMnemonic = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 0, 12, 0),
        };
        header.Controls.Add(heading, 1, 0);

        var subtitle = new Label
        {
            Text = _existing is null
                ? "Choose what you say and what it opens. Launch words like open, launch, or start are handled automatically."
                : "Update what you say and what it opens. Changes take effect before your next spoken command.",
            AutoSize = false,
            AutoEllipsis = true,
            Height = 22,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = _palette.TextSecondary,
            BackColor = _palette.WindowBackground,
            UseMnemonic = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 0, 12, 0),
        };
        header.Controls.Add(subtitle, 1, 1);

        var badge = new PickerBadge(_palette, _existing is null ? "NEW COMMAND" : "EDITING COMMAND") { Anchor = AnchorStyles.Top | AnchorStyles.Right, Margin = new Padding(8, 10, 0, 0) };
        header.Controls.Add(badge, 2, 0);
        header.SetRowSpan(badge, 2);
        return header;
    }

    private Control BuildBody()
    {
        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0), Padding = new Padding(0), BackColor = _palette.WindowBackground };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 318));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var left = BuildLeftCard();
        left.Dock = DockStyle.Fill;
        left.Margin = new Padding(0, 0, 18, 0);
        body.Controls.Add(left, 0, 0);
        var right = BuildRightCard();
        right.Dock = DockStyle.Fill;
        right.Margin = new Padding(0);
        body.Controls.Add(right, 1, 0);
        return body;
    }

    private EditorCard BuildLeftCard()
    {
        var card = new EditorCard(_palette, "What you say") { Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(18, 14, 18, 14) };
        var layout = NewCardLayout();
        AddRow(layout, MakeCardTitle("What you say"));
        AddRow(layout, MakeCardCaption("The phrase you speak, plus any extra phrases."));
        AddRow(layout, MakeFieldLabel("Command phrase"));
        ConfigureBox(_phraseBox, "Command phrase", "e.g., open Brave, or my browser");
        AddRow(layout, _phraseBox);
        AddRow(layout, MakeHint("\"open Brave\" is stored as \"Brave\" and works with or without \"open\".", 32));
        AddRow(layout, MakeFieldLabel("Also accept"));
        ConfigureBox(_aliasesBox, "Also accept phrases", "Optional, comma-separated: my browser, brave browser");
        AddRow(layout, _aliasesBox);
        AddRow(layout, MakeHint("Optional extra phrases, comma-separated.", 20));
        AddRow(layout, new Panel { Height = 1, Dock = DockStyle.Fill, BackColor = _palette.Divider, Margin = new Padding(0, 12, 0, 10) });
        AddRow(layout, MakeSubTitle("Close & extras"));
        AddRow(layout, MakeCardCaption("Used when someone says \"close <phrase>\"."));
        AddRow(layout, MakeFieldLabel("Close process names"));
        ConfigureBox(_processesBox, "Close process names", "Optional: Discord, chrome");
        AddRow(layout, _processesBox);
        AddRow(layout, MakeHint("Optional for \"close <phrase>\". Filled in when you pick an app; edit if needed.", 32));
        AddFillRow(layout, new Panel { Dock = DockStyle.Fill, Margin = new Padding(0), BackColor = _palette.CardBackground });
        card.Controls.Add(layout);
        return card;
    }

    private EditorCard BuildRightCard()
    {
        var card = new EditorCard(_palette, "What it opens") { Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(18, 14, 16, 14) };
        var layout = NewCardLayout();
        AddRow(layout, MakeCardTitle("What it opens"));
        AddRow(layout, MakeCardCaption("Pick an app below, or type anything Windows can open."));
        AddRow(layout, MakeFieldLabel("Opens"));

        var targetRow = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0, 1, 0, 0), Padding = new Padding(0), BackColor = _palette.CardBackground };
        targetRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        targetRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        targetRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        ConfigureBox(_targetBox, "Open target", "App, shortcut, folder, URL, or shell target");
        _targetBox.Dock = DockStyle.Fill;
        _targetBox.Margin = new Padding(0, 2, 10, 0);
        var browseButton = new ModernButton { Text = "Browse...", Kind = ButtonKind.Secondary, Size = new Size(104, 42), Font = new Font("Segoe UI", 9F, FontStyle.Bold) };
        browseButton.AccessibleName = "Browse for an app or shortcut";
        browseButton.ApplyTheme(_palette, _palette.CardBackground);
        browseButton.Click += (_, _) => BrowseForTarget();
        targetRow.Controls.Add(_targetBox, 0, 0);
        targetRow.Controls.Add(browseButton, 1, 0);
        AddRow(layout, targetRow);
        AddRow(layout, MakeHint("An app, shortcut, folder, URL (https://...), or shell target (shell:AppsFolder\\...). Script files are not allowed.", 30));

        var findRow = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 0), Padding = new Padding(0), BackColor = _palette.CardBackground };
        findRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        findRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var findLabel = MakeFieldLabel("Find an installed app");
        findLabel.Margin = new Padding(0, 2, 0, 2);
        findRow.Controls.Add(findLabel, 0, 0);
        _appCountLabel = new Label { Text = string.Empty, AutoSize = true, Font = new Font("Segoe UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point), ForeColor = _palette.TextSecondary, BackColor = _palette.CardBackground, UseMnemonic = false, Margin = new Padding(0, 4, 2, 0) };
        findRow.Controls.Add(_appCountLabel, 1, 0);
        AddRow(layout, findRow);

        _searchBox.AccessibleName = "Search installed apps";
        _searchBox.PlaceholderText = "Search installed apps (e.g., brave, spotify, browser)";
        _searchBox.Font = new Font("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point);
        _searchBox.Height = 44;
        _searchBox.Dock = DockStyle.Fill;
        _searchBox.Margin = new Padding(0, 2, 0, 2);
        _searchBox.ApplyTheme(_palette, _palette.CardBackground);
        _searchBox.TextChanged += (_, _) => ReloadAppPicker();
        AddRow(layout, _searchBox);

        var chips = new FlowLayoutPanel { AutoSize = true, WrapContents = true, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0, 4, 0, 2), Padding = new Padding(0), BackColor = _palette.CardBackground };
        var allChip = CreateChip("All", "All", null);
        allChip.Click += (_, _) => SelectCategory(null);
        _categoryChips.Add(allChip);
        chips.Controls.Add(allChip);
        foreach (var category in AppCategories.DisplayOrder)
        {
            var captured = category;
            var chip = CreateChip(AppCategories.Label(captured), AppCategories.Label(captured), null);
            chip.Click += (_, _) => SelectCategory(captured);
            _categoryChips.Add(chip);
            chips.Controls.Add(chip);
        }
        AddRow(layout, chips);

        _listViewButton = CreateChip("List", "List view", "\uE8FD");
        _compactViewButton = CreateChip("Compact", "Compact view", "\uE8A9");
        _listViewButton.Click += (_, _) => SetCompactView(false);
        _compactViewButton.Click += (_, _) => SetCompactView(true);
        var viewButtons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0), Padding = new Padding(0), BackColor = _palette.CardBackground };
        viewButtons.Controls.Add(_listViewButton);
        viewButtons.Controls.Add(_compactViewButton);
        var viewRow = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 4), Padding = new Padding(0), BackColor = _palette.CardBackground };
        viewRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        viewRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        viewRow.Controls.Add(viewButtons, 0, 0);
        var viewCaption = new Label { Text = "Choose a view for the app picker", AutoSize = false, AutoEllipsis = true, Dock = DockStyle.Fill, Height = 28, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 8.25F, FontStyle.Regular, GraphicsUnit.Point), ForeColor = _palette.TextSecondary, BackColor = _palette.CardBackground, UseMnemonic = false, Margin = new Padding(8, 0, 2, 0) };
        viewRow.Controls.Add(viewCaption, 1, 0);
        AddRow(layout, viewRow);

        _appToolTip = new ToolTip();
        _appList.AccessibleName = "Installed apps";
        _appList.SetIconProvider(_icons);
        _appList.DisplayMember = nameof(InstalledAppChoice.Name);
        _appList.Dock = DockStyle.Fill;
        _appList.ApplyTheme(_palette, _palette.CardBackground);
        _appList.SelectedIndexChanged += (_, _) => OnAppSelected();
        _appList.HandleCreated += (_, _) => { NativeScrollBars.HideAndRepaint(_appList); SyncAppScrollBar(); };
        _appList.ScrollChanged += (_, _) => { NativeScrollBars.HideAndRepaint(_appList); SyncAppScrollBar(); };
        _appList.Resize += (_, _) => { NativeScrollBars.Hide(_appList); SyncAppScrollBar(); };
        _appScrollBar = new ModernScrollBar { Dock = DockStyle.Right, Width = 16, TabStop = false, Text = "Installed apps scroll", AccessibleName = "Installed apps scroll" };
        _appScrollBar.ApplyTheme(_palette, _palette.CardBackground);
        _appScrollBar.ValueChanged += (_, _) => ScrollAppsFromBar();
        _appListHost = new Panel { Dock = DockStyle.Fill, Height = 192, Padding = new Padding(1), BackColor = _palette.CardBorder, Margin = new Padding(0, 2, 0, 2), AccessibleName = "Installed apps list" };
        _appListHost.Resize += (_, _) => { ApplyRoundedRegion(_appListHost, 10f); NativeScrollBars.Hide(_appList); SyncAppScrollBar(); };
        _appListHost.Controls.Add(_appList);
        _appListHost.Controls.Add(_appScrollBar);
        _appScrollBar.BringToFront();
        AddRow(layout, _appListHost);

        _appPreview = new Label
        {
            Text = _installedApps.Count == 0 ? "No installed apps were found. Browse for an EXE or shortcut, or type what to open below." : "Pick an app to fill what it opens and its close process, or type what to open below.",
            AutoSize = false,
            Dock = DockStyle.Fill,
            Height = 20,
            AutoEllipsis = true,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = _palette.TextSecondary,
            BackColor = _palette.CardBackground,
            UseMnemonic = false,
            AccessibleName = "Selected app",
            Margin = new Padding(0, 4, 0, 0),
        };
        AddRow(layout, _appPreview);
        AddFillRow(layout, new Panel { Dock = DockStyle.Fill, Margin = new Padding(0), BackColor = _palette.CardBackground });
        card.Controls.Add(layout);
        return card;
    }

    private Control BuildFooter()
    {
        var footer = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 0), Padding = new Padding(0), BackColor = _palette.WindowBackground };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var hint = new Label
        {
            Text = "Nothing changes until you choose Save command.",
            AutoSize = false,
            Dock = DockStyle.Fill,
            Height = 38,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = _palette.TextSecondary,
            BackColor = _palette.WindowBackground,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 12, 0),
        };
        footer.Controls.Add(hint, 0, 0);

        _saveButton = new ModernButton { Text = "Save command", Kind = ButtonKind.Primary, Size = new Size(154, 40), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point), Margin = new Padding(10, 0, 0, 0) };
        _cancelButton = new ModernButton { Text = "Cancel", Kind = ButtonKind.Secondary, Size = new Size(104, 40), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point), DialogResult = DialogResult.Cancel, Margin = new Padding(0) };
        _saveButton.ApplyTheme(_palette, _palette.WindowBackground);
        _cancelButton.ApplyTheme(_palette, _palette.WindowBackground);
        _saveButton.Click += (_, _) => TrySave();
        _cancelButton.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        AcceptButton = _saveButton;
        CancelButton = _cancelButton;
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0), BackColor = _palette.WindowBackground };
        buttons.Controls.Add(_saveButton);
        buttons.Controls.Add(_cancelButton);
        footer.Controls.Add(buttons, 1, 0);
        return footer;
    }

    private static TableLayoutPanel NewCardLayout() => new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 0, Margin = new Padding(0), Padding = new Padding(0), BackColor = Color.Transparent };

    // ---- App picker ---------------------------------------------------------------------------------------------

    private PickerChipButton CreateChip(string text, string accessibleName, string? glyph)
    {
        var chip = new PickerChipButton(_palette, text, accessibleName, glyph);
        chip.ApplyTheme(_palette, _palette.CardBackground);
        return chip;
    }

    private void SelectCategory(AppCategory? category)
    {
        if (_selectedCategory == category) return;
        _selectedCategory = category;
        UpdateCategoryChips();
        ReloadAppPicker();
    }

    private void UpdateCategoryChips()
    {
        for (var index = 0; index < _categoryChips.Count; index++)
        {
            var category = index == 0 ? (AppCategory?)null : AppCategories.DisplayOrder[index - 1];
            _categoryChips[index].Selected = _selectedCategory == category;
        }
    }

    private void SetCompactView(bool compact)
    {
        if (_compactView == compact) return;
        _compactView = compact;
        UpdateViewToggle();
        _appList.Visible = !compact;
        if (compact)
        {
            var grid = EnsureAppGrid();
            grid.Visible = true;
            ReloadAppPicker();
            grid.Focus();
        }
        else
        {
            if (_appGrid is not null) _appGrid.Visible = false;
            ReloadAppPicker();
            _appList.Focus();
        }
    }

    private void UpdateViewToggle()
    {
        if (_listViewButton is null || _compactViewButton is null) return;
        _listViewButton.Selected = !_compactView;
        _compactViewButton.Selected = _compactView;
    }

    private CommandAppTileGrid EnsureAppGrid()
    {
        if (_appGrid is not null) return _appGrid;
        var grid = new CommandAppTileGrid { Dock = DockStyle.Fill, Margin = new Padding(0), Visible = false };
        grid.ApplyTheme(_palette, _palette.CardBackground);
        grid.SetIconProvider(_icons);
        grid.SetToolTip(_appToolTip);
        grid.SelectedAppChanged += (_, choice) => ApplySelectedApp(choice);
        grid.ScrollChanged += (_, _) => SyncAppScrollBar();
        grid.Resize += (_, _) => SyncAppScrollBar();
        _appGrid = grid;
        _appListHost?.Controls.Add(grid);
        _appScrollBar?.BringToFront();
        return grid;
    }

    /// <summary>Applies category filter + search, fills the active view (list or compact grid), and refreshes counts.</summary>
    private void ReloadAppPicker()
    {
        if (_appList is null || _appScrollBar is null) return;
        _updatingAppList = true;
        try
        {
            var query = _searchBox.Text;
            var results = AppCategories.Filter(_installedApps, _selectedCategory, query);
            // Only the un-filtered "All" view groups apps under category section headers; a category or a search is flat.
            var grouped = _selectedCategory is null && string.IsNullOrWhiteSpace(query);
            _appCountLabel.Text = results.Count == 1 ? "1 app" : results.Count + " apps";

            if (_compactView)
            {
                EnsureAppGrid().SetItems(results, grouped);
            }
            else
            {
                _appList.BeginUpdate();
                try
                {
                    _appList.Items.Clear();
                    if (grouped)
                    {
                        foreach (var group in AppCategories.Group(results))
                        {
                            _appList.Items.Add(new AppCategoryHeader(group.Category, group.Apps.Count));
                            foreach (var app in group.Apps) _appList.Items.Add(app);
                        }
                    }
                    else
                    {
                        foreach (var app in results) _appList.Items.Add(app);
                    }
                }
                finally
                {
                    _appList.EndUpdate();
                }
                if (_appList.Items.Count > 0) _appList.TopIndex = 0;
                NativeScrollBars.HideAndRepaint(_appList);
            }

            UpdateEmptyPreview(results.Count, query);
            SyncAppScrollBar();
        }
        finally
        {
            _updatingAppList = false;
        }
    }

    private void UpdateEmptyPreview(int count, string query)
    {
        if (count > 0) return;
        if (_installedApps.Count == 0)
        {
            _appPreview.Text = "No installed apps were found. Browse for an EXE or shortcut, or type what to open below.";
        }
        else if (!string.IsNullOrWhiteSpace(query))
        {
            var where = _selectedCategory is null ? string.Empty : " in " + AppCategories.Label(_selectedCategory.Value);
            _appPreview.Text = "No installed app matched \"" + Shorten(query.Trim(), 30) + "\"" + where + ". Try All or another category, or type what to open below.";
        }
        else if (_selectedCategory is not null)
        {
            _appPreview.Text = "No apps in " + AppCategories.Label(_selectedCategory.Value) + " yet. Choose All to see every installed app, or type what to open below.";
        }
    }

    private void SyncAppScrollBar()
    {
        if (_syncingAppScroll || _appScrollBar is null || _appScrollBar.IsDisposed) return;
        if (_compactView)
        {
            var grid = _appGrid;
            if (grid is null || grid.IsDisposed) return;
            var gridViewport = Math.Max(1, grid.ClientSize.Height);
            var gridTotal = Math.Max(gridViewport, grid.ContentHeight);
            var gridOffset = Math.Min(Math.Max(0, grid.ScrollOffset), Math.Max(0, gridTotal - gridViewport));
            _syncingAppScroll = true;
            try
            {
                _appScrollBar.SetRange(gridTotal, gridViewport);
                _appScrollBar.SetValue(gridOffset);
                grid.AccessibleDescription = grid.ItemCount == 0 ? "No installed apps" : "Showing " + grid.ItemCount + (grid.ItemCount == 1 ? " app" : " apps") + " in compact view";
            }
            finally
            {
                _syncingAppScroll = false;
            }
            return;
        }
        if (_appList.IsDisposed) return;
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
        if (_syncingAppScroll || _appScrollBar is null || _appScrollBar.IsDisposed) return;
        if (_compactView)
        {
            var grid = _appGrid;
            if (grid is null || grid.IsDisposed) return;
            _syncingAppScroll = true;
            try
            {
                grid.ScrollOffset = _appScrollBar.Value;
            }
            finally
            {
                _syncingAppScroll = false;
            }
            SyncAppScrollBar();
            return;
        }
        if (_appList.IsDisposed) return;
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
        if (_updatingAppList) return;
        var selected = _appList.SelectedItem;
        if (selected is AppCategoryHeader header)
        {
            _appPreview.Text = AppCategories.Label(header.Category) + (header.Count == 1 ? " · 1 app" : " · " + header.Count + " apps");
            return;
        }
        if (selected is InstalledAppChoice choice) ApplySelectedApp(choice);
    }

    private void ApplySelectedApp(InstalledAppChoice choice)
    {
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

    // ---- Save / validation ---------------------------------------------------------------------------------------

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

    // ---- Small layout helpers ------------------------------------------------------------------------------------

    private void ConfigureBox(ModernTextBox box, string accessibleName, string placeholder)
    {
        box.AccessibleName = accessibleName;
        box.PlaceholderText = placeholder;
        box.Font = new Font("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point);
        box.Height = 42;
        box.Margin = new Padding(0, 2, 0, 2);
        box.Dock = DockStyle.Fill;
        box.ApplyTheme(_palette, _palette.CardBackground);
    }

    private Label MakeCardTitle(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = new Font("Segoe UI", 12.5F, FontStyle.Bold, GraphicsUnit.Point),
        ForeColor = _palette.TextPrimary,
        BackColor = _palette.CardBackground,
        UseMnemonic = false,
        Margin = new Padding(0, 0, 0, 2),
    };

    private Label MakeSubTitle(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = new Font("Segoe UI", 10.5F, FontStyle.Bold, GraphicsUnit.Point),
        ForeColor = _palette.TextPrimary,
        BackColor = _palette.CardBackground,
        UseMnemonic = false,
        Margin = new Padding(0, 0, 0, 2),
    };

    private Label MakeCardCaption(string text) => new()
    {
        Text = text,
        AutoSize = false,
        AutoEllipsis = true,
        Dock = DockStyle.Fill,
        Height = 20,
        Font = new Font("Segoe UI", 8.75F, FontStyle.Regular, GraphicsUnit.Point),
        ForeColor = _palette.TextSecondary,
        BackColor = _palette.CardBackground,
        UseMnemonic = false,
        Margin = new Padding(0, 0, 0, 4),
    };

    private Label MakeFieldLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
        ForeColor = _palette.TextPrimary,
        BackColor = _palette.CardBackground,
        UseMnemonic = false,
        Margin = new Padding(0, 8, 0, 2),
    };

    private Label MakeHint(string text, int height) => new()
    {
        Text = text,
        AutoSize = false,
        Dock = DockStyle.Fill,
        Height = height,
        Font = new Font("Segoe UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point),
        ForeColor = _palette.TextSecondary,
        BackColor = _palette.CardBackground,
        UseMnemonic = false,
        Margin = new Padding(0, 0, 0, 2),
    };

    private static void AddRow(TableLayoutPanel table, Control control)
    {
        var row = table.RowCount;
        table.RowCount = row + 1;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(control, 0, row);
    }

    private static void AddFillRow(TableLayoutPanel table, Control control)
    {
        var row = table.RowCount;
        table.RowCount = row + 1;
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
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

    // ---- Header icon ---------------------------------------------------------------------------------------------

    private void PaintHeaderIcon(Graphics graphics, Rectangle bounds)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var tile = new RectangleF(bounds.X, bounds.Y + Math.Max(0, (bounds.Height - 46) / 2f), 46f, 46f);
        CommandIconVisual? visual = null;
        if (_existing is not null)
            visual = _icons is not null ? _icons.Resolve(_existing) : CommandIconVisual.FromChoice(AppIconResolver.Resolve(_existing, null));

        if (visual is { Kind: CommandIconKind.Application, Image: not null })
        {
            var fill = UiDrawing.Blend(_palette.WindowBackground, _palette.TextPrimary, _palette.IsDark ? 0.10 : 0.05);
            UiDrawing.FillRounded(graphics, tile, fill, 13f);
            UiDrawing.DrawRounded(graphics, new RectangleF(tile.X + 0.5f, tile.Y + 0.5f, tile.Width - 1f, tile.Height - 1f), UiDrawing.Blend(fill, _palette.TextPrimary, _palette.IsDark ? 0.16 : 0.10), 12.5f, 1f);
            var iconRect = new RectangleF(tile.X + (tile.Width - 30f) / 2f, tile.Y + (tile.Height - 30f) / 2f, 30f, 30f);
            var previousInterpolation = graphics.InterpolationMode;
            var previousOffset = graphics.PixelOffsetMode;
            try
            {
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.DrawImage(visual.Image, iconRect);
            }
            finally
            {
                graphics.InterpolationMode = previousInterpolation;
                graphics.PixelOffsetMode = previousOffset;
            }
            return;
        }

        var tint = UiDrawing.Blend(_palette.WindowBackground, _palette.Accent, _palette.IsDark ? 0.26 : 0.14);
        UiDrawing.FillRounded(graphics, tile, tint, 13f);
        UiDrawing.DrawRounded(graphics, new RectangleF(tile.X + 0.5f, tile.Y + 0.5f, tile.Width - 1f, tile.Height - 1f), UiDrawing.Blend(tint, _palette.Accent, 0.5), 12.5f, 1f);
        string text;
        Font font;
        if (visual is { Kind: CommandIconKind.Glyph })
        {
            text = AppIconResolver.GlyphCharacter(visual.Glyph).ToString();
            font = HeaderGlyphFont;
        }
        else if (visual is { Kind: CommandIconKind.Initial })
        {
            text = string.IsNullOrEmpty(visual.Initial) ? "?" : visual.Initial;
            font = HeaderInitialFont;
        }
        else
        {
            // Add command: a plus in the same accent tile as the semantic command icons.
            text = "\uE710";
            font = HeaderGlyphFont;
        }
        TextRenderer.DrawText(graphics, text, font, Rectangle.Round(tile), _palette.Accent,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }

    private static readonly Font HeaderGlyphFont = new("Segoe MDL2 Assets", 17F, FontStyle.Regular, GraphicsUnit.Point);
    private static readonly Font HeaderInitialFont = new("Segoe UI", 16F, FontStyle.Bold, GraphicsUnit.Point);

    // ---- Window behavior: modal, centered on the owner's current monitor, restored + focused + topmost -----------------

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowChrome.Apply(Handle, _palette);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        WindowState = FormWindowState.Normal;
        if (UiTestMode.Quiet)
        {
            Location = UiTestMode.Offscreen;
            return;
        }
        CenterOnOwnerMonitor();
    }

    /// <summary>
    /// Centers the dialog on the owner window's CURRENT monitor. StartPosition.CenterParent can land on the primary
    /// screen (or a stale monitor) when the main window is on a secondary display; an explicit owner-screen clamp keeps
    /// the editor unmistakably in front of the window it belongs to.
    /// </summary>
    private void CenterOnOwnerMonitor()
    {
        var owner = Owner;
        Rectangle area;
        var width = Math.Max(Width, 320);
        var height = Math.Max(Height, 240);
        if (owner is not null && !owner.IsDisposed && owner.Visible)
        {
            area = Screen.FromControl(owner).WorkingArea;
            var x = owner.Left + (owner.Width - width) / 2;
            var y = owner.Top + (owner.Height - height) / 2;
            x = Math.Max(area.Left + 8, Math.Min(x, area.Right - width - 8));
            y = Math.Max(area.Top + 8, Math.Min(y, area.Bottom - height - 8));
            Location = new Point(x, y);
            return;
        }
        area = Screen.PrimaryScreen?.WorkingArea ?? Screen.FromControl(this).WorkingArea;
        Location = new Point(area.Left + Math.Max(8, (area.Width - width) / 2), area.Top + Math.Max(8, (area.Height - height) / 2));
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
        WindowState = FormWindowState.Normal;
        if (!UiTestMode.Quiet)
        {
            // It is a modal window, not an inline panel: bring it to the front of its owner and focus the first field.
            Activate();
            BringToFront();
        }
        _phraseBox.Focus();
        if (_existing is not null) _phraseBox.SelectAll();
    }

    // ---- Small self-painted editor parts -------------------------------------------------------------------------

    /// <summary>Rounded section card painted over the dialog's window background (distinct from the Commands page cards).</summary>
    private sealed class EditorCard : Panel
    {
        private readonly ThemePalette _palette;

        public EditorCard(ThemePalette palette, string accessibleName)
        {
            _palette = palette;
            AccessibleName = accessibleName;
            AccessibleRole = AccessibleRole.Grouping;
            BackColor = palette.WindowBackground;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(_palette.WindowBackground);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 1f));
            using (var fill = new SolidBrush(_palette.CardBackground))
            using (var path = UiDrawing.RoundedRect(bounds, 16f))
                graphics.FillPath(fill, path);
            using var pen = new Pen(_palette.CardBorder, 1f);
            using var outline = UiDrawing.RoundedRect(bounds, 16f);
            graphics.DrawPath(pen, outline);
        }
    }

    /// <summary>Small accent pill used for the "NEW COMMAND" / "EDITING COMMAND" header badge.</summary>
    private sealed class PickerBadge : Control
    {
        private readonly ThemePalette _palette;

        public PickerBadge(ThemePalette palette, string text)
        {
            _palette = palette;
            Text = text;
            AccessibleName = text;
            AccessibleRole = AccessibleRole.StaticText;
            TabStop = false;
            Font = new Font("Segoe UI", 7.5F, FontStyle.Bold, GraphicsUnit.Point);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            var width = TextRenderer.MeasureText(text, Font).Width + 24;
            Size = new Size(Math.Max(70, width), 26);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(_palette.WindowBackground);
            var bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            var fill = UiDrawing.Blend(_palette.WindowBackground, _palette.Accent, _palette.IsDark ? 0.20 : 0.10);
            UiDrawing.FillRounded(graphics, bounds, fill, Height / 2f);
            UiDrawing.DrawRounded(graphics, bounds, UiDrawing.Blend(fill, _palette.Accent, 0.5), Height / 2f - 0.5f, 1f);
            TextRenderer.DrawText(graphics, Text, Font, new Rectangle(0, 0, Width, Height), _palette.Accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>Pill-shaped category / view toggle chip: selected = accent tint, hover/pressed/focus feedback, button accessibility.</summary>
    private sealed class PickerChipButton : Button
    {
        private static readonly Font ChipGlyphFont = new("Segoe MDL2 Assets", 10F, FontStyle.Regular, GraphicsUnit.Point);
        private readonly ThemePalette _palette;
        private readonly string? _glyph;
        private bool _selected;
        private bool _hovered;
        private bool _pressed;

        public PickerChipButton(ThemePalette palette, string text, string accessibleName, string? glyph)
        {
            _palette = palette;
            _glyph = glyph;
            Text = text;
            AccessibleName = accessibleName;
            Font = new Font("Segoe UI", 8.25F, FontStyle.Bold, GraphicsUnit.Point);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            TabStop = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            var textWidth = TextRenderer.MeasureText(text, Font).Width;
            Width = textWidth + (glyph is null ? 12 : 30);
            Height = 28;
            Margin = new Padding(0, 0, 3, 6);
            BackColor = palette.CardBackground;
        }

        public bool Selected
        {
            get => _selected;
            set
            {
                if (_selected == value) return;
                _selected = value;
                Invalidate();
            }
        }

        public void ApplyTheme(ThemePalette palette, Color surface) { BackColor = surface; Invalidate(); }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; _pressed = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _pressed = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var palette = _palette;
            var graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(BackColor);
            var bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Color fill;
            Color border;
            Color fore;
            if (_selected)
            {
                fill = UiDrawing.Blend(palette.CardBackground, palette.Accent, palette.IsDark ? 0.24 : 0.13);
                border = UiDrawing.Blend(fill, palette.Accent, 0.55);
                fore = palette.Accent;
            }
            else if (_pressed)
            {
                fill = palette.SelectedBackground;
                border = UiDrawing.Blend(palette.SelectedBackground, palette.Accent, 0.35);
                fore = palette.TextPrimary;
            }
            else if (_hovered)
            {
                fill = palette.HoverBackground;
                border = palette.CardBorder;
                fore = palette.TextPrimary;
            }
            else
            {
                fill = UiDrawing.Blend(palette.CardBackground, palette.TextPrimary, palette.IsDark ? 0.025 : 0.02);
                border = palette.CardBorder;
                fore = palette.TextSecondary;
            }
            UiDrawing.FillRounded(graphics, bounds, fill, Height / 2f);
            UiDrawing.DrawRounded(graphics, bounds, Focused ? UiDrawing.Blend(border, palette.Accent, 0.6) : border, Height / 2f - 0.5f, 1f);
            var x = 8;
            if (!string.IsNullOrEmpty(_glyph))
            {
                TextRenderer.DrawText(graphics, _glyph, ChipGlyphFont, new Rectangle(x, 0, 16, Height), fore,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                x += 18;
            }
            TextRenderer.DrawText(graphics, Text, Font, new Rectangle(x, 0, Math.Max(0, Width - x - 4), Height), fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }
}
