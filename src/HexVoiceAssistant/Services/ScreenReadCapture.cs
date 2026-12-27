using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Captures one monitor or a window rectangle into a uniquely named PNG under the per-user temp folder (never the
/// user's Pictures or the screenshot folder) for Windows OCR. The caller deletes the file in a finally block; no
/// capture path is logged and no pixels are retained after the temp file is removed.
/// </summary>
internal static class ScreenReadCapture
{
    public static string TempDirectory => Path.Combine(Path.GetTempPath(), "HexVoiceAssistant", "ocr");

    public static string? CaptureToTempFile(ScreenReadTarget target)
    {
        // Per-thread PerMonitorV2 context: native monitor bounds, DWM window bounds and CopyFromScreen use physical
        // pixels, so a 150-200% scaled / 4K monitor is captured at full resolution (then downscaled for OCR if needed).
        var previousDpi = ScreenReadDpi.EnterPhysicalPixelContext();
        string? path = null;
        try
        {
            if (target is null) return null;
            Rectangle bounds;
            if (target.Kind == ScreenReadSourceKind.ActiveWindow)
            {
                var virtualScreen = ScreenReadDpi.TryGetVirtualScreenBounds() ?? SystemInformation.VirtualScreen;
                bounds = ScreenReadGeometry.ClipToBounds(target.Bounds, virtualScreen);
            }
            else
            {
                var nativeBounds = ScreenReadDpi.TryGetMonitorBounds(target.ScreenIndex);
                if (nativeBounds is { } physical)
                {
                    bounds = physical;
                }
                else
                {
                    var screens = Screen.AllScreens;
                    if (target.ScreenIndex < 0 || target.ScreenIndex >= screens.Length) return null;
                    bounds = screens[target.ScreenIndex].Bounds;
                }
            }
            if (bounds.Width <= 0 || bounds.Height <= 0 || bounds.Width > 32767 || bounds.Height > 32767) return null;
            using var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);
            }
            var directory = TempDirectory;
            Directory.CreateDirectory(directory);
            path = Path.Combine(directory, "screen-read-" + Guid.NewGuid().ToString("N") + ".png");
            bitmap.Save(path, ImageFormat.Png);
            return path;
        }
        catch (Exception ex) when (ex is ExternalException or InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException or Win32Exception or OutOfMemoryException or NotSupportedException)
        {
            if (path is not null) TryDeleteTempFile(path);
            return null;
        }
        finally
        {
            ScreenReadDpi.Leave(previousDpi);
        }
    }

    /// <summary>Deletes one OCR temp file. Returns true when the file is gone (including when it never existed).</summary>
    public static bool TryDeleteTempFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return true;
        try
        {
            if (File.Exists(path)) File.Delete(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }
}
