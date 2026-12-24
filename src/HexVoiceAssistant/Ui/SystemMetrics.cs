using System.Globalization;

namespace HexVoiceAssistant;

/// <summary>
/// Pure formatting for the System page: every method takes explicit values so edge cases (no battery, no network,
/// unavailable drive, zero totals) are unit-testable without touching the real machine.
/// </summary>
/// <summary>0.46 Processes sort modes: By CPU, By Memory, By Graphics (per-process GPU), and fixed alphabetical by name.</summary>
public enum SystemProcessSortMode { Cpu, Memory, Graphics, Name }

public static class SystemMetrics
{
    /// <summary>Formats a byte count with binary units, for example "14.1 GB", "512 MB" or "1.5 TB" (one decimal).</summary>
    public static string FormatBytes(long bytes)
    {
        if (bytes < 0) bytes = 0;
        if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
        double value = bytes / 1024.0;
        var unit = "KB";
        if (value >= 1024) { value /= 1024; unit = "MB"; }
        if (value >= 1024) { value /= 1024; unit = "GB"; }
        if (value >= 1024) { value /= 1024; unit = "TB"; }
        return value.ToString("0.#", CultureInfo.InvariantCulture) + " " + unit;
    }

    /// <summary>
    /// "5 hours, 12 minutes" / "2 days, 3 hours" / "45 minutes" / "Less than a minute". Days show only the hour
    /// remainder, hours show the minute remainder.
    /// </summary>
    public static string FormatUptime(TimeSpan uptime)
    {
        if (uptime < TimeSpan.Zero) uptime = TimeSpan.Zero;
        if (uptime.TotalDays >= 1)
        {
            var days = uptime.Days;
            var hours = uptime.Hours;
            return Pluralize(days, "day") + (hours > 0 ? ", " + Pluralize(hours, "hour") : string.Empty);
        }
        if (uptime.TotalHours >= 1)
        {
            var hours = uptime.Hours;
            var minutes = uptime.Minutes;
            return Pluralize(hours, "hour") + (minutes > 0 ? ", " + Pluralize(minutes, "minute") : string.Empty);
        }
        if (uptime.TotalMinutes >= 1) return Pluralize(uptime.Minutes, "minute");
        return "Less than a minute";
    }

    /// <summary>"14.1 GB used of 31.8 GB (44%)", or "Memory information unavailable" when the total is unknown.</summary>
    public static string FormatMemory(long usedBytes, long totalBytes)
    {
        if (totalBytes <= 0) return "Memory information unavailable";
        var used = Math.Clamp(usedBytes, 0, totalBytes);
        var percent = (int)Math.Round(used * 100.0 / totalBytes, MidpointRounding.AwayFromZero);
        return FormatBytes(used) + " used of " + FormatBytes(totalBytes) + " (" + percent.ToString(CultureInfo.InvariantCulture) + "%)";
    }

    /// <summary>"C: 49.8 GB free of 464.4 GB" (or "System drive unavailable" when the drive is missing/not ready).</summary>
    public static string FormatDrive(string? name, bool ready, long freeBytes, long totalBytes)
    {
        if (!ready || totalBytes <= 0) return "System drive unavailable";
        var free = Math.Clamp(freeBytes, 0, totalBytes);
        var label = string.IsNullOrWhiteSpace(name) ? "System drive" : name!.Trim();
        return label + " " + FormatBytes(free) + " free of " + FormatBytes(totalBytes);
    }

    /// <summary>Joins active non-loopback IPv4 addresses, or "No network address" when there are none.</summary>
    public static string FormatNetwork(IReadOnlyList<string>? addresses)
    {
        if (addresses is null || addresses.Count == 0) return "No network address";
        var clean = new List<string>();
        foreach (var address in addresses)
        {
            if (string.IsNullOrWhiteSpace(address)) continue;
            var trimmed = address.Trim();
            if (!clean.Contains(trimmed, StringComparer.Ordinal)) clean.Add(trimmed);
        }
        return clean.Count == 0 ? "No network address" : string.Join(", ", clean);
    }

    /// <summary>"No battery detected" or "Battery 82%, plugged in" / "Battery 64%, on battery".</summary>
    public static string FormatBattery(bool present, int? percent, bool onAc)
    {
        if (!present) return "No battery detected";
        string level;
        if (percent is int value)
        {
            value = Math.Clamp(value, 0, 100);
            level = "Battery " + value.ToString(CultureInfo.InvariantCulture) + "%";
        }
        else
        {
            level = "Battery status unavailable";
        }
        return level + (onAc ? ", plugged in" : ", on battery");
    }

    /// <summary>"2560 × 1440 · 1 monitor" or "1920 × 1080 · 2 monitors", or "Display information unavailable".</summary>
    public static string FormatDisplay(int monitorCount, string? primary)
    {
        if (monitorCount <= 0) return "Display information unavailable";
        var count = Pluralize(monitorCount, "monitor");
        if (string.IsNullOrWhiteSpace(primary)) return count;
        return primary!.Trim() + " \u00B7 " + count;
    }

    /// <summary>
    /// Aggregate CPU busy percentage from GetSystemTimes deltas. Kernel time includes idle time, so busy is
    /// (kernel + user - idle). Returns null when the deltas are negative (counter reset/stale), empty, or non-finite;
    /// the result is clamped to 0..100 and rounded half away from zero (e.g. 12.5 -> 13).
    /// </summary>
    public static int? CpuUsageFromDeltas(long idleDelta, long kernelDelta, long userDelta)
    {
        if (idleDelta < 0 || kernelDelta < 0 || userDelta < 0) return null;
        var total = kernelDelta + userDelta;
        if (total <= 0) return null;
        var busy = total - idleDelta;
        var percent = busy * 100.0 / total;
        if (double.IsNaN(percent) || double.IsInfinity(percent)) return null;
        return (int)Math.Round(Math.Clamp(percent, 0.0, 100.0), MidpointRounding.AwayFromZero);
    }

    /// <summary>"12%" for a reading, "Measuring..." for the first sample (no delta yet), or "CPU usage unavailable".</summary>
    public static string FormatCpuUsage(int? percent, bool available = true)
    {
        if (!available) return "CPU usage unavailable";
        if (percent is null) return "Measuring...";
        return Math.Clamp(percent.Value, 0, 100).ToString(CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>Trims/collapses the registry CPU name, with a readable fallback when it is missing.</summary>
    public static string FormatCpuName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "CPU information unavailable";
        var collapsed = string.Join(' ', raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim();
        return collapsed.Length == 0 ? "CPU information unavailable" : collapsed;
    }

    /// <summary>
    /// Maps a DDC/CI brightness reading (GetMonitorBrightness minimum/current/maximum) to a 0..100 percentage.
    /// current is clamped to min..max, the result is clamped 0..100 and rounded half away from zero. Returns null for
    /// an invalid range (max &lt;= min) so the UI can say "Brightness unavailable".
    /// </summary>
    public static int? BrightnessPercentFromDdc(int min, int current, int max)
    {
        if (max <= min) return null;
        var clamped = Math.Clamp(current, min, max);
        var percent = (clamped - (double)min) * 100.0 / (max - min);
        if (double.IsNaN(percent) || double.IsInfinity(percent)) return null;
        return (int)Math.Round(Math.Clamp(percent, 0.0, 100.0), MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// "100%" for a brightness reading, "Measuring..." while the first background DDC/CI read is in flight, or
    /// "Brightness unavailable" when the monitor does not expose DDC/CI brightness.
    /// </summary>
    public static string FormatBrightness(int? percent, bool available = true)
    {
        if (!available) return "Brightness unavailable";
        if (percent is null) return "Measuring...";
        return Math.Clamp(percent.Value, 0, 100).ToString(CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>Local 12-hour clock with seconds, for example "1:45:20 PM" (invariant, so tests are deterministic).</summary>
    public static string FormatLocalTime(DateTimeOffset atLocal) =>
        atLocal.ToString("h:mm:ss tt", CultureInfo.InvariantCulture);

    /// <summary>e.g. "Monday, 21 December 2026".</summary>
    public static string FormatLocalDate(DateTimeOffset atLocal) =>
        atLocal.ToString("dddd, d MMMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>The muted "last updated" line shown under the live readings.</summary>
    public static string FormatUpdated(DateTimeOffset atLocal) =>
        "Updated " + FormatLocalTime(atLocal);

    private static string Pluralize(int count, string unit) =>
        count.ToString(CultureInfo.InvariantCulture) + " " + unit + (count == 1 ? string.Empty : "s");

    // ----- 0.32: storage, GPU, processes, richer About --------------------------------------------------

    /// <summary>Used percentage of a drive (0..100, rounded half away from zero), or null when the total is unknown.</summary>
    public static int? DriveUsedPercent(long freeBytes, long totalBytes)
    {
        if (totalBytes <= 0) return null;
        var free = Math.Clamp(freeBytes, 0, totalBytes);
        return (int)Math.Round((totalBytes - free) * 100.0 / totalBytes, MidpointRounding.AwayFromZero);
    }

    /// <summary>Memory used percentage (0..100) or null when the total is unknown.</summary>
    public static int? MemoryPercent(long usedBytes, long totalBytes)
    {
        if (totalBytes <= 0) return null;
        return (int)Math.Round(Math.Clamp(usedBytes, 0, totalBytes) * 100.0 / totalBytes, MidpointRounding.AwayFromZero);
    }

    /// <summary>One Storage row: "C:  SSD (system) — 45.1 GB free of 464.6 GB (90% used) · Fixed".</summary>
    public static string FormatDriveRow(DriveSnapshot drive)
    {
        var letter = string.IsNullOrWhiteSpace(drive.Name) ? "Drive" : drive.Name.Trim();
        var label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? "Local disk" : drive.VolumeLabel.Trim();
        if (!drive.Ready || drive.TotalBytes <= 0) return letter + "  " + label + " — not ready";
        var free = Math.Clamp(drive.FreeBytes, 0, drive.TotalBytes);
        var percent = DriveUsedPercent(free, drive.TotalBytes) ?? 0;
        var kind = string.IsNullOrWhiteSpace(drive.Kind) ? string.Empty : " · " + drive.Kind.Trim();
        return letter + "  " + label + (drive.IsSystem ? " (system)" : "") + " — " + FormatBytes(free) + " free of " +
               FormatBytes(drive.TotalBytes) + " (" + percent.ToString(CultureInfo.InvariantCulture) + "% used)" + kind;
    }

    /// <summary>Aggregate GPU utilization from the sum of GPU Engine "Utilization Percentage" samples (0..100).</summary>
    public static int? GpuUsagePercent(double engineSum)
    {
        if (double.IsNaN(engineSum) || double.IsInfinity(engineSum)) return null;
        return (int)Math.Round(Math.Clamp(engineSum, 0.0, 100.0), MidpointRounding.AwayFromZero);
    }

    /// <summary>"12%" / "Measuring..." (no PDH sample yet) / "GPU unavailable".</summary>
    public static string FormatGpuUsage(int? percent, bool available = true)
    {
        if (!available) return "GPU unavailable";
        if (percent is null) return "Measuring...";
        return Math.Clamp(percent.Value, 0, 100).ToString(CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>"4.9 GB used of 12 GB (41%)" / "Measuring..." / "GPU memory unavailable".</summary>
    public static string FormatGpuMemory(long? usedBytes, long? totalBytes, bool available = true)
    {
        if (!available) return "GPU memory unavailable";
        if (usedBytes is null || totalBytes is null || totalBytes.Value <= 0) return "Measuring...";
        var used = Math.Clamp(usedBytes.Value, 0, totalBytes.Value);
        var percent = (int)Math.Round(used * 100.0 / totalBytes.Value, MidpointRounding.AwayFromZero);
        return FormatBytes(used) + " used of " + FormatBytes(totalBytes.Value) + " (" + percent.ToString(CultureInfo.InvariantCulture) + "%)";
    }

    /// <summary>"NVIDIA GeForce RTX 3080 Ti (12 GB)" - adapter name plus dedicated VRAM when known.</summary>
    public static string FormatGpuAdapter(string? name, long dedicatedMemoryBytes)
    {
        var trimmed = string.IsNullOrWhiteSpace(name) ? "Graphics adapter" : name!.Trim();
        if (dedicatedMemoryBytes <= 0) return trimmed;
        return trimmed + " (" + FormatBytes(dedicatedMemoryBytes) + ")";
    }

    /// <summary>Adapter names joined for a fact row, e.g. "NVIDIA GeForce RTX 3080 Ti (12 GB); Intel(R) UHD Graphics 750".</summary>
    public static string FormatGpuNames(IReadOnlyList<GpuSnapshot>? gpus)
    {
        if (gpus is null || gpus.Count == 0) return "GPU information unavailable";
        var parts = new List<string>();
        foreach (var gpu in gpus)
            if (!string.IsNullOrWhiteSpace(gpu.Name)) parts.Add(FormatGpuAdapter(gpu.Name, gpu.DedicatedMemoryBytes));
        return parts.Count == 0 ? "GPU information unavailable" : string.Join("; ", parts);
    }

    /// <summary>Driver versions in adapter order, e.g. "32.0.16.1714; 32.0.101.7088", or "GPU driver unavailable".</summary>
    public static string FormatGpuDrivers(IReadOnlyList<GpuSnapshot>? gpus)
    {
        if (gpus is null || gpus.Count == 0) return "GPU driver unavailable";
        var parts = new List<string>();
        foreach (var gpu in gpus)
            if (!string.IsNullOrWhiteSpace(gpu.DriverVersion)) parts.Add(gpu.DriverVersion.Trim());
        return parts.Count == 0 ? "GPU driver unavailable" : string.Join("; ", parts);
    }

    /// <summary>Total dedicated VRAM across adapters (bytes), or 0 when unknown.</summary>
    public static long GpuTotalDedicatedBytes(IReadOnlyList<GpuSnapshot>? gpus)
    {
        long total = 0;
        if (gpus is null) return 0;
        foreach (var gpu in gpus)
            if (gpu.DedicatedMemoryBytes > 0) total += gpu.DedicatedMemoryBytes;
        return total;
    }

    /// <summary>"8 cores, 16 threads, 3.60 GHz base" (parts omitted when unknown), or "CPU details unavailable".</summary>
    public static string FormatCpuDetails(int cores, int threads, int baseMhz)
    {
        var parts = new List<string>();
        if (cores > 0) parts.Add(cores == 1 ? "1 core" : cores.ToString(CultureInfo.InvariantCulture) + " cores");
        if (threads > 0) parts.Add(threads == 1 ? "1 thread" : threads.ToString(CultureInfo.InvariantCulture) + " threads");
        if (baseMhz > 0) parts.Add((baseMhz / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " GHz base");
        return parts.Count == 0 ? "CPU details unavailable" : string.Join(", ", parts);
    }

    /// <summary>
    /// Compact CPU hardware line for the CPU card header (0.36):
    /// "11th Gen Intel Core i7-11700K · 8 cores · 16 logical processors · 3.60 GHz base" — missing parts omitted,
    /// "CPU details unavailable" when nothing is known.
    /// </summary>
    public static string FormatCpuHardwareLine(string? cpuName, int cores, int threads, int baseMhz, double? currentGhz = null)
    {
        var parts = new List<string>();
        var name = ShortCpuName(cpuName);
        if (!string.IsNullOrEmpty(name) && !name.Equals("CPU", StringComparison.Ordinal)) parts.Add(name);
        if (cores > 0) parts.Add(cores == 1 ? "1 core" : cores.ToString(CultureInfo.InvariantCulture) + " cores");
        if (threads > 0) parts.Add(threads == 1 ? "1 logical processor" : threads.ToString(CultureInfo.InvariantCulture) + " logical processors");
        if (baseMhz > 0) parts.Add((baseMhz / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " GHz base");
        if (currentGhz is double now && now > 0 && baseMhz > 0) parts.Add("~" + now.ToString("0.00", CultureInfo.InvariantCulture) + " GHz now");
        return parts.Count == 0 ? "CPU details unavailable" : string.Join(" · ", parts);
    }

    /// <summary>
    /// 0.37 live CPU speed: PDH "\Processor Information(_Total)\% Processor Performance" is a percentage of the base
    /// clock (e.g. 125.8% of 3.60 GHz = 4.53 GHz). Clamped to a sensible 0.5..8.0 GHz; null when unknown/invalid so
    /// the UI simply omits the "~X GHz now" part (base clock always stays).
    /// </summary>
    public static double? CpuSpeedGhz(double? performancePercent, int baseMhz)
    {
        if (performancePercent is null || double.IsNaN(performancePercent.Value) || double.IsInfinity(performancePercent.Value)) return null;
        if (baseMhz <= 0) return null;
        var ghz = performancePercent.Value / 100.0 * (baseMhz / 1000.0);
        if (double.IsNaN(ghz) || double.IsInfinity(ghz)) return null;
        return Math.Clamp(Math.Round(ghz, 2, MidpointRounding.AwayFromZero), 0.5, 8.0);
    }

    /// <summary>"Micro-Star International Co., Ltd. · MPG Z590 GAMING EDGE WIFI (MS-7D07)" - missing parts omitted.</summary>
    public static string FormatBoard(string? manufacturer, string? product)
    {
        var m = (manufacturer ?? string.Empty).Trim();
        var p = (product ?? string.Empty).Trim();
        if (m.Length == 0 && p.Length == 0) return "Motherboard information unavailable";
        if (m.Length == 0) return p;
        if (p.Length == 0) return m;
        return m + " · " + p;
    }

    /// <summary>"1.A0 (07/10/2024)" - BIOS version + release date when present, or "BIOS information unavailable".</summary>
    public static string FormatBios(string? version, string? date)
    {
        var v = (version ?? string.Empty).Trim();
        var d = (date ?? string.Empty).Trim();
        if (v.Length == 0 && d.Length == 0) return "BIOS information unavailable";
        if (v.Length == 0) return d;
        if (d.Length == 0) return v;
        return v + " (" + d + ")";
    }

    /// <summary>Process CPU share (percent of total across all cores): "12.3%", clamped to 0..100.</summary>
    public static string FormatProcessCpu(double percent)
    {
        if (double.IsNaN(percent) || percent < 0) percent = 0;
        if (percent > 100) percent = 100;
        return percent.ToString("0.0", CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>Working set in the same binary units as the rest of the page ("512 MB").</summary>
    public static string FormatProcessMemory(long workingSetBytes) => FormatBytes(Math.Max(0, workingSetBytes));

    /// <summary>
    /// GPU usage for one process (0..100, one decimal, already summed across engines by the provider). Null, NaN or
    /// negative means unavailable and renders as an em dash. Values above 100 clamp to 100 for display.
    /// </summary>
    public static string FormatProcessGpu(double? percent)
    {
        if (percent is null || double.IsNaN(percent.Value) || percent.Value < 0) return "—";
        var clamped = Math.Min(100.0, percent.Value);
        return clamped.ToString("0.0", CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>GPU memory for one process in the page's binary units ("512 MB"), or an em dash when unavailable.</summary>
    public static string FormatProcessGpuMemory(long? bytes) =>
        bytes is null || bytes.Value < 0 ? "—" : FormatBytes(bytes.Value);

    /// <summary>
    /// The visible GPU cell: GPU usage when available, else GPU memory (fallback), else "—" when the PC exposes no
    /// per-process GPU counters. The screen-reader name always says which metric is shown.
    /// </summary>
    public static string FormatProcessGpuCell(ProcessSnapshot process)
    {
        // 0.46: the visible cell carries the metric ("12.3% GPU" / "512 MB GPU") so it is unmistakable in the row
        // and for screen readers without a dynamic AccessibleName (which would churn the UIA tree every tick).
        if (process.GpuPercent.HasValue) return FormatProcessGpu(process.GpuPercent) + " GPU";
        if (process.GpuMemoryBytes.HasValue) return FormatProcessGpuMemory(process.GpuMemoryBytes) + " GPU";
        return "—";
    }

    /// <summary>Accessible name for a GPU cell: "GPU usage 12.3%", "GPU memory 512 MB" or "GPU usage unavailable".</summary>
    public static string ProcessGpuAccessibleName(ProcessSnapshot process)
    {
        if (process.GpuPercent.HasValue) return "GPU usage " + FormatProcessGpu(process.GpuPercent);
        if (process.GpuMemoryBytes.HasValue) return "GPU memory " + FormatProcessGpuMemory(process.GpuMemoryBytes);
        return "GPU usage unavailable";
    }

    /// <summary>True when at least one row carries a GPU usage or GPU memory reading.</summary>
    public static bool HasProcessGpuData(IReadOnlyList<ProcessSnapshot>? processes) =>
        processes is not null && processes.Any(p => p.GpuPercent.HasValue || p.GpuMemoryBytes.HasValue);

    /// <summary>
    /// "avg 15% · min 4% · max 38% · last 23 s" for a rolling graph history; "Collecting samples..." when empty.
    /// <paramref name="secondsPerSample"/> defaults to 1 (1 Hz); the 2 Hz dashboard passes 0.5 so 120 samples still
    /// read "last 60 s".
    /// </summary>
    public static string FormatHistorySummary(SystemHistory? history, string unit = "%", double secondsPerSample = 1)
    {
        if (history is null || history.Count == 0) return "Collecting samples...";
        var inv = CultureInfo.InvariantCulture;
        var seconds = Math.Max(1, (int)Math.Round(history.Count * secondsPerSample, MidpointRounding.AwayFromZero));
        return "avg " + history.Average.ToString("0.#", inv) + unit + " · min " + history.Min.ToString("0.#", inv) + unit +
               " · max " + history.Max.ToString("0.#", inv) + unit + " · last " + seconds.ToString(inv) + " s";
    }

    /// <summary>"12 drives · 1.4 TB free of 15.2 TB total" (or "No ready drives found").</summary>
    public static string FormatStorageSummary(IReadOnlyList<DriveSnapshot>? drives)
    {
        if (drives is null || drives.Count == 0) return "No ready drives found";
        long free = 0, total = 0;
        foreach (var drive in drives)
        {
            if (!drive.Ready || drive.TotalBytes <= 0) continue;
            total += drive.TotalBytes;
            free += Math.Clamp(drive.FreeBytes, 0, drive.TotalBytes);
        }
        return drives.Count.ToString(CultureInfo.InvariantCulture) + (drives.Count == 1 ? " drive" : " drives") + " · " +
               FormatBytes(free) + " free of " + FormatBytes(total) + " total";
    }

    // ----- 0.33: disk activity, process search/ranking, guarded process ending -------------------------------

    /// <summary>Clamps a PhysicalDisk % Disk Time reading to 0..100; NaN/Infinity is unknown.</summary>
    public static int? DiskActivityPercent(double rawPercent)
    {
        if (double.IsNaN(rawPercent) || double.IsInfinity(rawPercent)) return null;
        return (int)Math.Round(Math.Clamp(rawPercent, 0.0, 100.0), MidpointRounding.AwayFromZero);
    }

    /// <summary>"12%" / "Measuring..." (no PDH sample yet) / "Disk activity unavailable".</summary>
    public static string FormatDiskActivity(int? percent, bool available = true)
    {
        if (!available) return "Disk activity unavailable";
        if (percent is null) return "Measuring...";
        return Math.Clamp(percent.Value, 0, 100).ToString(CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>
    /// True when a process matches the search text: case-insensitive name substring or PID substring. "pid:1234" or
    /// "pid 1234" searches by PID only; a numeric query matches either a name or a PID. Empty query matches all.
    /// </summary>
    public static bool ProcessMatchesQuery(ProcessSnapshot process, string? query)
    {
        var q = (query ?? string.Empty).Trim();
        if (q.Length == 0) return true;
        var pidText = process.Pid.ToString(CultureInfo.InvariantCulture);
        if (q.StartsWith("pid:", StringComparison.OrdinalIgnoreCase)) return pidText.Contains(q[4..].Trim(), StringComparison.Ordinal);
        if (q.StartsWith("pid ", StringComparison.OrdinalIgnoreCase)) return pidText.Contains(q[4..].Trim(), StringComparison.Ordinal);
        if (q.All(char.IsDigit)) return pidText.Contains(q, StringComparison.Ordinal) || process.Name.Contains(q, StringComparison.OrdinalIgnoreCase);
        return process.Name.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Filters all readable processes by name or PID (order preserved). Null/empty query returns the input.</summary>
    public static IReadOnlyList<ProcessSnapshot> FilterProcesses(IReadOnlyList<ProcessSnapshot>? all, string? query)
    {
        if (all is null || all.Count == 0) return Array.Empty<ProcessSnapshot>();
        var q = (query ?? string.Empty).Trim();
        if (q.Length == 0) return all;
        var result = new List<ProcessSnapshot>();
        foreach (var process in all) if (ProcessMatchesQuery(process, q)) result.Add(process);
        return result;
    }

    /// <summary>Sorts by CPU or memory (descending) and takes at most <paramref name="take"/> rows; kept for callers/tests.</summary>
    public static IReadOnlyList<ProcessSnapshot> RankProcesses(IReadOnlyList<ProcessSnapshot>? processes, bool byMemory, int take) =>
        RankProcesses(processes, byMemory ? SystemProcessSortMode.Memory : SystemProcessSortMode.Cpu, take);

    /// <summary>
    /// 0.46 Processes ranking. By CPU / By Memory are descending with stable tie-breakers (working set/CPU, then PID).
    /// By Graphics uses per-process GPU usage first, then GPU memory, then CPU; when no row has any GPU reading it falls
    /// back to the By CPU order so the button still does something useful. Fixed by name is a case-insensitive
    /// alphabetical order by process name (PID tie-break) that does not depend on fluctuating values, so rows stay in
    /// the same position while their values update in place.
    /// </summary>
    public static IReadOnlyList<ProcessSnapshot> RankProcesses(IReadOnlyList<ProcessSnapshot>? processes, SystemProcessSortMode mode, int take)
    {
        if (processes is null || processes.Count == 0 || take <= 0) return Array.Empty<ProcessSnapshot>();
        List<ProcessSnapshot> ordered;
        switch (mode)
        {
            case SystemProcessSortMode.Name:
                ordered = processes.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Pid).ToList();
                break;
            case SystemProcessSortMode.Memory:
                ordered = processes.OrderByDescending(p => p.WorkingSetBytes).ThenByDescending(p => p.CpuPercent).ThenBy(p => p.Pid).ToList();
                break;
            case SystemProcessSortMode.Graphics:
                if (!HasProcessGpuData(processes)) return RankProcesses(processes, SystemProcessSortMode.Cpu, take);
                ordered = processes.OrderByDescending(p => p.GpuPercent ?? -1.0)
                    .ThenByDescending(p => p.GpuMemoryBytes ?? -1L)
                    .ThenByDescending(p => p.CpuPercent)
                    .ThenByDescending(p => p.WorkingSetBytes)
                    .ThenBy(p => p.Pid).ToList();
                break;
            default:
                ordered = processes.OrderByDescending(p => p.CpuPercent).ThenByDescending(p => p.WorkingSetBytes).ThenBy(p => p.Pid).ToList();
                break;
        }
        return ordered.Take(take).ToList();
    }

    /// <summary>Filter by query, then rank and take N - the Processes card's top-12-within-matches selection.</summary>
    public static IReadOnlyList<ProcessSnapshot> SelectTopProcesses(IReadOnlyList<ProcessSnapshot>? all, string? query, bool byMemory, int take) =>
        RankProcesses(FilterProcesses(all, query), byMemory, take);

    /// <summary>Filter by query, then rank with an explicit 0.46 sort mode and take N.</summary>
    public static IReadOnlyList<ProcessSnapshot> SelectTopProcesses(IReadOnlyList<ProcessSnapshot>? all, string? query, SystemProcessSortMode mode, int take) =>
        RankProcesses(FilterProcesses(all, query), mode, take);

    /// <summary>Safe single-line process name for log lines: keeps letters/digits/._- only, capped at 60 chars.</summary>
    public static string SanitizeProcessName(string? name)
    {
        var raw = (name ?? string.Empty).Trim();
        if (raw.Length == 0) return "unknown";
        var chars = new char[Math.Min(raw.Length, 60)];
        var n = 0;
        foreach (var c in raw)
        {
            if (n >= chars.Length) break;
            chars[n++] = char.IsLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '_';
        }
        return n == 0 ? "unknown" : new string(chars, 0, n);
    }

    /// <summary>Human-readable process name for confirmation text (control characters stripped; "process" if blank).</summary>
    public static string ProcessDisplayName(string? name)
    {
        var raw = (name ?? string.Empty).Trim();
        if (raw.Length == 0) return "process";
        var chars = raw.Where(c => !char.IsControl(c)).ToArray();
        return chars.Length == 0 ? "process" : new string(chars);
    }

    private static readonly HashSet<string> ProtectedProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Idle", "System", "Registry", "smss", "csrss", "wininit", "services", "lsass", "winlogon",
        "Memory Compression", "Secure System",
    };

    /// <summary>
    /// Guard for the System page's End task: null when ending may proceed, otherwise a short reason
    /// ("own_app", "system_pid", "protected"). Refuses this app, PID 0/4, core Windows processes by name, and
    /// session-0 system processes.
    /// </summary>
    public static string? ProcessEndGuardReason(int pid, string? name, int sessionId, int ownPid)
    {
        if (ownPid > 0 && pid == ownPid) return "own_app";
        if (pid is 0 or 4) return "system_pid";
        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length > 0 && ProtectedProcessNames.Contains(trimmed)) return "protected";
        if (sessionId == 0) return "protected";
        return null;
    }

    /// <summary>"End msedge (PID 1234)? Unsaved work may be lost." - the danger-confirmation body.</summary>
    public static string FormatProcessEndConfirmation(string? name, int pid) =>
        "End " + ProcessDisplayName(name) + " (PID " + pid.ToString(CultureInfo.InvariantCulture) + ")? Unsaved work may be lost.";

    public static string FormatProcessEndedLog(string? name, int pid) =>
        "PROCESS_ENDED name=" + SanitizeProcessName(name) + " pid=" + pid.ToString(CultureInfo.InvariantCulture);

    public static string FormatProcessEndDryRunLog(string? name, int pid) =>
        "PROCESS_END_DRY_RUN name=" + SanitizeProcessName(name) + " pid=" + pid.ToString(CultureInfo.InvariantCulture);

    public static string FormatProcessEndFailedLog(string? reason) =>
        "PROCESS_END_FAILED reason=" + (string.IsNullOrWhiteSpace(reason) ? "unknown" : reason!.Trim());

    /// <summary>User-facing status line for a failed/guarded End task.</summary>
    public static string ProcessEndFailureText(string? reason, string? displayName, int pid)
    {
        var name = ProcessDisplayName(displayName);
        return reason switch
        {
            "own_app" => "Can't end Hex Voice Assistant — it's this app.",
            "system_pid" => "Can't end a core Windows system process (PID 0 or 4).",
            "protected" => "Can't end " + name + " — it's a protected Windows process.",
            "stale" => "That PID no longer belongs to " + name + ". Nothing was ended.",
            "already_exited" => name + " (PID " + pid.ToString(CultureInfo.InvariantCulture) + ") has already exited.",
            "access_denied" => "Access denied — Windows wouldn't let Hex end " + name + ".",
            _ => "Windows didn't end " + name + ".",
        };
    }

    /// <summary>
    /// Guarded End-task flow with injectable probe/kill delegates (unit-tested with fakes; the UI passes real
    /// Process probes/kill): probe -> already-exited/stale/guard checks -> dry-run (log only, NO kill) -> kill.
    /// Exceptions from the kill delegate become short failure reasons; nothing escapes.
    /// </summary>
    public static ProcessEndAttempt AttemptEndProcess(int pid, string expectedName, int ownPid,
        Func<int, ProcessEndProbe> probe, Action<int> kill, bool dryRun)
    {
        ProcessEndProbe info;
        try { info = probe(pid); } catch { info = new ProcessEndProbe(false, null, -1); }
        if (!info.Exists) return ProcessEndAttempt.Failed("already_exited");
        if (!string.Equals(info.Name, expectedName, StringComparison.OrdinalIgnoreCase)) return ProcessEndAttempt.Failed("stale");
        var guard = ProcessEndGuardReason(pid, info.Name, info.SessionId, ownPid);
        if (guard is not null) return ProcessEndAttempt.Failed(guard);
        if (dryRun) return new ProcessEndAttempt(true, true, null, FormatProcessEndDryRunLog(expectedName, pid));
        try
        {
            kill(pid);
        }
        catch (UnauthorizedAccessException) { return ProcessEndAttempt.Failed("access_denied"); }
        catch (System.ComponentModel.Win32Exception ex) { return ProcessEndAttempt.Failed(ex.NativeErrorCode == 5 ? "access_denied" : "kill_failed"); }
        catch (InvalidOperationException) { return ProcessEndAttempt.Failed("already_exited"); }
        catch { return ProcessEndAttempt.Failed("kill_failed"); }
        return new ProcessEndAttempt(true, false, null, FormatProcessEndedLog(expectedName, pid));
    }

    // ----- 0.34: per-core CPU helpers, KPI status, process summary, specs summary -------------------------------

    /// <summary>
    /// One logical processor's busy percentage from Idle/Kernel/User deltas. Kernel includes idle, so
    /// busy = kernel + user - idle (same formula as the aggregate CPU graph); negative deltas (counter reset) -> 0;
    /// clamped 0..100 and rounded half away from zero.
    /// </summary>
    public static int CoreUsageFromDeltas(long idleDelta, long kernelDelta, long userDelta)
    {
        if (idleDelta < 0 || kernelDelta < 0 || userDelta < 0) return 0;
        var total = kernelDelta + userDelta;
        if (total <= 0) return 0;
        var busy = total - idleDelta;
        return (int)Math.Round(Math.Clamp(busy * 100.0 / total, 0.0, 100.0), MidpointRounding.AwayFromZero);
    }

    /// <summary>Average across per-core readings (0..100, rounded), or null when there are none.</summary>
    public static int? CoreAverage(IReadOnlyList<int>? cores)
    {
        if (cores is null || cores.Count == 0) return null;
        double sum = 0;
        foreach (var c in cores) sum += Math.Clamp(c, 0, 100);
        return (int)Math.Round(sum / cores.Count, MidpointRounding.AwayFromZero);
    }

    /// <summary>"16 logical processors · avg 12% · min 4% · max 38%", or "Per-core usage unavailable".</summary>
    public static string FormatCoreSummary(IReadOnlyList<int>? cores)
    {
        if (cores is null || cores.Count == 0) return "Per-core usage unavailable";
        int min = 100, max = 0;
        double sum = 0;
        foreach (var raw in cores)
        {
            var c = Math.Clamp(raw, 0, 100);
            if (c < min) min = c;
            if (c > max) max = c;
            sum += c;
        }
        var inv = CultureInfo.InvariantCulture;
        return cores.Count.ToString(inv) + (cores.Count == 1 ? " logical processor" : " logical processors") +
               " · avg " + (sum / cores.Count).ToString("0.#", inv) + "% · min " + min.ToString(inv) + "% · max " + max.ToString(inv) + "%";
    }

    /// <summary>Heat bucket for a per-core tile: 0 calm, 1 warm, 2 hot (negative clamps to 0).</summary>
    public static int CoreHeatLevel(int percent) => percent < 40 ? 0 : (percent < 75 ? 1 : 2);

    /// <summary>KPI status chip: "Normal" below 75%, "High" at/above; "Measuring..." / "Unavailable" otherwise.</summary>
    public static string UsageStatus(int? percent, bool available = true)
    {
        if (!available) return "Unavailable";
        if (percent is null) return "Measuring...";
        // Same 65/85 bands as the KPI tile tone, core heat grid and ring gauge, so a "High" chip always has the
        // warning/danger colour (and a "Normal" chip the accent/normal colour).
        return percent.Value >= 65 ? "High" : "Normal";
    }

    /// <summary>Process summary strip: "190 processes · 2,345 threads · 23.4% CPU · 12.4 GB memory".</summary>
    public static string FormatProcessSummary(int processCount, int threadCount, double totalCpuPercent, long totalMemoryBytes)
    {
        var inv = CultureInfo.InvariantCulture;
        var cpu = double.IsNaN(totalCpuPercent) || totalCpuPercent < 0 ? 0 : Math.Min(100.0, totalCpuPercent);
        return Math.Max(0, processCount).ToString("N0", inv) + " processes · " + Math.Max(0, threadCount).ToString("N0", inv) + " threads · " +
               cpu.ToString("0.0", inv) + "% CPU · " + FormatBytes(Math.Max(0, totalMemoryBytes)) + " memory";
    }

    /// <summary>Short processor name for the specs summary: drops "(R)"/"(TM)", "CPU" and the "@ 3.60GHz" suffix.</summary>
    public static string ShortCpuName(string? cpuName)
    {
        var raw = (cpuName ?? string.Empty).Replace("(R)", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("(TM)", string.Empty, StringComparison.OrdinalIgnoreCase);
        raw = raw.Replace(" CPU", string.Empty, StringComparison.OrdinalIgnoreCase);
        var at = raw.IndexOf(" @ ", StringComparison.Ordinal);
        if (at > 0) raw = raw[..at];
        raw = string.Join(" ", raw.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return raw.Length == 0 ? "CPU" : raw;
    }

    /// <summary>Short OS line for the specs summary: "Windows 10 Pro 26H2 · build 26300.10251" -> "Windows 10 Pro 26H2".</summary>
    public static string ShortWindowsEdition(string? edition)
    {
        var raw = (edition ?? string.Empty).Trim();
        var cut = raw.IndexOf(" · build", StringComparison.OrdinalIgnoreCase);
        if (cut > 0) raw = raw[..cut].Trim();
        return raw.Length == 0 ? "Windows" : raw;
    }

    /// <summary>Compact specs line: "Windows 10 Pro 26H2 · 11th Gen Intel Core i7-11700K · 31.8 GB RAM · NVIDIA GeForce RTX 3080 Ti".</summary>
    public static string FormatSpecsSummary(string? windowsEdition, string? cpuName, long memoryTotalBytes, IReadOnlyList<GpuSnapshot>? gpus)
    {
        var parts = new List<string> { ShortWindowsEdition(windowsEdition), ShortCpuName(cpuName) };
        if (memoryTotalBytes > 0) parts.Add(FormatBytes(memoryTotalBytes) + " RAM");
        if (gpus is { Count: > 0 })
        {
            foreach (var gpu in gpus)
                if (!string.IsNullOrWhiteSpace(gpu.Name)) { parts.Add(gpu.Name.Trim()); break; }
        }
        return string.Join(" · ", parts);
    }

    /// <summary>Per-process CPU share from a TotalProcessorTime delta: delta / elapsed / cores * 100, clamped 0..100.</summary>
    public static double ProcessCpuPercent(TimeSpan cpuDelta, TimeSpan elapsed, int processorCount)
    {
        if (cpuDelta <= TimeSpan.Zero || elapsed <= TimeSpan.Zero || processorCount <= 0) return 0;
        var percent = cpuDelta.TotalSeconds / elapsed.TotalSeconds / processorCount * 100.0;
        if (double.IsNaN(percent) || double.IsInfinity(percent)) return 0;
        return Math.Clamp(percent, 0.0, 100.0);
    }
}

/// <summary>What the End task guard saw for a PID (exists, current process name, session).</summary>
public sealed record ProcessEndProbe(bool Exists, string? Name, int SessionId);

/// <summary>Result of one guarded End task attempt: outcome + the single log line to write (if any).</summary>
public sealed record ProcessEndAttempt(bool Success, bool DryRun, string? FailureReason, string? LogLine)
{
    public static ProcessEndAttempt Failed(string reason) => new(false, false, reason, "PROCESS_END_FAILED reason=" + reason);
}
