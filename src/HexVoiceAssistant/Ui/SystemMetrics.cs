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
}
