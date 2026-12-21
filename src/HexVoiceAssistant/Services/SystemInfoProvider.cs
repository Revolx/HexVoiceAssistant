using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace HexVoiceAssistant;

/// <summary>Immutable values for one system-info readout (injected/faked in tests, real provider below).</summary>
public sealed record SystemInfoSnapshot(
    DateTime LocalNow,
    TimeSpan Uptime,
    long TotalMemoryBytes,
    long AvailableMemoryBytes,
    string? SystemDriveLabel,
    long DiskTotalBytes,
    long DiskFreeBytes,
    IReadOnlyList<string> IpAddresses,
    bool HasBattery,
    int BatteryPercent,
    bool BatteryPluggedIn,
    bool BatteryCharging)
{
    public bool HasDisk => !string.IsNullOrWhiteSpace(SystemDriveLabel) && DiskTotalBytes > 0;
    public bool HasMemory => TotalMemoryBytes > 0;
}

/// <summary>Pure, culture-fixed wording for the read-only system info voice answers.</summary>
public static class SystemInfoFormatter
{
    private const double BytesPerGb = 1024d * 1024d * 1024d;

    public static string Format(string? kind, SystemInfoSnapshot snapshot)
    {
        return (kind ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "time" => "It's " + snapshot.LocalNow.ToString("h:mm tt", CultureInfo.InvariantCulture) + ".",
            "date" => "Today is " + snapshot.LocalNow.ToString("dddd, d MMMM yyyy", CultureInfo.InvariantCulture) + ".",
            "disk" => DiskSentence(snapshot),
            "memory" => MemorySentence(snapshot),
            "ip" => IpSentence(snapshot.IpAddresses),
            "uptime" => "This PC has been running for " + FormatDuration(snapshot.Uptime) + ".",
            "battery" => BatterySentence(snapshot),
            "status" => StatusSentence(snapshot),
            _ => "I don't have that information.",
        };
    }

    public static string DiskSentence(SystemInfoSnapshot snapshot)
    {
        if (!snapshot.HasDisk) return "I couldn't read the disk space.";
        var label = snapshot.SystemDriveLabel!.Trim().TrimEnd('\\');
        if (label.Length == 0) label = "The system drive";
        var prefix = label.EndsWith(':') ? label : label + ":";
        return prefix + " has " + Gb(snapshot.DiskFreeBytes) + " GB free of " + Gb(snapshot.DiskTotalBytes) + " GB.";
    }

    public static string MemorySentence(SystemInfoSnapshot snapshot)
    {
        if (!snapshot.HasMemory) return "I couldn't read the memory usage.";
        var free = snapshot.AvailableMemoryBytes;
        var total = snapshot.TotalMemoryBytes;
        var usedPercent = (int)Math.Round((total - free) * 100d / total, MidpointRounding.AwayFromZero);
        usedPercent = Math.Clamp(usedPercent, 0, 100);
        return "Memory: " + Gb(free) + " GB free of " + Gb(total) + " GB (" + usedPercent + "% in use).";
    }

    public static string IpSentence(IReadOnlyList<string>? addresses)
    {
        var list = (addresses ?? Array.Empty<string>()).Where(a => !string.IsNullOrWhiteSpace(a)).ToList();
        if (list.Count == 0) return "I couldn't find a network IP address.";
        if (list.Count == 1) return "Your IP address is " + list[0].Trim() + ".";
        if (list.Count == 2) return "Your IP addresses are " + list[0].Trim() + " and " + list[1].Trim() + ".";
        return "Your IP addresses are " + string.Join(", ", list.Take(list.Count - 1).Select(a => a.Trim())) + " and " + list[^1].Trim() + ".";
    }

    /// <summary>Full duration wording: "5 hours, 12 minutes" / "2 days, 3 hours, 4 minutes" / "less than a minute".</summary>
    public static string FormatDuration(TimeSpan uptime)
    {
        if (uptime < TimeSpan.Zero) uptime = TimeSpan.Zero;
        var totalMinutes = (long)Math.Floor(uptime.TotalMinutes);
        if (totalMinutes < 1) return "less than a minute";
        var days = totalMinutes / (60 * 24);
        var hours = totalMinutes / 60 % 24;
        var minutes = totalMinutes % 60;
        var parts = new List<string>();
        if (days > 0) parts.Add(days + (days == 1 ? " day" : " days"));
        if (hours > 0) parts.Add(hours + (hours == 1 ? " hour" : " hours"));
        if (minutes > 0) parts.Add(minutes + (minutes == 1 ? " minute" : " minutes"));
        return string.Join(", ", parts);
    }

    /// <summary>Compact uptime for the status summary: "5h 12m", "2d 3h 4m", "12m", "&lt;1m".</summary>
    public static string FormatUptimeShort(TimeSpan uptime)
    {
        if (uptime < TimeSpan.Zero) uptime = TimeSpan.Zero;
        var totalMinutes = (long)Math.Floor(uptime.TotalMinutes);
        if (totalMinutes < 1) return "<1m";
        var days = totalMinutes / (60 * 24);
        var hours = totalMinutes / 60 % 24;
        var minutes = totalMinutes % 60;
        if (days > 0) return days + "d " + hours + "h" + (minutes > 0 ? " " + minutes + "m" : string.Empty);
        if (hours > 0) return hours + "h " + minutes + "m";
        return minutes + "m";
    }

    public static string BatterySentence(SystemInfoSnapshot snapshot)
    {
        if (!snapshot.HasBattery) return "No battery is detected.";
        var percent = Math.Clamp(snapshot.BatteryPercent, 0, 100);
        var state = snapshot.BatteryPluggedIn
            ? (snapshot.BatteryCharging ? "plugged in, charging" : "plugged in")
            : "on battery";
        return "Battery is " + percent + "% (" + state + ").";
    }

    public static string StatusSentence(SystemInfoSnapshot snapshot)
    {
        var text = "This PC is up " + FormatUptimeShort(snapshot.Uptime) + ". " + MemorySentence(snapshot);
        text += " " + (snapshot.HasDisk ? DiskSentence(snapshot) : "Disk space is unavailable.");
        if (snapshot.HasBattery) text += " " + BatterySentence(snapshot);
        return text;
    }

    private static string Gb(long bytes) => (Math.Max(0, bytes) / BytesPerGb).ToString("0.0", CultureInfo.InvariantCulture);
}

/// <summary>Real read-only system info provider (clock, memory, system drive, IPv4, uptime, battery).</summary>
public static class SystemInfoProvider
{
    public static SystemInfoSnapshot ReadSnapshot(Func<DateTime>? clock = null)
    {
        var now = (clock ?? (() => DateTime.Now))();
        var memory = ReadMemory();
        var (label, totalDisk, freeDisk) = ReadSystemDrive();
        var (hasBattery, percent, plugged, charging) = ReadBattery();
        return new SystemInfoSnapshot(
            now,
            TimeSpan.FromMilliseconds(Math.Max(0, Environment.TickCount64)),
            memory.Total,
            memory.Available,
            label,
            totalDisk,
            freeDisk,
            ReadIpv4Addresses(),
            hasBattery,
            percent,
            plugged,
            charging);
    }

    private static (long Total, long Available) ReadMemory()
    {
        try
        {
            var status = new NativeMethods.MemoryStatusEx { dwLength = (uint)Marshal.SizeOf<NativeMethods.MemoryStatusEx>() };
            if (!NativeMethods.GlobalMemoryStatusEx(ref status)) return (0, 0);
            return ((long)Math.Min(status.ullTotalPhys, long.MaxValue), (long)Math.Min(status.ullAvailPhys, long.MaxValue));
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return (0, 0);
        }
    }

    private static (string? Label, long Total, long Free) ReadSystemDrive()
    {
        try
        {
            var root = Path.GetPathRoot(Environment.SystemDirectory);
            if (string.IsNullOrWhiteSpace(root)) return (null, 0, 0);
            var drive = new DriveInfo(root);
            if (!drive.IsReady || drive.TotalSize <= 0) return (null, 0, 0);
            return (root.TrimEnd('\\'), drive.TotalSize, drive.AvailableFreeSpace);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return (null, 0, 0);
        }
    }

    private static (bool HasBattery, int Percent, bool PluggedIn, bool Charging) ReadBattery()
    {
        try
        {
            if (!NativeMethods.GetSystemPowerStatus(out var status)) return (false, 0, false, false);
            var noBattery = (status.BatteryFlag & 128) != 0 || status.BatteryLifePercent == 255;
            if (noBattery) return (false, 0, false, false);
            return (true, Math.Clamp((int)status.BatteryLifePercent, 0, 100),
                status.ACLineStatus == 1, (status.BatteryFlag & 8) != 0);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return (false, 0, false, false);
        }
    }

    public static IReadOnlyList<string> ReadIpv4Addresses()
    {
        var addresses = new List<string>();
        try
        {
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up) continue;
                if (adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var unicast in adapter.GetIPProperties().UnicastAddresses)
                {
                    var address = unicast.Address;
                    if (address.AddressFamily != AddressFamily.InterNetwork) continue;
                    if (IPAddress.IsLoopback(address)) continue;
                    var text = address.ToString();
                    if (text.StartsWith("169.254.", StringComparison.Ordinal)) continue;
                    if (!addresses.Contains(text)) addresses.Add(text);
                }
            }
        }
        catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException or InvalidOperationException)
        {
            // No usable adapter information: the formatter reports "couldn't find a network IP address".
        }
        addresses.Sort(StringComparer.Ordinal);
        return addresses;
    }
}
