using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SystemInfoExtras030Tests
{
    private const double Gb = 1024d * 1024d * 1024d;

    private static SystemInfoSnapshot Snapshot(
        string? cpuName = "Intel(R) Core(TM) i7-9700 CPU @ 3.00GHz",
        int? cpuUsage = 12,
        string? windowsVersion = "Windows 11 Pro 24H2 (build 26100.1234)",
        string? computerName = "DESKTOP-ABC123",
        IReadOnlyList<SystemDriveInfo>? drives = null,
        SystemDisplayInfo? display = null) =>
        new(new DateTime(2026, 12, 21, 13, 45, 0), TimeSpan.FromMinutes(5), 0, 0, null, 0, 0, Array.Empty<string>(),
            false, 0, false, false, cpuName, cpuUsage, windowsVersion, computerName, drives, display);

    [Fact]
    public void CpuName_And_Unavailable()
    {
        Assert.Equal("Your processor is Intel(R) Core(TM) i7-9700 CPU @ 3.00GHz.", SystemInfoFormatter.Format("cpu", Snapshot()));
        Assert.Equal("CPU information unavailable.", SystemInfoFormatter.Format("cpu", Snapshot(cpuName: null)));
        Assert.Equal("CPU information unavailable.", SystemInfoFormatter.Format("cpu", Snapshot(cpuName: "   ")));
    }

    [Theory]
    [InlineData(12, "CPU usage is 12%.")]
    [InlineData(0, "CPU usage is 0%.")]
    [InlineData(100, "CPU usage is 100%.")]
    [InlineData(150, "CPU usage is 100%.")]
    [InlineData(-5, "CPU usage is 0%.")]
    public void CpuUsage_Formatting(int usage, string expected) =>
        Assert.Equal(expected, SystemInfoFormatter.Format("cpuusage", Snapshot(cpuUsage: usage)));

    [Fact]
    public void CpuUsage_NullIsGraceful() =>
        Assert.Equal("I couldn't read the CPU usage.", SystemInfoFormatter.Format("cpuusage", Snapshot(cpuUsage: null)));

    [Fact]
    public void WindowsVersion_And_Unavailable()
    {
        Assert.Equal("This PC is running Windows 11 Pro 24H2 (build 26100.1234).", SystemInfoFormatter.Format("windowsversion", Snapshot()));
        Assert.Equal("Windows version information unavailable.", SystemInfoFormatter.Format("windowsversion", Snapshot(windowsVersion: null)));
        Assert.Equal("Windows version information unavailable.", SystemInfoFormatter.Format("windowsversion", Snapshot(windowsVersion: "  ")));
    }

    [Fact]
    public void ComputerName_And_Unavailable()
    {
        Assert.Equal("This PC is named DESKTOP-ABC123.", SystemInfoFormatter.Format("computername", Snapshot()));
        Assert.Equal("I couldn't read the computer name.", SystemInfoFormatter.Format("computername", Snapshot(computerName: null)));
        Assert.Equal("I couldn't read the computer name.", SystemInfoFormatter.Format("computername", Snapshot(computerName: "  ")));
    }

    [Fact]
    public void DriveSpecificSpace_ReadyMissingAndNotReady()
    {
        var drives = new[]
        {
            new SystemDriveInfo("C", (long)(500.0 * Gb), (long)(60.0 * Gb), Ready: true),
            new SystemDriveInfo("D", 0, 0, Ready: false),
            new SystemDriveInfo("E", (long)(1000.0 * Gb), (long)(123.4 * Gb), Ready: true),
        };
        var snapshot = Snapshot(drives: drives);
        Assert.Equal("C: has 60.0 GB free of 500.0 GB.", SystemInfoFormatter.Format("drive", snapshot, "C"));
        Assert.Equal("C: has 60.0 GB free of 500.0 GB.", SystemInfoFormatter.Format("drive", snapshot, "c:"));
        Assert.Equal("E: has 123.4 GB free of 1000.0 GB.", SystemInfoFormatter.Format("drive", snapshot, "E"));
        Assert.Equal("The D: drive isn't ready.", SystemInfoFormatter.Format("drive", snapshot, "D"));
        Assert.Equal("There is no Z: drive.", SystemInfoFormatter.Format("drive", snapshot, "Z"));
        Assert.Equal("I couldn't read that drive.", SystemInfoFormatter.Format("drive", snapshot, "CD"));
        Assert.Equal("I couldn't read that drive.", SystemInfoFormatter.Format("drive", snapshot, null));
        Assert.Equal("There is no C: drive.", SystemInfoFormatter.Format("drive", Snapshot(drives: null), "C"));
        var zero = new[] { new SystemDriveInfo("F", 0, 0, Ready: true) };
        Assert.Equal("The F: drive isn't ready.", SystemInfoFormatter.Format("drive", Snapshot(drives: zero), "F"));
    }

    [Fact]
    public void ScreenResolution_PrimaryPlusMonitorCount_AndUnavailable()
    {
        Assert.Equal("Display: 2560 × 1440 across 2 monitors.", SystemInfoFormatter.Format("screen", Snapshot(display: new SystemDisplayInfo(2560, 1440, 2))));
        Assert.Equal("Display: 1920 × 1080 across 1 monitor.", SystemInfoFormatter.Format("screen", Snapshot(display: new SystemDisplayInfo(1920, 1080, 1))));
        Assert.Equal("Display: 3840 × 2160 across 3 monitors.", SystemInfoFormatter.Format("screen", Snapshot(display: new SystemDisplayInfo(3840, 2160, 3))));
        Assert.Equal("I couldn't read the display resolution.", SystemInfoFormatter.Format("screen", Snapshot(display: null)));
        Assert.Equal("I couldn't read the display resolution.", SystemInfoFormatter.Format("screen", Snapshot(display: new SystemDisplayInfo(0, 1080, 1))));
    }

    [Fact]
    public void OriginalInfoKinds_AreUnchangedByExtraFields()
    {
        var snapshot = Snapshot() with { LocalNow = new DateTime(2026, 12, 21, 13, 45, 0) };
        Assert.Equal("It's 1:45 PM.", SystemInfoFormatter.Format("time", snapshot));
        Assert.Equal("Today is Monday, 21 December 2026.", SystemInfoFormatter.Format("date", snapshot));
        Assert.Equal("I don't have that information.", SystemInfoFormatter.Format("weather", snapshot));
    }

    [Fact]
    public void RealProvider_ExtraValues_AreReadOnlyAndAvailable()
    {
        var snapshot = SystemInfoProvider.ReadSnapshot();
        Assert.NotNull(snapshot.Drives);
        Assert.True(snapshot.Drives!.Count >= 1);
        Assert.False(string.IsNullOrWhiteSpace(snapshot.ComputerName));
        Assert.False(string.IsNullOrWhiteSpace(snapshot.CpuName));
        Assert.False(string.IsNullOrWhiteSpace(snapshot.WindowsVersion));
        Assert.NotNull(snapshot.Display);
        var usage = SystemInfoProvider.ReadCpuUsagePercent(60);
        Assert.NotNull(usage);
        Assert.InRange(usage!.Value, 0, 100);
    }
}
