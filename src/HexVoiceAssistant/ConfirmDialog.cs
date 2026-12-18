using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Small modal confirmation dialog shown before closing an application.
/// </summary>
internal sealed class ConfirmDialog : Form
{
    private readonly CancellationToken _cancellationToken;
    private readonly Button _cancelButton;
    private CancellationTokenRegistration _cancellationRegistration;
    private volatile bool _closed;

    public ConfirmDialog(string appName, bool dark, CancellationToken cancellationToken)
    {
        _cancellationToken = cancellationToken;

        var displayName = string.IsNullOrWhiteSpace(appName) ? "this application" : appName.Trim();
        var backgroundColor = dark ? Color.FromArgb(32, 32, 32) : SystemColors.Window;
        var foregroundColor = dark ? Color.FromArgb(245, 245, 245) : SystemColors.WindowText;

        SuspendLayout();

        Name = "ConfirmDialog";
        Text = $"Close {displayName}?";
        Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        ShowInTaskbar = false;
        ShowIcon = false;
        MinimizeBox = false;
        MaximizeBox = false;
        HelpButton = false;
        BackColor = backgroundColor;
        ForeColor = foregroundColor;
        ClientSize = new Size(430, 160);

        var messageLabel = new Label
        {
            Name = "messageLabel",
            AutoSize = false,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            BackColor = backgroundColor,
            ForeColor = foregroundColor,
            Location = new Point(24, 24),
            Size = new Size(382, 64),
            TabIndex = 0,
            TabStop = false,
            Text = $"Close {displayName}? Unsaved work may be lost.",
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
        };

        _cancelButton = new Button
        {
            Name = "cancelButton",
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
            DialogResult = DialogResult.No,
            Location = new Point(320, 108),
            Size = new Size(86, 32),
            TabIndex = 1,
            Text = "Cancel",
            UseMnemonic = false,
        };
        StyleButton(_cancelButton, dark);

        var closeButton = new Button
        {
            Name = "closeButton",
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
            DialogResult = DialogResult.Yes,
            Location = new Point(224, 108),
            Size = new Size(86, 32),
            TabIndex = 2,
            Text = "Close",
            UseMnemonic = false,
        };
        StyleButton(closeButton, dark);

        // Enter (AcceptButton) and Escape (CancelButton) must both take the safe path.
        AcceptButton = _cancelButton;
        CancelButton = _cancelButton;

        Controls.Add(messageLabel);
        Controls.Add(closeButton);
        Controls.Add(_cancelButton);
        ActiveControl = _cancelButton;

        ResumeLayout(performLayout: true);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // Keep Enter on the safe path even when the Close button has keyboard focus.
        if (keyData == Keys.Enter)
        {
            CancelFromOwner();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>
    /// Cancels and closes the dialog. Safe to call from any thread, after disposal, or more than once.
    /// </summary>
    public void CancelFromOwner()
    {
        try
        {
            if (_closed || IsDisposed || Disposing)
            {
                return;
            }

            if (InvokeRequired)
            {
                BeginInvoke(new Action(CancelFromOwner));
                return;
            }

            if (_closed || IsDisposed || Disposing || DialogResult == DialogResult.Yes)
            {
                return;
            }

            DialogResult = DialogResult.No;
            Close();
        }
        catch (ObjectDisposedException)
        {
            // The dialog was already disposed; there is nothing left to cancel.
        }
        catch (InvalidOperationException)
        {
            // The dialog closed or its handle was destroyed while cancellation was in flight.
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
            // A disposed token source cannot be observed; still honor an already-requested cancel.
            if (_cancellationToken.IsCancellationRequested)
            {
                OnCancellationRequested();
            }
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
        if (_closed || IsDisposed || Disposing)
        {
            return;
        }

        try
        {
            if (IsHandleCreated)
            {
                BeginInvoke(new Action(CancelFromOwner));
            }
        }
        catch (ObjectDisposedException)
        {
            // The dialog was disposed before the cancellation could be marshaled.
        }
        catch (InvalidOperationException)
        {
            // The handle went away while the cancellation callback was being marshaled.
        }
    }

    private static void StyleButton(Button button, bool dark)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.UseVisualStyleBackColor = false;
        button.BackColor = dark ? Color.FromArgb(58, 58, 58) : Color.FromArgb(240, 240, 240);
        button.ForeColor = dark ? Color.White : Color.Black;
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.BorderColor = dark ? Color.FromArgb(100, 100, 100) : Color.FromArgb(160, 160, 160);
        button.FlatAppearance.MouseOverBackColor = dark ? Color.FromArgb(72, 72, 72) : Color.FromArgb(232, 232, 232);
        button.FlatAppearance.MouseDownBackColor = dark ? Color.FromArgb(88, 88, 88) : Color.FromArgb(220, 220, 220);
    }
}
