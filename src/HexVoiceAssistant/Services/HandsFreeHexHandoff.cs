namespace HexVoiceAssistant;

internal enum HexCaptureState
{
    Unknown,
    Idle,
    Active,
}

/// <summary>Thin CLI seam for the hands-free → Hex dictation handoff (faked in unit tests).</summary>
internal interface IHexDictationHandoffActions
{
    Task<HexRunResult> StartAsync(CancellationToken cancellationToken);
    Task<HexRunResult> StopAsync(CancellationToken cancellationToken);
    Task<HexRunResult> CancelAsync(CancellationToken cancellationToken);
    Task<bool> WaitUntilIdleAsync(TimeSpan timeout, CancellationToken cancellationToken);

    /// <summary>One status snapshot: Idle (capture.state=idle and pending_jobs=0), Active, or Unknown.</summary>
    Task<HexCaptureState> ReadCaptureStateAsync(CancellationToken cancellationToken);
}

/// <summary>Timeouts and poll cadence for one handoff (defaults are the shipped values; tests override them).</summary>
internal sealed class HandsFreeHexHandoffSettings
{
    public TimeSpan PreStartIdleWait { get; init; } = TimeSpan.FromSeconds(6);
    /// <summary>After a successful start: idle is only trusted as "already finished natively" after either seeing
    /// Hex active, or this much time has passed (so a stale idle read cannot immediately end the hold).</summary>
    public TimeSpan StartSettle { get; init; } = TimeSpan.FromMilliseconds(900);
    /// <summary>Hard cap on waiting for the release / next toggle press / Hex to finish natively.</summary>
    public TimeSpan WaitCap { get; init; } = TimeSpan.FromSeconds(90);
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromMilliseconds(40);
    public TimeSpan StatusInterval { get; init; } = TimeSpan.FromMilliseconds(500);
    public TimeSpan PostStopIdleWait { get; init; } = TimeSpan.FromSeconds(90);
    public TimeSpan StopFailureIdleWait { get; init; } = TimeSpan.FromSeconds(15);
    public int StartAttempts { get; init; } = 3;
    public TimeSpan StartRetryDelay { get; init; } = TimeSpan.FromMilliseconds(250);
}

/// <summary>Real Hex CLI implementation: dictation start/stop/cancel (no --print, so Hex pastes natively) + status polling.</summary>
internal sealed class HexCliDictationHandoffActions : IHexDictationHandoffActions
{
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan CancelTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan StatusTimeout = TimeSpan.FromSeconds(5);

    private readonly HexCli _hex;

    public HexCliDictationHandoffActions(HexCli hex)
    {
        _hex = hex;
    }

    public Task<HexRunResult> StartAsync(CancellationToken cancellationToken) =>
        _hex.RunAsync(new[] { "dictation", "start" }, StartTimeout, cancellationToken);

    public Task<HexRunResult> StopAsync(CancellationToken cancellationToken) =>
        _hex.RunAsync(new[] { "dictation", "stop" }, StopTimeout, cancellationToken);

    public Task<HexRunResult> CancelAsync(CancellationToken cancellationToken) =>
        _hex.RunAsync(new[] { "dictation", "cancel" }, CancelTimeout, cancellationToken);

    public async Task<HexCaptureState> ReadCaptureStateAsync(CancellationToken cancellationToken)
    {
        try
        {
            var result = await _hex.RunAsync(new[] { "status", "--json" }, StatusTimeout, cancellationToken).ConfigureAwait(false);
            if (result.ExitCode == 3 || result.TimedOut || result.ExitCode != 0) return HexCaptureState.Unknown;
            if (!HexShortcuts.TryParseCaptureIdle(result.StandardOutput, out var idle)) return HexCaptureState.Unknown;
            return idle ? HexCaptureState.Idle : HexCaptureState.Active;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return HexCaptureState.Unknown;
        }
    }

    /// <summary>
    /// Polls "hex status --json" until capture.state is idle and pending_jobs is 0. A plain "dictation stop"
    /// replies once the clip went to transcription, so this waits for Hex's own transcription/paste to finish.
    /// </summary>
    public async Task<bool> WaitUntilIdleAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + timeout;
        var consecutiveFailures = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var state = await ReadCaptureStateAsync(cancellationToken).ConfigureAwait(false);
            if (state == HexCaptureState.Idle) return true;
            if (state == HexCaptureState.Active)
            {
                consecutiveFailures = 0;
            }
            else
            {
                // Tolerate a couple of transient status failures; do not sit on the full timeout if Hex keeps failing.
                consecutiveFailures++;
                if (consecutiveFailures >= 3) return false;
            }
            if (DateTime.UtcNow >= deadline) return false;
            await Task.Delay(200, cancellationToken).ConfigureAwait(false);
        }
    }
}

/// <summary>
/// One hands-free → Hex own-dictation handoff. The service has already cancelled and awaited the hands-free
/// runner/session, so Hex's service capture is no longer active. Steps: show Hex's HUD again
/// (HexIndicatorGuard.RestoreAsync) and re-arm our keyboard hook above Hex's -> "dictation start" -> wait for the
/// release (hook, GetAsyncKeyState poll, or Hex finishing natively and going idle) with a hard watchdog ->
/// "dictation stop" (no --print, so Hex pastes natively) -> wait until Hex is idle -> hide Hex's HUD again
/// (HexIndicatorGuard.HideAsync) and re-arm the hook -> let the service restart hands-free. Cancellation (Stop
/// assistant) cancels Hex dictation, restores the HUD and never resumes.
/// </summary>
internal sealed class HandsFreeHexHandoff
{
    private readonly IHexDictationHandoffActions _actions;
    private readonly HandsFreeHexShortcutListener _listener;
    private readonly HexShortcutBinding _binding;
    private readonly string _bindingLabel;
    private readonly Func<CancellationToken, Task> _showHexHud;
    private readonly Func<CancellationToken, Task> _hideHexHud;
    private readonly Action<AssistantState, string> _report;
    private readonly Action<string> _notify;
    private readonly Action<string> _logInfo;
    private readonly Action<string> _logWarn;
    private readonly HandsFreeHexHandoffSettings _settings;
    private readonly Func<string, bool>? _rearmHook;
    private readonly Func<int, bool> _isKeyDown;

    public HandsFreeHexHandoff(
        IHexDictationHandoffActions actions,
        HandsFreeHexShortcutListener listener,
        string bindingLabel,
        Func<CancellationToken, Task> showHexHud,
        Func<CancellationToken, Task> hideHexHud,
        Action<AssistantState, string> report,
        Action<string> notify,
        Action<string>? logInfo = null,
        Action<string>? logWarn = null,
        HandsFreeHexHandoffSettings? settings = null,
        Func<string, bool>? rearmHook = null,
        Func<int, bool>? isKeyDown = null)
    {
        _actions = actions;
        _listener = listener;
        _binding = listener.Binding;
        _bindingLabel = bindingLabel;
        _showHexHud = showHexHud;
        _hideHexHud = hideHexHud;
        _report = report;
        _notify = notify;
        _logInfo = logInfo ?? AppLog.Info;
        _logWarn = logWarn ?? AppLog.Warn;
        _settings = settings ?? new HandsFreeHexHandoffSettings();
        _rearmHook = rearmHook;
        _isKeyDown = isKeyDown ?? NativeMethods.IsKeyDown;
    }

    private string ModeName => _listener.Mode == HexShortcutMode.Toggle ? "toggle" : "hold";

    /// <summary>Runs one handoff. Returns true when hands-free should resume, false when the assistant is stopping.</summary>
    public async Task<bool> RunAsync(CancellationToken token)
    {
        _logInfo("HEX_SHORTCUT_HANDOFF_STARTED: mode=" + ModeName + "; binding=" + _bindingLabel);
        // Listening (not Recording/Transcribing/Processing) keeps the app's own speech bubble hidden while Hex
        // shows its normal HUD and handles the dictation.
        _report(AssistantState.Listening, _listener.Mode == HexShortcutMode.Toggle
            ? "Hex dictation active - press the shortcut again to finish."
            : "Hex dictation active - release the shortcut to finish.");
        var resume = false;
        try
        {
            await _showHexHud(token).ConfigureAwait(false);
            RearmHook("hud-restore");
            await WaitIdleQuietlyAsync(_settings.PreStartIdleWait, token).ConfigureAwait(false);
            var start = await StartDictationAsync(token).ConfigureAwait(false);
            if (!start.Success)
            {
                LogFailed("start", start.Detail);
                _report(AssistantState.Listening, "Hex dictation could not start. Hands-free is still on.");
                _notify("Hex dictation could not start. Hands-free is still on.");
                resume = true;
                return true;
            }
            RearmHook("after-start");

            var startedAt = DateTime.UtcNow;
            var stopReason = string.Empty;
            // The user may have let go while "dictation start" was in flight (or the hook missed it): stop at once.
            if (!_binding.IsPhysicallyHeld(_isKeyDown))
            {
                _listener.CompletePolledRelease();
                if (_listener.Mode == HexShortcutMode.Hold) stopReason = "hold-release-during-start";
            }

            if (stopReason.Length == 0)
            {
                var wait = await WaitForStopAsync(startedAt, token).ConfigureAwait(false);
                if (wait.Watchdog)
                {
                    LogFailed("wait", "watchdog timeout after " + (int)_settings.WaitCap.TotalSeconds + "s");
                    _report(AssistantState.Listening, "Hex is still finishing its dictation. Hands-free is still on.");
                    _notify("Hex is still finishing its dictation. Hands-free is still on.");
                    await CancelQuietlyAsync().ConfigureAwait(false);
                    resume = true;
                    return true;
                }
                stopReason = wait.Reason;
            }

            _logInfo("HEX_SHORTCUT_HANDOFF_STOPPED: mode=" + ModeName + "; reason=" + stopReason);
            _report(AssistantState.Listening, "Finishing Hex dictation...");

            var idle = false;
            if (stopReason == "hex-idle")
            {
                // Hex finished natively (its own hook saw the replayed release): nothing left to stop or wait for.
                idle = true;
            }
            else
            {
                var stopProblem = await TryStopAsync(token).ConfigureAwait(false);
                if (stopProblem is null)
                {
                    idle = await TryWaitIdleAsync(_settings.PostStopIdleWait, token).ConfigureAwait(false);
                    if (!idle)
                    {
                        LogFailed("wait", "Hex did not return to idle after the dictation");
                        _report(AssistantState.Listening, "Hex is still finishing its dictation. Hands-free is still on.");
                        _notify("Hex is still finishing its dictation. Hands-free is still on.");
                    }
                }
                else
                {
                    // The stop may race with Hex's own hook finishing the dictation natively. Accept that when Hex
                    // reaches idle promptly; otherwise the stop really failed.
                    _logWarn("HEX_SHORTCUT_HANDOFF_STOP_RETRY: mode=" + ModeName + "; detail=" + Clip(stopProblem));
                    idle = await TryWaitIdleAsync(_settings.StopFailureIdleWait, token).ConfigureAwait(false);
                    if (idle)
                    {
                        _logInfo("HEX_SHORTCUT_HANDOFF_STOP_FINISHED_NATIVELY: mode=" + ModeName);
                    }
                    else
                    {
                        LogFailed("stop", stopProblem);
                        _report(AssistantState.Listening, "Hex dictation could not finish cleanly. Hands-free is still on.");
                        _notify("Hex dictation could not finish cleanly. Hands-free is still on.");
                        await CancelQuietlyAsync().ConfigureAwait(false);
                    }
                }
            }

            resume = true;
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            await CancelQuietlyAsync().ConfigureAwait(false);
            _logInfo("HEX_SHORTCUT_HANDOFF_CANCELLED: reason=assistant-stop; mode=" + ModeName);
            return false;
        }
        catch (Exception ex)
        {
            LogFailed("unexpected", ex.Message);
            _report(AssistantState.Listening, "Hex dictation stopped unexpectedly. Hands-free is still on.");
            _notify("Hex dictation stopped unexpectedly. Hands-free is still on.");
            await CancelQuietlyAsync().ConfigureAwait(false);
            resume = true;
            return true;
        }
        finally
        {
            if (resume)
            {
                try { await _hideHexHud(CancellationToken.None).ConfigureAwait(false); }
                catch (Exception ex) { _logWarn("HEX_SHORTCUT_HANDOFF_HIDE_HUD_FAILED: " + ex.Message); }
                RearmHook("hud-hide");
                _logInfo("HEX_SHORTCUT_HANDOFF_RESUMED: mode=" + ModeName);
            }
            else
            {
                // Assistant stop: put Hex's own HUD setting back before the service finishes stopping.
                try { await _showHexHud(CancellationToken.None).ConfigureAwait(false); } catch { }
                RearmHook("hud-restore");
            }
        }
    }

    /// <summary>
    /// Waits for the end of the hold: the hook's Stop trigger, a GetAsyncKeyState-detected release in Hold mode
    /// (the hook may miss a key-up after Hex re-arms above us), or Hex going idle after having been active (or
    /// after the start settle period) because its own hook finished the dictation natively. Bounded by WaitCap.
    /// </summary>
    private async Task<(string Reason, bool Watchdog)> WaitForStopAsync(DateTime startedAt, CancellationToken token)
    {
        var triggerTask = _listener.WaitForTriggerAsync(token);
        var lastStatus = DateTime.MinValue;
        var observedActive = false;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (triggerTask.IsCompleted)
            {
                var trigger = await triggerTask.ConfigureAwait(false);
                if (trigger == HexShortcutTrigger.Stop)
                {
                    return (_listener.Mode == HexShortcutMode.Toggle ? "toggle-press" : "hold-release", false);
                }
                triggerTask = _listener.WaitForTriggerAsync(token);
                continue;
            }

            var now = DateTime.UtcNow;
            if (_listener.Mode == HexShortcutMode.Hold && !_binding.IsPhysicallyHeld(_isKeyDown))
            {
                _listener.CompletePolledRelease();
                return ("hold-release-polled", false);
            }

            if (now - lastStatus >= _settings.StatusInterval)
            {
                lastStatus = now;
                var state = await _actions.ReadCaptureStateAsync(token).ConfigureAwait(false);
                if (state == HexCaptureState.Active)
                {
                    observedActive = true;
                }
                else if (state == HexCaptureState.Idle &&
                         (observedActive || now - startedAt >= _settings.StartSettle))
                {
                    _listener.CompletePolledRelease();
                    return ("hex-idle", false);
                }
            }

            if (now - startedAt >= _settings.WaitCap)
            {
                _listener.CompletePolledRelease();
                return ("watchdog", true);
            }

            var delay = Task.Delay(_settings.PollInterval, token);
            var winner = await Task.WhenAny(triggerTask, delay).ConfigureAwait(false);
            if (winner == delay) await delay.ConfigureAwait(false); // surfaces cancellation
        }
    }

    private async Task<(bool Success, string Detail)> StartDictationAsync(CancellationToken token)
    {
        var detail = "dictation start failed";
        var attempts = Math.Max(1, _settings.StartAttempts);
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            try
            {
                var result = await _actions.StartAsync(token).ConfigureAwait(false);
                if (!result.TimedOut && result.ExitCode == 0) return (true, string.Empty);
                detail = Describe(result);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                detail = ex.Message;
            }
            if (attempt < attempts) await Task.Delay(_settings.StartRetryDelay * attempt, token).ConfigureAwait(false);
        }
        return (false, detail);
    }

    private async Task<string?> TryStopAsync(CancellationToken token)
    {
        try
        {
            var stop = await _actions.StopAsync(token).ConfigureAwait(false);
            return stop.TimedOut || stop.ExitCode != 0 ? Describe(stop) : null;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    private async Task<bool> TryWaitIdleAsync(TimeSpan timeout, CancellationToken token)
    {
        try
        {
            return await _actions.WaitUntilIdleAsync(timeout, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private async Task WaitIdleQuietlyAsync(TimeSpan timeout, CancellationToken token)
    {
        try
        {
            await _actions.WaitUntilIdleAsync(timeout, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // Best effort: busy starts are retried by StartDictationAsync anyway.
        }
    }

    private async Task CancelQuietlyAsync()
    {
        try
        {
            await _actions.CancelAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception)
        {
        }
    }

    /// <summary>
    /// Re-installs our low-level hook above Hex's after a HUD settings write (restoring/hiding indicator_position
    /// can make Hex restart its listener, and its fresh hook lands above ours) or after "dictation start".
    /// </summary>
    private void RearmHook(string reason)
    {
        if (_rearmHook is null) return;
        bool ok;
        try
        {
            ok = _rearmHook(reason);
        }
        catch (Exception ex)
        {
            _logWarn("HEX_SHORTCUT_HOOK_REINSTALL_FAILED: reason=" + reason + "; " + Clip(ex.Message));
            return;
        }
        if (ok) _logInfo("HEX_SHORTCUT_HOOK_REINSTALLED: reason=" + reason);
        else _logWarn("HEX_SHORTCUT_HOOK_REINSTALL_FAILED: reason=" + reason);
    }

    private void LogFailed(string stage, string detail)
    {
        _logWarn("HEX_SHORTCUT_HANDOFF_FAILED: stage=" + stage + "; mode=" + ModeName + "; detail=" + Clip(detail));
    }

    private static string Clip(string? text, int max = 180)
    {
        var value = (text ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
        return value.Length > max ? value[..(max - 3)] + "..." : value;
    }

    private static string Describe(HexRunResult result)
    {
        if (result.TimedOut) return "timed out";
        var text = Clip(result.CombinedOutput, 160);
        return text.Length == 0 ? "exit code " + result.ExitCode : text;
    }
}
