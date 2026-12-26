using System.Globalization;

namespace HexVoiceAssistant;

/// <summary>
/// 0.50 Quick controls core for the Home card and tray brightness row. Wraps the existing DDC/CI brightness service
/// and ISystemActions, adds metadata-only QUICK_* logs and owns the test seam. All hardware calls are synchronous and
/// called by the UI from Task.Run — never on the UI thread. Unit tests inject a fake IMonitorBrightnessPlatform and a
/// fake ISystemActions; quiet harness builds get an in-memory fake through HEXVOICE_E2E_QUICK_CONTROLS_FAKE=1 (or
/// HEXVOICE_E2E_QUIET=1) when HEXVOICE_E2E_TEST_HOOKS is compiled in. The seam is compiled out of normal builds.
/// </summary>
internal sealed class QuickControlsService
{
    public const string FakeSwitchVariable = "HEXVOICE_E2E_QUICK_CONTROLS_FAKE";
    public const string BrightnessFixtureVariable = "HEXVOICE_E2E_BRIGHTNESS_FAKE";
    public const string VolumeFixtureVariable = "HEXVOICE_E2E_VOLUME_FAKE";

    private readonly MonitorBrightnessService _brightness;
    private readonly ISystemActions _actions;
    private readonly Action<string> _logInfo;
    private readonly Action<string> _logWarn;

    internal QuickControlsService(MonitorBrightnessService brightness, ISystemActions actions, Action<string>? logInfo = null, Action<string>? logWarn = null)
    {
        _brightness = brightness ?? throw new ArgumentNullException(nameof(brightness));
        _actions = actions ?? throw new ArgumentNullException(nameof(actions));
        _logInfo = logInfo ?? AppLog.Info;
        _logWarn = logWarn ?? AppLog.Warn;
    }

    public static QuickControlsService CreateDefault()
    {
        IMonitorBrightnessPlatform brightnessPlatform;
        ISystemActions actions;
#if HEXVOICE_E2E_TEST_HOOKS
        if (IsFakeRequested())
        {
            brightnessPlatform = new FakeQuickBrightnessPlatform(ParseBrightnessFixture(Environment.GetEnvironmentVariable(BrightnessFixtureVariable)));
            actions = new FakeQuickSystemActions(ParseVolumeFixture(Environment.GetEnvironmentVariable(VolumeFixtureVariable)));
        }
        else
        {
            brightnessPlatform = new DdcMonitorBrightnessPlatform();
            actions = new SystemActions();
        }
#else
        brightnessPlatform = new DdcMonitorBrightnessPlatform();
        actions = new SystemActions();
#endif
        return new QuickControlsService(new MonitorBrightnessService(brightnessPlatform), actions);
    }

#if HEXVOICE_E2E_TEST_HOOKS
    private static bool IsFakeRequested()
        => string.Equals(Environment.GetEnvironmentVariable(FakeSwitchVariable), "1", StringComparison.Ordinal) || UiTestMode.Quiet;

    /// <summary>Harness fixture: an integer 0-100 (default 60), "unavailable" (DDC/CI unsupported) or "error" (read failed).</summary>
    internal static FakeBrightnessConfig ParseBrightnessFixture(string? raw)
    {
        var text = (raw ?? string.Empty).Trim();
        if (text.Equals("unavailable", StringComparison.OrdinalIgnoreCase)) return new FakeBrightnessConfig(60, "unavailable");
        if (text.Equals("error", StringComparison.OrdinalIgnoreCase)) return new FakeBrightnessConfig(60, "error");
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)) return new FakeBrightnessConfig(Math.Clamp(value, 0, 100), "ok");
        return new FakeBrightnessConfig(60, "ok");
    }

    /// <summary>Harness fixture: "percent,unmuted|muted" (default 42,unmuted) or "unavailable".</summary>
    internal static FakeVolumeConfig ParseVolumeFixture(string? raw)
    {
        var text = (raw ?? string.Empty).Trim();
        if (text.Equals("unavailable", StringComparison.OrdinalIgnoreCase)) return new FakeVolumeConfig(42, false, false);
        var parts = text.Split(',');
        var percent = parts.Length > 0 && int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? Math.Clamp(parsed, 0, 100) : 42;
        var muted = parts.Length > 1 && (parts[1].Trim().Equals("muted", StringComparison.OrdinalIgnoreCase) || parts[1].Trim().Equals("true", StringComparison.OrdinalIgnoreCase));
        return new FakeVolumeConfig(percent, muted, true);
    }
#endif

    /// <summary>Reads active-display brightness (or all monitors); logs QUICK_BRIGHTNESS_READ metadata only.</summary>
    public BrightnessResult ReadBrightness(bool allMonitors, string source)
    {
        var result = _brightness.Status(allMonitors);
        _logInfo("QUICK_BRIGHTNESS_READ source=" + source + "; all=" + (allMonitors ? "True" : "False") + "; ok=" + (result.Success ? "True" : "False")
            + (result.Success && result.Value is int value ? "; value=" + value.ToString(CultureInfo.InvariantCulture) : string.Empty)
            + (!result.Success ? "; reason=" + (result.FailureKind ?? "unknown") : string.Empty));
        if (!result.Success) _logWarn("QUICK_BRIGHTNESS_UNAVAILABLE source=" + source + "; reason=" + (result.FailureKind ?? "unknown"));
        return result;
    }

    /// <summary>Applies brightness to the active or all DDC/CI-capable monitors; logs requested value, all flag and read-back levels.</summary>
    public BrightnessResult SetBrightness(int percent, bool allMonitors, string source)
    {
        var requested = Math.Clamp(percent, 0, 100);
        var result = _brightness.Set(requested, allMonitors);
        var log = "QUICK_BRIGHTNESS_SET source=" + source + "; value=" + requested.ToString(CultureInfo.InvariantCulture)
            + "; all=" + (allMonitors ? "True" : "False") + "; ok=" + (result.Success ? "True" : "False");
        if (result.Success)
        {
            log += "; levels=" + string.Join(",", result.Levels);
            if (result.SkippedMonitors > 0) log += "; skipped=" + result.SkippedMonitors.ToString(CultureInfo.InvariantCulture);
        }
        else log += "; reason=" + (result.FailureKind ?? "unknown");
        _logInfo(log);
        return result;
    }

    public bool TryReadVolume(out VolumeState state, string source)
    {
        var ok = _actions.TryReadVolume(out state);
        _logInfo("QUICK_VOLUME_READ source=" + source + "; ok=" + (ok ? "True" : "False")
            + (ok ? "; value=" + state.Percent.ToString(CultureInfo.InvariantCulture) + "; muted=" + (state.Muted ? "True" : "False") : string.Empty));
        if (!ok) _logWarn("QUICK_VOLUME_UNAVAILABLE source=" + source);
        return ok;
    }

    public bool SetVolume(int percent, string source)
    {
        var value = Math.Clamp(percent, 0, 100);
        var ok = _actions.TrySetVolume(value);
        _logInfo("QUICK_VOLUME_SET source=" + source + "; value=" + value.ToString(CultureInfo.InvariantCulture) + "; ok=" + (ok ? "True" : "False"));
        if (!ok) _logWarn("QUICK_VOLUME_SET_FAILED source=" + source);
        return ok;
    }

    public bool SetMute(bool muted, string source)
    {
        var ok = _actions.TrySetMute(muted);
        _logInfo("QUICK_MUTE source=" + source + "; muted=" + (muted ? "True" : "False") + "; ok=" + (ok ? "True" : "False"));
        if (!ok) _logWarn("QUICK_MUTE_FAILED source=" + source);
        return ok;
    }

    public bool SendMedia(MediaKey key, string action)
    {
        bool ok;
        try { ok = _actions.SendMediaKey(key); }
        catch (Exception) { ok = false; }
        _logInfo("QUICK_MEDIA action=" + action + "; ok=" + (ok ? "True" : "False"));
        return ok;
    }

    /// <summary>0.51 Quick timer countdown format: mm:ss rounded up to the next whole second (e.g. 04:32), zero -> 00:00.</summary>
    internal static string FormatTimerCountdown(TimeSpan remaining)
    {
        var totalSeconds = (long)Math.Ceiling(Math.Max(0d, remaining.TotalSeconds));
        if (totalSeconds <= 0) return "00:00";
        var minutes = totalSeconds / 60;
        var seconds = totalSeconds % 60;
        return minutes.ToString("00", CultureInfo.InvariantCulture) + ":" + seconds.ToString("00", CultureInfo.InvariantCulture);
    }
}

/// <summary>Test-only fixture state for the fake brightness platform. Values are two 0-100 levels: active display then a second display for All displays.</summary>
internal sealed record FakeBrightnessConfig(int Initial, string Mode);

internal sealed record FakeVolumeConfig(int InitialPercent, bool InitialMuted, bool Available);

#if HEXVOICE_E2E_TEST_HOOKS
/// <summary>In-memory DDC/CI platform used only by harness builds (never touches real monitors).</summary>
internal sealed class FakeQuickBrightnessPlatform : IMonitorBrightnessPlatform
{
    private readonly FakeBrightnessState _state;
    public FakeQuickBrightnessPlatform(FakeBrightnessConfig config)
    {
        _state = new FakeBrightnessState { Mode = config.Mode, Levels = new List<int> { Math.Clamp(config.Initial, 0, 100), 30 } };
    }

    public IReadOnlyList<IMonitorBrightnessTarget> GetTargets(bool allMonitors, out string? error)
    {
        error = null;
        var count = allMonitors ? 2 : 1;
        var targets = new List<IMonitorBrightnessTarget>();
        for (var index = 0; index < count; index++) targets.Add(new FakeQuickBrightnessTarget(_state, index));
        return targets;
    }

    internal FakeBrightnessState State => _state;
}

internal sealed class FakeBrightnessState
{
    public string Mode { get; set; } = "ok";
    public List<int> Levels { get; set; } = new() { 60, 30 };
}

internal sealed class FakeQuickBrightnessTarget : IMonitorBrightnessTarget
{
    private readonly FakeBrightnessState _state;
    private readonly int _index;
    public FakeQuickBrightnessTarget(FakeBrightnessState state, int index) { _state = state; _index = index; }
    public string Label => "Fake Display " + (_index + 1).ToString(CultureInfo.InvariantCulture);
    public BrightnessReadStatus Read(out int current, out int minimum, out int maximum)
    {
        current = 0; minimum = 0; maximum = 100;
        if (_state.Mode == "unavailable") return BrightnessReadStatus.Unsupported;
        if (_state.Mode == "error") return BrightnessReadStatus.Failed;
        lock (_state) { current = Math.Clamp(_state.Levels[_index], 0, 100); }
        return BrightnessReadStatus.Ok;
    }
    public BrightnessSetStatus Set(int value)
    {
        if (_state.Mode != "ok") return BrightnessSetStatus.Failed;
        lock (_state) { _state.Levels[_index] = Math.Clamp(value, 0, 100); }
        return BrightnessSetStatus.Ok;
    }
    public void Dispose() { }
}

/// <summary>In-memory ISystemActions used only by harness builds: fake volume/mute + recorded media keys, no real OS calls.</summary>
internal sealed class FakeQuickSystemActions : ISystemActions
{
    private readonly object _gate = new();
    private int _percent; private bool _muted; private readonly bool _available;
    public FakeQuickSystemActions(FakeVolumeConfig config) { _percent = Math.Clamp(config.InitialPercent, 0, 100); _muted = config.InitialMuted; _available = config.Available; }
    public List<MediaKey> MediaKeys { get; } = new();
    public bool TryReadVolume(out VolumeState state) { lock (_gate) { state = new VolumeState(_percent, _muted); return _available; } }
    public bool TrySetVolume(int percent) { if (!_available) return false; lock (_gate) _percent = Math.Clamp(percent, 0, 100); return true; }
    public bool TryAdjustVolume(int deltaPercent, out int newPercent) { if (!_available) { newPercent = 0; return false; } lock (_gate) { _percent = Math.Clamp(_percent + deltaPercent, 0, 100); newPercent = _percent; } return true; }
    public bool TrySetMute(bool muted) { if (!_available) return false; lock (_gate) _muted = muted; return true; }
    public bool SendMediaKey(MediaKey key) { if (!_available) return false; lock (_gate) MediaKeys.Add(key); return true; }
    public bool Sleep() => false;
    public bool SignOut() => false;
    public bool Restart() => false;
    public bool ShutDown() => false;
    public bool CancelShutdown() => false;
    public bool Hibernate() => false;
    public bool EmptyRecycleBin() => false;
    public bool OpenTarget(string target) => false;
    public bool TurnOffScreen() => false;
    public bool ScheduleShutdown(int seconds) => false;
    public bool ScheduleRestart(int seconds) => false;
    public string? SaveScreenshot() => null;
    public string? SaveScreenshotAllMonitors() => null;
    public string? SaveScreenshotOfScreen(int screenIndex) => null;
    public bool CopyScreenshotToClipboard() => false;
    public bool CopyScreenshotOfScreenToClipboard(int screenIndex) => false;
    public bool CopyAllMonitorsScreenshotToClipboard() => false;
    public bool LaunchShareXRegion(string path, out string? error) { error = null; return false; }
}
#endif

/// <summary>
/// Small latest-wins debounce used by the brightness/volume sliders: every Schedule cancels the previous pending
/// delay; only the latest value is applied. An apply that is already running finishes, then a newer Schedule runs.
/// </summary>
internal sealed class LatestWinsDebouncer<T>
{
    private readonly object _gate = new();
    private readonly Func<T, CancellationToken, Task> _apply;
    private readonly Action<Exception>? _onError;
    private long _generation;
    private CancellationTokenSource? _cts;

    public LatestWinsDebouncer(Func<T, CancellationToken, Task> apply, Action<Exception>? onError = null)
    {
        _apply = apply ?? throw new ArgumentNullException(nameof(apply));
        _onError = onError;
    }

    public void Schedule(T value, int delayMs)
    {
        CancellationTokenSource cts;
        long generation;
        lock (_gate)
        {
            try { _cts?.Cancel(); } catch (ObjectDisposedException) { }
            cts = new CancellationTokenSource();
            _cts = cts;
            generation = ++_generation;
        }
        _ = RunAsync(value, generation, cts, delayMs);
    }

    public void CancelLatest()
    {
        lock (_gate)
        {
            try { _cts?.Cancel(); } catch (ObjectDisposedException) { }
            _cts = null;
            _generation++;
        }
    }

    private async Task RunAsync(T value, long generation, CancellationTokenSource cts, int delayMs)
    {
        try
        {
            if (delayMs > 0) await Task.Delay(delayMs, cts.Token).ConfigureAwait(true);
            lock (_gate) { if (generation != _generation || cts.IsCancellationRequested) return; }
            await _apply(value, cts.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _onError?.Invoke(ex); }
        finally
        {
            lock (_gate) { if (ReferenceEquals(_cts, cts)) { _cts = null; } }
            cts.Dispose();
        }
    }
}
