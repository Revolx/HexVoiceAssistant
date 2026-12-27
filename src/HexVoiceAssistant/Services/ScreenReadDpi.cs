using System.Drawing;
using System.Runtime.InteropServices;

namespace HexVoiceAssistant;

/// <summary>
/// Scoped, per-thread physical-pixel DPI context for OCR capture. The app itself stays SystemDpiAware; only the
/// capture/active-window call switches its own thread to PerMonitorV2 and restores the previous context in a finally.
/// Failure is harmless: the capture still runs in the process's existing DPI context.
/// </summary>
internal static class ScreenReadDpi
{
    private const int SmXVirtualScreen = 76;
    private const int SmYVirtualScreen = 77;
    private const int SmCxVirtualScreen = 78;
    private const int SmCyVirtualScreen = 79;

    public static IntPtr EnterPhysicalPixelContext()
    {
        try { return NativeMethods.SetThreadDpiAwarenessContext(NativeMethods.DpiAwarenessContextPerMonitorAwareV2); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException) { return IntPtr.Zero; }
    }

    public static void Leave(IntPtr previousContext)
    {
        if (previousContext == IntPtr.Zero) return;
        try { NativeMethods.SetThreadDpiAwarenessContext(previousContext); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException) { }
    }

    /// <summary>
    /// Physical-pixel bounds of the monitor at the OS Screen.AllScreens index (same enumeration order), or null when
    /// native enumeration is unavailable so callers can fall back to WinForms Screen.AllScreens.
    /// </summary>
    public static Rectangle? TryGetMonitorBounds(int screenIndex)
    {
        if (screenIndex < 0) return null;
        try
        {
            var monitors = new List<Rectangle>();
            NativeMethods.MonitorEnumProc collect = (IntPtr monitor, IntPtr hdc, ref NativeMethods.WindowRect rect, IntPtr data) =>
            {
                var bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
                if (bounds.Width > 0 && bounds.Height > 0) monitors.Add(bounds);
                return true;
            };
            if (!NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, collect, IntPtr.Zero)) return null;
            if (screenIndex >= monitors.Count) return null;
            return monitors[screenIndex];
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Physical-pixel virtual-desktop bounds for the current thread's DPI context, or null when unavailable.</summary>
    public static Rectangle? TryGetVirtualScreenBounds()
    {
        try
        {
            var left = NativeMethods.GetSystemMetrics(SmXVirtualScreen);
            var top = NativeMethods.GetSystemMetrics(SmYVirtualScreen);
            var width = NativeMethods.GetSystemMetrics(SmCxVirtualScreen);
            var height = NativeMethods.GetSystemMetrics(SmCyVirtualScreen);
            if (width <= 0 || height <= 0) return null;
            return new Rectangle(left, top, width, height);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }
}
