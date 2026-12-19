using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal sealed class ConfirmDialog : Form
{
    private readonly ThemePalette _palette;
    private readonly CancellationToken _cancellationToken;
    private readonly ModernButton _cancelButton;
    private CancellationTokenRegistration _cancellationRegistration;
    private volatile bool _closed;

    public ConfirmDialog(string appName, ThemePalette palette, CancellationToken cancellationToken)
    {
        _palette = palette;
        _cancellationToken = cancellationToken;

        var displayName = string.IsNullOrWhiteSpace(appName) ? "this application" : appName.Trim();
        Text = $"Close {displayName}?";
        Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        AutoScaleMode = AutoScaleMode.Font;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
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
        HelpButton = false;
        BackColor = palette.CardBackground;
        ForeColor = palette.TextPrimary;
        ClientSize = new Size(448, 170);

        var messageLabel = new Label
        {
            AutoSize = false,
            BackColor = palette.CardBackground,
            ForeColor = palette.TextPrimary,
            Location = new Point(24, 22),
            Size = new Size(400, 68),
            Text = $"Close {displayName}? Unsaved work may be lost.",
            UseMnemonic = false,
        };

        _cancelButton = new ModernButton
        {
            Text = "Cancel",
            Kind = ButtonKind.Secondary,
            DialogResult = DialogResult.No,
            Location = new Point(210, 114),
            Size = new Size(100, 34),
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold, GraphicsUnit.Point),
        };
        var closeButton = new ModernButton
        {
            Text = "Close",
            Kind = ButtonKind.DangerSubtle,
            DialogResult = DialogResult.Yes,
            Location = new Point(322, 114),
            Size = new Size(102, 34),
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold, GraphicsUnit.Point),
        };
        _cancelButton.ApplyTheme(palette, palette.CardBackground);
        closeButton.ApplyTheme(palette, palette.CardBackground);

        AcceptButton = _cancelButton;
        CancelButton = _cancelButton;
        Controls.Add(messageLabel);
        Controls.Add(closeButton);
        Controls.Add(_cancelButton);
    }

    public void CancelFromOwner()
    {
        try
        {
            if (_closed || IsDisposed || Disposing) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action(CancelFromOwner));
                return;
            }
            if (_closed || IsDisposed || Disposing || DialogResult == DialogResult.Yes) return;
            DialogResult = DialogResult.No;
            Close();
        }
        catch (ObjectDisposedException) { }
        catch (InvalidOperationException) { }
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
        try
        {
            _cancellationRegistration = _cancellationToken.Register(
                static state => ((ConfirmDialog)state!).OnCancellationRequested(),
                this);
        }
        catch (ObjectDisposedException)
        {
            if (_cancellationToken.IsCancellationRequested) OnCancellationRequested();
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _closed = true;
        _cancellationRegistration.Dispose();
        base.OnFormClosed(e);
    }

    private void OnCancellationRequested()
    {
        if (_closed || IsDisposed || Disposing) return;
        try
        {
            if (IsHandleCreated) BeginInvoke(new Action(CancelFromOwner));
        }
        catch (ObjectDisposedException) { }
        catch (InvalidOperationException) { }
    }
}