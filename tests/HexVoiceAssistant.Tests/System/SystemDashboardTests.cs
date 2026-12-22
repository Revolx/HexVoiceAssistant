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

    // ----- 0.33: disk activity, process search/ranking, guarded End task ---------------------------------------

    [Theory]
    [InlineData(0.083, 0)]
    [InlineData(12.4, 12)]
    [InlineData(12.5, 13)]
    [InlineData(150.0, 100)]
    [InlineData(-5.0, 0)]
    public void DiskActivityPercent_ClampsAndRounds(double raw, int expected)
    {
        Assert.Equal(expected, SystemMetrics.DiskActivityPercent(raw));
    }

    [Fact]
    public void DiskActivityPercent_NonFiniteIsUnknown_AndFormatFallsBack()
    {
        Assert.Null(SystemMetrics.DiskActivityPercent(double.NaN));
        Assert.Null(SystemMetrics.DiskActivityPercent(double.PositiveInfinity));
        Assert.Equal("Measuring...", SystemMetrics.FormatDiskActivity(null));
        Assert.Equal("Disk activity unavailable", SystemMetrics.FormatDiskActivity(null, available: false));
        Assert.Equal("37%", SystemMetrics.FormatDiskActivity(37));
        Assert.Equal("100%", SystemMetrics.FormatDiskActivity(150));
        Assert.Equal("0%", SystemMetrics.FormatDiskActivity(-3));
    }

    private static ProcessSnapshot P(string name, int pid, double cpu = 1, long ws = 10 * 1024 * 1024) => new(name, pid, cpu, ws);

    [Fact]
    public void ProcessMatchesQuery_ByNameOrPid_CaseInsensitive()
    {
        Assert.True(SystemMetrics.ProcessMatchesQuery(P("chrome", 1234), "Chrome"));
        Assert.True(SystemMetrics.ProcessMatchesQuery(P("msedge", 1234), "EDGE"));
        Assert.True(SystemMetrics.ProcessMatchesQuery(P("msedge", 1234), "234"));   // PID substring
        Assert.True(SystemMetrics.ProcessMatchesQuery(P("msedge", 1234), "12"));    // numeric matches either
        Assert.True(SystemMetrics.ProcessMatchesQuery(P("msedge", 1234), "pid:1234"));
        Assert.True(SystemMetrics.ProcessMatchesQuery(P("msedge", 1234), "pid 123"));
        Assert.True(SystemMetrics.ProcessMatchesQuery(P("msedge", 1234), "  "));    // empty/blank matches all
        Assert.False(SystemMetrics.ProcessMatchesQuery(P("msedge", 1234), "firefox"));
        Assert.False(SystemMetrics.ProcessMatchesQuery(P("msedge", 1234), "pid:999"));
        Assert.False(SystemMetrics.ProcessMatchesQuery(P("123-notepad", 4321), "pid 123")); // PID-only syntax
    }

    [Fact]
    public void FilterProcesses_FiltersAllRowsAndPreservesOrder_EmptyQueryReturnsInput()
    {
        var all = new[] { P("alpha", 100), P("beta", 200), P("alpha-helper", 300), P("gamma", 400) };
        Assert.Empty(SystemMetrics.FilterProcesses(null, "a"));
        Assert.Same(all, SystemMetrics.FilterProcesses(all, null));
        Assert.Same(all, SystemMetrics.FilterProcesses(all, "  "));
        Assert.Equal(new[] { "alpha", "alpha-helper" }, SystemMetrics.FilterProcesses(all, "ALPHA").Select(p => p.Name));
        Assert.Equal(new[] { "beta" }, SystemMetrics.FilterProcesses(all, "20").Select(p => p.Name));
        Assert.Equal(new[] { "alpha-helper" }, SystemMetrics.FilterProcesses(all, "300").Select(p => p.Name));
        Assert.Empty(SystemMetrics.FilterProcesses(all, "zzz"));
    }

    [Fact]
    public void RankProcesses_SortsByCpuOrMemory_AndTakesN()
    {
        var all = new[]
        {
            P("low", 1, cpu: 1, ws: 100), P("cpuTop", 2, cpu: 30, ws: 10), P("memTop", 3, cpu: 2, ws: 900),
            P("cpuTie", 4, cpu: 30, ws: 500), P("mid", 5, cpu: 10, ws: 300),
        };
        // Equal CPU: the larger working set (cpuTie, 500) sorts before cpuTop (10) as the tie-breaker.
        Assert.Equal(new[] { "cpuTie", "cpuTop" }, SystemMetrics.RankProcesses(all, byMemory: false, take: 2).Select(p => p.Name));
        Assert.Equal(new[] { "memTop", "cpuTie", "mid" }, SystemMetrics.RankProcesses(all, byMemory: true, take: 3).Select(p => p.Name));
        Assert.Empty(SystemMetrics.RankProcesses(null, false, 12));
        Assert.Empty(SystemMetrics.RankProcesses(all, false, 0));
    }

    [Fact]
    public void SelectTopProcesses_FiltersAllProcessesBeforeTop12Selection()
    {
        // 15 matching rows plus 40 unrelated: the top 12 *within matches* must be chosen, not from a pre-cut top list.
        var all = new List<ProcessSnapshot>();
        for (var i = 0; i < 40; i++) all.Add(P("other" + i, 1000 + i, cpu: 90 - i * 0.1, ws: 1));
        for (var i = 0; i < 15; i++) all.Add(P("HexVoiceProcTest" + i, 5000 + i, cpu: i, ws: 1000 + i));
        var top = SystemMetrics.SelectTopProcesses(all, "hexvoiceproc", byMemory: false, take: 12);
        Assert.Equal(12, top.Count);
        Assert.All(top, p => Assert.StartsWith("HexVoiceProcTest", p.Name));
        Assert.Equal("HexVoiceProcTest14", top[0].Name);
        Assert.Equal("HexVoiceProcTest3", top[11].Name);
        var byMem = SystemMetrics.SelectTopProcesses(all, "hexvoiceproc", byMemory: true, take: 3);
        Assert.Equal(3, byMem.Count);
        Assert.Equal("HexVoiceProcTest14", byMem[0].Name);
        Assert.Equal("HexVoiceProcTest13", byMem[1].Name);
        Assert.Empty(SystemMetrics.SelectTopProcesses(all, "no-such-process", false, 12));
    }

    [Fact]
    public void SanitizeProcessName_AndDisplayName_AreLogAndDialogSafe()
    {
        Assert.Equal("HexVoiceProcTest", SystemMetrics.SanitizeProcessName("HexVoiceProcTest"));
        Assert.Equal("a_b_c", SystemMetrics.SanitizeProcessName("a b\tc"));
        Assert.Equal("unknown", SystemMetrics.SanitizeProcessName("   "));
        Assert.Equal(60, SystemMetrics.SanitizeProcessName(new string('x', 100)).Length);
        Assert.Equal("msedge", SystemMetrics.ProcessDisplayName("  msedge  "));
        Assert.Equal("process", SystemMetrics.ProcessDisplayName(null));
        Assert.Equal("ab", SystemMetrics.ProcessDisplayName("a\u0001b"));
    }

    [Fact]
    public void ProcessEndGuard_RefusesOwnApp_SystemPids_ProtectedNames_AndSession0()
    {
        Assert.Equal("own_app", SystemMetrics.ProcessEndGuardReason(4242, "HexVoiceAssistant", 1, ownPid: 4242));
        Assert.Equal("system_pid", SystemMetrics.ProcessEndGuardReason(0, "Idle", 0, ownPid: 4242));
        Assert.Equal("system_pid", SystemMetrics.ProcessEndGuardReason(4, "System", 0, ownPid: 4242));
        foreach (var name in new[] { "Idle", "System", "Registry", "smss", "csrss", "wininit", "services", "lsass", "winlogon" })
            Assert.Equal("protected", SystemMetrics.ProcessEndGuardReason(100, name, 1, ownPid: 4242));
        Assert.Equal("protected", SystemMetrics.ProcessEndGuardReason(100, "WINLOGON", 1, ownPid: 4242));
        Assert.Equal("protected", SystemMetrics.ProcessEndGuardReason(100, "someService", 0, ownPid: 4242));
        Assert.Null(SystemMetrics.ProcessEndGuardReason(100, "msedge", 1, ownPid: 4242));
        Assert.Null(SystemMetrics.ProcessEndGuardReason(100, "HexVoiceProcTest", 1, ownPid: 4242));
    }

    [Fact]
    public void ProcessEndFormatters_UseSafeNameAndReadableConfirmation()
    {
        Assert.Equal("End msedge (PID 1234)? Unsaved work may be lost.", SystemMetrics.FormatProcessEndConfirmation("msedge", 1234));
        Assert.Equal("PROCESS_ENDED name=msedge pid=1234", SystemMetrics.FormatProcessEndedLog("msedge", 1234));
        Assert.Equal("PROCESS_END_DRY_RUN name=HexVoiceProcTest pid=77", SystemMetrics.FormatProcessEndDryRunLog("HexVoiceProcTest", 77));
        Assert.Equal("PROCESS_END_FAILED reason=protected", SystemMetrics.FormatProcessEndFailedLog("protected"));
        Assert.Equal("PROCESS_END_FAILED reason=unknown", SystemMetrics.FormatProcessEndFailedLog("  "));
        Assert.Contains("Can't end Hex Voice Assistant", SystemMetrics.ProcessEndFailureText("own_app", "HexVoiceAssistant", 1));
        Assert.Contains("protected", SystemMetrics.ProcessEndFailureText("protected", "winlogon", 1));
        Assert.Contains("already exited", SystemMetrics.ProcessEndFailureText("already_exited", "msedge", 5));
        Assert.Contains("Access denied", SystemMetrics.ProcessEndFailureText("access_denied", "msedge", 5));
    }

    [Fact]
    public void AttemptEndProcess_DryRun_LogsAndNeverCallsKill()
    {
        var kills = new List<int>();
        var attempt = SystemMetrics.AttemptEndProcess(900, "HexVoiceProcTest", 100,
            pid => new ProcessEndProbe(true, "HexVoiceProcTest", 1), pid => kills.Add(pid), dryRun: true);
        Assert.True(attempt.Success);
        Assert.True(attempt.DryRun);
        Assert.Equal("PROCESS_END_DRY_RUN name=HexVoiceProcTest pid=900", attempt.LogLine);
        Assert.Empty(kills);
    }

    [Fact]
    public void AttemptEndProcess_Success_CallsKillOnce_AndLogsProcessEnded()
    {
        var kills = new List<int>();
        var attempt = SystemMetrics.AttemptEndProcess(900, "HexVoiceProcTest", 100,
            pid => new ProcessEndProbe(true, "HexVoiceProcTest", 1), pid => kills.Add(pid), dryRun: false);
        Assert.True(attempt.Success);
        Assert.False(attempt.DryRun);
        Assert.Equal(new[] { 900 }, kills);
        Assert.Equal("PROCESS_ENDED name=HexVoiceProcTest pid=900", attempt.LogLine);
    }

    [Fact]
    public void AttemptEndProcess_GuardsAndStaleRefusals_NeverCallKill()
    {
        var kills = 0;
        void Kill(int pid) => kills++;
        Assert.Equal("own_app", SystemMetrics.AttemptEndProcess(100, "HexVoiceAssistant", 100, _ => new ProcessEndProbe(true, "HexVoiceAssistant", 1), Kill, false).FailureReason);
        Assert.Equal("system_pid", SystemMetrics.AttemptEndProcess(4, "System", 100, _ => new ProcessEndProbe(true, "System", 0), Kill, false).FailureReason);
        Assert.Equal("protected", SystemMetrics.AttemptEndProcess(50, "winlogon", 100, _ => new ProcessEndProbe(true, "winlogon", 1), Kill, false).FailureReason);
        Assert.Equal("protected", SystemMetrics.AttemptEndProcess(50, "someService", 100, _ => new ProcessEndProbe(true, "someService", 0), Kill, false).FailureReason);
        var stale = SystemMetrics.AttemptEndProcess(50, "msedge", 100, _ => new ProcessEndProbe(true, "notepad", 1), Kill, false);
        Assert.Equal("stale", stale.FailureReason);
        Assert.Equal("PROCESS_END_FAILED reason=stale", stale.LogLine);
        Assert.Equal("already_exited", SystemMetrics.AttemptEndProcess(50, "msedge", 100, _ => new ProcessEndProbe(false, null, -1), Kill, false).FailureReason);
        Assert.Equal("already_exited", SystemMetrics.AttemptEndProcess(50, "msedge", 100, _ => throw new InvalidOperationException("gone"), Kill, false).FailureReason);
        Assert.Equal(0, kills);
    }

    [Fact]
    public void AttemptEndProcess_KillFailures_MapToShortReasons()
    {
        static ProcessEndProbe Alive(int pid) => new(true, "msedge", 1);
        Assert.Equal("access_denied", SystemMetrics.AttemptEndProcess(50, "msedge", 100, Alive, _ => throw new UnauthorizedAccessException(), false).FailureReason);
        Assert.Equal("access_denied", SystemMetrics.AttemptEndProcess(50, "msedge", 100, Alive, _ => throw new System.ComponentModel.Win32Exception(5), false).FailureReason);
        Assert.Equal("kill_failed", SystemMetrics.AttemptEndProcess(50, "msedge", 100, Alive, _ => throw new System.ComponentModel.Win32Exception(87), false).FailureReason);
        Assert.Equal("already_exited", SystemMetrics.AttemptEndProcess(50, "msedge", 100, Alive, _ => throw new InvalidOperationException(), false).FailureReason);
        Assert.Equal("kill_failed", SystemMetrics.AttemptEndProcess(50, "msedge", 100, Alive, _ => throw new Exception("boom"), false).FailureReason);
        var failed = SystemMetrics.AttemptEndProcess(50, "msedge", 100, Alive, _ => throw new UnauthorizedAccessException(), false);
        Assert.False(failed.Success);
        Assert.Equal("PROCESS_END_FAILED reason=access_denied", failed.LogLine);
    }

    [Fact]
    public void Snapshot_033FieldsDefaultToEmpty_AndAcceptInjectedDiskAndAllProcesses()
    {
        var snapshot = new SystemPageSnapshot(
            CapturedAtLocal: new DateTimeOffset(2026, 12, 21, 18, 30, 0, TimeSpan.FromHours(13)),
            Uptime: TimeSpan.FromHours(3), MemoryUsedBytes: 14 * GiB, MemoryTotalBytes: 32 * GiB,
            DriveName: "C:", DriveReady: true, DriveFreeBytes: 45 * GiB, DriveTotalBytes: 464 * GiB,
            IPv4Addresses: Array.Empty<string>(), BatteryPresent: false, BatteryPercent: null, BatteryOnAc: false,
            ComputerName: "DESKTOP-TEST", OperatingSystem: "Windows", Architecture: "X64", RuntimeVersion: ".NET 8.0",
            AppVersion: "0.33.0", MonitorCount: 2, PrimaryDisplay: "2560 × 1440");
        Assert.Null(snapshot.AllProcesses);
        Assert.Null(snapshot.DiskActivityPercent);
        Assert.True(snapshot.DiskActivityAvailable);
        Assert.Equal("Measuring...", SystemMetrics.FormatDiskActivity(snapshot.DiskActivityPercent, snapshot.DiskActivityAvailable));
        var all = new[] { P("chrome", 1234), P("notepad", 4321) };
        var full = snapshot with { AllProcesses = all, DiskActivityPercent = 18, DiskActivityAvailable = true };
        Assert.Same(all, full.AllProcesses);
        Assert.Equal("18%", SystemMetrics.FormatDiskActivity(full.DiskActivityPercent, full.DiskActivityAvailable));
        Assert.Equal(2, SystemMetrics.FilterProcesses(full.AllProcesses, "e").Count);
        Assert.Equal("notepad", SystemMetrics.FilterProcesses(full.AllProcesses, "note").Single().Name);
        var unavailable = snapshot with { DiskActivityAvailable = false };
        Assert.Equal("Disk activity unavailable", SystemMetrics.FormatDiskActivity(unavailable.DiskActivityPercent, unavailable.DiskActivityAvailable));
    }

    // ----- 0.34: per-core CPU helpers, KPI status, process summary, specs summary, 2 Hz summaries -----

    [Theory]
    [InlineData(88, 100, 0, 12)]      // kernel includes idle: (100-88)/100 = 12%
    [InlineData(0, 50, 50, 100)]      // all busy
    [InlineData(100, 100, 0, 0)]      // all idle
    [InlineData(10, 12, 8, 50)]       // total 20, busy 10
    [InlineData(175, 200, 0, 13)]     // 12.5% -> 13
    [InlineData(2, 3, 0, 33)]         // 33.33% -> 33
    [InlineData(1, 3, 0, 67)]         // 66.67% -> 67
    public void CoreUsageFromDeltas_UsesSameBusyFormulaAsAggregate_AndRounds(long idle, long kernel, long user, int expected)
    {
        Assert.Equal(expected, SystemMetrics.CoreUsageFromDeltas(idle, kernel, user));
    }

    [Fact]
    public void CoreUsageFromDeltas_NegativeOrEmptyDeltasAreZero()
    {
        Assert.Equal(0, SystemMetrics.CoreUsageFromDeltas(-1, 100, 0));
        Assert.Equal(0, SystemMetrics.CoreUsageFromDeltas(10, -2, 0));
        Assert.Equal(0, SystemMetrics.CoreUsageFromDeltas(10, 100, -1));
        Assert.Equal(0, SystemMetrics.CoreUsageFromDeltas(0, 0, 0));
    }

    [Fact]
    public void CoreAverage_AveragesClampedReadingsOrReturnsNull()
    {
        Assert.Null(SystemMetrics.CoreAverage(null));
        Assert.Null(SystemMetrics.CoreAverage(Array.Empty<int>()));
        Assert.Equal(20, SystemMetrics.CoreAverage(new[] { 10, 20, 30 }));
        Assert.Equal(10, SystemMetrics.CoreAverage(new[] { 10, 10, 11 }));
        Assert.Equal(50, SystemMetrics.CoreAverage(new[] { 150, -5 })); // 100 + 0 -> 50
    }

    [Fact]
    public void FormatCoreSummary_ShowsCountAverageMinAndMax_OrUnavailable()
    {
        Assert.Equal("Per-core usage unavailable", SystemMetrics.FormatCoreSummary(null));
        Assert.Equal("Per-core usage unavailable", SystemMetrics.FormatCoreSummary(Array.Empty<int>()));
        var sixteen = new int[16];
        for (var i = 0; i < 16; i++) sixteen[i] = i * 6; // 0..90 -> avg 45
        Assert.Equal("16 logical processors · avg 45% · min 0% · max 90%", SystemMetrics.FormatCoreSummary(sixteen));
        Assert.Equal("3 logical processors · avg 20% · min 10% · max 30%", SystemMetrics.FormatCoreSummary(new[] { 10, 20, 30 }));
        Assert.Equal("1 logical processor · avg 42% · min 42% · max 42%", SystemMetrics.FormatCoreSummary(new[] { 42 }));
        Assert.Equal("2 logical processors · avg 10.5% · min 10% · max 11%", SystemMetrics.FormatCoreSummary(new[] { 10, 11 }));
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(39, 0)]
    [InlineData(40, 1)]
    [InlineData(74, 1)]
    [InlineData(75, 2)]
    [InlineData(100, 2)]
    public void CoreHeatLevel_UsesCalmWarmHotBands(int percent, int expected)
    {
        Assert.Equal(expected, SystemMetrics.CoreHeatLevel(percent));
    }

    [Fact]
    public void UsageStatus_IsNormalBelow65_HighAtOrAbove_OrMeasuringUnavailable()
    {
        Assert.Equal("Measuring...", SystemMetrics.UsageStatus(null));
        Assert.Equal("Unavailable", SystemMetrics.UsageStatus(null, available: false));
        Assert.Equal("Unavailable", SystemMetrics.UsageStatus(99, available: false));
        Assert.Equal("Normal", SystemMetrics.UsageStatus(0));
        Assert.Equal("Normal", SystemMetrics.UsageStatus(64));
        Assert.Equal("High", SystemMetrics.UsageStatus(65));
        Assert.Equal("High", SystemMetrics.UsageStatus(100));
    }

    [Fact]
    public void FormatProcessSummary_ShowsCountsThreadsCpuAndMemory()
    {
        var text = SystemMetrics.FormatProcessSummary(190, 2345, 23.44, 12 * 1024L * 1024 * 1024 + 400L * 1024 * 1024);
        Assert.Equal("190 processes · 2,345 threads · 23.4% CPU · 12.4 GB memory", text);
        var clamped = SystemMetrics.FormatProcessSummary(-1, -5, 120, -1);
        Assert.Equal("0 processes · 0 threads · 100.0% CPU · 0 B memory", clamped);
        Assert.Equal("5 processes · 10 threads · 0.0% CPU · 1 GB memory", SystemMetrics.FormatProcessSummary(5, 10, double.NaN, 1024L * 1024 * 1024));
    }

    [Fact]
    public void ShortCpuName_AndShortWindowsEdition_AreCompactForSpecsSummary()
    {
        Assert.Equal("11th Gen Intel Core i7-11700K", SystemMetrics.ShortCpuName("11th Gen Intel(R) Core(TM) i7-11700K @ 3.60GHz"));
        Assert.Equal("AMD Ryzen 7 5800X 8-Core Processor", SystemMetrics.ShortCpuName("AMD Ryzen 7 5800X 8-Core Processor"));
        Assert.Equal("CPU", SystemMetrics.ShortCpuName("  "));
        Assert.Equal("Windows 10 Pro 26H2", SystemMetrics.ShortWindowsEdition("Windows 10 Pro 26H2 · build 26300.10251"));
        Assert.Equal("Windows 11 Pro", SystemMetrics.ShortWindowsEdition("Windows 11 Pro"));
        Assert.Equal("Windows", SystemMetrics.ShortWindowsEdition(null));
    }

    [Fact]
    public void FormatSpecsSummary_JoinsOsCpuRamAndPrimaryGpu_OmittingUnknownParts()
    {
        var gpus = new[]
        {
            new GpuSnapshot("NVIDIA GeForce RTX 3080 Ti", "32.0.16.1714", 12 * GiB),
            new GpuSnapshot("Intel(R) UHD Graphics 750", "32.0.101.7088", 0),
        };
        Assert.Equal("Windows 10 Pro 26H2 · 11th Gen Intel Core i7-11700K · 31.8 GB RAM · NVIDIA GeForce RTX 3080 Ti",
            SystemMetrics.FormatSpecsSummary("Windows 10 Pro 26H2 · build 26300.10251", "11th Gen Intel(R) Core(TM) i7-11700K @ 3.60GHz", (long)(31.8 * GiB), gpus));
        Assert.Equal("Windows 11 Pro · Intel Core i5", SystemMetrics.FormatSpecsSummary("Windows 11 Pro", "Intel Core i5", 0, null));
        Assert.Equal("Windows · CPU · 16 GB RAM", SystemMetrics.FormatSpecsSummary(null, null, 16 * GiB, Array.Empty<GpuSnapshot>()));
    }

    [Fact]
    public void FormatHistorySummary_At2Hz_ReportsSecondsFromHalfSecondSamples()
    {
        var history = new SystemHistory(120);
        for (var i = 0; i < 120; i++) history.Add(i % 100);
        var summary = SystemMetrics.FormatHistorySummary(history, "%", 0.5);
        Assert.EndsWith("last 60 s", summary);
        var shortHistory = new SystemHistory(120);
        shortHistory.Add(10); shortHistory.Add(20); shortHistory.Add(30); shortHistory.Add(40);
        Assert.Equal("avg 25% · min 10% · max 40% · last 2 s", SystemMetrics.FormatHistorySummary(shortHistory, "%", 0.5));
        // Default remains 1 Hz for older callers/tests.
        Assert.EndsWith("last 4 s", SystemMetrics.FormatHistorySummary(shortHistory));
    }

    [Fact]
    public void ProcessSnapshot_ThreadCountDefaultsToZero_AndIsCarriedByFiltering()
    {
        var noThreads = new ProcessSnapshot("legacy", 10, 1, 1024);
        Assert.Equal(0, noThreads.ThreadCount);
        var withThreads = new ProcessSnapshot("browser", 20, 2, 4096, 37);
        Assert.Equal(37, withThreads.ThreadCount);
        var all = new[] { noThreads, withThreads };
        Assert.Same(withThreads, SystemMetrics.FilterProcesses(all, "browser").Single());
        Assert.Equal(37, SystemMetrics.SelectTopProcesses(all, null, byMemory: true, take: 2)[0].ThreadCount);
    }

    [Fact]
    public void Snapshot_034FieldsDefaultAndAcceptInjectedCoresAndProcessTotals()
    {
        var snapshot = new SystemPageSnapshot(
            CapturedAtLocal: new DateTimeOffset(2026, 12, 21, 20, 30, 0, TimeSpan.FromHours(13)),
            Uptime: TimeSpan.FromHours(4), MemoryUsedBytes: 14 * GiB, MemoryTotalBytes: 32 * GiB,
            DriveName: "C:", DriveReady: true, DriveFreeBytes: 45 * GiB, DriveTotalBytes: 464 * GiB,
            IPv4Addresses: Array.Empty<string>(), BatteryPresent: false, BatteryPercent: null, BatteryOnAc: false,
            ComputerName: "DESKTOP-TEST", OperatingSystem: "Windows", Architecture: "X64", RuntimeVersion: ".NET 8.0",
            AppVersion: "0.34.0", MonitorCount: 2, PrimaryDisplay: "2560 × 1440");
        Assert.Null(snapshot.CoreUsagePercent);
        Assert.True(snapshot.CoreUsageAvailable);
        Assert.Equal(0, snapshot.ProcessThreadCount);
        Assert.Equal(0, snapshot.ProcessTotalCpuPercent);
        Assert.Equal(0, snapshot.ProcessTotalMemoryBytes);
        var cores = Enumerable.Repeat(25, 16).ToList();
        var full = snapshot with
        {
            CoreUsagePercent = cores, CoreUsageAvailable = true,
            ProcessThreadCount = 4200, ProcessTotalCpuPercent = 21.5, ProcessTotalMemoryBytes = 21 * GiB,
        };
        Assert.Equal(16, full.CoreUsagePercent!.Count);
        Assert.Equal(25, SystemMetrics.CoreAverage(full.CoreUsagePercent));
        Assert.Equal("16 logical processors · avg 25% · min 25% · max 25%", SystemMetrics.FormatCoreSummary(full.CoreUsagePercent));
        Assert.Equal(21.5, full.ProcessTotalCpuPercent);
        Assert.Equal(4200, full.ProcessThreadCount);
        var unavailable = snapshot with { CoreUsageAvailable = false };
        Assert.False(unavailable.CoreUsageAvailable);
    }
}
