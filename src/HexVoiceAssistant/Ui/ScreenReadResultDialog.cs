using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Themed, read-only result dialog for on-device screen reading: scrollable recognized text, Copy text (Enter in the
/// text also copies everything) and Close (Esc). The recognized text lives only in this dialog and on the clipboard;
/// it is never logged, saved or uploaded. In quiet harness mode the window is off-screen and non-activating.
/// </summary>
internal sealed class ScreenReadResultDialog : Form
{
    private readonly ThemePalette _palette;
    private readonly string _text;
    private readonly TextBox _textBox;
    private readonly Label _statusLabel;
    private readonly ModernButton _copyButton;
    private readonly ModernButton _closeButton;
    private readonly CancellationToken _token;
    private readonly Func<string, bool> _copyText;
    private CancellationTokenRegistration _cancellationRegistration;
    private bool _copied;
    private bool _cancelledByToken;

    public bool Copied => _copied;
    public bool CancelledByToken => _cancelledByToken;

    public ScreenReadResultDialog(ThemePalette palette, string text, string sourceLabel, CancellationToken token, Form? owner = null, Func<string, bool>? copyText = null)
    {
        _palette = palette;
        _text = text ?? string.Empty;
        _token = token;
        _copyText = copyText ?? ClipboardText.TrySetText;
        Text = ScreenReadMessages.ResultWindowTitle;
        Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = owner is not null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
        BackColor = palette.WindowBackground;
        ForeColor = palette.TextPrimary;
        TopMost = true;
        ShowInTaskbar = false;
        ShowIcon = false;
        try
        {
            var appIcon = Icon.ExtractAssociatedIcon(AppPaths.CurrentExecutablePath);
            if (appIcon is not null)
            {
                Icon = appIcon;
                ShowIcon = true;
            }
        }
        catch
        {
            // Icon is cosmetic; the dialog still works without it.
        }
        MinimizeBox = false;
        MaximizeBox = true;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimumSize = new Size(520, 380);
        ClientSize = new Size(680, 540);
        KeyPreview = true;

        if (UiTestMode.Quiet)
        {
            StartPosition = FormStartPosition.Manual;
            Location = UiTestMode.Offscreen;
            ShowInTaskbar = false;
        }
        else if (owner is null)
        {
            // Ownerless (app hidden/minimized): centre on the foreground monitor where the restored user window sits.
            try
            {
                var foreground = NativeMethods.GetForegroundWindow();
                var screen = foreground != IntPtr.Zero ? Screen.FromHandle(foreground) : Screen.PrimaryScreen;
                var working = (screen ?? Screen.PrimaryScreen)?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
                var size = Size;
                StartPosition = FormStartPosition.Manual;
                Location = new Point(
                    working.Left + Math.Max(0, (working.Width - size.Width) / 2),
                    working.Top + Math.Max(0, (working.Height - size.Height) / 2));
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or ExternalException)
            {
                StartPosition = FormStartPosition.CenterScreen;
            }
        }

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(24),
            Margin = new Padding(0),
            BackColor = palette.WindowBackground,
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var header = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 4),
            Padding = new Padding(0),
            BackColor = palette.WindowBackground,
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var heading = new Label
        {
            Name = "ScreenReadResultHeading",
            Text = ScreenReadMessages.ResultHeading,
            AutoSize = true,
            Font = new Font("Segoe UI", 16F, FontStyle.Bold),
            ForeColor = palette.TextPrimary,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 0, 2),
            BackColor = Color.Transparent,
        };
        var lineCount = ScreenReadText.CountLines(_text);
        var subtitle = new Label
        {
            Name = "ScreenReadResultSubtitle",
            Text = "Read from " + ScreenReadText.Summary(sourceLabel, lineCount, _text.Length),
            AutoSize = true,
            Font = new Font("Segoe UI", 9F, FontStyle.Regular),
            ForeColor = palette.TextSecondary,
            UseMnemonic = false,
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
        header.Controls.Add(heading, 0, 0);
        header.Controls.Add(subtitle, 0, 1);
        root.Controls.Add(header, 0, 0);

        var card = new CardPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14),
            Margin = new Padding(0, 10, 0, 10),
        };
        card.ApplyTheme(palette, palette.WindowBackground);
        _textBox = new TextBox
        {
            Name = "ScreenReadResultText",
            Multiline = true,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            ScrollBars = ScrollBars.Vertical,
            WordWrap = true,
            Dock = DockStyle.Fill,
            BackColor = palette.CardBackground,
            ForeColor = palette.TextPrimary,
            Font = new Font("Segoe UI", 10F, FontStyle.Regular),
            Text = _text,
            TabStop = true,
            ShortcutsEnabled = true,
            HideSelection = false,
            MaxLength = 0,
            AcceptsReturn = false,
            AcceptsTab = false,
            AccessibleName = ScreenReadMessages.ResultTextAccessibleName,
            AccessibleDescription = ScreenReadMessages.ResultReadyStatus,
        };
        _textBox.KeyDown += OnTextBoxKeyDown;
        card.Controls.Add(_textBox);
        root.Controls.Add(card, 0, 1);

        var footer = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 1,
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = palette.WindowBackground,
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _statusLabel = new Label
        {
            Name = "ScreenReadResultStatus",
            Text = ScreenReadMessages.ResultReadyStatus,
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Height = 38,
            Font = new Font("Segoe UI", 8.75F, FontStyle.Regular),
            ForeColor = palette.TextSecondary,
            BackColor = Color.Transparent,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 8, 0),
        };
        _copyButton = new ModernButton
        {
            Name = "ScreenReadResultCopy",
            Text = ScreenReadMessages.CopyTextLabel,
            AccessibleName = ScreenReadMessages.CopyTextLabel,
            Kind = ButtonKind.Primary,
            Size = new Size(116, 38),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            TabStop = true,
            Margin = new Padding(0, 0, 8, 0),
        };
        _copyButton.ApplyTheme(palette, palette.WindowBackground);
        _copyButton.Click += (_, _) => CopyAllText();
        _closeButton = new ModernButton
        {
            Name = "ScreenReadResultClose",
            Text = ScreenReadMessages.CloseLabel,
            AccessibleName = ScreenReadMessages.CloseLabel,
            Kind = ButtonKind.Secondary,
            Size = new Size(96, 38),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            TabStop = true,
            Margin = new Padding(0),
        };
        _closeButton.ApplyTheme(palette, palette.WindowBackground);
        _closeButton.Click += (_, _) => Close();
        footer.Controls.Add(_statusLabel, 0, 0);
        footer.Controls.Add(_copyButton, 1, 0);
        footer.Controls.Add(_closeButton, 2, 0);
        root.Controls.Add(footer, 0, 2);

        Controls.Add(root);
        AcceptButton = _copyButton;
        CancelButton = _closeButton;
    }

    private void OnTextBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter && e.Modifiers == Keys.None)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            CopyAllText();
        }
    }

    /// <summary>Copies all recognized text via the injected clipboard seam (internal so STA dialog tests can drive it).</summary>
    internal void CopyAllText()
    {
        if (_text.Length == 0)
        {
            ShowStatus(ScreenReadMessages.EmptyTextStatus, _palette.TextSecondary);
            return;
        }
        var copied = false;
        try { copied = _copyText(_text); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { copied = false; }
        if (copied)
        {
            _copied = true;
            ShowStatus(ScreenReadMessages.CopiedStatus, _palette.Success);
            return;
        }
        ShowStatus(ScreenReadMessages.CopyFailedStatus, _palette.Danger);
    }

    private void ShowStatus(string text, Color color)
    {
        _statusLabel.Text = text;
        _statusLabel.ForeColor = color;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (_token.CanBeCanceled)
        {
            _cancellationRegistration = _token.Register(() =>
            {
                try
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke(new Action(() =>
                        {
                            if (IsDisposed) return;
                            _cancelledByToken = true;
                            Close();
                        }));
                    }
                }
                catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException) { }
            });
        }
        if (_token.IsCancellationRequested)
        {
            _cancelledByToken = true;
            BeginInvoke(new Action(() => { if (!IsDisposed) Close(); }));
            return;
        }
        _textBox.SelectionStart = 0;
        _textBox.SelectionLength = 0;
        _textBox.Focus();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _cancellationRegistration.Dispose();
        base.OnFormClosed(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Close();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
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

    /// <summary>
    /// Shows the read-only result dialog on the UI thread (marshal via the main form) and blocks this caller (the
    /// system-command worker) until the user copies/closes it or the assistant token is cancelled. Never logs text.
    /// </summary>
    public static ScreenReadDialogOutcome Present(string text, string sourceLabel, CancellationToken token)
    {
        if (token.IsCancellationRequested) return ScreenReadDialogOutcome.TokenCancelled;
        Form? host = null;
        try
        {
            foreach (Form form in Application.OpenForms)
            {
                if (form is MainForm && !form.IsDisposed) { host = form; break; }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException) { }

        if (host is not MainForm mainHost) return ScreenReadDialogOutcome.UnavailableDialog;

        try
        {
            if (mainHost.InvokeRequired)
                return (ScreenReadDialogOutcome)mainHost.Invoke(new Func<ScreenReadDialogOutcome>(() => ShowFor(mainHost, text, sourceLabel, token)));
            return ShowFor(mainHost, text, sourceLabel, token);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or ThreadStateException)
        {
            return ScreenReadDialogOutcome.UnavailableDialog;
        }
    }

    private static ScreenReadDialogOutcome ShowFor(MainForm host, string text, string sourceLabel, CancellationToken token)
    {
        if (host.IsDisposed) return ScreenReadDialogOutcome.UnavailableDialog;
        if (token.IsCancellationRequested) return ScreenReadDialogOutcome.TokenCancelled;
        var palette = host.ScreenReadPalette;
        var ownerVisible = host.Visible && host.WindowState != FormWindowState.Minimized;
        using var dialog = new ScreenReadResultDialog(palette, text, sourceLabel, token, ownerVisible ? host : null);
        if (ownerVisible) dialog.ShowDialog(host);
        else dialog.ShowDialog();
        if (dialog.CancelledByToken) return ScreenReadDialogOutcome.TokenCancelled;
        return ScreenReadDialogOutcome.Closed(dialog.Copied);
    }
}
