using System.Globalization;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Minimal timer seam for <see cref="SystemAlertMonitor"/>. The default implementation wraps a
/// <see cref="System.Windows.Forms.Timer"/> so ticks and the notify callback run on the UI thread while the app's
/// message loop is running. Unit tests inject a fake and raise <see cref="Tick"/> (or call
/// <see cref="SystemAlertMonitor.ProcessSample"/>) without waiting on real time.
/// </summary>
public interface ISystemAlertTimer : IDisposable
{
    TimeSpan Interval { get; set; }
    bool Enabled { get; }
    event EventHandler? Tick;
    void Start();
    void Stop();
}

/// <summary>Default WinForms timer (UI-thread ticks; no work happens on a thread pool thread).</summary>
internal sealed class WinFormsSystemAlertTimer : ISystemAlertTimer
{
    private readonly System.Windows.Forms.Timer _timer;
    private bool _disposed;

    public WinFormsSystemAlertTimer(TimeSpan interval)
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
            if (_disposed) throw new ObjectDisposedException(nameof(WinFormsSystemAlertTimer));
            _timer.Interval = ToMilliseconds(value);
        }
    }

    public bool Enabled => !_disposed && _timer.Enabled;

    public void Start()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(WinFormsSystemAlertTimer));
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
/// Owns the periodic alert loop: reads <c>alerts.json</c> through <see cref="AlertSettingsStore"/>, asks the sampler
/// for a reading on each tick, evaluates it with <see cref="SystemAlertEvaluator"/>, writes an
/// <c>ALERT_FIRED kind=... value=... threshold=...</c> metadata line to the activity log, and invokes the notify
/// callback. It shows no UI itself. Alerts disabled (the default) means no timer is started and no sampling occurs.
/// </summary>
/// <remarks>
/// Typical host wiring: construct once on the UI thread with the tray-balloon callback, call <see cref="Start"/>
/// when the app is ready, call <see cref="ReloadSettings"/> after the settings dialog saves, and call
/// <see cref="Dispose"/> when the form closes. Calling <see cref="Start"/> while disabled remembers the intent;
/// the timer starts automatically when a later <see cref="ReloadSettings"/> switches alerts on, and stops when they
/// are switched off. The default timer tick and the notify callback run on the UI thread. Set
/// <c>HEXVOICE_E2E_ALERTS_DRY_RUN=1</c> to keep the ALERT_FIRED log line but skip the notify callback (no balloon)
/// for automated runs. <see cref="ProcessSample"/> evaluates one sample immediately (only while started and enabled)
/// and is the deterministic seam used by unit tests with a fake clock and sampler.
/// </remarks>
public sealed class SystemAlertMonitor : IDisposable
{
    /// <summary>Harness-only seam: "1" logs ALERT_FIRED but skips the notify callback (and therefore any tray balloon).</summary>
    public const string DryRunEnvironmentVariable = "HEXVOICE_E2E_ALERTS_DRY_RUN";

    /// <summary>Normal sampling cadence: five seconds.</summary>
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan SampleProblemLogCooldown = TimeSpan.FromMinutes(5);

    private readonly Action<ProAlertEvent>? _notify;
    private readonly ISystemAlertSampler _sampler;
    private readonly AlertSettingsStore _store;
    private readonly Func<DateTimeOffset> _clock;
    private readonly ISystemAlertTimer _timer;
    private readonly SystemAlertEvaluator _evaluator = new();

    private SystemAlertSettings _settings = new();
    private bool _started;
    private bool _disposed;
    private bool _reportedSampleProblem;
    private DateTimeOffset _lastSampleProblemAt;

    /// <param name="notify">Called for each fired alert (unless the dry-run env var is set). May be null for log-only use.</param>
    /// <param name="sampler">Defaults to the real local <see cref="SystemAlertSampler"/>.</param>
    /// <param name="store">Defaults to <c>alerts.json</c> under <see cref="AppPaths.DataRoot"/>.</param>
    /// <param name="clock">Timestamp source for samples/cooldown; defaults to UTC now.</param>
    /// <param name="timer">Timer seam; defaults to a WinForms UI-thread timer at <paramref name="interval"/> (or five seconds).</param>
    /// <param name="interval">Sampling interval; defaults to five seconds. Applied to the timer (also when one is injected).</param>
    public SystemAlertMonitor(
        Action<ProAlertEvent>? notify = null,
        ISystemAlertSampler? sampler = null,
        AlertSettingsStore? store = null,
        Func<DateTimeOffset>? clock = null,
        ISystemAlertTimer? timer = null,
        TimeSpan? interval = null)
    {
        if (interval is { } requested && requested <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(interval), "The alert interval must be greater than zero.");

        _notify = notify;
        _sampler = sampler ?? new SystemAlertSampler();
        _store = store ?? new AlertSettingsStore();
        _clock = clock ?? (() => DateTimeOffset.UtcNow);

        if (timer is null)
        {
            _timer = new WinFormsSystemAlertTimer(interval ?? DefaultInterval);
        }
        else
        {
            _timer = timer;
            if (interval is { } requestedInterval) _timer.Interval = requestedInterval;
        }

        _timer.Tick += OnTimerTick;
        ReloadSettings();
    }

    /// <summary>True while started, allowed by the loaded settings, and the timer is active.</summary>
    public bool IsRunning => !_disposed && _started && _settings.Enabled && _timer.Enabled;

    /// <summary>The settings currently in effect (the last successfully loaded snapshot).</summary>
    public SystemAlertSettings CurrentSettings => _settings;

    /// <summary>Timer interval, default five seconds. Must be greater than zero.</summary>
    public TimeSpan Interval
    {
        get => _timer.Interval;
        set
        {
            ThrowIfDisposed();
            if (value <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(value), "The alert interval must be greater than zero.");
            _timer.Interval = value;
        }
    }

    /// <summary>
    /// Starts monitoring if alerts are enabled. Calling Start while alerts are disabled records the intent without
    /// starting the timer; a later <see cref="ReloadSettings"/> that loads enabled settings starts it. No sampling
    /// occurs while disabled. Idempotent until <see cref="Stop"/> or <see cref="Dispose"/>.
    /// </summary>
    public void Start()
    {
        ThrowIfDisposed();
        if (_started) return;
        _started = true;
        SyncTimer();
    }

    /// <summary>Stops the timer immediately. Settings and evaluator state are retained; Start resumes.</summary>
    public void Stop()
    {
        if (_disposed) return;
        _started = false;
        SafeStopTimer();
    }

    /// <summary>
    /// Re-reads <c>alerts.json</c>. On success the new settings take effect immediately: a changed configuration
    /// resets cooldown/latch state (so new thresholds are evaluated afresh), and the timer is started or stopped to
    /// match the enabled flag. On a missing/corrupt/unreadable file the previous settings stay in effect, an
    /// <c>ALERT_SETTINGS_LOAD_FAILED</c> warning is logged, and false is returned (the monitor keeps running with the
    /// last good settings; the host can show the dialog's own load error separately). Never throws on a file error.
    /// </summary>
    public bool ReloadSettings()
    {
        ThrowIfDisposed();
        SystemAlertSettings loaded;
        try
        {
            loaded = _store.Load();
        }
        catch (Exception ex)
        {
            AppLog.Warn("ALERT_SETTINGS_LOAD_FAILED: " + ex.Message);
            return false;
        }

        var changed = !loaded.Equals(_settings);
        _settings = loaded;
        if (changed)
        {
            _evaluator.Reset();
            AppLog.Info("ALERT_SETTINGS_LOADED enabled=" + BoolText(loaded.Enabled)
                + " cpu=" + loaded.CpuPercent.ToString(CultureInfo.InvariantCulture)
                + " memory=" + loaded.MemoryPercent.ToString(CultureInfo.InvariantCulture)
                + " disk=" + loaded.DiskFreePercent.ToString(CultureInfo.InvariantCulture)
                + " cooldown=" + loaded.CooldownMinutes.ToString(CultureInfo.InvariantCulture));
        }
        SyncTimer();
        return true;
    }

    /// <summary>
    /// Reads one sample and evaluates it now. Does nothing unless the monitor has been started and alerts are enabled.
    /// This is what the timer tick calls; unit tests call it directly with injected sampler/clock, no sleeping or
    /// message loop required. Sample errors, evaluator errors and notify-callback errors are caught and logged;
    /// this method does not throw for them (and never for a timer tick).
    /// </summary>
    public void ProcessSample()
    {
        if (_disposed || !_started || !_settings.Enabled) return;

        try
        {
            SystemAlertReading? reading;
            try
            {
                reading = _sampler.Read();
            }
            catch (Exception ex)
            {
                ReportSampleProblem("ALERT_SAMPLE_FAILED: " + ex.Message);
                return;
            }

            if (reading is null)
            {
                ReportSampleProblem("ALERT_SAMPLE_SKIPPED reason=unavailable");
                return;
            }

            var timestamp = _clock();
            var sample = new SystemAlertSample(
                reading.Value.CpuPercent,
                reading.Value.MemoryPercent,
                reading.Value.LowestFixedDriveFreePercent,
                timestamp);

            IReadOnlyList<ProAlertEvent> events;
            try
            {
                events = _evaluator.Evaluate(_settings, sample);
            }
            catch (Exception ex)
            {
                AppLog.Warn("ALERT_EVALUATION_FAILED: " + ex.Message);
                return;
            }

            foreach (var alert in events) Raise(alert);
        }
        catch (Exception ex)
        {
            // The timer callback must never take down the UI thread.
            AppLog.Warn("ALERT_MONITOR_ERROR: " + ex.Message);
        }
    }

    /// <summary>Stops and disposes the timer. Safe to call more than once. The monitor cannot be restarted afterwards.</summary>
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
        GC.SuppressFinalize(this);
    }

    private void OnTimerTick(object? sender, EventArgs e) => ProcessSample();

    private void Raise(ProAlertEvent alert)
    {
        var kind = alert.KindKey;
        AppLog.Info("ALERT_FIRED kind=" + kind
            + " value=" + SystemAlertText.FormatValue(alert.CurrentValue)
            + " threshold=" + alert.Threshold.ToString(CultureInfo.InvariantCulture));

        if (string.Equals(Environment.GetEnvironmentVariable(DryRunEnvironmentVariable), "1", StringComparison.Ordinal))
        {
            // Harness seam: the metadata line above is still written, but no callback means no tray balloon / UI.
            return;
        }

        if (_notify is null) return;
        try
        {
            _notify(alert);
        }
        catch (Exception ex)
        {
            AppLog.Warn("ALERT_NOTIFY_FAILED kind=" + kind + ": " + ex.Message);
        }
    }

    private void ReportSampleProblem(string message)
    {
        DateTimeOffset now;
        try { now = _clock(); } catch { now = DateTimeOffset.MinValue; }
        if (_reportedSampleProblem && now - _lastSampleProblemAt < SampleProblemLogCooldown) return;
        _reportedSampleProblem = true;
        _lastSampleProblemAt = now;
        AppLog.Warn(message);
    }

    private void SyncTimer()
    {
        if (_disposed) return;
        try
        {
            if (_started && _settings.Enabled)
            {
                if (!_timer.Enabled)
                {
                    // Prime the sampler's CPU baseline now so the first tick (five seconds from now) already has a
                    // valid delta and the first alert can fire on that first tick rather than after a warm-up tick.
                    try { _sampler.BeginSampling(); } catch { }
                    _timer.Start();
                }
            }
            else if (_timer.Enabled)
            {
                _timer.Stop();
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("ALERT_TIMER_FAILED: " + ex.Message);
        }
    }

    private void SafeStopTimer()
    {
        try
        {
            if (_timer.Enabled) _timer.Stop();
        }
        catch (Exception ex)
        {
            AppLog.Warn("ALERT_TIMER_FAILED: " + ex.Message);
        }
    }

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(SystemAlertMonitor));
    }

    private static string BoolText(bool value) => value ? "true" : "false";
}
