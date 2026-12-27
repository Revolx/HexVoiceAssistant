using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>Real OS snapshot/restore for the "Active window" OCR source (never reads window titles or pixels itself).</summary>
internal static class ScreenReadEnvironment
{
    private const int DwmwaExtendedFrameBounds = 9;

    public static ActiveWindowSnapshot? TryGetActiveWindow()
    {
        // Per-thread PerMonitorV2 context so DWM/virtual-screen bounds are physical pixels on high-DPI monitors.
        var previousDpi = ScreenReadDpi.EnterPhysicalPixelContext();
        try
        {
            var handle = NativeMethods.GetForegroundWindow();
            if (handle == IntPtr.Zero || NativeMethods.IsIconic(handle)) return null;
            if (!TryGetWindowBounds(handle, out var bounds)) return null;
            var virtualScreen = ScreenReadDpi.TryGetVirtualScreenBounds() ?? SystemInformation.VirtualScreen;
            var clipped = ScreenReadGeometry.ClipToBounds(bounds, virtualScreen);
            if (clipped.Width <= 0 || clipped.Height <= 0) return null;
            return new ActiveWindowSnapshot(handle, clipped);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or ExternalException or DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
        finally
        {
            ScreenReadDpi.Leave(previousDpi);
        }
    }

    /// <summary>Best-effort foreground restore after the picker closes; failures are harmless (capture still uses the saved bounds).</summary>
    public static void RestoreForeground(IntPtr handle)
    {
        if (handle == IntPtr.Zero) return;
        try { NativeMethods.SetForegroundWindow(handle); }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or DllNotFoundException or EntryPointNotFoundException) { }
    }

    private static bool TryGetWindowBounds(IntPtr handle, out Rectangle bounds)
    {
        bounds = Rectangle.Empty;
        NativeMethods.WindowRect rect;
        var hr = NativeMethods.DwmGetWindowAttribute(handle, DwmwaExtendedFrameBounds, out rect, Marshal.SizeOf<NativeMethods.WindowRect>());
        if (hr == 0 && rect.Right > rect.Left && rect.Bottom > rect.Top)
        {
            bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
            return true;
        }
        if (NativeMethods.GetWindowRect(handle, out rect) && rect.Right > rect.Left && rect.Bottom > rect.Top)
        {
            bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
            return true;
        }
        return false;
    }
}
