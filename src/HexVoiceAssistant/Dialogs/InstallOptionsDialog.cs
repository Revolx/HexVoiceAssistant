using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>First-run choice between the default install folder and a custom folder.</summary>
internal sealed class InstallOptionsDialog : Form
{
    private readonly ThemePalette _palette;
    private readonly string _defaultDirectory;
    private readonly string _dataRoot;
    private readonly TextBox _pathBox;
    private readonly Label _errorLabel;
    private readonly ModernButton _browseButton;
    private readonly ModernButton _defaultButton;
    private readonly ModernButton _installButton;
    private readonly ModernButton _cancelButton;

    public string InstallDirectory { get; private set; } = string.Empty;

    public InstallOptionsDialog(ThemePalette palette, string defaultDirectory, string dataRoot)
    {
        _palette = palette;
        _defaultDirectory = defaultDirectory;
        _dataRoot = dataRoot;
        Text = "Install " + AppInfo.Name;
        Icon = BrandAssets.LoadAppIcon() ?? SystemIcons.Application;
        Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = FormStartPosition.CenterScreen;
        if (UiTestMode.Quiet)
        {
            StartPosition = FormStartPosition.Manual;
            Location = UiTestMode.Offscreen;
            ShowInTaskbar = false;
        }
        ShowInTaskbar = true;
        MinimizeBox = false;
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        BackColor = palette.WindowBackground;
        ForeColor = palette.TextPrimary;
        ClientSize = new Size(660, 466);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 0,
            Padding = new Padding(28, 22, 28, 20),
            Margin = new Padding(0),
            BackColor = palette.WindowBackground,
            AutoSize = true,
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var heading = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8), Padding = new Padding(0), BackColor = palette.WindowBackground };
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        heading.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var brand = BrandAssets.LoadBrandImage();
        heading.Controls.Add(new PictureBox { Image = brand, Size = new Size(56, 56), SizeMode = PictureBoxSizeMode.Zoom, Margin = new Padding(0, 2, 12, 0), BackColor = palette.WindowBackground }, 0, 0);
        var headingText = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, RowCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0), BackColor = palette.WindowBackground };
        headingText.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        headingText.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        headingText.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var title = MakeLabel("Install " + AppInfo.Name, 17F, FontStyle.Bold, palette.TextPrimary);
        title.Margin = new Padding(0, 0, 0, 2);
        var subtitle = MakeLabel("Choose where the app files go. Shortcuts and the Installed apps entry are created for this Windows user.", 9.25F, FontStyle.Regular, palette.TextSecondary, 540);
        headingText.Controls.Add(title, 0, 0);
        headingText.Controls.Add(subtitle, 0, 1);
        heading.Controls.Add(headingText, 1, 0);
        AddRow(root, heading);

        var sectionTitle = MakeLabel("Install location", 9.75F, FontStyle.Bold, palette.TextPrimary);
        sectionTitle.Margin = new Padding(0, 8, 0, 4);
        AddRow(root, sectionTitle);

        var pathRow = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 4), Padding = new Padding(0), BackColor = palette.WindowBackground };
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        pathRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _pathBox = new TextBox
        {
            Text = defaultDirectory,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 10F, FontStyle.Regular, GraphicsUnit.Point),
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = palette.CardBackground,
            ForeColor = palette.TextPrimary,
            AccessibleName = "Install location",
            Margin = new Padding(0, 2, 10, 0),
        };
        _browseButton = new ModernButton { Text = "Browse...", Kind = ButtonKind.Secondary, Size = new Size(104, 36), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
        _browseButton.ApplyTheme(palette, palette.WindowBackground);
        _browseButton.Click += (_, _) => BrowseForFolder();
        pathRow.Controls.Add(_pathBox, 0, 0);
        pathRow.Controls.Add(_browseButton, 1, 0);
        AddRow(root, pathRow);

        _errorLabel = MakeLabel(string.Empty, 9F, FontStyle.Bold, palette.Danger, 590);
        _errorLabel.Margin = new Padding(0, 0, 0, 2);
        _errorLabel.Visible = false;
        AddRow(root, _errorLabel);

        _defaultButton = new ModernButton { Text = "Use default folder", Kind = ButtonKind.Link, Size = new Size(170, 32), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
        _defaultButton.ApplyTheme(palette, palette.WindowBackground);
        _defaultButton.Click += (_, _) => { _pathBox.Text = _defaultDirectory; _errorLabel.Visible = false; _pathBox.Focus(); };
        AddRow(root, _defaultButton);

        var notes = new Panel { AutoSize = true, Dock = DockStyle.Fill, BackColor = palette.CardBackground, Padding = new Padding(14, 12, 14, 12), Margin = new Padding(0, 6, 0, 12) };
        var notesLayout = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, RowCount = 0, Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0), BackColor = palette.CardBackground };
        notesLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddNoteRow(notesLayout, palette, "Default folder (recommended): " + _defaultDirectory);
        AddNoteRow(notesLayout, palette, "Custom folders: choose a new or empty folder. Hex Voice Assistant installs into its own folder so uninstall can remove it safely, and existing unrelated files are not allowed in it.");
        AddNoteRow(notesLayout, palette, "Settings, command mappings, and logs stay in " + _dataRoot + " regardless of where the app files go.");
        AddNoteRow(notesLayout, palette, "No administrator rights are needed. Choose a folder you can write to; installing into a protected folder will fail.");
        notes.Controls.Add(notesLayout);
        AddRow(root, notes);

        _cancelButton = new ModernButton { Text = "Cancel", Kind = ButtonKind.Secondary, Size = new Size(112, 40), Font = new Font("Segoe UI", 9.25F, FontStyle.Bold, GraphicsUnit.Point) };
        _installButton = new ModernButton { Text = "Install", Kind = ButtonKind.Primary, Size = new Size(150, 40), Font = new Font("Segoe UI", 9.25F, FontStyle.Bold, GraphicsUnit.Point) };
        _cancelButton.ApplyTheme(palette, palette.WindowBackground);
        _installButton.ApplyTheme(palette, palette.WindowBackground);
        _cancelButton.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        _installButton.Click += (_, _) => TryAccept();
        _pathBox.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; TryAccept(); } };
        CancelButton = _cancelButton;
        AcceptButton = _installButton;
        var buttonRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0), BackColor = palette.WindowBackground };
        buttonRow.Controls.Add(_installButton);
        buttonRow.Controls.Add(_cancelButton);
        AddRow(root, buttonRow);

        Controls.Add(root);
    }

    private void BrowseForFolder()
    {
        var initial = _pathBox.Text.Trim().Trim('"');
        using var browse = new FolderBrowserDialog
        {
            Description = "Choose where to install " + AppInfo.Name + " (a new or empty folder)",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true,
        };
        try
        {
            if (Directory.Exists(initial)) browse.SelectedPath = initial;
            else
            {
                var parent = Path.GetDirectoryName(initial);
                if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent)) browse.SelectedPath = parent;
            }
        }
        catch
        {
        }
        if (browse.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(browse.SelectedPath))
        {
            _pathBox.Text = browse.SelectedPath;
            _errorLabel.Visible = false;
        }
    }

    private void TryAccept()
    {
        if (!InstallationService.ValidateInstallDirectory(_pathBox.Text, out var normalized, out var error))
        {
            _errorLabel.Text = error;
            _errorLabel.Visible = true;
            _pathBox.Focus();
            return;
        }
        InstallDirectory = normalized;
        DialogResult = DialogResult.OK;
        Close();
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
        _installButton.Focus();
    }

    private static void AddNoteRow(TableLayoutPanel layout, ThemePalette palette, string text)
    {
        var label = MakeLabel(text, 8.75F, FontStyle.Regular, palette.TextSecondary, 560);
        label.BackColor = palette.CardBackground;
        label.Margin = new Padding(0, 0, 0, 4);
        var row = layout.RowCount;
        layout.RowCount = row + 1;
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(label, 0, row);
    }

    private static void AddRow(TableLayoutPanel root, Control control)
    {
        var row = root.RowCount;
        root.RowCount = row + 1;
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(control, 0, row);
    }

    private static Label MakeLabel(string text, float size, FontStyle style, Color color, int maxWidth = 590) =>
        new()
        {
            Text = text,
            AutoSize = true,
            MaximumSize = new Size(maxWidth, 0),
            Font = new Font("Segoe UI", size, style),
            ForeColor = color,
            UseMnemonic = false,
            Margin = new Padding(0, 1, 0, 1),
            BackColor = Color.Transparent,
        };
}