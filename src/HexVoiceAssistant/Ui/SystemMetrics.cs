using System.Globalization;

namespace HexVoiceAssistant;

/// <summary>
/// Pure formatting for the System page: every method takes explicit values so edge cases (no battery, no network,
/// unavailable drive, zero totals) are unit-testable without touching the real machine.
/// </summary>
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

    /// <summary>"avg 15% · min 4% · max 38% · last 23 s" for a rolling graph history; "Collecting samples..." when empty.</summary>
    public static string FormatHistorySummary(SystemHistory? history, string unit = "%")
    {
        if (history is null || history.Count == 0) return "Collecting samples...";
        var inv = CultureInfo.InvariantCulture;
        return "avg " + history.Average.ToString("0.#", inv) + unit + " · min " + history.Min.ToString("0.#", inv) + unit +
               " · max " + history.Max.ToString("0.#", inv) + unit + " · last " + history.Count.ToString(inv) + " s";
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

    /// <summary>Per-process CPU share from a TotalProcessorTime delta: delta / elapsed / cores * 100, clamped 0..100.</summary>
    public static double ProcessCpuPercent(TimeSpan cpuDelta, TimeSpan elapsed, int processorCount)
    {
        if (cpuDelta <= TimeSpan.Zero || elapsed <= TimeSpan.Zero || processorCount <= 0) return 0;
        var percent = cpuDelta.TotalSeconds / elapsed.TotalSeconds / processorCount * 100.0;
        if (double.IsNaN(percent) || double.IsInfinity(percent)) return 0;
        return Math.Clamp(percent, 0.0, 100.0);
    }
}
