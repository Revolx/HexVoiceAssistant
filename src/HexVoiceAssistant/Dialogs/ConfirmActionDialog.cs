using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>Small themed confirmation dialog for reversible command-editor actions.</summary>
internal sealed class ConfirmActionDialog : Form
{
    private readonly ThemePalette _palette;
    private readonly ModernButton _cancelButton;

    public ConfirmActionDialog(ThemePalette palette, string title, string message, string confirmText, bool danger = true, string cancelText = "Cancel")
    {
        _palette = palette;
        Text = title + " - " + AppInfo.Name;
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
        ShowIcon = false;
        MinimizeBox = false;
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        BackColor = palette.CardBackground;
        ForeColor = palette.TextPrimary;
        ClientSize = new Size(470, 220);

        var heading = new Label { Text = title, AutoSize = true, Font = new Font("Segoe UI", 14F, FontStyle.Bold), ForeColor = palette.TextPrimary, UseMnemonic = false, Location = new Point(24, 20), MaximumSize = new Size(420, 0), BackColor = palette.CardBackground };
        var body = new Label { Text = message, AutoSize = true, Font = new Font("Segoe UI", 9.25F, FontStyle.Regular), ForeColor = palette.TextSecondary, UseMnemonic = false, Location = new Point(24, 62), MaximumSize = new Size(422, 0), BackColor = palette.CardBackground };
        var confirm = new ModernButton { Text = confirmText, Kind = danger ? ButtonKind.Danger : ButtonKind.Primary, Size = new Size(150, 36), Font = new Font("Segoe UI", 9F, FontStyle.Bold), DialogResult = DialogResult.OK };
        _cancelButton = new ModernButton { Text = cancelText, Kind = ButtonKind.Secondary, Size = new Size(100, 36), Font = new Font("Segoe UI", 9F, FontStyle.Bold), DialogResult = DialogResult.Cancel };
        confirm.ApplyTheme(palette, palette.CardBackground);
        _cancelButton.ApplyTheme(palette, palette.CardBackground);
        confirm.Location = new Point(470 - 24 - confirm.Width, 220 - 24 - confirm.Height);
        _cancelButton.Location = new Point(confirm.Left - 10 - _cancelButton.Width, confirm.Top);
        AcceptButton = _cancelButton;
        CancelButton = _cancelButton;
        Controls.Add(heading);
        Controls.Add(body);
        Controls.Add(confirm);
        Controls.Add(_cancelButton);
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
}