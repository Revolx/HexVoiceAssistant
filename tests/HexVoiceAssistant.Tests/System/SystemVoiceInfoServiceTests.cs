using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SystemVoiceInfoServiceTests
{
    private const long MiB = 1024L * 1024L;
    private const long GiB = 1024L * MiB;
    private const long TiB = 1024L * GiB;

    private sealed class Probe
    {
        public int CaptureCalls;
        public List<TimeSpan> Delays { get; } = new();
        public SystemVoiceInfoService Service = null!;
    }

    private static SystemPageSnapshot Snap(
        IReadOnlyList<GpuSnapshot>? gpus = null,
        int? gpuUsage = null,
        bool gpuUsageAvailable = true,
        long? gpuMemoryUsed = null,
        bool gpuMemoryAvailable = true,
        IReadOnlyList<ProcessSnapshot>? processes = null,
        int processCount = 0,
        IReadOnlyList<DriveSnapshot>? drives = null,
        long memoryUsed = 0,
        long memoryTotal = 0,
        string motherboard = "")
    {
        return new SystemPageSnapshot(
            CapturedAtLocal: DateTimeOffset.Now,
            Uptime: TimeSpan.FromMinutes(5),
            MemoryUsedBytes: memoryUsed,
            MemoryTotalBytes: memoryTotal,
            DriveName: "C:",
            DriveReady: true,
            DriveFreeBytes: 0,
            DriveTotalBytes: 0,
            IPv4Addresses: Array.Empty<string>(),
            BatteryPresent: false,
            BatteryPercent: null,
            BatteryOnAc: false,
            ComputerName: "PC",
            OperatingSystem: "Windows",
            Architecture: "X64",
            RuntimeVersion: ".NET",
            AppVersion: "0.33.0",
            MonitorCount: 1,
            PrimaryDisplay: "Display",
            Gpus: gpus,
            GpuUsagePercent: gpuUsage,
            GpuUsageAvailable: gpuUsageAvailable,
            GpuMemoryUsedBytes: gpuMemoryUsed,
            GpuMemoryAvailable: gpuMemoryAvailable,
            Processes: processes,
            ProcessCount: processCount,
            Drives: drives,
            Motherboard: motherboard);
    }

    private static Probe Make(
        Func<SystemPageSnapshot> capture,
        Func<SystemVoiceTopCpuSample>? topCpu = null,
        IReadOnlyList<ProcessSnapshot>? fallback = null,
        int? liveCount = null,
        string own = "HexVoiceAssistant")
    {
        var probe = new Probe();
        probe.Service = new SystemVoiceInfoService(
            capture: () => { probe.CaptureCalls++; return capture(); },
            topCpuSample: topCpu ?? (() => new SystemVoiceTopCpuSample(false, Array.Empty<SystemVoiceTopCpuEntry>())),
            memoryFallback: () => fallback ?? Array.Empty<ProcessSnapshot>(),
            liveProcessCount: () => liveCount ?? 0,
            delay: (duration, _) => { probe.Delays.Add(duration); return Task.CompletedTask; },
            ownProcessName: own);
        return probe;
    }

    private static Probe SnapshotProbe(SystemPageSnapshot snapshot) => Make(() => snapshot);

    private static ProcessSnapshot Proc(string name, long workingSet, int pid = 100) => new(name, pid, 0, workingSet);

    [Fact]
    public async Task Gpu_ListsAllAdaptersWithVram()
    {
        var snapshot = Snap(gpus: new[]
        {
            new GpuSnapshot("NVIDIA GeForce RTX 3080 Ti", "32.0.16.1714", 12 * GiB),
            new GpuSnapshot("Intel(R) UHD Graphics 750", "32.0.101.7088", 0),
        });
        var result = await SnapshotProbe(snapshot).Service.ReadAsync(SystemVoiceInfoKind.Gpu);
        Assert.True(result.Success);
        Assert.Equal("GPU: NVIDIA GeForce RTX 3080 Ti (12 GB); Intel(R) UHD Graphics 750.", result.Message);
    }

    [Fact]
    public async Task Gpu_NoAdaptersOrBlankNames_IsUnavailable()
    {
        foreach (var gpus in new IReadOnlyList<GpuSnapshot>?[] { null, Array.Empty<GpuSnapshot>(), new[] { new GpuSnapshot("  ", "", 0) } })
        {
            var result = await SnapshotProbe(Snap(gpus: gpus)).Service.ReadAsync(SystemVoiceInfoKind.Gpu);
            Assert.False(result.Success);
            Assert.Equal("GPU information unavailable.", result.Message);
        }
    }

    [Fact]
    public async Task GpuUsage_ReportsWholePercent()
    {
        var result = await SnapshotProbe(Snap(gpuUsage: 10)).Service.ReadAsync(SystemVoiceInfoKind.GpuUsage);
        Assert.True(result.Success);
        Assert.Equal("GPU usage is 10%.", result.Message);
        var clamped = await SnapshotProbe(Snap(gpuUsage: 150)).Service.ReadAsync(SystemVoiceInfoKind.GpuUsage);
        Assert.Equal("GPU usage is 100%.", clamped.Message);
    }

    [Fact]
    public async Task GpuUsage_Unavailable_DoesNotRetry()
    {
        var probe = SnapshotProbe(Snap(gpuUsage: null, gpuUsageAvailable: false));
        var result = await probe.Service.ReadAsync(SystemVoiceInfoKind.GpuUsage);
        Assert.False(result.Success);
        Assert.Equal("GPU usage is unavailable.", result.Message);
        Assert.Equal(1, probe.CaptureCalls);
        Assert.Empty(probe.Delays);
    }

    [Fact]
    public async Task GpuUsage_FirstNull_RetriesOnceAfterShortDelay()
    {
        var first = Snap(gpuUsage: null, gpuUsageAvailable: true);
        var second = Snap(gpuUsage: 37, gpuUsageAvailable: true);
        var calls = 0;
        var probe = Make(() => calls++ == 0 ? first : second);
        var result = await probe.Service.ReadAsync(SystemVoiceInfoKind.GpuUsage);
        Assert.True(result.Success);
        Assert.Equal("GPU usage is 37%.", result.Message);
        Assert.Equal(2, probe.CaptureCalls);
        Assert.Equal(new[] { SystemVoiceInfoService.GpuRetryDelay }, probe.Delays);
        Assert.Equal(TimeSpan.FromMilliseconds(300), probe.Delays[0]);
    }

    [Fact]
    public async Task GpuUsage_StillNullAfterOneRetry_IsUnavailable()
    {
        var probe = Make(() => Snap(gpuUsage: null, gpuUsageAvailable: true));
        var result = await probe.Service.ReadAsync(SystemVoiceInfoKind.GpuUsage);
        Assert.False(result.Success);
        Assert.Equal("GPU usage is unavailable.", result.Message);
        Assert.Equal(2, probe.CaptureCalls);
        Assert.Single(probe.Delays);
    }

    [Fact]
    public async Task Vram_FormatsUsedOfTotalAndPercent()
    {
        var snapshot = Snap(
            gpus: new[] { new GpuSnapshot("NVIDIA GeForce RTX 3080 Ti", "", 12 * GiB) },
            gpuMemoryUsed: (long)(4.9 * GiB));
        var result = await SnapshotProbe(snapshot).Service.ReadAsync(SystemVoiceInfoKind.Vram);
        Assert.True(result.Success);
        Assert.Equal("VRAM: 4.9 GB of 12 GB used (41%).", result.Message);
    }

    [Fact]
    public async Task Vram_SumsDedicatedMemoryAcrossAdapters_AndClampsUsed()
    {
        var snapshot = Snap(
            gpus: new[] { new GpuSnapshot("A", "", 8 * GiB), new GpuSnapshot("B", "", 4 * GiB) },
            gpuMemoryUsed: 20 * GiB);
        var result = await SnapshotProbe(snapshot).Service.ReadAsync(SystemVoiceInfoKind.Vram);
        Assert.True(result.Success);
        Assert.Equal("VRAM: 12 GB of 12 GB used (100%).", result.Message);
    }

    [Fact]
    public async Task Vram_Unavailable_WhenNoVramTotalOrMemoryUnavailable()
    {
        var noGpu = await SnapshotProbe(Snap(gpuMemoryUsed: 4 * GiB)).Service.ReadAsync(SystemVoiceInfoKind.Vram);
        Assert.False(noGpu.Success);
        Assert.Equal("GPU memory usage is unavailable.", noGpu.Message);
        var unavailable = await SnapshotProbe(Snap(gpus: new[] { new GpuSnapshot("A", "", 12 * GiB) }, gpuMemoryUsed: null, gpuMemoryAvailable: false)).Service.ReadAsync(SystemVoiceInfoKind.Vram);
        Assert.False(unavailable.Success);
        Assert.Equal("GPU memory usage is unavailable.", unavailable.Message);
        var noUsed = await SnapshotProbe(Snap(gpus: new[] { new GpuSnapshot("A", "", 12 * GiB) }, gpuMemoryUsed: null)).Service.ReadAsync(SystemVoiceInfoKind.Vram);
        Assert.False(noUsed.Success);
        Assert.Equal("GPU memory usage is unavailable.", noUsed.Message);
    }

    [Fact]
    public async Task Vram_FirstNull_RetriesOnceAfterShortDelay()
    {
        var gpus = new[] { new GpuSnapshot("A", "", 12 * GiB) };
        var calls = 0;
        var probe = Make(() => calls++ == 0 ? Snap(gpus: gpus, gpuMemoryUsed: null) : Snap(gpus: gpus, gpuMemoryUsed: 6 * GiB));
        var result = await probe.Service.ReadAsync(SystemVoiceInfoKind.Vram);
        Assert.True(result.Success);
        Assert.Equal("VRAM: 6 GB of 12 GB used (50%).", result.Message);
        Assert.Equal(2, probe.CaptureCalls);
        Assert.Single(probe.Delays);
    }

    [Fact]
    public async Task TopCpu_FormatsTopThreeRoundedWithoutCapturingASnapshot()
    {
        var sample = new SystemVoiceTopCpuSample(true, new[]
        {
            new SystemVoiceTopCpuEntry("msedge", 12.4),
            new SystemVoiceTopCpuEntry("Teams", 4.0),
            new SystemVoiceTopCpuEntry("Spotify", 1.2),
            new SystemVoiceTopCpuEntry("Slack", 0.4),
        });
        var probe = Make(() => throw new InvalidOperationException("snapshot capture must not be used for top CPU"), topCpu: () => sample);
        var result = await probe.Service.ReadAsync(SystemVoiceInfoKind.TopCpu);
        Assert.True(result.Success);
        Assert.Equal("Top CPU: msedge (12%), Teams (4%), Spotify (1%).", result.Message);
        Assert.Equal(0, probe.CaptureCalls);
        Assert.Empty(probe.Delays);
    }

    [Fact]
    public async Task TopCpu_FailureOrException_UsesClearMessage()
    {
        var failed = Make(() => Snap(), topCpu: () => new SystemVoiceTopCpuSample(false, Array.Empty<SystemVoiceTopCpuEntry>()));
        var r1 = await failed.Service.ReadAsync(SystemVoiceInfoKind.TopCpu);
        Assert.False(r1.Success);
        Assert.Equal("I couldn't read CPU usage right now.", r1.Message);
        var empty = Make(() => Snap(), topCpu: () => new SystemVoiceTopCpuSample(true, Array.Empty<SystemVoiceTopCpuEntry>()));
        var r2 = await empty.Service.ReadAsync(SystemVoiceInfoKind.TopCpu);
        Assert.False(r2.Success);
        Assert.Equal("I couldn't read CPU usage right now.", r2.Message);
        var throws = Make(() => Snap(), topCpu: () => throw new InvalidOperationException("sample failed"));
        var r3 = await throws.Service.ReadAsync(SystemVoiceInfoKind.TopCpu);
        Assert.False(r3.Success);
        Assert.Equal("I couldn't read CPU usage right now.", r3.Message);
    }

    [Fact]
    public async Task TopMemory_AggregatesByName_ExcludesIdleSystemAndOwn()
    {
        var processes = new[]
        {
            Proc("msedge", 600 * MiB, 1), Proc("msedge", 600 * MiB, 2), Proc("Teams", 900 * MiB, 3),
            Proc("Spotify", 500 * MiB, 4), Proc("Idle", 8 * GiB, 5), Proc("System", 4 * GiB, 6),
            Proc("HexVoiceAssistant", 6 * GiB, 7), Proc("RuntimeBroker", 200 * MiB, 8),
        };
        var result = await SnapshotProbe(Snap(processes: processes)).Service.ReadAsync(SystemVoiceInfoKind.TopMemory);
        Assert.True(result.Success);
        Assert.Equal("Top memory: msedge (1.2 GB), Teams (900 MB), Spotify (500 MB).", result.Message);
    }

    [Fact]
    public async Task TopMemory_FallsBackToOwnSample_WhenSnapshotHasNoProcesses()
    {
        var fallback = new[]
        {
            Proc("msedge", 600 * MiB), Proc("Teams", 900 * MiB), Proc("Spotify", 500 * MiB), Proc("Chrome", 200 * MiB),
            Proc("Idle", 9 * GiB), Proc("HexVoiceAssistant", 4 * GiB),
        };
        var probe = Make(() => Snap(processes: null), fallback: fallback);
        var result = await probe.Service.ReadAsync(SystemVoiceInfoKind.TopMemory);
        Assert.True(result.Success);
        Assert.Equal("Top memory: Teams (900 MB), msedge (600 MB), Spotify (500 MB).", result.Message);
    }

    [Fact]
    public async Task TopMemory_NoProcessesData_IsClearFailure()
    {
        var result = await Make(() => Snap(processes: Array.Empty<ProcessSnapshot>()), fallback: Array.Empty<ProcessSnapshot>()).Service.ReadAsync(SystemVoiceInfoKind.TopMemory);
        Assert.False(result.Success);
        Assert.Equal("I couldn't read memory usage right now.", result.Message);
        var nullSnapshot = await Make(() => Snap(processes: null), fallback: null).Service.ReadAsync(SystemVoiceInfoKind.TopMemory);
        Assert.False(nullSnapshot.Success);
        Assert.Equal("I couldn't read memory usage right now.", nullSnapshot.Message);
    }

    [Fact]
    public async Task ProcessCount_UsesSnapshot_AndSingularWording()
    {
        var many = await SnapshotProbe(Snap(processCount: 187)).Service.ReadAsync(SystemVoiceInfoKind.ProcessCount);
        Assert.True(many.Success);
        Assert.Equal("187 processes are running.", many.Message);
        var one = await SnapshotProbe(Snap(processCount: 1)).Service.ReadAsync(SystemVoiceInfoKind.ProcessCount);
        Assert.True(one.Success);
        Assert.Equal("1 process is running.", one.Message);
    }

    [Fact]
    public async Task ProcessCount_FallsBackToLiveCount_AndFailsAtZero()
    {
        var fallback = await Make(() => Snap(processCount: 0), liveCount: 42).Service.ReadAsync(SystemVoiceInfoKind.ProcessCount);
        Assert.True(fallback.Success);
        Assert.Equal("42 processes are running.", fallback.Message);
        var zero = await Make(() => Snap(processCount: 0), liveCount: 0).Service.ReadAsync(SystemVoiceInfoKind.ProcessCount);
        Assert.False(zero.Success);
        Assert.Equal("I couldn't read the process count right now.", zero.Message);
    }

    [Fact]
    public async Task Drives_ListsEveryReadyDriveWithTotalsAndSummary()
    {
        var drives = new[]
        {
            new DriveSnapshot("C:", "Windows", "SSD", true, true, 42 * GiB, 500 * GiB),
            new DriveSnapshot("D:", "Data", "HDD", false, true, 2 * TiB, 4 * TiB),
            new DriveSnapshot("E:", "Backup", "USB", false, false, 10 * GiB, 20 * GiB),
        };
        var result = await SnapshotProbe(Snap(drives: drives)).Service.ReadAsync(SystemVoiceInfoKind.Drives);
        Assert.True(result.Success);
        Assert.Equal("2 drives: 2 TB free of 4.5 TB total. C: 42 GB free of 500 GB; D: 2 TB free of 4 TB.", result.Message);
        Assert.DoesNotContain("E:", result.Message);
    }

    [Fact]
    public async Task Drives_MentionsSsdOrHddOnlyWhenDetectable()
    {
        var drives = new[]
        {
            new DriveSnapshot("C:", "Windows", "Fixed", true, true, 42 * GiB, 500 * GiB, "SSD"),
            new DriveSnapshot("D:", "Data", "Fixed", false, true, 2 * TiB, 4 * TiB, "HDD"),
            new DriveSnapshot("F:", "Public", "Network", false, true, 10 * GiB, 20 * GiB, "Unknown"),
        };
        var result = await SnapshotProbe(Snap(drives: drives)).Service.ReadAsync(SystemVoiceInfoKind.Drives);
        Assert.True(result.Success);
        Assert.Equal("3 drives: 2.1 TB free of 4.5 TB total. C: SSD 42 GB free of 500 GB; D: HDD 2 TB free of 4 TB; F: 10 GB free of 20 GB.", result.Message);
        Assert.DoesNotContain("F: Unknown", result.Message);
    }

    [Fact]
    public async Task Drives_SingleDrive_AndUnavailable()
    {
        var one = await SnapshotProbe(Snap(drives: new[] { new DriveSnapshot("C:", "Windows", "SSD", true, true, 42 * GiB, 500 * GiB) })).Service.ReadAsync(SystemVoiceInfoKind.Drives);
        Assert.True(one.Success);
        Assert.Equal("1 drive: 42 GB free of 500 GB total. C: 42 GB free of 500 GB.", one.Message);
        var nullDrives = await SnapshotProbe(Snap(drives: null)).Service.ReadAsync(SystemVoiceInfoKind.Drives);
        Assert.False(nullDrives.Success);
        Assert.Equal("I couldn't read the drive list right now.", nullDrives.Message);
        var notReady = await SnapshotProbe(Snap(drives: new[] { new DriveSnapshot("E:", "Backup", "USB", false, false, 10 * GiB, 20 * GiB) })).Service.ReadAsync(SystemVoiceInfoKind.Drives);
        Assert.False(notReady.Success);
    }

    [Fact]
    public async Task Ram_FormatsInstalledUsedAndPercent()
    {
        var snapshot = Snap(memoryUsed: (long)(13.5 * GiB), memoryTotal: (long)(31.8 * GiB));
        var result = await SnapshotProbe(snapshot).Service.ReadAsync(SystemVoiceInfoKind.Ram);
        Assert.True(result.Success);
        Assert.Equal("31.8 GB of RAM installed (13.5 GB in use, 42%).", result.Message);
    }

    [Fact]
    public async Task Ram_ClampsUsed_AndHandlesMissingTotal()
    {
        var over = await SnapshotProbe(Snap(memoryUsed: 64 * GiB, memoryTotal: 32 * GiB)).Service.ReadAsync(SystemVoiceInfoKind.Ram);
        Assert.True(over.Success);
        Assert.Equal("32 GB of RAM installed (32 GB in use, 100%).", over.Message);
        var missing = await SnapshotProbe(Snap(memoryUsed: 4 * GiB, memoryTotal: 0)).Service.ReadAsync(SystemVoiceInfoKind.Ram);
        Assert.False(missing.Success);
        Assert.Equal("RAM information is unavailable.", missing.Message);
    }

    [Fact]
    public async Task Motherboard_FormatsBoard_AndUnavailable()
    {
        var board = "Micro-Star International Co., Ltd. · MPG Z590 GAMING EDGE WIFI (MS-7D07)";
        var result = await SnapshotProbe(Snap(motherboard: board)).Service.ReadAsync(SystemVoiceInfoKind.Motherboard);
        Assert.True(result.Success);
        Assert.Equal("Motherboard: " + board + ".", result.Message);
        var unavailable = await SnapshotProbe(Snap(motherboard: "Motherboard information unavailable")).Service.ReadAsync(SystemVoiceInfoKind.Motherboard);
        Assert.False(unavailable.Success);
        Assert.Equal("Motherboard information unavailable.", unavailable.Message);
        var empty = await SnapshotProbe(Snap(motherboard: "  ")).Service.ReadAsync(SystemVoiceInfoKind.Motherboard);
        Assert.False(empty.Success);
    }

    [Theory]
    [InlineData(SystemVoiceInfoKind.Gpu, "gpu")]
    [InlineData(SystemVoiceInfoKind.GpuUsage, "gpuusage")]
    [InlineData(SystemVoiceInfoKind.Vram, "vram")]
    [InlineData(SystemVoiceInfoKind.TopCpu, "topcpu")]
    [InlineData(SystemVoiceInfoKind.TopMemory, "topmemory")]
    [InlineData(SystemVoiceInfoKind.ProcessCount, "processcount")]
    [InlineData(SystemVoiceInfoKind.Drives, "drives")]
    [InlineData(SystemVoiceInfoKind.Ram, "ram")]
    [InlineData(SystemVoiceInfoKind.Motherboard, "motherboard")]
    public void LogKey_IsMetadataOnlyKindName(SystemVoiceInfoKind kind, string expected)
    {
        Assert.Equal(expected, SystemVoiceInfoService.LogKey(kind));
    }

    [Fact]
    public async Task CaptureFailure_ReturnsKindSpecificClearMessage()
    {
        var probe = Make(() => throw new InvalidOperationException("capture failed"));
        var expectations = new (SystemVoiceInfoKind Kind, string Message)[]
        {
            (SystemVoiceInfoKind.Gpu, "GPU information unavailable."),
            (SystemVoiceInfoKind.GpuUsage, "GPU usage is unavailable."),
            (SystemVoiceInfoKind.Vram, "GPU memory usage is unavailable."),
            (SystemVoiceInfoKind.TopMemory, "I couldn't read memory usage right now."),
            (SystemVoiceInfoKind.ProcessCount, "I couldn't read the process count right now."),
            (SystemVoiceInfoKind.Drives, "I couldn't read the drive list right now."),
            (SystemVoiceInfoKind.Ram, "RAM information is unavailable."),
            (SystemVoiceInfoKind.Motherboard, "Motherboard information unavailable."),
        };
        foreach (var (kind, message) in expectations)
        {
            var result = await probe.Service.ReadAsync(kind);
            Assert.False(result.Success);
            Assert.Equal(message, result.Message);
        }
    }

    [Fact]
    public async Task CancelledToken_ThrowsBeforeReading()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var probe = SnapshotProbe(Snap(gpuUsage: 5));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => probe.Service.ReadAsync(SystemVoiceInfoKind.GpuUsage, cts.Token));
        Assert.Equal(0, probe.CaptureCalls);
    }
}
