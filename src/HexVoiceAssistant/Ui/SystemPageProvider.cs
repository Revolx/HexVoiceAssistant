using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// One read-only, point-in-time reading of this PC for the System page. All values are local; nothing is logged.
/// </summary>
public sealed record SystemPageSnapshot(
    DateTimeOffset CapturedAtLocal,
    TimeSpan Uptime,
    long MemoryUsedBytes,
    long MemoryTotalBytes,
    string DriveName,
    bool DriveReady,
    long DriveFreeBytes,
    long DriveTotalBytes,
    IReadOnlyList<string> IPv4Addresses,
    bool BatteryPresent,
    int? BatteryPercent,
    bool BatteryOnAc,
    string ComputerName,
    string OperatingSystem,
    string Architecture,
    string RuntimeVersion,
    string AppVersion,
    int MonitorCount,
    string PrimaryDisplay,
    // 0.30 additions. Defaults keep existing construction call sites (tests) compiling and injectable.
    int? CpuUsagePercent = null,
    string CpuName = "",
    bool CpuAvailable = true,
    // 0.31: read-only DDC/CI monitor brightness (cached ~5 s, read in the background).
    int? BrightnessPercent = null,
    bool BrightnessAvailable = true);

/// <summary>
/// The System page's read-only data provider (unique to the System page; voice/PC info readouts elsewhere use their own provider).
/// Collects the local System page readings. Fast, synchronous and read-only: no commands, no writes, no logging of
/// addresses or device values. Slow network enumeration is done per capture (the page calls this once per second
/// only while visible); a refresh is a single cheap pass.
/// </summary>
public static class SystemPageProvider
{
    public static SystemPageSnapshot Capture(bool forceBrightnessRefresh = false)
    {
        var now = DateTimeOffset.Now;
        var memory = ReadMemory();
        var drive = ReadSystemDrive();
        var battery = ReadBattery();
        var monitors = ReadMonitors();
        var cpu = ReadCpuUsage();
        var brightness = ReadBrightness(forceBrightnessRefresh);
        return new SystemPageSnapshot(
            CapturedAtLocal: now,
            Uptime: TimeSpan.FromMilliseconds(Math.Max(0, Environment.TickCount64)),
            MemoryUsedBytes: memory.UsedBytes,
            MemoryTotalBytes: memory.TotalBytes,
            DriveName: drive.Name,
            DriveReady: drive.Ready,
            DriveFreeBytes: drive.FreeBytes,
            DriveTotalBytes: drive.TotalBytes,
            IPv4Addresses: ReadIPv4Addresses(),
            BatteryPresent: battery.Present,
            BatteryPercent: battery.Percent,
            BatteryOnAc: battery.OnAc,
            ComputerName: SafeString(() => Environment.MachineName),
            OperatingSystem: SafeString(() => RuntimeInformation.OSDescription),
            Architecture: SafeString(() => RuntimeInformation.OSArchitecture.ToString()),
            RuntimeVersion: SafeString(() => RuntimeInformation.FrameworkDescription),
            AppVersion: SafeString(() => AppInfo.VersionText),
            MonitorCount: monitors.Count,
            PrimaryDisplay: monitors.Primary,
            CpuUsagePercent: cpu.Percent,
            CpuName: ReadCpuName(),
            CpuAvailable: cpu.Available,
            BrightnessPercent: brightness.Percent,
            BrightnessAvailable: brightness.Available);
    }

    private static string SafeString(Func<string> read)
    {
        try { return read()?.Trim() ?? string.Empty; }
        catch { return string.Empty; }
    }

    // ----- memory (GlobalMemoryStatusEx) ----------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    private static (long UsedBytes, long TotalBytes) ReadMemory()
    {
        try
        {
            var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (!GlobalMemoryStatusEx(ref status) || status.TotalPhys == 0) return (0, 0);
            var total = ClampToLong(status.TotalPhys);
            var available = ClampToLong(status.AvailPhys);
            var used = Math.Clamp(total - available, 0, total);
            return (used, total);
        }
        catch
        {
            return (0, 0);
        }
    }

    private static long ClampToLong(ulong value) => value > (ulong)long.MaxValue ? long.MaxValue : (long)value;

    // ----- system drive (DriveInfo) -------------------------------------------------------------------

    private static (string Name, bool Ready, long FreeBytes, long TotalBytes) ReadSystemDrive()
    {
        string root;
        try
        {
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            root = Path.GetPathRoot(windows) ?? string.Empty;
        }
        catch
        {
            root = string.Empty;
        }
        if (string.IsNullOrEmpty(root)) root = "C:\\";
        var name = root.TrimEnd('\\', '/');
        try
        {
            var info = new DriveInfo(root);
            if (!info.IsReady) return (name, false, 0, 0);
            return (name, true, Math.Max(0, info.AvailableFreeSpace), Math.Max(0, info.TotalSize));
        }
        catch
        {
            // Drive not ready, removed, or access denied: the page shows "System drive unavailable" rather than throwing.
            return (name, false, 0, 0);
        }
    }

    // ----- IPv4 addresses (active, non-loopback, up) --------------------------------------------------

    private static IReadOnlyList<string> ReadIPv4Addresses()
    {
        var addresses = new List<string>();
        try
        {
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up) continue;
                if (adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                IPInterfaceProperties properties;
                try { properties = adapter.GetIPProperties(); }
                catch { continue; }
                foreach (var unicast in properties.UnicastAddresses)
                {
                    var address = unicast.Address;
                    if (address.AddressFamily != AddressFamily.InterNetwork) continue;
                    if (IPAddress.IsLoopback(address)) continue;
                    var text = address.ToString();
                    // Skip APIPA self-assigned addresses: they are not a usable network address.
                    if (text.StartsWith("169.254.", StringComparison.Ordinal)) continue;
                    if (!addresses.Contains(text, StringComparer.Ordinal)) addresses.Add(text);
                }
            }
        }
        catch
        {
            // Network enumeration can fail on locked-down or offline machines: show "No network address".
        }
        addresses.Sort(StringComparer.Ordinal);
        return addresses;
    }

    // ----- battery (GetSystemPowerStatus) -------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte AcLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

    private static (bool Present, int? Percent, bool OnAc) ReadBattery()
    {
        try
        {
            if (!GetSystemPowerStatus(out var status)) return (false, null, false);
            // 128 = no system battery, 255 = unknown status; desktops and VMs report 128.
            if (status.BatteryFlag == 128 || status.BatteryFlag == 255) return (false, null, false);
            int? percent = status.BatteryLifePercent == 255 ? null : Math.Min((int)status.BatteryLifePercent, 100);
            return (true, percent, status.AcLineStatus == 1);
        }
        catch
        {
            return (false, null, false);
        }
    }

    // ----- CPU (GetSystemTimes deltas; only computed while the System page is polling) -------------------

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint LowDateTime;
        public uint HighDateTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FileTime idleTime, out FileTime kernelTime, out FileTime userTime);

    private sealed record CpuCounters(ulong Idle, ulong Kernel, ulong User, long Timestamp);

    // The previous GetSystemTimes sample is kept between captures. First call = baseline ("Measuring..."); the
    // 1 s System-page timer's next call (~1 s later) computes the aggregate CPU load from the deltas. No sleeping.
    private static readonly object CpuGate = new();
    private static CpuCounters? _previousCpu;
    private static int? _lastCpuPercent;
    private static bool _cpuUnavailable;

    private static (int? Percent, bool Available) ReadCpuUsage()
    {
        try
        {
            if (!GetSystemTimes(out var idleTime, out var kernelTime, out var userTime))
                return (null, false);
            var idle = ToUlong(idleTime);
            var kernel = ToUlong(kernelTime);
            var user = ToUlong(userTime);
            var now = Stopwatch.GetTimestamp();
            lock (CpuGate)
            {
                if (_cpuUnavailable)
                {
                    // Recovered after a failure: start from a fresh baseline instead of a bogus delta.
                    _cpuUnavailable = false;
                    _previousCpu = null;
                    _lastCpuPercent = null;
                }
                var previous = _previousCpu;
                _previousCpu = new CpuCounters(idle, kernel, user, now);
                if (previous is null) return (null, true);
                var elapsedMs = (now - previous.Timestamp) * 1000.0 / Stopwatch.Frequency;
                if (elapsedMs > 10000)
                {
                    // Page was hidden/minimized for a while: the old baseline is stale, so start a new one.
                    return (null, true);
                }
                if (elapsedMs < 200)
                {
                    // Refresh now immediately after a tick: reuse the last reading rather than a noisy tiny delta.
                    return (_lastCpuPercent, true);
                }
                var idleDelta = SignedDelta(previous.Idle, idle);
                var kernelDelta = SignedDelta(previous.Kernel, kernel);
                var userDelta = SignedDelta(previous.User, user);
                var usage = SystemMetrics.CpuUsageFromDeltas(idleDelta, kernelDelta, userDelta);
                if (usage is not null) _lastCpuPercent = usage;
                return (usage ?? _lastCpuPercent, true);
            }
        }
        catch
        {
            lock (CpuGate)
            {
                _cpuUnavailable = true;
                _previousCpu = null;
                _lastCpuPercent = null;
            }
            return (null, false);
        }
    }

    private static ulong ToUlong(FileTime time) => ((ulong)time.HighDateTime << 32) | time.LowDateTime;

    // A counter reset makes the delta negative; -1 tells the pure formula to report "no reading".
    private static long SignedDelta(ulong from, ulong to) =>
        to >= from ? (long)Math.Min(to - from, (ulong)long.MaxValue) : -1;

    private static string ReadCpuName()
    {
        string? raw = null;
        try
        {
            raw = Microsoft.Win32.Registry.GetValue(
                @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0",
                "ProcessorNameString",
                null) as string;
        }
        catch
        {
            // Registry read blocked or key missing: the About card shows the fallback text.
        }
        return SystemMetrics.FormatCpuName(raw);
    }

    // ----- monitor brightness (DDC/CI via dxva2; read-only; cached ~5 s; read on a background thread) ---------

    private const double BrightnessCacheMilliseconds = 5000;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PhysicalMonitor
    {
        public IntPtr Handle;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string? Description;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);
    [DllImport("dxva2.dll", SetLastError = true)] private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint count);
    [DllImport("dxva2.dll", SetLastError = true)] private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint count, [Out] PhysicalMonitor[] monitors);
    [DllImport("dxva2.dll", SetLastError = true)] private static extern bool GetMonitorBrightness(IntPtr hPhysicalMonitor, out uint minimum, out uint current, out uint maximum);
    [DllImport("dxva2.dll", SetLastError = true)] private static extern bool DestroyPhysicalMonitors(uint count, [In] PhysicalMonitor[] monitors);

    private static readonly object BrightnessGate = new();
    private static int? _brightnessPercent;
    private static bool _brightnessAvailable = true;
    private static long _brightnessReadTicks;
    private static bool _brightnessReading;
    private static readonly bool BrightnessLogging =
        string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_E2E_SYSTEM_TICKS"), "1", StringComparison.Ordinal);

    /// <summary>
    /// Returns the cached monitor brightness and, when the cache is older than ~5 s (or a manual Refresh now asks for
    /// it), starts one background DDC/CI read. GetMonitorBrightness can take tens of milliseconds on real monitors,
    /// so it never runs on the UI thread: the last cached value is shown until the read finishes.
    /// </summary>
    private static (int? Percent, bool Available) ReadBrightness(bool force)
    {
        var now = Stopwatch.GetTimestamp();
        int? percent;
        bool available;
        lock (BrightnessGate)
        {
            percent = _brightnessPercent;
            available = _brightnessAvailable;
            var elapsedMs = (now - _brightnessReadTicks) * 1000.0 / Stopwatch.Frequency;
            if ((force || elapsedMs >= BrightnessCacheMilliseconds) && !_brightnessReading)
            {
                _brightnessReading = true;
                _ = Task.Run(RefreshBrightnessInBackground);
            }
        }
        return (percent, available);
    }

    private static void RefreshBrightnessInBackground()
    {
        var result = ReadBrightnessOnce();
        lock (BrightnessGate)
        {
            _brightnessPercent = result.Percent;
            _brightnessAvailable = result.Available;
            _brightnessReadTicks = Stopwatch.GetTimestamp();
            _brightnessReading = false;
        }
        if (BrightnessLogging)
        {
            try
            {
                AppLog.Info("SYSTEM_BRIGHTNESS_READ " +
                    (result.Percent is int p ? "percent=" + p.ToString(CultureInfo.InvariantCulture) : "unavailable"));
            }
            catch
            {
            }
        }
    }

    private static (int? Percent, bool Available) ReadBrightnessOnce()
    {
        PhysicalMonitor[]? monitors = null;
        uint count = 0;
        try
        {
            // Active monitor: the monitor of the foreground window, falling back to the primary monitor.
            var monitor = IntPtr.Zero;
            try
            {
                var foreground = GetForegroundWindow();
                if (foreground != IntPtr.Zero) monitor = MonitorFromWindow(foreground, 2 /* MONITOR_DEFAULTTONEAREST */);
            }
            catch
            {
            }
            if (monitor == IntPtr.Zero) monitor = MonitorFromPoint(new NativePoint(), 1 /* MONITOR_DEFAULTTOPRIMARY */);
            if (monitor == IntPtr.Zero) return (null, false);
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out count) || count == 0) return (null, false);
            monitors = new PhysicalMonitor[count];
            if (!GetPhysicalMonitorsFromHMONITOR(monitor, count, monitors))
            {
                monitors = null;
                return (null, false);
            }
            // Read-only DDC/CI query of the first physical monitor; there is no SetMonitorBrightness call anywhere.
            if (!GetMonitorBrightness(monitors[0].Handle, out var minimum, out var current, out var maximum))
                return (null, false);
            var percent = SystemMetrics.BrightnessPercentFromDdc(
                (int)Math.Min(minimum, int.MaxValue),
                (int)Math.Min(current, int.MaxValue),
                (int)Math.Min(maximum, int.MaxValue));
            return percent is null ? (null, false) : (percent, true);
        }
        catch
        {
            return (null, false);
        }
        finally
        {
            // Always release the PHYSICAL_MONITOR handles obtained from GetPhysicalMonitorsFromHMONITOR.
            if (monitors is not null)
            {
                try { DestroyPhysicalMonitors(count, monitors); } catch { }
            }
        }
    }

    // ----- displays -----------------------------------------------------------------------------------

    private static (int Count, string Primary) ReadMonitors()
    {
        try
        {
            var screens = Screen.AllScreens;
            var count = screens.Length;
            if (count == 0) return (0, string.Empty);
            var primary = Screen.PrimaryScreen ?? screens[0];
            var bounds = primary.Bounds;
            return (count, bounds.Width + " \u00D7 " + bounds.Height);
        }
        catch
        {
            return (0, string.Empty);
        }
    }
}
