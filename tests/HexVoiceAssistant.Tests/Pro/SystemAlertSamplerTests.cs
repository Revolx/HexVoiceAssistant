using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests.Pro;

/// <summary>
/// Pure percentage helpers plus the sampler's injected-clock/delta state machine: warm-up, tiny deltas, stale
/// baselines, counter resets, missing inputs and throwing readers. No test waits on real time or relies on the
/// machine's actual CPU load (the only real-instance check is the deterministic first-read warm-up).
/// </summary>
public sealed class SystemAlertSamplerTests
{
    private static CpuTimeTotals Cpu(ulong idle, ulong kernel, ulong user) => new(idle, kernel, user);

    [Fact]
    public void MemoryUsedPercent_ComputesAndClamps()
    {
        Assert.Equal(50.0, SystemAlertSampler.MemoryUsedPercent(100, 50)!.Value, 3);
        Assert.Equal(100.0, SystemAlertSampler.MemoryUsedPercent(100, 0)!.Value, 3);
        Assert.Equal(0.0, SystemAlertSampler.MemoryUsedPercent(100, 100)!.Value, 3);
        Assert.Equal(0.0, SystemAlertSampler.MemoryUsedPercent(100, 250)!.Value, 3);
        Assert.Null(SystemAlertSampler.MemoryUsedPercent(0, 0));
    }

    [Fact]
    public void FreePercent_ComputesAndHandlesEdgeCases()
    {
        Assert.Equal(25.0, SystemAlertSampler.FreePercent(25, 100)!.Value, 3);
        Assert.Equal(0.0, SystemAlertSampler.FreePercent(-10, 100)!.Value, 3);
        Assert.Equal(100.0, SystemAlertSampler.FreePercent(200, 100)!.Value, 3);
        Assert.Null(SystemAlertSampler.FreePercent(1, 0));
        Assert.Null(SystemAlertSampler.FreePercent(1, -5));
    }

    [Fact]
    public void LowestFreePercent_PicksTheLowestUsableFixedDrive_AndSkipsZeroTotals()
    {
        var drives = new[]
        {
            new FixedDriveSpace(FreeBytes: 50, TotalBytes: 100),
            new FixedDriveSpace(FreeBytes: 5, TotalBytes: 0),
            new FixedDriveSpace(FreeBytes: 10, TotalBytes: 100),
            new FixedDriveSpace(FreeBytes: 0, TotalBytes: 0),
        };

        Assert.Equal(10.0, SystemAlertSampler.LowestFreePercent(drives)!.Value, 3);
        Assert.Null(SystemAlertSampler.LowestFreePercent(Array.Empty<FixedDriveSpace>()));
        Assert.Null(SystemAlertSampler.LowestFreePercent(null));
    }

    [Fact]
    public void Sampler_WarmsUpOnCpu_ThenReturnsCpuMemoryAndLowestDiskPercent()
    {
        long now = 0;
        ulong idle = 100, kernel = 200, user = 100;
        CpuTimeTotals CpuTimes() => Cpu(idle, kernel, user);
        var memory = new MemoryTotals(TotalBytes: 1000, AvailableBytes: 400); // 60% used
        var drives = new[] { new FixedDriveSpace(80, 100), new FixedDriveSpace(15, 100) }; // lowest = 15% free
        var sampler = new SystemAlertSampler(CpuTimes, () => memory, () => drives, () => now);

        Assert.Null(sampler.Read()); // first call only records the CPU baseline

        now = 5_000;
        idle += 100; kernel += 100; user += 100; // busy = 200 - 100 = 100 of 200 => 50%
        var reading = sampler.Read();

        Assert.NotNull(reading);
        Assert.Equal(50.0, reading.Value.CpuPercent, 3);
        Assert.Equal(60.0, reading.Value.MemoryPercent, 3);
        Assert.Equal(15.0, reading.Value.LowestFixedDriveFreePercent, 3);
    }

    [Fact]
    public void Sampler_SkipsTinyDeltasWithoutLosingTheBaseline_AndReBaselinesAfterAStaleGap()
    {
        long now = 0;
        ulong idle = 100, kernel = 200, user = 100;
        CpuTimeTotals CpuTimes() => Cpu(idle, kernel, user);
        var sampler = new SystemAlertSampler(
            CpuTimes,
            () => new MemoryTotals(1000, 500),
            () => new[] { new FixedDriveSpace(50, 100) },
            () => now);

        Assert.Null(sampler.Read()); // baseline c0 at now = 0

        now = 100;
        idle += 10; kernel += 10; user += 10;
        Assert.Null(sampler.Read()); // < 200 ms: skipped, and the c0 baseline is kept

        now = 500;
        idle += 40; kernel += 90; user += 90; // from c0: busy 150 of 200 => 75%
        var fresh = sampler.Read();
        Assert.Equal(75.0, fresh!.Value.CpuPercent, 3);

        now = 500 + 30_001; // more than the 30 s stale limit since the previous sample
        Assert.Null(sampler.Read()); // re-baselines and skips this tick

        now += 500;
        idle += 20; kernel += 100; user += 100; // from the new baseline: busy 180 of 200 => 90%
        var afterStale = sampler.Read();
        Assert.Equal(90.0, afterStale!.Value.CpuPercent, 3);
    }

    [Fact]
    public void Sampler_CounterReset_ReturnsNull_ReBaselines_ThenRecovers()
    {
        long now = 0;
        ulong idle = 100, kernel = 200, user = 100;
        CpuTimeTotals CpuTimes() => Cpu(idle, kernel, user);
        var sampler = new SystemAlertSampler(
            CpuTimes,
            () => new MemoryTotals(1000, 500),
            () => new[] { new FixedDriveSpace(50, 100) },
            () => now);

        Assert.Null(sampler.Read());

        now = 500;
        idle = 60; kernel = 90; user = 80; // counters went backwards: treat as a reset, never a bogus percentage
        Assert.Null(sampler.Read());

        now = 1_000;
        idle += 40; kernel += 100; user += 100; // from the reset baseline: busy 160 of 200 => 80%
        var recovered = sampler.Read();
        Assert.Equal(80.0, recovered!.Value.CpuPercent, 3);
    }

    [Fact]
    public void Sampler_MissingMemoryOrNoFixedDrive_ReturnsNull_ThenRecovers()
    {
        long now = 0;
        ulong idle = 100, kernel = 200, user = 100;
        CpuTimeTotals CpuTimes() => Cpu(idle, kernel, user);
        var memory = new MemoryTotals(0, 0); // unknown total memory
        var drives = new List<FixedDriveSpace> { new(FreeBytes: 50, TotalBytes: 100) };
        var sampler = new SystemAlertSampler(CpuTimes, () => memory, () => drives, () => now);

        Assert.Null(sampler.Read()); // baseline

        now = 500;
        idle += 50; kernel += 100; user += 100;
        Assert.Null(sampler.Read()); // memory unavailable: skip this sample

        memory = new MemoryTotals(TotalBytes: 1000, AvailableBytes: 500);
        now = 1_000;
        idle += 50; kernel += 100; user += 100;
        var withMemory = sampler.Read();
        Assert.NotNull(withMemory);
        Assert.Equal(75.0, withMemory.Value.CpuPercent, 3);
        Assert.Equal(50.0, withMemory.Value.MemoryPercent, 3);

        drives.Clear(); // no ready fixed drive at all
        now = 1_500;
        idle += 50; kernel += 100; user += 100;
        Assert.Null(sampler.Read());

        drives.Add(new FixedDriveSpace(FreeBytes: 25, TotalBytes: 100));
        now = 2_000;
        idle += 50; kernel += 100; user += 100;
        var withDrive = sampler.Read();
        Assert.NotNull(withDrive);
        Assert.Equal(75.0, withDrive.Value.CpuPercent, 3);
        Assert.Equal(25.0, withDrive.Value.LowestFixedDriveFreePercent, 3);
    }

    [Fact]
    public void Sampler_ThrowingCpuReader_ReturnsNull_ThenStartsAFreshBaseline()
    {
        long now = 0;
        ulong idle = 100, kernel = 200, user = 100;
        var failCpu = true;
        CpuTimeTotals CpuTimes() => failCpu ? throw new InvalidOperationException("GetSystemTimes exploded") : Cpu(idle, kernel, user);
        var sampler = new SystemAlertSampler(
            CpuTimes,
            () => new MemoryTotals(1000, 500),
            () => new[] { new FixedDriveSpace(50, 100) },
            () => now);

        Assert.Null(sampler.Read()); // exception caught by the sampler; no crash and no baseline
        failCpu = false;
        Assert.Null(sampler.Read()); // first successful call is the new baseline

        now = 500;
        idle += 50; kernel += 100; user += 100;
        var recovered = sampler.Read();
        Assert.Equal(75.0, recovered!.Value.CpuPercent, 3);
    }

    [Fact]
    public void Sampler_BeginSampling_PrimesTheCpuBaseline_SoTheFirstReadIsACompleteReading()
    {
        long now = 0;
        ulong idle = 100, kernel = 200, user = 100;
        CpuTimeTotals CpuTimes() => Cpu(idle, kernel, user);
        var sampler = new SystemAlertSampler(
            CpuTimes,
            () => new MemoryTotals(1000, 500),
            () => new[] { new FixedDriveSpace(50, 100) },
            () => now);

        sampler.BeginSampling(); // what the monitor does when alerts are switched on / Start is called

        now = 500;
        idle += 50; kernel += 100; user += 100; // busy 150 of 200 => 75%
        var first = sampler.Read();

        Assert.NotNull(first);
        Assert.Equal(75.0, first.Value.CpuPercent, 3);
        Assert.Equal(50.0, first.Value.MemoryPercent, 3);
        Assert.Equal(50.0, first.Value.LowestFixedDriveFreePercent, 3);
    }

    [Fact]
    public void RealSampler_FirstReadIsAHarmlessWarmUp()
    {
        // The first call establishes the CPU baseline before touching memory/drives and returns null by design.
        var sampler = new SystemAlertSampler();
        Assert.Null(sampler.Read());
    }
}
