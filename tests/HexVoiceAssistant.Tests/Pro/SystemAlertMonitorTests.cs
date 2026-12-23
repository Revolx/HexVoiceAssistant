using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests.Pro;

/// <summary>
/// Monitor behaviour with a fake timer, scripted sampler, injected clock and a temp data root: timer start/stop
/// gating, disabled-by-default semantics, alert logging + notify routing, cooldown through the clock, skipped
/// samples, callback failures, settings reload (including a corrupt file and threshold changes), dry-run, and
/// disposal. Nothing sleeps and no real CPU threshold is involved.
/// </summary>
[Collection(SettingsStoreCollection.Name)]
public sealed class SystemAlertMonitorTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Start_WithEnabledSettings_StartsTimerAtConfiguredInterval_AndStopStopsIt()
    {
        using var root = new DataRootScope();
        var store = new AlertSettingsStore();
        store.Save(TestAlerts.Enabled());
        var timer = new FakeAlertTimer();
        var sampler = new FakeAlertSampler();
        using var monitor = new SystemAlertMonitor(
            notify: _ => { },
            sampler: sampler,
            store: store,
            clock: () => T0,
            timer: timer,
            interval: TimeSpan.FromSeconds(7));

        Assert.Equal(TimeSpan.FromSeconds(5), SystemAlertMonitor.DefaultInterval);
        Assert.Equal(TimeSpan.FromSeconds(7), monitor.Interval);
        Assert.Equal(TimeSpan.FromSeconds(7), timer.Interval);
        Assert.False(monitor.IsRunning);
        Assert.False(timer.Enabled);

        monitor.Start();
        Assert.True(monitor.IsRunning);
        Assert.True(timer.Enabled);
        Assert.Equal(1, timer.StartCount);
        Assert.Equal(1, sampler.BeginCount); // the CPU baseline is primed when monitoring starts

        monitor.Start(); // idempotent while already started
        Assert.Equal(1, timer.StartCount);

        monitor.Stop();
        Assert.False(monitor.IsRunning);
        Assert.False(timer.Enabled);
        Assert.Equal(1, timer.StopCount);
        Assert.Equal(0, sampler.ReadCount); // no sample was required just to start/stop
    }

    [Fact]
    public void DisabledByDefault_StartDoesNoTimerWork_AndReloadTogglesTheTimer()
    {
        using var root = new DataRootScope();
        var store = new AlertSettingsStore(); // no alerts.json yet: defaults, disabled
        var timer = new FakeAlertTimer();
        var sampler = new FakeAlertSampler();
        using var monitor = new SystemAlertMonitor(notify: _ => { }, sampler: sampler, store: store, clock: () => T0, timer: timer);

        Assert.False(monitor.CurrentSettings.Enabled);
        monitor.Start();
        Assert.False(monitor.IsRunning);
        Assert.False(timer.Enabled);
        Assert.Equal(0, timer.StartCount);
        Assert.Equal(0, sampler.BeginCount); // disabled: no baseline work either
        monitor.ProcessSample();
        Assert.Equal(0, sampler.ReadCount);

        store.Save(TestAlerts.Enabled());
        Assert.True(monitor.ReloadSettings());
        Assert.True(monitor.CurrentSettings.Enabled);
        Assert.True(monitor.IsRunning);
        Assert.True(timer.Enabled);
        Assert.Equal(1, timer.StartCount);
        Assert.Equal(1, sampler.BeginCount);

        store.Save(TestAlerts.Enabled() with { Enabled = false });
        Assert.True(monitor.ReloadSettings());
        Assert.False(monitor.CurrentSettings.Enabled);
        Assert.False(monitor.IsRunning);
        Assert.False(timer.Enabled);
        Assert.Equal(1, timer.StopCount);
        monitor.ProcessSample();
        Assert.Equal(0, sampler.ReadCount);
    }

    [Fact]
    public void ProcessSample_DoesNothingUntilStarted_ThenFiresThroughTheTimerTick()
    {
        using var root = new DataRootScope();
        var store = new AlertSettingsStore();
        store.Save(TestAlerts.Enabled());
        var timer = new FakeAlertTimer();
        var sampler = new FakeAlertSampler();
        var events = new List<ProAlertEvent>();
        using var monitor = new SystemAlertMonitor(notify: events.Add, sampler: sampler, store: store, clock: () => T0, timer: timer);

        sampler.Enqueue(TestAlerts.Reading(cpu: 95));
        monitor.ProcessSample();
        Assert.Equal(0, sampler.ReadCount);
        Assert.Empty(events);

        monitor.Start();
        timer.RaiseTick();
        var alert = Assert.Single(events);
        Assert.Equal(ProAlertKind.Cpu, alert.Kind);
        Assert.Equal(1, sampler.ReadCount);
    }

    [Fact]
    public void Breach_LogsAlertFired_NotifiesTheCallback_AndReAlertsOnlyAfterTheClockPassesTheCooldown()
    {
        using var root = new DataRootScope();
        var store = new AlertSettingsStore();
        store.Save(TestAlerts.Enabled());
        var timer = new FakeAlertTimer();
        var sampler = new FakeAlertSampler();
        var events = new List<ProAlertEvent>();
        var now = T0;
        using var monitor = new SystemAlertMonitor(notify: events.Add, sampler: sampler, store: store, clock: () => now, timer: timer);
        monitor.Start();

        sampler.Enqueue(TestAlerts.Reading(cpu: 95));
        timer.RaiseTick();
        var first = Assert.Single(events);
        Assert.Equal(ProAlertKind.Cpu, first.Kind);
        Assert.Equal(95, first.CurrentValue);
        Assert.Equal(90, first.Threshold);
        Assert.Equal(T0, first.Timestamp);
        Assert.Contains("ALERT_FIRED kind=cpu value=95 threshold=90", root.ReadLog());

        now = T0.AddSeconds(60);
        sampler.Enqueue(TestAlerts.Reading(cpu: 95));
        monitor.ProcessSample();
        Assert.Single(events); // still inside the 15-minute cooldown

        now = T0.AddSeconds(900);
        sampler.Enqueue(TestAlerts.Reading(cpu: 95));
        timer.RaiseTick();
        Assert.Equal(2, events.Count);
        Assert.Equal(now, events[1].Timestamp);
        var log = root.ReadLog();
        Assert.Equal(2, log.Split('\n').Count(line => line.Contains("ALERT_FIRED kind=cpu value=95 threshold=90", StringComparison.Ordinal)));
    }

    [Fact]
    public void SamplerProblems_AreSkippedAndRateLimited_ThenTheNextGoodSampleStillAlerts()
    {
        using var root = new DataRootScope();
        var store = new AlertSettingsStore();
        store.Save(TestAlerts.Enabled());
        var timer = new FakeAlertTimer();
        var sampler = new FakeAlertSampler();
        var events = new List<ProAlertEvent>();
        var now = T0;
        using var monitor = new SystemAlertMonitor(notify: events.Add, sampler: sampler, store: store, clock: () => now, timer: timer);
        monitor.Start();

        sampler.Enqueue((SystemAlertReading?)null);
        monitor.ProcessSample();

        sampler.EnqueueThrow(new InvalidOperationException("sensor unavailable"));
        now = T0.AddMinutes(6);
        monitor.ProcessSample();

        sampler.Enqueue(TestAlerts.Reading(cpu: 95));
        now = T0.AddMinutes(7);
        monitor.ProcessSample();
        var alert = Assert.Single(events);
        Assert.Equal(95, alert.CurrentValue);
        Assert.Equal(T0.AddMinutes(7), alert.Timestamp);

        // A second problem inside the five-minute log cooldown is skipped silently: only two problem lines total.
        sampler.Enqueue((SystemAlertReading?)null);
        monitor.ProcessSample();
        Assert.Single(events);
        var log = root.ReadLog();
        Assert.Contains("ALERT_SAMPLE_SKIPPED", log);
        Assert.Contains("ALERT_SAMPLE_FAILED: sensor unavailable", log);
        Assert.Equal(2, log.Split('\n').Count(line => line.Contains("ALERT_SAMPLE_", StringComparison.Ordinal)));
        Assert.Contains("ALERT_FIRED kind=cpu value=95 threshold=90", log);
    }

    [Fact]
    public void NotifyFailure_IsLogged_AndTheOtherAlertsFromTheSameSampleAreStillDelivered()
    {
        using var root = new DataRootScope();
        var store = new AlertSettingsStore();
        store.Save(TestAlerts.Enabled());
        var timer = new FakeAlertTimer();
        var sampler = new FakeAlertSampler();
        var seen = new List<ProAlertKind>();
        Action<ProAlertEvent> notify = alert =>
        {
            seen.Add(alert.Kind);
            if (alert.Kind == ProAlertKind.Cpu) throw new InvalidOperationException("tray balloon unavailable");
        };
        using var monitor = new SystemAlertMonitor(notify: notify, sampler: sampler, store: store, clock: () => T0, timer: timer);
        monitor.Start();

        sampler.Enqueue(TestAlerts.Reading(cpu: 95, memory: 95, disk: 5));
        monitor.ProcessSample();

        Assert.Equal(new[] { ProAlertKind.Cpu, ProAlertKind.Memory, ProAlertKind.Disk }, seen);
        var log = root.ReadLog();
        Assert.Contains("ALERT_NOTIFY_FAILED kind=cpu: tray balloon unavailable", log);
        Assert.Equal(3, log.Split('\n').Count(line => line.Contains("ALERT_FIRED", StringComparison.Ordinal)));
    }

    [Fact]
    public void ReloadSettings_KeepsLastGoodOnCorruptFile_ThenAppliesNewThresholdsAndResetsState()
    {
        using var root = new DataRootScope();
        var store = new AlertSettingsStore();
        store.Save(TestAlerts.Enabled());
        var timer = new FakeAlertTimer();
        var sampler = new FakeAlertSampler();
        var events = new List<ProAlertEvent>();
        var now = T0;
        using var monitor = new SystemAlertMonitor(notify: events.Add, sampler: sampler, store: store, clock: () => now, timer: timer);
        monitor.Start();

        sampler.Enqueue(TestAlerts.Reading(cpu: 95));
        monitor.ProcessSample();
        Assert.Single(events);

        File.WriteAllText(root.AlertsPath, "{ broken");
        now = T0.AddSeconds(60);
        Assert.False(monitor.ReloadSettings());
        Assert.Equal(90, monitor.CurrentSettings.CpuPercent);
        Assert.True(monitor.IsRunning);
        Assert.Contains("ALERT_SETTINGS_LOAD_FAILED", root.ReadLog());

        // The last good (90%) settings stay active and the alert is still latched, so a 95% sample inside cooldown is quiet.
        sampler.Enqueue(TestAlerts.Reading(cpu: 95));
        monitor.ProcessSample();
        Assert.Single(events);

        store.Save(TestAlerts.Enabled(cpu: 50));
        Assert.True(monitor.ReloadSettings());
        Assert.Equal(50, monitor.CurrentSettings.CpuPercent);
        Assert.True(monitor.IsRunning);
        Assert.Contains("ALERT_SETTINGS_LOADED enabled=true cpu=50", root.ReadLog());

        // Changing the settings resets the evaluator, so 60% now breaches the new 50% threshold immediately.
        now = T0.AddSeconds(120);
        sampler.Enqueue(TestAlerts.Reading(cpu: 60));
        monitor.ProcessSample();
        Assert.Equal(2, events.Count);
        Assert.Equal(50, events[1].Threshold);
        Assert.Equal(60, events[1].CurrentValue);
    }

    [Fact]
    public void DryRun_LogsAlertFired_ButSkipsTheNotifyCallback()
    {
        using var root = new DataRootScope();
        var store = new AlertSettingsStore();
        store.Save(TestAlerts.Enabled());
        var previous = Environment.GetEnvironmentVariable(SystemAlertMonitor.DryRunEnvironmentVariable);
        try
        {
            Environment.SetEnvironmentVariable(SystemAlertMonitor.DryRunEnvironmentVariable, "1");
            var timer = new FakeAlertTimer();
            var sampler = new FakeAlertSampler();
            var notified = 0;
            using var monitor = new SystemAlertMonitor(notify: _ => notified++, sampler: sampler, store: store, clock: () => T0, timer: timer);
            monitor.Start();
            sampler.Enqueue(TestAlerts.Reading(cpu: 95));
            monitor.ProcessSample();

            Assert.Equal(0, notified);
            Assert.Contains("ALERT_FIRED kind=cpu value=95 threshold=90", root.ReadLog());
        }
        finally
        {
            Environment.SetEnvironmentVariable(SystemAlertMonitor.DryRunEnvironmentVariable, previous);
        }
    }

    [Fact]
    public void Dispose_StopsAndDisposesTheTimer_IsIdempotent_AndBlocksFurtherWork()
    {
        using var root = new DataRootScope();
        var store = new AlertSettingsStore();
        store.Save(TestAlerts.Enabled());
        var timer = new FakeAlertTimer();
        var sampler = new FakeAlertSampler();
        var monitor = new SystemAlertMonitor(notify: _ => { }, sampler: sampler, store: store, clock: () => T0, timer: timer);
        monitor.Start();
        Assert.True(timer.Enabled);

        monitor.Dispose();
        Assert.False(monitor.IsRunning);
        Assert.False(timer.Enabled);
        Assert.Equal(1, timer.DisposeCount);

        monitor.Dispose(); // idempotent
        Assert.Equal(1, timer.DisposeCount);
        monitor.ProcessSample();
        Assert.Equal(0, sampler.ReadCount);
        Assert.Throws<ObjectDisposedException>(() => monitor.Start());
        Assert.Throws<ObjectDisposedException>(() => monitor.ReloadSettings());
        Assert.Throws<ObjectDisposedException>(() => monitor.Interval = TimeSpan.FromSeconds(1));
    }
}
