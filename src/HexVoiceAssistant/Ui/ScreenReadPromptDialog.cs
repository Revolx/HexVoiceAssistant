using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Themed source picker for on-device screen reading (OCR): one button per physical screen (same OS-order labels as
/// the screenshot prompt), an Active window choice for the window that was active before the picker opened, and Cancel.
/// Mirrors ScreenshotPromptDialog: modal on the UI thread via Prompt(request), ownerless-friendly when the main window
/// is hidden/minimized, and quiet-harness windows stay off-screen/no-activate.
/// </summary>
internal sealed class ScreenReadPromptDialog : Form
{
    private readonly ThemePalette _palette;
    private readonly ScreenReadPromptRequest _request;
    private readonly List<ModernButton> _choiceButtons = new();
    private readonly ModernButton? _defaultChoiceButton;
    private readonly ModernButton _cancelButton;
    private CancellationTokenRegistration _cancellationRegistration;

    public ScreenReadPromptChoice Choice { get; private set; } = ScreenReadPromptChoice.Cancelled;

    public ScreenReadPromptDialog(ThemePalette palette, ScreenReadPromptRequest request, Form? owner = null)
    {
        _palette = palette;
        _request = request;
        Text = request.CopyToClipboard ? ScreenReadMessages.CopyPromptWindowTitle : ScreenReadMessages.PromptWindowTitle;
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
            var appIcon = Icon.ExtractAssociatedIcon(AppPaths.CurrentExecutablePath);
            if (appIcon is not null)
            {
                Icon = appIcon;
                ShowIcon = true;
            }
        }
        catch
        {
            // Icon is cosmetic; the picker still works without it.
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

        var choiceCount = request.Screens.Count + 1 + (request.ActiveWindowAvailable ? 1 : 0);
        const int width = 500;
        var height = Math.Min(700, 152 + choiceCount * 48);
        ClientSize = new Size(width, height);

        var heading = new Label
        {
            Name = "ScreenReadHeading",
            Text = request.CopyToClipboard ? ScreenReadMessages.CopyHeading : ScreenReadMessages.ReadHeading,
            AutoSize = true,
            Font = new Font("Segoe UI", 14F, FontStyle.Bold),
            ForeColor = palette.TextPrimary,
            UseMnemonic = false,
            Location = new Point(24, 20),
            BackColor = palette.CardBackground,
        };
        var prompt = new Label
        {
            Name = "ScreenReadPrompt",
            Text = request.CopyToClipboard ? ScreenReadMessages.CopyPrompt : ScreenReadMessages.ReadPrompt,
            AutoSize = true,
            Font = new Font("Segoe UI", 9.25F, FontStyle.Regular),
            ForeColor = palette.TextSecondary,
            UseMnemonic = false,
            Location = new Point(24, 58),
            BackColor = palette.CardBackground,
        };
        var privacy = new Label
        {
            Name = "ScreenReadPrivacy",
            Text = ScreenReadMessages.PrivacyNote,
            AutoSize = true,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Regular),
            ForeColor = palette.TextSecondary,
            UseMnemonic = false,
            Location = new Point(24, 88),
            BackColor = palette.CardBackground,
            AccessibleName = ScreenReadMessages.PrivacyNote,
        };
        Controls.Add(heading);
        Controls.Add(prompt);
        Controls.Add(privacy);

        // OS screen order is kept for labels/indices (same as the screenshot prompt), but the marked primary monitor is
        // the default button/Enter target wherever it sits in that order; Active window is the default when no monitor.
        ModernButton? defaultButton = null;
        var y = 124;
        foreach (var screen in request.Screens)
        {
            var captured = screen;
            var button = CreateChoiceButton(screen.Label, captured.IsPrimary ? ButtonKind.Primary : ButtonKind.Secondary, y, width);
            button.Name = "ScreenReadScreen" + captured.Index;
            button.Click += (_, _) => Select(ScreenReadPromptChoice.ForScreen(captured.Index), DialogResult.OK);
            _choiceButtons.Add(button);
            Controls.Add(button);
            if (captured.IsPrimary && defaultButton is null) defaultButton = button;
            y += 48;
        }

        if (request.ActiveWindowAvailable)
        {
            var active = CreateChoiceButton(ScreenReadMessages.ActiveWindowLabel,
                defaultButton is null ? ButtonKind.Primary : ButtonKind.Secondary, y, width);
            active.Name = "ScreenReadActiveWindow";
            active.AccessibleDescription = ScreenReadMessages.ActiveWindowDescription;
            active.Click += (_, _) => Select(ScreenReadPromptChoice.ActiveWindow, DialogResult.OK);
            _choiceButtons.Add(active);
            Controls.Add(active);
            if (defaultButton is null) defaultButton = active;
            y += 48;
        }

        _cancelButton = CreateChoiceButton(ScreenReadMessages.CancelLabel, ButtonKind.Secondary, y, width);
        _cancelButton.Name = "ScreenReadCancel";
        _cancelButton.Click += (_, _) => Select(ScreenReadPromptChoice.Cancelled, DialogResult.Cancel);
        _cancelButton.AccessibleName = ScreenReadMessages.CancelLabel;
        _choiceButtons.Add(_cancelButton);
        Controls.Add(_cancelButton);

        _defaultChoiceButton = defaultButton;
        CancelButton = _cancelButton;
        AcceptButton = defaultButton ?? (_choiceButtons.Count > 0 ? _choiceButtons[0] : _cancelButton);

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

    /// <summary>Applies one choice and closes the modal picker (internal so STA dialog tests can drive it without showing the window).</summary>
    internal void Select(ScreenReadPromptChoice choice, DialogResult result)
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
                            if (!IsDisposed) Select(ScreenReadPromptChoice.Cancelled, DialogResult.Cancel);
                        }));
                    }
                }
                catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException) { }
            });
        }
        if (_request.Token.IsCancellationRequested)
        {
            Select(ScreenReadPromptChoice.Cancelled, DialogResult.Cancel);
            return;
        }
        (_defaultChoiceButton ?? (_choiceButtons.Count > 0 ? _choiceButtons[0] : null))?.Focus();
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
                if (current < 0) current = _defaultChoiceButton is not null ? _choiceButtons.IndexOf(_defaultChoiceButton) : 0;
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
    /// Shows the picker on the UI thread (marshal via the main form) and blocks this caller (the system-command
    /// worker) until the user chooses. Returns Cancelled when there is no UI host, on cancellation, X/Esc, or failure.
    /// </summary>
    public static ScreenReadPromptChoice Prompt(ScreenReadPromptRequest request)
    {
        if (request.Token.IsCancellationRequested) return ScreenReadPromptChoice.Cancelled;
        Form? host = null;
        try
        {
            foreach (Form form in Application.OpenForms)
            {
                if (form is MainForm && !form.IsDisposed) { host = form; break; }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException) { }

        if (host is not MainForm mainHost) return ScreenReadPromptChoice.Cancelled;

        try
        {
            if (mainHost.InvokeRequired)
                return (ScreenReadPromptChoice)mainHost.Invoke(new Func<ScreenReadPromptChoice>(() => ShowFor(mainHost, request)));
            return ShowFor(mainHost, request);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or ThreadStateException)
        {
            return ScreenReadPromptChoice.Cancelled;
        }
    }

    private static ScreenReadPromptChoice ShowFor(MainForm host, ScreenReadPromptRequest request)
    {
        if (host.IsDisposed) return ScreenReadPromptChoice.Cancelled;
        var palette = host.ScreenReadPalette;
        var ownerVisible = host.Visible && host.WindowState != FormWindowState.Minimized;
        using var dialog = new ScreenReadPromptDialog(palette, request, ownerVisible ? host : null);
        var result = ownerVisible ? dialog.ShowDialog(host) : dialog.ShowDialog();
        return result == DialogResult.OK ? dialog.Choice : ScreenReadPromptChoice.Cancelled;
    }
}
