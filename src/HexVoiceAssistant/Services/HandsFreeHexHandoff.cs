namespace HexVoiceAssistant;

/// <summary>Thin CLI seam for the hands-free → Hex dictation handoff (faked in unit tests).</summary>
internal interface IHexDictationHandoffActions
{
    Task<HexRunResult> StartAsync(CancellationToken cancellationToken);
    Task<HexRunResult> StopAsync(CancellationToken cancellationToken);
    Task<HexRunResult> CancelAsync(CancellationToken cancellationToken);
    Task<bool> WaitUntilIdleAsync(TimeSpan timeout, CancellationToken cancellationToken);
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
            HexRunResult result;
            try
            {
                result = await _hex.RunAsync(new[] { "status", "--json" }, StatusTimeout, cancellationToken).ConfigureAwait(false);
            }
            catch (HexCliException)
            {
                return false;
            }
            if (result.ExitCode == 3) return false; // Hex is not running
            if (!result.TimedOut && result.ExitCode == 0 &&
                HexShortcuts.TryParseCaptureIdle(result.StandardOutput, out var idle))
            {
                consecutiveFailures = 0;
                if (idle) return true;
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
/// runner/session, so Hex's service capture is no longer active and its own dictation shortcut would work.
/// Steps: show Hex's HUD again (HexIndicatorGuard.RestoreAsync) -> "dictation start" -> wait for the listener's
/// Stop trigger (physical release in hold mode, next press in toggle mode) -> "dictation stop" (no --print, so
/// Hex pastes natively) -> wait until Hex is idle -> hide Hex's HUD again (HexIndicatorGuard.HideAsync) and let the
/// service restart hands-free. Cancellation (Stop assistant) cancels Hex dictation, restores the HUD and never
/// resumes. Failures are logged/notified inline and hands-free still resumes.
/// </summary>
internal sealed class HandsFreeHexHandoff
{
    private readonly IHexDictationHandoffActions _actions;
    private readonly HandsFreeHexShortcutListener _listener;
    private readonly string _bindingLabel;
    private readonly Func<CancellationToken, Task> _showHexHud;
    private readonly Func<CancellationToken, Task> _hideHexHud;
    private readonly Action<AssistantState, string> _report;
    private readonly Action<string> _notify;
    private readonly Action<string> _logInfo;
    private readonly Action<string> _logWarn;

    public HandsFreeHexHandoff(
        IHexDictationHandoffActions actions,
        HandsFreeHexShortcutListener listener,
        string bindingLabel,
        Func<CancellationToken, Task> showHexHud,
        Func<CancellationToken, Task> hideHexHud,
        Action<AssistantState, string> report,
        Action<string> notify,
        Action<string>? logInfo = null,
        Action<string>? logWarn = null)
    {
        _actions = actions;
        _listener = listener;
        _bindingLabel = bindingLabel;
        _showHexHud = showHexHud;
        _hideHexHud = hideHexHud;
        _report = report;
        _notify = notify;
        _logInfo = logInfo ?? AppLog.Info;
        _logWarn = logWarn ?? AppLog.Warn;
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
            await WaitIdleQuietlyAsync(TimeSpan.FromSeconds(6), token).ConfigureAwait(false);
            var start = await StartDictationAsync(token).ConfigureAwait(false);
            if (!start.Success)
            {
                LogFailed("start", start.Detail);
                _report(AssistantState.Listening, "Hex dictation could not start. Hands-free is still on.");
                _notify("Hex dictation could not start. Hands-free is still on.");
                resume = true;
                return true;
            }

            await WaitForStopTriggerAsync(token).ConfigureAwait(false);
            _logInfo("HEX_SHORTCUT_HANDOFF_STOPPED: mode=" + ModeName + "; reason=" +
                     (_listener.Mode == HexShortcutMode.Toggle ? "toggle-press" : "hold-release"));
            _report(AssistantState.Listening, "Finishing Hex dictation...");

            HexRunResult stop;
            try
            {
                stop = await _actions.StopAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                LogFailed("stop", ex.Message);
                _report(AssistantState.Listening, "Hex dictation could not finish cleanly. Hands-free is still on.");
                _notify("Hex dictation could not finish cleanly. Hands-free is still on.");
                await CancelQuietlyAsync().ConfigureAwait(false);
                resume = true;
                return true;
            }

            if (stop.TimedOut || stop.ExitCode != 0)
            {
                LogFailed("stop", Describe(stop));
                _report(AssistantState.Listening, "Hex dictation could not finish cleanly. Hands-free is still on.");
                _notify("Hex dictation could not finish cleanly. Hands-free is still on.");
                await CancelQuietlyAsync().ConfigureAwait(false);
                resume = true;
                return true;
            }

            var idle = false;
            string idleDetail = "Hex did not return to idle after the dictation";
            try
            {
                idle = await _actions.WaitUntilIdleAsync(TimeSpan.FromSeconds(120), token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                idleDetail = ex.Message;
            }
            if (!idle)
            {
                LogFailed("wait", idleDetail);
                _report(AssistantState.Listening, "Hex is still finishing its dictation. Hands-free is still on.");
                _notify("Hex is still finishing its dictation. Hands-free is still on.");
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
                _logInfo("HEX_SHORTCUT_HANDOFF_RESUMED: mode=" + ModeName);
            }
            else
            {
                // Assistant stop: put Hex's own HUD setting back before the service finishes stopping.
                try { await _showHexHud(CancellationToken.None).ConfigureAwait(false); } catch { }
            }
        }
    }

    private async Task WaitForStopTriggerAsync(CancellationToken token)
    {
        while (true)
        {
            var trigger = await _listener.WaitForTriggerAsync(token).ConfigureAwait(false);
            if (trigger == HexShortcutTrigger.Stop) return;
        }
    }

    private async Task<(bool Success, string Detail)> StartDictationAsync(CancellationToken token)
    {
        var detail = "dictation start failed";
        for (var attempt = 1; attempt <= 3; attempt++)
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
            if (attempt < 3) await Task.Delay(250 * attempt, token).ConfigureAwait(false);
        }
        return (false, detail);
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

    private void LogFailed(string stage, string detail)
    {
        var text = (detail ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
        if (text.Length > 180) text = text[..177] + "...";
        _logWarn("HEX_SHORTCUT_HANDOFF_FAILED: stage=" + stage + "; mode=" + ModeName + "; detail=" + text);
    }

    private static string Describe(HexRunResult result)
    {
        if (result.TimedOut) return "timed out";
        var text = result.CombinedOutput.Replace("\r", " ").Replace("\n", " ").Trim();
        if (text.Length > 160) text = text[..157] + "...";
        return text.Length == 0 ? "exit code " + result.ExitCode : text;
    }
}
