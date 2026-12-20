using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>Geometry of one display as used by the floating overlay placement helper (pure data, unit testable).</summary>
internal readonly record struct OverlayScreen(Rectangle Bounds, Rectangle WorkingArea, bool IsPrimary);

/// <summary>
/// Picks the monitor the floating overlays should live on. The "active" monitor is the one hosting the
/// foreground window; when the foreground is the shell (desktop, taskbar, Start/Search), invalid, minimised or
/// has no usable rectangle, the cursor position decides; then the owner/main window; the primary display is the
/// last resort. This replaces the old hard-coded Screen.PrimaryScreen placement that put the bubbles on the left
/// monitor while the app and the user were on the right one.
///
/// The selection and placement maths are pure (fake OverlayScreen data in the unit tests). The Win32 wrappers at
/// the bottom only gather live rectangles/points and re-assert topmost z-order without activating the overlay.
/// </summary>
internal static class OverlayMonitor
{
    public const int DefaultDpi = 96;
    public const int SwShowNoActivate = 4;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;
    private static readonly IntPtr HwndTopMost = new(-1);

    // Shell/desktop windows that cover a monitor (or the whole virtual desktop) and therefore say nothing about
    // which monitor the user is actively working on. Their foreground rectangle falls back to the cursor instead.
    private static readonly HashSet<string> ShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "MultitaskingViewFrame",
        "ForegroundStaging",
        "Windows.UI.Core.CoreWindow",
        "XamlExplorerHostIslandWindow",
        "ApplicationManager_ImmersiveShellWindow",
        "DV2ControlHost",
        "Shell_InputSwitchTopLevelWindow",
    };

    /// <summary>True for classes that belong to the desktop/taskbar/Start shell rather than a real app window.</summary>
    public static bool IsShellClass(string? className) =>
        !string.IsNullOrWhiteSpace(className) && ShellClasses.Contains(className.Trim());

    public static bool IsUsableRect(Rectangle rect) => rect.Width > 0 && rect.Height > 0;

    /// <summary>
    /// Live overlay rule: the assistant's own main window decides first while it is visible (the bubble belongs
    /// with the window the user is using; a full-screen browser on another monitor may hold the OS foreground even
    /// while the app and cursor are on a second screen). Once the main window is minimized/hidden, fall back to the
    /// foreground-window → cursor → primary order of <see cref="Choose"/>.
    /// </summary>
    public static OverlayScreen ChoosePreferred(IReadOnlyList<OverlayScreen>? screens, Rectangle? mainWindow, Rectangle? foregroundWindow, Point? cursor)
    {
        if (screens is null || screens.Count == 0) return DefaultScreen();
        if (mainWindow is { } main && IsUsableRect(main) && FindScreenForRect(screens, main) is { } byMain)
            return byMain;
        return Choose(screens, foregroundWindow, cursor, null);
    }

    /// <summary>
    /// Pure monitor choice. <paramref name="foregroundWindow"/> and <paramref name="fallbackWindow"/> are screen-space
    /// rectangles; callers pass null for the foreground when it is the shell/desktop or otherwise unusable.
    /// </summary>
    public static OverlayScreen Choose(IReadOnlyList<OverlayScreen>? screens, Rectangle? foregroundWindow, Point? cursor, Rectangle? fallbackWindow)
    {
        if (screens is null || screens.Count == 0) return DefaultScreen();

        if (foregroundWindow is { } foreground && IsUsableRect(foreground) && FindScreenForRect(screens, foreground) is { } byForeground)
            return byForeground;
        if (cursor is { } point && FindScreenForPoint(screens, point) is { } byCursor)
            return byCursor;
        if (fallbackWindow is { } fallback && IsUsableRect(fallback) && FindScreenForRect(screens, fallback) is { } byFallback)
            return byFallback;
        for (var i = 0; i < screens.Count; i++)
        {
            if (screens[i].IsPrimary) return screens[i];
        }
        return screens[0];
    }

    /// <summary>The screen with the largest overlap with <paramref name="rect"/>; null when it overlaps none.</summary>
    public static OverlayScreen? FindScreenForRect(IReadOnlyList<OverlayScreen>? screens, Rectangle rect)
    {
        if (screens is null || screens.Count == 0 || rect.Width <= 0 || rect.Height <= 0) return null;
        OverlayScreen? best = null;
        long bestArea = 0;
        for (var i = 0; i < screens.Count; i++)
        {
            var overlap = Rectangle.Intersect(screens[i].Bounds, rect);
            long area = (long)overlap.Width * overlap.Height;
            if (area > bestArea)
            {
                bestArea = area;
                best = screens[i];
            }
        }
        return bestArea > 0 ? best : null;
    }

    /// <summary>The screen whose bounds contain <paramref name="point"/> (negative Top/Left are handled).</summary>
    public static OverlayScreen? FindScreenForPoint(IReadOnlyList<OverlayScreen>? screens, Point point)
    {
        if (screens is null || screens.Count == 0) return null;
        for (var i = 0; i < screens.Count; i++)
        {
            if (screens[i].Bounds.Contains(point)) return screens[i];
        }
        return null;
    }

    /// <summary>Windows per-monitor DPI as a scale factor clamped to at least 1 (matches the bubbles' PixelScale).</summary>
    public static float ScaleForDpi(int dpi) => Math.Max(1f, dpi / (float)DefaultDpi);

    /// <summary>Logical overlay size scaled for the monitor DPI the same way the bubbles size themselves.</summary>
    public static Size ScaleSize(Size logicalSize, int dpi)
    {
        var scale = ScaleForDpi(dpi);
        return new Size(
            Math.Max(1, (int)Math.Round(logicalSize.Width * scale)),
            Math.Max(1, (int)Math.Round(logicalSize.Height * scale)));
    }

    /// <summary>
    /// Places an overlay (already scaled window size) at one of the six corners of the chosen monitor's working
    /// area, using the margin and clamping rules of <see cref="OverlayPosition.Compute"/>.
    /// </summary>
    public static Point ComputeForScreen(OverlayScreen screen, Size windowSize, int dpi, string? position) =>
        OverlayPosition.Compute(screen.WorkingArea, windowSize, ScaleForDpi(dpi), position);

    private static OverlayScreen DefaultScreen() => new(new Rectangle(0, 0, 1280, 720), new Rectangle(0, 0, 1280, 720), IsPrimary: true);

    // ----- live screen / window selection -----

    /// <summary>Resolves the overlay monitor: main app window when visible, else foreground window → cursor → primary.</summary>
    public static OverlayScreen ActiveScreen(Form? exclude = null)
    {
        OverlayScreen[] screens;
        try
        {
            var all = Screen.AllScreens;
            screens = new OverlayScreen[all.Length];
            for (var i = 0; i < all.Length; i++)
            {
                var screen = all[i];
                screens[i] = new OverlayScreen(screen.Bounds, screen.WorkingArea, screen.Primary);
            }
        }
        catch
        {
            screens = Array.Empty<OverlayScreen>();
        }
        if (screens.Length == 0) return DefaultScreen();

        return ChoosePreferred(screens, TryMainWindowRect(exclude), TryForegroundWindowRect(), TryCursorPosition());
    }

    /// <summary>
    /// The foreground window's screen rectangle, or null when the foreground is the desktop/taskbar/Start shell, is
    /// not visible/minimised, or has no usable rectangle (the pure chooser then falls back to the cursor).
    /// </summary>
    public static Rectangle? TryForegroundWindowRect()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return null;
        if (hwnd == GetShellWindow() || hwnd == GetDesktopWindow()) return null;
        if (!IsWindowVisible(hwnd) || IsIconic(hwnd)) return null;
        if (IsShellClass(GetWindowClassName(hwnd))) return null;
        return TryWindowRect(hwnd);
    }

    /// <summary>The window rectangle in screen coordinates; null for an invalid/empty window rectangle.</summary>
    public static Rectangle? TryWindowRect(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return null;
        if (!GetWindowRect(hwnd, out var rect)) return null;
        var bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        return IsUsableRect(bounds) ? bounds : null;
    }

    public static string? GetWindowClassName(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return null;
        var builder = new StringBuilder(256);
        var length = GetClassName(hwnd, builder, builder.Capacity);
        return length > 0 ? builder.ToString(0, length) : null;
    }

    public static Point? TryCursorPosition() => GetCursorPos(out var point) ? new Point(point.X, point.Y) : null;

    /// <summary>The main application window's rectangle (never the overlays themselves) used as the last non-primary fallback.</summary>
    public static Rectangle? TryMainWindowRect(Form? exclude = null)
    {
        try
        {
            foreach (Form form in Application.OpenForms)
            {
                if (form is null || form.IsDisposed || ReferenceEquals(form, exclude)) continue;
                if (form is HandsFreeBubble or VolumeBubble) continue;
                if (!form.Visible || form.WindowState == FormWindowState.Minimized) continue;
                var bounds = form.Bounds;
                if (IsUsableRect(bounds)) return bounds;
            }
        }
        catch
        {
            // Form collection can change mid-enumeration; the caller still falls back to the cursor/primary screen.
        }
        return null;
    }

    // ----- z-order hardening (never activates or focuses the overlay) -----

    /// <summary>
    /// Re-asserts an already-visible overlay as a topmost, non-activating window above other topmost windows
    /// without moving, resizing or focusing it. Safe to call on every show/update.
    /// </summary>
    public static void ReassertTopMost(IntPtr handle)
    {
        if (handle == IntPtr.Zero) return;
        SetWindowPos(handle, HwndTopMost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow);
    }

    /// <summary>Shows an overlay without activating it (SW_SHOWNOACTIVATE).</summary>
    public static void ShowNoActivate(IntPtr handle)
    {
        if (handle == IntPtr.Zero) return;
        ShowWindow(handle, SwShowNoActivate);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetDesktopWindow();
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder className, int maxCount);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint point);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
}
