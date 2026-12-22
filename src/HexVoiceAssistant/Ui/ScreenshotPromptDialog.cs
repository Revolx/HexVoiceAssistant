using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Themed screenshot prompt shown for immediate "take a screenshot" (non-dry-run): one button per physical screen
/// in OS order, All monitors, ShareX when detected, and Cancel. Modal on the UI thread via Prompt(request); works
/// ownerless when the main window is hidden/minimized and keeps quiet-harness windows off-screen/no-activate.
/// </summary>
internal sealed class ScreenshotPromptDialog : Form
{
    private readonly ThemePalette _palette;
    private readonly ScreenshotPromptRequest _request;
    private readonly List<ModernButton> _choiceButtons = new();
    private readonly ModernButton _cancelButton;
    private readonly CheckBox _copyCheckBox;
    private CancellationTokenRegistration _cancellationRegistration;

    public ScreenshotPromptChoice Choice { get; private set; } = ScreenshotPromptChoice.Cancelled;

    public ScreenshotPromptDialog(ThemePalette palette, ScreenshotPromptRequest request, Form? owner = null)
    {
        _palette = palette;
        _request = request;
        Text = "Take a screenshot - " + AppInfo.Name;
        Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = owner is not null ? FormStartPosition.CenterParent : FormStartPosition.Manual;
        BackColor = palette.CardBackground;
        ForeColor = palette.TextPrimary;
        TopMost = true;
        ShowInTaskbar = false;
        ShowIcon = false;
        try
        {
            // 0.35: show the app icon in this dialog's title bar (same associated icon as the main window).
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
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        KeyPreview = true;

        if (UiTestMode.Quiet)
        {
            StartPosition = FormStartPosition.Manual;
            Location = UiTestMode.Offscreen;
            ShowInTaskbar = false;
        }

        var choiceCount = request.Screens.Count + 2 + (request.ShareXAvailable ? 1 : 0);
        const int width = 500;
        var height = Math.Min(700, 128 + choiceCount * 48 + 20);
        ClientSize = new Size(width, height);

        var heading = new Label
        {
            Text = "Take a screenshot",
            AutoSize = true,
            Font = new Font("Segoe UI", 14F, FontStyle.Bold),
            ForeColor = palette.TextPrimary,
            UseMnemonic = false,
            Location = new Point(24, 20),
            BackColor = palette.CardBackground,
        };
        var prompt = new Label
        {
            Text = "What should I capture?",
            AutoSize = true,
            Font = new Font("Segoe UI", 9.25F, FontStyle.Regular),
            ForeColor = palette.TextSecondary,
            UseMnemonic = false,
            Location = new Point(24, 58),
            BackColor = palette.CardBackground,
        };
        Controls.Add(heading);
        Controls.Add(prompt);

        // 0.33: destination checkbox (default off). ShareX ignores it; Cancel does nothing; screen/all choices
        // copy the captured image to the clipboard instead of saving a file.
        _copyCheckBox = new CheckBox
        {
            Text = "Copy to clipboard instead of saving",
            AccessibleName = "Copy to clipboard instead of saving",
            AutoSize = true,
            Checked = false,
            TabStop = true,
            UseVisualStyleBackColor = false,
            UseMnemonic = false,
            ForeColor = palette.TextPrimary,
            BackColor = palette.CardBackground,
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point),
            Location = new Point(24, 88),
        };
        Controls.Add(_copyCheckBox);

        var y = 128;
        foreach (var screen in request.Screens)
        {
            var captured = screen;
            var button = CreateChoiceButton(screen.Label, captured.Index == 0 ? ButtonKind.Primary : ButtonKind.Secondary, y, width);
            button.Click += (_, _) => Select(ScreenshotPromptChoice.ForScreen(captured.Index, _copyCheckBox.Checked), DialogResult.OK);
            _choiceButtons.Add(button);
            Controls.Add(button);
            y += 48;
        }

        var all = CreateChoiceButton("All monitors", ButtonKind.Secondary, y, width);
        all.Click += (_, _) => Select(ScreenshotPromptChoice.AllMonitors with { CopyToClipboard = _copyCheckBox.Checked }, DialogResult.OK);
        _choiceButtons.Add(all);
        Controls.Add(all);
        y += 48;

        if (request.ShareXAvailable)
        {
            var sharex = CreateChoiceButton("ShareX", ButtonKind.Secondary, y, width);
            sharex.Click += (_, _) => Select(ScreenshotPromptChoice.ShareX, DialogResult.OK);
            _choiceButtons.Add(sharex);
            Controls.Add(sharex);
            y += 48;
        }

        _cancelButton = CreateChoiceButton("Cancel", ButtonKind.Secondary, y, width);
        _cancelButton.Click += (_, _) => Select(ScreenshotPromptChoice.Cancelled, DialogResult.Cancel);
        _cancelButton.AccessibleName = "Cancel";
        _choiceButtons.Add(_cancelButton);
        Controls.Add(_cancelButton);

        CancelButton = _cancelButton;
        AcceptButton = _choiceButtons.Count > 0 ? _choiceButtons[0] : _cancelButton;

        if (owner is null && !UiTestMode.Quiet)
        {
            // Ownerless (app hidden/minimized): centre on the active foreground monitor (or primary).
            try
            {
                var foreground = NativeMethods.GetForegroundWindow();
                var screen = foreground != IntPtr.Zero ? Screen.FromHandle(foreground) : Screen.PrimaryScreen;
                var working = (screen ?? Screen.PrimaryScreen)?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
                var size = Size;
                Location = new Point(
                    working.Left + Math.Max(0, (working.Width - size.Width) / 2),
                    working.Top + Math.Max(0, (working.Height - size.Height) / 2));
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or ExternalException)
            {
                StartPosition = FormStartPosition.CenterScreen;
            }
        }
    }

    private ModernButton CreateChoiceButton(string text, ButtonKind kind, int y, int width)
    {
        var button = new ModernButton
        {
            Text = text,
            AccessibleName = text,
            Kind = kind,
            Size = new Size(width - 48, 40),
            Location = new Point(24, y),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            TabStop = true,
        };
        button.ApplyTheme(_palette, _palette.CardBackground);
        return button;
    }

    private void Select(ScreenshotPromptChoice choice, DialogResult result)
    {
        Choice = choice;
        DialogResult = result;
        Close();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (_request.Token.CanBeCanceled)
        {
            _cancellationRegistration = _request.Token.Register(() =>
            {
                try
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke(new Action(() =>
                        {
                            if (!IsDisposed) Select(ScreenshotPromptChoice.Cancelled, DialogResult.Cancel);
                        }));
                    }
                }
                catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException) { }
            });
        }
        if (_request.Token.IsCancellationRequested)
        {
            Select(ScreenshotPromptChoice.Cancelled, DialogResult.Cancel);
            return;
        }
        if (_choiceButtons.Count > 0) _choiceButtons[0].Focus();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _cancellationRegistration.Dispose();
        base.OnFormClosed(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        if (key is Keys.Left or Keys.Up or Keys.Right or Keys.Down)
        {
            if (_choiceButtons.Count > 0)
            {
                var current = _choiceButtons.FindIndex(b => b.ContainsFocus || ReferenceEquals(b, ActiveControl));
                if (current < 0) current = 0;
                var delta = key is Keys.Left or Keys.Up ? -1 : 1;
                var next = (current + delta + _choiceButtons.Count) % _choiceButtons.Count;
                _choiceButtons[next].Focus();
                return true;
            }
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
    /// Shows the prompt on the UI thread (marshal via the main form) and blocks this caller (the system-command
    /// worker) until the user chooses. Returns Cancelled when there is no UI host, on cancellation, X/Esc, or failure.
    /// </summary>
    public static ScreenshotPromptChoice Prompt(ScreenshotPromptRequest request)
    {
        if (request.Token.IsCancellationRequested) return ScreenshotPromptChoice.Cancelled;
        Form? host = null;
        try
        {
            foreach (Form form in Application.OpenForms)
            {
                if (form is MainForm && !form.IsDisposed) { host = form; break; }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException) { }

        if (host is not MainForm mainHost) return ScreenshotPromptChoice.Cancelled;

        try
        {
            if (mainHost.InvokeRequired)
                return (ScreenshotPromptChoice)mainHost.Invoke(new Func<ScreenshotPromptChoice>(() => ShowFor(mainHost, request)));
            return ShowFor(mainHost, request);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or ThreadStateException)
        {
            return ScreenshotPromptChoice.Cancelled;
        }
    }

    private static ScreenshotPromptChoice ShowFor(MainForm host, ScreenshotPromptRequest request)
    {
        if (host.IsDisposed) return ScreenshotPromptChoice.Cancelled;
        var palette = host.ScreenshotPromptPalette;
        var ownerVisible = host.Visible && host.WindowState != FormWindowState.Minimized;
        using var dialog = new ScreenshotPromptDialog(palette, request, ownerVisible ? host : null);
        var result = ownerVisible ? dialog.ShowDialog(host) : dialog.ShowDialog();
        return result == DialogResult.OK ? dialog.Choice : ScreenshotPromptChoice.Cancelled;
    }
}
