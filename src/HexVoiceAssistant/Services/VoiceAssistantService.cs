using System.Media;
using System.Globalization;

namespace HexVoiceAssistant;

public enum AssistantState
{
    Stopped,
    Starting,
    Listening,
    Recording,
    Transcribing,
    Processing,
    Stopping,
    Error,
}

public sealed record AssistantStatus(AssistantState State, string Message);

/// <summary>
/// 0.55: metadata for an automatic hands-free speech-engine fallback (never transcript text). Raised through
/// <see cref="VoiceAssistantService.SpeechEngineFallback"/> when the legacy Hex no-partials watchdog switches
/// this run to the bundled local speech engine.
/// </summary>
public sealed record SpeechEngineFallbackInfo(string Preferred, string Reason, SpeechEngineMode Engine, bool Persisted)
{
    /// <summary>Watchdog reason: voice levels arrived but the Hex model produced no live partial text.</summary>
    public const string NoLiveTextReason = "hex-no-live-text";
}

public sealed class AssistantStartException : Exception
{
    public AssistantStartException(string message) : base(message) { }
    public AssistantStartException(string message, Exception innerException) : base(message, innerException) { }
}

public sealed class VoiceAssistantService : IDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(15);
    private static readonly TimeSpan StatusTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan StartHexTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DictationStartTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan DictationStopTimeout = TimeSpan.FromSeconds(180);
    private static readonly TimeSpan CancelTimeout = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Test-only: with the local scripted push-to-talk text (HEXVOICE_E2E_LOCAL_SPEECH_PTT_TEXT) set, simulate one
    /// push-to-talk chord press/release so the local recording → transcription → command pipeline can be exercised
    /// without injecting global keyboard input. Inert unless set to "1".
    /// </summary>
    internal const string LocalPttAutoVariable = "HEXVOICE_E2E_LOCAL_SPEECH_PTT_AUTO";

    private readonly SemaphoreSlim _lifecycle = new(1, 1);
    private readonly object _stateGate = new();
    private CancellationTokenSource? _runCts;
    private Task? _runTask;
    private HexCli? _hex;
    private SpeechEngineMode _engineMode = SpeechEngineMode.Local;
    private LocalSpeechRuntime? _localRuntime;
    private LocalSpeechEngine? _localSpeech;
    private LocalPushToTalkSession? _pttSession;
    private AppCatalog? _catalog;
    private bool _catalogIsPro;
    private ConfigFileChangeTracker? _configTracker;
    private HexShortcutGuard? _shortcutGuard;
    private HotkeyChord _pushToTalkChord = HotkeyChord.Default;
    private readonly HexIndicatorGuard _hudGuard = new();
    private MicrophoneLevelMonitor? _levelMonitor;
    private string? _pttMicrophoneDevice;
    private volatile bool _recording;
    private bool _handsFreeRun;
    private HandsFreeHexShortcutListener? _hexShortcutListener;
    private AssistantState _state = AssistantState.Stopped;
    private bool _disposed;
    // Built-in one-shot voice timers (session-only, one active timer). Independent of Start/Stop; disposed with the service.
    private readonly SystemTimerService _timers;

    public event Action<AssistantStatus>? StatusChanged;
    public event Action<string>? NotificationRequested;
    public event Action<VoiceCommandHistoryEntry>? CommandRecorded;
    public event Action<double>? InputLevelChanged;
    /// <summary>Transient, privacy-safe wake outcome (never the pre-wake transcript); raised from the runner thread.</summary>
    public event Action<HandsFreeWakeDiagnostic>? WakeDiagnostic;
    /// <summary>
    /// 0.55: raised from the runner thread when legacy Hex hands-free finds that the current Hex model does not
    /// send live text and automatically switches this run to the bundled local speech engine. Metadata only; never
    /// transcript text. Handlers that touch UI state must marshal to the UI thread.
    /// </summary>
    public event Action<SpeechEngineFallbackInfo>? SpeechEngineFallback;

    public Func<string, CancellationToken, Task<bool>>? ConfirmCloseRequested { get; set; }

    /// <summary>Themed confirmation for sleep / sign out / restart / shut down. Null means "do not perform".</summary>
    public Func<SystemConfirmation, CancellationToken, Task<bool>>? ConfirmSystemActionRequested { get; set; }

    /// <summary>
    /// 0.42 Smart local actions (beta): confirms (with exact app/setting/current/new values), applies and
    /// read-back-verifies one allowlisted app-setting instruction on the UI thread. Null means "do not perform".
    /// </summary>
    public Func<SmartActionRequest, CancellationToken, Task<SmartActionOutcome>>? SmartActionRequested { get; set; }

    public VoiceAssistantService()
    {
        _timers = new SystemTimerService();
        _timers.Fired += OnTimerFired;
    }

    public AssistantState State
    {
        get
        {
            lock (_stateGate) return _state;
        }
    }

    public bool IsActive => State is AssistantState.Starting or AssistantState.Listening or AssistantState.Recording or
        AssistantState.Transcribing or AssistantState.Processing or AssistantState.Stopping;

    public async Task StartAsync()
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed) throw new ObjectDisposedException(nameof(VoiceAssistantService));
            if (State is not AssistantState.Stopped and not AssistantState.Error) return;

            var mode = SpeechEnginePolicy.Resolve();
            _engineMode = mode;
            var legacyHex = mode == SpeechEngineMode.Hex;
            if (!legacyHex
                && string.Equals(SpeechEnginePolicy.StartupPreference, SpeechEnginePolicy.HexValue, StringComparison.Ordinal)
                && !SpeechEnginePolicy.HasEnvironmentOverride())
            {
                // The saved preference is Hex but Hex was not found at startup; SpeechEnginePolicy already fell back
                // to the bundled local engine. Metadata only; the Settings page shows the same note.
                AppLog.Warn("SPEECH_ENGINE_FALLBACK: preferred=hex; reason=hex-not-found; engine=local");
            }

            await CleanStaleRunAsync().ConfigureAwait(false);
            if (legacyHex) await HexIndicatorGuard.RestoreLeftoverAsync().ConfigureAwait(false);

            var cts = new CancellationTokenSource();
            _runCts = cts;
            var token = cts.Token;
            try
            {
                if (legacyHex)
                {
                    SetState(AssistantState.Starting, "Checking Hex CLI...");
                    _hex = HexCli.Locate() ?? throw new AssistantStartException(
                        "Hex CLI was not found. Install Hex and make sure hex.com is at %APPDATA%\\hex\\bin\\hex.com or on PATH.");
                    await EnsureHexReadyAsync(token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                }
                else
                {
                    _hex = null;
                    SetState(AssistantState.Starting, "Starting speech engine...");
                    await PrepareLocalSpeechAsync(token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                }

                SetState(AssistantState.Starting, "Loading command mappings...");
                _catalogIsPro = ProEntitlement.IsPro;
                _catalog = ConfigStore.LoadCatalog(_catalogIsPro);
                _configTracker = new ConfigFileChangeTracker(AppPaths.ConfigPath);
                token.ThrowIfCancellationRequested();

                var settings = SettingsStore.Load();
                _pushToTalkChord = HotkeyChord.ParseOrDefault(settings.PushToTalkShortcut);
                if (HandsFreeSettings.IsOpenMic(settings))
                {
                    if (!HandsFreeSettings.IsConsentCurrent(settings))
                        throw new AssistantStartException("Hands-free needs consent. Open the Hands-free page to review and enable it.");

                    if (legacyHex)
                    {
                        using (var probeClient = new HexLocalApiClient())
                        {
                            await HandsFreeRunner.ProbeAsync(probeClient, token).ConfigureAwait(false);
                        }
                    }

                    var options = HandsFreeRunner.OptionsFromSettings(settings);
                    if (VoiceCommandText.Normalize(options.WakePhrase).Length == 0)
                        throw new AssistantStartException("The wake phrase is not valid. Update it on the Hands-free page.");
                    if (options.StopPhrase.Length > 0 && string.Equals(
                        VoiceCommandText.Normalize(options.WakePhrase),
                        VoiceCommandText.Normalize(options.StopPhrase),
                        StringComparison.OrdinalIgnoreCase))
                    {
                        throw new AssistantStartException("The wake phrase and stop phrase must be different. Update them on the Hands-free page.");
                    }
                    if (legacyHex)
                    {
                        // Hide Hex's own dictation HUD while we listen hands-free: the on-screen bubble is the single
                        // status surface, and Hex's HUD would otherwise appear as a second popup (with the Hex logo).
                        var hexCliForHud = _hex;
                        if (hexCliForHud is not null) await _hudGuard.HideAsync(hexCliForHud, token).ConfigureAwait(false);

                        // Real hands-free runs watch Hex's own dictation shortcut so it keeps working while our
                        // local-API service session would otherwise make Hex ignore it (see RunHandsFreeAsync).
                        // Quiet/fake-Hex environments never install the global hook.
                        _hexShortcutListener = await TryCreateHandsFreeShortcutListenerAsync(token).ConfigureAwait(false);
                    }
                    _handsFreeRun = true;
                    SetState(AssistantState.Starting, "Starting hands-free...");
                    _runTask = Task.Run(() => RunHandsFreeAsync(options, token), CancellationToken.None);
                    if (legacyHex) _ = RestoreHudWhenRunEndsAsync(_runTask);
                    AppLog.Info("Hands-free mode starting. Wake phrase configured in settings.");
                }
                else
                {
                    _handsFreeRun = false;
                    if (legacyHex) await PreparePushToTalkShortcutsAsync(token).ConfigureAwait(false);
                    else PrepareLocalPushToTalk();
                    _runTask = Task.Run(() => PollLoopAsync(token), CancellationToken.None);
                    SetState(AssistantState.Listening, "Listening - hold " + _pushToTalkChord.Display + " to speak.");
                    AppLog.Info("Assistant started. Push-to-talk: hold " + _pushToTalkChord.Display + ".");
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                _runTask = null;
                _runCts = null;
                _handsFreeRun = false;
                if (legacyHex)
                {
                    DisposeHexShortcutListener();
                    await _hudGuard.RestoreAsync().ConfigureAwait(false);
                    await RestoreShortcutsAsync().ConfigureAwait(false);
                }
                cts.Dispose();
                SetState(AssistantState.Stopped, "Assistant stopped.");
            }
            catch (Exception ex)
            {
                _runTask = null;
                _runCts = null;
                _handsFreeRun = false;
                if (legacyHex)
                {
                    DisposeHexShortcutListener();
                    await _hudGuard.RestoreAsync().ConfigureAwait(false);
                    await RestoreShortcutsAsync().ConfigureAwait(false);
                }
                cts.Dispose();
                var message = ex switch
                {
                    AssistantStartException startException => startException.Message,
                    InvalidDataException dataException => "Could not load command mappings. " + dataException.Message,
                    _ => "Could not start the assistant: " + ex.Message,
                };
                AppLog.Error("START_FAILED: " + ex.Message);
                SetState(AssistantState.Error, message);
                throw new AssistantStartException(message, ex);
            }
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public async Task StopAsync()
    {
        if (_disposed) return;

        var cts = _runCts;
        if (cts is not null)
        {
            try { cts.Cancel(); }
            catch (ObjectDisposedException) { }
        }

        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_runCts is null && _runTask is null)
            {
                if (State != AssistantState.Stopped) SetState(AssistantState.Stopped, "Assistant stopped.");
                return;
            }

            if (State != AssistantState.Error) SetState(AssistantState.Stopping, "Stopping...");
            var task = _runTask;
            _runTask = null;
            if (task is not null)
            {
                try { await task.ConfigureAwait(false); }
                catch (OperationCanceledException) { }
                catch (Exception ex) { AppLog.Error("LISTENER_SHUTDOWN_ERROR: " + ex.Message); }
            }

            if (_engineMode == SpeechEngineMode.Hex) DisposeHexShortcutListener();
            _recording = false;
            if (ShouldCancelDictationOnStop(_engineMode, _handsFreeRun)) await CancelDictationAsync().ConfigureAwait(false);
            _handsFreeRun = false;
            if (_engineMode == SpeechEngineMode.Hex)
            {
                await _hudGuard.RestoreAsync().ConfigureAwait(false);
                await RestoreShortcutsAsync().ConfigureAwait(false);
            }
            _runCts?.Dispose();
            _runCts = null;
            SetState(AssistantState.Stopped, "Assistant stopped.");
            AppLog.Info("Assistant stopped.");
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timers.Fired -= OnTimerFired;
        _timers.Dispose();
        try { _runCts?.Cancel(); }
        catch (ObjectDisposedException) { }
        try { _runTask?.Wait(TimeSpan.FromSeconds(2)); } catch (Exception) { }
        _runCts?.Dispose();
        _runCts = null;
        StopPushToTalkLevelMonitor();
        DisposeHexShortcutListener();
        try { _hudGuard.RestoreAsync().GetAwaiter().GetResult(); } catch (Exception) { }
        DisposeLocalSpeech();
        _lifecycle.Dispose();
        GC.SuppressFinalize(this);
    }

    private async Task CleanStaleRunAsync()
    {
        if (_runTask is null && _runCts is null) return;

        try { _runCts?.Cancel(); }
        catch (ObjectDisposedException) { }

        if (_runTask is not null)
        {
            try { await _runTask.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { AppLog.Error("STALE_LISTENER_ERROR: " + ex.Message); }
        }
        _runTask = null;
        _runCts?.Dispose();
        _runCts = null;
        if (_engineMode == SpeechEngineMode.Hex) DisposeHexShortcutListener();
        _recording = false;
        if (ShouldCancelDictationOnStop(_engineMode, _handsFreeRun)) await CancelDictationAsync().ConfigureAwait(false);
        _handsFreeRun = false;
        if (_engineMode == SpeechEngineMode.Hex)
        {
            await _hudGuard.RestoreAsync().ConfigureAwait(false);
            await RestoreShortcutsAsync().ConfigureAwait(false);
        }
    }

    private async Task RestoreHudWhenRunEndsAsync(Task runTask)
    {
        try { await runTask.ConfigureAwait(false); }
        catch (Exception) { }
        await _hudGuard.RestoreAsync().ConfigureAwait(false);
    }

    /// <summary>Reads Hex's dictation_hotkey + shortcut_mode and installs the hands-free handoff hook (real runs only).</summary>
    private async Task<HandsFreeHexShortcutListener?> TryCreateHandsFreeShortcutListenerAsync(CancellationToken token)
    {
        if (!HandsFreeHexShortcutListener.CanInstallHook())
        {
            AppLog.Info("HEX_SHORTCUT_HANDOFF_SKIPPED: reason=test-environment");
            return null;
        }
        try
        {
            var hex = _hex;
            if (hex is null) return null;
            var bindingText = await HexShortcuts.ReadDictationBindingAsync(hex, token).ConfigureAwait(false);
            if (!HexShortcutBinding.TryParse(bindingText, out var binding) || binding is null || !binding.IsHookCompatible)
            {
                AppLog.Info("HEX_SHORTCUT_HANDOFF_SKIPPED: reason=unsupported-binding; binding=" + (bindingText ?? "none"));
                return null;
            }
            var modeText = await HexShortcuts.ReadShortcutModeAsync(hex, token).ConfigureAwait(false);
            var mode = string.Equals(modeText, "toggle", StringComparison.OrdinalIgnoreCase) ? HexShortcutMode.Toggle : HexShortcutMode.Hold;
            var listener = new HandsFreeHexShortcutListener(binding, mode, installHook: true);
            if (!listener.Start())
            {
                listener.Dispose();
                AppLog.Warn("HEX_SHORTCUT_HANDOFF_SKIPPED: reason=hook-install-failed");
                return null;
            }
            AppLog.Info("HEX_SHORTCUT_HANDOFF_ARMED: mode=" + (mode == HexShortcutMode.Toggle ? "toggle" : "hold") + "; binding=" + binding.Display);
            return listener;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            AppLog.Warn("HEX_SHORTCUT_HANDOFF_SKIPPED: reason=read-failed; " + ex.Message);
            return null;
        }
    }

    private HandsFreeHexHandoff CreateHexHandoff(HandsFreeHexShortcutListener listener)
    {
        // The hook was only armed when _hex exists; the handoff acts on Hex's own dictation (native paste).
        var actions = new HexCliDictationHandoffActions(_hex!);
        return new HandsFreeHexHandoff(
            actions,
            listener,
            listener.Binding.Display,
            _ => _hudGuard.RestoreAsync(),
            cancellationToken => _hudGuard.HideAsync(_hex, cancellationToken),
            SetState,
            Notify,
            rearmHook: _ => listener.RearmHook());
    }

    private void DisposeHexShortcutListener()
    {
        var listener = _hexShortcutListener;
        _hexShortcutListener = null;
        if (listener is null) return;
        try { listener.Dispose(); }
        catch (Exception ex) { AppLog.Warn("HEX_SHORTCUT_HOOK_DISPOSE_FAILED: " + ex.Message); }
    }

    /// <summary>
    /// Hands-free orchestration loop. Each cycle runs HandsFreeRunner against a fresh local-API client until the
    /// run ends (error/stop) or the Hex-shortcut hook signals Start. On Start the cycle is cancelled and awaited
    /// (so Hex's service-based dictation session is released and Hex no longer ignores its own shortcut), the
    /// Hex dictation handoff runs (Hex records/transcribes/pastes natively), then a new hands-free cycle starts
    /// automatically. The user's mode/settings are never changed, except 0.55: when the no-partials watchdog finds
    /// that the selected Hex model does not stream live text, this run automatically switches to the bundled local
    /// speech engine (SpeechEngine is saved as local) and keeps hands-free listening.
    /// </summary>
    private async Task RunHandsFreeAsync(HandsFreeOptions options, CancellationToken token)
    {
        if (_engineMode != SpeechEngineMode.Hex)
        {
            await RunLocalHandsFreeAsync(options, token).ConfigureAwait(false);
            return;
        }
        try
        {
            while (!token.IsCancellationRequested)
            {
                var listener = _hexShortcutListener;
                using var cycleCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                var cycleToken = cycleCts.Token;
                var client = new HexLocalApiClient();
                var runner = new HandsFreeRunner(
                    options,
                    client,
                    SetState,
                    (command, cancellationToken) => ExecuteTranscriptAsync(command, cancellationToken, handsFree: true),
                    Notify,
                    ReportInputLevel,
                    diagnostic => WakeDiagnostic?.Invoke(diagnostic),
                    legacyHex: true,
                    allowLocalFallbackOnNoPartials: true);
                var runnerTask = Task.Run(() => runner.RunAsync(cycleToken), CancellationToken.None);
                try
                {
                    if (listener is null || !listener.IsHookActive)
                    {
                        await HandleHexRunnerFinishedAsync(runnerTask, options, token).ConfigureAwait(false);
                        break;
                    }

                    var triggerTask = listener.WaitForTriggerAsync(token);
                    var winner = await Task.WhenAny(runnerTask, triggerTask).ConfigureAwait(false);
                    if (winner == runnerTask)
                    {
                        await HandleHexRunnerFinishedAsync(runnerTask, options, token).ConfigureAwait(false);
                        break;
                    }

                    var trigger = await triggerTask.ConfigureAwait(false);
                    if (trigger != HexShortcutTrigger.Start)
                    {
                        cycleCts.Cancel();
                        if (await HandleHexRunnerFinishedAsync(runnerTask, options, token).ConfigureAwait(false)) return;
                        continue;
                    }

                    AppLog.Info("HEX_SHORTCUT_HANDOFF_PAUSE: cancelling hands-free session for Hex dictation.");
                    // Listening (not Recording/Processing) hides the app's own speech bubble while we pause.
                    SetState(AssistantState.Listening, "Switching to Hex dictation...");
                    cycleCts.Cancel();
                    if (await HandleHexRunnerFinishedAsync(runnerTask, options, token).ConfigureAwait(false)) return;
                    if (token.IsCancellationRequested) break;

                    var handoff = CreateHexHandoff(listener);
                    await handoff.RunAsync(token).ConfigureAwait(false);
                    listener.CompleteHandoff();
                    if (token.IsCancellationRequested) break;
                    // Loop: a fresh HexLocalApiClient/HandsFreeRunner restarts hands-free automatically.
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
                finally
                {
                    cycleCts.Cancel();
                    try { await runnerTask.ConfigureAwait(false); }
                    catch (Exception) { }
                }
            }
        }
        finally
        {
            DisposeHexShortcutListener();
        }
    }

    /// <summary>0.55: friendly, non-error notice shown when legacy Hex hands-free falls back to the bundled engine.</summary>
    internal const string SpeechEngineFallbackNotice =
        "Hex's current model doesn't send live text, so hands-free switched to the built-in speech engine. You can change this on the Settings page.";

    /// <summary>
    /// 0.55: awaits a legacy Hex runner and, when it ended because the no-partials watchdog found a non-streaming
    /// Hex model, switches the rest of this run to the bundled local speech engine and keeps hands-free listening.
    /// Returns true when that local fallback was handled (the caller must then stop the legacy Hex loop).
    /// </summary>
    private async Task<bool> HandleHexRunnerFinishedAsync(Task<HandsFreeRunOutcome> runnerTask, HandsFreeOptions options, CancellationToken token)
    {
        if (await runnerTask.ConfigureAwait(false) != HandsFreeRunOutcome.FallbackToLocalOnNoPartials) return false;
        await HandOffToLocalHandsFreeAsync(options, token).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// 0.55: the no-partials watchdog found that the selected Hex model does not stream live text. Instead of
    /// reporting an Assistant Error, switch the rest of this run to the bundled local speech engine: release the
    /// Hex-only HUD suppression and shortcut hook, update this run's cached engine preference and save
    /// SpeechEngine=local for the next launch, tell the UI (SpeechEngineFallback), prepare the local models if
    /// needed, then keep hands-free listening locally. The fallback itself never reports an Error state or
    /// notification; a local start failure still surfaces its own error.
    /// </summary>
    private async Task HandOffToLocalHandsFreeAsync(HandsFreeOptions options, CancellationToken token)
    {
        // Metadata-only log lines (no transcript text): both are info/warn, never an ERROR line.
        AppLog.Warn("SPEECH_ENGINE_FALLBACK: preferred=hex; reason=hex-no-live-text; engine=local");

        // Hex-only resources: put Hex's HUD back and release the dictation-shortcut hook before local listening.
        DisposeHexShortcutListener();
        await _hudGuard.RestoreAsync().ConfigureAwait(false);
        await RestoreShortcutsAsync().ConfigureAwait(false);

        // Make the switch effective for the rest of this run (mode, cached preference, later Resolve() calls) and
        // persist SpeechEngine=local so the next launch starts on the bundled engine.
        SpeechEnginePolicy.SetStartupPreference(SpeechEnginePolicy.LocalValue);
        _engineMode = SpeechEngineMode.Local;
        _hex = null;
        var persisted = SpeechEnginePolicy.PersistFallbackPreference();
        if (!persisted) AppLog.Warn("SPEECH_ENGINE_FALLBACK_PERSIST_FAILED: could not save SpeechEngine=local");

        // Non-error status message + notification, then the UI event so MainForm updates _settings.SpeechEngine,
        // saves and refreshes the Settings UI. The service has already saved the preference for headless runs too.
        SetState(AssistantState.Starting, SpeechEngineFallbackNotice);
        Notify(SpeechEngineFallbackNotice);
        RaiseSpeechEngineFallback(new SpeechEngineFallbackInfo(
            SpeechEnginePolicy.HexValue, SpeechEngineFallbackInfo.NoLiveTextReason, SpeechEngineMode.Local, persisted));

        try
        {
            token.ThrowIfCancellationRequested();
            await PrepareLocalSpeechAsync(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            await RunLocalHandsFreeAsync(options, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A stop during the fallback handoff ends cleanly, with no Error state or notification.
        }
        catch (Exception ex)
        {
            AppLog.Error("SPEECH_ENGINE_FALLBACK_FAILED: " + ex.GetType().Name + ": " + ex.Message);
            var message = ex is AssistantStartException start
                ? start.Message
                : "Hands-free switched to the built-in speech engine, but it could not start. " + Shorten(ex.Message, 200) + " Start the assistant again from the Settings page.";
            SetState(AssistantState.Error, message);
            Notify(message);
        }
    }

    private void RaiseSpeechEngineFallback(SpeechEngineFallbackInfo info)
    {
        var handlers = SpeechEngineFallback;
        if (handlers is null) return;
        foreach (Action<SpeechEngineFallbackInfo> handler in handlers.GetInvocationList())
        {
            try { handler(info); }
            catch (Exception ex) { AppLog.Warn("SPEECH_ENGINE_FALLBACK_HANDLER_FAILED: " + ex.Message); }
        }
    }

    /// <summary>
    /// Bundled local hands-free loop: the same HandsFreeRunner/HandsFreePolicy as the legacy path, driven by
    /// <see cref="LocalDictationClient"/> (bundled Whisper + own microphone capture). There is no Hex local API,
    /// no Hex HUD and no Hex dictation-shortcut handoff to watch. Unlike the legacy path, the configured
    /// push-to-talk chord keeps working while local hands-free is listening: a chord press in the wake-idle
    /// (Listening) state cancels the hands-free session so the microphone is released, runs the normal local
    /// push-to-talk flow (record, release, transcribe, execute) and then restarts hands-free listening.
    /// A chord pressed while a wake capture or command is in flight is not acted on until the state is
    /// Listening again, so two microphone captures never overlap.
    /// </summary>
    private async Task RunLocalHandsFreeAsync(HandsFreeOptions options, CancellationToken token)
    {
        var speechOptions = LocalSpeechOptions.FromEnvironment();
        ResolveLocalPttMicrophone();
        AppLog.Info("LOCAL_HANDSFREE_PTT_READY: hold " + _pushToTalkChord.Display + " to speak.");
        // One local client for the whole run, so a push-to-talk pause resumes with the next (scripted) session
        // instead of starting the script over. The runner disposes the client it is handed, so each hands-free
        // cycle gets a thin non-disposing view of this shared client.
        var client = new LocalDictationClient(speechOptions, _localRuntime);
        var sharedClient = new NonDisposingDictationClient(client);
        var chord = _pushToTalkChord;
        var trigger = new LocalHandsFreePttTrigger(
            speechOptions.ScriptedPushToTalkText is not null
                && string.Equals(Environment.GetEnvironmentVariable(LocalPttAutoVariable), "1", StringComparison.Ordinal));
        try
        {
            while (!token.IsCancellationRequested)
            {
                using var cycleCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                var cycleToken = cycleCts.Token;
                var runner = new HandsFreeRunner(
                    options,
                    sharedClient,
                    SetState,
                    (command, cancellationToken) => ExecuteTranscriptAsync(command, cancellationToken, handsFree: true),
                    Notify,
                    ReportInputLevel,
                    diagnostic => WakeDiagnostic?.Invoke(diagnostic),
                    legacyHex: false);
                var runnerTask = Task.Run(() => runner.RunAsync(cycleToken), CancellationToken.None);
                var pttRequested = false;
                try
                {
                    // Watch the chord while hands-free listens. Only the wake-idle state may start push-to-talk:
                    // a wake capture, transcription or command execution is never interrupted.
                    while (!runnerTask.IsCompleted && !token.IsCancellationRequested)
                    {
                        if (trigger.ShouldTrigger(Environment.TickCount64, State, _recording, chord.IsHeld(IsVirtualKeyDown)))
                        {
                            pttRequested = true;
                            break;
                        }
                        await Task.Delay(PollInterval, token).ConfigureAwait(false);
                    }

                    if (pttRequested)
                    {
                        // Pause hands-free: awaiting the cancelled runner releases the microphone (and any
                        // in-flight partial) before the push-to-talk capture opens, so only one capture is live.
                        AppLog.Info("HANDSFREE_PTT_PAUSED");
                        cycleCts.Cancel();
                        try { await runnerTask.ConfigureAwait(false); }
                        catch (OperationCanceledException) { }
                        if (token.IsCancellationRequested) break;

                        await RunLocalPushToTalkGestureAsync(chord, trigger, token).ConfigureAwait(false);
                        // Loop: a fresh runner restarts hands-free listening automatically.
                        continue;
                    }

                    await runnerTask.ConfigureAwait(false);
                    break;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
                finally
                {
                    cycleCts.Cancel();
                    try { await runnerTask.ConfigureAwait(false); }
                    catch (Exception) { }
                }
            }
        }
        finally
        {
            try { client.Dispose(); } catch (Exception) { }
        }
    }

    /// <summary>
    /// One push-to-talk gesture while local hands-free is paused: start the normal local recording, wait for
    /// the chord release (or the scripted hold), then stop/transcribe/execute through the same helpers the
    /// standalone push-to-talk loop uses - so tones, state, levels, DICTATION_START and HEARD are unchanged.
    /// </summary>
    private async Task RunLocalPushToTalkGestureAsync(HotkeyChord chord, LocalHandsFreePttTrigger trigger, CancellationToken token)
    {
        await TryStartLocalRecordingAsync(token).ConfigureAwait(false);
        if (!_recording)
        {
            // The start failure was already reported. Wait out a real held chord so the hands-free loop does
            // not treat the same hold as a fresh press.
            if (!trigger.Scripted)
            {
                while (chord.IsHeld(IsVirtualKeyDown)) await Task.Delay(PollInterval, token).ConfigureAwait(false);
            }
            return;
        }

        if (trigger.Scripted)
            await Task.Delay(trigger.HoldMilliseconds, token).ConfigureAwait(false);
        else
            while (chord.IsHeld(IsVirtualKeyDown)) await Task.Delay(PollInterval, token).ConfigureAwait(false);

        await StopRecordingAndProcessAsync(token).ConfigureAwait(false);
    }

    /// <summary>
    /// Test seam / loop gate: push-to-talk may start from local hands-free only while wake-idle. The
    /// Hands-free runner reports Listening while passive and Recording/Transcribing/Processing while a wake
    /// capture or command is in flight.
    /// </summary>
    internal static bool CanStartHandsFreePushToTalk(AssistantState state, bool recording) =>
        state == AssistantState.Listening && !recording;

    /// <summary>
    /// Push-to-talk chord trigger for local hands-free. A real chord is edge-independent (held while
    /// wake-idle); the scripted seam (scripted PTT text + HEXVOICE_E2E_LOCAL_SPEECH_PTT_AUTO=1) fires once
    /// at/after its press time. It only ever fires while wake-idle.
    /// </summary>
    internal sealed class LocalHandsFreePttTrigger
    {
        private const int ScriptedPressDelayMilliseconds = 400;
        private const int ScriptedHoldMilliseconds = 600;
        private readonly bool _scripted;
        private readonly long _pressAt;
        private bool _fired;

        public LocalHandsFreePttTrigger(bool scripted, long? nowMilliseconds = null)
        {
            _scripted = scripted;
            _pressAt = scripted ? (nowMilliseconds ?? Environment.TickCount64) + ScriptedPressDelayMilliseconds : long.MaxValue;
        }

        public bool Scripted => _scripted;

        public int HoldMilliseconds => ScriptedHoldMilliseconds;

        public bool ShouldTrigger(long now, AssistantState state, bool recording, bool chordHeld)
        {
            if (!CanStartHandsFreePushToTalk(state, recording)) return false;
            if (_scripted)
            {
                if (_fired || now < _pressAt) return false;
                _fired = true;
                return true;
            }

            return chordHeld;
        }
    }

    /// <summary>
    /// Non-owning <see cref="IHexDictationClient"/> view so a per-cycle HandsFreeRunner (which disposes its
    /// client when its run ends) does not dispose the <see cref="LocalDictationClient"/> shared across a
    /// hands-free / push-to-talk pause cycle.
    /// </summary>
    private sealed class NonDisposingDictationClient : IHexDictationClient
    {
        private readonly IHexDictationClient _inner;

        public NonDisposingDictationClient(IHexDictationClient inner) => _inner = inner;

        public Task<HexApiCapabilities> GetCapabilitiesAsync(CancellationToken ct) => _inner.GetCapabilitiesAsync(ct);

        public Task<IHexDictationSession> StartDictationAsync(string source, CancellationToken ct) =>
            _inner.StartDictationAsync(source, ct);
    }

    private async Task PreparePushToTalkShortcutsAsync(CancellationToken token)
    {
        var hex = _hex ?? throw new AssistantStartException("Hex CLI was not found.");
        try
        {
            var microphone = await HexMicrophone.ReadAsync(token).ConfigureAwait(false);
            _pttMicrophoneDevice = microphone.ConfiguredDevice;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Level visualization falls back to the system default input (or synthetic motion) if Hex cannot report its mic.
            AppLog.Warn("PTT_MIC_READ_FAILED: " + ex.Message);
            _pttMicrophoneDevice = null;
        }
        var guard = new HexShortcutGuard(hex, _pushToTalkChord);
        try
        {
            await guard.ApplyAsync(token).ConfigureAwait(false);
        }
        catch (HexShortcutConflictException ex)
        {
            throw new AssistantStartException(ex.Message, ex);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Best effort: if Hex will not report its shortcut settings, keep the existing push-to-talk path.
            AppLog.Warn("HEX_SHORTCUT_CHECK_FAILED: " + ex.Message);
            return;
        }
        _shortcutGuard = guard;
        if (guard.Conflicts.Count > 0)
        {
            var detail = string.Join("; ", guard.Conflicts.Select(conflict => conflict.Label + " (" + conflict.Binding + ") -> " + (conflict.Replacement ?? "off")));
            AppLog.Info("HEX_SHORTCUTS_ADJUSTED: " + detail);
            Notify("Hex's shortcut overlapped " + _pushToTalkChord.Display + ", so it was adjusted while the assistant runs; it will be restored when you stop.");
        }
    }

    private void StartPushToTalkLevelMonitor()
    {
        StopPushToTalkLevelMonitor();
        if (!SettingsStore.Load().CompactVolumeBubble) return;
        try
        {
            var monitor = new MicrophoneLevelMonitor(_pttMicrophoneDevice, level =>
            {
                if (_recording) ReportInputLevel(level);
            });
            monitor.Start();
            _levelMonitor = monitor;
            AppLog.Info("PTT_LEVELS_LIVE" + (monitor.IsFake ? " (fake)" : string.Empty));
        }
        catch (Exception ex)
        {
            // The wave falls back to gentle synthetic motion; recording itself is unaffected.
            AppLog.Warn("PTT_LEVELS_UNAVAILABLE: " + ex.Message);
        }
    }

    private void StopPushToTalkLevelMonitor()
    {
        var monitor = _levelMonitor;
        _levelMonitor = null;
        if (monitor is null) return;
        try { monitor.Dispose(); }
        catch (Exception ex) { AppLog.Warn("PTT_LEVEL_MONITOR_STOP_FAILED: " + ex.Message); }
    }

    private async Task RestoreShortcutsAsync()
    {
        var guard = _shortcutGuard;
        _shortcutGuard = null;
        if (guard is null) return;
        try
        {
            await guard.RestoreAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            AppLog.Error("HEX_HOTKEY_RESTORE_FAILED: " + ex.Message);
        }
    }

    /// <summary>
    /// Creates the bundled local speech runtime (shared by push-to-talk and hands-free) and preflights the selected
    /// mode by verifying the embedded Whisper model resource(s) in memory and extracting the four embedded win-x64
    /// Whisper native libraries (~2.1 MiB). No model copy is written to speech-models. Scripted test seams skip
    /// all model/native preparation entirely.
    /// </summary>
    private async Task PrepareLocalSpeechAsync(CancellationToken token)
    {
        var options = LocalSpeechOptions.FromEnvironment();
        var handsFree = HandsFreeSettings.IsOpenMic(SettingsStore.Load());
        var scripted = handsFree ? options.ScriptedHandsFreeScript is not null : options.ScriptedPushToTalkText is not null;
        if (!scripted)
        {
            try
            {
                await SpeechModels.VerifyEmbeddedAsync(SpeechModelKind.BaseEnglish, token).ConfigureAwait(false);
                if (handsFree) await SpeechModels.VerifyEmbeddedAsync(SpeechModelKind.TinyEnglish, token).ConfigureAwait(false);
                await Task.Run(() => SpeechNativeLibraries.EnsureExtracted(), token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is not AssistantStartException)
            {
                AppLog.Error("SPEECH_MODEL_PREPARE_FAILED: " + ex.GetType().Name + ": " + ex.Message);
                throw new AssistantStartException(
                    "The bundled speech model could not be prepared. " + Shorten(ex.Message, 200) + " Reinstall or update Hex Voice Assistant and try again.", ex);
            }
        }
        if (_localRuntime is null) _localRuntime = new LocalSpeechRuntime(options);
        if (_localSpeech is null) _localSpeech = new LocalSpeechEngine(options, _localRuntime);
        AppLog.Info("SPEECH_ENGINE_STARTING: " + SpeechEnginePolicy.Describe(SpeechEngineMode.Local) +
            "; scriptedPtt=" + (options.ScriptedPushToTalkText is not null ? "true" : "false") +
            "; scriptedHandsFree=" + (options.ScriptedHandsFreeScript is not null ? "true" : "false"));
    }

    /// <summary>
    /// Resolves the friendly microphone name used by the level bubble (windows Multimedia names, not endpoint
    /// ids). Used by local push-to-talk and, now that the chord works there too, local hands-free.
    /// </summary>
    private void ResolveLocalPttMicrophone()
    {
        try
        {
            var devices = SpeechMicrophones.List();
            var selected = SpeechMicrophones.Find(SpeechMicrophones.LoadSelectedDeviceId(), devices);
            _pttMicrophoneDevice = selected?.Name;
        }
        catch (Exception ex)
        {
            AppLog.Warn("PTT_MIC_READ_FAILED: " + ex.Message);
            _pttMicrophoneDevice = null;
        }
    }

    /// <summary>Local push-to-talk has no Hex shortcut guard; only the level-bubble microphone is resolved here.</summary>
    private void PrepareLocalPushToTalk()
    {
        ResolveLocalPttMicrophone();
        AppLog.Info("LOCAL_SPEECH_PTT_READY: microphone=" + (string.IsNullOrEmpty(_pttMicrophoneDevice) ? "system-default" : "selected"));
    }

    private void DisposeLocalSpeech()
    {
        var ptt = _pttSession;
        _pttSession = null;
        if (ptt is not null)
        {
            try { ptt.CancelAsync().GetAwaiter().GetResult(); } catch (Exception) { }
            try { ptt.DisposeAsync().AsTask().GetAwaiter().GetResult(); } catch (Exception) { }
        }
        var speech = _localSpeech;
        _localSpeech = null;
        try { speech?.Dispose(); } catch (Exception) { }
        var runtime = _localRuntime;
        _localRuntime = null;
        try { runtime?.Dispose(); } catch (Exception) { }
    }

    private async Task EnsureHexReadyAsync(CancellationToken token)
    {
        var hex = _hex ?? throw new AssistantStartException("Hex CLI was not found.");
        var status = await hex.RunAsync(new[] { "status" }, StatusTimeout, token).ConfigureAwait(false);
        if (status.TimedOut) throw new AssistantStartException("Hex did not respond to 'hex status' within 15 seconds.");

        if (status.ExitCode == 3)
        {
            SetState(AssistantState.Starting, "Starting Hex...");
            var start = await hex.RunAsync(new[] { "start" }, StartHexTimeout, token).ConfigureAwait(false);
            if (start.TimedOut) throw new AssistantStartException("Hex did not start within 30 seconds.");
            if (start.ExitCode != 0)
                throw new AssistantStartException("Hex could not be started: " + Shorten(DescribeHexResult(start), 300));

            status = await hex.RunAsync(new[] { "status" }, StatusTimeout, token).ConfigureAwait(false);
            if (status.TimedOut) throw new AssistantStartException("Hex started but did not respond to 'hex status'.");
        }

        if (status.ExitCode != 0)
            throw new AssistantStartException("Hex is not ready: " + Shorten(DescribeHexResult(status), 300));

        AppLog.Info("Hex status OK.");
    }

    private async Task PollLoopAsync(CancellationToken token)
    {
        var wasChordHeld = false;
        var chord = _pushToTalkChord;
        var scriptedPtt = _engineMode == SpeechEngineMode.Local
            && _localSpeech?.Options.ScriptedPushToTalkText is not null
            && string.Equals(Environment.GetEnvironmentVariable(LocalPttAutoVariable), "1", StringComparison.Ordinal);
        var scriptedPressAt = scriptedPtt ? Environment.TickCount64 + 400 : long.MaxValue;
        var scriptedReleaseAt = long.MaxValue;
        try
        {
            while (!token.IsCancellationRequested)
            {
                bool chordHeld;
                if (scriptedPtt)
                {
                    var now = Environment.TickCount64;
                    if (scriptedReleaseAt == long.MaxValue && now >= scriptedPressAt) scriptedReleaseAt = now + 600;
                    chordHeld = scriptedReleaseAt != long.MaxValue && now < scriptedReleaseAt;
                }
                else
                {
                    chordHeld = chord.IsHeld(IsVirtualKeyDown);
                }
                if (chordHeld && !wasChordHeld && !_recording)
                {
                    await TryStartRecordingAsync(token).ConfigureAwait(false);
                }
                else if (!chordHeld && _recording)
                {
                    await StopRecordingAndProcessAsync(token).ConfigureAwait(false);
                }

                wasChordHeld = chordHeld;
                await Task.Delay(PollInterval, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _recording = false;
            AppLog.Error("LISTENER_STOPPED: " + ex);
            await CancelDictationAsync().ConfigureAwait(false);
            SetState(AssistantState.Error, "The voice listener stopped unexpectedly. Check the activity log.");
        }
    }

    private static bool IsVirtualKeyDown(int virtualKey) => (NativeMethods.GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    private async Task TryStartRecordingAsync(CancellationToken token)
    {
        if (_engineMode == SpeechEngineMode.Local)
        {
            await TryStartLocalRecordingAsync(token).ConfigureAwait(false);
            return;
        }
        try
        {
            var hex = _hex ?? throw new InvalidOperationException("Hex CLI is not available.");
            var result = await hex.RunAsync(new[] { "dictation", "start" }, DictationStartTimeout, token).ConfigureAwait(false);
            if (token.IsCancellationRequested) return;

            if (!result.TimedOut && result.ExitCode == 0)
            {
                _recording = true;
                StartPushToTalkLevelMonitor();
                SetState(AssistantState.Recording, "Recording - release " + _pushToTalkChord.ReleaseSubject + " to transcribe.");
                AppLog.Info("DICTATION_START");
                PlayTone();
            }
            else
            {
                var detail = result.TimedOut ? "Hex did not respond." : DescribeHexResult(result);
                AppLog.Error("DICTATION_START_FAILED: " + detail);
                SetState(AssistantState.Listening, "Hex could not start recording. " + Shorten(detail, 160));
                Notify("Hex couldn't start recording. " + Shorten(detail, 140));
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            AppLog.Error("DICTATION_START_FAILED: " + ex.Message);
            SetState(AssistantState.Listening, "Hex could not start recording.");
            Notify("Hex couldn't start recording. " + Shorten(ex.Message, 140));
        }
    }

    /// <summary>Starts a bundled local push-to-talk recording (microphone opened by the local speech engine).</summary>
    private async Task TryStartLocalRecordingAsync(CancellationToken token)
    {
        LocalPushToTalkSession? session = null;
        try
        {
            var speech = _localSpeech ?? throw new InvalidOperationException("The local speech engine is not ready. Start the assistant again.");
            session = speech.StartPushToTalk();
            if (token.IsCancellationRequested)
            {
                await session.CancelAsync().ConfigureAwait(false);
                await session.DisposeAsync().ConfigureAwait(false);
                return;
            }
            _pttSession = session;
            _recording = true;
            StartPushToTalkLevelMonitor();
            SetState(AssistantState.Recording, "Recording - release " + _pushToTalkChord.ReleaseSubject + " to transcribe.");
            AppLog.Info("DICTATION_START");
            PlayTone();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (session is not null) { try { await session.DisposeAsync().ConfigureAwait(false); } catch (Exception) { } }
            throw;
        }
        catch (Exception ex)
        {
            if (session is not null) { try { await session.DisposeAsync().ConfigureAwait(false); } catch (Exception) { } }
            AppLog.Error("DICTATION_START_FAILED: " + ex.Message);
            SetState(AssistantState.Listening, "Could not start recording. " + Shorten(ex.Message, 160));
            Notify("Couldn't start recording. " + Shorten(ex.Message, 140));
        }
    }

    private async Task StopRecordingAndProcessAsync(CancellationToken token)
    {
        _recording = false;
        StopPushToTalkLevelMonitor();
        // 0.44: pair the push-to-talk start cue with a stop cue (the saved Sounds setting decides the style).
        PlayTone();
        SetState(AssistantState.Transcribing, "Transcribing...");
        if (_engineMode == SpeechEngineMode.Local)
        {
            await StopLocalRecordingAndProcessAsync(token).ConfigureAwait(false);
            return;
        }

        HexRunResult result;
        try
        {
            var hex = _hex ?? throw new InvalidOperationException("Hex CLI is not available.");
            result = await hex.RunAsync(new[] { "dictation", "stop", "--print" }, DictationStopTimeout, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            AppLog.Error("TRANSCRIPTION_FAILED: " + ex.Message);
            SetState(AssistantState.Listening, "Hex transcription failed.");
            Notify("Hex couldn't transcribe that. " + Shorten(ex.Message, 140));
            return;
        }

        if (token.IsCancellationRequested) return;
        if (result.TimedOut)
        {
            AppLog.Error("TRANSCRIPTION_FAILED: timed out");
            SetState(AssistantState.Listening, "Transcription timed out.");
            Notify("Transcription timed out.");
            return;
        }
        if (result.ExitCode == 4)
        {
            AppLog.Info("NO_SPEECH");
            SetState(AssistantState.Listening, "No speech detected - hold " + _pushToTalkChord.Display + " and speak a little longer.");
            return;
        }
        if (result.ExitCode != 0)
        {
            var detail = DescribeHexResult(result);
            AppLog.Error($"TRANSCRIPTION_FAILED: exit {result.ExitCode}; {detail}");
            SetState(AssistantState.Listening, "Hex transcription failed. " + Shorten(detail, 160));
            Notify("Hex couldn't transcribe that. " + Shorten(detail, 140));
            return;
        }

        var transcript = result.StandardOutput.Trim();
        if (transcript.Length == 0)
        {
            AppLog.Warn("TRANSCRIPTION_EMPTY: " + result.CombinedOutput);
            SetState(AssistantState.Listening, "Hex returned no transcript.");
            return;
        }

        await RunPushToTalkTranscriptAsync(transcript, token).ConfigureAwait(false);
    }

    /// <summary>Stops the local push-to-talk session, transcribes with the bundled model and runs the command.</summary>
    private async Task StopLocalRecordingAndProcessAsync(CancellationToken token)
    {
        var session = _pttSession;
        _pttSession = null;
        if (session is null)
        {
            AppLog.Warn("TRANSCRIPTION_FAILED: no active push-to-talk session");
            SetState(AssistantState.Listening, "No recording is in progress. Hold " + _pushToTalkChord.Display + " and speak.");
            return;
        }

        string? transcript;
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeoutCts.CancelAfter(DictationStopTimeout);
            transcript = await session.StopAndTranscribeAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            AppLog.Error("TRANSCRIPTION_FAILED: timed out");
            SetState(AssistantState.Listening, "Transcription timed out.");
            Notify("Transcription timed out.");
            return;
        }
        catch (Exception ex)
        {
            AppLog.Error("TRANSCRIPTION_FAILED: " + ex.Message);
            SetState(AssistantState.Listening, "Local transcription failed. " + Shorten(ex.Message, 160));
            Notify("Couldn't transcribe that. " + Shorten(ex.Message, 140));
            return;
        }
        finally
        {
            try { await session.DisposeAsync().ConfigureAwait(false); } catch (Exception) { }
        }

        if (token.IsCancellationRequested) return;
        if (string.IsNullOrWhiteSpace(transcript))
        {
            AppLog.Info("NO_SPEECH");
            SetState(AssistantState.Listening, "No speech detected - hold " + _pushToTalkChord.Display + " and speak a little longer.");
            return;
        }

        await RunPushToTalkTranscriptAsync(transcript, token).ConfigureAwait(false);
    }

    /// <summary>Shared push-to-talk tail: logs HEARD (privacy-safe for snippets/notes), executes the transcript and returns to listening.</summary>
    internal async Task RunPushToTalkTranscriptAsync(string transcript, CancellationToken token)
    {
        AppLog.Info("HEARD: " + RedactTranscriptForLog(transcript));
        SetState(AssistantState.Processing, "Command: " + Shorten(transcript, 160));
        try
        {
            await ExecuteTranscriptAsync(transcript, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            AppLog.Error("COMMAND_FAILED: " + ex);
            Notify("Something went wrong while running that command: " + Shorten(ex.Message, 140));
        }

        if (!token.IsCancellationRequested)
            SetState(AssistantState.Listening, "Listening - hold " + _pushToTalkChord.Display + " to speak.");
    }

    /// <summary>
    /// 0.53 privacy: push-to-talk HEARD logs must never carry note content, snippet text or note-search words. The
    /// snippet/note parser returns privacy-safe history wording for those kinds; every other transcript stays as-is.
    /// </summary>
    internal static string RedactTranscriptForLog(string transcript)
    {
        var command = SnippetNoteCommandParser.Parse(transcript);
        if (command.Kind == SnippetNoteCommandKind.None) return transcript;
        return string.IsNullOrWhiteSpace(command.HistoryTranscript) ? "snippet/note command (content hidden)" : command.HistoryTranscript;
    }

    /// <summary>
    /// 0.46: runs one scheduled Pro routine through the existing routine/step pipeline (same step executor and history
    /// as a voice-triggered routine, with the history mode "Scheduled"). Called by <see cref="RoutineScheduler"/> while
    /// the app is open, independent of whether the assistant is listening. Returns false (metadata log only) when Pro
    /// is not unlocked; otherwise true once the run has been attempted.
    /// </summary>
    public async Task<bool> RunScheduledRoutineAsync(VoiceRoutine routine, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(routine);
        if (!ProEntitlement.IsPro)
        {
            AppLog.Info("ROUTINE_BLOCKED pro=false scheduled=true");
            return false;
        }

        // The assistant may not be listening (StartAsync never ran), so the command catalog has not been loaded yet.
        // Scheduled routines must still run through the normal step pipeline, so load it here. A damaged commands file is
        // reported like any other routine failure instead of silently doing nothing.
        try
        {
            ReloadConfigIfChanged();
            if (_catalog is null)
            {
                _catalogIsPro = ProEntitlement.IsPro;
                _catalog = ConfigStore.LoadCatalog(_catalogIsPro);
                _configTracker = new ConfigFileChangeTracker(AppPaths.ConfigPath);
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            AppLog.Error("ROUTINE_CONFIG_FAILED: " + ex.Message);
            Notify("A scheduled routine couldn't run because your saved commands could not be loaded.");
            return false;
        }

        void Record(string result, bool success, string? detail = null)
        {
            var handlers = CommandRecorded;
            if (handlers is null) return;
            var entry = new VoiceCommandHistoryEntry(DateTimeOffset.Now, "Scheduled", routine.Name, result, success, detail);
            foreach (Action<VoiceCommandHistoryEntry> handler in handlers.GetInvocationList())
            {
                try { handler(entry); }
                catch (Exception ex) { AppLog.Warn("HISTORY_HANDLER_FAILED: " + ex.Message); }
            }
        }

        await ExecuteRoutineAsync(routine, token, handsFree: false, Record, historyMode: "Scheduled").ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// Test-only: runs one transcript through the normal command pipeline without starting speech capture or
    /// checking Pro. Used by the snippets/notes unit tests to verify the free voice-command wiring; not called by
    /// the app. Loads the catalog the same way <see cref="RunScheduledRoutineAsync"/> does.
    /// </summary>
    internal async Task RunTranscriptForTestAsync(string transcript)
    {
        ReloadConfigIfChanged();
        if (_catalog is null)
        {
            _catalogIsPro = ProEntitlement.IsPro;
            _catalog = ConfigStore.LoadCatalog(_catalogIsPro);
            _configTracker = new ConfigFileChangeTracker(AppPaths.ConfigPath);
        }
        await ExecuteTranscriptAsync(transcript, CancellationToken.None, allowRoutines: false).ConfigureAwait(false);
    }

    /// <summary>Runs the steps of a Pro Voice Routine in order through the normal command pipeline.</summary>
    private async Task ExecuteRoutineAsync(VoiceRoutine routine, CancellationToken token, bool handsFree, Action<string, bool, string?> record, string? historyMode = null)
    {
        var total = routine.Steps.Count;
        var completed = 0;
        AppLog.Info("ROUTINE_STARTED name=" + routine.Name + " steps=" + total);
        for (var index = 0; index < total; index++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                await ExecuteTranscriptAsync(routine.Steps[index], token, handsFree, allowRoutines: false, historyModeOverride: historyMode).ConfigureAwait(false);
                completed++;
                AppLog.Info("ROUTINE_STEP index=" + (index + 1) + " ok=true");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                AppLog.Warn("ROUTINE_STEP_FAILED index=" + (index + 1) + ": " + ex.Message);
            }
            if (index < total - 1) await Task.Delay(350, token).ConfigureAwait(false);
        }
        AppLog.Info("ROUTINE_FINISHED name=" + routine.Name + " completed=" + completed + "/" + total);
        Notify("Routine complete: " + routine.Name);
        record("Routine: " + routine.Name + " (" + completed + "/" + total + " steps)", completed == total, null);
    }

    private async Task ExecuteTranscriptAsync(string transcript, CancellationToken token, bool handsFree = false, bool allowRoutines = true, string? historyModeOverride = null)
    {
        ReloadConfigIfChanged();
        if (_catalog is null) return;
        var action = VoiceCommandParser.Parse(transcript, _catalog);
        var historyMode = historyModeOverride ?? (handsFree ? "Hands-free" : "Push-to-talk");

        void RecordEntry(string heardTranscript, string result, bool success, string? detail = null)
        {
            var handlers = CommandRecorded;
            if (handlers is null) return;
            var entry = new VoiceCommandHistoryEntry(DateTimeOffset.Now, historyMode, heardTranscript, result, success, detail);
            foreach (Action<VoiceCommandHistoryEntry> handler in handlers.GetInvocationList())
            {
                try { handler(entry); }
                catch (Exception ex) { AppLog.Warn("HISTORY_HANDLER_FAILED: " + ex.Message); }
            }
        }

        void Record(string result, bool success, string? detail = null) => RecordEntry(transcript, result, success, detail);

        // 0.43: one shared gate for every Pro-only voice feature. Metadata-only log, one notification, one history
        // entry; the caller returns before any confirmation dialog or side effect. The transcript is never logged.
        void BlockPro(string featureLabel, string logDetail)
        {
            AppLog.Info("PRO_GATE " + logDetail + " pro=false");
            Notify(ProFeaturePolicy.GateMessage(featureLabel));
            Record(ProFeaturePolicy.GateResult(featureLabel), false, ProFeaturePolicy.ProPageHint);
        }

        // 0.39 Pro Voice Routines: a top-level phrase that exactly matches a saved routine runs each stored
        // command phrase through the normal voice-command pipeline. Steps cannot start another routine.
        if (allowRoutines)
        {
            VoiceRoutine? matchedRoutine = null;
            try
            {
                if (RoutineMatcher.TryMatch(RoutineStore.Load(), transcript, out matchedRoutine) && matchedRoutine is not null)
                {
                    if (!ProEntitlement.IsPro)
                    {
                        AppLog.Info("ROUTINE_BLOCKED pro=false");
                        Notify("Voice Routines is a Pro feature. Open the Pro page to unlock it.");
                        Record("Routine blocked (Pro required)", false);
                        return;
                    }
                    await ExecuteRoutineAsync(matchedRoutine, token, handsFree, Record).ConfigureAwait(false);
                    return;
                }
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                AppLog.Warn("ROUTINE_LOAD_FAILED: " + ex.Message);
            }
        }

        // 0.44 App actions (beta), formerly "Smart local actions": opt-in (default off) AND Pro. A deterministic on-device intent parser
        // recognises only explicit allowlisted app-setting instructions ("in OP Auto Clicker change the millisecond
        // from 200 to 300"). Anything else stays NotSmart and continues down the normal path, so "open notepad" and
        // every other existing command behave exactly as before while the toggle is off. When the persisted toggle
        // is still on but Pro is not unlocked (for example a lapsed Pro), a smart-looking instruction is blocked here
        // with a Pro upsell before any refusal or confirmation; the persisted SmartActionsEnabled value is untouched.
        // Runs after routines (routine steps reach it too) and before the timer/system/catalog fallbacks. Logs carry
        // metadata only (app/setting ids + canonical values); the raw transcript is never written by this block.
        var smartSettings = SettingsStore.Load();
        if (SmartActionPolicy.IsEnabled(smartSettings))
        {
            var smart = SmartActionParser.Parse(transcript);
            if (SmartActionPolicy.ShouldHandle(smartSettings, smart))
            {
                if (!ProEntitlement.IsPro)
                {
                    BlockPro(ProFeaturePolicy.SmartActionsFeatureLabel, "kind=SmartAction feature=smart_local_actions");
                    return;
                }

                if (smart.Status is SmartParseStatus.UnknownSetting or SmartParseStatus.UnsupportedValue)
                {
                    var refusalReason = smart.Status == SmartParseStatus.UnknownSetting ? "unknown-setting" : "unsupported-value";
                    AppLog.Info("SMART_ACTION_FAILED app=" + (smart.AppId ?? "unknown") + " reason=" + refusalReason);
                    var refusal = smart.Message ?? "App actions can't do that.";
                    Notify(refusal);
                    Record(refusal, false, refusalReason);
                    return;
                }

                AppLog.Info("SMART_ACTION_PARSED app=" + smart.AppId + " setting=" + smart.SettingId);
                var smartHandler = SmartActionRequested;
                if (smartHandler is null)
                {
                    const string unavailable = "App actions aren't available right now.";
                    AppLog.Warn("SMART_ACTION_FAILED app=" + smart.AppId + " setting=" + smart.SettingId + " reason=unavailable");
                    Notify(unavailable);
                    Record(unavailable, false, "App action handler unavailable.");
                    return;
                }

                SmartActionOutcome? outcome;
                try
                {
                    outcome = await smartHandler(new SmartActionRequest(smart), token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    AppLog.Warn("SMART_ACTION_FAILED app=" + smart.AppId + " setting=" + smart.SettingId + " reason=handler-error " + ex.GetType().Name);
                    const string failed = "App actions couldn't finish that change.";
                    Notify(failed);
                    Record(failed, false, ex.Message);
                    return;
                }

                if (outcome is null)
                {
                    AppLog.Warn("SMART_ACTION_FAILED app=" + smart.AppId + " setting=" + smart.SettingId + " reason=no-outcome");
                    const string failed = "App actions couldn't finish that change.";
                    Notify(failed);
                    Record(failed, false, "No outcome was returned.");
                    return;
                }

                if (outcome.Cancelled)
                {
                    Notify(outcome.Message.Length > 0 ? outcome.Message : "Okay, cancelled.");
                    Record("App action cancelled", true);
                    return;
                }

                if (outcome.Success)
                {
                    Notify(outcome.Message);
                    Record(outcome.Message, true);
                    return;
                }

                Notify(outcome.Message);
                Record(outcome.Message, false, outcome.FailureReason);
                return;
            }
        }

        bool RunAction(string logName, string resultText, string? successMessage, Action actionToRun)
        {
            try
            {
                actionToRun();
                AppLog.Info(logName);
                if (!string.IsNullOrEmpty(successMessage)) Notify(successMessage);
                Record(resultText, true);
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Error(logName + "_FAILED: " + ex.Message);
                Notify("That action failed: " + Shorten(ex.Message, 140));
                Record(resultText + " failed", false, ex.Message);
                return false;
            }
        }

        // Built-in system/media/power controls are deterministic OS controls (no LLM, no network). They run before
        // the catalog and Start Menu fallbacks so the new phrases win over Unmatched; bare "stop"/"cancel",
        // "close X" and "lock" are intentionally not matched here and keep their existing paths.
        // Built-in one-shot voice timers: deterministic and session-only. They run before the system/catalog
        // fallbacks so "timer status", "cancel the timer" and "set a timer ..." never look like app commands;
        // ordinary commands and the system phrases above are unaffected.
        if (TimerCommandParser.TryParse(transcript, out var timerCommand) && timerCommand is not null)
        {
            HandleTimerCommand(timerCommand, Record);
            return;
        }

        // 0.47 Spotify text search: "on Spotify play <q>", "play <q> on Spotify", "Spotify play <q>",
        // "search Spotify for <q>", etc. Runs before the system-command parser so "play <q> on Spotify" is not
        // treated as play-media-for-an-app called "<q> on spotify". "play Spotify" (no query / no "on") is NOT matched
        // here and keeps the existing app-focus media behaviour below. Search only: the Spotify URI opens the results,
        // it cannot auto-play one; the query is never logged (metadata-only SPOTIFY_SEARCH log; history is in memory).
        // An empty or generic query ("on Spotify play", "play music on Spotify") behaves like ordinary media play.
        if (SpotifySearchCommandParser.TryParse(transcript, out var spotifyCommand) && spotifyCommand is not null)
        {
            if (spotifyCommand.IsPlainMediaPlay)
            {
                await ExecuteSystemCommandAsync(new SystemCommand(SystemCommandKind.MediaPlayPause), token, Record).ConfigureAwait(false);
                return;
            }
            var spotifySearch = new SpotifySearchService(Notify, Record);
            spotifySearch.Execute(spotifyCommand);
            return;
        }

        if (SystemCommandParser.TryParse(transcript, out var systemCommand) && systemCommand is not null)
        {
            // 0.43 Pro-gated built-ins: screenshots, window control and brightness are Pro features. The gate runs
            // after parsing and BEFORE execution/confirmation, so a free user gets one clear upsell and no dialog,
            // no side effect and no executor log. Media/volume/power/lock/apps/readouts/timers stay free.
            if (ProFeaturePolicy.TryGetProOnlyFeature(systemCommand.Kind, out var proFeatureLabel) && !ProEntitlement.IsPro)
            {
                BlockPro(proFeatureLabel, "kind=SystemCommand kind=" + systemCommand.Kind);
                return;
            }
            await ExecuteSystemCommandAsync(systemCommand, token, Record).ConfigureAwait(false);
            return;
        }

        // Built-in System dashboard voice readouts: GPU/GPU usage/VRAM, top CPU & memory, process count, all drives,
        // RAM and motherboard. Deterministic and local; runs after the timer/system/info branches so existing
        // "what CPU do I have?", "CPU usage" and disk-space readouts keep their SystemCommandParser handler, and
        // before calculator/web-search/catalog fallbacks. Activity log carries only kind + ok metadata (never values).
        if (SystemVoiceInfoParser.TryParse(transcript, out var systemVoiceKind))
        {
            var voiceInfo = new SystemVoiceInfoService();
            var voiceInfoResult = await voiceInfo.ReadAsync(systemVoiceKind, token).ConfigureAwait(false);
            AppLog.Info(SystemVoiceInfoService.LogName + " kind=" + SystemVoiceInfoService.LogKey(systemVoiceKind) + " ok=" + (voiceInfoResult.Success ? "true" : "false"));
            Notify(voiceInfoResult.Message);
            Record(voiceInfoResult.Message, voiceInfoResult.Success);
            return;
        }

        // Built-in offline utility commands: calculator readouts and web search. They run after the timer/system/
        // Built-in offline utility commands: calculator readouts and web search. They run after the timer/system/
        // info branches (so "what time is it", "what is my IP" and "what is the date" keep their readouts) and
        // before the catalog/Start Menu fallbacks (so "what is 12 times 8" / "google 7zip" win over Unmatched).
        if (CalculatorCommandParser.TryParse(transcript, out var calculatorCommand) && calculatorCommand is not null)
        {
            var calculation = CalculatorService.Evaluate(calculatorCommand);
            if (!calculation.IsBare || calculatorCommand.AllowBare)
            {
                // Metadata only: never log the expression or its answer.
                AppLog.Info(calculation.Success ? "CALCULATOR ok=true" : "CALCULATOR ok=false");
                Notify(calculation.Message);
                Record(calculation.Message, calculation.Success);
                return;
            }
        }

        if (WebSearchCommandParser.TryParse(transcript, out var webSearchCommand) && webSearchCommand is not null)
        {
            // Logs the provider only (plus dryRun=true); the query is never written to the activity log. With
            // HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN=1 the browser is not opened and history/notify still run.
            var webSearch = new WebSearchService(Notify, Record, dryRun: SystemCommandExecutor.IsDryRunRequested());
            webSearch.Execute(webSearchCommand);
            return;
        }

        // 0.53 local snippets + quick voice notes (free for everyone; never Pro-gated). Runs after the existing
        // system/utility parsers so phrases such as "copy a screenshot" and "use sharex to take a screenshot" keep
        // their existing handling, and before the catalog/Start Menu fallbacks so snippet and note phrases always
        // win over Unmatched. The service reads/writes the clipboard and sends Ctrl+V through injectable seams;
        // the activity log and history see names/counts/outcome only, never snippet text or note content. Read
        // back through the history-safe wording so even the heard transcript cannot echo a note or snippet text.
        var snippetCommand = SnippetNoteCommandParser.Parse(transcript);
        if (snippetCommand.Kind != SnippetNoteCommandKind.None)
        {
            var historyWording = string.IsNullOrEmpty(snippetCommand.HistoryTranscript) ? transcript : snippetCommand.HistoryTranscript;
            var shelf = new SnippetNoteService(Notify, (message, success, detail) => RecordEntry(historyWording, message, success, detail));
            shelf.Execute(snippetCommand);
            return;
        }

        // Fallback for "open <app>" when the app is not in applications.json: launch an installed app by its
        // exact Start Menu shortcut name (filler words such as "browser" ignored). Close requests and arbitrary
        // phrases never reach this path, and there is no fuzzy fallback, so a stray utterance cannot open an
        // unrelated app.
        if (action.Kind == VoiceActionKind.Unmatched)
        {
            // "close <x>" with no configured mapping: resolve the app from running windows/processes.
            var closeTarget = VoiceCommandParser.GetCloseTarget(transcript);
            if (!string.IsNullOrEmpty(closeTarget) &&
                await TryCloseRunningAsync(new[] { closeTarget }, token, Record).ConfigureAwait(false))
                return;

            var fallbackTarget = VoiceCommandParser.GetFallbackOpenTarget(transcript);
            if (!string.IsNullOrEmpty(fallbackTarget))
            {
                // "open <x>" (and switch to / focus / go to <x>) with no configured mapping: focus an already-running
                // match instead of launching a duplicate; ambiguous matches must not act.
                var runningResult = TryFocusRunning(fallbackTarget, null, out var runningName, out var runningDetail);
                if (runningResult == RunningOpenResult.Focused)
                {
                    AppLog.Info("FOCUS_RUNNING " + runningName + " (running) " + runningDetail);
                    Notify("Switched to " + runningName);
                    Record("Switched to " + runningName + " (running)", true, runningDetail);
                    return;
                }
                if (runningResult == RunningOpenResult.FocusFailed)
                {
                    AppLog.Warn("FOCUS_FAILED " + runningName + " (running) " + runningDetail);
                    Notify("I found " + runningName + " running but couldn't switch to it.");
                    Record("Couldn't switch to " + runningName, false, runningDetail);
                    return;
                }
                if (runningResult == RunningOpenResult.Ambiguous)
                {
                    AppLog.Warn("FOCUS_AMBIGUOUS " + fallbackTarget + ": " + runningDetail);
                    Notify("I found more than one running app matching " + fallbackTarget + ". Say the full app name.");
                    Record("Couldn't tell which running app to switch to", false, runningDetail);
                    return;
                }

                var opened = AppLauncher.TryOpenStartMenuApp(fallbackTarget, out var matchedName, out var isStoreApp, out var fallbackError);
                if (opened && !string.IsNullOrEmpty(matchedName))
                {
                    var sourceLabel = isStoreApp ? "Store app" : "Start Menu";
                    AppLog.Info("OPEN " + matchedName + " (" + sourceLabel + ")");
                    Notify("Opening " + matchedName);
                    Record("Opened " + matchedName + " (" + sourceLabel + ")", true);
                    return;
                }
                if (!string.IsNullOrEmpty(matchedName) && !string.IsNullOrEmpty(fallbackError))
                {
                    AppLog.Error("APP_OPEN_FAILED " + matchedName + ": " + fallbackError);
                    Notify("I found " + matchedName + " but couldn't open it: " + Shorten(fallbackError, 100));
                    Record("Couldn't open " + matchedName, false, fallbackError);
                    return;
                }
            }
        }

        switch (action.Kind)
        {
            case VoiceActionKind.Empty:
                AppLog.Info("EMPTY_TRANSCRIPT");
                Notify("I didn't catch a command.");
                Record("No command detected", false, "Hex returned no command text.");
                break;

            case VoiceActionKind.Cancel:
                AppLog.Info("ACTION CANCEL");
                Notify("Okay, cancelled.");
                Record("Cancelled", true);
                break;

            case VoiceActionKind.ShowDesktop:
                RunAction("ACTION SHOW_DESKTOP", "Showed desktop", "Showing desktop", ShellActions.MinimizeAll);
                break;

            case VoiceActionKind.MinimizeAll:
                RunAction("ACTION MINIMIZE_ALL", "Minimised all windows", "Minimised all windows", ShellActions.MinimizeAll);
                break;

            case VoiceActionKind.RestoreAll:
                RunAction("ACTION RESTORE_ALL", "Restored windows", "Restored windows", ShellActions.RestoreAll);
                break;

            case VoiceActionKind.MinimizeActiveWindow:
                RunAction("ACTION MINIMIZE_ACTIVE", "Minimised the active window", "Minimised the active window", () =>
                {
                    var handle = NativeMethods.GetForegroundWindow();
                    if (handle == IntPtr.Zero) throw new InvalidOperationException("There is no active window to minimise.");
                    NativeMethods.ShowWindow(handle, NativeMethods.SwMinimize);
                });
                break;

            case VoiceActionKind.MinimizeApplication:
                MinimizeNamedApplication(action, Record);
                break;

            case VoiceActionKind.LockComputer:
                RunAction("ACTION LOCK", "Locked the computer", null, () =>
                {
                    if (!NativeMethods.LockWorkStation())
                        throw new InvalidOperationException("Windows refused the lock request.");
                });
                break;

            case VoiceActionKind.OpenDownloads:
                RunAction("ACTION OPEN_DOWNLOADS", "Opened Downloads", "Opening Downloads", () =>
                {
                    var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                    if (!Directory.Exists(downloads)) throw new DirectoryNotFoundException("The Downloads folder was not found.");
                    if (!AppLauncher.TryOpenShellTarget(downloads, out var error))
                        throw new InvalidOperationException(error ?? "Could not open Downloads.");
                });
                break;

            case VoiceActionKind.OpenFileExplorer:
                RunAction("ACTION FILE_EXPLORER", "Opened File Explorer", "Opening File Explorer", () =>
                {
                    if (!AppLauncher.TryOpenShellTarget("explorer.exe", out var error))
                        throw new InvalidOperationException(error ?? "Could not open File Explorer.");
                });
                break;

            case VoiceActionKind.OpenTaskManager:
                RunAction("ACTION TASK_MANAGER", "Opened Task Manager", "Opening Task Manager", () =>
                {
                    if (!AppLauncher.TryOpenShellTarget("taskmgr.exe", out var error))
                        throw new InvalidOperationException(error ?? "Could not open Task Manager.");
                });
                break;

            case VoiceActionKind.OpenSettings:
                RunAction("ACTION SETTINGS", "Opened Settings", "Opening Settings", () =>
                {
                    if (!AppLauncher.TryOpenShellTarget("ms-settings:", out var error))
                        throw new InvalidOperationException(error ?? "Could not open Settings.");
                });
                break;

            case VoiceActionKind.OpenApplication:
                if (action.App is not null)
                {
                    // A mapped app that is already running is focused, not launched again (e.g. "open Spotify").
                    var requestedOpen = VoiceCommandParser.GetFallbackOpenTarget(transcript);
                    var runningOpen = TryFocusRunning(requestedOpen, action.App, out var runningName, out var runningDetail);
                    if (runningOpen == RunningOpenResult.Focused)
                    {
                        AppLog.Info("FOCUS_RUNNING " + runningName + " (running) " + runningDetail);
                        Notify("Switched to " + runningName);
                        Record("Switched to " + runningName + " (running)", true, runningDetail);
                        break;
                    }
                    if (runningOpen == RunningOpenResult.FocusFailed)
                    {
                        AppLog.Warn("FOCUS_FAILED " + runningName + " (running) " + runningDetail);
                        Notify("I found " + runningName + " running but couldn't switch to it.");
                        Record("Couldn't switch to " + runningName, false, runningDetail);
                        break;
                    }
                    // None/ambiguous running match for an explicitly mapped app: keep the existing launch path.

                    if (AppLauncher.TryOpen(action.App, out var error))
                    {
                        AppLog.Info("OPEN " + action.App.Name);
                        Notify("Opening " + action.App.Name);
                        Record("Opened " + action.App.Name, true);
                    }
                    else
                    {
                        AppLog.Error($"APP_NOT_FOUND {action.App.Name} target={action.App.Target}: {error}");
                        Notify($"I couldn't find {action.App.Name}. Add it or fix its target on the Commands page.");
                        Record("Couldn't open " + action.App.Name, false, error);
                    }
                }
                break;

            case VoiceActionKind.CloseApplication:
                if (action.App is not null)
                {
                    if (action.App.ProcessNames.Count == 0)
                    {
                        // A mapped app without close-process names: resolve it from running windows/processes first.
                        var closeRequested = VoiceCommandParser.GetCloseTarget(transcript);
                        var names = string.IsNullOrWhiteSpace(closeRequested)
                            ? new[] { action.App.Name }
                            : new[] { closeRequested, action.App.Name };
                        if (await TryCloseRunningAsync(names, token, Record).ConfigureAwait(false)) break;
                    }
                    await CloseApplicationAsync(action.App, token, Record).ConfigureAwait(false);
                }
                break;

            default:
                if (handsFree)
                {
                    AppLog.Warn("UNMATCHED_HANDSFREE");
                    Notify("I could not match that to an approved command.");
                    Record("No matching command", false, "Try a Start Menu app name (for example \"open brave\") or add an alias in Commands.");
                }
                else
                {
                    AppLog.Warn("UNMATCHED: " + transcript);
                    Notify("I heard: " + Shorten(transcript, 120) + ". I couldn't match that to an approved command.");
                    Record("No matching command", false, "Try a Start Menu app name (for example \"open brave\") or add an alias in Commands.");
                }
                break;
        }
    }

    /// <summary>Runs one built-in system/media/power command via the injectable executor (dry-run seam included).</summary>
    private async Task ExecuteSystemCommandAsync(SystemCommand command, CancellationToken token, Action<string, bool, string?> record)
    {
        var executor = new SystemCommandExecutor(
            new SystemActions(),
            SystemCommandExecutor.IsDryRunRequested(),
            _catalog,
            ConfirmSystemActionRequested,
            AppLog.Info,
            AppLog.Warn,
            Notify,
            record,
            SetState);
        await executor.ExecuteAsync(command, token).ConfigureAwait(false);
    }

    /// <summary>Built-in one-shot timer commands: start/replace, status and cancel. One active timer; a new one resets it.</summary>
    private void HandleTimerCommand(TimerCommand command, Action<string, bool, string?> record)
    {
        switch (command.Kind)
        {
            case TimerCommandKind.Start:
            {
                var duration = command.Duration;
                var label = TimerCommandParser.FormatDuration(duration);
                var seconds = ((long)Math.Round(duration.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                var replaced = _timers.Start(duration);
                var capped = command.Capped;
                AppLog.Info("TIMER_STARTED seconds=" + seconds + (replaced ? " replaced=true" : string.Empty) + (capped ? " capped=true" : string.Empty));
                string message;
                string result;
                if (replaced)
                {
                    message = capped ? "Timers can be at most 24 hours — timer reset for 24 hours." : "Timer reset for " + label + ".";
                    result = "Timer reset for " + label;
                }
                else
                {
                    message = capped ? "Timers can be at most 24 hours — timer set for 24 hours." : "Timer set for " + label + ".";
                    result = "Timer set for " + label;
                }
                Notify(message);
                record(result, true, null);
                break;
            }
            case TimerCommandKind.Status:
            {
                var snapshot = _timers.Current;
                if (snapshot is null)
                {
                    AppLog.Info("TIMER_STATUS secondsLeft=none");
                    Notify("No timer is running.");
                    record("No timer is running", true, null);
                    break;
                }
                var remaining = snapshot.Remaining;
                var left = TimerCommandParser.FormatCountdown(remaining);
                var leftSeconds = remaining > TimeSpan.Zero ? (long)Math.Ceiling(remaining.TotalSeconds) : 0;
                AppLog.Info("TIMER_STATUS secondsLeft=" + leftSeconds.ToString(CultureInfo.InvariantCulture));
                var statusMessage = "Timer: " + left + " left.";
                Notify(statusMessage);
                record(statusMessage, true, null);
                break;
            }
            case TimerCommandKind.Cancel:
            {
                if (_timers.Cancel())
                {
                    AppLog.Info("TIMER_CANCELLED");
                    Notify("Timer cancelled.");
                    record("Timer cancelled", true, null);
                }
                else
                {
                    AppLog.Info("TIMER_CANCEL_NONE");
                    Notify("No timer is running.");
                    record("No timer is running", true, null);
                }
                break;
            }
        }
    }

    /// <summary>Raised by SystemTimerService on a timer thread; Notify/CommandRecorded handlers marshal to the UI.</summary>
    private void OnTimerFired(TimeSpan duration)
    {
        if (_disposed) return;
        var label = TimerCommandParser.FormatDuration(duration);
        var seconds = ((long)Math.Round(duration.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        AppLog.Info("TIMER_FIRED seconds=" + seconds);
        Notify("Timer finished — " + label + " is up.");
        RecordTimerHistory("Timer", "Timer finished: " + label, true);
        // 0.44: the saved Sounds settings pick the notification style. AppSounds never throws; it still honours
        // HEXVOICE_E2E_MUTE_TIMER_SOUND=1 (logging TIMER_SOUND muted=true) and HEXVOICE_E2E_MUTE_SOUNDS=1.
        AppSounds.PlayNotification();
    }

    /// <summary>Adds a timer-originated Home history entry (the expiry has no spoken transcript).</summary>
    private void RecordTimerHistory(string transcript, string result, bool success, string? detail = null)
    {
        var handlers = CommandRecorded;
        if (handlers is null) return;
        var entry = new VoiceCommandHistoryEntry(DateTimeOffset.Now, "Timer", transcript, result, success, detail);
        foreach (Action<VoiceCommandHistoryEntry> handler in handlers.GetInvocationList())
        {
            try { handler(entry); }
            catch (Exception ex) { AppLog.Warn("HISTORY_HANDLER_FAILED: " + ex.Message); }
        }
    }

    // ----- System page timer accessors (0.30, small and self-contained): read status + cancel from the UI's Timers
    // ----- card, using the same timer service/log/notify/history as the voice commands. -----

    /// <summary>Snapshot of the single active voice timer (original duration + remaining), or null when none runs.</summary>
    public SystemTimerService.TimerSnapshot? CurrentTimer => _timers.Current;

    /// <summary>
    /// 0.51: starts (or replaces) the same single one-shot timer from a UI quick-timer preset (5/10/15/25 min).
    /// Mirrors the voice 'set a timer' path: logs TIMER_STARTED (source=quick-controls), notifies 'Timer set/reset
    /// for ...', and records the same Home history entry; the System page and Quick controls countdown read the
    /// same SystemTimerService snapshot. Returns false for a non-positive duration or after Dispose.
    /// </summary>
    public bool StartTimerFromUi(TimeSpan duration)
    {
        if (_disposed || duration <= TimeSpan.Zero) return false;
        if (duration > SystemTimerService.MaxDuration) duration = SystemTimerService.MaxDuration;
        var label = TimerCommandParser.FormatDuration(duration);
        var seconds = ((long)Math.Round(duration.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        var replaced = _timers.Start(duration);
        AppLog.Info("TIMER_STARTED seconds=" + seconds + (replaced ? " replaced=true" : string.Empty) + " source=quick-controls");
        Notify(replaced ? "Timer reset for " + label + "." : "Timer set for " + label + ".");
        RecordTimerHistory("Timer", replaced ? "Timer reset for " + label : "Timer set for " + label, true);
        return true;
    }

    /// <summary>
    /// Cancels the active timer from the System page's "Cancel timer" button. Mirrors saying "cancel timer": logs
    /// TIMER_CANCELLED (or TIMER_CANCEL_NONE), notifies "Timer cancelled." and adds the same Home-history entry.
    /// Returns false without notifying when no timer was active. Safe from the UI thread (SystemTimerService locks).
    /// </summary>
    public bool CancelTimerFromUi()
    {
        if (_disposed) return false;
        if (!_timers.Cancel())
        {
            AppLog.Info("TIMER_CANCEL_NONE");
            return false;
        }
        AppLog.Info("TIMER_CANCELLED");
        Notify("Timer cancelled.");
        RecordTimerHistory("Timer", "Timer cancelled", true);
        return true;
    }

    /// <summary>
    /// Test-only seam for the System page harness (HEXVOICE_E2E_SYSTEM_TIMER_SECONDS): starts the same single timer a
    /// voice command would, so the Timers card can be exercised without the fake API. Never called otherwise.
    /// </summary>
    internal bool StartTimerForTest(TimeSpan duration)
    {
        if (_disposed || duration <= TimeSpan.Zero) return false;
        _timers.Start(duration);
        var seconds = ((long)Math.Round(duration.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        AppLog.Info("TIMER_STARTED seconds=" + seconds + " test=true");
        return true;
    }

    /// <summary>
    /// "minimize/minimise/hide <app>": minimize the best visible running window for a catalog-mapped or merely
    /// running app. No launch, no confirmation; ambiguous/not-running/minimize-error are clear handled failures.
    /// </summary>
    private void MinimizeNamedApplication(VoiceAction action, Action<string, bool, string?> record)
    {
        var target = (action.Target ?? action.App?.Name ?? string.Empty).Trim();
        var names = new List<string?>();
        if (target.Length > 0) names.Add(target);
        if (action.App is not null)
        {
            names.Add(action.App.Name);
            names.AddRange(action.App.Aliases);
            names.AddRange(action.App.ProcessNames.Select(RunningAppCatalog.CleanProcessName));
        }

        var result = RunningAppCatalog.MinimizeForRequests(RunningAppCatalog.Enumerate(), names);
        switch (result.Outcome)
        {
            case RunningAppCatalog.RunningAppMinimizeOutcome.Minimized:
            {
                var name = result.App?.DisplayName ?? target;
                AppLog.Info("MINIMIZE_RUNNING " + name + " (running) " + result.Detail);
                Notify("Minimized " + name + ".");
                record("Minimized " + name + " (running)", true, result.Detail);
                break;
            }
            case RunningAppCatalog.RunningAppMinimizeOutcome.Ambiguous:
            {
                var candidates = string.Join(", ", result.Candidates ?? Array.Empty<string>());
                AppLog.Warn("MINIMIZE_AMBIGUOUS " + target + ": " + candidates);
                Notify("I found more than one running app matching " + target + ". Say the full app name.");
                record("Couldn't tell which running app to minimize", false, candidates);
                break;
            }
            case RunningAppCatalog.RunningAppMinimizeOutcome.Failed:
            {
                var name = result.App?.DisplayName ?? target;
                AppLog.Warn("MINIMIZE_FAILED " + name + ": " + result.Detail);
                Notify("I found " + name + " but couldn't minimize it.");
                record("Couldn't minimize " + name, false, result.Detail);
                break;
            }
            default:
                AppLog.Info("MINIMIZE_NOT_RUNNING " + target);
                Notify(target + " doesn't appear to be running.");
                record("Couldn't minimize " + target, false, "No matching running window was found.");
                break;
        }
    }

    private void ReloadConfigIfChanged()
    {
        if (_catalog is null || _configTracker is null) return;
        var isPro = ProEntitlement.IsPro;
        var fileChanged = _configTracker.HasChanged();
        // 0.44: the free catalog exposes only the first 20 configured applications. Reload when the entitlement
        // changes too, so unlocking Pro makes the saved entries usable without needing a file edit or restart
        // (and losing Pro takes them away again on the next spoken command).
        if (_catalogIsPro == isPro && !fileChanged) return;

        try
        {
            _catalog = ConfigStore.LoadCatalog(isPro);
            _catalogIsPro = isPro;
            if (fileChanged)
            {
                AppLog.Info("CONFIG_RELOADED: " + AppPaths.ConfigPath);
                Notify("Command mappings reloaded.");
            }
            else
            {
                AppLog.Info("CONFIG_RELOADED tier=" + (isPro ? "pro" : "free"));
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("CONFIG_RELOAD_FAILED: " + ex.Message);
            Notify("Your commands could not be reloaded. The previous commands are still active.");
        }
    }

    private enum RunningOpenResult
    {
        None,
        Focused,
        FocusFailed,
        Ambiguous,
    }

    /// <summary>
    /// "open/switch to/focus <x>": find an already-running app and switch to its window instead of launching a
    /// duplicate. For an explicitly mapped app its own name/aliases/process names are also tried (so "open my
    /// browser" focuses the mapped Brave when it is running). Returns None when nothing unambiguous matched.
    /// </summary>
    private static RunningOpenResult TryFocusRunning(string? requested, AppEntry? mapped, out string displayName, out string? detail)
    {
        displayName = string.Empty;
        detail = null;
        var windows = RunningAppCatalog.Enumerate();
        if (windows.Count == 0) return RunningOpenResult.None;

        var names = new List<string>();
        void Add(string? value)
        {
            if (!string.IsNullOrWhiteSpace(value)) names.Add(value.Trim());
        }
        Add(requested);
        if (mapped is not null)
        {
            Add(mapped.Name);
            foreach (var alias in mapped.Aliases) Add(alias);
            foreach (var processName in mapped.ProcessNames) Add(RunningAppCatalog.CleanProcessName(processName));
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        IReadOnlyList<string>? ambiguousCandidates = null;
        foreach (var name in names)
        {
            if (!seen.Add(VoiceCommandText.Normalize(name))) continue;
            var match = RunningAppCatalog.Find(windows, name);
            if (match.Kind == RunningAppMatchKind.Ambiguous)
            {
                ambiguousCandidates ??= (match.Candidates ?? Array.Empty<RunningApp>()).Select(app => app.DisplayName).ToArray();
                continue;
            }
            if (match.Kind != RunningAppMatchKind.Match || match.App is null || match.BestWindow is null) continue;

            var app = match.App;
            displayName = app.DisplayName;
            detail = "pid=" + string.Join(",", app.ProcessIds) + "; hwnd=" + match.BestWindow.Hwnd;
            return RunningAppCatalog.TryFocus(match) ? RunningOpenResult.Focused : RunningOpenResult.FocusFailed;
        }

        if (ambiguousCandidates is not null)
        {
            detail = "candidates=" + string.Join(", ", ambiguousCandidates);
            return RunningOpenResult.Ambiguous;
        }
        return RunningOpenResult.None;
    }

    /// <summary>
    /// "close <x>" via running windows/processes (used when no mapped close behavior applies). Confirms with the
    /// existing dialog, closes only the matched app's process ids, and never a shell/system/own process.
    /// Returns false when no running app matched (the caller keeps the existing fallback behavior).
    /// </summary>
    private async Task<bool> TryCloseRunningAsync(IReadOnlyList<string> requestedNames, CancellationToken token, Action<string, bool, string?> record)
    {
        var windows = RunningAppCatalog.Enumerate();
        if (windows.Count == 0) return false;
        var requested = requestedNames.FirstOrDefault(name => !string.IsNullOrWhiteSpace(name))?.Trim() ?? string.Empty;

        RunningAppMatch? match = null;
        RunningAppMatch? ambiguous = null;
        foreach (var name in requestedNames)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            var result = RunningAppCatalog.Find(windows, name);
            if (result.Kind == RunningAppMatchKind.Match)
            {
                match = result;
                break;
            }
            if (result.Kind == RunningAppMatchKind.Ambiguous) ambiguous ??= result;
        }

        if (match?.App is null)
        {
            if (ambiguous is null) return false;
            var candidates = string.Join(", ", (ambiguous.Candidates ?? Array.Empty<RunningApp>()).Select(app => app.DisplayName));
            AppLog.Warn("CLOSE_RUNNING_AMBIGUOUS " + requested + ": " + candidates);
            Notify("I found more than one running app matching " + requested + ". Say the full app name.");
            record("Couldn't tell which running app to close", false, candidates);
            return true;
        }

        var app = match.App;
        var displayName = app.DisplayName;
        var confirmed = false;
        var confirm = ConfirmCloseRequested;
        if (confirm is not null)
        {
            SetState(AssistantState.Processing, "Waiting for confirmation to close " + displayName + "...");
            try
            {
                confirmed = await confirm(displayName, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                AppLog.Error("CONFIRM_FAILED: " + ex.Message);
                confirmed = false;
            }
        }

        if (!confirmed)
        {
            AppLog.Info("CLOSE_CANCELLED " + displayName);
            Notify("Kept " + displayName + " open.");
            record("Kept " + displayName + " open", true, null);
            return true;
        }

        token.ThrowIfCancellationRequested();
        var closed = RunningAppCatalog.Close(app);
        if (closed > 0)
        {
            AppLog.Info("CLOSE_RUNNING " + displayName + " processes=" + closed + " (running)");
            Notify("Closed " + displayName + ".");
            record("Closed " + displayName + " (running)", true, closed + (closed == 1 ? " process" : " processes"));
        }
        else
        {
            AppLog.Warn("CLOSE_RUNNING_FAILED " + displayName);
            Notify("I found " + displayName + " running but couldn't close it.");
            record("Couldn't close " + displayName, false, "The matched process could not be closed.");
        }
        return true;
    }

    private async Task CloseApplicationAsync(AppEntry app, CancellationToken token, Action<string, bool, string?> record)
    {
        if (app.ProcessNames.Count == 0)
        {
            AppLog.Warn("CLOSE_NO_MAPPING " + app.Name);
            Notify("No close-process mapping exists for " + app.Name + ".");
            record("Couldn't close " + app.Name, false, "No close-process mapping exists for this app.");
            return;
        }

        var confirmed = false;
        var confirm = ConfirmCloseRequested;
        if (confirm is not null)
        {
            SetState(AssistantState.Processing, "Waiting for confirmation to close " + app.Name + "...");
            try
            {
                confirmed = await confirm(app.Name, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                AppLog.Error("CONFIRM_FAILED: " + ex.Message);
                confirmed = false;
            }
        }

        if (!confirmed)
        {
            AppLog.Info("CLOSE_CANCELLED " + app.Name);
            Notify("Kept " + app.Name + " open.");
            record("Kept " + app.Name + " open", true, null);
            return;
        }

        token.ThrowIfCancellationRequested();
        var closed = AppLauncher.CloseProcesses(app.ProcessNames);
        if (closed > 0)
        {
            AppLog.Info($"CLOSE {app.Name} processes={closed}");
            Notify("Closed " + app.Name + ".");
            record("Closed " + app.Name, true, closed + (closed == 1 ? " process" : " processes"));
        }
        else
        {
            AppLog.Info("CLOSE_NOT_RUNNING " + app.Name);
            Notify(app.Name + " doesn't appear to be running.");
            record(app.Name + " wasn't running", true, null);
        }
    }

    /// <summary>
    /// Whether stopping the run must cancel any in-flight dictation. Local hands-free can host a push-to-talk
    /// capture started from the chord, so it must always cancel; legacy Hex hands-free cancels its own
    /// service-capture session inside the runner and must not send an extra CLI dictation cancel.
    /// </summary>
    internal static bool ShouldCancelDictationOnStop(SpeechEngineMode mode, bool handsFreeRun) =>
        mode == SpeechEngineMode.Local || !handsFreeRun;

    private async Task CancelDictationAsync()
    {
        StopPushToTalkLevelMonitor();
        if (_engineMode == SpeechEngineMode.Local)
        {
            var ptt = _pttSession;
            _pttSession = null;
            if (ptt is null) return;
            try
            {
                await ptt.CancelAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                AppLog.Warn("Could not cancel the local recording: " + ex.Message);
            }
            finally
            {
                try { await ptt.DisposeAsync().ConfigureAwait(false); } catch (Exception) { }
            }
            return;
        }
        if (_hex is null) return;
        try
        {
            var result = await _hex.RunAsync(new[] { "dictation", "cancel" }, CancelTimeout, CancellationToken.None).ConfigureAwait(false);
            if (result.TimedOut) AppLog.Warn("Hex dictation cancel timed out.");
        }
        catch (Exception ex)
        {
            AppLog.Warn("Could not cancel Hex dictation: " + ex.Message);
        }
    }

    private void SetState(AssistantState state, string message)
    {
        lock (_stateGate) _state = state;
        var handlers = StatusChanged;
        if (handlers is null) return;
        foreach (Action<AssistantStatus> handler in handlers.GetInvocationList())
        {
            try { handler(new AssistantStatus(state, message)); }
            catch (Exception ex) { AppLog.Warn("STATUS_HANDLER_FAILED: " + ex.Message); }
        }
    }

    private void Notify(string message)
    {
        var handlers = NotificationRequested;
        if (handlers is null) return;
        foreach (Action<string> handler in handlers.GetInvocationList())
        {
            try { handler(message); }
            catch (Exception ex) { AppLog.Warn("NOTIFICATION_HANDLER_FAILED: " + ex.Message); }
        }
    }

    private void ReportInputLevel(double level)
    {
        var handlers = InputLevelChanged;
        if (handlers is null) return;
        foreach (Action<double> handler in handlers.GetInvocationList())
        {
            try { handler(level); }
            catch (Exception ex) { AppLog.Warn("LEVEL_HANDLER_FAILED: " + ex.Message); }
        }
    }

    private static string DescribeHexResult(HexRunResult result)
    {
        if (result.StandardError.Length > 0) return result.StandardError;
        if (result.StandardOutput.Length > 0) return result.StandardOutput;
        return "exit code " + result.ExitCode;
    }

    private static string Shorten(string value, int maxLength)
    {
        var singleLine = value.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (singleLine.Length <= maxLength) return singleLine;
        return maxLength > 3 ? singleLine[..(maxLength - 3)] + "..." : singleLine[..maxLength];
    }

    private static void PlayTone()
    {
        // 0.44: saved Sounds settings (Default / Soft / Chime / Custom) for push-to-talk start and stop cues.
        AppSounds.PlayCue();
    }
}
