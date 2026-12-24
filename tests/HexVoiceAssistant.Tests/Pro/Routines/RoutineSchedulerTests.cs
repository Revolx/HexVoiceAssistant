using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

// RoutineScheduler reads/writes routines.json via the process-wide HEXVOICE_DATA_ROOT, so these tests share the
// non-parallel settings-store collection with the other environment-variable tests.
[Collection(SettingsStoreCollection.Name)]
public class RoutineSchedulerTests
{
    private static readonly DateTime NineThirty = new(2026, 12, 24, 9, 30, 0, DateTimeKind.Unspecified);

    private sealed class FakeSchedulerTimer : IRoutineSchedulerTimer
    {
        public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(5);
        public bool Enabled { get; private set; }
        public bool Disposed { get; private set; }
        public event EventHandler? Tick;

        public void Start()
        {
            if (Disposed) throw new ObjectDisposedException(nameof(FakeSchedulerTimer));
            Enabled = true;
        }

        public void Stop() => Enabled = false;

        public void Dispose()
        {
            Enabled = false;
            Disposed = true;
            Tick = null;
        }

        public void RaiseTick() => Tick?.Invoke(this, EventArgs.Empty);
    }

    private static VoiceRoutine Daily(string name, int hour, int minute, string step = "lock computer") =>
        new(name, Array.Empty<string>(), new[] { step }, RoutineSchedule.Daily(new TimeOnly(hour, minute)));

    private static VoiceRoutine Once(string name, DateOnly date, int hour, int minute, string step = "lock computer") =>
        new(name, Array.Empty<string>(), new[] { step }, RoutineSchedule.Once(date, new TimeOnly(hour, minute)));

    [Fact]
    public async Task Once_DueNow_FiresOnce_AndPersistsItsOccurrenceKey()
    {
        using var data = new RoutineTempData();
        RoutineStore.Save(new[] { Once("One-off", new DateOnly(2026, 12, 24), 9, 29) });
        var fired = new List<VoiceRoutine>();
        var timer = new FakeSchedulerTimer();
        using var scheduler = new RoutineScheduler((routine, _) => { fired.Add(routine); return Task.CompletedTask; }, () => NineThirty, timer);
        scheduler.Start();
        Assert.True(timer.Enabled);
        Assert.True(scheduler.IsRunning);

        Assert.Equal(1, await scheduler.ProcessDueAsync());
        Assert.Single(fired);
        Assert.Equal("One-off", fired[0].Name);
        Assert.Equal(new[] { "lock computer" }, fired[0].Steps.ToArray());
        Assert.Equal("2026-12-24T09:29", fired[0].Schedule!.LastRunKey);
        Assert.Equal("2026-12-24T09:29", RoutineStore.Load()[0].Schedule!.LastRunKey);

        // Same occurrence: a second tick does nothing.
        Assert.Equal(0, await scheduler.ProcessDueAsync());
        Assert.Single(fired);
    }

    [Fact]
    public async Task Once_BeforeItsTime_DoesNotFire()
    {
        using var data = new RoutineTempData();
        RoutineStore.Save(new[] { Once("Later", new DateOnly(2026, 12, 24), 10, 0) });
        var calls = 0;
        var timer = new FakeSchedulerTimer();
        using var scheduler = new RoutineScheduler((_, _) => { Interlocked.Increment(ref calls); return Task.CompletedTask; }, () => NineThirty, timer);
        scheduler.Start();

        Assert.Equal(0, await scheduler.ProcessDueAsync());
        Assert.Equal(0, calls);
        Assert.Null(RoutineStore.Load()[0].Schedule!.LastRunKey);
    }

    [Fact]
    public async Task Once_Fired_DoesNotRerunAfterARestart()
    {
        using var data = new RoutineTempData();
        RoutineStore.Save(new[] { Once("One-off", new DateOnly(2026, 12, 24), 9, 0) });
        var firstCalls = 0;
        var firstTimer = new FakeSchedulerTimer();
        using (var first = new RoutineScheduler((_, _) => { Interlocked.Increment(ref firstCalls); return Task.CompletedTask; }, () => NineThirty, firstTimer))
        {
            first.Start();
            Assert.Equal(1, await first.ProcessDueAsync());
        }
        Assert.Equal(1, firstCalls);

        // A fresh scheduler (as after an app restart), later the same day: the persisted LastRunKey blocks a rerun.
        var restartCalls = 0;
        var restartTimer = new FakeSchedulerTimer();
        using var restarted = new RoutineScheduler((_, _) => { Interlocked.Increment(ref restartCalls); return Task.CompletedTask; }, () => new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Unspecified), restartTimer);
        restarted.Start();
        Assert.Equal(0, await restarted.ProcessDueAsync());
        Assert.Equal(0, restartCalls);
        Assert.Equal("2026-12-24T09:00", RoutineStore.Load()[0].Schedule!.LastRunKey);
    }

    [Fact]
    public async Task Once_MissedWhileClosed_CatchesUpExactlyOnceWhenStarted()
    {
        using var data = new RoutineTempData();
        RoutineStore.Save(new[] { Once("Missed", new DateOnly(2026, 12, 23), 8, 0) });
        var calls = 0;
        var timer = new FakeSchedulerTimer();
        using var scheduler = new RoutineScheduler((_, _) => { Interlocked.Increment(ref calls); return Task.CompletedTask; }, () => NineThirty, timer);
        scheduler.Start();

        Assert.Equal(1, await scheduler.ProcessDueAsync());
        Assert.Equal(1, calls);
        Assert.Equal("2026-12-23T08:00", RoutineStore.Load()[0].Schedule!.LastRunKey);
        Assert.Equal(0, await scheduler.ProcessDueAsync());
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Daily_FiresOncePerDay_AtOrAfterItsTime()
    {
        using var data = new RoutineTempData();
        RoutineStore.Save(new[] { Daily("Daily", 7, 30) });
        var now = new DateTime(2026, 12, 24, 7, 0, 0, DateTimeKind.Unspecified);
        var calls = 0;
        var timer = new FakeSchedulerTimer();
        using var scheduler = new RoutineScheduler((_, _) => { Interlocked.Increment(ref calls); return Task.CompletedTask; }, () => now, timer);
        scheduler.Start();

        Assert.Equal(0, await scheduler.ProcessDueAsync()); // 07:00 is before 07:30
        now = new DateTime(2026, 12, 24, 7, 30, 0, DateTimeKind.Unspecified);
        Assert.Equal(1, await scheduler.ProcessDueAsync());
        Assert.Equal("2026-12-24T07:30", RoutineStore.Load()[0].Schedule!.LastRunKey);
        now = new DateTime(2026, 12, 24, 23, 59, 0, DateTimeKind.Unspecified);
        Assert.Equal(0, await scheduler.ProcessDueAsync()); // already ran today
        now = new DateTime(2026, 12, 25, 7, 29, 0, DateTimeKind.Unspecified);
        Assert.Equal(0, await scheduler.ProcessDueAsync()); // next day, before 07:30
        now = new DateTime(2026, 12, 25, 7, 30, 0, DateTimeKind.Unspecified);
        Assert.Equal(1, await scheduler.ProcessDueAsync());
        Assert.Equal(2, calls);
        Assert.Equal("2026-12-25T07:30", RoutineStore.Load()[0].Schedule!.LastRunKey);
    }

    [Fact]
    public async Task Daily_AlreadyRecordedForToday_DoesNotFire_ButAYesterdayKeyAllowsCatchUp()
    {
        using var data = new RoutineTempData();
        RoutineStore.Save(new[] { Daily("Ran today", 7, 30) with { Schedule = Daily("Ran today", 7, 30).Schedule! with { LastRunKey = "2026-12-24T07:30" } } });
        var calls = 0;
        var timer = new FakeSchedulerTimer();
        using (var scheduler = new RoutineScheduler((_, _) => { Interlocked.Increment(ref calls); return Task.CompletedTask; }, () => NineThirty, timer))
        {
            scheduler.Start();
            Assert.Equal(0, await scheduler.ProcessDueAsync());
        }
        Assert.Equal(0, calls);

        // Yesterday's key does not cover today: a daily routine that never ran today catches up once when due.
        RoutineStore.Save(new[] { Daily("Ran yesterday", 7, 30) with { Schedule = Daily("Ran yesterday", 7, 30).Schedule! with { LastRunKey = "2026-12-23T07:30" } } });
        var catchUpCalls = 0;
        var catchUpTimer = new FakeSchedulerTimer();
        using var catchUp = new RoutineScheduler((_, _) => { Interlocked.Increment(ref catchUpCalls); return Task.CompletedTask; }, () => NineThirty, catchUpTimer);
        catchUp.Start();
        Assert.Equal(1, await catchUp.ProcessDueAsync());
        Assert.Equal(1, catchUpCalls);
        Assert.Equal("2026-12-24T07:30", RoutineStore.Load()[0].Schedule!.LastRunKey);
    }

    [Fact]
    public async Task MultipleDueRoutines_FireInListOrder_AndUnscheduledOrFutureOnesAreSkipped()
    {
        using var data = new RoutineTempData();
        RoutineStore.Save(new[]
        {
            Once("A once", new DateOnly(2026, 12, 24), 9, 0),
            new VoiceRoutine("B voice only", new[] { "trigger b" }, new[] { "show desktop" }),
            Daily("C daily", 9, 0),
            Once("D future", new DateOnly(2026, 12, 24), 10, 0),
        });
        var order = new List<string>();
        var timer = new FakeSchedulerTimer();
        using var scheduler = new RoutineScheduler((routine, _) => { order.Add(routine.Name); return Task.CompletedTask; }, () => NineThirty, timer);
        scheduler.Start();

        Assert.Equal(2, await scheduler.ProcessDueAsync());
        Assert.Equal(new[] { "A once", "C daily" }, order.ToArray());
        var stored = RoutineStore.Load();
        Assert.Equal("2026-12-24T09:00", stored[0].Schedule!.LastRunKey);
        Assert.Null(stored[1].Schedule);
        Assert.Equal("2026-12-24T09:00", stored[2].Schedule!.LastRunKey);
        Assert.Null(stored[3].Schedule!.LastRunKey);
    }

    [Fact]
    public async Task OverlappingPasses_DoNotDoubleFire_WhileASlowRoutineIsStillRunning()
    {
        using var data = new RoutineTempData();
        RoutineStore.Save(new[] { Daily("Slow", 7, 30) });
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var timer = new FakeSchedulerTimer();
        using var scheduler = new RoutineScheduler(async (_, _) =>
        {
            Interlocked.Increment(ref calls);
            entered.TrySetResult(true);
            await release.Task;
        }, () => NineThirty, timer);
        scheduler.Start();

        var firstPass = scheduler.ProcessDueAsync();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0, await scheduler.ProcessDueAsync()); // pass in flight: ignored
        Assert.Equal(0, await scheduler.ProcessDueAsync());
        release.SetResult(true);
        Assert.Equal(1, await firstPass);
        Assert.Equal(1, calls);
        Assert.Equal("2026-12-24T07:30", RoutineStore.Load()[0].Schedule!.LastRunKey);
        Assert.Equal(0, await scheduler.ProcessDueAsync());
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task CallbackFailure_IsCaughtAndDoesNotRetryTheOccurrence()
    {
        using var data = new RoutineTempData();
        RoutineStore.Save(new[] { Daily("Broken", 7, 30) });
        var calls = 0;
        var timer = new FakeSchedulerTimer();
        using var scheduler = new RoutineScheduler((_, _) =>
        {
            Interlocked.Increment(ref calls);
            throw new InvalidOperationException("boom");
        }, () => NineThirty, timer);
        scheduler.Start();

        // The pass reports the occurrence as started, does not throw, and keeps it recorded so it is not retried.
        Assert.Equal(1, await scheduler.ProcessDueAsync());
        Assert.Equal(1, calls);
        Assert.Equal("2026-12-24T07:30", RoutineStore.Load()[0].Schedule!.LastRunKey);
        Assert.Equal(0, await scheduler.ProcessDueAsync());
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task NotStarted_AndStoppedSchedulers_DoNothing()
    {
        using var data = new RoutineTempData();
        RoutineStore.Save(new[] { Daily("Daily", 7, 30) });
        var calls = 0;
        var timer = new FakeSchedulerTimer();
        using var scheduler = new RoutineScheduler((_, _) => { Interlocked.Increment(ref calls); return Task.CompletedTask; }, () => NineThirty, timer);

        Assert.False(scheduler.IsRunning);
        Assert.Equal(0, await scheduler.ProcessDueAsync());
        Assert.Equal(0, calls);
        Assert.Equal(TimeSpan.FromSeconds(5), scheduler.Interval);

        scheduler.Start();
        Assert.True(scheduler.IsRunning);
        scheduler.Stop();
        Assert.False(scheduler.IsRunning);
        Assert.False(timer.Enabled);
        Assert.Equal(0, await scheduler.ProcessDueAsync());
        Assert.Equal(0, calls);
        Assert.Null(RoutineStore.Load()[0].Schedule!.LastRunKey);

        scheduler.Start(); // resumes and still sees the same, as-yet-unrecorded occurrence
        Assert.Equal(1, await scheduler.ProcessDueAsync());
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task TimerTick_RunsADueRoutine_AndASecondTickDoesNotRefire()
    {
        using var data = new RoutineTempData();
        RoutineStore.Save(new[] { Daily("Tick", 7, 30) });
        var fired = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var timer = new FakeSchedulerTimer();
        using var scheduler = new RoutineScheduler((_, _) =>
        {
            Interlocked.Increment(ref calls);
            fired.TrySetResult(true);
            return Task.CompletedTask;
        }, () => NineThirty, timer);
        scheduler.Start();

        timer.RaiseTick();
        await fired.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, calls);
        Assert.Equal("2026-12-24T07:30", RoutineStore.Load()[0].Schedule!.LastRunKey);

        timer.RaiseTick();
        await Task.Delay(200);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task RequestCheck_RunsADueRoutineWithoutWaitingForATick()
    {
        using var data = new RoutineTempData();
        RoutineStore.Save(new[] { Daily("Check", 7, 30) });
        var fired = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var timer = new FakeSchedulerTimer();
        using var scheduler = new RoutineScheduler((_, _) =>
        {
            Interlocked.Increment(ref calls);
            fired.TrySetResult(true);
            return Task.CompletedTask;
        }, () => NineThirty, timer);

        scheduler.RequestCheck(); // not started: no-op
        await Task.Delay(100);
        Assert.Equal(0, calls);

        scheduler.Start();
        scheduler.RequestCheck();
        await fired.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task CorruptStore_IsHandledWithoutThrowingOrFiring()
    {
        using var data = new RoutineTempData();
        Directory.CreateDirectory(data.Root);
        File.WriteAllText(data.FilePath, "{ definitely not routines json");
        var calls = 0;
        var timer = new FakeSchedulerTimer();
        using var scheduler = new RoutineScheduler((_, _) => { Interlocked.Increment(ref calls); return Task.CompletedTask; }, () => NineThirty, timer);
        scheduler.Start();

        Assert.Equal(0, await scheduler.ProcessDueAsync());
        Assert.Equal(0, calls);
        Assert.Equal("{ definitely not routines json", File.ReadAllText(data.FilePath));
    }

    [Fact]
    public async Task Dispose_StopsTheTimer_PreventsFurtherChecks_AndIsIdempotent()
    {
        using var data = new RoutineTempData();
        RoutineStore.Save(new[] { Daily("Daily", 7, 30) });
        var calls = 0;
        var timer = new FakeSchedulerTimer();
        var scheduler = new RoutineScheduler((_, _) => { Interlocked.Increment(ref calls); return Task.CompletedTask; }, () => NineThirty, timer);
        scheduler.Start();
        scheduler.Dispose();

        Assert.False(timer.Enabled);
        Assert.True(timer.Disposed);
        Assert.Equal(0, await scheduler.ProcessDueAsync());
        Assert.Equal(0, calls);
        Assert.Throws<ObjectDisposedException>(() => scheduler.Start());
        scheduler.Dispose(); // safe twice
        Assert.Null(RoutineStore.Load()[0].Schedule!.LastRunKey);
    }

    [Fact]
    public void Constructor_AndInterval_ValidateTheirArguments()
    {
        Assert.Throws<ArgumentNullException>(() => new RoutineScheduler(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RoutineScheduler((_, _) => Task.CompletedTask, interval: TimeSpan.Zero));
        var timer = new FakeSchedulerTimer { Interval = TimeSpan.FromSeconds(9) };
        using var scheduler = new RoutineScheduler((_, _) => Task.CompletedTask, timer: timer, interval: TimeSpan.FromSeconds(2));
        Assert.Equal(TimeSpan.FromSeconds(2), timer.Interval);
        Assert.Throws<ArgumentOutOfRangeException>(() => scheduler.Interval = TimeSpan.FromSeconds(-1));
    }
}
