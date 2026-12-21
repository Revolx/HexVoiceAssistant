using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal enum MediaKey
{
    PlayPause,
    Next,
    Previous,
    Stop,
}

internal sealed record VolumeState(int Percent, bool Muted);

/// <summary>
/// Real OS controls for the deterministic system/media/power commands. Injectable for unit tests; the
/// HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN seam is handled by SystemCommandExecutor, which skips these calls.
/// </summary>
internal interface ISystemActions
{
    bool TryReadVolume(out VolumeState state);
    bool TrySetVolume(int percent);
    bool TryAdjustVolume(int deltaPercent, out int newPercent);
    bool TrySetMute(bool muted);
    bool SendMediaKey(MediaKey key);
    bool Sleep();
    bool SignOut();
    bool Restart();
    bool ShutDown();
    bool CancelShutdown();
    bool Hibernate();
    bool EmptyRecycleBin();
    bool OpenTarget(string target);
    bool TurnOffScreen();
    bool ScheduleShutdown(int seconds);
    bool ScheduleRestart(int seconds);
    string? SaveScreenshot();
    string? SaveScreenshotAllMonitors();
    string? SaveScreenshotOfScreen(int screenIndex);
    bool CopyScreenshotToClipboard();
    bool CopyScreenshotOfScreenToClipboard(int screenIndex);
    bool CopyAllMonitorsScreenshotToClipboard();
    bool LaunchShareXRegion(string path, out string? error);
}

internal sealed class SystemActions : ISystemActions
{
    // Standard media virtual keys (keybd_event/SendInput; no window focus required).
    private const int VkMediaNext = 0xB0;
    private const int VkMediaPrevious = 0xB1;
    private const int VkMediaStop = 0xB2;
    private const int VkMediaPlayPause = 0xB3;

    // ----- media -----

    public bool SendMediaKey(MediaKey key)
    {
        var virtualKey = key switch
        {
            MediaKey.Next => VkMediaNext,
            MediaKey.Previous => VkMediaPrevious,
            MediaKey.Stop => VkMediaStop,
            _ => VkMediaPlayPause,
        };
        return NativeMethods.SendMediaKey(virtualKey);
    }

    // ----- Core Audio default output endpoint (IAudioEndpointVolume) -----

    private enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
    private enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject { }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(EDataFlow dataFlow, uint dwStateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice? device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice? device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object? ppInterface);
        [PreserveSig] int OpenPropertyStore(uint stgmAccess, out IntPtr ppProperties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string? id);
        [PreserveSig] int GetState(out uint state);
    }

    [ComImport]
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float levelDb, Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDb, Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, Guid context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDb);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        [PreserveSig] int GetVolumeStepInfo(out uint step, out uint stepCount);
        [PreserveSig] int VolumeStepUp(Guid context);
        [PreserveSig] int VolumeStepDown(Guid context);
        [PreserveSig] int QueryHardwareSupport(out uint mask);
        [PreserveSig] int GetVolumeRange(out float min, out float max, out float inc);
    }

    private const uint ClsCtxAll = 23;

    private static bool TryWithEndpoint(Func<IAudioEndpointVolume, bool> body)
    {
        object? enumeratorObject = null;
        object? deviceObject = null;
        object? endpointObject = null;
        try
        {
            var enumeratorType = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
            if (enumeratorType is null) return false;
            enumeratorObject = Activator.CreateInstance(enumeratorType);
            if (enumeratorObject is not IMMDeviceEnumerator enumerator) return false;
            if (enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole, out var device) < 0 || device is null)
                return false;
            deviceObject = device;
            var iid = typeof(IAudioEndpointVolume).GUID;
            var hr = device.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out var activated);
            if (hr < 0 || activated is null) return false;
            endpointObject = activated;
            if (activated is not IAudioEndpointVolume endpoint) return false;
            return body(endpoint);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or InvalidOperationException or
                                       EntryPointNotFoundException or DllNotFoundException or PlatformNotSupportedException or
                                       UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            ReleaseComObject(endpointObject);
            ReleaseComObject(deviceObject);
            ReleaseComObject(enumeratorObject);
        }
    }

    private static void ReleaseComObject(object? value)
    {
        if (value is null || !Marshal.IsComObject(value)) return;
        try { Marshal.ReleaseComObject(value); }
        catch (Exception) { }
    }

    public bool TryReadVolume(out VolumeState state)
    {
        var result = new VolumeState(0, false);
        var ok = false;
        TryWithEndpoint(endpoint =>
        {
            if (endpoint.GetMasterVolumeLevelScalar(out var scalar) < 0) return false;
            if (endpoint.GetMute(out var muted) < 0) return false;
            result = new VolumeState(PercentFromScalar(scalar), muted);
            ok = true;
            return true;
        });
        state = result;
        return ok;
    }

    public bool TrySetVolume(int percent)
    {
        var level = Math.Clamp(percent, 0, 100) / 100f;
        return TryWithEndpoint(endpoint => endpoint.SetMasterVolumeLevelScalar(level, Guid.Empty) >= 0);
    }

    public bool TryAdjustVolume(int deltaPercent, out int newPercent)
    {
        var result = 0;
        var ok = TryWithEndpoint(endpoint =>
        {
            if (endpoint.GetMasterVolumeLevelScalar(out var scalar) < 0) return false;
            result = Math.Clamp(PercentFromScalar(scalar) + deltaPercent, 0, 100);
            return endpoint.SetMasterVolumeLevelScalar(result / 100f, Guid.Empty) >= 0;
        });
        newPercent = result;
        return ok;
    }

    public bool TrySetMute(bool muted) =>
        TryWithEndpoint(endpoint => endpoint.SetMute(muted, Guid.Empty) >= 0);

    private static int PercentFromScalar(float scalar) => Math.Clamp((int)Math.Round(scalar * 100f), 0, 100);

    // Raw scalar helpers for the runtime read/restore probe (lets an exact value be restored without rounding).
    internal bool TryReadRawVolume(out float scalar, out bool muted)
    {
        var level = 0f;
        var isMuted = false;
        var ok = TryWithEndpoint(endpoint =>
        {
            if (endpoint.GetMasterVolumeLevelScalar(out level) < 0) return false;
            if (endpoint.GetMute(out isMuted) < 0) return false;
            return true;
        });
        scalar = level;
        muted = isMuted;
        return ok;
    }

    internal bool TrySetRawVolume(float scalar) =>
        TryWithEndpoint(endpoint => endpoint.SetMasterVolumeLevelScalar(Math.Clamp(scalar, 0f, 1f), Guid.Empty) >= 0);

    // ----- power / session (fixed args only, no shell, no PowerShell) -----

    public bool Sleep()
    {
        try { return NativeMethods.SetSuspendState(false, true, false); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }

    public bool SignOut() => RunShutdown("/l");

    public bool Restart() => ScheduleRestart(5);

    public bool ShutDown() => ScheduleShutdown(5);

    public bool ScheduleShutdown(int seconds) => RunShutdown("/s", "/t", Math.Max(0, seconds).ToString(System.Globalization.CultureInfo.InvariantCulture));

    public bool ScheduleRestart(int seconds) => RunShutdown("/r", "/t", Math.Max(0, seconds).ToString(System.Globalization.CultureInfo.InvariantCulture));

    public bool CancelShutdown() => RunShutdown("/a");

    public bool TurnOffScreen()
    {
        try
        {
            // Broadcast WM_SYSCOMMAND / SC_MONITORPOWER with lParam 2 (monitor off), as the Windows power UI does.
            var sent = NativeMethods.SendMessageTimeout(new IntPtr(0xFFFF), 0x0112, new IntPtr(0xF170), new IntPtr(2),
                0x0002, 1000, out var result);
            return sent != IntPtr.Zero;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException)
        {
            return false;
        }
    }

    public bool Hibernate()
    {
        try { return NativeMethods.SetSuspendState(true, false, false); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }

    public bool EmptyRecycleBin()
    {
        try
        {
            // SHEmptyRecycleBinW(NULL, NULL, SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND).
            // S_OK (0) and S_FALSE (1, already empty) are both success.
            var hr = NativeMethods.SHEmptyRecycleBin(IntPtr.Zero, null, 0x0001 | 0x0002 | 0x0004);
            return hr == 0 || hr == 1;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException)
        {
            return false;
        }
    }

    public bool OpenTarget(string target)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(target)) return false;
            if (string.Equals(target, "shell:RecycleBinFolder", StringComparison.OrdinalIgnoreCase))
            {
                var recycle = new ProcessStartInfo("explorer.exe") { UseShellExecute = true };
                recycle.ArgumentList.Add("shell:RecycleBinFolder");
                return Process.Start(recycle) is not null;
            }
            return Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }) is not null;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    private static bool RunShutdown(params string[] arguments)
    {
        try
        {
            var startInfo = new ProcessStartInfo("shutdown.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            foreach (var argument in arguments) startInfo.ArgumentList.Add(argument);
            using var process = Process.Start(startInfo);
            if (process is null) return false;
            if (!process.WaitForExit(3000)) return true; // accepted and running
            return process.ExitCode == 0;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or PlatformNotSupportedException or IOException)
        {
            return false;
        }
    }

    // ----- screenshot suite (active monitor, all monitors, clipboard; scheduled capture via ScreenshotScheduler) -----

    /// <summary>Test seam: override the screenshot folder so harnesses never write into the user's real Pictures.</summary>
    public const string ScreenshotDirectoryVariable = "HEXVOICE_E2E_SCREENSHOT_DIR";

    internal static string ScreenshotDirectory()
    {
        var overridden = Environment.GetEnvironmentVariable(ScreenshotDirectoryVariable);
        if (!string.IsNullOrWhiteSpace(overridden))
        {
            try { return Path.GetFullPath(overridden); } catch (ArgumentException) { }
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "HexVoiceAssistant");
    }

    public string? SaveScreenshot() => SaveScreenshotCore(allMonitors: false);

    public string? SaveScreenshotAllMonitors() => SaveScreenshotCore(allMonitors: true);

    /// <summary>Captures the specific screen (0-based OS Screen.AllScreens order) regardless of the foreground window.</summary>
    public string? SaveScreenshotOfScreen(int screenIndex)
    {
        try
        {
            var screens = Screen.AllScreens;
            if (screenIndex < 0 || screenIndex >= screens.Length) return null;
            var bounds = screens[screenIndex].Bounds;
            if (bounds.Width <= 0 || bounds.Height <= 0) return null;
            return SaveScreenshotBounds(bounds, allMonitors: false);
        }
        catch (Exception ex) when (ex is ExternalException or InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException or Win32Exception)
        {
            return null;
        }
    }

    private static string? SaveScreenshotCore(bool allMonitors)
    {
        try
        {
            var bounds = ResolveScreenshotBounds(allMonitors);
            if (bounds.Width <= 0 || bounds.Height <= 0) return null;
            return SaveScreenshotBounds(bounds, allMonitors);
        }
        catch (Exception ex) when (ex is ExternalException or InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException or Win32Exception)
        {
            return null;
        }
    }

    private static Rectangle ResolveScreenshotBounds(bool allMonitors)
    {
        if (allMonitors) return SystemInformation.VirtualScreen; // union of every monitor's bounds (gaps black)
        var foreground = NativeMethods.GetForegroundWindow();
        var screen = foreground != IntPtr.Zero ? Screen.FromHandle(foreground) : Screen.PrimaryScreen;
        return (screen ?? Screen.PrimaryScreen)?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
    }

    private static string? SaveScreenshotBounds(Rectangle bounds, bool allMonitors)
    {
        try
        {
            using var bitmap = CaptureScreenshotBounds(bounds);
            if (bitmap is null) return null;
            var directory = ScreenshotDirectory();
            Directory.CreateDirectory(directory);
            var stamp = DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss");
            var baseName = allMonitors ? "Screenshot " + stamp + " (all monitors)" : "Screenshot " + stamp;
            var path = Path.Combine(directory, baseName + ".png");
            var suffix = 2;
            while (File.Exists(path))
                path = Path.Combine(directory, baseName + " (" + suffix++ + ").png");
            bitmap.Save(path, ImageFormat.Png);
            return path;
        }
        catch (Exception ex) when (ex is ExternalException or InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException or Win32Exception)
        {
            return null;
        }
    }

    private static Bitmap? CaptureScreenshotBitmap(bool allMonitors) => CaptureScreenshotBounds(ResolveScreenshotBounds(allMonitors));

    private static Bitmap? CaptureScreenshotBounds(Rectangle bounds)
    {
        Bitmap? bitmap = null;
        try
        {
            if (bounds.Width <= 0 || bounds.Height <= 0) return null;
            bitmap = new Bitmap(bounds.Width, bounds.Height);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
            }
            return bitmap;
        }
        catch (Exception ex) when (ex is ExternalException or InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException or Win32Exception)
        {
            bitmap?.Dispose();
            return null;
        }
    }

    /// <summary>Launches ShareX's fixed region-capture action (-RectangleRegion); never accepts user-supplied arguments.</summary>
    public bool LaunchShareXRegion(string path, out string? error)
    {
        error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(path)) { error = "ShareX path is empty"; return false; }
            if (!File.Exists(path)) { error = "ShareX wasn't found at " + path; return false; }
            var startInfo = new ProcessStartInfo(path) { UseShellExecute = true };
            startInfo.ArgumentList.Add("-RectangleRegion");
            var process = Process.Start(startInfo);
            if (process is null) { error = "Windows did not start ShareX"; return false; }
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Copies the active-monitor screenshot to the clipboard. Clipboard.SetImage requires an STA thread; the
    /// executor runs on a worker thread, so a short-lived STA thread is used (with retries for a busy clipboard).
    /// </summary>
    public bool CopyScreenshotToClipboard()
    {
        try
        {
            using var bitmap = CaptureScreenshotBitmap(allMonitors: false);
            return CopyBitmapToClipboard(bitmap);
        }
        catch (Exception ex) when (ex is ExternalException or InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException or Win32Exception or ThreadStateException)
        {
            return false;
        }
    }

    /// <summary>Prompt "copy to clipboard": a specific screen's bounds on the clipboard; never saves a file.</summary>
    public bool CopyScreenshotOfScreenToClipboard(int screenIndex)
    {
        try
        {
            var screens = Screen.AllScreens;
            if (screenIndex < 0 || screenIndex >= screens.Length) return false;
            var bounds = screens[screenIndex].Bounds;
            if (bounds.Width <= 0 || bounds.Height <= 0) return false;
            using var bitmap = CaptureScreenshotBounds(bounds);
            return CopyBitmapToClipboard(bitmap);
        }
        catch (Exception ex) when (ex is ExternalException or InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException or Win32Exception or ThreadStateException)
        {
            return false;
        }
    }

    /// <summary>Prompt "copy to clipboard" for All monitors: whole virtual desktop on the clipboard; never saves a file.</summary>
    public bool CopyAllMonitorsScreenshotToClipboard()
    {
        try
        {
            var bounds = SystemInformation.VirtualScreen;
            if (bounds.Width <= 0 || bounds.Height <= 0) return false;
            using var bitmap = CaptureScreenshotBounds(bounds);
            return CopyBitmapToClipboard(bitmap);
        }
        catch (Exception ex) when (ex is ExternalException or InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException or Win32Exception or ThreadStateException)
        {
            return false;
        }
    }

    private static bool CopyBitmapToClipboard(Bitmap? bitmap)
    {
        if (bitmap is null) return false;
        var copied = false;
        var thread = new Thread(() =>
        {
            for (var attempt = 0; attempt < 4 && !copied; attempt++)
            {
                try
                {
                    Clipboard.SetImage(bitmap);
                    copied = true;
                }
                catch (Exception ex) when (ex is ExternalException or ThreadStateException or ArgumentException)
                {
                    Thread.Sleep(100);
                }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!thread.Join(4000)) return false;
        return copied;
    }
}
