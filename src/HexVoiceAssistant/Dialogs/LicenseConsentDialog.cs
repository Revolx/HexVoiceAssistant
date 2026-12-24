using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal sealed class LicenseConsentDialog : Form
{
    private readonly ThemePalette _palette;
    private readonly TextBox _licenseText;
    private readonly ModernButton _agreeButton;
    private readonly ModernButton _declineButton;

    public LicenseConsentDialog(ThemePalette palette)
    {
        _palette = palette;
        Text = "License agreement - " + AppInfo.Name;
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
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimumSize = new Size(680, 520);
        Size = new Size(820, 680);
        BackColor = palette.WindowBackground;
        ForeColor = palette.TextPrimary;
        try
        {
            var icon = Icon.ExtractAssociatedIcon(AppPaths.CurrentExecutablePath);
            if (icon is not null) Icon = icon;
        }
        catch
        {
        }

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(26),
            Margin = new Padding(0),
            BackColor = palette.WindowBackground,
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var header = new Panel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 4), BackColor = palette.WindowBackground };
        var title = new Label
        {
            Text = "License agreement",
            AutoSize = true,
            Font = new Font("Segoe UI", 18F, FontStyle.Bold),
            ForeColor = palette.TextPrimary,
            Location = new Point(0, 0),
            UseMnemonic = false,
        };
        var subtitle = new Label
        {
            Text = $"Hex Voice Assistant License {LicenseText.Version} · commercial use allowed; competing use prohibited. You must agree before installing or using the app.",
            AutoSize = true,
            Font = new Font("Segoe UI", 9F),
            ForeColor = palette.TextSecondary,
            Location = new Point(1, 36),
            UseMnemonic = false,
        };
        header.Controls.Add(title);
        header.Controls.Add(subtitle);
        root.Controls.Add(header, 0, 0);

        var card = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(16), Margin = new Padding(0, 10, 0, 8) };
        card.ApplyTheme(palette, palette.WindowBackground);
        _licenseText = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            ScrollBars = ScrollBars.Vertical,
            WordWrap = true,
            Dock = DockStyle.Fill,
            BackColor = palette.CardBackground,
            ForeColor = palette.TextPrimary,
            Font = new Font("Consolas", 8.75F),
            Text = LicenseText.DisplayText,
            TabStop = true,
            ShortcutsEnabled = true,
            AccessibleName = "License text",
        };
        card.Controls.Add(_licenseText);
        root.Controls.Add(card, 0, 1);

        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 2,
            AutoSize = true,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var notice = new Label
        {
            Text = "By choosing Agree and continue, you confirm that you have read and agree to the license above. Decline and exit closes the app without installing or starting it.",
            AutoSize = false,
            Dock = DockStyle.Fill,
            Height = 40,
            Font = new Font("Segoe UI", 8.75F),
            ForeColor = palette.TextSecondary,
            Margin = new Padding(0, 0, 0, 10),
            UseMnemonic = false,
        };
        footer.Controls.Add(notice, 0, 0);
        footer.SetColumnSpan(notice, 3);

        _declineButton = new ModernButton
        {
            Text = "Decline and exit",
            Kind = ButtonKind.Secondary,
            Size = new Size(154, 38),
            Margin = new Padding(0, 0, 10, 0),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
        };
        _agreeButton = new ModernButton
        {
            Text = "Agree and continue",
            Kind = ButtonKind.Primary,
            Size = new Size(174, 38),
            Margin = new Padding(0),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
        };
        _declineButton.ApplyTheme(palette, palette.WindowBackground);
        _agreeButton.ApplyTheme(palette, palette.WindowBackground);
        _declineButton.Click += (_, _) => Decline();
        _agreeButton.Click += (_, _) => Accept();
        CancelButton = _declineButton;

        footer.Controls.Add(_declineButton, 1, 1);
        footer.Controls.Add(_agreeButton, 2, 1);
        root.Controls.Add(footer, 0, 2);
        Controls.Add(root);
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
        _licenseText.SelectionStart = 0;
        _licenseText.SelectionLength = 0;
        _licenseText.Focus();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Decline();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void Accept()
    {
        DialogResult = DialogResult.OK;
        Close();
    }

    private void Decline()
    {
        DialogResult = DialogResult.Cancel;
        Close();
    }
}
