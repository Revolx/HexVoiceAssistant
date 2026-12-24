namespace HexVoiceAssistant;

/// <summary>
/// Minimal timer seam for <see cref="RoutineScheduler"/>. The default implementation wraps a
/// <see cref="System.Windows.Forms.Timer"/> so ticks run on the UI thread while the app's message loop is running.
/// Unit tests inject a fake and call <see cref="RoutineScheduler.ProcessDueAsync"/> (or raise Tick) without waiting
/// on real time.
/// </summary>
public interface IRoutineSchedulerTimer : IDisposable
{
    TimeSpan Interval { get; set; }
    bool Enabled { get; }
    event EventHandler? Tick;
    void Start();
    void Stop();
}

/// <summary>Default WinForms timer (UI-thread ticks; the scheduled callback itself is dispatched off the UI thread).</summary>
internal sealed class WinFormsRoutineSchedulerTimer : IRoutineSchedulerTimer
{
    private readonly System.Windows.Forms.Timer _timer;
    private bool _disposed;

    public WinFormsRoutineSchedulerTimer(TimeSpan interval)
    {
        _timer = new System.Windows.Forms.Timer { Interval = ToMilliseconds(interval) };
        _timer.Tick += OnTimerTick;
    }

    public event EventHandler? Tick;

    public TimeSpan Interval
    {
        get => TimeSpan.FromMilliseconds(_timer.Interval);
        set
        {
            if (_disposed) throw new ObjectDisposedException(nameof(WinFormsRoutineSchedulerTimer));
            _timer.Interval = ToMilliseconds(value);
        }
    }

    public bool Enabled => !_disposed && _timer.Enabled;

    public void Start()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(WinFormsRoutineSchedulerTimer));
        _timer.Start();
    }

    public void Stop()
    {
        if (_disposed) return;
        _timer.Stop();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Tick -= OnTimerTick;
        _timer.Stop();
        _timer.Dispose();
    }

    private void OnTimerTick(object? sender, EventArgs e) => Tick?.Invoke(this, EventArgs.Empty);

    private static int ToMilliseconds(TimeSpan value)
    {
        if (value <= TimeSpan.Zero) return 1;
        if (value.TotalMilliseconds >= int.MaxValue) return int.MaxValue;
        return Math.Max(1, (int)Math.Round(value.TotalMilliseconds));
    }
}

/// <summary>
/// 0.46 in-app scheduler for Pro routines with an optional <see cref="RoutineSchedule"/>. It runs only while the app
/// is open (an in-app timer, independent of whether the assistant is listening); there is no Windows Task Scheduler
/// entry, service or background process. Each tick reads routines.json, asks <see cref="RoutineSchedules.DueKey"/>
/// which routines are due, records the occurrence key in that routine's <c>lastRunKey</c> BEFORE executing (so a
/// restart or a slow run cannot double-fire), logs metadata only, and awaits the injected execute callback. The host
/// supplies <see cref="VoiceAssistantService.RunScheduledRoutineAsync"/> as that callback so scheduled runs use the
/// exact same routine/step pipeline as voice-triggered routines. Callbacks are dispatched off the UI thread via
/// <see cref="Task.Run(Func{Task})"/>; the callback is responsible for marshaling any UI it needs.
/// </summary>
/// <remarks>
/// Due semantics: Once fires on the first tick at/after its local date+time and never again once its occurrence key
/// is recorded (<c>yyyy-MM-ddTHH:mm</c>). Daily fires on the first tick at/after today's local time and once per day
/// (<c>daily</c> occurrence key = today's date + its time). A due occurrence that was missed because the app was
/// closed catches up on the first tick after the app is open again, still at most once. A failing callback keeps the
/// occurrence recorded, so a broken step is not retried every tick. Ticks are single-flight: a tick that arrives while
/// the previous pass or a slow step is still running returns 0 without touching the store. A load/save failure logs
/// and leaves the occurrence unrecorded for a later tick. The timer is started/stopped by the host when Pro is
/// unlocked/lost and disposed with the form; every log line is metadata only (routine name, kind, occurrence key).
/// </remarks>
public sealed class RoutineScheduler : IDisposable
{
    /// <summary>Normal schedule check cadence: five seconds (same as the alert monitor).</summary>
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(5);

    private readonly Func<VoiceRoutine, CancellationToken, Task> _execute;
    private readonly Func<DateTime> _clock;
    private readonly IRoutineSchedulerTimer _timer;
    private readonly CancellationTokenSource _disposeCts = new();
    private int _busy;
    private bool _started;
    private bool _disposed;

    /// <param name="execute">Runs one due routine (typically <see cref="VoiceAssistantService.RunScheduledRoutineAsync"/>).</param>
    /// <param name="clock">Local time source; defaults to <see cref="DateTime.Now"/>.</param>
    /// <param name="timer">Timer seam; defaults to a WinForms UI-thread timer at <paramref name="interval"/>.</param>
    /// <param name="interval">Check cadence; defaults to five seconds. Applied to the timer (also when one is injected).</param>
    public RoutineScheduler(
        Func<VoiceRoutine, CancellationToken, Task> execute,
        Func<DateTime>? clock = null,
        IRoutineSchedulerTimer? timer = null,
        TimeSpan? interval = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _clock = clock ?? (() => DateTime.Now);
        if (interval is { } requested && requested <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(interval), "The routine schedule interval must be greater than zero.");
        if (timer is null)
        {
            _timer = new WinFormsRoutineSchedulerTimer(interval ?? DefaultInterval);
        }
        else
        {
            _timer = timer;
            if (interval is { } injected) _timer.Interval = injected;
        }
        _timer.Tick += OnTimerTick;
    }

    /// <summary>True while started and the timer is active (false after Stop/Dispose).</summary>
    public bool IsRunning => !_disposed && _started && _timer.Enabled;

    /// <summary>Check cadence; must be greater than zero.</summary>
    public TimeSpan Interval
    {
        get => _timer.Interval;
        set
        {
            ThrowIfDisposed();
            if (value <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(value), "The routine schedule interval must be greater than zero.");
            _timer.Interval = value;
        }
    }

    /// <summary>Starts the timer. Idempotent; Start after Dispose throws <see cref="ObjectDisposedException"/>.</summary>
    public void Start()
    {
        ThrowIfDisposed();
        if (_started) return;
        _started = true;
        _timer.Start();
    }

    /// <summary>Stops future ticks immediately. A pass already in flight finishes; Start resumes later.</summary>
    public void Stop()
    {
        if (_disposed) return;
        _started = false;
        try { _timer.Stop(); } catch { }
    }

    /// <summary>Kicks an immediate due check (for example after the routines dialog saved) without waiting for a tick.</summary>
    public void RequestCheck()
    {
        if (!_disposed && _started) _ = ProcessDueAsync();
    }

    /// <summary>
    /// Checks routines.json once and starts every due routine, in list order. Returns how many due occurrences were
    /// recorded and started by this pass (0 when not started, disposed, another pass is in flight, or nothing is due).
    /// This is what the timer tick calls; unit tests call it directly with an injected clock/timer, so no message loop
    /// or real waiting is needed. Never throws for a store/callback failure: those are logged as warnings.
    /// </summary>
    public async Task<int> ProcessDueAsync()
    {
        if (_disposed || !_started) return 0;
        if (Interlocked.Exchange(ref _busy, 1) == 1) return 0;
        var fired = 0;
        var token = _disposeCts.Token;
        try
        {
            IReadOnlyList<VoiceRoutine> routines;
            try
            {
                routines = RoutineStore.Load();
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                AppLog.Warn("ROUTINE_SCHEDULE_LOAD_FAILED: " + ex.Message);
                return 0;
            }

            var now = _clock();
            for (var i = 0; i < routines.Count; i++)
            {
                if (_disposed) break;
                var routine = routines[i];
                if (routine.Schedule is null) continue;
                var key = RoutineSchedules.DueKey(routine.Schedule, now);
                if (key is null) continue;

                // Persist the occurrence key BEFORE running any step. If the app closes or crashes mid-run the key is
                // already on disk, so a restart cannot double-fire; the single-flight guard covers a slow in-flight run.
                var marked = routine with { Schedule = routine.Schedule with { LastRunKey = key } };
                var candidate = routines.ToList();
                candidate[i] = marked;
                try
                {
                    RoutineStore.Save(candidate);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
                {
                    AppLog.Warn("ROUTINE_SCHEDULE_SAVE_FAILED name=" + routine.Name + ": " + ex.Message);
                    break; // not marked and not run: try again on a later tick
                }
                routines = candidate;
                fired++;
                var kindText = routine.Schedule.Kind == RoutineScheduleKind.Once ? "once" : "daily";
                AppLog.Info("ROUTINE_SCHEDULE_FIRED name=" + routine.Name + " kind=" + kindText + " key=" + key);
                try
                {
                    await Task.Run(() => _execute(marked, token), token).ConfigureAwait(false);
                    AppLog.Info("ROUTINE_SCHEDULE_DONE name=" + routine.Name + " ok=true");
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested || _disposed)
                {
                    AppLog.Info("ROUTINE_SCHEDULE_CANCELLED name=" + routine.Name);
                }
                catch (Exception ex)
                {
                    // The occurrence stays recorded: a failing routine must not retry on every tick or on restart.
                    AppLog.Warn("ROUTINE_SCHEDULE_FAILED name=" + routine.Name + ": " + ex.Message);
                }
            }
            return fired;
        }
        catch (Exception ex)
        {
            // A timer callback must never take down the UI thread.
            AppLog.Warn("ROUTINE_SCHEDULE_ERROR: " + ex.Message);
            return fired;
        }
        finally
        {
            Interlocked.Exchange(ref _busy, 0);
        }
    }

    /// <summary>Stops and disposes the timer and cancels an in-flight scheduled run. Safe to call more than once.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _started = false;
        try
        {
            _timer.Tick -= OnTimerTick;
            _timer.Stop();
            _timer.Dispose();
        }
        catch
        {
            // Best effort: a timer that is already gone must not stop the app from closing.
        }
        try { _disposeCts.Cancel(); } catch { }
        GC.SuppressFinalize(this);
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        if (_disposed || !_started) return;
        _ = ProcessDueAsync();
    }

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(RoutineScheduler));
    }
}
