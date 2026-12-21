using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SystemInfoFormatterTests
{
    private const double Gb = 1024d * 1024d * 1024d;

    private static SystemInfoSnapshot Snapshot(
        DateTime? now = null,
        TimeSpan? uptime = null,
        long totalMemory = (long)(31.8 * Gb),
        long freeMemory = (long)(4.5 * Gb),
        string? drive = "C:",
        long totalDisk = (long)(464.4 * Gb),
        long freeDisk = (long)(49.8 * Gb),
        IReadOnlyList<string>? ips = null,
        bool hasBattery = false,
        int battery = 0,
        bool plugged = false,
        bool charging = false) =>
        new(now ?? new DateTime(2026, 12, 21, 13, 45, 0), uptime ?? TimeSpan.FromMinutes(5 * 60 + 12),
            totalMemory, freeMemory, drive, totalDisk, freeDisk, ips ?? Array.Empty<string>(),
            hasBattery, battery, plugged, charging);

    [Theory]
    [InlineData(13, 45, "It's 1:45 PM.")]
    [InlineData(0, 5, "It's 12:05 AM.")]
    [InlineData(12, 0, "It's 12:00 PM.")]
    [InlineData(9, 3, "It's 9:03 AM.")]
    public void Time_IsCultureFixedReadable(int hour, int minute, string expected)
    {
        var snapshot = Snapshot(now: new DateTime(2026, 12, 21, hour, minute, 0));
        Assert.Equal(expected, SystemInfoFormatter.Format("time", snapshot));
    }

    [Fact]
    public void Date_IsCultureFixedReadable()
    {
        Assert.Equal("Today is Monday, 21 December 2026.", SystemInfoFormatter.Format("date", Snapshot(now: new DateTime(2026, 12, 21, 13, 45, 0))));
        Assert.Equal("Today is Thursday, 1 January 2026.", SystemInfoFormatter.Format("date", Snapshot(now: new DateTime(2026, 1, 1, 8, 0, 0))));
    }

    [Fact]
    public void Disk_Sentence_RoundsToOneDecimal_AndHandlesNoDrive()
    {
        var snapshot = Snapshot();
        Assert.Equal("C: has 49.8 GB free of 464.4 GB.", SystemInfoFormatter.Format("disk", snapshot));
        Assert.Equal("C: has 0.1 GB free of 1.0 GB.", SystemInfoFormatter.Format("disk", Snapshot(drive: "C:", totalDisk: (long)(1.0 * Gb), freeDisk: (long)(0.06 * Gb))));
        Assert.Equal("I couldn't read the disk space.", SystemInfoFormatter.Format("disk", Snapshot(drive: null, totalDisk: 0, freeDisk: 0)));
        Assert.Equal("I couldn't read the disk space.", SystemInfoFormatter.Format("disk", Snapshot(drive: "C:", totalDisk: 0, freeDisk: 0)));
    }

    [Fact]
    public void Memory_Sentence_ComputesInUsePercent_AndHandlesZero()
    {
        Assert.Equal("Memory: 4.5 GB free of 31.8 GB (86% in use).", SystemInfoFormatter.Format("memory", Snapshot()));
        Assert.Equal("I couldn't read the memory usage.", SystemInfoFormatter.Format("memory", Snapshot(totalMemory: 0, freeMemory: 0)));
        // Fully free and fully used edge cases.
        Assert.Equal("Memory: 8.0 GB free of 8.0 GB (0% in use).", SystemInfoFormatter.Format("memory", Snapshot(totalMemory: (long)(8 * Gb), freeMemory: (long)(8 * Gb))));
        Assert.Equal("Memory: 0.0 GB free of 8.0 GB (100% in use).", SystemInfoFormatter.Format("memory", Snapshot(totalMemory: (long)(8 * Gb), freeMemory: 0)));
    }

    [Fact]
    public void Ip_Sentence_HandlesNoneOneTwoAndMultiple()
    {
        Assert.Equal("I couldn't find a network IP address.", SystemInfoFormatter.Format("ip", Snapshot(ips: Array.Empty<string>())));
        Assert.Equal("Your IP address is 192.168.1.50.", SystemInfoFormatter.Format("ip", Snapshot(ips: new[] { "192.168.1.50" })));
        Assert.Equal("Your IP addresses are 192.168.1.50 and 10.0.0.2.", SystemInfoFormatter.Format("ip", Snapshot(ips: new[] { "192.168.1.50", "10.0.0.2" })));
        Assert.Equal("Your IP addresses are 192.168.1.50, 10.0.0.2 and 172.16.0.3.", SystemInfoFormatter.Format("ip", Snapshot(ips: new[] { "192.168.1.50", "10.0.0.2", "172.16.0.3" })));
    }

    [Fact]
    public void Uptime_FormatsMinutesHoursDaysAndShortForm()
    {
        Assert.Equal("less than a minute", SystemInfoFormatter.FormatDuration(TimeSpan.FromSeconds(59)));
        Assert.Equal("1 minute", SystemInfoFormatter.FormatDuration(TimeSpan.FromMinutes(1)));
        Assert.Equal("2 minutes", SystemInfoFormatter.FormatDuration(TimeSpan.FromMinutes(2)));
        Assert.Equal("1 hour", SystemInfoFormatter.FormatDuration(TimeSpan.FromHours(1)));
        Assert.Equal("5 hours, 12 minutes", SystemInfoFormatter.FormatDuration(TimeSpan.FromMinutes(5 * 60 + 12)));
        Assert.Equal("2 days, 3 hours, 4 minutes", SystemInfoFormatter.FormatDuration(new TimeSpan(2, 3, 4, 0)));
        Assert.Equal("1 day", SystemInfoFormatter.FormatDuration(TimeSpan.FromDays(1)));
        Assert.Equal("1 day, 5 minutes", SystemInfoFormatter.FormatDuration(TimeSpan.FromDays(1) + TimeSpan.FromMinutes(5)));
        Assert.Equal("This PC has been running for 5 hours, 12 minutes.", SystemInfoFormatter.Format("uptime", Snapshot()));

        Assert.Equal("<1m", SystemInfoFormatter.FormatUptimeShort(TimeSpan.FromSeconds(30)));
        Assert.Equal("12m", SystemInfoFormatter.FormatUptimeShort(TimeSpan.FromMinutes(12)));
        Assert.Equal("5h 12m", SystemInfoFormatter.FormatUptimeShort(TimeSpan.FromMinutes(5 * 60 + 12)));
        Assert.Equal("2d 3h 4m", SystemInfoFormatter.FormatUptimeShort(new TimeSpan(2, 3, 4, 0)));
        Assert.Equal("2d 3h", SystemInfoFormatter.FormatUptimeShort(new TimeSpan(2, 3, 0, 0)));
    }

    [Fact]
    public void Battery_Sentence_HandlesNoBatteryPluggedChargingAndOnBattery()
    {
        Assert.Equal("No battery is detected.", SystemInfoFormatter.Format("battery", Snapshot(hasBattery: false)));
        Assert.Equal("Battery is 82% (plugged in).", SystemInfoFormatter.Format("battery", Snapshot(hasBattery: true, battery: 82, plugged: true, charging: false)));
        Assert.Equal("Battery is 82% (plugged in, charging).", SystemInfoFormatter.Format("battery", Snapshot(hasBattery: true, battery: 82, plugged: true, charging: true)));
        Assert.Equal("Battery is 50% (on battery).", SystemInfoFormatter.Format("battery", Snapshot(hasBattery: true, battery: 50, plugged: false, charging: false)));
    }

    [Fact]
    public void Status_Summary_IncludesMemoryDiskUptime_AndBatteryOnlyWhenPresent()
    {
        var noBattery = Snapshot();
        Assert.Equal(
            "This PC is up 5h 12m. Memory: 4.5 GB free of 31.8 GB (86% in use). C: has 49.8 GB free of 464.4 GB.",
            SystemInfoFormatter.Format("status", noBattery));

        var withBattery = Snapshot(hasBattery: true, battery: 82, plugged: true);
        Assert.Equal(
            "This PC is up 5h 12m. Memory: 4.5 GB free of 31.8 GB (86% in use). C: has 49.8 GB free of 464.4 GB. Battery is 82% (plugged in).",
            SystemInfoFormatter.Format("status", withBattery));

        var noDisk = Snapshot(drive: null, totalDisk: 0, freeDisk: 0, totalMemory: 0, freeMemory: 0);
        Assert.Equal(
            "This PC is up 5h 12m. I couldn't read the memory usage. Disk space is unavailable.",
            SystemInfoFormatter.Format("status", noDisk));
    }

    [Fact]
    public void UnknownKind_IsGraceful()
    {
        Assert.Equal("I don't have that information.", SystemInfoFormatter.Format("weather", Snapshot()));
        Assert.Equal("I don't have that information.", SystemInfoFormatter.Format(null, Snapshot()));
    }

    [Fact]
    public void Provider_ReadSnapshot_AcceptsInjectedClock_AndReturnsUsableValues()
    {
        var fixedNow = new DateTime(2026, 12, 21, 13, 45, 0);
        var snapshot = SystemInfoProvider.ReadSnapshot(() => fixedNow);
        Assert.Equal(fixedNow, snapshot.LocalNow);
        Assert.True(snapshot.Uptime >= TimeSpan.Zero);
        // Read-only source sanity: formatting never throws and yields a non-empty answer.
        Assert.False(string.IsNullOrWhiteSpace(SystemInfoFormatter.Format("status", snapshot)));
        Assert.False(string.IsNullOrWhiteSpace(SystemInfoFormatter.Format("ip", snapshot)));
    }
}
