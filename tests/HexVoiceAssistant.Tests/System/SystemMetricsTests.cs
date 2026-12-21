using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SystemMetricsTests
{
    private const long GiB = 1024L * 1024 * 1024;
    private static readonly DateTimeOffset At = new(2026, 12, 21, 13, 45, 20, TimeSpan.FromHours(13));

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1, "1 B")]
    [InlineData(1023, "1023 B")]
    [InlineData(1024, "1 KB")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(1024L * 1024, "1 MB")]
    [InlineData(512L * 1024 * 1024, "512 MB")]
    [InlineData(1024L * 1024 * 1024, "1 GB")]
    [InlineData(14L * GiB, "14 GB")]
    [InlineData(1024L * 1024 * 1024 * 1024, "1 TB")]
    [InlineData(1536L * 1024 * 1024 * 1024, "1.5 TB")]
    [InlineData(-5, "0 B")]
    public void FormatBytes_UsesBinaryUnitsWithOneDecimal(long bytes, string expected)
    {
        Assert.Equal(expected, SystemMetrics.FormatBytes(bytes));
    }

    [Fact]
    public void FormatBytes_MatchesTheExampleSizesOnTheSystemPage()
    {
        Assert.Equal("14.1 GB", SystemMetrics.FormatBytes((long)(14.1 * GiB)));
        Assert.Equal("31.8 GB", SystemMetrics.FormatBytes((long)(31.8 * GiB)));
        Assert.Equal("49.8 GB", SystemMetrics.FormatBytes((long)(49.8 * GiB)));
        Assert.Equal("464.4 GB", SystemMetrics.FormatBytes((long)(464.4 * GiB)));
    }

    [Theory]
    [InlineData(0, "Less than a minute")]
    [InlineData(59, "Less than a minute")]
    [InlineData(60, "1 minute")]
    [InlineData(12 * 60, "12 minutes")]
    [InlineData(3600, "1 hour")]
    [InlineData(3660, "1 hour, 1 minute")]
    [InlineData(5 * 3600 + 12 * 60, "5 hours, 12 minutes")]
    [InlineData(24 * 3600, "1 day")]
    [InlineData(24 * 3600 + 3600, "1 day, 1 hour")]
    [InlineData(2 * 24 * 3600 + 3 * 3600, "2 days, 3 hours")]
    [InlineData(2 * 24 * 3600 + 30 * 60, "2 days")]
    public void FormatUptime_UsesReadableUnitsAndPluralisation(int seconds, string expected)
    {
        Assert.Equal(expected, SystemMetrics.FormatUptime(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void FormatUptime_Negative_IsTreatedAsJustStarted()
    {
        Assert.Equal("Less than a minute", SystemMetrics.FormatUptime(TimeSpan.FromSeconds(-30)));
    }

    [Fact]
    public void FormatMemory_ShowsUsedOfTotalWithRoundedPercent()
    {
        var used = (long)(14.1 * GiB);
        var total = (long)(31.8 * GiB);

        Assert.Equal("14.1 GB used of 31.8 GB (44%)", SystemMetrics.FormatMemory(used, total));
    }

    [Fact]
    public void FormatMemory_WithUnknownOrZeroTotal_IsUnavailable_AndUsedIsClamped()
    {
        Assert.Equal("Memory information unavailable", SystemMetrics.FormatMemory(123, 0));
        Assert.Equal("Memory information unavailable", SystemMetrics.FormatMemory(123, -1));
        Assert.Equal("2 GB used of 2 GB (100%)", SystemMetrics.FormatMemory(5 * GiB, 2 * GiB));
        Assert.Equal("0 B used of 2 GB (0%)", SystemMetrics.FormatMemory(-5, 2 * GiB));
    }

    [Fact]
    public void FormatDrive_ShowsFreeOfTotal_OrUnavailableWhenNotReady()
    {
        var free = (long)(49.8 * GiB);
        var total = (long)(464.4 * GiB);

        Assert.Equal("C: 49.8 GB free of 464.4 GB", SystemMetrics.FormatDrive("C:", true, free, total));
        Assert.Equal("System drive unavailable", SystemMetrics.FormatDrive("C:", false, 0, 0));
        Assert.Equal("System drive unavailable", SystemMetrics.FormatDrive("C:", true, 0, 0));
        Assert.Equal("System drive 1 GB free of 2 GB", SystemMetrics.FormatDrive(null, true, GiB, 2 * GiB));
        Assert.Equal("C: 0 B free of 2 GB", SystemMetrics.FormatDrive("C:", true, -10, 2 * GiB));
    }

    [Fact]
    public void FormatNetwork_JoinsAddresses_OrSaysNoNetworkAddress()
    {
        Assert.Equal("No network address", SystemMetrics.FormatNetwork(null));
        Assert.Equal("No network address", SystemMetrics.FormatNetwork(Array.Empty<string>()));
        Assert.Equal("No network address", SystemMetrics.FormatNetwork(new[] { "", "   " }));
        Assert.Equal("192.168.1.23", SystemMetrics.FormatNetwork(new[] { "192.168.1.23" }));
        Assert.Equal("192.168.1.23, 10.0.0.5", SystemMetrics.FormatNetwork(new[] { "192.168.1.23", "10.0.0.5" }));
        Assert.Equal("192.168.1.23, 10.0.0.5", SystemMetrics.FormatNetwork(new[] { " 192.168.1.23 ", "10.0.0.5", "192.168.1.23", "" }));
    }

    [Theory]
    [InlineData(false, null, false, "No battery detected")]
    [InlineData(false, 80, true, "No battery detected")]
    [InlineData(true, 82, true, "Battery 82%, plugged in")]
    [InlineData(true, 64, false, "Battery 64%, on battery")]
    [InlineData(true, 0, false, "Battery 0%, on battery")]
    [InlineData(true, 150, true, "Battery 100%, plugged in")]
    [InlineData(true, null, false, "Battery status unavailable, on battery")]
    [InlineData(true, null, true, "Battery status unavailable, plugged in")]
    public void FormatBattery_HandlesMissingAndPresentBatteries(bool present, int? percent, bool onAc, string expected)
    {
        Assert.Equal(expected, SystemMetrics.FormatBattery(present, percent, onAc));
    }

    [Fact]
    public void FormatDisplay_HandlesCountsAndMissingDisplayInfo()
    {
        Assert.Equal("Display information unavailable", SystemMetrics.FormatDisplay(0, ""));
        Assert.Equal("2560 × 1440 · 1 monitor", SystemMetrics.FormatDisplay(1, "2560 × 1440"));
        Assert.Equal("1920 × 1080 · 2 monitors", SystemMetrics.FormatDisplay(2, "1920 × 1080"));
        Assert.Equal("3 monitors", SystemMetrics.FormatDisplay(3, null));
    }

    [Fact]
    public void FormatLocalTimeDateAndUpdated_UseTheInvariantEnglishClock()
    {
        Assert.Equal("1:45:20 PM", SystemMetrics.FormatLocalTime(At));
        Assert.Equal("Monday, 21 December 2026", SystemMetrics.FormatLocalDate(At));
        Assert.Equal("Updated 1:45:20 PM", SystemMetrics.FormatUpdated(At));

        var midnight = new DateTimeOffset(2026, 12, 21, 0, 5, 9, TimeSpan.FromHours(13));
        Assert.Equal("12:05:09 AM", SystemMetrics.FormatLocalTime(midnight));
        var noon = new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.FromHours(13));
        Assert.Equal("12:00:00 PM", SystemMetrics.FormatLocalTime(noon));
    }

    [Fact]
    public void SnapshotWithNoBatteryNoNetworkAndUnavailableDrive_FormatsGracefully()
    {
        var snapshot = new SystemPageSnapshot(
            CapturedAtLocal: At,
            Uptime: TimeSpan.FromHours(5) + TimeSpan.FromMinutes(12),
            MemoryUsedBytes: (long)(14.1 * GiB),
            MemoryTotalBytes: (long)(31.8 * GiB),
            DriveName: "C:",
            DriveReady: false,
            DriveFreeBytes: 0,
            DriveTotalBytes: 0,
            IPv4Addresses: Array.Empty<string>(),
            BatteryPresent: false,
            BatteryPercent: null,
            BatteryOnAc: false,
            ComputerName: "DESKTOP-TEST",
            OperatingSystem: "Microsoft Windows 10.0.19045",
            Architecture: "X64",
            RuntimeVersion: ".NET 8.0.0",
            AppVersion: "0.29.0",
            MonitorCount: 1,
            PrimaryDisplay: "2560 × 1440");

        Assert.Equal("1:45:20 PM", SystemMetrics.FormatLocalTime(snapshot.CapturedAtLocal));
        Assert.Equal("5 hours, 12 minutes", SystemMetrics.FormatUptime(snapshot.Uptime));
        Assert.Equal("14.1 GB used of 31.8 GB (44%)", SystemMetrics.FormatMemory(snapshot.MemoryUsedBytes, snapshot.MemoryTotalBytes));
        Assert.Equal("System drive unavailable", SystemMetrics.FormatDrive(snapshot.DriveName, snapshot.DriveReady, snapshot.DriveFreeBytes, snapshot.DriveTotalBytes));
        Assert.Equal("No network address", SystemMetrics.FormatNetwork(snapshot.IPv4Addresses));
        Assert.Equal("No battery detected", SystemMetrics.FormatBattery(snapshot.BatteryPresent, snapshot.BatteryPercent, snapshot.BatteryOnAc));
        Assert.Equal("2560 × 1440 · 1 monitor", SystemMetrics.FormatDisplay(snapshot.MonitorCount, snapshot.PrimaryDisplay));
        // 0.30 additions default to "not sampled yet" + the CPU-name fallback so the old snapshot stays valid.
        Assert.Null(snapshot.CpuUsagePercent);
        Assert.True(snapshot.CpuAvailable);
        Assert.Equal("Measuring...", SystemMetrics.FormatCpuUsage(snapshot.CpuUsagePercent, snapshot.CpuAvailable));
        Assert.Equal("CPU information unavailable", SystemMetrics.FormatCpuName(snapshot.CpuName));
    }

    // ------------------------------------------------------------------ CPU load / CPU name (0.30)

    [Theory]
    [InlineData(88, 100, 0, 12)]       // kernel includes idle: (100 - 88) / 100 = 12%
    [InlineData(50, 60, 0, 17)]        // 10 / 60 = 16.67% -> 17
    [InlineData(2, 3, 0, 33)]          // 1 / 3 = 33.33% -> 33
    [InlineData(1, 3, 0, 67)]          // 2 / 3 = 66.67% -> 67
    [InlineData(175, 200, 0, 13)]      // 25 / 200 = 12.5% -> 13 (half away from zero)
    [InlineData(100, 100, 0, 0)]       // all idle
    [InlineData(0, 50, 50, 100)]       // all busy
    [InlineData(10, 12, 8, 50)]        // user time counts as busy: total 20, busy 10
    public void CpuUsageFromDeltas_ComputesBusyPercentFromKernelUserAndIdleDeltas(long idle, long kernel, long user, int expected)
    {
        Assert.Equal(expected, SystemMetrics.CpuUsageFromDeltas(idle, kernel, user));
    }

    [Fact]
    public void CpuUsageFromDeltas_ClampsOutOfRangeAndStaysSilentOnBadDeltas()
    {
        // More idle than total (clock skew / inconsistent counters) clamps to 0 rather than going negative.
        Assert.Equal(0, SystemMetrics.CpuUsageFromDeltas(120, 100, 0));
        // All busy is exactly 100% (busy can never exceed total with valid counters).
        Assert.Equal(100, SystemMetrics.CpuUsageFromDeltas(0, 20, 20));
        // Counter reset / wrapped counters: no bogus reading.
        Assert.Null(SystemMetrics.CpuUsageFromDeltas(-1, 100, 0));
        Assert.Null(SystemMetrics.CpuUsageFromDeltas(10, -2, 0));
        Assert.Null(SystemMetrics.CpuUsageFromDeltas(10, 100, -1));
        // No elapsed time at all: no reading (first sample is "Measuring...").
        Assert.Null(SystemMetrics.CpuUsageFromDeltas(0, 0, 0));
    }

    [Theory]
    [InlineData(null, true, "Measuring...")]
    [InlineData(12, true, "12%")]
    [InlineData(0, true, "0%")]
    [InlineData(100, true, "100%")]
    [InlineData(150, true, "100%")]
    [InlineData(-7, true, "0%")]
    [InlineData(null, false, "CPU usage unavailable")]
    [InlineData(12, false, "CPU usage unavailable")]
    public void FormatCpuUsage_ShowsMeasuringUnavailableOrClampedPercent(int? percent, bool available, string expected)
    {
        Assert.Equal(expected, SystemMetrics.FormatCpuUsage(percent, available));
    }

    [Fact]
    public void FormatCpuUsage_DefaultsToAvailable()
    {
        Assert.Equal("Measuring...", SystemMetrics.FormatCpuUsage(null));
        Assert.Equal("7%", SystemMetrics.FormatCpuUsage(7));
    }

    [Theory]
    [InlineData(null, "CPU information unavailable")]
    [InlineData("", "CPU information unavailable")]
    [InlineData("   ", "CPU information unavailable")]
    [InlineData("AMD Ryzen 7 5800X 8-Core Processor", "AMD Ryzen 7 5800X 8-Core Processor")]
    [InlineData("  AMD Ryzen 7 5800X 8-Core Processor  ", "AMD Ryzen 7 5800X 8-Core Processor")]
    [InlineData("Intel(R)  Core(TM) i7\t\t8700  CPU @ 3.20GHz", "Intel(R) Core(TM) i7 8700 CPU @ 3.20GHz")]
    [InlineData("Apple M2\r\n", "Apple M2")]
    public void FormatCpuName_TrimsCollapsesWhitespaceAndFallsBack(string? raw, string expected)
    {
        Assert.Equal(expected, SystemMetrics.FormatCpuName(raw));
    }

    [Fact]
    public void SnapshotWithCpuFields_FormatsUsageAndName() 
    {
        var snapshot = new SystemPageSnapshot(
            CapturedAtLocal: At,
            Uptime: TimeSpan.FromHours(1),
            MemoryUsedBytes: 0,
            MemoryTotalBytes: 0,
            DriveName: "",
            DriveReady: false,
            DriveFreeBytes: 0,
            DriveTotalBytes: 0,
            IPv4Addresses: Array.Empty<string>(),
            BatteryPresent: false,
            BatteryPercent: null,
            BatteryOnAc: false,
            ComputerName: "DESKTOP-TEST",
            OperatingSystem: "Windows",
            Architecture: "X64",
            RuntimeVersion: ".NET 8.0.0",
            AppVersion: "0.30.0",
            MonitorCount: 0,
            PrimaryDisplay: "",
            CpuUsagePercent: 23,
            CpuName: "  AMD Ryzen 7 5800X 8-Core Processor ",
            CpuAvailable: true);

        Assert.Equal("23%", SystemMetrics.FormatCpuUsage(snapshot.CpuUsagePercent, snapshot.CpuAvailable));
        Assert.Equal("AMD Ryzen 7 5800X 8-Core Processor", SystemMetrics.FormatCpuName(snapshot.CpuName));
    }

    // ------------------------------------------------------------------ brightness (DDC/CI, 0.31)

    [Theory]
    [InlineData(0, 100, 100, 100)]   // this PC reports min 0, current 100, max 100
    [InlineData(0, 50, 100, 50)]
    [InlineData(0, 0, 100, 0)]
    [InlineData(20, 60, 80, 67)]     // (60-20)/(80-20) = 66.67% -> 67
    [InlineData(10, 51, 90, 51)]     // 41/80 = 51.25% -> 51
    [InlineData(0, 1, 8, 13)]        // 12.5% -> 13 (half away from zero)
    [InlineData(0, -5, 100, 0)]      // current below min clamps to 0%
    [InlineData(0, 150, 100, 100)]   // current above max clamps to 100%
    [InlineData(50, 40, 100, 0)]     // current below a non-zero min clamps to 0%
    public void BrightnessPercentFromDdc_MapsClampsAndRounds(int min, int current, int max, int expected)
    {
        Assert.Equal(expected, SystemMetrics.BrightnessPercentFromDdc(min, current, max));
    }

    [Fact]
    public void BrightnessPercentFromDdc_InvalidRangeIsUnavailable()
    {
        Assert.Null(SystemMetrics.BrightnessPercentFromDdc(0, 0, 0));
        Assert.Null(SystemMetrics.BrightnessPercentFromDdc(100, 100, 0));
        Assert.Null(SystemMetrics.BrightnessPercentFromDdc(80, 50, 80));
    }

    [Theory]
    [InlineData(null, true, "Measuring...")]
    [InlineData(null, false, "Brightness unavailable")]
    [InlineData(100, true, "100%")]
    [InlineData(0, true, "0%")]
    [InlineData(37, true, "37%")]
    [InlineData(150, true, "100%")]
    [InlineData(-4, true, "0%")]
    [InlineData(100, false, "Brightness unavailable")]
    public void FormatBrightness_ShowsMeasuringUnavailableOrClampedPercent(int? percent, bool available, string expected)
    {
        Assert.Equal(expected, SystemMetrics.FormatBrightness(percent, available));
    }

    [Fact]
    public void FormatBrightness_DefaultsToAvailable()
    {
        Assert.Equal("Measuring...", SystemMetrics.FormatBrightness(null));
        Assert.Equal("64%", SystemMetrics.FormatBrightness(64));
    }

    [Fact]
    public void SnapshotBrightnessFields_DefaultToMeasuring_AndFormatWhenInjected()
    {
        var noReading = new SystemPageSnapshot(
            CapturedAtLocal: At, Uptime: TimeSpan.Zero, MemoryUsedBytes: 0, MemoryTotalBytes: 0,
            DriveName: "", DriveReady: false, DriveFreeBytes: 0, DriveTotalBytes: 0,
            IPv4Addresses: Array.Empty<string>(), BatteryPresent: false, BatteryPercent: null, BatteryOnAc: false,
            ComputerName: "", OperatingSystem: "", Architecture: "", RuntimeVersion: "", AppVersion: "",
            MonitorCount: 0, PrimaryDisplay: "");
        Assert.Null(noReading.BrightnessPercent);
        Assert.True(noReading.BrightnessAvailable);
        Assert.Equal("Measuring...", SystemMetrics.FormatBrightness(noReading.BrightnessPercent, noReading.BrightnessAvailable));

        var withBrightness = noReading with { BrightnessPercent = 100, BrightnessAvailable = true };
        Assert.Equal("100%", SystemMetrics.FormatBrightness(withBrightness.BrightnessPercent, withBrightness.BrightnessAvailable));
        var unavailable = noReading with { BrightnessAvailable = false };
        Assert.Equal("Brightness unavailable", SystemMetrics.FormatBrightness(unavailable.BrightnessPercent, unavailable.BrightnessAvailable));
    }
}


