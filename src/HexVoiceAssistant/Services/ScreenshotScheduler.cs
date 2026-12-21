namespace HexVoiceAssistant;

internal sealed record ScreenshotScheduleResult(bool Replaced, TimeSpan PreviousDelay, TimeSpan Delay);

/// <summary>
/// One pending scheduled screenshot at a time. A static thread-pool timer so a capture still fires while the
/// assistant is stopped or another command runs; one-shot (state cleared before capture) so it cannot double
/// fire, and disposed on process exit. Dry-run mode tracks pending/reschedule/cancel state without a timer or
/// any capture. All state transitions are locked; the capture itself runs outside the lock.
/// </summary>
internal static class ScreenshotScheduler
{
    private static readonly object Sync = new();
    private static System.Threading.Timer? _timer;
    private static bool _pending;
    private static bool _dryRun;
    private static TimeSpan _delay;
    private static Action<string>? _notify;
    private static Action<string>? _logInfo;
    private static Action<string>? _logWarn;
    private static Action<string, bool, string?>? _record;
    private static Func<string?>? _capture;
    private static Action? _fireAction;

    static ScreenshotScheduler()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) => ResetForTests();
    }

    public static bool HasPending
    {
        get { lock (Sync) return _pending; }
    }

    /// <summary>Schedules (or replaces) the single pending screenshot. Dry-run only remembers the pending state.</summary>
    public static ScreenshotScheduleResult Schedule(
        TimeSpan delay,
        bool dryRun,
        Action<string> notify,
        Action<string> logInfo,
        Action<string> logWarn,
        Func<string?> capture,
        Action<string, bool, string?>? record = null,
        Action? fireAction = null)
    {
        lock (Sync)
        {
            var replaced = _pending;
            var previous = _delay;
            _pending = true;
            _dryRun = dryRun;
            _delay = delay;
            _notify = notify;
            _logInfo = logInfo;
            _logWarn = logWarn;
            _capture = capture;
            _record = record;
            _fireAction = fireAction;

            _timer ??= new System.Threading.Timer(OnTimer, null, Timeout.Infinite, Timeout.Infinite);
            _timer.Change(Timeout.Infinite, Timeout.Infinite); // cancel any previous pending timer first
            if (!dryRun)
            {
                var milliseconds = (long)Math.Max(1, delay.TotalMilliseconds);
                _timer.Change((int)Math.Min(milliseconds, int.MaxValue), Timeout.Infinite);
            }
            return new ScreenshotScheduleResult(replaced, previous, delay);
        }
    }

    /// <summary>Cancels the pending screenshot. Returns false when nothing was scheduled.</summary>
    public static bool Cancel(Action<string> logInfo, out TimeSpan previousDelay)
    {
        lock (Sync)
        {
            previousDelay = _delay;
            if (!_pending) return false;
            _pending = false;
            _delay = TimeSpan.Zero;
            _capture = null;
            _notify = null;
            _record = null;
            _fireAction = null;
            _timer?.Change(Timeout.Infinite, Timeout.Infinite);
            try { logInfo("SCREENSHOT_SCHEDULED_CANCELLED"); } catch { }
            return true;
        }
    }

    private static void OnTimer(object? state)
    {
        Action<string>? notify = null;
        Action<string>? logInfo = null;
        Action<string>? logWarn = null;
        Action<string, bool, string?>? record = null;
        Func<string?>? capture = null;
        Action? fireAction = null;
        TimeSpan delay;
        lock (Sync)
        {
            if (!_pending || _dryRun) return;
            _pending = false; // one-shot: cleared before capture so the timer cannot fire twice
            delay = _delay;
            _delay = TimeSpan.Zero;
            notify = _notify;
            logInfo = _logInfo;
            logWarn = _logWarn;
            record = _record;
            capture = _capture;
            fireAction = _fireAction;
            _capture = null;
            _notify = null;
            _record = null;
            _fireAction = null;
            _timer?.Change(Timeout.Infinite, Timeout.Infinite);
        }

        try { logInfo?.Invoke("SCREENSHOT_TIMER_FIRED seconds=" + (int)Math.Round(delay.TotalSeconds)); } catch { }
        if (fireAction is not null)
        {
            // 0.33: ShareX-provider delayed screenshot — the executor's fire action does its own logging/notifications.
            try { fireAction(); }
            catch (Exception ex)
            {
                try { logWarn?.Invoke("SCREENSHOT_SCHEDULED_FAILED: " + ex.Message); } catch { }
                try { notify?.Invoke("I couldn't take the scheduled screenshot."); } catch { }
                try { record?.Invoke("Scheduled screenshot failed", false, ex.Message); } catch { }
            }
            return;
        }
        try
        {
            var path = capture?.Invoke();
            if (!string.IsNullOrWhiteSpace(path))
            {
                try { logInfo?.Invoke("SCREENSHOT_SAVED " + path); } catch { }
                try { notify?.Invoke("Screenshot saved to " + path); } catch { }
                try { record?.Invoke("Screenshot saved", true, path); } catch { }
            }
            else
            {
                try { logWarn?.Invoke("SCREENSHOT_SCHEDULED_FAILED: the screen could not be captured"); } catch { }
                try { notify?.Invoke("I couldn't take the scheduled screenshot."); } catch { }
                try { record?.Invoke("Scheduled screenshot failed", false, null); } catch { }
            }
        }
        catch (Exception ex)
        {
            try { logWarn?.Invoke("SCREENSHOT_SCHEDULED_FAILED: " + ex.Message); } catch { }
            try { notify?.Invoke("I couldn't take the scheduled screenshot."); } catch { }
            try { record?.Invoke("Scheduled screenshot failed", false, ex.Message); } catch { }
        }
    }

    /// <summary>Cancels/disposes everything (process exit and unit-test cleanup).</summary>
    public static void ResetForTests()
    {
        lock (Sync)
        {
            _pending = false;
            _dryRun = false;
            _delay = TimeSpan.Zero;
            _capture = null;
            _notify = null;
            _record = null;
            _fireAction = null;
            try { _timer?.Change(Timeout.Infinite, Timeout.Infinite); } catch { }
            try { _timer?.Dispose(); } catch { }
            _timer = null;
        }
    }
}
