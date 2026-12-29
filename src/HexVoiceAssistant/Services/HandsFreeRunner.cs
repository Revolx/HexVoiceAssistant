using System.Globalization;

namespace HexVoiceAssistant;

/// <summary>What a <see cref="HandsFreeRunner"/> run ended with.</summary>
internal enum HandsFreeRunOutcome
{
    /// <summary>Stopped/cancelled, or ended with an error that was already reported through the callbacks.</summary>
    Completed,

    /// <summary>
    /// 0.55: legacy Hex hands-free hit the no-partials watchdog (voice levels arrived without live partial text, so
    /// the selected Hex model is not streaming). No error was reported; the host should switch this run to the
    /// bundled local speech engine and keep hands-free listening.
    /// </summary>
    FallbackToLocalOnNoPartials,
}

/// <summary>What the no-partials watchdog should do for the engine that is running.</summary>
internal enum HandsFreeNoPartialsAction
{
    /// <summary>Report the existing engine-specific fatal error (local engine, or legacy Hex with no fallback target).</summary>
    ReportError,

    /// <summary>0.55: legacy Hex hands-free hands off to the bundled local speech engine instead of showing an error.</summary>
    FallbackToLocal,
}

/// <summary>
/// Runs the optional open-microphone hands-free mode against the Hex local API.
/// The runner never writes transcript text to the activity log or notifications;
/// only metadata and the post-wake command passed to the command executor are used.
/// </summary>
internal sealed class HandsFreeRunner
{
    private const string DictationSource = "HexVoiceAssistant";
    private const int MaxStartAttempts = 4;
    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan CaptionThrottle = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan PartialWatchdog = TimeSpan.FromSeconds(6);
    // 0.45: faster partials (200 ms interval / 3 s window / 250 ms voiced minimum / 600 ms tail), tiny
    // pre-warm and mismatch recovery replace the old need to wait out a long cold-start grace. The passive
    // reset grace is back down to 1.5 s so a failed attempt reaches its base-final check (and the next clean
    // attempt) quickly; a first partial still arrives well inside this window, and the base final is the
    // backstop if it does not.
    private static readonly TimeSpan ResetGrace = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan MaxUtterance = TimeSpan.FromSeconds(30);
    // After a wake-only base final we start the next session already awake; give the user this long to begin
    // the command before the ordinary silence grace can close the session again.
    private static readonly TimeSpan FirstCommandGrace = TimeSpan.FromSeconds(3);

    private readonly HandsFreeOptions _options;
    private readonly IHexDictationClient _client;
    private readonly Action<AssistantState, string> _report;
    private readonly Func<string, CancellationToken, Task> _execute;
    private readonly Action<string> _notify;
    private readonly Action<double>? _levelReport;
    private readonly Action<HandsFreeWakeDiagnostic>? _wakeDiagnostic;
    private readonly bool _legacyHex;
    private readonly SpeakerActivityGate? _speakerGate;
    private readonly Func<double?>? _speakerPeak;
    private readonly bool _allowLocalFallbackOnNoPartials;
    private bool _startNextSessionAwake;
    private bool _speakerUnavailableLogged;
    private DateTimeOffset? _speakerUnavailableSince;
    private static readonly TimeSpan SpeakerPollInterval = TimeSpan.FromMilliseconds(100);
    // 0.49: a transient null peak (COM/enumeration hiccup, device switch) keeps the current suppression state for
    // this grace and retries on every poll instead of failing open immediately; after it, the guard logs
    // unavailable once and strict wake matching continues without the meter.
    private static readonly TimeSpan SpeakerMeterRetryGrace = TimeSpan.FromSeconds(1);

    public HandsFreeRunner(
        HandsFreeOptions options,
        IHexDictationClient client,
        Action<AssistantState, string> report,
        Func<string, CancellationToken, Task> execute,
        Action<string> notify,
        Action<double>? levelReport = null,
        Action<HandsFreeWakeDiagnostic>? wakeDiagnostic = null,
        bool legacyHex = true,
        Func<double?>? speakerPeak = null,
        bool allowLocalFallbackOnNoPartials = false)
    {
        _options = options;
        _client = client;
        _report = report;
        _execute = execute;
        _notify = notify;
        _levelReport = levelReport;
        _wakeDiagnostic = wakeDiagnostic;
        _legacyHex = legacyHex;
        _allowLocalFallbackOnNoPartials = allowLocalFallbackOnNoPartials;
        // 0.48 speaker playback echo guard: only created when the setting is on. A test-injected peak provider wins;
        // otherwise the default provider is the Core Audio peak meter across all active render endpoints (0.54;
        // default-endpoint fallback) or the HEXVOICE_E2E_SPEAKER_PEAK seam. When the setting is off the meter is
        // never constructed or read.
        if (options.IgnoreSpeakerAudio)
        {
            _speakerPeak = speakerPeak ?? SpeakerPlaybackGuard.CreatePeakProvider();
            _speakerGate = new SpeakerActivityGate();
        }
    }

    /// <summary>Raises a transient, privacy-safe wake diagnostic (outcome + local time + wake phrase only).</summary>
    private void ReportWakeDiagnostic(HandsFreeWakeDiagnosticKind kind) =>
        _wakeDiagnostic?.Invoke(new HandsFreeWakeDiagnostic(kind, _options.WakePhrase, DateTimeOffset.Now));

    public static HandsFreeOptions OptionsFromSettings(AppSettings settings) =>
        new(
            settings.WakePhrase,
            settings.StopPhrase,
            TimeSpan.FromMilliseconds(HandsFreeSettings.NormalizeSilenceGrace(settings.SilenceGraceMilliseconds)),
            ResetGrace,
            MaxUtterance: MaxUtterance,
            // 0.48: production/runner default is Strict (the persisted default); Balanced/Broad are explicit opt-ins.
            WakeSensitivity: HandsFreeSettings.NormalizeWakeSensitivity(settings.WakeSensitivity),
            // 0.48: speaker playback echo guard is on by default via the persisted setting.
            IgnoreSpeakerAudio: settings.IgnoreSpeakerAudio);

    /// <summary>Preflight used by StartAsync so missing Hex/local-API/streaming support fails before listening starts.</summary>
    public static async Task ProbeAsync(IHexDictationClient client, CancellationToken token, bool legacyHex = true)
    {
        HexApiCapabilities capabilities;
        try
        {
            capabilities = await client.GetCapabilitiesAsync(token).ConfigureAwait(false);
        }
        catch (HexLocalApiException ex)
        {
            throw new AssistantStartException(StartErrorMessage(ex, legacyHex), ex);
        }

        if (!capabilities.ServiceCapture)
            throw new AssistantStartException("Hands-free needs Hex 3.9.0 or later with its local API. Start Hex and try again, or switch to push-to-talk in the Hands-free page.");
        if (!capabilities.DictationPartials)
            throw new AssistantStartException("Hands-free needs Hex 3.9.0 or later with live partial transcripts. Start Hex and choose a streaming speech model, or switch to push-to-talk in the Hands-free page.");
    }

    /// <summary>
    /// 0.55: pure fallback decision for the no-partials watchdog. Only legacy Hex hands-free with a local fallback
    /// target hands off to the bundled engine; the local engine keeps its existing local error, and legacy Hex
    /// without a fallback target keeps the existing Hex error.
    /// </summary>
    internal static HandsFreeNoPartialsAction DecideNoPartialsAction(bool legacyHex, bool localFallbackAvailable) =>
        legacyHex && localFallbackAvailable ? HandsFreeNoPartialsAction.FallbackToLocal : HandsFreeNoPartialsAction.ReportError;

    public async Task<HandsFreeRunOutcome> RunAsync(CancellationToken token)
    {
        var started = false;
        _startNextSessionAwake = false;
        try
        {
            while (!token.IsCancellationRequested)
            {
                IHexDictationSession? session = null;
                try
                {
                    session = await StartSessionAsync(token).ConfigureAwait(false);
                    if (!started)
                    {
                        started = true;
                        AppLog.Info("HANDSFREE_STARTED");
                        _notify("Hands-free listening - microphone on.");
                    }

                    // 0.49: refresh the speaker gate before deciding this session's starting state/message.
                    var gateActiveAtStart = RefreshSpeakerGateAtSessionStart();
                    var policy = new HandsFreePolicy(_options);
                    if (_startNextSessionAwake)
                    {
                        // The previous utterance's base final was wake-only. Keep listening already awake so the
                        // user can say the command without repeating the wake phrase; the pending first-command
                        // grace lives in this fresh policy for the new session only. 0.49: if speaker audio is
                        // audible right now, do NOT prime the session awake (speaker audio could otherwise become
                        // the command); start passive and let the guard suppress until it clears.
                        _startNextSessionAwake = false;
                        if (gateActiveAtStart)
                        {
                            AppLog.Info("HANDSFREE_PRIMED_AWAKE_SUPPRESSED: reason=speaker-audio");
                            _report(AssistantState.Listening, SpeakerPausedMessage);
                        }
                        else
                        {
                            policy.WakeWithoutText(DateTimeOffset.UtcNow, FirstCommandGrace);
                            _report(AssistantState.Recording, "Listening...");
                        }
                    }
                    else
                    {
                        _report(AssistantState.Listening, gateActiveAtStart ? SpeakerPausedMessage : ListeningMessage);
                    }
                    if (await RunSessionAsync(session, policy, token).ConfigureAwait(false))
                        return HandsFreeRunOutcome.FallbackToLocalOnNoPartials;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
                catch (HandsFreeFatalException ex)
                {
                    AppLog.Error("HANDSFREE_ERROR: " + ex.LogDetail);
                    _report(AssistantState.Error, ex.Message);
                    _notify(ex.Message);
                    return HandsFreeRunOutcome.Completed;
                }
                catch (HexLocalApiException ex)
                {
                    var message = started ? RuntimeErrorMessage(ex, _legacyHex) : StartErrorMessage(ex, _legacyHex);
                    AppLog.Error("HANDSFREE_ERROR: code=" + ex.Code);
                    _report(AssistantState.Error, message);
                    _notify(message);
                    return HandsFreeRunOutcome.Completed;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    var message = _legacyHex
                        ? "Hands-free stopped unexpectedly. Check Hex and the activity log, or switch to push-to-talk in the Hands-free page."
                        : "Hands-free stopped unexpectedly. Check the activity log, or switch to push-to-talk in the Hands-free page.";
                    AppLog.Error("HANDSFREE_ERROR: " + ex.GetType().Name);
                    _report(AssistantState.Error, message);
                    _notify(message);
                    return HandsFreeRunOutcome.Completed;
                }
                finally
                {
                    if (session is not null)
                    {
                        if (token.IsCancellationRequested) await CancelQuietlyAsync(session).ConfigureAwait(false);
                        try { await session.DisposeAsync().ConfigureAwait(false); }
                        catch (Exception) { }
                    }
                }
            }
        }
        finally
        {
            try { (_client as IDisposable)?.Dispose(); }
            catch (Exception) { }
        }

        return HandsFreeRunOutcome.Completed;
    }

    private string ListeningMessage =>
        "Hands-free listening - microphone on. Say \"" + _options.WakePhrase + "\" to start.";

    // 0.49: visible status while the speaker playback echo guard is actively suppressing passive wake detection.
    private string SpeakerPausedMessage =>
        "Speaker audio playing - wake paused. Say \"" + _options.WakePhrase + "\" after it stops.";

    private static string FormatSpeakerPeak(double? peak) => peak is { } value && double.IsFinite(value)
        ? value.ToString("0.###", CultureInfo.InvariantCulture)
        : "n/a";

    /// <summary>
    /// 0.49: session-start speaker-gate refresh. Reads the current render peak (and refreshes an already-active gate)
    /// so a new session knows whether speaker audio is audible before deciding to prime a wake-only session awake or
    /// which Listening message to show. If the peak is at/above the gate threshold, the gate opens immediately for
    /// this session start (the 0.48 attack delay is skipped here: starting a wake-primed session during audible audio
    /// must never happen). Logs transitions only; never transcript text.
    /// </summary>
    private bool RefreshSpeakerGateAtSessionStart()
    {
        if (_speakerGate is null || _speakerPeak is null) return false;
        var wasActive = _speakerGate.IsActive;
        var now = DateTimeOffset.UtcNow;
        var peak = _speakerPeak();
        if (peak is null)
        {
            // 0.49 F5: keep an already-open gate through the retry grace; a first-time null just starts the grace
            // (the session loop retries every poll and logs unavailable once the grace expires).
            _speakerUnavailableSince ??= now;
            return wasActive;
        }
        _speakerUnavailableSince = null;

        // 0.49 F1: SpeakerActivityGate opens immediately on any audible peak - no attack window at session start.
        var active = _speakerGate.Update(peak, now);
        if (active && !wasActive)
        {
            AppLog.Info("SPEAKER_GUARD: state=active; peak=" + FormatSpeakerPeak(peak) + "; action=suppress-wake; sensitivity="
                + HandsFreeSettings.NormalizeOptionWakeSensitivity(_options.WakeSensitivity));
            AppLog.Info("WAKE_SUPPRESSED: reason=speaker-audio");
        }
        else if (!active && wasActive)
        {
            AppLog.Info("SPEAKER_GUARD: state=clear; peak=" + FormatSpeakerPeak(peak) + "; action=resume-wake");
        }
        return active;
    }

    private async Task<IHexDictationSession> StartSessionAsync(CancellationToken token)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await _client.StartDictationAsync(DictationSource, token).ConfigureAwait(false);
            }
            catch (HexLocalApiException ex) when (attempt < MaxStartAttempts && IsTransientStartError(ex.Code))
            {
                AppLog.Warn("HANDSFREE_START_RETRY: code=" + ex.Code + "; attempt=" + attempt);
                await Task.Delay(TimeSpan.FromMilliseconds(500 * (1 << (attempt - 1))), token).ConfigureAwait(false);
            }
        }
    }

    private static bool IsTransientStartError(string code) => code is
        "dictation-busy" or "service-capture-busy" or "service-capture-unavailable" or "timeout" or "network-error" or "request-timeout";

    /// <summary>
    /// Runs one HandsFree dictation session. Returns true only for the 0.55 legacy Hex no-partials fallback: the
    /// watchdog fired with local fallback allowed, no error was reported and the host must switch this run to the
    /// bundled local speech engine. A normal cancel/error/session end returns false.
    /// </summary>
    private async Task<bool> RunSessionAsync(IHexDictationSession session, HandsFreePolicy policy, CancellationToken token)
    {
        var sessionStartedAt = DateTimeOffset.UtcNow;
        var firstPartialAt = DateTimeOffset.MinValue;
        var wasAwake = false;
        var voiceSeen = false;
        var lastVoiceAt = DateTimeOffset.MinValue;
        var voiceBoutStart = DateTimeOffset.MinValue;
        var lastPartialProgressAt = DateTimeOffset.MinValue;
        var lastPartialSnapshot = string.Empty;
        // Latest non-empty normalized-ish snapshot of the passive attempt, used only to decide whether a no-wake
        // discard was a plausible wake attempt (near miss). It is never logged or shown.
        var lastHeardSnapshot = string.Empty;
        var lastCaption = string.Empty;
        var lastCaptionAt = DateTimeOffset.MinValue;
        string? endedCode = null;
        // 0.48 speaker playback echo guard state (only meaningful when the setting was on and a gate exists).
        var speakerGuardActive = _speakerGate?.IsActive ?? false;
        var lastSpeakerPollAt = DateTimeOffset.MinValue;
        // 0.49: true while the paused status has been reported and not yet restored to the normal Listening message.
        // RunAsync already reported the paused message when the gate was active at session start.
        var speakerPausedReported = speakerGuardActive;

        // Polls the speaker-output peak (0.54: max across all active render endpoints; about every 100 ms during a
        // session; forced before a base-final check) and drives the pure SpeakerActivityGate. Logs transition
        // metadata only - never transcript text. Returns true
        // while speaker audio is considered audible. 0.49: a guard that opens while the policy is awake only keeps
        // the session ("awake-keep") when a command caption is already non-empty; an awake session with an empty
        // Caption (wake-only primed next session, or just after a wake phrase with no command text yet) is discarded
        // like a passive attempt, so speaker audio can never become the command.
        bool PollSpeakerGuard(bool force = false)
        {
            if (_speakerGate is null || _speakerPeak is null) return false;
            var now = DateTimeOffset.UtcNow;
            if (!force && now - lastSpeakerPollAt < SpeakerPollInterval) return speakerGuardActive;
            lastSpeakerPollAt = now;
            var wasActive = _speakerGate.IsActive;
            var peak = _speakerPeak();
            if (peak is null)
            {
                // 0.49 F5: a transient null reading keeps the current suppression state through a short grace and
                // retries on every poll instead of failing open immediately. While the gate was open the hold
                // remains in force; if the gate was already inactive, strict matching continues as before.
                _speakerUnavailableSince ??= now;
                if (now - _speakerUnavailableSince.Value < SpeakerMeterRetryGrace)
                    return speakerGuardActive;

                if (!_speakerUnavailableLogged)
                {
                    _speakerUnavailableLogged = true;
                    AppLog.Warn(SpeakerPlaybackGuard.UnavailableLog);
                }
                var wasSuppressing = speakerGuardActive || wasActive;
                _speakerGate.Reset();
                speakerGuardActive = false;
                if (wasSuppressing) AppLog.Info("SPEAKER_GUARD: state=clear; peak=n/a; action=resume-wake");
                if (speakerPausedReported)
                {
                    if (!policy.IsAwake) _report(AssistantState.Listening, ListeningMessage);
                    speakerPausedReported = false;
                }
                return false;
            }
            _speakerUnavailableSince = null;

            var active = _speakerGate.Update(peak, now);
            speakerGuardActive = active;
            if (active && !wasActive)
            {
                if (policy.IsAwake && policy.Caption.Length > 0)
                {
                    // A command is already being spoken (non-empty caption): speaker audio must not cut it off.
                    AppLog.Info("SPEAKER_GUARD: state=active; peak=" + FormatSpeakerPeak(peak) + "; action=awake-keep");
                }
                else
                {
                    // 0.49: passive attempt OR an awake session without command text (wake-only primed next session,
                    // or a wake match with no caption yet): discard/reset and suppress until the gate clears, so
                    // speaker audio can never become the command. Log text is identical to 0.48 suppress-wake.
                    policy.Reset();
                    AppLog.Info("SPEAKER_GUARD: state=active; peak=" + FormatSpeakerPeak(peak) + "; action=suppress-wake; sensitivity=" + policy.WakeSensitivity);
                    AppLog.Info("WAKE_SUPPRESSED: reason=speaker-audio");
                    _report(AssistantState.Listening, SpeakerPausedMessage);
                    speakerPausedReported = true;
                }
            }
            else if (!active && wasActive)
            {
                AppLog.Info("SPEAKER_GUARD: state=clear; peak=" + FormatSpeakerPeak(peak) + "; action=resume-wake");
                if (speakerPausedReported)
                {
                    if (!policy.IsAwake) _report(AssistantState.Listening, ListeningMessage);
                    speakerPausedReported = false;
                }
            }

            return speakerGuardActive;
        }

        void ReportError(string message, string logDetail) =>
            throw new HandsFreeFatalException(message, logDetail);

        void ShowCaption(string? caption, bool force)
        {
            var text = caption?.Trim() ?? string.Empty;
            var now = DateTimeOffset.UtcNow;
            if (!force && string.Equals(text, lastCaption, StringComparison.Ordinal)) return;
            if (!force && now - lastCaptionAt < CaptionThrottle) return;
            lastCaption = text;
            lastCaptionAt = now;
            _report(AssistantState.Recording, text.Length == 0 ? "Listening..." : "Hearing: " + Shorten(text, 160));
        }

        // Local hands-free only: when voice/partials arrived but no wake matched, finish the utterance with
        // the base model and re-check the same fuzzy/lead-in wake rules on that final transcript before
        // discarding it. This rescues a short wake word tiny.en missed or misheard. Only wake outcome and
        // metadata are logged; pre-wake transcript text never is. Legacy Hex hands-free keeps its existing
        // cancel path (Hex's FinishAsync is part of the Hex handoff flow).
        async Task<bool> FinishPassiveAttemptWithBaseAsync()
        {
            // 0.48: speaker audio became audible - never run the passive base-final wake check on a transcript that
            // may be speaker playback. Cancel the capture instead and wait for the guard to clear.
            if (speakerGuardActive || PollSpeakerGuard(force: true))
            {
                AppLog.Info("HANDSFREE_DISCARDED: reason=speaker-audio; detail=base-no-wake");
                await CancelQuietlyAsync(session).ConfigureAwait(false);
                policy.Reset();
                return true;
            }

            AppLog.Info("HANDSFREE_BASE_FINAL: partials=" + (lastPartialProgressAt == DateTimeOffset.MinValue ? "none" : "seen"));
            // 0.57.1: this is a passive wake check, not a wake-triggered transcription. Keep the UI in its quiet
            // Listening state while the base model checks the utterance, so unrelated ambient speech cannot flash
            // the "Transcribing..." speech bubble. Once a wake phrase actually matches, the next state (Processing for
            // a command, or the primed awake session's Recording for a wake-only phrase) brings the bubble back.
            string transcript;
            try
            {
                transcript = await session.FinishAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return true;
            }
            catch (HexLocalApiException ex) when (ex.Code is "capture-discarded" or "cancelled")
            {
                AppLog.Info("HANDSFREE_DISCARDED: reason=finish-" + ex.Code + "; detail=base-no-wake");
                policy.Reset();
                return true;
            }
            catch (HexLocalApiException ex)
            {
                ReportError(RuntimeErrorMessage(ex, _legacyHex), "finish code=" + ex.Code);
                return true;
            }

            if (token.IsCancellationRequested) return true;

            // 0.48: the capture finished, but speaker audio became audible while it ran (or is still audible). Skip
            // the base-final passive wake check entirely so playback can never wake the phrase.
            if (speakerGuardActive || PollSpeakerGuard(force: true))
            {
                AppLog.Info("HANDSFREE_DISCARDED: reason=speaker-audio; detail=base-no-wake");
                policy.Reset();
                return true;
            }

            var final = policy.ExtractFinal(transcript, out var fuzzy, out var leadIn, out var family);
            if (final.HasWake)
            {
                AppLog.Info("WAKE_MATCH: source=base-final; fuzzy=" + (fuzzy ? "yes" : "no") + "; leadin=" + (leadIn ? "yes" : "no")
                    + "; family=" + (family ? "yes" : "no") + "; sensitivity=" + policy.WakeSensitivity);
                ReportWakeDiagnostic(HandsFreeWakeDiagnosticKind.WakeHeard);
                if (final.Command.Length == 0)
                {
                    // Wake-only: start the next session already awake so the user can say the command
                    // without repeating the wake phrase. No transcript text is logged.
                    AppLog.Info("HANDSFREE_FINISHED: reason=base-final; wake=yes; result=empty");
                    _startNextSessionAwake = true;
                    policy.Reset();
                    return true;
                }

                AppLog.Info("HANDSFREE_FINISHED: reason=base-final; wake=yes; result=ok");
                var commandText = UtilityCommandText.PreserveVerbatim(transcript, final.Command);
                _report(AssistantState.Processing, "Command: " + Shorten(commandText, 160));
                try
                {
                    await _execute(commandText, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    return true;
                }
                catch (Exception ex)
                {
                    AppLog.Error("HANDSFREE_COMMAND_FAILED: " + ex.GetType().Name);
                }
                policy.Reset();
                return true;
            }

            AppLog.Info("HANDSFREE_DISCARDED: reason=no-wake; detail=base-no-wake");
            // Near-miss notice gate: in-memory snapshot/final only; the diagnostic and log carry no text.
            if (HandsFreeDiagnostics.LooksLikeWakeAttempt(_options.WakePhrase, lastHeardSnapshot, policy.WakeSensitivity)
                || HandsFreeDiagnostics.LooksLikeWakeAttempt(_options.WakePhrase, transcript, policy.WakeSensitivity))
                ReportWakeDiagnostic(HandsFreeWakeDiagnosticKind.NoWake);
            policy.Reset();
            return true;
        }

        async Task<bool> HandleActionAsync(HandsFreeAction action, bool fromPartial)
        {
            switch (action.Kind)
            {
                case HandsFreeActionKind.None:
                    if (fromPartial && policy.IsAwake)
                    {
                        ShowCaption(policy.Caption, force: !wasAwake);
                        wasAwake = true;
                    }
                    return false;

                case HandsFreeActionKind.CancelAndRestart:
                    if (string.Equals(action.Reason, "no-wake", StringComparison.Ordinal) && !_legacyHex)
                    {
                        // Local hands-free: before discarding, let the base model re-check the utterance for
                        // the wake phrase (tiny.en partials are the weak link for short wake words).
                        return await FinishPassiveAttemptWithBaseAsync().ConfigureAwait(false);
                    }

                    AppLog.Info("HANDSFREE_DISCARDED: reason=" + action.Reason
                        + "; detail=" + (lastPartialProgressAt == DateTimeOffset.MinValue ? "levels-only" : "mismatch"));
                    // Speech (or voice activity) was discarded because no wake phrase matched. Only surface a
                    // no-wake notice when the discarded words plausibly were a wake attempt (near miss); ordinary
                    // ambient speech stays log-only so the UI does not nag while just listening. The diagnostic
                    // carries the outcome, wake phrase and local time only - never the pre-wake transcript.
                    if (string.Equals(action.Reason, "no-wake", StringComparison.Ordinal)
                        && HandsFreeDiagnostics.LooksLikeWakeAttempt(_options.WakePhrase, lastHeardSnapshot, policy.WakeSensitivity))
                        ReportWakeDiagnostic(HandsFreeWakeDiagnosticKind.NoWake);
                    await CancelQuietlyAsync(session).ConfigureAwait(false);
                    policy.Reset();
                    return true;

                case HandsFreeActionKind.Finish:
                    wasAwake = false;
                    _report(AssistantState.Transcribing, "Transcribing...");
                    string transcript;
                    try
                    {
                        transcript = await session.FinishAsync(token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested)
                    {
                        return true;
                    }
                    catch (HexLocalApiException ex) when (ex.Code is "capture-discarded" or "cancelled")
                    {
                        AppLog.Info("HANDSFREE_DISCARDED: reason=finish-" + ex.Code);
                        policy.Reset();
                        return true;
                    }
                    catch (HexLocalApiException ex)
                    {
                        ReportError(RuntimeErrorMessage(ex, _legacyHex), "finish code=" + ex.Code);
                        return true;
                    }

                    if (token.IsCancellationRequested) return true;
                    // Finish is only emitted while the policy is awake, so the action's caption is the last
                    // awake caption from live partials. Pass it so a final transcript that drops the wake
                    // phrase is accepted as the command (or the caption is used when the final is empty),
                    // while ambient pre-wake speech can never reach this path.
                    var final = policy.ExtractFinal(transcript, action.Caption ?? action.Command ?? string.Empty);
                    AppLog.Info("HANDSFREE_FINISHED: reason=" + action.Reason + "; wake=" + (final.HasWake ? "yes" : "no") + "; result=" + final.Reason);
                    if (!final.HasWake || final.Command.Length == 0)
                    {
                        policy.Reset();
                        return true;
                    }

                    // Hands-free policy normalizes command text (punctuation stripped). Calculator symbols and raw
                    // web-search query text only survive in the final transcript: calculators and web searches get
                    // the verbatim post-wake command; every other command keeps the normalized text as before.
                    var commandText = UtilityCommandText.PreserveVerbatim(transcript, final.Command);
                    _report(AssistantState.Processing, "Command: " + Shorten(commandText, 160));
                    try
                    {
                        await _execute(commandText, token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested)
                    {
                        return true;
                    }
                    catch (Exception ex)
                    {
                        AppLog.Error("HANDSFREE_COMMAND_FAILED: " + ex.GetType().Name);
                    }
                    policy.Reset();
                    return true;
            }
            return false;
        }

        while (!token.IsCancellationRequested)
        {
            // 0.48: poll the default-render peak about every 100 ms and drive the speaker activity gate. A gate that
            // opens while passive discards the attempt and suppresses wake matching until the hold time has passed.
            PollSpeakerGuard();

            while (session.Events.TryRead(out var ev))
            {
                var now = DateTimeOffset.UtcNow;
                switch (ev)
                {
                    case HexPartialEvent partial:
                        // 0.49 F1 (onset race): force a fresh peak read immediately before handling a partial instead
                        // of relying only on the once-per-loop throttled poll. SpeakerActivityGate now opens on ANY
                        // audible sample (no attack delay), so an audio onset coinciding with a wake partial suppresses
                        // it before OnPartial can wake (passive, wake-only primed awake, or awake with an empty
                        // caption). The base-final checks already force-poll before and after FinishAsync.
                        PollSpeakerGuard(force: true);
                        var stable = partial.Stable ?? string.Empty;
                        var tentative = partial.Tentative ?? string.Empty;
                        var snapshot = (stable + " " + tentative).Trim();
                        if (!string.Equals(snapshot, lastPartialSnapshot, StringComparison.Ordinal))
                        {
                            lastPartialSnapshot = snapshot;
                            if (speakerGuardActive && !policy.IsAwake)
                            {
                                // 0.48 speaker guard: passive snapshots are ignored while speaker audio is audible.
                                // Only the dedupe marker above is kept, so this snapshot is not replayed after release.
                            }
                            else
                            {
                                var normalizedLength = VoiceCommandText.Normalize(snapshot).Length;
                                if (normalizedLength > 0)
                                {
                                    lastPartialProgressAt = now;
                                    lastHeardSnapshot = snapshot;
                                    if (firstPartialAt == DateTimeOffset.MinValue)
                                    {
                                        firstPartialAt = now;
                                        // 0.45 timing metadata: how long after this listening session started the
                                        // first non-empty partial arrived. Length only - never transcript text.
                                        AppLog.Info("HANDSFREE_FIRST_PARTIAL: afterMs=" + (long)(now - sessionStartedAt).TotalMilliseconds
                                            + "; chars=" + normalizedLength);
                                    }
                                }
                            }
                        }
                        // 0.48 speaker guard: never feed a passive partial into wake matching while speaker audio is
                        // audible (no OnPartial, no mismatch latch, no wake/near-miss update). An awake session is not
                        // suppressed: commands already awake keep working unchanged.
                        if (speakerGuardActive && !policy.IsAwake) break;
                        var awakeBeforePartial = policy.IsAwake;
                        var mismatchBeforePartial = policy.HasMismatch;
                        var partialAction = policy.OnPartial(stable, tentative, now);
                        // A wake just matched on this snapshot. Finish counts too: "wake phrase + stop phrase" in
                        // one snapshot never reports IsAwake because the policy has already moved to Finished.
                        if (!awakeBeforePartial && (policy.IsAwake || partialAction.Kind == HandsFreeActionKind.Finish))
                        {
                            AppLog.Info("WAKE_MATCH: source=partial; fuzzy=" + (policy.LastWakeMatchedFuzzy ? "yes" : "no")
                                + "; leadin=" + (policy.LastWakeMatchedLeadIn ? "yes" : "no")
                                + "; family=" + (policy.LastWakeMatchedPrefixFamily ? "yes" : "no")
                                + "; recovered=" + (mismatchBeforePartial ? "yes" : "no")
                                + "; wakeAfterFirstPartialMs=" + (firstPartialAt == DateTimeOffset.MinValue
                                    ? -1
                                    : (long)(now - firstPartialAt).TotalMilliseconds)
                                + "; sensitivity=" + policy.WakeSensitivity);
                            ReportWakeDiagnostic(HandsFreeWakeDiagnosticKind.WakeHeard);
                        }
                        if (await HandleActionAsync(partialAction, fromPartial: true).ConfigureAwait(false)) return false;
                        break;

                    case HexLevelEvent level:
                        _levelReport?.Invoke(NormalizeLevel(level.RmsDb, level.PeakDb));
                        // 0.48 speaker guard: do not feed level activity to the policy while passive and audible
                        // (levels cannot match a wake by themselves, but a passive attempt must stay discarded).
                        if (speakerGuardActive && !policy.IsAwake) break;
                        if (level.RmsDb >= _options.VoiceRmsDb || level.PeakDb >= _options.VoicePeakDb)
                        {
                            if (!voiceSeen || now - lastVoiceAt > TimeSpan.FromSeconds(1.5)) voiceBoutStart = now;
                            lastVoiceAt = now;
                            voiceSeen = true;
                        }
                        if (await HandleActionAsync(policy.OnLevel(level.RmsDb, level.PeakDb, now), fromPartial: false).ConfigureAwait(false)) return false;
                        break;

                    case HexSessionEndedEvent ended:
                        endedCode = ended.ErrorCode ?? "ended";
                        break;
                }
                if (endedCode is not null) break;
            }

            if (endedCode is not null)
            {
                ReportError(_legacyHex
                    ? "Hex ended the hands-free capture unexpectedly. Start the assistant again, or switch to push-to-talk in the Hands-free page."
                    : "The microphone stopped working or the capture ended unexpectedly. Start the assistant again, or switch to push-to-talk in the Hands-free page.", "session-ended code=" + endedCode);
                return false;
            }

            // Streaming models update partials while voice is present. If a voice bout lasts longer than the
            // watchdog without any non-empty partial progress, the selected model is not streaming (or is stalled);
            // fail with a clear error instead of leaving the user talking to a silent caption.
            var watchdogNow = DateTimeOffset.UtcNow;
            if (voiceSeen
                // 0.48: while the speaker guard is suppressing passive wake detection, speaker audio may keep the
                // input level up without producing partials; that is expected and must not fail the session.
                && !(speakerGuardActive && !policy.IsAwake)
                && watchdogNow - lastVoiceAt <= TimeSpan.FromSeconds(1.5)
                && watchdogNow - voiceBoutStart > PartialWatchdog
                && lastPartialProgressAt < voiceBoutStart)
            {
                if (DecideNoPartialsAction(_legacyHex, _allowLocalFallbackOnNoPartials) == HandsFreeNoPartialsAction.FallbackToLocal)
                {
                    // 0.55: the selected Hex model does not stream live text. Switch to the bundled local speech
                    // engine instead of leaving the user on Assistant Error; the host continues listening after this
                    // run returns. Info/warn only (never an ERROR line) and metadata only (never transcript text).
                    AppLog.Warn("HANDSFREE_NO_PARTIALS: legacy=hex; action=local-fallback");
                    return true;
                }
                ReportError(_legacyHex
                    ? "Live text is not available for the current Hex speech model. Hands-free needs a streaming model such as Parakeet Unified English on a supported GPU. Switch to push-to-talk in the Hands-free page, or choose a streaming model in Hex."
                    : "Live captions are not keeping up with the local speech engine. Switch to push-to-talk in the Hands-free page, or start the assistant again.", "no-partials");
                return false;
            }

            if (!(speakerGuardActive && !policy.IsAwake)
                && await HandleActionAsync(policy.Tick(DateTimeOffset.UtcNow), fromPartial: false).ConfigureAwait(false)) return false;
            await Task.Delay(TickInterval, token).ConfigureAwait(false);
        }

        return false;
    }

    /// <summary>Maps Hex level frames (dBFS) to a 0..1 value for the compact volume bubble.</summary>
    internal static double NormalizeLevel(double rmsDb, double peakDb)
    {
        if (!double.IsFinite(rmsDb) || !double.IsFinite(peakDb)) return 0d;
        var rms = Math.Clamp((rmsDb + 55d) / 50d, 0d, 1d);
        var peak = Math.Clamp((peakDb + 45d) / 45d, 0d, 1d) * 0.85d;
        return Math.Clamp(Math.Max(rms, peak), 0d, 1d);
    }

    private static async Task CancelQuietlyAsync(IHexDictationSession session)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await session.CancelAsync(cts.Token).ConfigureAwait(false);
        }
        catch (Exception)
        {
        }
    }

    public static string StartErrorMessage(HexLocalApiException ex, bool legacyHex = true) => legacyHex
        ? ex.Code switch
        {
            "discovery-not-found" or "network-error" or "timeout" or "request-timeout" =>
                "Hands-free needs Hex 3.9.0 or later running on Windows. Start Hex and try again, or switch to push-to-talk in the Hands-free page.",
            "unsupported-api-version" or "discovery-invalid" or "discovery-unreadable" =>
                "Hands-free needs Hex 3.9.0 or later. Update Hex, or switch to push-to-talk in the Hands-free page.",
            "service-capture-unavailable" =>
                "The Hex listener did not answer. Start Hex and try again, or switch to push-to-talk in the Hands-free page.",
            "service-capture-busy" or "dictation-busy" =>
                "Hex is busy recording. Finish that capture and try again, or switch to push-to-talk in the Hands-free page.",
            _ => "Hands-free could not start. Check Hex and the activity log, or switch to push-to-talk in the Hands-free page.",
        }
        : ex.Code switch
        {
            "microphone-unavailable" or "microphone-lost" =>
                "The microphone could not be opened. Check that it is connected and allowed, then start the assistant again, or switch to push-to-talk in the Hands-free page.",
            "transcription-failed" =>
                "The local speech model could not transcribe. Check the activity log, then start the assistant again.",
            "e2e-script-invalid" =>
                "Scripted hands-free speech is misconfigured. Check the test script and try again.",
            _ => "Hands-free could not start. Check the activity log, or switch to push-to-talk in the Hands-free page.",
        };

    public static string RuntimeErrorMessage(HexLocalApiException ex, bool legacyHex = true) => legacyHex
        ? ex.Code switch
        {
            "microphone-lost" or "microphone-unavailable" =>
                "Hex could not use the microphone. Check that it is connected and allowed, then start the assistant again.",
            "service-capture-busy" or "dictation-busy" =>
                "Hex is busy recording. Finish that capture and start the assistant again, or switch to push-to-talk in the Hands-free page.",
            "timeout" or "gateway-timeout" or "dictation-timeout" or "request-timeout" =>
                "Hex did not respond in time. Start the assistant again, or switch to push-to-talk in the Hands-free page.",
            _ => "Hands-free stopped unexpectedly. Check Hex and the activity log, or switch to push-to-talk in the Hands-free page.",
        }
        : ex.Code switch
        {
            "microphone-lost" or "microphone-unavailable" =>
                "The microphone stopped working. Check that it is connected and allowed, then start the assistant again.",
            "transcription-failed" =>
                "The local speech model could not transcribe. Start the assistant again, or switch to push-to-talk in the Hands-free page.",
            "timeout" or "gateway-timeout" or "dictation-timeout" or "request-timeout" =>
                "The local speech engine did not respond in time. Start the assistant again, or switch to push-to-talk in the Hands-free page.",
            _ => "Hands-free stopped unexpectedly. Check the activity log, or switch to push-to-talk in the Hands-free page.",
        };

    private static string Shorten(string value, int maxLength)
    {
        var singleLine = value.Replace("\r", " ").Replace("\n", " ").Trim();
        if (singleLine.Length <= maxLength) return singleLine;
        return maxLength > 3 ? singleLine[..(maxLength - 3)] + "..." : singleLine[..maxLength];
    }

    private sealed class HandsFreeFatalException : Exception
    {
        public string LogDetail { get; }

        public HandsFreeFatalException(string message, string logDetail) : base(message)
        {
            LogDetail = logDetail;
        }
    }
}
