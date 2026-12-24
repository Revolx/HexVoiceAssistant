using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>Serious, themed uninstall confirmation with an explicit "remove everything" choice.</summary>
internal sealed class UninstallDialog : Form
{
    private readonly ThemePalette _palette;
    private readonly string _dataRoot;
    private readonly ToggleSwitch _removeToggle = new();
    private readonly Label _choiceNote;
    private readonly ModernButton _cancelButton;
    private readonly ModernButton _uninstallButton;

    public bool RemoveEverything { get; private set; }

    public UninstallDialog(ThemePalette palette, string installDirectory, string dataRoot)
    {
        _palette = palette;
        _dataRoot = dataRoot;
        Text = "Uninstall " + AppInfo.Name;
        Icon = BrandAssets.LoadAppIcon() ?? SystemIcons.Application;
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
        BackColor = palette.WindowBackground;
        ForeColor = palette.TextPrimary;
        ClientSize = new Size(660, 448);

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

        // Heading with brand icon
        var heading = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8), Padding = new Padding(0), BackColor = palette.WindowBackground };
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        heading.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var brand = BrandAssets.LoadBrandImage();
        var iconBox = new PictureBox { Image = brand, Size = new Size(56, 56), SizeMode = PictureBoxSizeMode.Zoom, Margin = new Padding(0, 2, 12, 0), BackColor = palette.WindowBackground };
        heading.Controls.Add(iconBox, 0, 0);
        var headingText = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, RowCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0), BackColor = palette.WindowBackground };
        headingText.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        headingText.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        headingText.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var title = MakeLabel("Uninstall " + AppInfo.Name + "?", 17F, FontStyle.Bold, palette.TextPrimary);
        title.Margin = new Padding(0, 0, 0, 2);
        var subtitle = MakeLabel("This removes the app from this Windows account. Please confirm.", 9.25F, FontStyle.Regular, palette.TextSecondary);
        headingText.Controls.Add(title, 0, 0);
        headingText.Controls.Add(subtitle, 0, 1);
        heading.Controls.Add(headingText, 1, 0);
        AddRow(root, heading);

        // Warning banner
        var banner = new Panel { AutoSize = true, Dock = DockStyle.Fill, BackColor = UiDrawing.Blend(palette.WindowBackground, palette.Danger, 0.18), Padding = new Padding(14, 10, 14, 10), Margin = new Padding(0, 4, 0, 12) };
        var warningText = MakeLabel("This cannot be undone. " + (SpeechEnginePolicy.UsesLegacyHex ? "Hex" : AppInfo.Name) + " and your Windows files are not affected.", 9.25F, FontStyle.Bold, palette.Danger);
        warningText.MaximumSize = new Size(570, 0);
        warningText.Dock = DockStyle.Fill;
        banner.Controls.Add(warningText);
        AddRow(root, banner);

        // Consequences
        var removes = MakeLabel("Uninstalling removes:", 9.25F, FontStyle.Bold, palette.TextPrimary);
        removes.Margin = new Padding(0, 0, 0, 2);
        AddRow(root, removes);
        AddRow(root, MakeLabel("\u2022  The app files in " + installDirectory, 8.75F, FontStyle.Regular, palette.TextPrimary, 590));
        AddRow(root, MakeLabel("\u2022  Desktop, Start Menu, and Startup shortcuts, and the Windows Installed apps entry", 8.75F, FontStyle.Regular, palette.TextPrimary, 590));
        AddRow(root, MakeLabel(SpeechEnginePolicy.UsesLegacyHex
            ? "\u2022  Hex itself, your Hex settings/history, and your Windows files are not touched"
            : "\u2022  Your Hex Voice Assistant settings and history are kept unless you choose Remove everything, and your Windows files are not touched", 8.75F, FontStyle.Regular, palette.TextSecondary, 590));

        // Remove-everything choice
        var choiceCard = new Panel { AutoSize = true, Dock = DockStyle.Fill, BackColor = palette.CardBackground, Padding = new Padding(14, 12, 14, 12), Margin = new Padding(0, 12, 0, 12) };
        var choiceLayout = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0), BackColor = palette.CardBackground };
        choiceLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        choiceLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        choiceLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        choiceLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var choiceLabel = MakeLabel("Remove everything, including my settings, command mappings, and logs", 9.5F, FontStyle.Bold, palette.TextPrimary, 500);
        choiceLabel.Margin = new Padding(0, 3, 12, 0);
        choiceLabel.BackColor = palette.CardBackground;
        _removeToggle.AccessibleName = "Remove everything, including my settings, command mappings, and logs";
        _removeToggle.ApplyTheme(palette, palette.CardBackground);
        _removeToggle.CheckedChanged += (_, _) => UpdateChoiceNote();
        choiceLayout.Controls.Add(choiceLabel, 0, 0);
        choiceLayout.Controls.Add(_removeToggle, 1, 0);
        _choiceNote = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, palette.TextSecondary, 570);
        _choiceNote.Margin = new Padding(0, 8, 0, 0);
        _choiceNote.BackColor = palette.CardBackground;
        choiceLayout.Controls.Add(_choiceNote, 0, 1);
        choiceLayout.SetColumnSpan(_choiceNote, 2);
        choiceCard.Controls.Add(choiceLayout);
        AddRow(root, choiceCard);

        // Buttons
        _cancelButton = new ModernButton { Text = "Cancel", Kind = ButtonKind.Secondary, Size = new Size(112, 40), Font = new Font("Segoe UI", 9.25F, FontStyle.Bold, GraphicsUnit.Point) };
        _uninstallButton = new ModernButton { Text = "Uninstall", Kind = ButtonKind.Danger, Size = new Size(150, 40), Font = new Font("Segoe UI", 9.25F, FontStyle.Bold, GraphicsUnit.Point) };
        _cancelButton.ApplyTheme(palette, palette.WindowBackground);
        _uninstallButton.ApplyTheme(palette, palette.WindowBackground);
        _cancelButton.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        _uninstallButton.Click += (_, _) => { RemoveEverything = _removeToggle.Checked; DialogResult = DialogResult.OK; Close(); };
        CancelButton = _cancelButton;
        var buttonRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 0), Padding = new Padding(0), BackColor = palette.WindowBackground };
        buttonRow.Controls.Add(_uninstallButton);
        buttonRow.Controls.Add(_cancelButton);
        AddRow(root, buttonRow);

        Controls.Add(root);
        UpdateChoiceNote();
    }

    private void UpdateChoiceNote()
    {
        if (_removeToggle.Checked)
        {
            _choiceNote.Text = "On: settings, command mappings, and activity logs will also be deleted. This cannot be undone.";
            _choiceNote.ForeColor = _palette.Danger;
        }
        else
        {
            _choiceNote.Text = "Off: only the app is removed. Your settings, command mappings, and logs stay in " + _dataRoot + ".";
            _choiceNote.ForeColor = _palette.TextSecondary;
        }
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
        _cancelButton.Focus();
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
