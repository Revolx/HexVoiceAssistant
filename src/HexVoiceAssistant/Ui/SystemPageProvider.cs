using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>One ready drive row for the Storage card (letter, label, kind, free/total bytes).</summary>
public sealed record DriveSnapshot(string Name, string VolumeLabel, string Kind, bool IsSystem, bool Ready, long FreeBytes, long TotalBytes, string MediaType = "Unknown");

/// <summary>One graphics adapter from the display-class registry key (name, driver version, dedicated VRAM).</summary>
public sealed record GpuSnapshot(string Name, string DriverVersion, long DedicatedMemoryBytes);

/// <summary>
/// One process row for the Processes card (name, PID for safety/confirmation only, CPU share of all cores, working
/// set, threads, plus 0.46 per-process GPU usage and GPU memory when the local GPU counters expose them).
/// </summary>
public sealed record ProcessSnapshot(string Name, int Pid, double CpuPercent, long WorkingSetBytes, int ThreadCount = 0, double? GpuPercent = null, long? GpuMemoryBytes = null);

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
    bool BrightnessAvailable = true,
    // 0.32: all ready drives, GPU adapters + live GPU counters, top processes, richer hardware facts.
    // Defaults keep older construction sites compiling; null lists mean "not captured".
    IReadOnlyList<DriveSnapshot>? Drives = null,
    IReadOnlyList<GpuSnapshot>? Gpus = null,
    int? GpuUsagePercent = null,
    bool GpuUsageAvailable = true,
    long? GpuMemoryUsedBytes = null,
    bool GpuMemoryAvailable = true,
    IReadOnlyList<ProcessSnapshot>? Processes = null,
    int ProcessCount = 0,
    bool ProcessCpuSampled = false,
    string Motherboard = "",
    string Bios = "",
    string WindowsEdition = "",
    int CpuCores = 0,
    int CpuThreads = 0,
    int CpuBaseMhz = 0,
    // 0.37: live CPU speed in GHz from PDH % Processor Performance x base clock; null = unavailable (omit 'now').
    double? CpuCurrentGhz = null,
    // 0.33: all readable processes (search source) + disk activity from PhysicalDisk(_Total) % Disk Time.
    IReadOnlyList<ProcessSnapshot>? AllProcesses = null,
    int? DiskActivityPercent = null,
    bool DiskActivityAvailable = true,
    // 0.34: per-logical-processor CPU load (16 entries on this PC) + process summary totals (threads / CPU / memory).
    IReadOnlyList<int>? CoreUsagePercent = null,
    bool CoreUsageAvailable = true,
    int ProcessThreadCount = 0,
    double ProcessTotalCpuPercent = 0,
    long ProcessTotalMemoryBytes = 0,
    // 0.35: System specs dialog driver/BIOS details read from registry (Display class drivers + CPU microcode).
    // Null means not captured; defaults keep older construction sites (tests) compiling.
    IReadOnlyList<GpuDriverSnapshot>? GpuDrivers = null,
    CpuMicrocodeSnapshot? CpuMicrocode = null,
    // 0.46: whether the local per-process GPU counters (usage and/or GPU memory) produced any readings this sample.
    bool ProcessGpuUsageAvailable = false,
    bool ProcessGpuMemoryAvailable = false,
    // 0.55: active IPv6 addresses (global, ULA and link-local); hidden on the page until the user opens IP preview.
    // Trailing optional so every existing construction site keeps compiling; null means "not captured".
    IReadOnlyList<string>? IPv6Addresses = null);

/// <summary>
/// The System page's read-only data provider (unique to the System page; voice/PC info readouts elsewhere use their own provider).
/// Collects the local System page readings. Fast, synchronous and read-only: no commands, no writes, no logging of
/// addresses or device values. Slow network enumeration is done per capture (the page calls this once per second
/// only while visible); a refresh is a single cheap pass.
/// </summary>
public static class SystemPageProvider
{
    // TTLs for the expensive, slowly-changing reads. Live CPU/memory/per-core and the PDH GPU/disk counters are
    // read on every capture (2 Hz); static hardware/OS facts and the GPU registry list are cached for a minute (or
    // until a forced refresh), the drive list and brightness for 5 s, and the process sample for ~1 s (800 ms TTL
    // so the next 500 ms tick picks it up). A manual Refresh now / forceAll forces every cache to re-read.
    internal const double AboutCacheMilliseconds = 60000;
    internal const double GpuRegistryCacheMilliseconds = 60000;
    internal const double SnapshotReuseMilliseconds = 1500;

    private static readonly TimedCache<AboutInfo> AboutCache = new(AboutCacheMilliseconds);
    private static readonly TimedCache<IReadOnlyList<GpuSnapshot>> GpuRegistryCache = new(GpuRegistryCacheMilliseconds);
    private static readonly object SnapshotGate = new();
    private static SystemPageSnapshot? _lastSnapshot;
    private static long _lastSnapshotTicks;

    /// <summary>Drops every cached System read (facts, GPU registry, drives, brightness, process sample, snapshot).</summary>
    public static void InvalidateCaches()
    {
        AboutCache.Invalidate();
        GpuRegistryCache.Invalidate();
        SystemHardwareDetails.Invalidate();
        lock (DrivesGate) { _drivesCache = null; _drivesCacheTicks = 0; }
        lock (BrightnessGate) { _brightnessReadTicks = 0; }
        lock (SnapshotGate) { _lastSnapshot = null; _lastSnapshotTicks = 0; }
    }

    /// <summary>Last captured snapshot (the one the 2 Hz System timer / prefill applied), or null before any capture.</summary>
    public static SystemPageSnapshot? LastSnapshot
    {
        get { lock (SnapshotGate) return _lastSnapshot; }
    }

    /// <summary>
    /// The shared cached snapshot: returns the most recent capture while it is younger than maxAgeMilliseconds,
    /// otherwise captures fresh. ShowPage / voice readouts reuse this instead of re-reading all hardware facts.
    /// </summary>
    public static SystemPageSnapshot GetOrCaptureSnapshot(double maxAgeMilliseconds = SnapshotReuseMilliseconds)
    {
        if (maxAgeMilliseconds > 0)
        {
            lock (SnapshotGate)
            {
                if (_lastSnapshot is not null)
                {
                    var ageMs = (Stopwatch.GetTimestamp() - _lastSnapshotTicks) * 1000.0 / Stopwatch.Frequency;
                    if (ageMs <= maxAgeMilliseconds) return _lastSnapshot;
                }
            }
        }
        return Capture();
    }

    public static SystemPageSnapshot Capture(bool forceBrightnessRefresh = false, bool forceProcessRefresh = false, bool forceAll = false)
    {
        if (forceAll) InvalidateCaches();
        var force = forceAll || forceBrightnessRefresh;
        var now = DateTimeOffset.Now;
        var memory = ReadMemory();
        var drive = ReadSystemDrive();
        var battery = ReadBattery();
        var monitors = ReadMonitors();
        var cpu = ReadCpuUsage();
        var cores = ReadCoreCpuUsage();
        var brightness = ReadBrightness(force);
        var drives = ReadDrivesCached(force);
        var gpus = ReadGpusCached(forceAll);
        var gpu = ReadGpuLoad();
        var disk = ReadDiskActivity();
        var processes = ReadProcessesCached(force || forceProcessRefresh);
        var about = ReadAboutCached(forceAll);
        var cpuSpeed = ReadCpuSpeed(about.BaseMhz);
        var hardware = SystemHardwareDetails.Capture();
        var snapshot = new SystemPageSnapshot(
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
            BrightnessAvailable: brightness.Available,
            Drives: drives,
            Gpus: gpus,
            GpuUsagePercent: gpu.UsagePercent,
            GpuUsageAvailable: gpu.UsageAvailable,
            GpuMemoryUsedBytes: gpu.MemoryUsedBytes,
            GpuMemoryAvailable: gpu.MemoryAvailable,
            Processes: processes.Processes,
            ProcessCount: processes.Count,
            ProcessCpuSampled: processes.CpuSampled,
            Motherboard: about.Motherboard,
            Bios: about.Bios,
            WindowsEdition: about.WindowsEdition,
            CpuCores: about.Cores,
            CpuThreads: about.Threads,
            CpuBaseMhz: about.BaseMhz,
            CpuCurrentGhz: cpuSpeed,
            AllProcesses: processes.All,
            DiskActivityPercent: disk.Percent,
            DiskActivityAvailable: disk.Available,
            CoreUsagePercent: cores.Values,
            CoreUsageAvailable: cores.Available,
            ProcessThreadCount: processes.ThreadCount,
            ProcessTotalCpuPercent: processes.TotalCpuPercent,
            ProcessTotalMemoryBytes: processes.TotalMemoryBytes,
            GpuDrivers: hardware.GpuDrivers,
            CpuMicrocode: hardware.CpuMicrocode,
            ProcessGpuUsageAvailable: processes.GpuUsageAvailable,
            ProcessGpuMemoryAvailable: processes.GpuMemoryAvailable,
            IPv6Addresses: ReadIPv6Addresses());
        lock (SnapshotGate)
        {
            _lastSnapshot = snapshot;
            _lastSnapshotTicks = Stopwatch.GetTimestamp();
        }
        return snapshot;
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

    // ----- IPv6 addresses (active, non-loopback, up; global, ULA and link-local) ------------------------

    /// <summary>
    /// 0.55: collects active non-loopback/non-tunnel IPv6 addresses like <see cref="ReadIPv4Addresses"/>: global
    /// unicast, unique-local and link-local are kept; loopback, multicast and unspecified are excluded; the result is
    /// de-duplicated and ordinally sorted. Enumeration failures are tolerated and yield an empty list.
    /// </summary>
    private static IReadOnlyList<string> ReadIPv6Addresses()
    {
        var raw = new List<IPAddress>();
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
                    if (address.AddressFamily == AddressFamily.InterNetworkV6) raw.Add(address);
                }
            }
        }
        catch
        {
            // Network enumeration can fail on locked-down or offline machines: show "No active IPv6 address".
        }
        return NetworkAddresses.SelectIPv6(raw);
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
                    // Page was hidden/minimized for a while: the old baseline is stale, so start a new one (stored
                    // above). Report the LAST known reading for this one frame instead of "Measuring...": otherwise
                    // returning to the System page (or restoring from minimize) flashes blank/unavailable CPU cells
                    // for half a second until the next tick has a fresh delta. Null only before the very first sample.
                    return (_lastCpuPercent, true);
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

    // ----- per-core CPU (NtQuerySystemInformation SystemProcessorPerformanceInformation, one entry per thread) -----

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessorPerformanceInfo
    {
        public long IdleTime;
        public long KernelTime;
        public long UserTime;
        public long DpcTime;
        public long InterruptTime;
        public uint InterruptCount;
        public uint Padding;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int infoClass, IntPtr buffer, int length, out int returnLength);

    private sealed record CoreCounters(long[] Idle, long[] Kernel, long[] User);
    private static readonly object CoreGate = new();
    private static CoreCounters? _previousCores;
    private static int[]? _lastCores;
    private static readonly bool CoreLogging =
        string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_E2E_SYSTEM_TICKS"), "1", StringComparison.Ordinal);

    /// <summary>
    /// Real per-logical-processor load from NtQuerySystemInformation(SystemProcessorPerformanceInformation=8):
    /// 16 entries on this 8-core / 16-thread PC. Keeps the previous Idle/Kernel/User counters between captures; the
    /// first call is a baseline ("Measuring..." -> null). Kernel includes idle, so busy = kernel + user - idle, the
    /// same formula as the aggregate CPU graph (the average across cores therefore tracks it). No sleeping, no
    /// logging unless HEXVOICE_E2E_SYSTEM_TICKS=1; any failure -> (null, false) so the UI can hide the core grid.
    /// </summary>
    private static (IReadOnlyList<int>? Values, bool Available) ReadCoreCpuUsage()
    {
        try
        {
            var count = Environment.ProcessorCount;
            if (count <= 0) return (null, false);
            var stride = Marshal.SizeOf<ProcessorPerformanceInfo>();
            var buffer = Marshal.AllocHGlobal(stride * count);
            try
            {
                var status = NtQuerySystemInformation(8, buffer, stride * count, out var returned);
                if (status != 0 || returned < stride * count) return (null, false);
                var idle = new long[count];
                var kernel = new long[count];
                var user = new long[count];
                for (var i = 0; i < count; i++)
                {
                    var info = Marshal.PtrToStructure<ProcessorPerformanceInfo>(buffer + i * stride);
                    idle[i] = Math.Max(0, info.IdleTime);
                    kernel[i] = Math.Max(0, info.KernelTime);
                    user[i] = Math.Max(0, info.UserTime);
                }
                lock (CoreGate)
                {
                    var previous = _previousCores;
                    _previousCores = new CoreCounters(idle, kernel, user);
                    if (previous is null || previous.Idle.Length != count)
                    {
                        _lastCores = null;
                        return (null, true); // first sample is only a baseline -> "Measuring..."
                    }
                    var values = new int[count];
                    for (var i = 0; i < count; i++)
                        values[i] = SystemMetrics.CoreUsageFromDeltas(idle[i] - previous.Idle[i], kernel[i] - previous.Kernel[i], user[i] - previous.User[i]);
                    _lastCores = values;
                    if (CoreLogging)
                    {
                        try { AppLog.Info("SYSTEM_CORES: n=" + count + " values=" + string.Join(",", values)); }
                        catch { }
                    }
                    return (values, true);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch
        {
            return (null, false);
        }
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

    // ----- all ready drives (cached ~5 s; network drives can be slow to stat) ----------------------------------------

    private const double DrivesCacheMilliseconds = 5000;
    private static readonly object DrivesGate = new();
    private static IReadOnlyList<DriveSnapshot>? _drivesCache;
    private static long _drivesCacheTicks;

    private static IReadOnlyList<DriveSnapshot> ReadDrivesCached(bool force)
    {
        lock (DrivesGate)
        {
            var elapsed = _drivesCache is null ? double.MaxValue : (Stopwatch.GetTimestamp() - _drivesCacheTicks) * 1000.0 / Stopwatch.Frequency;
            if (_drivesCache is not null && !force && elapsed < DrivesCacheMilliseconds) return _drivesCache;
            IReadOnlyList<DriveSnapshot> result;
            try { result = ReadDrives(); }
            catch { result = _drivesCache ?? Array.Empty<DriveSnapshot>(); }
            _drivesCache = result;
            _drivesCacheTicks = Stopwatch.GetTimestamp();
            return result;
        }
    }

    private static IReadOnlyList<DriveSnapshot> ReadDrives()
    {
        var list = new List<DriveSnapshot>();
        string? systemName = null;
        try { systemName = ReadSystemDrive().Name; } catch { }
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (!drive.IsReady) continue;
                    var name = drive.Name.TrimEnd('\\');
                    if (name.Length == 0) continue;
                    var label = string.Empty;
                    try { label = drive.VolumeLabel?.Trim() ?? string.Empty; } catch { }
                    var kind = drive.DriveType switch
                    {
                        DriveType.Fixed => "Fixed",
                        DriveType.Network => "Network",
                        DriveType.Removable => "Removable",
                        DriveType.CDRom => "CD/DVD",
                        DriveType.Ram => "RAM disk",
                        _ => drive.DriveType.ToString(),
                    };
                    var total = Math.Max(0L, drive.TotalSize);
                    var free = Math.Clamp(drive.AvailableFreeSpace, 0L, total);
                    var isSystem = !string.IsNullOrEmpty(systemName) && string.Equals(name, systemName, StringComparison.OrdinalIgnoreCase);
                    // 0.46: SSD/HDD via the local seek-penalty property (no admin; Unknown when undetectable).
                    var mediaType = DriveMediaType.Detect(name, drive.DriveType);
                    list.Add(new DriveSnapshot(name, label, kind, isSystem, true, free, total, mediaType));
                }
                catch { }
            }
        }
        catch { }
        return list.OrderBy(d => d.IsSystem ? 0 : 1).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // ----- GPU adapters from the display-class registry key, and live GPU counters via PDH -------------------------

    private sealed record AboutInfo(string Motherboard, string Bios, string WindowsEdition, int Cores, int Threads, int BaseMhz);

    private const string DisplayClassRegistryPath = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
    private static IReadOnlyList<GpuSnapshot> ReadGpusCached(bool force = false) =>
        GpuRegistryCache.Get(() =>
        {
            try { return ReadGpus(); }
            catch { return Array.Empty<GpuSnapshot>(); }
        }, force);

    private static IReadOnlyList<GpuSnapshot> ReadGpus()
    {
        var list = new List<GpuSnapshot>();
        try
        {
            using var root = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(DisplayClassRegistryPath);
            if (root is null) return Array.Empty<GpuSnapshot>();
            foreach (var keyName in root.GetSubKeyNames())
            {
                if (keyName.Length != 4 || !int.TryParse(keyName, NumberStyles.None, CultureInfo.InvariantCulture, out _)) continue;
                try
                {
                    using var key = root.OpenSubKey(keyName);
                    if (key is null) continue;
                    var description = (key.GetValue("DriverDesc") as string)?.Trim();
                    if (string.IsNullOrWhiteSpace(description)) continue;
                    var driver = (key.GetValue("DriverVersion") as string)?.Trim() ?? string.Empty;
                    long dedicated = 0;
                    try
                    {
                        // The display-class key stores this as a value *named* "HardwareInformation.qwMemorySize"
                        // (64-bit dedicated VRAM; the 32-bit HardwareInformation.MemorySize is wrong for 12 GB cards).
                        var raw = key.GetValue("HardwareInformation.qwMemorySize");
                        if (raw is long l) dedicated = l;
                        else if (raw is int i) dedicated = i;
                        else if (raw is ulong ul && ul <= long.MaxValue) dedicated = (long)ul;
                        else if (raw is not null) long.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out dedicated);
                    }
                    catch { }
                    list.Add(new GpuSnapshot(description, driver, Math.Max(0, dedicated)));
                }
                catch { }
            }
        }
        catch { }
        // Largest dedicated VRAM first (the discrete GPU), then by name; integrated adapters report 0 dedicated bytes.
        return list.OrderByDescending(g => g.DedicatedMemoryBytes).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static readonly object GpuPdhGate = new();
    private static bool _gpuPdhAttempted;
    private static IntPtr _gpuPdhQuery;
    private static IntPtr _gpuEngineCounter;
    private static IntPtr _gpuMemoryCounter;
    private static bool _gpuEngineCounterOk;
    private static bool _gpuMemoryCounterOk;
    private static bool _gpuPdhCollectedOnce;

    private const uint PdhFmtDouble = 0x00000200;
    private const uint PdhMoreData = 0x800007D2;

    [StructLayout(LayoutKind.Sequential)]
    private struct PdhFormattedCounterValue
    {
        public uint CStatus;
        public double DoubleValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PdhFormattedCounterValueItem
    {
        public IntPtr Name;
        public PdhFormattedCounterValue Value;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQueryW(string? dataSource, IntPtr userData, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounterW(IntPtr query, string fullCounterPath, IntPtr userData, out IntPtr counter);
    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint bufferSize, ref uint itemCount, IntPtr buffer);
    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);

    /// <summary>
    /// Live GPU load from PDH: sums every instance of \GPU Engine(*)\Utilization Percentage (aggregate, clamped to
    /// 100) and every instance of \GPU Adapter Memory(*)\Dedicated Usage (bytes). One query is opened lazily and
    /// collected once per page tick. The first collect is only a baseline, so the first reading is "Measuring...";
    /// missing counter sets (no GPU) report unavailable instead of throwing. No per-adapter LUID mapping is attempted:
    /// adapter names/VRAM come from the registry and the two counter sums are across all adapters.
    /// </summary>
    private static (int? UsagePercent, bool UsageAvailable, long? MemoryUsedBytes, bool MemoryAvailable) ReadGpuLoad()
    {
        lock (GpuPdhGate)
        {
            try
            {
                if (!_gpuPdhAttempted)
                {
                    _gpuPdhAttempted = true;
                    InitGpuPdh();
                }
                if (_gpuPdhQuery == IntPtr.Zero) return (null, false, null, false);
                if (PdhCollectQueryData(_gpuPdhQuery) != 0) return (null, false, null, false);
                if (!_gpuPdhCollectedOnce)
                {
                    _gpuPdhCollectedOnce = true;
                    return (null, _gpuEngineCounterOk, null, _gpuMemoryCounterOk);
                }

                var usageAvailable = _gpuEngineCounterOk;
                int? usage = null;
                if (usageAvailable && TryReadPdhArray(_gpuEngineCounter, out var engineSum, out var engineValid, out _))
                {
                    if (engineValid) usage = SystemMetrics.GpuUsagePercent(engineSum);
                }
                else if (usageAvailable)
                {
                    usageAvailable = false;
                }

                var memoryAvailable = _gpuMemoryCounterOk;
                long? memoryUsed = null;
                if (memoryAvailable && TryReadPdhArray(_gpuMemoryCounter, out var memorySum, out var memoryValid, out _))
                {
                    if (memoryValid) memoryUsed = (long)Math.Round(Math.Max(0.0, memorySum), MidpointRounding.AwayFromZero);
                }
                else if (memoryAvailable)
                {
                    memoryAvailable = false;
                }

                return (usage, usageAvailable, memoryUsed, memoryAvailable);
            }
            catch
            {
                return (null, false, null, false);
            }
        }
    }

    private static void InitGpuPdh()
    {
        try
        {
            if (PdhOpenQueryW(null, IntPtr.Zero, out var query) != 0 || query == IntPtr.Zero) return;
            _gpuPdhQuery = query;
            _gpuEngineCounterOk = PdhAddEnglishCounterW(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out var engine) == 0;
            if (_gpuEngineCounterOk) _gpuEngineCounter = engine;
            _gpuMemoryCounterOk = PdhAddEnglishCounterW(query, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out var memory) == 0;
            if (_gpuMemoryCounterOk) _gpuMemoryCounter = memory;
            if (!_gpuEngineCounterOk && !_gpuMemoryCounterOk)
            {
                PdhCloseQuery(query);
                _gpuPdhQuery = IntPtr.Zero;
            }
        }
        catch
        {
            _gpuPdhQuery = IntPtr.Zero;
        }
    }

    private static bool TryReadPdhArray(IntPtr counter, out double sum, out bool anyValid, out int items)
    {
        sum = 0;
        anyValid = false;
        items = 0;
        uint size = 0;
        uint count = 0;
        var status = PdhGetFormattedCounterArrayW(counter, PdhFmtDouble, ref size, ref count, IntPtr.Zero);
        if (status != PdhMoreData || size == 0 || count == 0) return status == 0;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            status = PdhGetFormattedCounterArrayW(counter, PdhFmtDouble, ref size, ref count, buffer);
            if (status != 0) return false;
            items = (int)count;
            var stride = Marshal.SizeOf<PdhFormattedCounterValueItem>();
            for (var i = 0; i < items; i++)
            {
                var item = Marshal.PtrToStructure<PdhFormattedCounterValueItem>(buffer + i * stride);
                // 0 = PDH_CSTATUS_VALID_DATA, 1 = PDH_CSTATUS_NEW_DATA; other codes are stale/error instances.
                if (item.Value.CStatus is not (0u or 1u)) continue;
                anyValid = true;
                if (item.Value.DoubleValue > 0) sum += item.Value.DoubleValue;
            }
            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    // ----- disk activity (PDH PhysicalDisk(_Total) % Disk Time; one collect per page tick; first is baseline) ----

    private static readonly object DiskPdhGate = new();
    private static bool _diskPdhAttempted;
    private static IntPtr _diskPdhQuery;
    private static IntPtr _diskCounter;
    private static bool _diskCounterOk;
    private static bool _diskCollectedOnce;

    private static (int? Percent, bool Available) ReadDiskActivity()
    {
        lock (DiskPdhGate)
        {
            try
            {
                if (!_diskPdhAttempted)
                {
                    _diskPdhAttempted = true;
                    try
                    {
                        if (PdhOpenQueryW(null, IntPtr.Zero, out var query) == 0 && query != IntPtr.Zero)
                        {
                            _diskPdhQuery = query;
                            _diskCounterOk = PdhAddEnglishCounterW(query, @"\PhysicalDisk(_Total)\% Disk Time", IntPtr.Zero, out var counter) == 0;
                            if (_diskCounterOk) _diskCounter = counter;
                            else
                            {
                                PdhCloseQuery(query);
                                _diskPdhQuery = IntPtr.Zero;
                            }
                        }
                    }
                    catch
                    {
                        _diskPdhQuery = IntPtr.Zero;
                    }
                }
                if (_diskPdhQuery == IntPtr.Zero || !_diskCounterOk) return (null, false);
                if (PdhCollectQueryData(_diskPdhQuery) != 0) return (null, false);
                if (!_diskCollectedOnce)
                {
                    _diskCollectedOnce = true;
                    return (null, true);
                }
                if (!TryReadPdhArray(_diskCounter, out var sum, out var anyValid, out _)) return (null, false);
                if (!anyValid) return (null, true);
                return (SystemMetrics.DiskActivityPercent(sum), true);
            }
            catch
            {
                return (null, false);
            }
        }
    }

    // ----- live CPU speed (0.37): PDH \Processor Information(_Total)\% Processor Performance x base clock -----

    private static readonly object CpuSpeedPdhGate = new();
    private static bool _cpuSpeedPdhAttempted;
    private static IntPtr _cpuSpeedPdhQuery;
    private static IntPtr _cpuSpeedCounter;
    private static bool _cpuSpeedCounterOk;
    private static bool _cpuSpeedCollectedOnce;

    /// <summary>Current CPU speed (GHz) = PDH % Processor Performance x base clock. One shared query, collected once
    /// per page tick; the first collect is only a baseline (null). Any failure just yields null (omit the "now" part).</summary>
    private static double? ReadCpuSpeed(int baseMhz)
    {
        lock (CpuSpeedPdhGate)
        {
            try
            {
                if (baseMhz <= 0) return null;
                if (!_cpuSpeedPdhAttempted)
                {
                    _cpuSpeedPdhAttempted = true;
                    try
                    {
                        if (PdhOpenQueryW(null, IntPtr.Zero, out var query) == 0 && query != IntPtr.Zero)
                        {
                            _cpuSpeedPdhQuery = query;
                            _cpuSpeedCounterOk = PdhAddEnglishCounterW(query, @"\Processor Information(_Total)\% Processor Performance", IntPtr.Zero, out var counter) == 0;
                            if (_cpuSpeedCounterOk) _cpuSpeedCounter = counter;
                            else
                            {
                                PdhCloseQuery(query);
                                _cpuSpeedPdhQuery = IntPtr.Zero;
                            }
                        }
                    }
                    catch
                    {
                        _cpuSpeedPdhQuery = IntPtr.Zero;
                    }
                }
                if (_cpuSpeedPdhQuery == IntPtr.Zero || !_cpuSpeedCounterOk) return null;
                if (PdhCollectQueryData(_cpuSpeedPdhQuery) != 0) return null;
                if (!_cpuSpeedCollectedOnce)
                {
                    _cpuSpeedCollectedOnce = true;
                    return null;
                }
                if (!TryReadPdhArray(_cpuSpeedCounter, out var sum, out var anyValid, out _)) return null;
                if (!anyValid) return null;
                return SystemMetrics.CpuSpeedGhz(sum, baseMhz);
            }
            catch
            {
                return null;
            }
        }
    }

    // ----- processes: background sample every ~1 s (CPU% from TotalProcessorTime deltas, working set, threads, PID) ---

    // Slightly under the 1 s cadence: on the 500 ms UI tick the next eligible capture is the one 1 s later
    // (a 1000 ms TTL would slip to every second tick = ~1.5 s because of capture/completion timing jitter).
    private const double ProcessSampleMilliseconds = 800;
    private const int ProcessTop = 15;
    private static readonly bool ProcessLogging =
        string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_E2E_SYSTEM_TICKS"), "1", StringComparison.Ordinal);
    private static readonly object ProcessGate = new();
    private static IReadOnlyList<ProcessSnapshot> _processRows = Array.Empty<ProcessSnapshot>();
    private static IReadOnlyList<ProcessSnapshot> _processAllRows = Array.Empty<ProcessSnapshot>();
    private static int _processCount;
    private static bool _processCpuSampled;
    private static int _processThreadCount;
    private static double _processTotalCpuPercent;
    private static long _processTotalMemoryBytes;
    private static long _processSampleTicks;
    private static bool _processSampling;
    private static Dictionary<int, TimeSpan>? _processPrevious;
    private static DateTime _processSampleStartedAt;
    // 0.46: per-process GPU availability from the last completed sample (exposed on the snapshot for the UI).
    private static bool _processGpuUsageAvailable;
    private static bool _processGpuMemoryAvailable;

    // ----- 0.46 per-process GPU counters via PDH: \GPU Engine(*)\Utilization Percentage and \GPU Process Memory(*) ---

    private static readonly object ProcessGpuPdhGate = new();
    private static bool _processGpuPdhAttempted;
    private static IntPtr _processGpuPdhQuery;
    private static IntPtr _processGpuEngineCounter;
    private static IntPtr _processGpuDedicatedCounter;
    private static IntPtr _processGpuSharedCounter;
    private static bool _processGpuEngineCounterOk;
    private static bool _processGpuDedicatedCounterOk;
    private static bool _processGpuSharedCounterOk;
    private static bool _processGpuPdhCollectedOnce;

    /// <summary>
    /// Reads the per-process GPU counters for the current sample. GPU Engine instances are named "pid_&lt;n&gt;_luid_...";
    /// their Utilization Percentage values are summed per PID (all engines) and clamped to 0..100 for By Graphics.
    /// GPU Process Memory Dedicated + Shared Usage are summed per PID as the fallback (bytes). The first collect is only
    /// a baseline for the rate counter, so usage reports unavailable on that first tick; any failure just means no GPU
    /// data (never throws). No administrator rights are needed to read these counters.
    /// </summary>
    private static (Dictionary<int, double> UsageByPid, Dictionary<int, long> MemoryByPid, bool UsageAvailable, bool MemoryAvailable) ReadPerProcessGpu()
    {
        lock (ProcessGpuPdhGate)
        {
            try
            {
                if (!_processGpuPdhAttempted)
                {
                    _processGpuPdhAttempted = true;
                    try
                    {
                        if (PdhOpenQueryW(null, IntPtr.Zero, out var query) == 0 && query != IntPtr.Zero)
                        {
                            _processGpuPdhQuery = query;
                            _processGpuEngineCounterOk = PdhAddEnglishCounterW(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out var engine) == 0;
                            if (_processGpuEngineCounterOk) _processGpuEngineCounter = engine;
                            _processGpuDedicatedCounterOk = PdhAddEnglishCounterW(query, @"\GPU Process Memory(*)\Dedicated Usage", IntPtr.Zero, out var dedicated) == 0;
                            if (_processGpuDedicatedCounterOk) _processGpuDedicatedCounter = dedicated;
                            _processGpuSharedCounterOk = PdhAddEnglishCounterW(query, @"\GPU Process Memory(*)\Shared Usage", IntPtr.Zero, out var shared) == 0;
                            if (_processGpuSharedCounterOk) _processGpuSharedCounter = shared;
                            if (!_processGpuEngineCounterOk && !_processGpuDedicatedCounterOk && !_processGpuSharedCounterOk)
                            {
                                PdhCloseQuery(query);
                                _processGpuPdhQuery = IntPtr.Zero;
                            }
                        }
                    }
                    catch
                    {
                        _processGpuPdhQuery = IntPtr.Zero;
                    }
                }
                var usage = new Dictionary<int, double>();
                var memory = new Dictionary<int, long>();
                if (_processGpuPdhQuery == IntPtr.Zero) return (usage, memory, false, false);
                if (PdhCollectQueryData(_processGpuPdhQuery) != 0) return (usage, memory, false, false);
                var firstCollect = !_processGpuPdhCollectedOnce;
                _processGpuPdhCollectedOnce = true;

                var usageAvailable = false;
                if (_processGpuEngineCounterOk && !firstCollect && TryReadNamedPdhItems(_processGpuEngineCounter, out var engineItems))
                {
                    foreach (var (name, value) in engineItems)
                    {
                        if (!TryParsePidFromGpuInstance(name, out var pid)) continue;
                        if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0)
                        {
                            if (!usage.ContainsKey(pid)) usage[pid] = 0;
                            continue;
                        }
                        usage[pid] = usage.TryGetValue(pid, out var sum) ? sum + value : value;
                    }
                    usageAvailable = engineItems.Count > 0;
                    foreach (var key in usage.Keys.ToList()) usage[key] = Math.Clamp(usage[key], 0.0, 100.0);
                }

                var memoryAvailable = false;
                if (_processGpuDedicatedCounterOk || _processGpuSharedCounterOk)
                {
                    var anyItems = false;
                    if (_processGpuDedicatedCounterOk && TryReadNamedPdhItems(_processGpuDedicatedCounter, out var dedicatedItems))
                    {
                        anyItems |= dedicatedItems.Count > 0;
                        AddGpuMemoryItems(dedicatedItems, memory);
                    }
                    if (_processGpuSharedCounterOk && TryReadNamedPdhItems(_processGpuSharedCounter, out var sharedItems))
                    {
                        anyItems |= sharedItems.Count > 0;
                        AddGpuMemoryItems(sharedItems, memory);
                    }
                    memoryAvailable = anyItems;
                }
                return (usage, memory, usageAvailable, memoryAvailable);
            }
            catch
            {
                return (new Dictionary<int, double>(), new Dictionary<int, long>(), false, false);
            }
        }
    }

    private static void AddGpuMemoryItems(List<(string Name, double Value)> items, Dictionary<int, long> memory)
    {
        foreach (var (name, value) in items)
        {
            if (!TryParsePidFromGpuInstance(name, out var pid)) continue;
            if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0)
            {
                if (!memory.ContainsKey(pid)) memory[pid] = 0;
                continue;
            }
            var bytes = (long)Math.Round(value, MidpointRounding.AwayFromZero);
            memory[pid] = memory.TryGetValue(pid, out var sum) ? sum + bytes : bytes;
        }
    }

    /// <summary>GPU counter instance names start with "pid_&lt;number&gt;_..." (engine and process-memory counter sets).</summary>
    internal static bool TryParsePidFromGpuInstance(string? instanceName, out int pid)
    {
        pid = 0;
        if (string.IsNullOrEmpty(instanceName) || !instanceName.StartsWith("pid_", StringComparison.Ordinal)) return false;
        var i = 4;
        while (i < instanceName.Length && char.IsDigit(instanceName[i])) i++;
        if (i == 4) return false;
        return int.TryParse(instanceName.AsSpan(4, i - 4), NumberStyles.None, CultureInfo.InvariantCulture, out pid) && pid > 0;
    }

    /// <summary>Reads every valid instance of a wildcard PDH counter as (instance name, value).</summary>
    private static bool TryReadNamedPdhItems(IntPtr counter, out List<(string Name, double Value)> items)
    {
        items = new List<(string Name, double Value)>();
        uint size = 0;
        uint count = 0;
        var status = PdhGetFormattedCounterArrayW(counter, PdhFmtDouble, ref size, ref count, IntPtr.Zero);
        if (status != PdhMoreData || size == 0 || count == 0) return status == 0;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            status = PdhGetFormattedCounterArrayW(counter, PdhFmtDouble, ref size, ref count, buffer);
            if (status != 0) return false;
            var stride = Marshal.SizeOf<PdhFormattedCounterValueItem>();
            for (var i = 0; i < (int)count; i++)
            {
                var item = Marshal.PtrToStructure<PdhFormattedCounterValueItem>(buffer + i * stride);
                // 0 = PDH_CSTATUS_VALID_DATA, 1 = PDH_CSTATUS_NEW_DATA; other codes are stale/error instances.
                if (item.Value.CStatus is not (0u or 1u)) continue;
                var name = item.Name == IntPtr.Zero ? null : Marshal.PtrToStringUni(item.Name);
                if (!string.IsNullOrEmpty(name)) items.Add((name!, item.Value.DoubleValue));
            }
            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static (IReadOnlyList<ProcessSnapshot> Processes, IReadOnlyList<ProcessSnapshot> All, int Count, bool CpuSampled,
        int ThreadCount, double TotalCpuPercent, long TotalMemoryBytes, bool GpuUsageAvailable, bool GpuMemoryAvailable) ReadProcessesCached(bool force)
    {
        bool start = false;
        IReadOnlyList<ProcessSnapshot> rows;
        IReadOnlyList<ProcessSnapshot> all;
        int count;
        bool sampled;
        int threads;
        double totalCpu;
        long totalMemory;
        bool gpuUsageAvailable;
        bool gpuMemoryAvailable;
        lock (ProcessGate)
        {
            rows = _processRows;
            all = _processAllRows;
            count = _processCount;
            sampled = _processCpuSampled;
            threads = _processThreadCount;
            totalCpu = _processTotalCpuPercent;
            totalMemory = _processTotalMemoryBytes;
            gpuUsageAvailable = _processGpuUsageAvailable;
            gpuMemoryAvailable = _processGpuMemoryAvailable;
            var elapsed = (Stopwatch.GetTimestamp() - _processSampleTicks) * 1000.0 / Stopwatch.Frequency;
            if ((force || elapsed >= ProcessSampleMilliseconds) && !_processSampling)
            {
                _processSampling = true;
                start = true;
            }
        }
        if (start) _ = Task.Run(SampleProcesses);
        return (rows, all, count, sampled, threads, totalCpu, totalMemory, gpuUsageAvailable, gpuMemoryAvailable);
    }

    private static void SampleProcesses()
    {
        try
        {
            var started = DateTime.UtcNow;
            var raw = new List<(int Pid, string Name, TimeSpan Cpu, long WorkingSet, int Threads)>();
            try
            {
                foreach (var process in Process.GetProcesses())
                {
                    try
                    {
                        var threads = 0;
                        try { threads = process.Threads.Count; } catch { }
                        raw.Add((process.Id, process.ProcessName, process.TotalProcessorTime, process.WorkingSet64, threads));
                    }
                    catch { }
                    finally { process.Dispose(); }
                }
            }
            catch { }

            // 0.46: per-process GPU usage + GPU memory for this sample (empty when the PC exposes no GPU counters).
            var gpu = ReadPerProcessGpu();

            lock (ProcessGate)
            {
                var previous = _processPrevious;
                var elapsed = previous is null ? TimeSpan.Zero : started - _processSampleStartedAt;
                var current = new Dictionary<int, TimeSpan>(raw.Count);
                var all = new List<ProcessSnapshot>(raw.Count);
                foreach (var p in raw)
                {
                    current[p.Pid] = p.Cpu;
                    var cpu = 0.0;
                    if (previous is not null && previous.TryGetValue(p.Pid, out var before) && elapsed > TimeSpan.Zero)
                        cpu = SystemMetrics.ProcessCpuPercent(p.Cpu - before, elapsed, Environment.ProcessorCount);
                    double? gpuPercent = null;
                    if (gpu.UsageAvailable) gpuPercent = gpu.UsageByPid.TryGetValue(p.Pid, out var gpuValue) ? gpuValue : 0.0;
                    long? gpuMemory = null;
                    if (gpu.MemoryAvailable) gpuMemory = gpu.MemoryByPid.TryGetValue(p.Pid, out var gpuBytes) ? gpuBytes : 0L;
                    all.Add(new ProcessSnapshot(p.Name, p.Pid, cpu, Math.Max(0, p.WorkingSet), Math.Max(0, p.Threads), gpuPercent, gpuMemory));
                }
                var totalThreads = 0;
                double totalCpu = 0;
                long totalMemory = 0;
                foreach (var row in all)
                {
                    totalThreads += row.ThreadCount;
                    totalCpu += row.CpuPercent;
                    totalMemory += row.WorkingSetBytes;
                }

                // Union of top-by-CPU and top-by-memory; the Processes card re-sorts this for whichever toggle is active.
                var chosen = new Dictionary<int, ProcessSnapshot>();
                foreach (var row in all.OrderByDescending(p => p.CpuPercent).ThenByDescending(p => p.WorkingSetBytes).ThenBy(p => p.Pid).Take(ProcessTop))
                    chosen[row.Pid] = row;
                foreach (var row in all.OrderByDescending(p => p.WorkingSetBytes).ThenByDescending(p => p.CpuPercent).ThenBy(p => p.Pid).Take(ProcessTop))
                    chosen[row.Pid] = row;

                _processPrevious = current;
                _processSampleStartedAt = started;
                _processRows = chosen.Values.ToList();
                _processAllRows = all;
                _processCount = all.Count;
                _processThreadCount = totalThreads;
                _processTotalCpuPercent = Math.Clamp(totalCpu, 0.0, 100.0);
                _processTotalMemoryBytes = Math.Max(0, totalMemory);
                _processCpuSampled = previous is not null && previous.Count > 0;
                _processSampleTicks = Stopwatch.GetTimestamp();
                _processSampling = false;
                _processGpuUsageAvailable = gpu.UsageAvailable;
                _processGpuMemoryAvailable = gpu.MemoryAvailable;

                if (ProcessLogging)
                {
                    try { AppLog.Info("SYSTEM_PROCESS_SAMPLE count=" + all.Count + " rows=" + chosen.Count + " cpuSampled=" + (_processCpuSampled ? "1" : "0")
                        + " gpuUsage=" + (gpu.UsageAvailable ? "1" : "0") + " gpuMemory=" + (gpu.MemoryAvailable ? "1" : "0")); }
                    catch { }
                }
            }
        }
        catch
        {
            lock (ProcessGate)
            {
                _processSampling = false;
                _processSampleTicks = Stopwatch.GetTimestamp();
            }
        }
    }

    // ----- richer About this PC facts: board/BIOS, Windows edition/build, CPU cores/threads/base speed -------------

    private static AboutInfo ReadAboutCached(bool force = false) =>
        AboutCache.Get(() =>
        {
            try { return ReadAbout(); }
            catch { return new AboutInfo("Motherboard information unavailable", "BIOS information unavailable", "Windows edition unavailable", 0, 0, 0); }
        }, force);

    private static AboutInfo ReadAbout()
    {
        var motherboard = "Motherboard information unavailable";
        var bios = "BIOS information unavailable";
        var edition = "Windows edition unavailable";
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            if (key is not null)
            {
                motherboard = SystemMetrics.FormatBoard(key.GetValue("BaseBoardManufacturer") as string, key.GetValue("BaseBoardProduct") as string);
                bios = SystemMetrics.FormatBios(key.GetValue("BIOSVersion") as string, key.GetValue("BIOSReleaseDate") as string);
            }
        }
        catch { }
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (key is not null)
            {
                var product = (key.GetValue("ProductName") as string)?.Trim() ?? string.Empty;
                var display = (key.GetValue("DisplayVersion") as string)?.Trim() ?? string.Empty;
                var build = (key.GetValue("CurrentBuild") as string)?.Trim() ?? (key.GetValue("CurrentBuildNumber") as string)?.Trim() ?? string.Empty;
                var ubrRaw = key.GetValue("UBR");
                var ubr = ubrRaw is int ubrInt ? ubrInt.ToString(CultureInfo.InvariantCulture) : (ubrRaw?.ToString()?.Trim() ?? string.Empty);
                var name = (product + (display.Length > 0 ? " " + display : string.Empty)).Trim();
                if (build.Length > 0) name += (name.Length > 0 ? " · build " : "Build ") + build + (ubr.Length > 0 ? "." + ubr : string.Empty);
                if (name.Length > 0) edition = name;
            }
        }
        catch { }
        var mhz = 0;
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            if (key?.GetValue("~MHz") is int value) mhz = value;
        }
        catch { }
        var cores = 0;
        try { cores = CountPhysicalCores(); } catch { }
        var threads = 0;
        try { threads = Environment.ProcessorCount; } catch { }
        return new AboutInfo(motherboard, bios, edition, cores, threads, mhz);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemLogicalProcessorInformation
    {
        public UIntPtr ProcessorMask;
        public uint Relationship;
        public uint Padding;
        public ulong Union0;
        public ulong Union1;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetLogicalProcessorInformation(IntPtr buffer, ref uint returnedLength);

    private static int CountPhysicalCores()
    {
        uint length = 0;
        GetLogicalProcessorInformation(IntPtr.Zero, ref length);
        if (length == 0) return 0;
        var buffer = Marshal.AllocHGlobal((int)length);
        try
        {
            if (!GetLogicalProcessorInformation(buffer, ref length)) return 0;
            var size = Marshal.SizeOf<SystemLogicalProcessorInformation>();
            if (size <= 0) return 0;
            var count = (int)(length / (uint)size);
            var cores = 0;
            for (var i = 0; i < count; i++)
            {
                var info = Marshal.PtrToStructure<SystemLogicalProcessorInformation>(buffer + i * size);
                if (info.Relationship == 0) cores++; // RelationProcessorCore
            }
            return cores;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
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
