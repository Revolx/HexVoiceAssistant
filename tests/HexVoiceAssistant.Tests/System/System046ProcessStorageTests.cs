using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.46 System page: process sort modes (By Memory label, new By Graphics, fixed alphabetical by name), per-process
/// GPU cell formatting with fallbacks, and SSD/HDD media-type detection helpers. Pure rules only; the UI harness
/// system_page_run drives the real controls and local GPU/disk readings.
/// </summary>
public class System046ProcessStorageTests
{
    private static ProcessSnapshot P(string name, int pid, double cpu = 1, long ws = 10 * 1024 * 1024,
        double? gpu = null, long? gpuMem = null) => new(name, pid, cpu, ws, 0, gpu, gpuMem);

    [Fact]
    public void ProcessSortMode_HasCpuMemoryGraphicsAndName()
    {
        Assert.Equal(new[] { "Cpu", "Memory", "Graphics", "Name" }, Enum.GetNames<SystemProcessSortMode>());
        Assert.Equal(4, Enum.GetValues<SystemProcessSortMode>().Length);
    }

    [Fact]
    public void RankProcesses_FixedByName_IsCaseInsensitiveAlphabetical_IgnoresMetricValues()
    {
        var all = new[]
        {
            P("zeta", 1, cpu: 90, ws: 900),
            P("Alpha", 2, cpu: 1, ws: 1),
            P("charlie", 3, cpu: 50, ws: 50),
            P("Bravo", 4, cpu: 20, ws: 20),
            P("alpha", 5, cpu: 0, ws: 0),
        };

        var ordered = SystemMetrics.RankProcesses(all, SystemProcessSortMode.Name, 5);

        // Case-insensitive name order; equal names (Alpha/alpha) fall back to PID (2 before 5).
        Assert.Equal(new[] { "Alpha", "alpha", "Bravo", "charlie", "zeta" }, ordered.Select(p => p.Name));
        Assert.Equal(new[] { "Alpha", "alpha", "Bravo" }, SystemMetrics.RankProcesses(all, SystemProcessSortMode.Name, 3).Select(p => p.Name));
        // The alphabetical order does not depend on CPU/memory/GPU values, so rows stay put while values update.
        var changedValues = all.Select(p => p with { CpuPercent = 0, WorkingSetBytes = 0, GpuPercent = 0, GpuMemoryBytes = 0 }).ToArray();
        Assert.Equal(ordered.Select(p => p.Name), SystemMetrics.RankProcesses(changedValues, SystemProcessSortMode.Name, 5).Select(p => p.Name));
    }

    [Fact]
    public void RankProcesses_ByGraphics_PrefersGpuUsage_ThenGpuMemory_ThenCpu()
    {
        var all = new[]
        {
            P("gpuMemTie", 1, cpu: 1, gpu: 40, gpuMem: 600),
            P("gpuLow", 2, cpu: 2, gpu: 5, gpuMem: 9000),
            P("gpuTop", 3, cpu: 1, gpu: 40, gpuMem: 500),
            P("gpuNone", 4, cpu: 90, gpu: null, gpuMem: null),
            P("cpuHeavy", 5, cpu: 80, gpu: 0, gpuMem: 0),
        };

        var ordered = SystemMetrics.RankProcesses(all, SystemProcessSortMode.Graphics, 5);

        // 40% ties break by GPU memory (600 before 500); then 5%; then 0% (above processes with no reading); no GPU
        // reading at all sorts last even though its CPU is highest.
        Assert.Equal(new[] { "gpuMemTie", "gpuTop", "gpuLow", "cpuHeavy", "gpuNone" }, ordered.Select(p => p.Name));
        Assert.Equal(new[] { "gpuMemTie", "gpuTop" }, SystemMetrics.RankProcesses(all, SystemProcessSortMode.Graphics, 2).Select(p => p.Name));
        Assert.Empty(SystemMetrics.RankProcesses(null, SystemProcessSortMode.Graphics, 12));
        Assert.Empty(SystemMetrics.RankProcesses(all, SystemProcessSortMode.Graphics, 0));
    }

    [Fact]
    public void RankProcesses_ByGraphics_FallsBackToGpuMemory_WhenUsageIsUnavailable()
    {
        // Only GPU memory readings exist (GPU Engine counters missing): order by GPU memory, not CPU.
        var all = new[]
        {
            P("cpuHigh", 1, cpu: 90, gpu: null, gpuMem: 100),
            P("gpuMemTop", 2, cpu: 1, gpu: null, gpuMem: 900),
            P("gpuMemMid", 3, cpu: 50, gpu: null, gpuMem: 500),
        };
        Assert.Equal(new[] { "gpuMemTop", "gpuMemMid", "cpuHigh" },
            SystemMetrics.RankProcesses(all, SystemProcessSortMode.Graphics, 3).Select(p => p.Name));
    }

    [Fact]
    public void RankProcesses_ByGraphics_FallsBackToCpuOrder_WhenNoGpuDataIsAvailable()
    {
        var all = new[]
        {
            P("low", 1, cpu: 1, ws: 100),
            P("cpuTop", 2, cpu: 30, ws: 10),
            P("memTop", 3, cpu: 2, ws: 900),
            P("cpuTie", 4, cpu: 30, ws: 500),
            P("mid", 5, cpu: 10, ws: 300),
        };
        Assert.False(SystemMetrics.HasProcessGpuData(all));
        var graphics = SystemMetrics.RankProcesses(all, SystemProcessSortMode.Graphics, 5).Select(p => p.Name);
        var cpu = SystemMetrics.RankProcesses(all, SystemProcessSortMode.Cpu, 5).Select(p => p.Name);
        Assert.Equal(cpu, graphics);
        Assert.Equal(new[] { "cpuTie", "cpuTop", "mid", "memTop", "low" }, graphics);
    }

    [Fact]
    public void HasProcessGpuData_IsTrueWhenAnyRowHasUsageOrMemory()
    {
        Assert.False(SystemMetrics.HasProcessGpuData(null));
        Assert.False(SystemMetrics.HasProcessGpuData(Array.Empty<ProcessSnapshot>()));
        Assert.False(SystemMetrics.HasProcessGpuData(new[] { P("a", 1), P("b", 2) }));
        Assert.True(SystemMetrics.HasProcessGpuData(new[] { P("a", 1), P("b", 2, gpu: 0) }));
        Assert.True(SystemMetrics.HasProcessGpuData(new[] { P("a", 1), P("b", 2, gpuMem: 0) }));
    }

    [Fact]
    public void ProcessGpuCell_ShowsUsageThenMemoryThenDash_WithMetricSpecificAccessibleName()
    {
        var usage = P("browser", 1, gpu: 12.34, gpuMem: 512L * 1024 * 1024);
        Assert.Equal("12.3% GPU", SystemMetrics.FormatProcessGpuCell(usage));
        Assert.Equal("GPU usage 12.3%", SystemMetrics.ProcessGpuAccessibleName(usage));

        var memoryOnly = P("browser", 2, gpu: null, gpuMem: 512L * 1024 * 1024);
        Assert.Equal("512 MB GPU", SystemMetrics.FormatProcessGpuCell(memoryOnly));
        Assert.Equal("GPU memory 512 MB", SystemMetrics.ProcessGpuAccessibleName(memoryOnly));

        var none = P("browser", 3);
        Assert.Equal("—", SystemMetrics.FormatProcessGpuCell(none));
        Assert.Equal("GPU usage unavailable", SystemMetrics.ProcessGpuAccessibleName(none));
    }

    [Fact]
    public void ProcessGpuFormatters_ClampAndTreatInvalidAsUnavailable()
    {
        Assert.Equal("0.0%", SystemMetrics.FormatProcessGpu(0));
        Assert.Equal("100.0%", SystemMetrics.FormatProcessGpu(120));
        Assert.Equal("—", SystemMetrics.FormatProcessGpu(null));
        Assert.Equal("—", SystemMetrics.FormatProcessGpu(double.NaN));
        Assert.Equal("—", SystemMetrics.FormatProcessGpu(-1));
        Assert.Equal("—", SystemMetrics.FormatProcessGpuMemory(null));
        Assert.Equal("—", SystemMetrics.FormatProcessGpuMemory(-1));
        Assert.Equal("1.5 GB", SystemMetrics.FormatProcessGpuMemory((long)(1.5 * 1024 * 1024 * 1024)));
    }

    [Fact]
    public void ProcessSnapshot_NewGpuFields_DefaultToNullAndRoundTrip()
    {
        var legacy = new ProcessSnapshot("legacy", 10, 1, 1024);
        Assert.Null(legacy.GpuPercent);
        Assert.Null(legacy.GpuMemoryBytes);
        Assert.Equal(0, legacy.ThreadCount);
        var full = new ProcessSnapshot("browser", 20, 2, 4096, 37, 8.5, 123456789);
        Assert.Equal(8.5, full.GpuPercent);
        Assert.Equal(123456789, full.GpuMemoryBytes);
        Assert.Equal(37, full.ThreadCount);
    }

    [Fact]
    public void TryParsePidFromGpuInstance_ReadsPidPrefix_AndRejectsOtherNames()
    {
        Assert.True(SystemPageProvider.TryParsePidFromGpuInstance("pid_10588_luid_0x00000000_0x0001db28_phys_0_eng_0_engtype_3d", out var pid));
        Assert.Equal(10588, pid);
        Assert.True(SystemPageProvider.TryParsePidFromGpuInstance("pid_42_luid_0x0_phys_0", out var small));
        Assert.Equal(42, small);
        Assert.False(SystemPageProvider.TryParsePidFromGpuInstance("pid__luid_0", out _));
        Assert.False(SystemPageProvider.TryParsePidFromGpuInstance("pid_abc_luid_0", out _));
        Assert.False(SystemPageProvider.TryParsePidFromGpuInstance("other_12", out _));
        Assert.False(SystemPageProvider.TryParsePidFromGpuInstance(null, out _));
        Assert.False(SystemPageProvider.TryParsePidFromGpuInstance("", out _));
    }

    [Fact]
    public void DriveMediaType_FromSeekPenalty_MapsNoSeekToSsdAndSeekToHdd()
    {
        Assert.Equal("SSD", DriveMediaType.FromSeekPenalty(false));
        Assert.Equal("HDD", DriveMediaType.FromSeekPenalty(true));
        Assert.Equal("Unknown", DriveMediaType.FromSeekPenalty(null));
    }

    [Fact]
    public void DriveMediaType_Normalize_OnlyAcceptsSsdOrHdd_ElseUnknown()
    {
        Assert.Equal("SSD", DriveMediaType.Normalize("SSD"));
        Assert.Equal("SSD", DriveMediaType.Normalize(" ssd "));
        Assert.Equal("HDD", DriveMediaType.Normalize("HDD"));
        Assert.Equal("HDD", DriveMediaType.Normalize("hdd"));
        Assert.Equal("Unknown", DriveMediaType.Normalize(null));
        Assert.Equal("Unknown", DriveMediaType.Normalize(""));
        Assert.Equal("Unknown", DriveMediaType.Normalize("NVMe"));
        Assert.Equal("Unknown", DriveMediaType.Normalize("Fixed"));
    }

    [Fact]
    public void DriveMediaType_Detect_NonLocalDriveTypesAreUnknownWithoutIo()
    {
        Assert.Equal("Unknown", DriveMediaType.Detect("F:", DriveType.Network));
        Assert.Equal("Unknown", DriveMediaType.Detect("Z:", DriveType.CDRom));
        Assert.Equal("Unknown", DriveMediaType.Detect("R:", DriveType.Ram));
        Assert.Equal("Unknown", DriveMediaType.Detect("", DriveType.Fixed));
    }

    [Fact]
    public void DriveSnapshot_MediaType_DefaultsToUnknown_AndAcceptsValues()
    {
        var legacy = new DriveSnapshot("C:", "Windows", "Fixed", true, true, 1, 2);
        Assert.Equal("Unknown", legacy.MediaType);
        var ssd = legacy with { MediaType = "SSD" };
        Assert.Equal("SSD", ssd.MediaType);
        var hdd = new DriveSnapshot("D:", "Data", "Fixed", false, true, 3, 4, "HDD");
        Assert.Equal("HDD", hdd.MediaType);
        Assert.Equal("SSD", DriveMediaType.Normalize(ssd.MediaType));
        Assert.Equal("Unknown", DriveMediaType.Normalize(legacy.MediaType));
    }
}
