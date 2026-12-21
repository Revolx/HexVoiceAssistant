using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>0.32 System dashboard: rolling graph history, all-drive storage, GPU, processes and richer About formatting.</summary>
public class SystemDashboardTests
{
    private const long GiB = 1024L * 1024 * 1024;

    // ----- SystemHistory (graph ring buffer) ------------------------------------------------------------------

    [Fact]
    public void History_FillsOldestToNewest_ThenSlidesOnWrap()
    {
        var history = new SystemHistory(3);
        Assert.Equal(3, history.Capacity);
        Assert.Equal(0, history.Count);
        Assert.Null(history.Current);
        Assert.Equal(0, history.Min);
        Assert.Equal(0, history.Max);
        Assert.Equal(0, history.Average);

        history.Add(10); history.Add(20); history.Add(30);
        Assert.Equal(3, history.Count);
        Assert.Equal(new double[] { 10, 20, 30 }, history.ToArray());
        Assert.Equal(30, history.Current);
        Assert.Equal(10, history.Min);
        Assert.Equal(30, history.Max);
        Assert.Equal(20, history.Average);

        history.Add(40);
        Assert.Equal(new double[] { 20, 30, 40 }, history.ToArray());
        Assert.Equal(40, history.Current);
        Assert.Equal(20, history.Min);
        Assert.Equal(40, history.Max);
        Assert.Equal(30, history.Average);
    }

    [Fact]
    public void History_ClampsTo0To100_AndIgnoresNonFinite()
    {
        var history = new SystemHistory(4);
        history.Add(150); history.Add(-20); history.Add(double.NaN); history.Add(double.PositiveInfinity); history.Add(50);
        Assert.Equal(3, history.Count);
        Assert.Equal(new double[] { 100, 0, 50 }, history.ToArray());
    }

    [Fact]
    public void History_ResampleAveragesContiguousBuckets_AndHandlesEmptyOrLargerBuckets()
    {
        var history = new SystemHistory(6);
        Assert.Empty(history.Resample(3));
        foreach (var value in new double[] { 0, 10, 20, 30, 40, 50 }) history.Add(value);
        Assert.Equal(new double[] { 5, 25, 45 }, history.Resample(3));
        Assert.Equal(new double[] { 0, 15, 30, 45 }, history.Resample(4));
        Assert.Equal(new double[] { 0, 10, 20, 30, 40, 50 }, history.Resample(10));
        Assert.Empty(history.Resample(0));
    }

    [Fact]
    public void History_ClearResetsEverything()
    {
        var history = new SystemHistory(3);
        history.Add(1); history.Add(2); history.Add(3); history.Add(4);
        history.Clear();
        Assert.Equal(0, history.Count);
        Assert.Null(history.Current);
        Assert.Empty(history.ToArray());
        history.Add(7);
        Assert.Equal(new double[] { 7 }, history.ToArray());
    }

    [Fact]
    public void FormatHistorySummary_ShowsAvgMinMaxAndSeconds_OrCollecting()
    {
        var history = new SystemHistory(60);
        Assert.Equal("Collecting samples...", SystemMetrics.FormatHistorySummary(null));
        Assert.Equal("Collecting samples...", SystemMetrics.FormatHistorySummary(history));
        history.Add(10); history.Add(20); history.Add(30);
        Assert.Equal("avg 20% · min 10% · max 30% · last 3 s", SystemMetrics.FormatHistorySummary(history));
        history.Add(15);
        Assert.Equal("avg 18.8% · min 10% · max 30% · last 4 s", SystemMetrics.FormatHistorySummary(history));
    }

    // ----- storage: all drives ---------------------------------------------------------------------------------

    [Theory]
    [InlineData(100, 1000, 90)]
    [InlineData(900, 1000, 10)]
    [InlineData(175, 200, 13)]   // 12.5% -> 13
    [InlineData(2, 3, 33)]       // 33.33% -> 33
    [InlineData(-5, 1000, 100)]  // free below zero clamps to 100% used
    [InlineData(1500, 1000, 0)]  // free above total clamps to 0% used
    public void DriveUsedPercent_RoundsAndClamps(long free, long total, int expected)
    {
        Assert.Equal(expected, SystemMetrics.DriveUsedPercent(free, total));
    }

    [Fact]
    public void DriveUsedPercent_ZeroTotalIsUnknown()
    {
        Assert.Null(SystemMetrics.DriveUsedPercent(0, 0));
        Assert.Null(SystemMetrics.DriveUsedPercent(10, -1));
    }

    [Fact]
    public void MemoryPercent_ComputesUsedShareOrNull()
    {
        Assert.Equal(44, SystemMetrics.MemoryPercent(14, 32));
        Assert.Equal(100, SystemMetrics.MemoryPercent(50, 32));
        Assert.Equal(0, SystemMetrics.MemoryPercent(-1, 32));
        Assert.Null(SystemMetrics.MemoryPercent(0, 0));
    }

    [Fact]
    public void FormatDriveRow_ShowsLetterLabelFreeTotalPercentAndKind()
    {
        var system = new DriveSnapshot("C:", "SSD", "Fixed", true, true, 45 * GiB, 464 * GiB);
        Assert.Equal("C:  SSD (system) — 45 GB free of 464 GB (90% used) · Fixed", SystemMetrics.FormatDriveRow(system));
        var data = new DriveSnapshot("D:", "Storage Drive HDD", "Fixed", false, true, 2 * GiB, 4 * GiB);
        Assert.Equal("D:  Storage Drive HDD — 2 GB free of 4 GB (50% used) · Fixed", SystemMetrics.FormatDriveRow(data));
    }

    [Fact]
    public void FormatDriveRow_HandlesMissingLabelAndNotReady()
    {
        var network = new DriveSnapshot("F:", "", "Network", false, true, 1, 1);
        Assert.Equal("F:  Local disk — 1 B free of 1 B (0% used) · Network", SystemMetrics.FormatDriveRow(network));
        var missing = new DriveSnapshot("Z:", "ExternalHDD2", "Removable", false, false, 0, 0);
        Assert.Equal("Z:  ExternalHDD2 — not ready", SystemMetrics.FormatDriveRow(missing));
    }

    [Fact]
    public void FormatStorageSummary_ListsDriveCountAndTotals()
    {
        Assert.Equal("No ready drives found", SystemMetrics.FormatStorageSummary(null));
        Assert.Equal("No ready drives found", SystemMetrics.FormatStorageSummary(Array.Empty<DriveSnapshot>()));
        var drives = new[]
        {
            new DriveSnapshot("C:", "SSD", "Fixed", true, true, 45 * GiB, 464 * GiB),
            new DriveSnapshot("D:", "HDD", "Fixed", false, true, 2 * GiB, 4 * GiB),
        };
        Assert.Equal("2 drives · 47 GB free of 468 GB total", SystemMetrics.FormatStorageSummary(drives));
        Assert.Equal("1 drive · 45 GB free of 464 GB total", SystemMetrics.FormatStorageSummary(new[] { drives[0] }));
    }

    // ----- GPU ------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0.067, 0)]
    [InlineData(12.4, 12)]
    [InlineData(12.5, 13)]
    [InlineData(105.6, 100)]
    [InlineData(-5.0, 0)]
    public void GpuUsagePercent_SumsClampAndRound(double sum, int expected)
    {
        Assert.Equal(expected, SystemMetrics.GpuUsagePercent(sum));
    }

    [Fact]
    public void GpuUsagePercent_NonFiniteIsUnknown()
    {
        Assert.Null(SystemMetrics.GpuUsagePercent(double.NaN));
        Assert.Null(SystemMetrics.GpuUsagePercent(double.PositiveInfinity));
    }

    [Theory]
    [InlineData(null, true, "Measuring...")]
    [InlineData(null, false, "GPU unavailable")]
    [InlineData(12, true, "12%")]
    [InlineData(150, true, "100%")]
    [InlineData(12, false, "GPU unavailable")]
    public void FormatGpuUsage_ShowsMeasuringUnavailableOrClampedPercent(int? percent, bool available, string expected)
    {
        Assert.Equal(expected, SystemMetrics.FormatGpuUsage(percent, available));
    }

    [Fact]
    public void FormatGpuMemory_ShowsUsedOfTotalOrFallback()
    {
        Assert.Equal("5 GB used of 12 GB (42%)", SystemMetrics.FormatGpuMemory(5 * GiB, 12 * GiB));
        Assert.Equal("Measuring...", SystemMetrics.FormatGpuMemory(null, 12 * GiB));
        Assert.Equal("Measuring...", SystemMetrics.FormatGpuMemory(1, 0));
        Assert.Equal("GPU memory unavailable", SystemMetrics.FormatGpuMemory(5 * GiB, 12 * GiB, available: false));
    }

    [Fact]
    public void GpuAdapters_JoinNamesDriversAndDedicatedMemory()
    {
        var gpus = new[]
        {
            new GpuSnapshot("NVIDIA GeForce RTX 3080 Ti", "32.0.16.1714", 12 * GiB),
            new GpuSnapshot("Intel(R) UHD Graphics 750", "32.0.101.7088", 0),
        };
        Assert.Equal("NVIDIA GeForce RTX 3080 Ti (12 GB)", SystemMetrics.FormatGpuAdapter(gpus[0].Name, gpus[0].DedicatedMemoryBytes));
        Assert.Equal("Intel(R) UHD Graphics 750", SystemMetrics.FormatGpuAdapter(gpus[1].Name, gpus[1].DedicatedMemoryBytes));
        Assert.Equal("NVIDIA GeForce RTX 3080 Ti (12 GB); Intel(R) UHD Graphics 750", SystemMetrics.FormatGpuNames(gpus));
        Assert.Equal("32.0.16.1714; 32.0.101.7088", SystemMetrics.FormatGpuDrivers(gpus));
        Assert.Equal(12 * GiB, SystemMetrics.GpuTotalDedicatedBytes(gpus));
        Assert.Equal("GPU information unavailable", SystemMetrics.FormatGpuNames(null));
        Assert.Equal("GPU driver unavailable", SystemMetrics.FormatGpuDrivers(Array.Empty<GpuSnapshot>()));
        Assert.Equal(0, SystemMetrics.GpuTotalDedicatedBytes(null));
    }

    // ----- richer About ---------------------------------------------------------------------------------------

    [Fact]
    public void FormatCpuDetails_ListsCoresThreadsAndBaseSpeed()
    {
        Assert.Equal("8 cores, 16 threads, 3.60 GHz base", SystemMetrics.FormatCpuDetails(8, 16, 3600));
        Assert.Equal("16 threads, 3.60 GHz base", SystemMetrics.FormatCpuDetails(0, 16, 3600));
        Assert.Equal("1 core, 1 thread", SystemMetrics.FormatCpuDetails(1, 1, 0));
        Assert.Equal("CPU details unavailable", SystemMetrics.FormatCpuDetails(0, 0, 0));
    }

    [Fact]
    public void FormatBoard_AndBios_JoinPartsAndFallBack()
    {
        Assert.Equal("Micro-Star International Co., Ltd. · MPG Z590 GAMING EDGE WIFI (MS-7D07)",
            SystemMetrics.FormatBoard("Micro-Star International Co., Ltd.", "MPG Z590 GAMING EDGE WIFI (MS-7D07)"));
        Assert.Equal("MPG Z590", SystemMetrics.FormatBoard("", "MPG Z590"));
        Assert.Equal("MSI", SystemMetrics.FormatBoard("MSI", null));
        Assert.Equal("Motherboard information unavailable", SystemMetrics.FormatBoard(null, "  "));
        Assert.Equal("1.A0 (07/10/2024)", SystemMetrics.FormatBios("1.A0", "07/10/2024"));
        Assert.Equal("1.A0", SystemMetrics.FormatBios("1.A0", ""));
        Assert.Equal("BIOS information unavailable", SystemMetrics.FormatBios(null, null));
    }

    // ----- processes ------------------------------------------------------------------------------------------

    [Fact]
    public void ProcessCpuPercent_IsDeltaOverElapsedOverCores_Clamped()
    {
        var value = SystemMetrics.ProcessCpuPercent(TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(2), 16);
        Assert.Equal(0.5 / 2 / 16 * 100, value, 5); // 1.5625% of all cores
        Assert.Equal(50.0, SystemMetrics.ProcessCpuPercent(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), 1), 5);
        Assert.Equal(100.0, SystemMetrics.ProcessCpuPercent(TimeSpan.FromSeconds(100), TimeSpan.FromSeconds(1), 2));
        Assert.Equal(0.0, SystemMetrics.ProcessCpuPercent(TimeSpan.Zero, TimeSpan.FromSeconds(2), 16));
        Assert.Equal(0.0, SystemMetrics.ProcessCpuPercent(TimeSpan.FromSeconds(-1), TimeSpan.FromSeconds(2), 16));
        Assert.Equal(0.0, SystemMetrics.ProcessCpuPercent(TimeSpan.FromSeconds(1), TimeSpan.Zero, 16));
        Assert.Equal(0.0, SystemMetrics.ProcessCpuPercent(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), 0));
    }

    [Fact]
    public void FormatProcessCpuAndMemory_AreReadable()
    {
        Assert.Equal("12.3%", SystemMetrics.FormatProcessCpu(12.34));
        Assert.Equal("0.0%", SystemMetrics.FormatProcessCpu(-1));
        Assert.Equal("0.0%", SystemMetrics.FormatProcessCpu(double.NaN));
        Assert.Equal("100.0%", SystemMetrics.FormatProcessCpu(120));
        Assert.Equal("512 MB", SystemMetrics.FormatProcessMemory(512L * 1024 * 1024));
        Assert.Equal("0 B", SystemMetrics.FormatProcessMemory(-5));
    }

    // ----- snapshot defaults and injection --------------------------------------------------------------------

    [Fact]
    public void Snapshot_DashboardFieldsDefaultToEmpty_AndAcceptInjectedValues()
    {
        var snapshot = new SystemPageSnapshot(
            CapturedAtLocal: new DateTimeOffset(2026, 12, 21, 17, 30, 0, TimeSpan.FromHours(13)),
            Uptime: TimeSpan.FromHours(2), MemoryUsedBytes: 14 * GiB, MemoryTotalBytes: 32 * GiB,
            DriveName: "C:", DriveReady: true, DriveFreeBytes: 45 * GiB, DriveTotalBytes: 464 * GiB,
            IPv4Addresses: Array.Empty<string>(), BatteryPresent: false, BatteryPercent: null, BatteryOnAc: false,
            ComputerName: "DESKTOP-TEST", OperatingSystem: "Windows", Architecture: "X64", RuntimeVersion: ".NET 8.0",
            AppVersion: "0.32.0", MonitorCount: 2, PrimaryDisplay: "2560 × 1440");
        Assert.Null(snapshot.Drives);
        Assert.Null(snapshot.Gpus);
        Assert.Null(snapshot.Processes);
        Assert.Null(snapshot.GpuUsagePercent);
        Assert.True(snapshot.GpuUsageAvailable);
        Assert.Null(snapshot.GpuMemoryUsedBytes);
        Assert.True(snapshot.GpuMemoryAvailable);
        Assert.Equal(0, snapshot.ProcessCount);
        Assert.False(snapshot.ProcessCpuSampled);
        Assert.Equal("", snapshot.Motherboard);
        Assert.Equal("", snapshot.Bios);
        Assert.Equal("", snapshot.WindowsEdition);
        Assert.Equal(0, snapshot.CpuCores);
        Assert.Equal(0, snapshot.CpuThreads);
        Assert.Equal(0, snapshot.CpuBaseMhz);
        Assert.Equal("Measuring...", SystemMetrics.FormatGpuUsage(snapshot.GpuUsagePercent, snapshot.GpuUsageAvailable));

        var drives = new[] { new DriveSnapshot("C:", "SSD", "Fixed", true, true, 45 * GiB, 464 * GiB) };
        var gpus = new[] { new GpuSnapshot("NVIDIA GeForce RTX 3080 Ti", "32.0.16.1714", 12 * GiB) };
        var processes = new[] { new ProcessSnapshot("chrome", 1234, 7.5, 512L * 1024 * 1024) };
        var full = snapshot with
        {
            Drives = drives, Gpus = gpus, GpuUsagePercent = 23, GpuUsageAvailable = true,
            GpuMemoryUsedBytes = 5 * GiB, GpuMemoryAvailable = true,
            Processes = processes, ProcessCount = 291, ProcessCpuSampled = true,
            Motherboard = "Micro-Star International Co., Ltd. · MPG Z590", Bios = "1.A0 (07/10/2024)",
            WindowsEdition = "Windows 10 Pro 26H2 · build 26300.10251", CpuCores = 8, CpuThreads = 16, CpuBaseMhz = 3600,
        };
        Assert.Single(full.Drives!);
        Assert.Equal("C:  SSD (system) — 45 GB free of 464 GB (90% used) · Fixed", SystemMetrics.FormatDriveRow(full.Drives![0]));
        Assert.Equal("23%", SystemMetrics.FormatGpuUsage(full.GpuUsagePercent, full.GpuUsageAvailable));
        Assert.Equal("5 GB used of 12 GB (42%)", SystemMetrics.FormatGpuMemory(full.GpuMemoryUsedBytes, 12 * GiB));
        Assert.Equal("7.5%", SystemMetrics.FormatProcessCpu(full.Processes![0].CpuPercent));
        Assert.Equal("Windows 10 Pro 26H2 · build 26300.10251", full.WindowsEdition);
        Assert.Equal(8, full.CpuCores);
    }
}
