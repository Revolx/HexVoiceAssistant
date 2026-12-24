using System.Diagnostics;
using System.Globalization;

namespace HexVoiceAssistant;

/// <summary>Result of one System dashboard voice readout: the answer text (also used for Home history) and whether data was available.</summary>
public sealed record SystemVoiceInfoResult(bool Success, string Message);

/// <summary>One aggregated top-CPU process entry (name, percent of all cores, 0..100).</summary>
public sealed record SystemVoiceTopCpuEntry(string Name, double Percent);

/// <summary>Result of a short CPU delta sample; Success is false when no process CPU delta could be read.</summary>
public sealed record SystemVoiceTopCpuSample(bool Success, IReadOnlyList<SystemVoiceTopCpuEntry> Entries);

/// <summary>
/// Built-in read-only System dashboard voice readouts. Uses the public <see cref="SystemPageProvider.Capture"/> snapshot
/// (Drives, Gpus, GPU usage/VRAM counters, Processes, ProcessCount, memory, motherboard), plus a short own CPU delta
/// sample for the top-CPU question. All values stay in notifications/history; only caller-side metadata logging
/// (kind + ok flag) is meant for the activity log. No network, no writes, no new services.
/// </summary>
public sealed class SystemVoiceInfoService
{
    public const string LogName = "SYSTEM_VOICE_INFO";
    public const string CpuFailureMessage = "I couldn't read CPU usage right now.";
    public const string MemoryFailureMessage = "I couldn't read memory usage right now.";
    public const string GpuUnavailableMessage = "GPU information unavailable.";
    public const string GpuUsageUnavailableMessage = "GPU usage is unavailable.";
    public const string GpuMemoryUnavailableMessage = "GPU memory usage is unavailable.";
    public const string ProcessCountFailureMessage = "I couldn't read the process count right now.";
    public const string DrivesFailureMessage = "I couldn't read the drive list right now.";
    public const string RamUnavailableMessage = "RAM information is unavailable.";
    public const string MotherboardUnavailableMessage = "Motherboard information unavailable.";

    /// <summary>Wait before retrying a GPU sample whose PDH counters were still calibrating (first collect is a baseline).</summary>
    public static readonly TimeSpan GpuRetryDelay = TimeSpan.FromMilliseconds(300);

    /// <summary>Window for the own top-CPU delta sample.</summary>
    public static readonly TimeSpan CpuSampleWindow = TimeSpan.FromMilliseconds(400);

    private static readonly HashSet<string> ExcludedProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Idle", "System", "System Idle Process", "Registry", "Memory Compression", "Secure System",
    };

    private readonly Func<SystemPageSnapshot> _capture;
    private readonly Func<SystemPageSnapshot> _captureFresh;
    private readonly Func<SystemVoiceTopCpuSample> _topCpuSample;
    private readonly Func<IReadOnlyList<ProcessSnapshot>> _memoryFallback;
    private readonly Func<int> _liveProcessCount;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly string _ownProcessName;

    public SystemVoiceInfoService(
        Func<SystemPageSnapshot>? capture = null,
        Func<SystemVoiceTopCpuSample>? topCpuSample = null,
        Func<IReadOnlyList<ProcessSnapshot>>? memoryFallback = null,
        Func<int>? liveProcessCount = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        string? ownProcessName = null,
        Func<SystemPageSnapshot>? captureFresh = null)
    {
        _ownProcessName = string.IsNullOrWhiteSpace(ownProcessName) ? SafeOwnProcessName() : ownProcessName!.Trim();
        // 0.34: reuse the System page's cached snapshot (prefill + 2 Hz timer) while it is fresh; only capture when
        // no recent snapshot exists. Tests that inject a fake capture keep their retry behaviour via _captureFresh.
        _capture = capture ?? (() => SystemPageProvider.GetOrCaptureSnapshot());
        _captureFresh = captureFresh ?? capture ?? (() => SystemPageProvider.Capture());
        _topCpuSample = topCpuSample ?? (() => SampleTopCpu(CpuSampleWindow, _ownProcessName));
        _memoryFallback = memoryFallback ?? (() => SampleMemoryProcesses(_ownProcessName));
        _liveProcessCount = liveProcessCount ?? CountLiveProcesses;
        _delay = delay ?? ((time, token) => Task.Delay(time, token));
    }

    /// <summary>Activity-log key for a kind (metadata only; never includes a value, process name or drive).</summary>
    public static string LogKey(SystemVoiceInfoKind kind) => kind switch
    {
        SystemVoiceInfoKind.Gpu => "gpu",
        SystemVoiceInfoKind.GpuUsage => "gpuusage",
        SystemVoiceInfoKind.Vram => "vram",
        SystemVoiceInfoKind.TopCpu => "topcpu",
        SystemVoiceInfoKind.TopMemory => "topmemory",
        SystemVoiceInfoKind.ProcessCount => "processcount",
        SystemVoiceInfoKind.Drives => "drives",
        SystemVoiceInfoKind.Ram => "ram",
        SystemVoiceInfoKind.Motherboard => "motherboard",
        _ => "unknown",
    };

    /// <summary>Clear failure wording for a kind when its data or sample cannot be read.</summary>
    public static string FailureMessage(SystemVoiceInfoKind kind) => kind switch
    {
        SystemVoiceInfoKind.Gpu => GpuUnavailableMessage,
        SystemVoiceInfoKind.GpuUsage => GpuUsageUnavailableMessage,
        SystemVoiceInfoKind.Vram => GpuMemoryUnavailableMessage,
        SystemVoiceInfoKind.TopCpu => CpuFailureMessage,
        SystemVoiceInfoKind.TopMemory => MemoryFailureMessage,
        SystemVoiceInfoKind.ProcessCount => ProcessCountFailureMessage,
        SystemVoiceInfoKind.Drives => DrivesFailureMessage,
        SystemVoiceInfoKind.Ram => RamUnavailableMessage,
        SystemVoiceInfoKind.Motherboard => MotherboardUnavailableMessage,
        _ => "I couldn't read system information right now.",
    };

    public async Task<SystemVoiceInfoResult> ReadAsync(SystemVoiceInfoKind kind, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (kind == SystemVoiceInfoKind.TopCpu)
            {
                var sample = _topCpuSample();
                cancellationToken.ThrowIfCancellationRequested();
                return FormatTopCpu(sample);
            }

            var snapshot = _capture();
            if (kind == SystemVoiceInfoKind.GpuUsage && snapshot.GpuUsagePercent is null && snapshot.GpuUsageAvailable)
            {
                // The first PDH collect is only a baseline, so retry once after a short pause for a live sample.
                await _delay(GpuRetryDelay, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                snapshot = _captureFresh();
            }
            else if (kind == SystemVoiceInfoKind.Vram && snapshot.GpuMemoryUsedBytes is null && snapshot.GpuMemoryAvailable)
            {
                await _delay(GpuRetryDelay, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                snapshot = _captureFresh();
            }

            return kind switch
            {
                SystemVoiceInfoKind.Gpu => FormatGpu(snapshot),
                SystemVoiceInfoKind.GpuUsage => FormatGpuUsage(snapshot),
                SystemVoiceInfoKind.Vram => FormatVram(snapshot),
                SystemVoiceInfoKind.TopMemory => FormatTopMemory(snapshot),
                SystemVoiceInfoKind.ProcessCount => FormatProcessCount(snapshot),
                SystemVoiceInfoKind.Drives => FormatDrives(snapshot),
                SystemVoiceInfoKind.Ram => FormatRam(snapshot),
                SystemVoiceInfoKind.Motherboard => FormatMotherboard(snapshot),
                _ => new SystemVoiceInfoResult(false, FailureMessage(kind)),
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return new SystemVoiceInfoResult(false, FailureMessage(kind));
        }
    }

    private static SystemVoiceInfoResult FormatGpu(SystemPageSnapshot snapshot)
    {
        var text = SystemMetrics.FormatGpuNames(snapshot.Gpus);
        if (string.IsNullOrWhiteSpace(text) || text.StartsWith("GPU information unavailable", StringComparison.OrdinalIgnoreCase))
            return new SystemVoiceInfoResult(false, GpuUnavailableMessage);
        return new SystemVoiceInfoResult(true, "GPU: " + text + ".");
    }

    private static SystemVoiceInfoResult FormatGpuUsage(SystemPageSnapshot snapshot)
    {
        if (snapshot.GpuUsagePercent is int usage)
            return new SystemVoiceInfoResult(true, "GPU usage is " + Math.Clamp(usage, 0, 100).ToString(CultureInfo.InvariantCulture) + "%.");
        return new SystemVoiceInfoResult(false, GpuUsageUnavailableMessage);
    }

    private static SystemVoiceInfoResult FormatVram(SystemPageSnapshot snapshot)
    {
        var total = SystemMetrics.GpuTotalDedicatedBytes(snapshot.Gpus);
        if (!snapshot.GpuMemoryAvailable || snapshot.GpuMemoryUsedBytes is not long usedRaw || total <= 0)
            return new SystemVoiceInfoResult(false, GpuMemoryUnavailableMessage);
        var used = Math.Clamp(usedRaw, 0, total);
        var percent = (int)Math.Round(used * 100.0 / total, MidpointRounding.AwayFromZero);
        return new SystemVoiceInfoResult(true,
            "VRAM: " + SystemMetrics.FormatBytes(used) + " of " + SystemMetrics.FormatBytes(total) + " used (" +
            percent.ToString(CultureInfo.InvariantCulture) + "%).");
    }

    private static SystemVoiceInfoResult FormatTopCpu(SystemVoiceTopCpuSample? sample)
    {
        if (sample is null || !sample.Success || sample.Entries is null || sample.Entries.Count == 0)
            return new SystemVoiceInfoResult(false, CpuFailureMessage);
        var parts = new List<string>(3);
        foreach (var entry in sample.Entries)
        {
            if (parts.Count >= 3) break;
            var name = CleanProcessName(entry.Name);
            if (name.Length == 0) continue;
            var raw = entry.Percent;
            if (double.IsNaN(raw) || double.IsInfinity(raw)) raw = 0;
            var percent = (int)Math.Round(Math.Clamp(raw, 0.0, 100.0), MidpointRounding.AwayFromZero);
            parts.Add(name + " (" + percent.ToString(CultureInfo.InvariantCulture) + "%)");
        }
        if (parts.Count == 0) return new SystemVoiceInfoResult(false, CpuFailureMessage);
        return new SystemVoiceInfoResult(true, "Top CPU: " + string.Join(", ", parts) + ".");
    }

    private SystemVoiceInfoResult FormatTopMemory(SystemPageSnapshot snapshot)
    {
        IReadOnlyList<ProcessSnapshot>? rows = snapshot.Processes;
        if (rows is null || rows.Count == 0) rows = _memoryFallback();
        var byName = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        if (rows is not null)
        {
            foreach (var row in rows)
            {
                if (row is null) continue;
                var name = CleanProcessName(row.Name);
                if (name.Length == 0 || IsExcludedName(name, _ownProcessName)) continue;
                byName.TryGetValue(name, out var current);
                byName[name] = current + Math.Max(0, row.WorkingSetBytes);
            }
        }
        if (byName.Count == 0) return new SystemVoiceInfoResult(false, MemoryFailureMessage);
        var top = byName.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase).Take(3)
            .Select(pair => pair.Key + " (" + SystemMetrics.FormatBytes(pair.Value) + ")");
        return new SystemVoiceInfoResult(true, "Top memory: " + string.Join(", ", top) + ".");
    }

    private SystemVoiceInfoResult FormatProcessCount(SystemPageSnapshot snapshot)
    {
        var count = snapshot.ProcessCount;
        if (count <= 0) count = _liveProcessCount();
        if (count <= 0) return new SystemVoiceInfoResult(false, ProcessCountFailureMessage);
        return new SystemVoiceInfoResult(true, count == 1
            ? "1 process is running."
            : count.ToString(CultureInfo.InvariantCulture) + " processes are running.");
    }

    private static SystemVoiceInfoResult FormatDrives(SystemPageSnapshot snapshot)
    {
        var ready = new List<DriveSnapshot>();
        if (snapshot.Drives is not null)
        {
            foreach (var drive in snapshot.Drives)
            {
                if (drive is not null && drive.Ready && drive.TotalBytes > 0) ready.Add(drive);
            }
        }
        if (ready.Count == 0) return new SystemVoiceInfoResult(false, DrivesFailureMessage);
        long free = 0, total = 0;
        foreach (var drive in ready)
        {
            total += drive.TotalBytes;
            free += Math.Clamp(drive.FreeBytes, 0, drive.TotalBytes);
        }
        var head = ready.Count.ToString(CultureInfo.InvariantCulture) + (ready.Count == 1 ? " drive: " : " drives: ") +
            SystemMetrics.FormatBytes(free) + " free of " + SystemMetrics.FormatBytes(total) + " total.";
        var rows = new List<string>(ready.Count);
        foreach (var drive in ready)
        {
            var label = string.IsNullOrWhiteSpace(drive.Name) ? "Drive" : drive.Name.Trim();
            if (!label.EndsWith(":", StringComparison.Ordinal)) label += ":";
            // 0.46: mention SSD/HDD when detectable (Unknown stays silent in the spoken readout).
            var media = DriveMediaType.Normalize(drive.MediaType);
            var mediaText = media == DriveMediaType.Unknown ? string.Empty : " " + media;
            rows.Add(label + mediaText + " " + SystemMetrics.FormatBytes(Math.Clamp(drive.FreeBytes, 0, drive.TotalBytes)) + " free of " +
                SystemMetrics.FormatBytes(drive.TotalBytes));
        }
        return new SystemVoiceInfoResult(true, head + " " + string.Join("; ", rows) + ".");
    }

    private static SystemVoiceInfoResult FormatRam(SystemPageSnapshot snapshot)
    {
        var total = snapshot.MemoryTotalBytes;
        if (total <= 0) return new SystemVoiceInfoResult(false, RamUnavailableMessage);
        var used = Math.Clamp(snapshot.MemoryUsedBytes, 0, total);
        var percent = (int)Math.Round(used * 100.0 / total, MidpointRounding.AwayFromZero);
        return new SystemVoiceInfoResult(true,
            SystemMetrics.FormatBytes(total) + " of RAM installed (" + SystemMetrics.FormatBytes(used) + " in use, " +
            percent.ToString(CultureInfo.InvariantCulture) + "%).");
    }

    private static SystemVoiceInfoResult FormatMotherboard(SystemPageSnapshot snapshot)
    {
        var board = (snapshot.Motherboard ?? string.Empty).Trim();
        if (board.Length == 0 || string.Equals(board, "Motherboard information unavailable", StringComparison.OrdinalIgnoreCase))
            return new SystemVoiceInfoResult(false, MotherboardUnavailableMessage);
        if (board.EndsWith(".", StringComparison.Ordinal)) board = board[..^1];
        return new SystemVoiceInfoResult(true, "Motherboard: " + board + ".");
    }

    // ----- own top-CPU sample: quick two-pass TotalProcessorTime delta (same formula as SystemMetrics.ProcessCpuPercent) -----

    public static SystemVoiceTopCpuSample SampleTopCpu(TimeSpan window, string? ownProcessName = null)
    {
        try
        {
            if (window <= TimeSpan.Zero) window = CpuSampleWindow;
            var own = (ownProcessName ?? SafeOwnProcessName()).Trim();
            var first = SnapshotCpu(own);
            if (first.Count == 0) return new SystemVoiceTopCpuSample(false, Array.Empty<SystemVoiceTopCpuEntry>());
            var started = Stopwatch.GetTimestamp();
            Thread.Sleep(window);
            var elapsedTicks = Stopwatch.GetTimestamp() - started;
            var elapsed = TimeSpan.FromSeconds(elapsedTicks / (double)Stopwatch.Frequency);
            if (elapsed <= TimeSpan.Zero) return new SystemVoiceTopCpuSample(false, Array.Empty<SystemVoiceTopCpuEntry>());
            var second = SnapshotCpu(own);
            var byName = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in second)
            {
                if (!first.TryGetValue(pair.Key, out var before)) continue;
                var delta = pair.Value.Cpu - before.Cpu;
                if (delta <= TimeSpan.Zero) continue;
                var percent = SystemMetrics.ProcessCpuPercent(delta, elapsed, Environment.ProcessorCount);
                if (percent <= 0) continue;
                byName.TryGetValue(pair.Value.Name, out var current);
                byName[pair.Value.Name] = Math.Min(100.0, current + percent);
            }
            if (byName.Count == 0) return new SystemVoiceTopCpuSample(false, Array.Empty<SystemVoiceTopCpuEntry>());
            var entries = byName.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                .Take(3).Select(pair => new SystemVoiceTopCpuEntry(pair.Key, pair.Value)).ToList();
            return new SystemVoiceTopCpuSample(true, entries);
        }
        catch
        {
            return new SystemVoiceTopCpuSample(false, Array.Empty<SystemVoiceTopCpuEntry>());
        }
    }

    private static Dictionary<int, (string Name, TimeSpan Cpu)> SnapshotCpu(string ownName)
    {
        var result = new Dictionary<int, (string Name, TimeSpan Cpu)>();
        Process[] processes;
        try { processes = Process.GetProcesses(); } catch { return result; }
        foreach (var process in processes)
        {
            try
            {
                var name = CleanProcessName(process.ProcessName);
                if (name.Length == 0 || IsExcludedName(name, ownName)) continue;
                result[process.Id] = (name, process.TotalProcessorTime);
            }
            catch { }
            finally { process.Dispose(); }
        }
        return result;
    }

    private static IReadOnlyList<ProcessSnapshot> SampleMemoryProcesses(string ownName)
    {
        var rows = new List<ProcessSnapshot>();
        Process[] processes;
        try { processes = Process.GetProcesses(); } catch { return rows; }
        foreach (var process in processes)
        {
            try
            {
                var name = CleanProcessName(process.ProcessName);
                if (name.Length == 0 || IsExcludedName(name, ownName)) continue;
                rows.Add(new ProcessSnapshot(name, process.Id, 0, Math.Max(0, process.WorkingSet64)));
            }
            catch { }
            finally { process.Dispose(); }
        }
        return rows;
    }

    private static int CountLiveProcesses()
    {
        try
        {
            var processes = Process.GetProcesses();
            var count = processes.Length;
            foreach (var process in processes) process.Dispose();
            return count;
        }
        catch
        {
            return 0;
        }
    }

    private static string SafeOwnProcessName()
    {
        try { return CleanProcessName(Process.GetCurrentProcess().ProcessName); }
        catch { return string.Empty; }
    }

    private static string CleanProcessName(string? name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) trimmed = trimmed[..^4].Trim();
        return trimmed;
    }

    private static bool IsExcludedName(string name, string ownName)
    {
        if (name.Length == 0) return true;
        if (ExcludedProcessNames.Contains(name)) return true;
        return ownName.Length > 0 && string.Equals(name, ownName, StringComparison.OrdinalIgnoreCase);
    }
}
