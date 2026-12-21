using System.ComponentModel;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>Window rectangle in screen pixels (outer window bounds).</summary>
public sealed record WindowBounds(int Left, int Top, int Width, int Height);

/// <summary>One monitor's working area (taskbar excluded), in Screen.AllScreens order.</summary>
public sealed record MonitorInfo(int Left, int Top, int Width, int Height, bool Primary);

/// <summary>Pure window-placement geometry (unit-tested with fake monitor layouts).</summary>
public static class WindowLayoutMath
{
    public static WindowBounds SnapRect(MonitorInfo monitor, bool left)
    {
        var half = monitor.Width / 2;
        return left
            ? new WindowBounds(monitor.Left, monitor.Top, half, monitor.Height)
            : new WindowBounds(monitor.Left + half, monitor.Top, monitor.Width - half, monitor.Height);
    }

    /// <summary>Centres the window's normal size on the target working area, clamping its size to fit.</summary>
    public static WindowBounds CenteredClamped(WindowBounds normal, MonitorInfo target)
    {
        var width = Math.Clamp(normal.Width, 1, Math.Max(1, target.Width));
        var height = Math.Clamp(normal.Height, 1, Math.Max(1, target.Height));
        return new WindowBounds(
            target.Left + (target.Width - width) / 2,
            target.Top + (target.Height - height) / 2,
            width,
            height);
    }

    public static int NextMonitorIndex(int currentIndex, int count, int direction)
    {
        if (count <= 0) return -1;
        var current = ((currentIndex % count) + count) % count;
        return ((current + (direction >= 0 ? 1 : -1)) % count + count) % count;
    }

    /// <summary>Index of the monitor a rectangle mostly lives on (largest intersection, then nearest centre).</summary>
    public static int MonitorIndexForRect(IReadOnlyList<MonitorInfo> monitors, WindowBounds window)
    {
        if (monitors.Count == 0) return -1;
        var best = 0;
        long bestArea = -1;
        double bestDistance = double.MaxValue;
        var cx = window.Left + window.Width / 2.0;
        var cy = window.Top + window.Height / 2.0;
        for (var i = 0; i < monitors.Count; i++)
        {
            var monitor = monitors[i];
            var left = Math.Max(window.Left, monitor.Left);
            var top = Math.Max(window.Top, monitor.Top);
            var right = Math.Min(window.Left + window.Width, monitor.Left + monitor.Width);
            var bottom = Math.Min(window.Top + window.Height, monitor.Top + monitor.Height);
            long area = right > left && bottom > top ? (long)(right - left) * (bottom - top) : 0;
            var mx = monitor.Left + monitor.Width / 2.0;
            var my = monitor.Top + monitor.Height / 2.0;
            var distance = (cx - mx) * (cx - mx) + (cy - my) * (cy - my);
            if (area > bestArea || (area == bestArea && distance < bestDistance))
            {
                best = i;
                bestArea = area;
                bestDistance = distance;
            }
        }
        return best;
    }

    public static bool BoundsMatch(WindowBounds a, WindowBounds b, int tolerance = 3) =>
        Math.Abs(a.Left - b.Left) <= tolerance &&
        Math.Abs(a.Top - b.Top) <= tolerance &&
        Math.Abs(a.Width - b.Width) <= tolerance &&
        Math.Abs(a.Height - b.Height) <= tolerance;

    public static bool CenterInside(WindowBounds window, MonitorInfo monitor)
    {
        var cx = window.Left + window.Width / 2;
        var cy = window.Top + window.Height / 2;
        return cx >= monitor.Left && cx < monitor.Left + monitor.Width &&
               cy >= monitor.Top && cy < monitor.Top + monitor.Height;
    }
}

/// <summary>Thin Win32/Screen seam for SystemWindowManager (fakeable in unit tests).</summary>
internal interface IWindowPlatform
{
    long GetForegroundWindow();
    bool IsWindow(long hwnd);
    bool IsWindowVisible(long hwnd);
    bool IsIconic(long hwnd);
    bool IsZoomed(long hwnd);
    WindowBounds GetWindowRect(long hwnd);
    string GetClassName(long hwnd);
    string GetWindowTitle(long hwnd);
    uint GetWindowProcessId(long hwnd);
    string? GetProcessName(uint pid);
    bool ShowWindow(long hwnd, int command);
    bool SetWindowPos(long hwnd, WindowBounds bounds);
    bool SetForegroundWindow(long hwnd);
    bool BringWindowToTop(long hwnd);
    bool IsTopmost(long hwnd);
    bool SetTopmost(long hwnd, bool topmost);
    IReadOnlyList<MonitorInfo> GetMonitors();
}

internal sealed class Win32WindowPlatform : IWindowPlatform
{
    public long GetForegroundWindow() => NativeMethods.GetForegroundWindow().ToInt64();

    public bool IsWindow(long hwnd) => hwnd != 0 && NativeMethods.IsWindow(new IntPtr(hwnd));

    public bool IsWindowVisible(long hwnd) => hwnd != 0 && NativeMethods.IsWindowVisible(new IntPtr(hwnd));

    public bool IsIconic(long hwnd) => hwnd != 0 && NativeMethods.IsIconic(new IntPtr(hwnd));

    public bool IsZoomed(long hwnd) => hwnd != 0 && NativeMethods.IsZoomed(new IntPtr(hwnd));

    public WindowBounds GetWindowRect(long hwnd)
    {
        if (hwnd == 0 || !NativeMethods.GetWindowRect(new IntPtr(hwnd), out var rect))
            return new WindowBounds(0, 0, 0, 0);
        return new WindowBounds(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
    }

    public string GetClassName(long hwnd)
    {
        var builder = new System.Text.StringBuilder(256);
        return NativeMethods.GetClassName(new IntPtr(hwnd), builder, builder.Capacity) > 0 ? builder.ToString() : string.Empty;
    }

    public string GetWindowTitle(long hwnd)
    {
        var length = NativeMethods.GetWindowTextLength(new IntPtr(hwnd));
        if (length <= 0) return string.Empty;
        var builder = new System.Text.StringBuilder(length + 2);
        return NativeMethods.GetWindowText(new IntPtr(hwnd), builder, builder.Capacity) > 0 ? builder.ToString() : string.Empty;
    }

    public uint GetWindowProcessId(long hwnd) => NativeMethods.GetWindowThreadProcessId(new IntPtr(hwnd), out var pid) != 0 ? pid : 0;

    public string? GetProcessName(uint pid)
    {
        if (pid == 0) return null;
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById((int)pid);
            return process.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception or NotSupportedException)
        {
            return null;
        }
    }

    public bool ShowWindow(long hwnd, int command) => NativeMethods.ShowWindow(new IntPtr(hwnd), command);

    public bool SetWindowPos(long hwnd, WindowBounds bounds) =>
        NativeMethods.SetWindowPos(new IntPtr(hwnd), IntPtr.Zero, bounds.Left, bounds.Top, bounds.Width, bounds.Height,
            NativeMethods.SwpNoZorder | NativeMethods.SwpNoActivate);

    public bool SetForegroundWindow(long hwnd) => NativeMethods.SetForegroundWindow(new IntPtr(hwnd));

    public bool BringWindowToTop(long hwnd) => NativeMethods.BringWindowToTop(new IntPtr(hwnd));

    public bool IsTopmost(long hwnd)
    {
        if (hwnd == 0) return false;
        var exStyle = NativeMethods.GetWindowLongPtr(new IntPtr(hwnd), NativeMethods.GwlExStyle).ToInt64();
        return (exStyle & NativeMethods.WsExTopmost) != 0;
    }

    public bool SetTopmost(long hwnd, bool topmost) =>
        NativeMethods.SetWindowPos(new IntPtr(hwnd), topmost ? NativeMethods.HwndTopmost : NativeMethods.HwndNotTopmost,
            0, 0, 0, 0, NativeMethods.SwpNoMove | NativeMethods.SwpNoSize | NativeMethods.SwpNoActivate);

    public IReadOnlyList<MonitorInfo> GetMonitors() =>
        Screen.AllScreens.Select(screen =>
        {
            var wa = screen.WorkingArea;
            return new MonitorInfo(wa.Left, wa.Top, wa.Width, wa.Height, screen.Primary);
        }).ToArray();
}

/// <summary>
/// Max/restore/snap/move for the active foreground window or a named running app's best window. Real Win32
/// operations via IWindowPlatform (injectable); verifies IsZoomed / window rect and reports failures honestly.
/// </summary>
internal sealed class SystemWindowManager
{
    public enum WindowOpOutcome
    {
        Success,
        NoTarget,
        ShellTarget,
        MonitorNotFound,
        Failed,
    }

    public sealed record WindowOpResult(
        WindowOpOutcome Outcome,
        string DisplayName = "",
        string? Detail = null,
        int MonitorNumber = 0,
        int MonitorCount = 0,
        WindowBounds? Bounds = null);

    private const int VerifyPollMilliseconds = 20;
    private const int VerifyAttempts = 20;

    private readonly IWindowPlatform _platform;

    public SystemWindowManager(IWindowPlatform? platform = null)
    {
        _platform = platform ?? new Win32WindowPlatform();
    }

    // ----- active window variants -----

    public WindowOpResult MaximizeActive() => WithActive((hwnd, name) => Maximize(hwnd, name));
    public WindowOpResult RestoreActive() => WithActive((hwnd, name) => Restore(hwnd, name, activate: false));
    public WindowOpResult SnapActive(bool left) => WithActive((hwnd, name) => Snap(hwnd, name, left));
    public WindowOpResult MoveActive(int? monitorNumber, int direction) => WithActive((hwnd, name) => Move(hwnd, name, monitorNumber, direction));
    public WindowOpResult CenterActive() => WithActive((hwnd, name) => Center(hwnd, name));
    public WindowOpResult TopmostActive(bool on) => WithActive((hwnd, name) => Topmost(hwnd, name, on));

    // ----- named app variants (caller resolved a unique RunningAppCatalog match) -----

    public WindowOpResult MaximizeNamed(long hwnd, string displayName) => Maximize(hwnd, displayName);
    public WindowOpResult RestoreNamed(long hwnd, string displayName) => Restore(hwnd, displayName, activate: true);
    public WindowOpResult SnapNamed(long hwnd, string displayName, bool left) => Snap(hwnd, displayName, left);
    public WindowOpResult MoveNamed(long hwnd, string displayName, int? monitorNumber, int direction) => Move(hwnd, displayName, monitorNumber, direction);
    public WindowOpResult CenterNamed(long hwnd, string displayName) => Center(hwnd, displayName);
    public WindowOpResult TopmostNamed(long hwnd, string displayName, bool on) => Topmost(hwnd, displayName, on);

    private WindowOpResult WithActive(Func<long, string, WindowOpResult> operation)
    {
        var hwnd = _platform.GetForegroundWindow();
        if (hwnd == 0 || !_platform.IsWindow(hwnd) || !_platform.IsWindowVisible(hwnd))
            return new WindowOpResult(WindowOpOutcome.NoTarget, Detail: "There is no active window to change.");

        var className = _platform.GetClassName(hwnd);
        var title = _platform.GetWindowTitle(hwnd).Trim();
        if (RunningAppCatalog.IsExcludedWindowClass(className) || RunningAppCatalog.IsExcludedTitle(title))
            return new WindowOpResult(WindowOpOutcome.ShellTarget, Detail: "I can't change the desktop, taskbar or Start window.");
        if (className.Equals("Windows.UI.Core.CoreWindow", StringComparison.OrdinalIgnoreCase))
            return new WindowOpResult(WindowOpOutcome.ShellTarget, Detail: "I can't change the desktop, taskbar or Start window.");

        // The user's own foreground app (including Hex's main window) is allowed for active-window phrases.
        var display = title.Length > 0 ? Clip(title, 70) : (_platform.GetProcessName(_platform.GetWindowProcessId(hwnd)) ?? "the active window");
        return operation(hwnd, display);
    }

    private WindowOpResult Maximize(long hwnd, string display)
    {
        if (!_platform.IsWindow(hwnd)) return Failed(display, "That window is no longer open.");
        if (_platform.IsZoomed(hwnd)) return new WindowOpResult(WindowOpOutcome.Success, display, Bounds: _platform.GetWindowRect(hwnd));
        try
        {
            _platform.ShowWindow(hwnd, NativeMethods.SwMaximize);
            if (WaitFor(() => _platform.IsZoomed(hwnd)))
                return new WindowOpResult(WindowOpOutcome.Success, display, Bounds: _platform.GetWindowRect(hwnd));
            return Failed(display, "Windows did not maximize the window.");
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or EntryPointNotFoundException)
        {
            return Failed(display, ex.Message);
        }
    }

    private WindowOpResult Restore(long hwnd, string display, bool activate)
    {
        if (!_platform.IsWindow(hwnd)) return Failed(display, "That window is no longer open.");
        try
        {
            if (_platform.IsIconic(hwnd) || _platform.IsZoomed(hwnd))
                _platform.ShowWindow(hwnd, NativeMethods.SwRestore);
            if (!WaitFor(() => !_platform.IsIconic(hwnd) && !_platform.IsZoomed(hwnd)))
                return Failed(display, "Windows did not restore the window.");
            if (activate)
            {
                _platform.BringWindowToTop(hwnd);
                _platform.SetForegroundWindow(hwnd);
            }
            return new WindowOpResult(WindowOpOutcome.Success, display, Bounds: _platform.GetWindowRect(hwnd));
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or EntryPointNotFoundException)
        {
            return Failed(display, ex.Message);
        }
    }

    private WindowOpResult Snap(long hwnd, string display, bool left)
    {
        if (!_platform.IsWindow(hwnd)) return Failed(display, "That window is no longer open.");
        try
        {
            if (!EnsureRestored(hwnd))
                return Failed(display, "Windows did not restore the window before snapping it.");
            var monitors = _platform.GetMonitors();
            if (monitors.Count == 0) return Failed(display, "No monitor information is available.");
            var bounds = _platform.GetWindowRect(hwnd);
            var monitorIndex = WindowLayoutMath.MonitorIndexForRect(monitors, bounds);
            if (monitorIndex < 0) monitorIndex = 0;
            var target = WindowLayoutMath.SnapRect(monitors[monitorIndex], left);
            if (!_platform.SetWindowPos(hwnd, target))
                return Failed(display, "Windows refused to move the window.");
            WindowBounds? actual = null;
            var matched = WaitFor(() =>
            {
                actual = _platform.GetWindowRect(hwnd);
                return WindowLayoutMath.BoundsMatch(actual, target);
            });
            if (!matched) return Failed(display, "The window did not land on the snapped bounds.");
            return new WindowOpResult(WindowOpOutcome.Success, display, MonitorNumber: monitorIndex + 1, MonitorCount: monitors.Count, Bounds: actual);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or EntryPointNotFoundException)
        {
            return Failed(display, ex.Message);
        }
    }

    private WindowOpResult Move(long hwnd, string display, int? monitorNumber, int direction)
    {
        if (!_platform.IsWindow(hwnd)) return Failed(display, "That window is no longer open.");
        try
        {
            var monitors = _platform.GetMonitors();
            if (monitors.Count == 0)
                return new WindowOpResult(WindowOpOutcome.MonitorNotFound, display, "No monitor information is available.");
            int targetIndex;
            if (monitorNumber.HasValue)
            {
                if (monitorNumber.Value < 1 || monitorNumber.Value > monitors.Count)
                {
                    return new WindowOpResult(
                        WindowOpOutcome.MonitorNotFound,
                        display,
                        "There is no monitor " + monitorNumber.Value + " (this PC has " + monitors.Count + ").",
                        MonitorCount: monitors.Count);
                }
                targetIndex = monitorNumber.Value - 1;
            }
            else
            {
                var current = WindowLayoutMath.MonitorIndexForRect(monitors, _platform.GetWindowRect(hwnd));
                if (current < 0) current = 0;
                targetIndex = WindowLayoutMath.NextMonitorIndex(current, monitors.Count, direction);
                if (targetIndex < 0) targetIndex = 0;
            }

            if (!EnsureRestored(hwnd))
                return Failed(display, "Windows did not restore the window before moving it.");
            var normal = _platform.GetWindowRect(hwnd);
            var targetMonitor = monitors[targetIndex];
            var target = WindowLayoutMath.CenteredClamped(normal, targetMonitor);
            if (!_platform.SetWindowPos(hwnd, target))
                return Failed(display, "Windows refused to move the window.");
            var matched = WaitFor(() =>
            {
                var actual = _platform.GetWindowRect(hwnd);
                return WindowLayoutMath.CenterInside(actual, targetMonitor);
            });
            if (!matched) return Failed(display, "The window did not move to the requested monitor.");
            return new WindowOpResult(
                WindowOpOutcome.Success,
                display,
                MonitorNumber: targetIndex + 1,
                MonitorCount: monitors.Count,
                Bounds: _platform.GetWindowRect(hwnd));
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or EntryPointNotFoundException)
        {
            return Failed(display, ex.Message);
        }
    }

    /// <summary>Restore if needed, then centre the restored/normal size on the current monitor's working area (clamped if larger).</summary>
    private WindowOpResult Center(long hwnd, string display)
    {
        if (!_platform.IsWindow(hwnd)) return Failed(display, "That window is no longer open.");
        try
        {
            if (!EnsureRestored(hwnd)) return Failed(display, "Windows did not restore the window before centring it.");
            var normal = _platform.GetWindowRect(hwnd);
            var monitors = _platform.GetMonitors();
            if (monitors.Count == 0) return Failed(display, "No monitors were found.");
            var index = WindowLayoutMath.MonitorIndexForRect(monitors, normal);
            if (index < 0) index = 0;
            var target = WindowLayoutMath.CenteredClamped(normal, monitors[Math.Clamp(index, 0, monitors.Count - 1)]);
            if (!_platform.SetWindowPos(hwnd, target)) return Failed(display, "Windows refused to centre the window.");
            var matched = WaitFor(() => WindowLayoutMath.BoundsMatch(_platform.GetWindowRect(hwnd), target));
            if (!matched) return Failed(display, "The window did not centre on the working area.");
            return new WindowOpResult(WindowOpOutcome.Success, display, Bounds: _platform.GetWindowRect(hwnd));
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or EntryPointNotFoundException)
        {
            return Failed(display, ex.Message);
        }
    }

    /// <summary>Sets/clears WS_EX_TOPMOST via SetWindowPos(HWND_TOPMOST/HWND_NOTOPMOST) and verifies the extended style.</summary>
    private WindowOpResult Topmost(long hwnd, string display, bool on)
    {
        if (!_platform.IsWindow(hwnd)) return Failed(display, "That window is no longer open.");
        try
        {
            if (_platform.IsTopmost(hwnd) == on)
                return new WindowOpResult(WindowOpOutcome.Success, display, Bounds: _platform.GetWindowRect(hwnd));
            if (!_platform.SetTopmost(hwnd, on))
                return Failed(display, on ? "Windows refused to keep the window on top." : "Windows refused to unpin the window.");
            var matched = WaitFor(() => _platform.IsTopmost(hwnd) == on);
            if (!matched)
                return Failed(display, on ? "The window did not stay on top." : "The window is still on top.");
            return new WindowOpResult(WindowOpOutcome.Success, display, Bounds: _platform.GetWindowRect(hwnd));
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or EntryPointNotFoundException)
        {
            return Failed(display, ex.Message);
        }
    }

    /// <summary>Restores a minimized/maximized window to its normal rectangle; already-normal is a no-op success.</summary>
    private bool EnsureRestored(long hwnd)
    {
        if (!_platform.IsIconic(hwnd) && !_platform.IsZoomed(hwnd)) return true;
        _platform.ShowWindow(hwnd, NativeMethods.SwRestore);
        return WaitFor(() => !_platform.IsIconic(hwnd) && !_platform.IsZoomed(hwnd));
    }

    private static bool WaitFor(Func<bool> condition)
    {
        for (var attempt = 0; attempt < VerifyAttempts; attempt++)
        {
            if (condition()) return true;
            Thread.Sleep(VerifyPollMilliseconds);
        }
        return condition();
    }

    private static WindowOpResult Failed(string display, string detail) =>
        new(WindowOpOutcome.Failed, display, Clip(detail, 180));

    private static string Clip(string? value, int max)
    {
        var text = (value ?? string.Empty).Trim();
        return text.Length <= max ? text : text[..(max - 3)] + "...";
    }
}
