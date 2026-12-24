using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Pro "Command profiles &amp; backup" dialog. Lets the user save the current command mappings as a named
/// profile, apply or delete a saved profile, and export/import a portable JSON backup of their command
/// customisation. Apply and Import replace applications.json, so they ask for confirmation first and set
/// <see cref="CommandsChanged"/> so the owner can refresh the Commands page after the dialog closes.
///
/// Automation seams: when HEXVOICE_E2E_BACKUP_EXPORT_PATH / HEXVOICE_E2E_BACKUP_IMPORT_PATH are set the
/// matching file picker is skipped and that path is used. Confirmation dialogs still appear; the success
/// path is logged as PRO_BACKUP_EXPORTED path=... files=... and PRO_BACKUP_IMPORTED path=... files=...
/// (never the file contents).
/// </summary>
public sealed class ProProfilesDialog : Form
{
    /// <summary>Test seam: path used for Export without showing a SaveFileDialog.</summary>
    public const string BackupExportPathVariable = "HEXVOICE_E2E_BACKUP_EXPORT_PATH";

    /// <summary>Test seam: path used for Import without showing an OpenFileDialog.</summary>
    public const string BackupImportPathVariable = "HEXVOICE_E2E_BACKUP_IMPORT_PATH";

    private enum MessageTone
    {
        Info,
        Success,
        Error,
    }

    private readonly IWin32Window _owner;
    private readonly ThemePalette _palette;
    private readonly ModernListBox _profilesList = new();
    private readonly ModernScrollBar _profilesScrollBar = new();
    private readonly ModernTextBox _nameBox = new();
    private readonly ModernButton _saveButton;
    private readonly ModernButton _applyButton;
    private readonly ModernButton _deleteButton;
    private readonly ModernButton _exportButton;
    private readonly ModernButton _importButton;
    private readonly ModernButton _closeButton;
    private readonly Label _currentLabel;
    private readonly Label _profilesDetailsLabel;
    private readonly Label _profilesMessageLabel;
    private readonly Label _backupMessageLabel;
    private readonly TableLayoutPanel _contentPanel;
    private readonly Control _footerPanel;

    private IReadOnlyList<CommandProfile> _profiles = Array.Empty<CommandProfile>();
    private string? _profilesLoadError;
    private bool _currentConfigValid;
    private int _currentCommandCount;
    private bool _refreshing;
    private bool _syncingScroll;
    private int _minimumClientHeight = 690;

    /// <summary>True when Apply or Import replaced applications.json, so the caller should refresh its commands list.</summary>
    public bool CommandsChanged { get; private set; }

    public ProProfilesDialog(IWin32Window owner, ThemePalette palette)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(palette);
        _owner = owner;
        _palette = palette;

        Text = "Command profiles & backup - " + AppInfo.Name;
        AccessibleName = "Command profiles and backup";
        AccessibleDescription = "Save and apply named command profiles, or export and import a command backup.";
        Icon = BrandAssets.LoadAppIcon() ?? SystemIcons.Application;
        Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = FormStartPosition.CenterParent;
        TopMost = true;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        BackColor = palette.WindowBackground;
        ForeColor = palette.TextPrimary;
        ClientSize = new Size(724, 690);
        if (UiTestMode.Quiet)
        {
            StartPosition = FormStartPosition.Manual;
            Location = UiTestMode.Offscreen;
            ShowInTaskbar = false;
        }

        _currentLabel = MakeLabel(string.Empty, 9F, FontStyle.Regular, palette.TextSecondary, palette.CardBackground, 634);
        _profilesDetailsLabel = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, palette.TextSecondary, palette.CardBackground, 634);
        _profilesMessageLabel = MakeLabel(string.Empty, 9F, FontStyle.Regular, palette.TextSecondary, palette.CardBackground, 348);
        _backupMessageLabel = MakeLabel(string.Empty, 9F, FontStyle.Regular, palette.TextSecondary, palette.CardBackground, 634);
        _profilesMessageLabel.Visible = false;
        _backupMessageLabel.Visible = false;

        _saveButton = MakeButton(palette, "Save current commands as profile", ButtonKind.Primary, new Size(248, 42), palette.CardBackground);
        _applyButton = MakeButton(palette, "Apply profile", ButtonKind.Secondary, new Size(128, 40), palette.CardBackground);
        _deleteButton = MakeButton(palette, "Delete profile", ButtonKind.DangerSubtle, new Size(134, 40), palette.CardBackground);
        _exportButton = MakeButton(palette, "Export backup...", ButtonKind.Secondary, new Size(150, 40), palette.CardBackground);
        _importButton = MakeButton(palette, "Import backup...", ButtonKind.Secondary, new Size(150, 40), palette.CardBackground);
        _closeButton = MakeButton(palette, "Close", ButtonKind.Primary, new Size(112, 40), palette.WindowBackground);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = palette.WindowBackground,
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 4));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(CreateAccentStrip(), 0, 0);

        // The cards live in a body above a fixed footer. The dialog grows (up to the screen) when a long
        // message needs more room, so an error can never push the Close button off the dialog.
        var body = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = palette.WindowBackground,
        };
        var content = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 3,
            Dock = DockStyle.Top,
            Margin = new Padding(0),
            Padding = new Padding(26, 12, 26, 10),
            BackColor = palette.WindowBackground,
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.Controls.Add(BuildHeader(), 0, 0);
        content.Controls.Add(BuildProfilesCard(), 0, 1);
        content.Controls.Add(BuildBackupCard(), 0, 2);
        _contentPanel = content;
        body.Controls.Add(content);
        root.Controls.Add(body, 0, 1);
        _footerPanel = BuildFooter();
        root.Controls.Add(_footerPanel, 0, 2);
        Controls.Add(root);

        Reload();
        FitToContent();
    }

    // ---- Public dialog plumbing --------------------------------------------------------------------------------

    /// <summary>Shows the dialog with the owner supplied to the constructor (so CenterParent works).</summary>
    public new DialogResult ShowDialog() => base.ShowDialog(_owner);

    /// <summary>Shows the dialog with an explicit owner, falling back to the owner supplied to the constructor.</summary>
    public new DialogResult ShowDialog(IWin32Window? owner) => base.ShowDialog(owner ?? _owner);

    // ---- Layout ------------------------------------------------------------------------------------------------

    private Control CreateAccentStrip()
    {
        var strip = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = _palette.WindowBackground,
            TabStop = false,
            AccessibleRole = AccessibleRole.StaticText,
            AccessibleName = string.Empty,
        };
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
            ColumnCount = 2,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 10),
            Padding = new Padding(0),
            BackColor = _palette.WindowBackground,
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 66));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var brand = BrandAssets.LoadBrandImage();
        var icon = new PictureBox
        {
            Image = brand,
            Size = new Size(50, 50),
            SizeMode = PictureBoxSizeMode.Zoom,
            Margin = new Padding(0, 2, 16, 0),
            BackColor = _palette.WindowBackground,
            TabStop = false,
            AccessibleRole = AccessibleRole.Graphic,
            AccessibleName = "Hex Voice Assistant",
        };
        header.Controls.Add(icon, 0, 0);
        header.SetRowSpan(icon, 2);

        var title = MakeLabel("Command profiles & backup", 17F, FontStyle.Bold, _palette.TextPrimary, _palette.WindowBackground, 600);
        title.Margin = new Padding(0, 0, 0, 2);
        var subtitle = MakeLabel("Save named snapshots of your commands, restore them when needed, or move your customisations to another PC.", 9.25F, FontStyle.Regular, _palette.TextSecondary, _palette.WindowBackground, 600);
        header.Controls.Add(title, 1, 0);
        header.Controls.Add(subtitle, 1, 1);
        return header;
    }

    private Control BuildProfilesCard()
    {
        var surface = _palette.CardBackground;
        var card = new SectionCard
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(16, 12, 16, 14),
            Margin = new Padding(0),
            BackColor = _palette.WindowBackground,
        };
        card.ApplyTheme(_palette, _palette.WindowBackground);
        var layout = NewCardLayout(surface);

        AddRow(layout, MakeLabel("Command profiles", 11.5F, FontStyle.Bold, _palette.TextPrimary, surface));

        _currentLabel.Margin = new Padding(0, 1, 0, 2);
        AddRow(layout, _currentLabel);

        _profilesList.AccessibleName = "Saved command profiles";
        _profilesList.Name = "SavedProfilesList";
        _profilesList.IntegralHeight = false;
        _profilesList.Dock = DockStyle.Fill;
        _profilesList.ApplyTheme(_palette, surface);
        _profilesList.SelectedIndexChanged += OnProfileSelectionChanged;
        _profilesList.HandleCreated += (_, _) => { NativeScrollBars.HideAndRepaint(_profilesList); SyncScrollBar(); };
        _profilesList.ScrollChanged += (_, _) => { NativeScrollBars.HideAndRepaint(_profilesList); SyncScrollBar(); };
        _profilesList.Resize += (_, _) => { NativeScrollBars.Hide(_profilesList); SyncScrollBar(); };

        _profilesScrollBar.Dock = DockStyle.Right;
        _profilesScrollBar.Width = 14;
        _profilesScrollBar.TabStop = false;
        _profilesScrollBar.Text = "Saved profiles scroll";
        _profilesScrollBar.AccessibleName = "Saved profiles scroll";
        _profilesScrollBar.Visible = false;
        _profilesScrollBar.ApplyTheme(_palette, surface);
        _profilesScrollBar.ValueChanged += (_, _) => ScrollProfilesFromBar();

        var listHost = new Panel
        {
            Dock = DockStyle.Fill,
            Height = 130,
            Padding = new Padding(1),
            BackColor = _palette.CardBorder,
            Margin = new Padding(0, 6, 0, 0),
        };
        listHost.Resize += (_, _) => { NativeScrollBars.Hide(_profilesList); SyncScrollBar(); };
        listHost.Controls.Add(_profilesScrollBar);
        listHost.Controls.Add(_profilesList);
        AddRow(layout, listHost);

        _profilesDetailsLabel.Margin = new Padding(0, 5, 0, 2);
        AddRow(layout, _profilesDetailsLabel);

        var nameCaption = MakeLabel("Profile name", 8.75F, FontStyle.Bold, _palette.TextSecondary, surface);
        nameCaption.Margin = new Padding(0, 5, 0, 3);
        AddRow(layout, nameCaption);

        _nameBox.Name = "ProfileNameBox";
        _nameBox.AccessibleName = "Profile name";
        _nameBox.PlaceholderText = "e.g. Work, Gaming, Laptop";
        _nameBox.MaxLength = CommandProfileStore.MaxNameLength;
        _nameBox.Font = new Font("Segoe UI", 10F, FontStyle.Regular, GraphicsUnit.Point);
        _nameBox.Dock = DockStyle.Fill;
        _nameBox.Height = 42;
        _nameBox.Margin = new Padding(0, 0, 10, 0);
        _nameBox.ApplyTheme(_palette, surface);
        _nameBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                SaveProfile();
            }
        };
        _saveButton.Margin = new Padding(0);
        _saveButton.Click += (_, _) => SaveProfile();

        var nameRow = new TableLayoutPanel
        {
            AutoSize = true,
            ColumnCount = 2,
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = surface,
        };
        nameRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        nameRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        nameRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        nameRow.Controls.Add(_nameBox, 0, 0);
        nameRow.Controls.Add(_saveButton, 1, 0);
        AddRow(layout, nameRow);

        _applyButton.Click += (_, _) => ApplySelected();
        _deleteButton.Click += (_, _) => DeleteSelected();
        _deleteButton.Margin = new Padding(8, 0, 0, 0);
        _profilesMessageLabel.Margin = new Padding(0, 7, 12, 0);
        _profilesMessageLabel.Anchor = AnchorStyles.Left | AnchorStyles.Top;

        var actions = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = surface,
        };
        actions.Controls.Add(_applyButton);
        actions.Controls.Add(_deleteButton);
        actions.Anchor = AnchorStyles.Right | AnchorStyles.Top;

        var actionRow = new TableLayoutPanel
        {
            AutoSize = true,
            ColumnCount = 2,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 6, 0, 0),
            Padding = new Padding(0),
            BackColor = surface,
        };
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        actionRow.Controls.Add(_profilesMessageLabel, 0, 0);
        actionRow.Controls.Add(actions, 1, 0);
        AddRow(layout, actionRow);

        card.Controls.Add(layout);
        return card;
    }

    private Control BuildBackupCard()
    {
        var surface = _palette.CardBackground;
        var card = new SectionCard
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(16, 12, 16, 14),
            Margin = new Padding(0, 12, 0, 0),
            BackColor = _palette.WindowBackground,
        };
        card.ApplyTheme(_palette, _palette.WindowBackground);
        var layout = NewCardLayout(surface);

        AddRow(layout, MakeLabel("Backup & restore", 11.5F, FontStyle.Bold, _palette.TextPrimary, surface));
        var caption = MakeLabel(
            "Export your commands, saved profiles, routines, and alerts to one portable JSON file. App settings, logs, history, and secrets are never included. Import replaces only the files the backup includes and makes a safety copy first.",
            9F, FontStyle.Regular, _palette.TextSecondary, surface, 634);
        caption.Margin = new Padding(0, 2, 0, 7);
        AddRow(layout, caption);

        _exportButton.Click += (_, _) => ExportBackup();
        _importButton.Click += (_, _) => ImportBackup();
        _importButton.Margin = new Padding(8, 0, 0, 0);
        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = surface,
        };
        buttons.Controls.Add(_exportButton);
        buttons.Controls.Add(_importButton);
        AddRow(layout, buttons);

        _backupMessageLabel.Margin = new Padding(0, 6, 0, 0);
        AddRow(layout, _backupMessageLabel);

        card.Controls.Add(layout);
        return card;
    }

    private Control BuildFooter()
    {
        var footer = new TableLayoutPanel
        {
            AutoSize = true,
            ColumnCount = 2,
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Padding = new Padding(26, 8, 26, 16),
            BackColor = _palette.WindowBackground,
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var hint = MakeLabel("Apply and import ask before replacing your current commands.", 8.5F, FontStyle.Regular, _palette.TextSecondary, _palette.WindowBackground, 480);
        hint.Margin = new Padding(0, 0, 12, 0);
        hint.Anchor = AnchorStyles.Left;
        footer.Controls.Add(hint, 0, 0);

        _closeButton.Click += (_, _) =>
        {
            DialogResult = DialogResult.OK;
            Close();
        };
        footer.Controls.Add(_closeButton, 1, 0);
        CancelButton = _closeButton;
        return footer;
    }

    private TableLayoutPanel NewCardLayout(Color surface)
    {
        var layout = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = surface,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return layout;
    }

    private static void AddRow(TableLayoutPanel layout, Control control)
    {
        var row = layout.RowCount;
        layout.RowCount = row + 1;
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(control, 0, row);
    }

    private static Label MakeLabel(string text, float size, FontStyle style, Color color, Color background, int maxWidth = 600) =>
        new()
        {
            Text = text,
            AutoSize = true,
            MaximumSize = new Size(maxWidth, 0),
            Font = new Font("Segoe UI", size, style),
            ForeColor = color,
            BackColor = background,
            UseMnemonic = false,
            Margin = new Padding(0, 1, 0, 1),
        };

    private static ModernButton MakeButton(ThemePalette palette, string text, ButtonKind kind, Size size, Color surface)
    {
        var button = new ModernButton
        {
            Text = text,
            AccessibleName = text,
            Kind = kind,
            Size = size,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
            Margin = new Padding(0),
        };
        button.ApplyTheme(palette, surface);
        return button;
    }

    // ---- State / refresh ---------------------------------------------------------------------------------------

    private CommandProfile? SelectedProfile()
    {
        var index = _profilesList.SelectedIndex;
        return index >= 0 && index < _profiles.Count ? _profiles[index] : null;
    }

    private void OnProfileSelectionChanged(object? sender, EventArgs e)
    {
        if (_refreshing) return;
        UpdateSelectionUi();
    }

    private void Reload(string? selectName = null)
    {
        _refreshing = true;
        try
        {
            var wanted = selectName ?? SelectedProfile()?.Name;
            _profilesLoadError = null;
            try
            {
                _profiles = CommandProfileStore.List();
            }
            catch (InvalidDataException ex)
            {
                _profiles = Array.Empty<CommandProfile>();
                _profilesLoadError = ex.Message;
            }

            _profilesList.BeginUpdate();
            try
            {
                _profilesList.Items.Clear();
                foreach (var profile in _profiles) _profilesList.Items.Add(profile.Name);
            }
            finally
            {
                _profilesList.EndUpdate();
            }

            var index = -1;
            if (!string.IsNullOrEmpty(wanted))
            {
                for (var i = 0; i < _profiles.Count; i++)
                {
                    if (string.Equals(_profiles[i].Name, wanted, StringComparison.OrdinalIgnoreCase))
                    {
                        index = i;
                        break;
                    }
                }
            }
            if (index < 0 && _profiles.Count > 0) index = 0;
            _profilesList.SelectedIndex = index;
            EnsureSelectedVisible();
            ReloadCurrentCommands();

            if (_profilesLoadError is not null)
                ShowProfilesMessage("Saved profiles could not be loaded: " + _profilesLoadError, MessageTone.Error);
            else if (_profiles.Count == 0)
                ShowProfilesMessage(string.Empty, MessageTone.Info);
            UpdateSelectionUi();
        }
        finally
        {
            _refreshing = false;
        }
        SyncScrollBar();
        UpdateButtons();
    }

    private void ReloadCurrentCommands()
    {
        try
        {
            var config = ConfigStore.LoadConfig();
            var catalog = new AppCatalog(config);
            _currentConfigValid = true;
            _currentCommandCount = catalog.Entries.Count;
            var aliasCount = catalog.Entries.Sum(entry => entry.Aliases.Count);
            var processCount = catalog.Entries.Sum(entry => entry.ProcessNames.Count);
            _currentLabel.Text = "Current commands: " + FormatCounts(_currentCommandCount, aliasCount, processCount);
            _currentLabel.ForeColor = _palette.TextSecondary;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or NullReferenceException or ArgumentException or NotSupportedException)
        {
            _currentConfigValid = false;
            _currentCommandCount = 0;
            _currentLabel.Text = "Current commands: could not be read — " + ex.Message;
            _currentLabel.ForeColor = _palette.Danger;
        }
    }

    private void UpdateSelectionUi()
    {
        var selected = SelectedProfile();
        if (selected is not null)
        {
            _profilesDetailsLabel.Text = "Selected: " + FormatCounts(selected.CommandCount, selected.AliasCount, selected.ProcessCount) +
                "  ·  saved " + FormatSavedAt(selected.SavedAtUtc);
        }
        else if (_profilesLoadError is not null)
        {
        _profilesDetailsLabel.Text = "The saved command profiles are damaged. Nothing was changed. Close and reopen this dialog to try again.";
        }
        else if (_profiles.Count == 0)
        {
            _profilesDetailsLabel.Text = "No saved profiles yet. Type a name below and save your current commands.";
        }
        else
        {
            _profilesDetailsLabel.Text = "Select a saved profile to see its commands.";
        }
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        _saveButton.Enabled = _currentConfigValid;
        var selected = SelectedProfile() is not null;
        _applyButton.Enabled = selected;
        _deleteButton.Enabled = selected;
    }

    private void ShowProfilesMessage(string text, MessageTone tone)
    {
        _profilesMessageLabel.Text = text;
        _profilesMessageLabel.ForeColor = ToneColor(tone);
        _profilesMessageLabel.Visible = text.Length > 0;
        FitToContent();
    }

    private void ShowBackupMessage(string text, MessageTone tone)
    {
        _backupMessageLabel.Text = text;
        _backupMessageLabel.ForeColor = ToneColor(tone);
        _backupMessageLabel.Visible = text.Length > 0;
        FitToContent();
    }

    /// <summary>
    /// Grows (or shrinks) the fixed dialog to fit its content and the fixed footer. Never shrinks below the
    /// normal design height and never grows beyond the current screen's working area.
    /// </summary>
    private void FitToContent()
    {
        if (_contentPanel is null || _footerPanel is null) return;
        var needed = 4 + _contentPanel.PreferredSize.Height + _footerPanel.PreferredSize.Height;
        var minimum = Math.Max(690, _minimumClientHeight);
        var maximum = minimum;
        try
        {
            var screen = Screen.FromControl(this);
            maximum = Math.Max(minimum, screen.WorkingArea.Height - 70);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            maximum = minimum;
        }
        var height = Math.Clamp(needed, minimum, maximum);
        if (ClientSize.Height != height) ClientSize = new Size(ClientSize.Width, height);
    }

    private Color ToneColor(MessageTone tone) => tone switch
    {
        MessageTone.Error => _palette.Danger,
        MessageTone.Success => _palette.Success,
        _ => _palette.TextSecondary,
    };

    private void EnsureSelectedVisible()
    {
        var selected = _profilesList.SelectedIndex;
        if (selected < 0) return;
        var itemHeight = Math.Max(1, _profilesList.ItemHeight);
        var visible = Math.Max(1, Math.Max(1, _profilesList.ClientSize.Height) / itemHeight);
        if (selected < _profilesList.TopIndex) _profilesList.TopIndex = selected;
        else if (selected >= _profilesList.TopIndex + visible) _profilesList.TopIndex = Math.Max(0, selected - visible + 1);
    }

    private void SyncScrollBar()
    {
        if (_syncingScroll || _profilesScrollBar.IsDisposed || _profilesList.IsDisposed) return;
        NativeScrollBars.Hide(_profilesList);
        var itemHeight = Math.Max(1, _profilesList.ItemHeight);
        var items = _profilesList.Items.Count;
        var viewport = Math.Max(1, _profilesList.ClientSize.Height);
        var visible = Math.Max(1, viewport / itemHeight);
        var maxTop = Math.Max(0, items - visible);
        var top = Math.Clamp(_profilesList.TopIndex, 0, maxTop);
        var maxScroll = maxTop * itemHeight;
        _syncingScroll = true;
        try
        {
            _profilesScrollBar.SetRange(maxScroll + viewport, viewport);
            _profilesScrollBar.SetValue(top * itemHeight);
            _profilesScrollBar.Visible = items > visible;
        }
        finally
        {
            _syncingScroll = false;
        }
    }

    private void ScrollProfilesFromBar()
    {
        if (_syncingScroll || _profilesScrollBar.IsDisposed || _profilesList.IsDisposed) return;
        var itemHeight = Math.Max(1, _profilesList.ItemHeight);
        var items = _profilesList.Items.Count;
        var visible = Math.Max(1, Math.Max(1, _profilesList.ClientSize.Height) / itemHeight);
        var maxTop = Math.Max(0, items - visible);
        var top = Math.Clamp(_profilesScrollBar.Value / itemHeight, 0, maxTop);
        _syncingScroll = true;
        try
        {
            if (_profilesList.TopIndex != top) _profilesList.TopIndex = top;
            NativeScrollBars.HideAndRepaint(_profilesList);
        }
        finally
        {
            _syncingScroll = false;
        }
        SyncScrollBar();
    }

    // ---- Profile actions ---------------------------------------------------------------------------------------

    /// <summary>Handles "Save current commands as profile" (asks before replacing an existing name).</summary>
    internal void SaveProfile()
    {
        var raw = _nameBox.Text;
        if (!CommandProfileStore.TryNormalizeName(raw, out var name, out var nameError))
        {
            ShowProfilesMessage(nameError, MessageTone.Error);
            _nameBox.Focus();
            return;
        }
        if (!_currentConfigValid)
        {
        ShowProfilesMessage("Your current commands could not be read, so there is nothing to save. Close this dialog, restore the default commands on the Commands page if needed, then try again.", MessageTone.Error);
            return;
        }

        var existing = _profiles.FirstOrDefault(profile => string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase));
        var overwrite = false;
        if (existing is not null)
        {
            using var confirm = new ConfirmActionDialog(
                _palette,
                "Replace command profile?",
                $"A profile named '{existing.Name}' already exists. Replacing it overwrites its saved commands with your current {Plural(_currentCommandCount, "command", "commands")}.",
                "Replace profile");
            if (confirm.ShowDialog(this) != DialogResult.OK) return;
            overwrite = true;
        }

        try
        {
            var saved = CommandProfileStore.SaveCurrentAs(name, overwrite);
            _nameBox.Text = string.Empty;
            Reload(saved.Name);
            ShowProfilesMessage($"Saved '{saved.Name}' — {FormatCounts(saved.CommandCount, saved.AliasCount, saved.ProcessCount)}.", MessageTone.Success);
            AppLog.Info($"PRO_PROFILE_SAVED name={saved.Name} commands={saved.CommandCount}");
        }
        catch (Exception ex) when (IsRecoverable(ex))
        {
            AppLog.Warn("PRO_PROFILE_SAVE_FAILED: " + ex.Message);
            ShowProfilesMessage("Could not save profile: " + ex.Message, MessageTone.Error);
        }
    }

    private void ApplySelected()
    {
        var profile = SelectedProfile();
        if (profile is null)
        {
            ShowProfilesMessage("Select a saved profile first.", MessageTone.Error);
            return;
        }

        using (var confirm = new ConfirmActionDialog(
            _palette,
            "Apply command profile?",
            $"Apply '{profile.Name}'? This replaces your current command mappings with the {Plural(profile.CommandCount, "command", "commands")} saved in this profile. Save your current commands as a profile first if you want to keep them.",
            "Apply profile"))
        {
            if (confirm.ShowDialog(this) != DialogResult.OK) return;
        }

        var before = TryReadApplications();
        try
        {
            var result = CommandProfileStore.Apply(profile.Name);
            CommandsChanged = true;
            Reload(result.Name);
            ShowProfilesMessage($"Applied '{result.Name}' — {FormatCounts(result.CommandCount, result.AliasCount, result.ProcessCount)}.", MessageTone.Success);
            AppLog.Info($"PRO_PROFILE_APPLIED name={result.Name} commands={result.CommandCount} aliases={result.AliasCount} processes={result.ProcessCount}");
        }
        catch (Exception ex) when (IsRecoverable(ex))
        {
            if (!BytesEqual(before, TryReadApplications())) CommandsChanged = true;
            AppLog.Warn("PRO_PROFILE_APPLY_FAILED: " + ex.Message);
            Reload(profile.Name);
            ShowProfilesMessage("Could not apply profile: " + ex.Message, MessageTone.Error);
        }
    }

    private void DeleteSelected()
    {
        var profile = SelectedProfile();
        if (profile is null)
        {
            ShowProfilesMessage("Select a saved profile first.", MessageTone.Error);
            return;
        }

        using (var confirm = new ConfirmActionDialog(
            _palette,
            "Delete command profile?",
            $"Delete '{profile.Name}'? This removes the saved snapshot only. Your current commands are not changed.",
            "Delete profile"))
        {
            if (confirm.ShowDialog(this) != DialogResult.OK) return;
        }

        try
        {
            var deleted = CommandProfileStore.Delete(profile.Name);
            if (!deleted)
            {
                Reload(null);
                ShowProfilesMessage($"No saved profile named '{profile.Name}' was found.", MessageTone.Error);
                return;
            }
            Reload(null);
            ShowProfilesMessage($"Deleted '{profile.Name}'. Your current commands were not changed.", MessageTone.Success);
            AppLog.Info($"PRO_PROFILE_DELETED name={profile.Name}");
        }
        catch (Exception ex) when (IsRecoverable(ex))
        {
            AppLog.Warn("PRO_PROFILE_DELETE_FAILED: " + ex.Message);
            ShowProfilesMessage("Could not delete profile: " + ex.Message, MessageTone.Error);
        }
    }

    // ---- Backup actions ----------------------------------------------------------------------------------------

    /// <summary>Resolves the export path from HEXVOICE_E2E_BACKUP_EXPORT_PATH, or shows a SaveFileDialog.</summary>
    internal string? ResolveExportPath()
    {
        var overridePath = Environment.GetEnvironmentVariable(BackupExportPathVariable);
        if (!string.IsNullOrWhiteSpace(overridePath)) return overridePath.Trim();
        using var dialog = new SaveFileDialog
        {
            Title = "Export backup",
            Filter = BackupService.BackupFileFilter,
            DefaultExt = "json",
            AddExtension = true,
            OverwritePrompt = true,
            CheckPathExists = true,
            FileName = "HexVoiceAssistant-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".json",
            RestoreDirectory = true,
        };
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
    }

    /// <summary>Resolves the import path from HEXVOICE_E2E_BACKUP_IMPORT_PATH, or shows an OpenFileDialog.</summary>
    internal string? ResolveImportPath()
    {
        var overridePath = Environment.GetEnvironmentVariable(BackupImportPathVariable);
        if (!string.IsNullOrWhiteSpace(overridePath)) return overridePath.Trim();
        using var dialog = new OpenFileDialog
        {
            Title = "Import backup",
            Filter = BackupService.BackupFileFilter,
            DefaultExt = "json",
            CheckFileExists = true,
            CheckPathExists = true,
            Multiselect = false,
            RestoreDirectory = true,
        };
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
    }

    /// <summary>Runs Export using the env seam or the normal file picker (never shows a confirmation).</summary>
    internal void ExportBackup()
    {
        string? path;
        try
        {
            path = ResolveExportPath();
        }
        catch (Exception ex) when (IsRecoverable(ex))
        {
            AppLog.Warn("PRO_BACKUP_EXPORT_FAILED: " + ex.Message);
            ShowBackupMessage("Could not export backup: " + ex.Message, MessageTone.Error);
            return;
        }
        if (path is null) return;
        ExportBackupTo(path);
    }

    /// <summary>Writes the backup to a known path, logs PRO_BACKUP_EXPORTED, and shows the summary/error inline.</summary>
    internal void ExportBackupTo(string path)
    {
        try
        {
            var summary = BackupService.ExportToFile(path);
            AppLog.Info($"PRO_BACKUP_EXPORTED path={summary.Path} files={summary.FilesSummary}");
            var parts = new List<string> { Plural(summary.ApplicationCount, "command", "commands") };
            if (summary.IncludesProfiles) parts.Add(Plural(summary.ProfileCount, "profile", "profiles"));
            if (summary.IncludesRoutines) parts.Add("routines");
            if (summary.IncludesAlerts) parts.Add("alerts");
            ShowBackupMessage("Backup exported to " + summary.Path + " (" + string.Join(", ", parts) + ").", MessageTone.Success);
        }
        catch (Exception ex) when (IsRecoverable(ex))
        {
            AppLog.Warn("PRO_BACKUP_EXPORT_FAILED: " + ex.Message);
            ShowBackupMessage("Could not export backup: " + ex.Message, MessageTone.Error);
        }
    }

    /// <summary>Asks for confirmation, then imports the env-seam or picked backup file.</summary>
    internal void ImportBackup()
    {
        string? path;
        try
        {
            path = ResolveImportPath();
        }
        catch (Exception ex) when (IsRecoverable(ex))
        {
            AppLog.Warn("PRO_BACKUP_IMPORT_FAILED: " + ex.Message);
            ShowBackupMessage("Could not import backup: " + ex.Message, MessageTone.Error);
            return;
        }
        if (path is null) return;

        using (var confirm = new ConfirmActionDialog(
            _palette,
            "Import backup?",
            "Import this backup? The backup's command mappings replace your current commands. Saved profiles, routines, and alerts are replaced only when the backup includes them. A safety copy of your current files is made first.",
            "Import backup"))
        {
            if (confirm.ShowDialog(this) != DialogResult.OK) return;
        }
        ImportBackupFrom(path);
    }

    /// <summary>Imports a known backup path (confirmation already given), logs PRO_BACKUP_IMPORTED, and refreshes state.</summary>
    internal void ImportBackupFrom(string path)
    {
        var before = TryReadApplications();
        try
        {
            var result = BackupService.ImportFromFile(path);
            CommandsChanged = true;
            Reload(null);
            var parts = new List<string> { Plural(result.ApplicationCount, "command", "commands") };
            if (result.ProfilesImported) parts.Add(Plural(result.ProfileCount, "profile", "profiles"));
            if (result.RoutinesImported) parts.Add("routines");
            if (result.AlertsImported) parts.Add("alerts");
            var message = "Backup imported: " + string.Join(", ", parts) + ".";
            if (result.SafetyCopyDirectory is not null)
                message += " Safety copy: " + Path.GetFileName(result.SafetyCopyDirectory) + " in the backups folder.";
            ShowBackupMessage(message, MessageTone.Success);
            AppLog.Info($"PRO_BACKUP_IMPORTED path={SafeFullPath(path)} files={result.FilesSummary}");
        }
        catch (Exception ex) when (IsRecoverable(ex))
        {
            if (!BytesEqual(before, TryReadApplications())) CommandsChanged = true;
            AppLog.Warn("PRO_BACKUP_IMPORT_FAILED: " + ex.Message);
            Reload(null);
            ShowBackupMessage("Could not import backup: " + ex.Message, MessageTone.Error);
        }
    }

    private static bool IsRecoverable(Exception ex) =>
        ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException or System.ComponentModel.Win32Exception;

    private static string? SafeFullPath(string path)
    {
        try { return Path.GetFullPath(path); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return path; }
    }

    private static byte[]? TryReadApplications()
    {
        try
        {
            return File.Exists(AppPaths.ConfigPath) ? File.ReadAllBytes(AppPaths.ConfigPath) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    private static bool BytesEqual(byte[]? left, byte[]? right)
    {
        if (left is null) return right is null;
        if (right is null) return false;
        return left.AsSpan().SequenceEqual(right);
    }

    private static string Plural(int count, string singular, string plural) => count + " " + (count == 1 ? singular : plural);

    private static string FormatCounts(int commands, int aliases, int processes) =>
        Plural(commands, "command", "commands") + "  ·  " + Plural(aliases, "alias", "aliases") + "  ·  " + Plural(processes, "process", "processes");

    private static string FormatSavedAt(DateTimeOffset savedAtUtc) =>
        savedAtUtc.ToLocalTime().ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);

    // ---- Form plumbing -----------------------------------------------------------------------------------------

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // AutoScaleMode.Font has scaled the design height by now; remember it so FitToContent never shrinks
        // the dialog below its DPI-scaled baseline.
        _minimumClientHeight = Math.Max(690, ClientSize.Height);
        FitToContent();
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
        SyncScrollBar();
        if (_profilesList.Items.Count > 0) _profilesList.Focus();
        else _nameBox.Focus();
    }

    /// <summary>
    /// Rounded section card painted directly (rather than relying on a clipped Region) so themed captures and
    /// WM_PRINT based screen readers see the same surface as the screen.
    /// </summary>
    private sealed class SectionCard : Panel, IThemedControl
    {
        private ThemePalette? _palette;
        private Color _surface = Color.Empty;

        public SectionCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
        }

        public void ApplyTheme(ThemePalette palette, Color windowBackground)
        {
            _palette = palette;
            _surface = palette.CardBackground;
            BackColor = windowBackground;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var palette = _palette;
            if (palette is null)
            {
                base.OnPaint(e);
                return;
            }
            var graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(BackColor);
            using var path = UiDrawing.RoundedRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 18f);
            using var brush = new SolidBrush(_surface);
            graphics.FillPath(brush, path);
            using var pen = new Pen(palette.CardBorder, 1f);
            graphics.DrawPath(pen, path);
        }
    }
}
