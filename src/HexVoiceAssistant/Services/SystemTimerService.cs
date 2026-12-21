namespace HexVoiceAssistant;

/// <summary>Minimal one-shot scheduler used by <see cref="SystemTimerService"/>; injectable for deterministic tests.</summary>
public interface ITimerScheduler
{
    /// <summary>Schedules <paramref name="callback"/> once after <paramref name="dueTime"/>. Disposing the handle cancels it.</summary>
    ITimerHandle Schedule(TimeSpan dueTime, Action callback);
}

/// <summary>Cancellation handle for one scheduled callback.</summary>
public interface ITimerHandle : IDisposable
{
}

/// <summary>
/// Session-only one-shot voice timer state. One active timer at a time; starting another replaces it.
/// Time comes from an injectable clock and scheduling from an injectable scheduler so unit tests can
/// advance time deterministically. The timer is independent of the assistant's Start/Stop lifecycle and
/// only stops on Dispose (app shutdown). Nothing is persisted. All members are safe to call after Dispose.
/// </summary>
public sealed class SystemTimerService : IDisposable
{
    public sealed record TimerSnapshot(TimeSpan Duration, TimeSpan Remaining);

    public static readonly TimeSpan MaxDuration = TimeSpan.FromHours(24);

    private readonly Func<DateTimeOffset> _clock;
    private readonly ITimerScheduler _scheduler;
    private readonly object _gate = new();
    private ITimerHandle? _handle;
    private DateTimeOffset _dueAt;
    private TimeSpan _duration;
    private long _generation;
    private bool _active;
    private bool _disposed;

    /// <summary>Raised once when the active timer reaches zero (on a scheduler/thread-pool thread).</summary>
    public event Action<TimeSpan>? Fired;

    public SystemTimerService() : this(() => DateTimeOffset.UtcNow, new ThreadingTimerScheduler()) { }

    public SystemTimerService(Func<DateTimeOffset> clock, ITimerScheduler scheduler)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _scheduler = scheduler ?? throw new ArgumentNullException(nameof(scheduler));
    }

    public bool IsActive
    {
        get { lock (_gate) return _active && !_disposed; }
    }

    /// <summary>Active timer's original duration and remaining time, or null when none is running/disposed.</summary>
    public TimerSnapshot? Current
    {
        get
        {
            lock (_gate)
            {
                if (_disposed || !_active) return null;
                var remaining = _dueAt - _clock();
                if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
                return new TimerSnapshot(_duration, remaining);
            }
        }
    }

    public TimeSpan? Remaining => Current?.Remaining;

    /// <summary>
    /// Starts the single timer, replacing any active one. Returns true when an existing timer was replaced.
    /// Returns false after Dispose (never throws ObjectDisposedException).
    /// </summary>
    public bool Start(TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(duration));
        if (duration > MaxDuration) duration = MaxDuration;
        lock (_gate)
        {
            if (_disposed) return false;
            var replaced = _active;
            CancelHandleLocked();
            _duration = duration;
            _dueAt = _clock() + duration;
            _active = true;
            var generation = ++_generation;
            _handle = _scheduler.Schedule(duration, () => OnTimer(generation));
            return replaced;
        }
    }

    /// <summary>Cancels the active timer. Returns true when one was running; false when none or after Dispose.</summary>
    public bool Cancel()
    {
        lock (_gate)
        {
            if (_disposed || !_active) return false;
            _active = false;
            _generation++;
            CancelHandleLocked();
            return true;
        }
    }

    /// <summary>Stops and releases the timer. Safe to call more than once; no Fired event can follow.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _active = false;
            _generation++;
            CancelHandleLocked();
            Fired = null;
        }
        GC.SuppressFinalize(this);
    }

    private void OnTimer(long generation)
    {
        TimeSpan duration;
        lock (_gate)
        {
            if (_disposed || !_active || generation != _generation) return;
            var remaining = _dueAt - _clock();
            if (remaining > TimeSpan.FromMilliseconds(25))
            {
                // Fired early (clock step / coarse OS timer): wait out the rest under the same generation.
                CancelHandleLocked();
                _handle = _scheduler.Schedule(remaining, () => OnTimer(generation));
                return;
            }
            duration = _duration;
            _active = false;
            _generation++;
            CancelHandleLocked();
            _handle = null;
        }

        var handlers = Fired;
        if (handlers is null) return;
        foreach (Action<TimeSpan> handler in handlers.GetInvocationList())
        {
            try { handler(duration); }
            catch (Exception) { /* a listener failure must never take down the timer thread */ }
        }
    }

    private void CancelHandleLocked()
    {
        var handle = _handle;
        _handle = null;
        if (handle is null) return;
        try { handle.Dispose(); }
        catch (ObjectDisposedException) { }
    }

    /// <summary>Default scheduler backed by <see cref="System.Threading.Timer"/>.</summary>
    private sealed class ThreadingTimerScheduler : ITimerScheduler
    {
        public ITimerHandle Schedule(TimeSpan dueTime, Action callback)
        {
            var timer = new System.Threading.Timer(_ => callback(), null, dueTime, Timeout.InfiniteTimeSpan);
            return new Handle(timer);
        }

        private sealed class Handle : ITimerHandle
        {
            private System.Threading.Timer? _timer;
            public Handle(System.Threading.Timer timer) { _timer = timer; }
            public void Dispose() => Interlocked.Exchange(ref _timer, null)?.Dispose();
        }
    }
}
