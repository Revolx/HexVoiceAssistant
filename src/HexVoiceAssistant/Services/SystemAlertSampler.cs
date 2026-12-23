using System.Runtime.InteropServices;

namespace HexVoiceAssistant;

/// <summary>One complete local system reading, with percentages on the 0-100 scale.</summary>
public readonly record struct SystemAlertReading(
    double CpuPercent,
    double MemoryPercent,
    double LowestFixedDriveFreePercent);

/// <summary>Source of system readings for <see cref="SystemAlertMonitor"/>. <see cref="Read"/> returns null when no complete reading is available and never throws.</summary>
public interface ISystemAlertSampler
{
    SystemAlertReading? Read();

    /// <summary>
    /// Optional notification that sampling has just (re)started, for example when alerts are switched on. The real
    /// sampler uses it to capture a fresh CPU baseline immediately so the very first tick five seconds later already
    /// has a valid delta; implementations that need no warm-up can keep the default no-op.
    /// </summary>
    void BeginSampling() { }
}

/// <summary>Injected raw CPU counters used by the sampler's internal test seam.</summary>
internal readonly record struct CpuTimeTotals(ulong Idle, ulong Kernel, ulong User);

/// <summary>Injected raw physical-memory totals used by the sampler's internal test seam.</summary>
internal readonly record struct MemoryTotals(ulong TotalBytes, ulong AvailableBytes);

/// <summary>Injected free/total bytes for one fixed drive used by the sampler's internal test seam.</summary>
internal readonly record struct FixedDriveSpace(long FreeBytes, long TotalBytes);

/// <summary>
/// Lightweight, local, non-blocking sampler for the three alert inputs: aggregate CPU usage (GetSystemTimes deltas,
/// the same fast kernel source the System page uses), physical memory usage (GlobalMemoryStatusEx), and the lowest
/// free-space percentage across ready fixed drives (DriveInfo). No PDH query, WMI call, network access, or sleep is
/// used. CPU needs a baseline: <see cref="Read"/> returns null on the first call and again when the previous
/// baseline is too young (&lt;200 ms) or stale (&gt;30 s), so the caller simply skips that tick. The next call at the
/// normal five-second cadence produces a current reading. <see cref="BeginSampling"/> captures that baseline early
/// (the monitor calls it when monitoring starts), so the first tick after enabling already has a valid CPU delta. Any failure (P/Invoke, memory read, drive enumeration, no
/// ready fixed drive) also produces null rather than an exception and the next call starts a fresh baseline.
/// </summary>
public sealed class SystemAlertSampler : ISystemAlertSampler
{
    internal const long MinimumCpuDeltaMilliseconds = 200;
    internal const long MaximumCpuDeltaMilliseconds = 30_000;

    private readonly Func<CpuTimeTotals> _readCpuTimes;
    private readonly Func<MemoryTotals> _readMemoryTotals;
    private readonly Func<IReadOnlyList<FixedDriveSpace>> _readFixedDrives;
    private readonly Func<long> _nowMilliseconds;
    private readonly object _gate = new();

    private CpuTimeTotals? _previousCpu;
    private long _previousCpuAt;

    /// <summary>The real local sampler: GetSystemTimes, GlobalMemoryStatusEx, and DriveInfo.GetDrives().</summary>
    public SystemAlertSampler()
        : this(ReadNativeCpuTimes, ReadNativeMemoryTotals, ReadNativeFixedDrives, () => Environment.TickCount64)
    {
    }

    /// <summary>Test seam: inject the three raw readers and a monotonic millisecond clock.</summary>
    internal SystemAlertSampler(
        Func<CpuTimeTotals> readCpuTimes,
        Func<MemoryTotals> readMemoryTotals,
        Func<IReadOnlyList<FixedDriveSpace>> readFixedDrives,
        Func<long>? nowMilliseconds = null)
    {
        _readCpuTimes = readCpuTimes ?? throw new ArgumentNullException(nameof(readCpuTimes));
        _readMemoryTotals = readMemoryTotals ?? throw new ArgumentNullException(nameof(readMemoryTotals));
        _readFixedDrives = readFixedDrives ?? throw new ArgumentNullException(nameof(readFixedDrives));
        _nowMilliseconds = nowMilliseconds ?? (() => Environment.TickCount64);
    }

    /// <summary>
    /// Captures the CPU baseline right now (when monitoring is switched on) so the next normal five-second tick can
    /// compute a current reading instead of spending a whole tick warming up. Any failure simply clears the baseline.
    /// </summary>
    public void BeginSampling()
    {
        lock (_gate)
        {
            try
            {
                _previousCpu = _readCpuTimes();
                _previousCpuAt = _nowMilliseconds();
            }
            catch
            {
                _previousCpu = null;
            }
        }
    }

    /// <summary>Returns the next complete reading, or null while warming up, after a stale baseline, or on any error.</summary>
    public SystemAlertReading? Read()
    {
        lock (_gate)
        {
            try
            {
                var cpu = ReadCpuPercent();
                if (cpu is null) return null;
                var memory = ReadMemoryPercent();
                if (memory is null) return null;
                var disk = ReadLowestFixedDriveFreePercent();
                if (disk is null) return null;
                return new SystemAlertReading(cpu.Value, memory.Value, disk.Value);
            }
            catch
            {
                // Defensive: an unexpected failure becomes a skipped sample, never a crash. Start a fresh baseline.
                _previousCpu = null;
                return null;
            }
        }
    }

    private double? ReadCpuPercent()
    {
        CpuTimeTotals current;
        try
        {
            current = _readCpuTimes();
        }
        catch
        {
            _previousCpu = null;
            return null;
        }

        var now = _nowMilliseconds();
        if (_previousCpu is null)
        {
            // First reading only establishes the baseline. The next sample (normally five seconds later) has a delta.
            _previousCpu = current;
            _previousCpuAt = now;
            return null;
        }

        var elapsed = now - _previousCpuAt;
        if (elapsed < MinimumCpuDeltaMilliseconds)
        {
            // Too close to the previous sample for a stable delta: skip without overwriting the baseline, so the
            // following call measures from the previous baseline rather than losing the interval.
            return null;
        }

        var previous = _previousCpu.Value;
        if (elapsed > MaximumCpuDeltaMilliseconds
            || current.Idle < previous.Idle
            || current.Kernel < previous.Kernel
            || current.User < previous.User)
        {
            // Stale baseline (sleep/resume, long pause) or counters that went backwards: re-baseline, skip this sample.
            _previousCpu = current;
            _previousCpuAt = now;
            return null;
        }

        _previousCpu = current;
        _previousCpuAt = now;
        var percent = SystemMetrics.CpuUsageFromDeltas(
            ToDelta(current.Idle - previous.Idle),
            ToDelta(current.Kernel - previous.Kernel),
            ToDelta(current.User - previous.User));
        return percent is null ? null : (double)percent.Value;
    }

    private double? ReadMemoryPercent()
    {
        try
        {
            var totals = _readMemoryTotals();
            return MemoryUsedPercent(totals.TotalBytes, totals.AvailableBytes);
        }
        catch
        {
            return null;
        }
    }

    private double? ReadLowestFixedDriveFreePercent()
    {
        try
        {
            return LowestFreePercent(_readFixedDrives());
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Physical memory used percentage, clamped to 0-100; null when total memory is unknown (zero).</summary>
    internal static double? MemoryUsedPercent(ulong totalBytes, ulong availableBytes)
    {
        if (totalBytes == 0) return null;
        var available = availableBytes > totalBytes ? totalBytes : availableBytes;
        var used = totalBytes - available;
        var percent = used * 100.0 / totalBytes;
        if (!double.IsFinite(percent)) return null;
        return Math.Clamp(percent, 0.0, 100.0);
    }

    /// <summary>Free percentage for one drive, clamped to 0-100; null when the total is zero or negative.</summary>
    internal static double? FreePercent(long freeBytes, long totalBytes)
    {
        if (totalBytes <= 0) return null;
        var free = Math.Clamp(freeBytes, 0L, totalBytes);
        var percent = free * 100.0 / totalBytes;
        if (!double.IsFinite(percent)) return null;
        return Math.Clamp(percent, 0.0, 100.0);
    }

    /// <summary>The lowest free percentage across the supplied fixed drives, skipping unusable (zero-total) entries.</summary>
    internal static double? LowestFreePercent(IEnumerable<FixedDriveSpace>? drives)
    {
        if (drives is null) return null;
        double? lowest = null;
        foreach (var drive in drives)
        {
            var percent = FreePercent(drive.FreeBytes, drive.TotalBytes);
            if (percent is null) continue;
            if (lowest is null || percent.Value < lowest.Value) lowest = percent;
        }
        return lowest;
    }

    private static long ToDelta(ulong difference) =>
        difference > (ulong)long.MaxValue ? long.MaxValue : (long)difference;

    // ----- native local reads ------------------------------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint LowDateTime;
        public uint HighDateTime;
    }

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
    private static extern bool GetSystemTimes(out FileTime idleTime, out FileTime kernelTime, out FileTime userTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    private static CpuTimeTotals ReadNativeCpuTimes()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user))
            throw new InvalidOperationException("GetSystemTimes failed with error " + Marshal.GetLastWin32Error() + ".");
        return new CpuTimeTotals(ToUlong(idle), ToUlong(kernel), ToUlong(user));
    }

    private static MemoryTotals ReadNativeMemoryTotals()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref status))
            throw new InvalidOperationException("GlobalMemoryStatusEx failed with error " + Marshal.GetLastWin32Error() + ".");
        return new MemoryTotals(status.TotalPhys, status.AvailPhys);
    }

    private static IReadOnlyList<FixedDriveSpace> ReadNativeFixedDrives()
    {
        var drives = new List<FixedDriveSpace>();
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
                    var total = drive.TotalSize;
                    if (total <= 0) continue;
                    drives.Add(new FixedDriveSpace(Math.Clamp(drive.AvailableFreeSpace, 0L, total), total));
                }
                catch
                {
                    // The drive disappeared, was locked, or became not ready: skip it and keep the other fixed drives.
                }
            }
        }
        catch
        {
            // Enumeration itself failed: return no drives, which the caller treats as an unavailable sample.
        }
        return drives;
    }

    private static ulong ToUlong(FileTime time) => ((ulong)time.HighDateTime << 32) | time.LowDateTime;
}
