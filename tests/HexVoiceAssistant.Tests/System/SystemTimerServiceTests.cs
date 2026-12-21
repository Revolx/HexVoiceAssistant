using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SystemTimerServiceTests
{
    private sealed class FakeClock
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    }

    private sealed class FakeScheduler : ITimerScheduler
    {
        private readonly FakeClock _clock;
        public FakeScheduler(FakeClock clock) => _clock = clock;
        public List<FakeTimer> Timers { get; } = new();
        public ITimerHandle Schedule(TimeSpan dueTime, Action callback)
        {
            var timer = new FakeTimer(_clock.Now + dueTime, callback);
            Timers.Add(timer);
            return timer;
        }

        public void Advance(TimeSpan by)
        {
            _clock.Now += by;
            foreach (var timer in Timers.ToList())
            {
                if (timer.Disposed || timer.Fired || timer.DueAt > _clock.Now) continue;
                timer.Fired = true;
                timer.Callback();
            }
        }
    }

    private sealed class FakeTimer : ITimerHandle
    {
        public FakeTimer(DateTimeOffset dueAt, Action callback)
        {
            DueAt = dueAt;
            Callback = callback;
        }
        public DateTimeOffset DueAt { get; }
        public Action Callback { get; }
        public bool Disposed { get; private set; }
        public bool Fired { get; set; }
        public void Dispose() => Disposed = true;
    }

    private static (SystemTimerService Service, FakeClock Clock, FakeScheduler Scheduler, List<TimeSpan> Fired) Create()
    {
        var clock = new FakeClock();
        var scheduler = new FakeScheduler(clock);
        var service = new SystemTimerService(() => clock.Now, scheduler);
        var fired = new List<TimeSpan>();
        service.Fired += d => fired.Add(d);
        return (service, clock, scheduler, fired);
    }

    [Fact]
    public void Start_CountsDownAndFiresOnceAtZero()
    {
        var (service, _, scheduler, fired) = Create();
        using var keepAlive = service;
        Assert.False(service.IsActive);
        Assert.Null(service.Current);

        Assert.False(service.Start(TimeSpan.FromMinutes(5)));
        Assert.True(service.IsActive);
        Assert.Equal(TimeSpan.FromMinutes(5), service.Current!.Duration);
        Assert.Equal(TimeSpan.FromMinutes(5), service.Current!.Remaining);

        scheduler.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(TimeSpan.FromMinutes(3), service.Current!.Remaining);
        scheduler.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(TimeSpan.FromMinutes(1), service.Current!.Remaining);
        Assert.Empty(fired);

        scheduler.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(new[] { TimeSpan.FromMinutes(5) }, fired);
        Assert.False(service.IsActive);
        Assert.Null(service.Current);
        Assert.False(service.Cancel());

        scheduler.Advance(TimeSpan.FromHours(1));
        Assert.Single(fired);
    }

    [Fact]
    public void Start_WhileActive_ReplacesTheOldTimerAndReportsReset()
    {
        var (service, _, scheduler, fired) = Create();
        using var keepAlive = service;
        Assert.False(service.Start(TimeSpan.FromMinutes(5)));
        scheduler.Advance(TimeSpan.FromMinutes(1));

        Assert.True(service.Start(TimeSpan.FromMinutes(10)));
        Assert.Equal(TimeSpan.FromMinutes(10), service.Current!.Duration);
        Assert.Equal(TimeSpan.FromMinutes(10), service.Current!.Remaining);

        scheduler.Advance(TimeSpan.FromMinutes(4)); // the old 5-minute timer's due time passes; it must not fire
        Assert.Empty(fired);
        Assert.Equal(TimeSpan.FromMinutes(6), service.Current!.Remaining);

        scheduler.Advance(TimeSpan.FromMinutes(6));
        Assert.Equal(new[] { TimeSpan.FromMinutes(10) }, fired);
        Assert.Null(service.Current);
    }

    [Fact]
    public void Cancel_StopsTimer_NoFireAndNoSecondCancel()
    {
        var (service, _, scheduler, fired) = Create();
        using var keepAlive = service;
        service.Start(TimeSpan.FromMinutes(1));
        Assert.True(service.Cancel());
        Assert.False(service.IsActive);
        Assert.Null(service.Current);
        Assert.False(service.Cancel());
        scheduler.Advance(TimeSpan.FromHours(1));
        Assert.Empty(fired);
    }

    [Fact]
    public void Cancel_WhenNoTimer_ReturnsFalse()
    {
        var (service, _, _, _) = Create();
        using var keepAlive = service;
        Assert.False(service.Cancel());
        Assert.Null(service.Current);
    }

    [Fact]
    public void Dispose_StopsTimer_NoFireAfterward_AndMembersAreSafe()
    {
        var (service, _, scheduler, fired) = Create();
        service.Start(TimeSpan.FromMinutes(1));
        service.Dispose();
        Assert.False(service.IsActive);
        Assert.Null(service.Current);
        Assert.Null(service.Remaining);
        Assert.False(service.Cancel());
        Assert.False(service.Start(TimeSpan.FromMinutes(1)));
        service.Dispose(); // idempotent
        scheduler.Advance(TimeSpan.FromHours(2));
        Assert.Empty(fired);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-60)]
    public void Start_ZeroOrNegative_Throws(int seconds)
    {
        var (service, _, _, _) = Create();
        using var keepAlive = service;
        Assert.Throws<ArgumentOutOfRangeException>(() => service.Start(TimeSpan.FromSeconds(seconds)));
        Assert.Null(service.Current);
    }

    [Fact]
    public void Start_LongerThan24Hours_ClampsTo24Hours()
    {
        var (service, _, scheduler, fired) = Create();
        using var keepAlive = service;
        service.Start(TimeSpan.FromHours(25));
        Assert.Equal(TimeSpan.FromHours(24), service.Current!.Duration);
        scheduler.Advance(TimeSpan.FromHours(24));
        Assert.Equal(new[] { TimeSpan.FromHours(24) }, fired);
    }

    [Fact]
    public void Remaining_NeverGoesNegative_WhenTheClockPassesDue()
    {
        var (service, clock, _, _) = Create();
        using var keepAlive = service;
        service.Start(TimeSpan.FromSeconds(30));
        clock.Now = clock.Now.AddMinutes(2);
        Assert.Equal(TimeSpan.Zero, service.Current!.Remaining);
        Assert.True(service.IsActive);
    }

    [Fact]
    public void EarlyCallback_ReschedulesForTheRemainder_InsteadOfFiringEarly()
    {
        var (service, _, scheduler, fired) = Create();
        using var keepAlive = service;
        service.Start(TimeSpan.FromMinutes(1));
        Assert.Single(scheduler.Timers);
        var first = scheduler.Timers[0];
        first.Fired = true;
        first.Callback(); // invoke before the clock reaches the due time
        Assert.Empty(fired);
        Assert.True(service.IsActive);
        Assert.True(first.Disposed);
        Assert.Equal(2, scheduler.Timers.Count);
        Assert.Equal(scheduler.Timers[0].DueAt, scheduler.Timers[1].DueAt);

        scheduler.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(new[] { TimeSpan.FromMinutes(1) }, fired);
    }

    [Fact]
    public void Fired_OneThrowingHandler_DoesNotStopLaterHandlers()
    {
        var clock = new FakeClock();
        var scheduler = new FakeScheduler(clock);
        using var service = new SystemTimerService(() => clock.Now, scheduler);
        var fired = new List<TimeSpan>();
        service.Fired += _ => throw new InvalidOperationException("boom");
        service.Fired += d => fired.Add(d);

        service.Start(TimeSpan.FromSeconds(2));
        scheduler.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(new[] { TimeSpan.FromSeconds(2) }, fired);
        Assert.Null(service.Current);
    }

    [Fact]
    public void DefaultConstructor_StartsAndCancelsWithoutFiring()
    {
        using var service = new SystemTimerService();
        Assert.False(service.Start(TimeSpan.FromMinutes(1)));
        Assert.True(service.IsActive);
        Assert.NotNull(service.Current);
        Assert.True(service.Cancel());
        Assert.Null(service.Current);
    }
}