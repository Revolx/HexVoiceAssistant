using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SystemExtras031BrightnessTests
{
    internal sealed class FakeMonitorState
    {
        public string Name = "Fake Monitor";
        public int Current = 60;
        public int Min = 0;
        public int Max = 100;
        public bool Unsupported;
        public bool ReadFails;
        public bool SetFails;
        public bool IgnoreSet;
        public bool ThrowOnRead;
        public int? ReadbackDelta;
        public int ReadCalls;
        public int SetCalls;
        public int DisposeCount;
    }

    internal sealed class FakeTarget : IMonitorBrightnessTarget
    {
        private readonly FakeMonitorState _state;

        public FakeTarget(FakeMonitorState state) => _state = state;

        public bool Disposed { get; private set; }
        public string Label => _state.Name;

        public BrightnessReadStatus Read(out int current, out int minimum, out int maximum)
        {
            _state.ReadCalls++;
            current = 0;
            minimum = 0;
            maximum = 0;
            if (Disposed) return BrightnessReadStatus.Failed;
            if (_state.Unsupported) return BrightnessReadStatus.Unsupported;
            if (_state.ThrowOnRead) throw new InvalidOperationException("simulated read failure");
            if (_state.ReadFails) return BrightnessReadStatus.Failed;
            current = _state.Current;
            minimum = _state.Min;
            maximum = _state.Max;
            return BrightnessReadStatus.Ok;
        }

        public BrightnessSetStatus Set(int value)
        {
            _state.SetCalls++;
            if (Disposed || _state.SetFails) return BrightnessSetStatus.Failed;
            if (!_state.IgnoreSet) _state.Current = value + (_state.ReadbackDelta ?? 0);
            return BrightnessSetStatus.Ok;
        }

        public void Dispose()
        {
            if (Disposed) return;
            Disposed = true;
            _state.DisposeCount++;
        }
    }

    internal sealed class FakePlatform : IMonitorBrightnessPlatform
    {
        public readonly List<FakeMonitorState> Monitors = new();
        public readonly List<FakeTarget> Created = new();
        public int GetCalls;
        public bool LastAll;

        public IReadOnlyList<IMonitorBrightnessTarget> GetTargets(bool allMonitors, out string? error)
        {
            GetCalls++;
            LastAll = allMonitors;
            if (Monitors.Count == 0)
            {
                error = "no physical monitor was found";
                return Array.Empty<IMonitorBrightnessTarget>();
            }
            error = null;
            var selected = allMonitors ? Monitors : new List<FakeMonitorState> { Monitors[0] };
            var targets = new List<IMonitorBrightnessTarget>();
            foreach (var state in selected)
            {
                var target = new FakeTarget(state);
                Created.Add(target);
                targets.Add(target);
            }
            return targets;
        }
    }

    private static (MonitorBrightnessService Service, FakePlatform Platform, FakeMonitorState State) Build(int current = 60)
    {
        var state = new FakeMonitorState { Current = current };
        var platform = new FakePlatform();
        platform.Monitors.Add(state);
        return (new MonitorBrightnessService(platform), platform, state);
    }

    [Fact]
    public void Increase_ReadsSetsVerifies_AndDisposes()
    {
        var (service, platform, state) = Build(60);
        var result = service.Increase();
        Assert.True(result.Success);
        Assert.Equal(BrightnessOperation.Up, result.Operation);
        Assert.Equal(new[] { 70 }, result.Levels);
        Assert.Equal(70, state.Current);
        Assert.Equal(1, state.SetCalls);
        Assert.Equal(1, platform.GetCalls);
        Assert.False(platform.LastAll);
        Assert.Equal(1, state.DisposeCount);
        Assert.All(platform.Created, t => Assert.True(t.Disposed));
    }

    [Fact]
    public void Increase_At100_ClampsWithoutWriting()
    {
        var (service, _, state) = Build(100);
        var result = service.Increase();
        Assert.True(result.Success);
        Assert.Equal(new[] { 100 }, result.Levels);
        Assert.Equal(0, state.SetCalls);
    }

    [Fact]
    public void Increase_95_ClampsTo100()
    {
        var (service, _, state) = Build(95);
        var result = service.Increase();
        Assert.True(result.Success);
        Assert.Equal(new[] { 100 }, result.Levels);
        Assert.Equal(100, state.Current);
        Assert.Equal(1, state.SetCalls);
    }

    [Fact]
    public void Decrease_At0_ClampsWithoutWriting_AndFrom5ClampsTo0()
    {
        var (zeroService, _, zeroState) = Build(0);
        var zero = zeroService.Decrease();
        Assert.True(zero.Success);
        Assert.Equal(new[] { 0 }, zero.Levels);
        Assert.Equal(0, zeroState.SetCalls);

        var (fiveService, _, fiveState) = Build(5);
        var five = fiveService.Decrease();
        Assert.True(five.Success);
        Assert.Equal(new[] { 0 }, five.Levels);
        Assert.Equal(0, fiveState.Current);
        Assert.Equal(1, fiveState.SetCalls);

        var (fiftyService, _, fiftyState) = Build(50);
        Assert.Equal(new[] { 40 }, fiftyService.Decrease().Levels);
        Assert.Equal(40, fiftyState.Current);
    }

    [Fact]
    public void Set_ExactPercent_AndClampsToMonitorRange()
    {
        var (service, _, state) = Build(60);
        var result = service.Set(50);
        Assert.True(result.Success);
        Assert.Equal(BrightnessOperation.Set, result.Operation);
        Assert.Equal(new[] { 50 }, result.Levels);
        Assert.Equal(50, state.Current);

        var narrow = new FakeMonitorState { Current = 50, Min = 20, Max = 80 };
        var platform = new FakePlatform();
        platform.Monitors.Add(narrow);
        var narrowService = new MonitorBrightnessService(platform);
        Assert.Equal(new[] { 80 }, narrowService.Set(100).Levels);
        Assert.Equal(80, narrow.Current);
        Assert.Equal(new[] { 20 }, narrowService.Set(0).Levels);
        Assert.Equal(20, narrow.Current);
        Assert.Equal(new[] { 100 }, service.Set(150).Levels); // service also clamps percentages
    }

    [Fact]
    public void Set_ReadbackWithinTwoPoints_IsAccepted_ButThreePointsFailsVerification()
    {
        var okState = new FakeMonitorState { Current = 40, ReadbackDelta = 2 };
        var okPlatform = new FakePlatform();
        okPlatform.Monitors.Add(okState);
        var ok = new MonitorBrightnessService(okPlatform).Set(50);
        Assert.True(ok.Success);
        Assert.Equal(new[] { 52 }, ok.Levels);
        Assert.Equal(1, okState.DisposeCount);

        var badState = new FakeMonitorState { Current = 40, ReadbackDelta = 3 };
        var badPlatform = new FakePlatform();
        badPlatform.Monitors.Add(badState);
        var bad = new MonitorBrightnessService(badPlatform).Set(50);
        Assert.False(bad.Success);
        Assert.Equal("verify", bad.FailureKind);
        Assert.Empty(bad.Levels);
        Assert.Equal(1, badState.SetCalls);
        Assert.Equal(1, badState.DisposeCount);
        Assert.Contains("asked for 50", bad.Detail);
        Assert.Contains("read back 53", bad.Detail);
    }

    [Fact]
    public void Set_Refused_FailsAsSet()
    {
        var state = new FakeMonitorState { Current = 60, SetFails = true };
        var platform = new FakePlatform();
        platform.Monitors.Add(state);
        var result = new MonitorBrightnessService(platform).Set(70);
        Assert.False(result.Success);
        Assert.Equal("set", result.FailureKind);
        Assert.Equal(1, state.SetCalls);
        Assert.Equal(1, state.DisposeCount);
    }

    [Fact]
    public void Unsupported_ReadFailure_Throw_AndNoTargets_AreDistinguishedAndDispose()
    {
        var unsupportedState = new FakeMonitorState { Unsupported = true };
        var unsupportedPlatform = new FakePlatform();
        unsupportedPlatform.Monitors.Add(unsupportedState);
        var unsupported = new MonitorBrightnessService(unsupportedPlatform).Increase();
        Assert.False(unsupported.Success);
        Assert.Equal("unsupported", unsupported.FailureKind);
        Assert.Equal(0, unsupportedState.SetCalls);
        Assert.Equal(1, unsupportedState.DisposeCount);

        var readFailState = new FakeMonitorState { ReadFails = true };
        var readFailPlatform = new FakePlatform();
        readFailPlatform.Monitors.Add(readFailState);
        var readFail = new MonitorBrightnessService(readFailPlatform).Set(40);
        Assert.Equal("read", readFail.FailureKind);
        Assert.Equal(1, readFailState.DisposeCount);

        var throwState = new FakeMonitorState { ThrowOnRead = true };
        var throwPlatform = new FakePlatform();
        throwPlatform.Monitors.Add(throwState);
        var thrown = new MonitorBrightnessService(throwPlatform).Increase();
        Assert.False(thrown.Success);
        Assert.Equal("read", thrown.FailureKind);
        Assert.Equal(1, throwState.DisposeCount);

        var empty = new MonitorBrightnessService(new FakePlatform()).Increase();
        Assert.False(empty.Success);
        Assert.Equal("unsupported", empty.FailureKind);
        Assert.Contains("no physical monitor", empty.Detail);
    }

    [Fact]
    public void Status_ReadsCurrent_WithoutWriting_AndAllMonitorsSkipsUnsupported()
    {
        var (service, _, state) = Build(73);
        var status = service.Status();
        Assert.True(status.Success);
        Assert.Equal(BrightnessOperation.Status, status.Operation);
        Assert.Equal(new[] { 73 }, status.Levels);
        Assert.Equal(0, state.SetCalls);
        Assert.Equal(1, state.DisposeCount);

        var a = new FakeMonitorState { Current = 80 };
        var b = new FakeMonitorState { Unsupported = true };
        var c = new FakeMonitorState { Current = 50 };
        var platform = new FakePlatform();
        platform.Monitors.AddRange(new[] { a, b, c });
        var all = new MonitorBrightnessService(platform).Status(allMonitors: true);
        Assert.True(all.Success);
        Assert.Equal(new[] { 80, 50 }, all.Levels);
        Assert.Equal(1, all.SkippedMonitors);
        Assert.True(platform.LastAll);
        Assert.Equal(0, a.SetCalls);
        Assert.Equal(0, c.SetCalls);
        Assert.Equal(1, a.DisposeCount);
        Assert.Equal(1, b.DisposeCount);
        Assert.Equal(1, c.DisposeCount);
        Assert.All(platform.Created, t => Assert.True(t.Disposed));
    }

    [Fact]
    public void AllMonitors_AppliesToSupported_SkipsUnsupported_AndReportsSkippedAndDisposes()
    {
        var a = new FakeMonitorState { Current = 80 };
        var b = new FakeMonitorState { Unsupported = true };
        var c = new FakeMonitorState { Current = 50 };
        var platform = new FakePlatform();
        platform.Monitors.AddRange(new[] { a, b, c });
        var service = new MonitorBrightnessService(platform);

        var up = service.Increase(allMonitors: true);
        Assert.True(up.Success);
        Assert.Equal(new[] { 90, 60 }, up.Levels);
        Assert.Equal(1, up.SkippedMonitors);
        Assert.True(platform.LastAll);
        Assert.Equal(90, a.Current);
        Assert.Equal(60, c.Current);
        Assert.Equal(0, b.SetCalls);
        Assert.Equal(1, a.DisposeCount);
        Assert.Equal(1, b.DisposeCount);
        Assert.Equal(1, c.DisposeCount);

        platform.Created.Clear();
        var set = service.Set(30, allMonitors: true);
        Assert.True(set.Success);
        Assert.Equal(new[] { 30, 30 }, set.Levels);
        Assert.Equal(1, set.SkippedMonitors);
        Assert.Equal(30, a.Current);
        Assert.Equal(30, c.Current);
        Assert.Equal(new[] { 2, 2 }, new[] { a.DisposeCount, c.DisposeCount }); // disposed again after the second command
        Assert.All(platform.Created, t => Assert.True(t.Disposed));

        var allUnsupportedPlatform = new FakePlatform();
        allUnsupportedPlatform.Monitors.Add(new FakeMonitorState { Unsupported = true });
        allUnsupportedPlatform.Monitors.Add(new FakeMonitorState { Unsupported = true });
        var none = new MonitorBrightnessService(allUnsupportedPlatform).Increase(allMonitors: true);
        Assert.False(none.Success);
        Assert.Equal("unsupported", none.FailureKind);
        Assert.Equal(2, none.SkippedMonitors);
        Assert.All(allUnsupportedPlatform.Created, t => Assert.True(t.Disposed));
    }

    // Opt-in real hardware probe: normal unit runs don't touch DDC/CI. Run with
    // HEXVOICE_REAL_BRIGHTNESS_PROBE=1 (and optionally HEXVOICE_REAL_BRIGHTNESS_SET_TEST=1 for a restored 100->80->100 test).
    [Fact]
    public void RealBrightnessProbe_IsOptIn()
    {
        if (Environment.GetEnvironmentVariable("HEXVOICE_REAL_BRIGHTNESS_PROBE") != "1") return;
        var service = new MonitorBrightnessService();
        var active = service.Status();
        var all = service.Status(allMonitors: true);
        var lines = new List<string>
        {
            "active success=" + active.Success + " levels=" + string.Join(",", active.Levels) + " detail=" + (active.Detail ?? ""),
            "all success=" + all.Success + " levels=" + string.Join(",", all.Levels) + " skipped=" + all.SkippedMonitors + " detail=" + (all.Detail ?? ""),
        };
        Assert.True(active.Success, "active-monitor DDC/CI read failed: " + active.Detail);
        Assert.NotEmpty(active.Levels);
        Assert.InRange(active.Levels[0], 0, 100);

        if (Environment.GetEnvironmentVariable("HEXVOICE_REAL_BRIGHTNESS_SET_TEST") == "1")
        {
            var original = active.Levels[0];
            var target = original >= 80 ? original - 20 : original + 20;
            try
            {
                var set = service.Set(target);
                Assert.True(set.Success, "set failed: " + set.Detail);
                lines.Add("set " + target + " success levels=" + string.Join(",", set.Levels));
                var readAfter = service.Status();
                Assert.True(readAfter.Success);
                Assert.InRange(readAfter.Levels[0], target - 2, target + 2);
                lines.Add("readback after set=" + readAfter.Levels[0]);
            }
            finally
            {
                var restore = service.Set(original);
                lines.Add("restore " + original + " success=" + restore.Success + " levels=" + string.Join(",", restore.Levels));
                var restoredRead = service.Status();
                lines.Add("readback after restore=" + (restoredRead.Success ? string.Join(",", restoredRead.Levels) : "failed"));
                Assert.True(restore.Success, "restore failed: " + restore.Detail);
                Assert.True(restoredRead.Success);
                Assert.InRange(restoredRead.Levels[0], original - 2, original + 2);
            }
        }

        try
        {
            File.WriteAllLines(Path.Combine(Path.GetTempPath(), "hex-brightness-probe.txt"), lines);
        }
        catch
        {
            // best-effort diagnostic only
        }
    }
}
