using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Test-only switches that keep automated UI runs from disturbing the desktop. Ignored unless the environment
/// variables are explicitly set by a harness: quiet windows start off-screen, have no taskbar button, and do not
/// steal focus; SKIP_LOADING builds the interface synchronously for functional tests; LOADING_MS holds the
/// loading view so a test can assert it.
/// </summary>
internal static class UiTestMode
{
    public static bool Quiet => IsSet("HEXVOICE_E2E_QUIET");

    public static bool SkipLoading => IsSet("HEXVOICE_E2E_SKIP_LOADING");

    /// <summary>Minimum time the startup loading view stays up (default 320 ms); test override for assertions.</summary>
    public static int LoadingHoldMs
    {
        get
        {
            var raw = Environment.GetEnvironmentVariable("HEXVOICE_E2E_LOADING_MS");
            return int.TryParse(raw, out var ms) && ms >= 0 ? Math.Min(ms, 15000) : 320;
        }
    }

    public static Point Offscreen => new(-3200, 40);

    public static void ApplyToForm(Form form)
    {
        if (!Quiet) return;
        form.ShowInTaskbar = false;
        form.StartPosition = FormStartPosition.Manual;
        form.Location = Offscreen;
        // WS_EX_NOACTIVATE keeps off-screen quiet windows and modal dialogs from taking foreground focus away
        // from whatever the user is working in (the harness still drives them with messages/UIA).
        form.HandleCreated += (_, _) =>
        {
            try
            {
                var style = GetWindowLong(form.Handle, GwlExStyle);
                SetWindowLong(form.Handle, GwlExStyle, style | WsExNoActivate);
            }
            catch
            {
                // Best-effort; ShowWithoutActivation still applies on the managed side.
            }
        };
    }

    /// <summary>Adds WS_EX_NOACTIVATE in quiet mode so even accessibility-driven clicks cannot pull the test window forward.</summary>
    public static CreateParams ApplyNoActivate(CreateParams cp)
    {
        if (Quiet) cp.ExStyle |= WsExNoActivate;
        return cp;
    }

    private const int GwlExStyle = -20;
    private const int WsExNoActivate = 0x08000000;

    [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    private static bool IsSet(string name) => string.Equals(Environment.GetEnvironmentVariable(name), "1", StringComparison.Ordinal);
}