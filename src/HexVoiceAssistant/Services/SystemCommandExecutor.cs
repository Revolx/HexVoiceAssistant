using System.Runtime.InteropServices;

namespace HexVoiceAssistant;

/// <summary>
/// Executes one parsed system command against injectable OS actions + confirmation, wording every notification,
/// history result and metadata log. The service's ExecuteTranscriptAsync calls this before the catalog/Start
/// Menu fallbacks. HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN=1 skips every real injection/control call but still runs
/// confirmations and emits the normal logs/history plus SYSTEM_ACTION_DRY_RUN.
/// </summary>
internal sealed class SystemCommandExecutor
{
    public const string DryRunVariable = "HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN";

    /// <summary>
    /// 0.46: terminal wording for the ShareX hand-off. Launching ShareX completes Hex's part of the task; ShareX's
    /// own region-capture UI then owns the rest (the user can capture or cancel there). "Opening ShareX..." must never
    /// be recorded/left as the final status or history result - if the capture is cancelled in ShareX, a lingering
    /// "Opening..." reads like the task is still stuck in progress. Dry-run uses its own "planned" wording.
    /// </summary>
    public const string ShareXOpenedMessage = "ShareX is open — choose a region to capture.";
    public const string ShareXOpenedResult = "Opened ShareX";
    public const string ShareXPlannedMessage = "ShareX screenshot planned (dry run).";
    public const string ShareXPlannedResult = "ShareX screenshot planned";

    private readonly ISystemActions _actions;
    private readonly bool _dryRun;
    private readonly AppCatalog? _catalog;
    private readonly Func<SystemConfirmation, CancellationToken, Task<bool>>? _confirm;
    private readonly Action<string> _logInfo;
    private readonly Action<string> _logWarn;
    private readonly Action<string> _notify;
    private readonly Action<string, bool, string?> _record;
    private readonly Action<AssistantState, string> _setState;
    private readonly Func<IReadOnlyList<RunningAppWindow>> _enumerateWindows;
    private readonly Func<RunningAppMatch, bool> _focusMatch;
    private readonly Func<AppEntry, bool> _openMappedApp;
    private readonly Func<string, (bool Ok, string MatchedName, string? Error)> _openFallbackApp;
    private readonly TimeSpan _mediaReadyTimeout;
    private readonly TimeSpan _mediaReadyPollInterval;
    private readonly SystemWindowManager _windowManager;
    private readonly Func<SystemInfoSnapshot> _readSystemInfo;
    private readonly MonitorBrightnessService _brightnessService;
    private readonly Func<ScreenshotPromptRequest, ScreenshotPromptChoice> _screenshotPrompt;
    private readonly Func<IReadOnlyList<ScreenshotPromptScreen>> _screenshotScreens;
    private readonly Func<string?> _findShareX;
    private readonly Func<ScreenshotPreferences> _screenshotPreferences;
    private readonly IRadioActions _radios;
    private readonly IAudioOutputActions _audioOutputs;
    private readonly IAppAudioSessions _appAudio;
    private readonly List<AppAudioSession> _dryAppSessions = new();
    private readonly ScreenReadDependencies _screenRead;
    private int _dryVolumePercent = 50;
    private int _dryBrightnessPercent = 50;
    private bool _dryMuted;
    // 0.53 dry-run simulations: radios start on (a typical laptop) and the simulated default output is Speakers.
    private static readonly IReadOnlyList<AudioOutputDevice> DryRunAudioOutputs = new[]
    {
        new AudioOutputDevice("dry-run-speakers", "Speakers (dry run)"),
        new AudioOutputDevice("dry-run-headphones", "Headphones (dry run)"),
    };
    private bool _dryWifiOn = true;
    private bool _dryBluetoothOn = true;
    private string? _dryAudioOutputId = DryRunAudioOutputs[0].Id;

    public SystemCommandExecutor(
        ISystemActions actions,
        bool dryRun,
        AppCatalog? catalog,
        Func<SystemConfirmation, CancellationToken, Task<bool>>? confirm,
        Action<string> logInfo,
        Action<string> logWarn,
        Action<string> notify,
        Action<string, bool, string?> record,
        Action<AssistantState, string> setState,
        Func<IReadOnlyList<RunningAppWindow>>? enumerateWindows = null,
        Func<RunningAppMatch, bool>? focusMatch = null,
        Func<AppEntry, bool>? openMappedApp = null,
        Func<string, (bool Ok, string MatchedName, string? Error)>? openFallbackApp = null,
        TimeSpan? mediaReadyTimeout = null,
        TimeSpan? mediaReadyPollInterval = null,
        SystemWindowManager? windowManager = null,
        Func<SystemInfoSnapshot>? readSystemInfo = null,
        MonitorBrightnessService? brightnessService = null,
        Func<ScreenshotPromptRequest, ScreenshotPromptChoice>? screenshotPrompt = null,
        Func<IReadOnlyList<ScreenshotPromptScreen>>? screenshotScreens = null,
        Func<string?>? findShareX = null,
        Func<ScreenshotPreferences>? screenshotPreferences = null,
        IRadioActions? radios = null,
        IAudioOutputActions? audioOutputs = null,
        IAppAudioSessions? appAudioSessions = null,
        ScreenReadDependencies? screenRead = null)
    {
        _actions = actions;
        _dryRun = dryRun;
        _catalog = catalog;
        _confirm = confirm;
        _logInfo = logInfo;
        _logWarn = logWarn;
        _notify = notify;
        _record = record;
        _setState = setState;
        _enumerateWindows = enumerateWindows ?? RunningAppCatalog.Enumerate;
        _focusMatch = focusMatch ?? (match => RunningAppCatalog.TryFocus(match));
        _openMappedApp = openMappedApp ?? (entry => AppLauncher.TryOpen(entry, out _));
        _openFallbackApp = openFallbackApp ?? (target =>
        {
            var opened = AppLauncher.TryOpenStartMenuApp(target, out var matched, out _, out var error);
            return (opened, matched, error);
        });
        _mediaReadyTimeout = mediaReadyTimeout ?? TimeSpan.FromMilliseconds(2500);
        _mediaReadyPollInterval = mediaReadyPollInterval ?? TimeSpan.FromMilliseconds(100);
        _windowManager = windowManager ?? new SystemWindowManager();
        _readSystemInfo = readSystemInfo ?? (() => SystemInfoProvider.ReadSnapshot());
        _brightnessService = brightnessService ?? new MonitorBrightnessService();
        _screenshotPrompt = screenshotPrompt ?? ScreenshotPromptDialog.Prompt;
        _screenshotScreens = screenshotScreens ?? ScreenshotEnvironment.GetScreens;
        _findShareX = findShareX ?? ShareXSupport.FindExecutable;
        _screenshotPreferences = screenshotPreferences ?? (() => ScreenshotPreferences.FromSettings(SettingsStore.Load()));
        _radios = radios ?? new WindowsRadioActions();
        _audioOutputs = audioOutputs ?? new WindowsAudioOutputActions();
        _appAudio = appAudioSessions ?? new CoreAudioAppSessions();
        // Dry run never reads Core Audio: per-app volume works on deterministic in-memory sessions (Chrome has two
        // streams, Spotify one, all 50% and unmuted - the same 50% baseline as the global dry-run volume state).
        if (_dryRun) SeedDryAppSessions();
        _screenRead = screenRead ?? ScreenReadDependencies.Default;
    }

    private void SeedDryAppSessions()
    {
        _dryAppSessions.Add(new AppAudioSession("dry-chrome-1", 1001, "chrome", "Chrome", new[] { "chrome", "google chrome" }, 50, false));
        _dryAppSessions.Add(new AppAudioSession("dry-chrome-2", 1001, "chrome", "Chrome", new[] { "chrome", "google chrome" }, 50, false));
        _dryAppSessions.Add(new AppAudioSession("dry-spotify-1", 1002, "spotify", "Spotify", new[] { "spotify" }, 50, false));
    }

    private ScreenshotPreferences ReadScreenshotPreferences()
    {
        try { return _screenshotPreferences() ?? ScreenshotPreferences.Default; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            return ScreenshotPreferences.Default;
        }
    }

    public static bool IsDryRunRequested() =>
        string.Equals(Environment.GetEnvironmentVariable(DryRunVariable), "1", StringComparison.Ordinal);

    public async Task ExecuteAsync(SystemCommand command, CancellationToken token)
    {
        switch (command.Kind)
        {
            case SystemCommandKind.MediaPlayPause:
            case SystemCommandKind.MediaNext:
            case SystemCommandKind.MediaPrevious:
            case SystemCommandKind.MediaStop:
                ExecuteMedia(command);
                break;
            case SystemCommandKind.MediaApp:
                await ExecuteMediaAppAsync(command, token).ConfigureAwait(false);
                break;
            case SystemCommandKind.VolumeUp:
                AdjustVolume(10, "volumeUp");
                break;
            case SystemCommandKind.VolumeDown:
                AdjustVolume(-10, "volumeDown");
                break;
            case SystemCommandKind.Mute:
                SetMute(true);
                break;
            case SystemCommandKind.Unmute:
                SetMute(false);
                break;
            case SystemCommandKind.SetVolume:
                SetVolumeExact(command.Value);
                break;
            case SystemCommandKind.VolumeStatus:
                ReportVolumeStatus();
                break;
            case SystemCommandKind.AppVolumeUp:
            case SystemCommandKind.AppVolumeDown:
            case SystemCommandKind.AppMute:
            case SystemCommandKind.AppUnmute:
            case SystemCommandKind.AppSetVolume:
            case SystemCommandKind.AppVolumeStatus:
                ExecuteAppAudio(command);
                break;
            case SystemCommandKind.Sleep:
                await ExecutePowerAsync(command, token).ConfigureAwait(false);
                break;
            case SystemCommandKind.SignOut:
                await ExecutePowerAsync(command, token).ConfigureAwait(false);
                break;
            case SystemCommandKind.Restart:
                await ExecutePowerAsync(command, token).ConfigureAwait(false);
                break;
            case SystemCommandKind.Shutdown:
                await ExecutePowerAsync(command, token).ConfigureAwait(false);
                break;
            case SystemCommandKind.CancelShutdown:
                CancelShutdown();
                break;
            case SystemCommandKind.Screenshot:
                TakeScreenshotInteractive(token);
                break;
            case SystemCommandKind.ScreenshotScheduled:
                ScheduleScreenshot(command);
                break;
            case SystemCommandKind.ScreenshotCancel:
                CancelScreenshot();
                break;
            case SystemCommandKind.ScreenshotAllMonitors:
                TakeScreenshot(allMonitors: true);
                break;
            case SystemCommandKind.ScreenshotClipboard:
                CopyScreenshotToClipboard();
                break;
            case SystemCommandKind.ScreenshotShareX:
                ExecuteShareXScreenshot();
                break;
            case SystemCommandKind.ScreenOff:
                TurnOffScreen();
                break;
            case SystemCommandKind.ShutdownScheduled:
            case SystemCommandKind.RestartScheduled:
                await ExecuteScheduledPowerAsync(command, token).ConfigureAwait(false);
                break;
            case SystemCommandKind.Hibernate:
                await ExecutePowerAsync(command, token).ConfigureAwait(false);
                break;
            case SystemCommandKind.EmptyRecycleBin:
                await ExecuteEmptyRecycleBinAsync(token).ConfigureAwait(false);
                break;
            case SystemCommandKind.WindowMaximize:
            case SystemCommandKind.WindowRestore:
            case SystemCommandKind.WindowSnapLeft:
            case SystemCommandKind.WindowSnapRight:
            case SystemCommandKind.WindowMoveNextMonitor:
            case SystemCommandKind.WindowMovePreviousMonitor:
            case SystemCommandKind.WindowMoveMonitor:
            case SystemCommandKind.WindowCenter:
            case SystemCommandKind.WindowTopmostOn:
            case SystemCommandKind.WindowTopmostOff:
                ExecuteWindow(command);
                break;
            case SystemCommandKind.OpenSettingsPage:
                OpenSettingsPage(command);
                break;
            case SystemCommandKind.OpenSystemFolder:
                OpenSystemFolder(command);
                break;
            case SystemCommandKind.SystemInfo:
                ExecuteSystemInfo(command);
                break;
            case SystemCommandKind.BrightnessUp:
                AdjustBrightness(command, +1);
                break;
            case SystemCommandKind.BrightnessDown:
                AdjustBrightness(command, -1);
                break;
            case SystemCommandKind.BrightnessSet:
                SetBrightness(command);
                break;
            case SystemCommandKind.BrightnessStatus:
                StatusBrightness(command);
                break;
            case SystemCommandKind.KeepAwakeOn:
                ExecuteKeepAwake(enabling: true);
                break;
            case SystemCommandKind.KeepAwakeOff:
                ExecuteKeepAwake(enabling: false);
                break;
            case SystemCommandKind.KeepAwakeStatus:
                ReportKeepAwakeStatus();
                break;
            case SystemCommandKind.WifiOn:
            case SystemCommandKind.WifiOff:
            case SystemCommandKind.WifiStatus:
            case SystemCommandKind.BluetoothOn:
            case SystemCommandKind.BluetoothOff:
            case SystemCommandKind.BluetoothStatus:
                await ExecuteRadioAsync(command, token).ConfigureAwait(false);
                break;
            case SystemCommandKind.AudioOutputStatus:
                ReportAudioOutputStatus();
                break;
            case SystemCommandKind.AudioOutputList:
                ListAudioOutputs();
                break;
            case SystemCommandKind.AudioOutputSwitch:
                SwitchAudioOutput(command);
                break;
            case SystemCommandKind.ScreenRead:
                await ExecuteScreenReadAsync(copyToClipboard: false, token).ConfigureAwait(false);
                break;
            case SystemCommandKind.ScreenReadCopy:
                await ExecuteScreenReadAsync(copyToClipboard: true, token).ConfigureAwait(false);
                break;
        }
    }

    // ----- keep awake ("Caffeine") — free, process lifetime only; the state lives in KeepAwakeService -----

    private void ExecuteKeepAwake(bool enabling)
    {
        if (_dryRun) DryRun(enabling ? "keepAwakeOn" : "keepAwakeOff");
        var wasOn = KeepAwakeService.IsEnabled;
        // Dry-run when the executor is in dry-run mode (Rig.DryRun / HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN) OR when the
        // dedicated HEXVOICE_E2E_KEEP_AWAKE_DRY_RUN seam is on, so neither seam can ever call SetThreadExecutionState.
        var dry = _dryRun || KeepAwakeService.IsDryRunRequested();
        var nowOn = enabling ? KeepAwakeService.Enable(dry) : KeepAwakeService.Disable(dry);
        if (enabling && !nowOn)
        {
            // Windows refused the execution-state request: state stays off, nothing changed.
            AppLog.Warn("KEEP_AWAKE_FAILED: action=enable");
            _notify("I couldn't keep the PC awake.");
            Record("Couldn't keep the PC awake", false, null);
            return;
        }
        if (enabling)
        {
            _notify(wasOn ? "Keep awake is already on." : "Keep awake is on.");
            Record("Keep awake on", true);
        }
        else
        {
            _notify(wasOn ? "Keep awake is off." : "Keep awake is already off.");
            Record("Keep awake off", true);
        }
    }

    private void ReportKeepAwakeStatus()
    {
        if (_dryRun) DryRun("keepAwakeStatus");
        var on = KeepAwakeService.ReportStatus();
        _notify(on ? "Keep awake is on." : "Keep awake is off.");
        Record(on ? "Keep awake on" : "Keep awake off", true);
    }

    // ----- 0.53: Wi-Fi / Bluetooth radios via the WinRT Radio API (free; injectable IRadioActions seam) -----

    private async Task ExecuteRadioAsync(SystemCommand command, CancellationToken token)
    {
        var wifi = command.Kind is SystemCommandKind.WifiOn or SystemCommandKind.WifiOff or SystemCommandKind.WifiStatus;
        var kind = wifi ? RadioKind.Wifi : RadioKind.Bluetooth;
        var name = wifi ? "Wi-Fi" : "Bluetooth";
        var key = wifi ? "wifi" : "bluetooth";
        if (command.Kind is SystemCommandKind.WifiStatus or SystemCommandKind.BluetoothStatus)
        {
            await ReportRadioStatusAsync(kind, name, key, token).ConfigureAwait(false);
            return;
        }
        await SetRadioAsync(kind, name, key, command.Kind is SystemCommandKind.WifiOn or SystemCommandKind.BluetoothOn, token).ConfigureAwait(false);
    }

    private async Task ReportRadioStatusAsync(RadioKind kind, string name, string key, CancellationToken token)
    {
        var prefix = key.ToUpperInvariant();
        if (_dryRun)
        {
            DryRun(key + "Status");
            var dryOn = kind == RadioKind.Wifi ? _dryWifiOn : _dryBluetoothOn;
            _logInfo(prefix + "_STATUS state=" + (dryOn ? "on" : "off"));
            _notify(name + (dryOn ? " is on." : " is off."));
            Record(name + (dryOn ? " on" : " off"), true);
            return;
        }

        RadioResult result;
        try { result = await _radios.ReadAsync(kind, token).ConfigureAwait(false); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { result = new RadioResult(RadioOutcome.Failed, RadioPowerState.Unknown, ex.Message); }

        if (result.Outcome == RadioOutcome.Ok)
        {
            switch (result.State)
            {
                case RadioPowerState.On:
                    _logInfo(prefix + "_STATUS state=on");
                    _notify(name + " is on.");
                    Record(name + " on", true);
                    return;
                case RadioPowerState.Off:
                    _logInfo(prefix + "_STATUS state=off");
                    _notify(name + " is off.");
                    Record(name + " off", true);
                    return;
                case RadioPowerState.Disabled:
                    _logInfo(prefix + "_STATUS state=disabled");
                    _notify(name + " is disabled on this PC.");
                    Record(name + " disabled", true);
                    return;
            }
        }
        ReportRadioStatusFailure(name, prefix, result);
    }

    private void ReportRadioStatusFailure(string name, string prefix, RadioResult result)
    {
        var (reason, notify) = result.Outcome switch
        {
            RadioOutcome.NotFound => ("not-found", "I couldn't find a " + name + " radio on this PC."),
            RadioOutcome.DeniedByUser => ("denied-by-user", RadioAccessDeniedMessage),
            RadioOutcome.DeniedBySystem => ("denied-by-system", "Windows is blocking radio access on this PC. Check Privacy > Radios in Windows settings."),
            RadioOutcome.Denied => ("denied", "Windows couldn't grant radio access."),
            RadioOutcome.Ok or RadioOutcome.UnknownState => ("unknown-state", "Windows didn't report the " + name + " state."),
            _ => ("failed", "I couldn't read the " + name + " status."),
        };
        _logWarn(prefix + "_STATUS_FAILED reason=" + reason + DetailSuffix(result.Detail));
        _notify(notify);
        Record("Couldn't read " + name + " status", false, result.Detail ?? reason);
    }

    private const string RadioAccessDeniedMessage = "Windows denied radio access. Check Privacy > Radios in Windows settings and try again.";

    private async Task SetRadioAsync(RadioKind kind, string name, string key, bool on, CancellationToken token)
    {
        var prefix = key.ToUpperInvariant();
        var action = prefix + (on ? "_ON" : "_OFF");
        var verb = on ? "turn " + name + " on" : "turn " + name + " off";
        var successResult = name + (on ? " on" : " off");
        var successNotify = name + (on ? " is on." : " is off.");
        var alreadyNotify = name + " is already " + (on ? "on." : "off.");

        if (_dryRun)
        {
            DryRun(key + (on ? "On" : "Off"));
            var dryBefore = kind == RadioKind.Wifi ? _dryWifiOn : _dryBluetoothOn;
            if (dryBefore == on)
            {
                _logInfo(action + " already=true");
                _notify(alreadyNotify);
                Record(successResult, true);
                return;
            }
            if (kind == RadioKind.Wifi) _dryWifiOn = on; else _dryBluetoothOn = on;
            _logInfo(action + " already=false");
            _notify(successNotify);
            Record(successResult, true);
            return;
        }

        RadioResult result;
        try { result = await _radios.SetAsync(kind, on, token).ConfigureAwait(false); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { result = new RadioResult(RadioOutcome.Failed, RadioPowerState.Unknown, ex.Message); }

        if (result.Outcome == RadioOutcome.Changed)
        {
            _logInfo(action + " already=false");
            _notify(successNotify);
            Record(successResult, true);
            return;
        }
        if (result.Outcome == RadioOutcome.AlreadyInState)
        {
            _logInfo(action + " already=true");
            _notify(alreadyNotify);
            Record(successResult, true);
            return;
        }

        var (reason, notify) = result.Outcome switch
        {
            RadioOutcome.NotFound => ("not-found", "I couldn't find a " + name + " radio on this PC."),
            RadioOutcome.Disabled => ("disabled", name + " is disabled on this PC. Turn it on in Windows settings or with the hardware switch."),
            RadioOutcome.DeniedByUser => ("denied-by-user", RadioAccessDeniedMessage),
            RadioOutcome.DeniedBySystem => ("denied-by-system", "Windows is blocking radio access on this PC. Check Privacy > Radios in Windows settings."),
            RadioOutcome.Denied => ("denied", "Windows couldn't grant radio access."),
            RadioOutcome.ReadBackMismatch => ("read-back-mismatch", "I asked Windows to " + verb + ", but it's still " + RadioStateWord(result.State) + "."),
            RadioOutcome.UnknownState => ("unknown-state", "Windows didn't confirm the " + name + " state."),
            _ => ("failed", "I couldn't " + verb + ". Try again."),
        };
        _logWarn(action + "_FAILED reason=" + reason + DetailSuffix(result.Detail));
        _notify(notify);
        Record("Couldn't " + verb, false, result.Detail ?? reason);
    }

    private static string RadioStateWord(RadioPowerState state) => state switch
    {
        RadioPowerState.On => "on",
        RadioPowerState.Off => "off",
        RadioPowerState.Disabled => "disabled",
        _ => "unknown",
    };

    // ----- 0.53: default audio output: status, list and switch by friendly name (free; injectable IAudioOutputActions) -----

    private AudioOutputSnapshot ReadAudioOutputs()
    {
        if (_dryRun) return new AudioOutputSnapshot(true, DryRunAudioOutputs, _dryAudioOutputId);
        try
        {
            return _audioOutputs.Read() ?? AudioOutputSnapshot.ReadFailed("no audio output snapshot was returned");
        }
        catch (Exception ex)
        {
            return AudioOutputSnapshot.ReadFailed(ex.Message);
        }
    }

    private void ReportAudioOutputStatus()
    {
        if (_dryRun) DryRun("audioOutputStatus");
        var snapshot = ReadAudioOutputs();
        if (!snapshot.Success)
        {
            _logWarn("AUDIO_OUTPUT_STATUS_FAILED reason=read" + DetailSuffix(snapshot.Detail));
            _notify("I couldn't read the audio outputs.");
            Record("Couldn't read the audio output", false, snapshot.Detail);
            return;
        }
        if (snapshot.Devices.Count == 0)
        {
            _logWarn("AUDIO_OUTPUT_STATUS_FAILED reason=no-devices");
            _notify("I couldn't find any audio output devices.");
            Record("Couldn't read the audio output", false, "no audio output devices were found");
            return;
        }
        var active = snapshot.DefaultDevice;
        if (active is null)
        {
            _logWarn("AUDIO_OUTPUT_STATUS_FAILED reason=no-default");
            _notify("I couldn't tell which audio output is active.");
            Record("Couldn't read the audio output", false, "Windows didn't report a default audio output");
            return;
        }
        _logInfo("AUDIO_OUTPUT_STATUS devices=" + snapshot.Devices.Count + " default=" + snapshot.DefaultIndex);
        _notify("The active audio output is " + active.Name + ".");
        Record("Audio output: " + active.Name, true);
    }

    private void ListAudioOutputs()
    {
        if (_dryRun) DryRun("audioOutputList");
        var snapshot = ReadAudioOutputs();
        if (!snapshot.Success)
        {
            _logWarn("AUDIO_OUTPUT_LIST_FAILED reason=read" + DetailSuffix(snapshot.Detail));
            _notify("I couldn't read the audio outputs.");
            Record("Couldn't read the audio outputs", false, snapshot.Detail);
            return;
        }
        if (snapshot.Devices.Count == 0)
        {
            _logWarn("AUDIO_OUTPUT_LIST_FAILED reason=no-devices");
            _notify("I couldn't find any audio output devices.");
            Record("No audio outputs found", false, "no audio output devices were found");
            return;
        }
        var active = snapshot.DefaultDevice;
        var labels = snapshot.Devices.Select(device => device.Name + (IsSameDevice(device, active) ? " (active)" : string.Empty));
        var joined = string.Join(", ", labels);
        _logInfo("AUDIO_OUTPUT_LIST devices=" + snapshot.Devices.Count + " default=" + snapshot.DefaultIndex);
        _notify("Audio outputs: " + joined + ".");
        Record("Audio outputs: " + joined, true);
    }

    private void SwitchAudioOutput(SystemCommand command)
    {
        var query = VoiceCommandText.CleanRequestedTarget(command.AppTarget ?? string.Empty).Trim();
        if (_dryRun) DryRun("audioOutputSet");
        var snapshot = ReadAudioOutputs();
        if (!snapshot.Success)
        {
            _logWarn("AUDIO_OUTPUT_SWITCH_FAILED reason=read" + DetailSuffix(snapshot.Detail));
            _notify("I couldn't read the audio outputs.");
            Record("Couldn't switch audio output", false, snapshot.Detail);
            return;
        }
        if (snapshot.Devices.Count == 0)
        {
            _logWarn("AUDIO_OUTPUT_SWITCH_FAILED reason=no-devices");
            _notify("I couldn't find any audio output devices.");
            Record("Couldn't switch audio output", false, "no audio output devices were found");
            return;
        }

        var availableNames = string.Join(", ", snapshot.Devices.Select(device => device.Name));
        var match = AudioOutputMatcher.Match(query, snapshot.Devices);
        if (match.Kind == AudioOutputMatchKind.None || (match.Kind == AudioOutputMatchKind.Unique && match.Device is null))
        {
            _logWarn("AUDIO_OUTPUT_SWITCH_FAILED reason=no-match");
            _notify("I couldn't find an audio output matching \"" + query + "\". Available outputs: " + availableNames + ".");
            Record("Couldn't find that audio output", false, query);
            return;
        }
        if (match.Kind == AudioOutputMatchKind.Ambiguous || match.Device is null)
        {
            var candidateNames = string.Join(", ", match.Candidates.Select(device => device.Name));
            _logWarn("AUDIO_OUTPUT_SWITCH_FAILED reason=ambiguous candidates=" + match.Candidates.Count);
            _notify("More than one audio output matches \"" + query + "\": " + candidateNames + ". Try the full device name.");
            Record("Couldn't switch audio output", false, "ambiguous: " + match.Candidates.Count + " audio outputs matched");
            return;
        }

        var device = match.Device;
        if (IsSameDevice(device, snapshot.DefaultDevice))
        {
            _logInfo("AUDIO_OUTPUT_SWITCH matched=1 changed=false");
            _notify(device.Name + " is already the active audio output.");
            Record("Audio output: " + device.Name, true);
            return;
        }
        if (_dryRun)
        {
            _dryAudioOutputId = device.Id;
            _logInfo("AUDIO_OUTPUT_SWITCH matched=1 changed=true");
            _notify("Default audio output is now " + device.Name + ".");
            Record("Audio output: " + device.Name, true);
            return;
        }

        AudioOutputSwitchResult switchResult;
        try { switchResult = _audioOutputs.SetDefault(device.Id) ?? new AudioOutputSwitchResult(AudioOutputSwitchOutcome.Failed, "no switch result was returned"); }
        catch (Exception ex) { switchResult = new AudioOutputSwitchResult(AudioOutputSwitchOutcome.Failed, ex.Message); }

        switch (switchResult.Outcome)
        {
            case AudioOutputSwitchOutcome.Switched:
                _logInfo("AUDIO_OUTPUT_SWITCH matched=1 changed=true");
                _notify("Default audio output is now " + device.Name + ".");
                Record("Audio output: " + device.Name, true);
                return;
            case AudioOutputSwitchOutcome.ReadBackMismatch:
                _logWarn("AUDIO_OUTPUT_SWITCH_FAILED reason=read-back-mismatch");
                _notify("I asked Windows to switch to " + device.Name + ", but the active audio output didn't change.");
                Record("Couldn't switch audio output", false, switchResult.Detail ?? "read-back mismatch");
                return;
            case AudioOutputSwitchOutcome.Unsupported:
                _logWarn("AUDIO_OUTPUT_SWITCH_FAILED reason=unsupported" + DetailSuffix(switchResult.Detail));
                _notify("Windows didn't let me change the default audio output.");
                Record("Couldn't switch audio output", false, switchResult.Detail ?? "unsupported");
                return;
            default:
                _logWarn("AUDIO_OUTPUT_SWITCH_FAILED reason=failed" + DetailSuffix(switchResult.Detail));
                _notify("I couldn't switch the audio output to " + device.Name + ".");
                Record("Couldn't switch audio output", false, switchResult.Detail ?? "failed");
                return;
        }
    }

    private static bool IsSameDevice(AudioOutputDevice? candidate, AudioOutputDevice? other) =>
        candidate is not null && other is not null && string.Equals(candidate.Id, other.Id, StringComparison.OrdinalIgnoreCase);

    private static string DetailSuffix(string? detail) =>
        string.IsNullOrWhiteSpace(detail) ? string.Empty : " detail=" + Clip(detail);

    // ----- media -----

    private void ExecuteMedia(SystemCommand command)
    {
        var (key, dryAction, logName, notify, result) = command.Kind switch
        {
            SystemCommandKind.MediaNext => (MediaKey.Next, "mediaNext", "MEDIA_NEXT", "Next track", "Next track"),
            SystemCommandKind.MediaPrevious => (MediaKey.Previous, "mediaPrevious", "MEDIA_PREVIOUS", "Previous track", "Previous track"),
            SystemCommandKind.MediaStop => (MediaKey.Stop, "mediaStop", "MEDIA_STOP", "Stopped media", "Stopped media"),
            _ => (MediaKey.PlayPause, "mediaPlayPause", "MEDIA_PLAYPAUSE", "Play/pause", "Play/pause"),
        };

        if (_dryRun)
        {
            DryRun(dryAction);
        }
        else if (!_actions.SendMediaKey(key))
        {
            Fail(dryAction, "the media key could not be sent", "I couldn't send the media key.");
            return;
        }
        _logInfo(logName);
        _notify(notify);
        Record(result, true);
    }

    private async Task ExecuteMediaAppAsync(SystemCommand command, CancellationToken token)
    {
        var target = (command.AppTarget ?? string.Empty).Trim();
        var action = command.Pause ? "pauseMediaApp" : "playMediaApp";
        if (target.Length == 0)
        {
            Fail(action, "no app name was given", "Say the name of the app to play, for example play Spotify.");
            return;
        }

        var mapped = _catalog?.Resolve(target);
        var windows = _enumerateWindows();
        var match = FindRunningForMedia(windows, target, mapped, out var candidates);
        string display;
        var alreadyRunning = match.Kind == RunningAppMatchKind.Match && match.App is not null;
        if (match.Kind == RunningAppMatchKind.Ambiguous)
        {
            _logWarn("MEDIA_APP_AMBIGUOUS " + target + ": " + candidates);
            _notify("I found more than one running app matching " + target + ". Say the full app name.");
            Record("Couldn't tell which running app to play", false, candidates);
            return;
        }
        if (alreadyRunning)
        {
            display = match.App!.DisplayName;
            if (!_focusMatch(match))
            {
                _logWarn("MEDIA_APP_FOCUS_FAILED " + display);
                _notify("I found " + display + " running but couldn't switch to it.");
                Record("Couldn't switch to " + display, false, "The app window could not be focused.");
                return;
            }
        }
        else
        {
            var launched = false;
            string? launchError = null;
            display = mapped?.Name ?? target;
            if (mapped is not null)
            {
                launched = _openMappedApp(mapped);
                if (!launched) launchError = "The configured app could not be opened.";
            }
            if (!launched)
            {
                var fallback = _openFallbackApp(target);
                if (fallback.Ok)
                {
                    launched = true;
                    display = string.IsNullOrWhiteSpace(fallback.MatchedName) ? target : fallback.MatchedName;
                }
                else
                {
                    launchError ??= fallback.Error;
                }
            }
            if (!launched)
            {
                _logWarn("MEDIA_APP_NOT_FOUND " + target + (launchError is null ? string.Empty : ": " + Clip(launchError)));
                _notify("I couldn't find " + target + " to play. I didn't send a media key.");
                Record("Couldn't find " + target, false, launchError ?? "The app could not be resolved.");
                return;
            }
        }

        if (!await WaitForMediaAppReadyAsync(target, mapped, display, token).ConfigureAwait(false))
        {
            _logWarn("MEDIA_APP_NOT_READY " + display);
            _notify("I opened " + display + " but it wasn't ready. I didn't send a media key.");
            Record("Couldn't play " + display, false, "The app window did not appear in time.");
            return;
        }

        var logName = (command.Pause ? "PAUSE_MEDIA " : "PLAY_MEDIA ") + display;
        _logInfo(logName);
        if (_dryRun)
        {
            DryRun("mediaPlayPause");
        }
        else if (!_actions.SendMediaKey(MediaKey.PlayPause))
        {
            Fail("mediaPlayPause", "the media key could not be sent", "I couldn't send the media key.");
            return;
        }
        _logInfo("MEDIA_PLAYPAUSE");
        var verb = command.Pause ? "Pause" : "Play";
        _notify((command.Pause ? "Pausing " : "Playing ") + display);
        Record(verb + " " + display + " (media)", true);
    }

    private static RunningAppMatch FindRunningForMedia(IReadOnlyList<RunningAppWindow> windows, string target, AppEntry? mapped, out string? candidates)
    {
        candidates = null;
        if (windows.Count == 0) return RunningAppMatch.NoMatch;
        var names = new List<string> { target };
        if (mapped is not null)
        {
            names.Add(mapped.Name);
            names.AddRange(mapped.Aliases);
            names.AddRange(mapped.ProcessNames.Select(RunningAppCatalog.CleanProcessName));
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        RunningAppMatch? ambiguous = null;
        foreach (var name in names)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            if (!seen.Add(VoiceCommandText.Normalize(name))) continue;
            var match = RunningAppCatalog.Find(windows, name);
            if (match.Kind == RunningAppMatchKind.Match) return match;
            if (match.Kind == RunningAppMatchKind.Ambiguous) ambiguous ??= match;
        }
        if (ambiguous is not null)
        {
            candidates = string.Join(", ", (ambiguous.Candidates ?? Array.Empty<RunningApp>()).Select(app => app.DisplayName));
            return ambiguous;
        }
        return RunningAppMatch.NoMatch;
    }

    private async Task<bool> WaitForMediaAppReadyAsync(string target, AppEntry? mapped, string display, CancellationToken token)
    {
        var names = new List<string> { target, display };
        if (mapped is not null)
        {
            names.Add(mapped.Name);
            names.AddRange(mapped.Aliases);
            names.AddRange(mapped.ProcessNames.Select(RunningAppCatalog.CleanProcessName));
        }
        var deadline = DateTime.UtcNow + _mediaReadyTimeout;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var windows = _enumerateWindows();
            foreach (var name in names)
            {
                if (string.IsNullOrWhiteSpace(name)) continue;
                if (RunningAppCatalog.Find(windows, name).Kind == RunningAppMatchKind.Match) return true;
            }
            if (DateTime.UtcNow >= deadline) return false;
            await Task.Delay(_mediaReadyPollInterval, token).ConfigureAwait(false);
        }
    }

    // ----- volume (default output device) -----

    private void AdjustVolume(int deltaPercent, string dryAction)
    {
        if (_dryRun)
        {
            _dryVolumePercent = Math.Clamp(_dryVolumePercent + deltaPercent, 0, 100);
            DryRun(dryAction);
            var simulated = _dryVolumePercent;
            _logInfo(deltaPercent > 0 ? "VOLUME_UP " + simulated : "VOLUME_DOWN " + simulated);
            _notify("Volume " + simulated + "%");
            Record("Volume " + simulated + "%", true);
            return;
        }

        if (!_actions.TryAdjustVolume(deltaPercent, out var percent))
        {
            Fail(dryAction, "Core Audio default output is unavailable", "I couldn't change the volume. Check that an output device is connected.");
            return;
        }
        percent = Math.Clamp(percent, 0, 100);
        _logInfo((deltaPercent > 0 ? "VOLUME_UP " : "VOLUME_DOWN ") + percent);
        _notify("Volume " + percent + "%");
        Record("Volume " + percent + "%", true);
    }

    private void SetVolumeExact(int requestedPercent)
    {
        var percent = Math.Clamp(requestedPercent, 0, 100);
        var dryAction = "volumeSet:" + percent;
        if (_dryRun)
        {
            _dryVolumePercent = percent;
            DryRun(dryAction);
        }
        else if (!_actions.TrySetVolume(percent))
        {
            Fail(dryAction, "Core Audio default output is unavailable", "I couldn't set the volume. Check that an output device is connected.");
            return;
        }
        _logInfo("VOLUME_SET " + percent);
        _notify("Volume " + percent + "%");
        Record("Volume " + percent + "%", true);
    }

    private void SetMute(bool muted)
    {
        var action = muted ? "mute" : "unmute";
        if (_dryRun)
        {
            _dryMuted = muted;
            DryRun(action);
        }
        else if (!_actions.TrySetMute(muted))
        {
            Fail(action, "Core Audio default output is unavailable", "I couldn't " + (muted ? "mute" : "unmute") + " the volume. Check that an output device is connected.");
            return;
        }
        _logInfo(muted ? "VOLUME_MUTE" : "VOLUME_UNMUTE");
        _notify(muted ? "Muted" : "Unmuted");
        Record(muted ? "Muted" : "Unmuted", true);
    }

    /// <summary>
    /// 0.51 free read-only volume status. Reads the default output device through the existing ISystemActions seam
    /// (never changes anything). Notify/history: unmuted "Volume is 42%." / "Volume 42%"; muted "Volume is muted (42%)."
    /// / "Volume muted (42%)". Metadata only: VOLUME_STATUS percent=42 muted=True|False; failure VOLUME_STATUS_FAILED,
    /// "I couldn't read the volume." and a failed history entry. Dry run never calls Core Audio: it reports the
    /// executor's simulated state (fresh executor: 50%, unmuted), logs SYSTEM_ACTION_DRY_RUN: action=volumeStatus and
    /// the same VOLUME_STATUS metadata.
    /// </summary>
    private void ReportVolumeStatus()
    {
        if (_dryRun)
        {
            DryRun("volumeStatus");
            ReportVolumeState(Math.Clamp(_dryVolumePercent, 0, 100), _dryMuted);
            return;
        }

        if (!_actions.TryReadVolume(out var state))
        {
            _logWarn("VOLUME_STATUS_FAILED");
            _notify("I couldn't read the volume.");
            Record("Couldn't read the volume", false, null);
            return;
        }
        ReportVolumeState(Math.Clamp(state.Percent, 0, 100), state.Muted);
    }

    private void ReportVolumeState(int percent, bool muted)
    {
        _logInfo("VOLUME_STATUS percent=" + percent + " muted=" + (muted ? "True" : "False"));
        if (muted)
        {
            var mutedMessage = "Volume is muted (" + percent + "%).";
            _notify(mutedMessage);
            Record("Volume muted (" + percent + "%)", true);
        }
        else
        {
            var message = "Volume is " + percent + "%.";
            _notify(message);
            Record("Volume " + percent + "%", true);
        }
    }

    // ----- per-app volume & mute (0.53; Windows Core Audio sessions; free) -----

    private const int AppVolumeStep = 10;

    /// <summary>
    /// 0.53 per-app volume/mute over Windows Core Audio sessions. Resolves the spoken app to every non-expired
    /// render session of that app (multi-session aware), applies to each session, then RE-READS the sessions and
    /// reports the actual values/muted state. "all audio"/"everything" applies to every render session and falls
    /// back to the existing master-volume path when there are no sessions. Dry run works only on in-memory
    /// simulated sessions and never touches Core Audio; only app name + volume/muted state are logged (never
    /// session identifiers, display names from arbitrary sources, paths or transcripts).
    /// </summary>
    private void ExecuteAppAudio(SystemCommand command)
    {
        var kind = command.Kind;
        var action = AppAudioActionName(kind);
        var logName = AppAudioLogName(kind);

        if (!TryReadAppSessions(out var sessions))
        {
            if (command.AllAudio) { FallBackToSystemVolume(command, "read-failed"); return; }
            _logWarn("APP_VOLUME_FAILED action=" + action + " app=" + AppAudioLogValue(command.AppTarget) + " reason=read");
            _notify("I couldn't read the app audio sessions.");
            Record("Couldn't read app audio sessions", false, "Core Audio audio sessions are unavailable.");
            return;
        }

        AppAudioMatch match;
        if (command.AllAudio)
        {
            if (sessions.Count == 0)
            {
                // Explicit "all audio"/"everything" with no app sessions: use the regular master output volume.
                FallBackToSystemVolume(command, "no-sessions");
                return;
            }
            match = AppAudioMatch.ForAll(sessions);
        }
        else
        {
            var target = (command.AppTarget ?? string.Empty).Trim();
            if (target.Length == 0)
            {
                FailAppAudio(action, "unknown", "no-target", "Say the name of an app, or \"all audio\".", "Couldn't tell which app to change", "No app name was given.");
                return;
            }
            AppEntry? mapped = null;
            try { mapped = _catalog?.Resolve(target); }
            catch (Exception ex) when (AppAudioExceptions.IsRecoverable(ex)) { }
            match = AppAudioMatcher.Find(sessions, target, mapped);
            if (match.Kind == AppAudioMatchKind.None)
            {
                _logWarn("APP_VOLUME_NO_SESSION app=" + AppAudioLogValue(target));
                _notify("I couldn't find an audio session for " + target + ". It may not be playing audio right now.");
                Record("No audio session for " + target, false, "No active audio session matched.");
                return;
            }
            if (match.Kind == AppAudioMatchKind.Ambiguous)
            {
                var candidates = string.Join(", ", match.Candidates ?? Array.Empty<string>());
                _logWarn("APP_VOLUME_AMBIGUOUS app=" + AppAudioLogValue(target) + " candidates=" + candidates);
                _notify("I found more than one app with an audio session matching " + target + ". Say the full app name.");
                Record("Couldn't tell which app to change", false, candidates.Length == 0 ? "More than one app matched." : candidates);
                return;
            }
        }

        var display = match.DisplayName;
        var matched = match.Sessions ?? Array.Empty<AppAudioSession>();

        if (kind == SystemCommandKind.AppVolumeStatus)
        {
            if (_dryRun) DryRun("appVolumeStatus");
            var statusReadings = AppAudioText.FromSessions(matched);
            LogAppAudioOutcome("APP_VOLUME_STATUS", display, statusReadings, 0);
            _notify(AppAudioText.NotifySummary(display, statusReadings));
            Record(AppAudioText.HistorySummary(display, statusReadings), true);
            return;
        }

        int? requestedPercent = kind == SystemCommandKind.AppSetVolume ? Math.Clamp(command.Value, 0, 100) : null;
        bool? requestedMute = kind switch
        {
            SystemCommandKind.AppMute => true,
            SystemCommandKind.AppUnmute => false,
            _ => null,
        };
        var delta = kind switch
        {
            SystemCommandKind.AppVolumeUp => AppVolumeStep,
            SystemCommandKind.AppVolumeDown => -AppVolumeStep,
            _ => 0,
        };

        if (_dryRun)
        {
            DryRun(kind switch
            {
                SystemCommandKind.AppMute => "appMute",
                SystemCommandKind.AppUnmute => "appUnmute",
                SystemCommandKind.AppVolumeUp => "appVolumeUp",
                SystemCommandKind.AppVolumeDown => "appVolumeDown",
                _ => "appVolumeSet:" + requestedPercent,
            });
        }

        var succeeded = new HashSet<string>(StringComparer.Ordinal);
        var attempted = 0;
        foreach (var session in matched)
        {
            attempted++;
            bool ok;
            if (_dryRun)
            {
                ok = ApplyDryAppSession(session.Key, requestedPercent, requestedMute, delta);
            }
            else if (requestedMute is { } mute)
            {
                ok = TrySetAppMute(session.Key, mute);
            }
            else
            {
                var newPercent = requestedPercent ?? Math.Clamp(session.Percent + delta, 0, 100);
                ok = TrySetAppVolume(session.Key, newPercent);
            }
            if (ok) succeeded.Add(session.Key);
        }

        if (succeeded.Count == 0)
        {
            var failureNotify = kind switch
            {
                SystemCommandKind.AppMute => "I couldn't mute " + display + ". The audio session may have closed.",
                SystemCommandKind.AppUnmute => "I couldn't unmute " + display + ". The audio session may have closed.",
                _ => "I couldn't change " + display + " volume. The audio session may have closed.",
            };
            var failureResult = kind switch
            {
                SystemCommandKind.AppMute => "Couldn't mute " + display,
                SystemCommandKind.AppUnmute => "Couldn't unmute " + display,
                _ => "Couldn't change " + display + " volume",
            };
            FailAppAudio(action, display, "set-failed", failureNotify, failureResult, "The audio session could not be changed.");
            return;
        }

        // Report the actual read-back state, never just the requested value.
        if (!TryReadAppSessions(out var after))
        {
            ReportAppAudioReadBackFailed(display);
            return;
        }
        var afterByKey = new Dictionary<string, AppAudioSession>(StringComparer.Ordinal);
        foreach (var session in after) afterByKey[session.Key] = session;
        var readBack = new List<AppAudioSession>();
        foreach (var session in matched)
        {
            if (succeeded.Contains(session.Key) && afterByKey.TryGetValue(session.Key, out var fresh)) readBack.Add(fresh);
        }
        if (readBack.Count == 0)
        {
            ReportAppAudioReadBackFailed(display);
            return;
        }

        var unread = succeeded.Count - readBack.Count;
        var failed = attempted - succeeded.Count;
        var readings = AppAudioText.FromSessions(readBack);
        LogAppAudioOutcome(logName, display, readings, failed + unread);
        var notifySummary = AppAudioText.NotifySummary(display, readings);
        var historySummary = AppAudioText.HistorySummary(display, readings);
        if (failed + unread > 0)
        {
            _notify(notifySummary + AppAudioText.PartialNote);
            Record(historySummary, false, (failed + unread) + " of " + attempted + " audio sessions could not be changed.");
        }
        else
        {
            _notify(notifySummary);
            Record(historySummary, true);
        }
    }

    /// <summary>Explicit all-audio fallback when no render sessions exist (or sessions cannot be inspected): reuse the existing master volume commands.</summary>
    private void FallBackToSystemVolume(SystemCommand command, string reason)
    {
        _logInfo("APP_VOLUME_ALL_FALLBACK reason=" + reason);
        switch (command.Kind)
        {
            case SystemCommandKind.AppMute: SetMute(true); break;
            case SystemCommandKind.AppUnmute: SetMute(false); break;
            case SystemCommandKind.AppSetVolume: SetVolumeExact(command.Value); break;
            case SystemCommandKind.AppVolumeUp: AdjustVolume(AppVolumeStep, "volumeUp"); break;
            case SystemCommandKind.AppVolumeDown: AdjustVolume(-AppVolumeStep, "volumeDown"); break;
            case SystemCommandKind.AppVolumeStatus: ReportVolumeStatus(); break;
        }
    }

    private void ReportAppAudioReadBackFailed(string display)
    {
        _logWarn("APP_VOLUME_READBACK_FAILED app=" + AppAudioLogValue(display));
        _notify("I changed " + display + ", but couldn't read the new state back.");
        Record("Couldn't confirm " + display + " volume", false, "Read-back failed after the change.");
    }

    private bool TryReadAppSessions(out IReadOnlyList<AppAudioSession> sessions)
    {
        if (_dryRun)
        {
            sessions = _dryAppSessions;
            return true;
        }
        try
        {
            if (_appAudio.TryReadSessions(out var read) && read is not null)
            {
                sessions = read;
                return true;
            }
        }
        catch (Exception ex) when (AppAudioExceptions.IsRecoverable(ex))
        {
            _logWarn("APP_VOLUME_READ_FAILED type=" + ex.GetType().Name);
        }
        sessions = Array.Empty<AppAudioSession>();
        return false;
    }

    private bool TrySetAppVolume(string sessionKey, int percent)
    {
        try { return _appAudio.TrySetVolume(sessionKey, Math.Clamp(percent, 0, 100)); }
        catch (Exception ex) when (AppAudioExceptions.IsRecoverable(ex)) { return false; }
    }

    private bool TrySetAppMute(string sessionKey, bool muted)
    {
        try { return _appAudio.TrySetMute(sessionKey, muted); }
        catch (Exception ex) when (AppAudioExceptions.IsRecoverable(ex)) { return false; }
    }

    private bool ApplyDryAppSession(string key, int? percent, bool? muted, int delta)
    {
        for (var index = 0; index < _dryAppSessions.Count; index++)
        {
            var session = _dryAppSessions[index];
            if (!string.Equals(session.Key, key, StringComparison.Ordinal)) continue;
            if (muted is { } mute) _dryAppSessions[index] = session with { Muted = mute };
            else if (percent is { } value) _dryAppSessions[index] = session with { Percent = Math.Clamp(value, 0, 100) };
            else _dryAppSessions[index] = session with { Percent = Math.Clamp(session.Percent + delta, 0, 100) };
            return true;
        }
        return false;
    }

    private void LogAppAudioOutcome(string logName, string display, IReadOnlyList<AppVolumeReading> readings, int failed)
    {
        _logInfo(logName + " app=" + AppAudioLogValue(display) + " sessions=" + readings.Count + " " +
                 AppAudioText.LogAttributes(readings) + (failed > 0 ? " failed=" + failed : string.Empty));
    }

    private void FailAppAudio(string action, string app, string reason, string notify, string recordResult, string detail)
    {
        _logWarn("APP_VOLUME_FAILED action=" + action + " app=" + AppAudioLogValue(app) + " reason=" + reason);
        _notify(notify);
        Record(recordResult, false, detail);
    }

    /// <summary>App name only, whitespace/control-free and bounded - never a path, session id or transcript.</summary>
    private static string AppAudioLogValue(string? value)
    {
        var safe = AppAudioText.SanitizeName(value);
        return safe.Length == 0 ? "unknown" : safe;
    }

    private static string AppAudioActionName(SystemCommandKind kind) => kind switch
    {
        SystemCommandKind.AppMute => "appMute",
        SystemCommandKind.AppUnmute => "appUnmute",
        SystemCommandKind.AppVolumeUp => "appVolumeUp",
        SystemCommandKind.AppVolumeDown => "appVolumeDown",
        SystemCommandKind.AppSetVolume => "appVolumeSet",
        _ => "appVolumeStatus",
    };

    private static string AppAudioLogName(SystemCommandKind kind) => kind switch
    {
        SystemCommandKind.AppMute => "APP_VOLUME_MUTE",
        SystemCommandKind.AppUnmute => "APP_VOLUME_UNMUTE",
        SystemCommandKind.AppVolumeUp => "APP_VOLUME_UP",
        SystemCommandKind.AppVolumeDown => "APP_VOLUME_DOWN",
        SystemCommandKind.AppSetVolume => "APP_VOLUME_SET",
        _ => "APP_VOLUME_STATUS",
    };

    // ----- power / system (always confirmed) -----

    private async Task ExecutePowerAsync(SystemCommand command, CancellationToken token)
    {
        var spec = command.Kind switch
        {
            SystemCommandKind.Sleep => new PowerSpec(
                "sleep", "Sleep this PC?", "Sleep puts this PC to sleep. Unsaved work may be lost.", "Sleep", false,
                "Waiting for confirmation to sleep this PC...", "SYSTEM_SLEEP", "Sleeping...", "Sleeping"),
            SystemCommandKind.Hibernate => new PowerSpec(
                "hibernate", "Hibernate this PC?", "Hibernating saves your work and turns the PC off. Unsaved work may be lost.", "Hibernate", false,
                "Waiting for confirmation to hibernate...", "SYSTEM_HIBERNATE", "Hibernating...", "Hibernating"),
            SystemCommandKind.SignOut => new PowerSpec(
                "signOut", "Sign out of this PC?", "Signing out closes your apps. Unsaved work may be lost.", "Sign out", true,
                "Waiting for confirmation to sign out...", "SYSTEM_SIGNOUT", "Signing out...", "Signing out"),
            SystemCommandKind.Restart => new PowerSpec(
                "restart", "Restart this PC?", "Restarting closes your apps and happens in 5 seconds. Say \"cancel shutdown\" to stop it. Unsaved work may be lost.", "Restart", true,
                "Waiting for confirmation to restart...", "SYSTEM_RESTART", "Restarting in 5 seconds...", "Restarting in 5 seconds"),
            _ => new PowerSpec(
                "shutdown", "Shut down this PC?", "Shutting down closes your apps and happens in 5 seconds. Say \"cancel shutdown\" to stop it. Unsaved work may be lost.", "Shut down", true,
                "Waiting for confirmation to shut down...", "SYSTEM_SHUTDOWN", "Shutting down in 5 seconds. Say cancel shutdown to stop it.", "Shutting down in 5 seconds"),
        };

        if (_confirm is null)
        {
            _logWarn("SYSTEM_ACTION_CANCELLED: action=" + spec.Action + "; reason=no-confirmation");
            _notify("I need confirmation before doing that.");
            Record("Not confirmed", false, "Confirmation is unavailable.");
            return;
        }

        _setState(AssistantState.Processing, spec.WaitingMessage);
        bool confirmed;
        try
        {
            confirmed = await _confirm(new SystemConfirmation(spec.Title, spec.Message, spec.ConfirmLabel, spec.Danger), token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            _logWarn("SYSTEM_ACTION_CANCELLED: action=" + spec.Action + "; reason=assistant-stop");
            throw;
        }
        catch (Exception ex)
        {
            _logWarn("CONFIRM_FAILED: " + ex.Message);
            confirmed = false;
        }

        if (!confirmed)
        {
            _logWarn("SYSTEM_ACTION_CANCELLED: action=" + spec.Action + "; reason=user-cancelled");
            _notify("Cancelled.");
            Record("Cancelled", true);
            return;
        }

        if (token.IsCancellationRequested)
        {
            _logWarn("SYSTEM_ACTION_CANCELLED: action=" + spec.Action + "; reason=assistant-stop");
            token.ThrowIfCancellationRequested();
        }

        if (_dryRun)
        {
            DryRun(spec.Action);
        }
        else
        {
            var ok = command.Kind switch
            {
                SystemCommandKind.Sleep => _actions.Sleep(),
                SystemCommandKind.Hibernate => _actions.Hibernate(),
                SystemCommandKind.SignOut => _actions.SignOut(),
                SystemCommandKind.Restart => _actions.Restart(),
                _ => _actions.ShutDown(),
            };
            if (!ok)
            {
                Fail(spec.Action, "Windows refused or failed the request", "I couldn't " + spec.ConfirmLabel.ToLowerInvariant() + " the PC.");
                return;
            }
        }

        _logInfo(spec.LogName);
        _notify(spec.Notify);
        Record(spec.Result, true);
    }

    private void CancelShutdown()
    {
        if (_dryRun)
        {
            DryRun("cancelShutdown");
        }
        else
        {
            // shutdown.exe /a reports "no shutdown in progress" as a non-zero exit; the user's intent (no shutdown)
            // is already true, so cancellation is acknowledged anyway.
            _actions.CancelShutdown();
        }
        _logInfo("SYSTEM_SHUTDOWN_CANCELLED");
        _notify("Shutdown cancelled.");
        Record("Shutdown cancelled", true);
    }

    // ----- screenshot suite: immediate active monitor, all monitors, clipboard, scheduled -----

    /// <summary>
    /// Immediate "take a screenshot": dry-run uses the existing direct dry-run path (never prompts); otherwise show
    /// the themed choice prompt (each screen / all monitors / ShareX / cancel) before capturing.
    /// </summary>
    private void TakeScreenshotInteractive(CancellationToken token)
    {
        var preferences = ReadScreenshotPreferences();
        if (_dryRun)
        {
            // Dry-run never prompts or launches: built-in keeps its existing dry-run path; provider=ShareX logs the
            // planned ShareX action (SHAREX_SCREENSHOT / SHAREX_SCREENSHOT_FAILED) instead of a built-in capture.
            if (preferences.UseShareX) ExecuteShareXScreenshot();
            else TakeScreenshot(allMonitors: false);
            return;
        }
        if (preferences.UseShareX)
        {
            ExecuteShareXScreenshot(); // 0.33: ShareX provider = direct launch, no built-in prompt/file
            return;
        }
        if (!preferences.AskWhatToCapture)
        {
            TakeScreenshot(allMonitors: false); // Ask off: immediate active-monitor capture, old behavior
            return;
        }

        IReadOnlyList<ScreenshotPromptScreen> screens;
        try { screens = _screenshotScreens() ?? Array.Empty<ScreenshotPromptScreen>(); }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or ExternalException)
        {
            Fail("screenshot", "the screen list could not be read: " + ex.Message, "I couldn't take a screenshot.");
            return;
        }
        if (screens.Count == 0)
        {
            Fail("screenshot", "no screens were reported", "I couldn't take a screenshot.");
            return;
        }

        string? sharexPath = null;
        try { sharexPath = _findShareX(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        var request = new ScreenshotPromptRequest(screens, !string.IsNullOrWhiteSpace(sharexPath), sharexPath, token);

        ScreenshotPromptChoice choice;
        try
        {
            choice = _screenshotPrompt(request) ?? ScreenshotPromptChoice.Cancelled;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            CancelledScreenshot();
            return;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or ThreadStateException)
        {
            Fail("screenshot", "the screenshot prompt failed: " + ex.Message, "I couldn't show the screenshot options.");
            return;
        }

        if (token.IsCancellationRequested) { CancelledScreenshot(); return; }

        switch (choice.Kind)
        {
            case ScreenshotPromptChoiceKind.Screen:
                CaptureSelectedScreen(choice.ScreenIndex, choice.CopyToClipboard);
                break;
            case ScreenshotPromptChoiceKind.AllMonitors:
                if (choice.CopyToClipboard) CopyAllMonitorsFromPrompt();
                else TakeScreenshot(allMonitors: true);
                break;
            case ScreenshotPromptChoiceKind.ShareX:
                OpenShareXForScreenshot();
                break;
            default:
                CancelledScreenshot();
                break;
        }
    }

    private void CancelledScreenshot()
    {
        _logInfo("SCREENSHOT_CANCELLED");
        _notify("Screenshot cancelled.");
        Record("Screenshot cancelled", true);
    }

    private void CopyAllMonitorsFromPrompt()
    {
        if (!_actions.CopyAllMonitorsScreenshotToClipboard())
        {
            Fail("screenshotClipboard", "the clipboard did not accept the image (it may be busy)", "I couldn't copy the screenshot to the clipboard. The clipboard may be busy.");
            return;
        }
        _logInfo("SCREENSHOT_CLIPBOARD monitors=all");
        _notify("Screenshot copied to clipboard.");
        Record("Screenshot copied to clipboard", true, "monitors=all");
    }

    private void CaptureSelectedScreen(int screenIndex, bool copyToClipboard)
    {
        // Re-read the screen list after the prompt so a stale chosen index never captures the wrong screen.
        IReadOnlyList<ScreenshotPromptScreen> current;
        try { current = _screenshotScreens() ?? Array.Empty<ScreenshotPromptScreen>(); }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or ExternalException)
        {
            Fail("screenshot", "the screen list could not be read: " + ex.Message, "I couldn't take a screenshot.");
            return;
        }
        if (screenIndex < 0 || screenIndex >= current.Count)
        {
            Fail("screenshot", "the chosen screen is no longer available (index=" + (screenIndex + 1) + ", screens=" + current.Count + ")",
                "That screen is no longer available. Try again.");
            return;
        }
        if (copyToClipboard)
        {
            if (!_actions.CopyScreenshotOfScreenToClipboard(screenIndex))
            {
                Fail("screenshotClipboard", "the clipboard did not accept the image (it may be busy)", "I couldn't copy the screenshot to the clipboard. The clipboard may be busy.");
                return;
            }
            _logInfo("SCREENSHOT_CLIPBOARD screen=" + (screenIndex + 1));
            _notify("Screenshot copied to clipboard.");
            Record("Screenshot copied to clipboard", true, "screen=" + (screenIndex + 1));
            return;
        }
        var path = _actions.SaveScreenshotOfScreen(screenIndex);
        if (string.IsNullOrWhiteSpace(path))
        {
            Fail("screenshot", "the screen could not be captured", "I couldn't take a screenshot.");
            return;
        }
        _logInfo("SCREENSHOT_SAVED screen=" + (screenIndex + 1) + " " + path);
        _notify("Screenshot saved to " + path);
        Record("Screenshot saved", true, path);
    }

    /// <summary>Direct "take a ShareX screenshot" (no prompt): fixed -RectangleRegion launch; never saves our own file.</summary>
    private void ExecuteShareXScreenshot()
    {
        if (_dryRun)
        {
            DryRun("sharexScreenshot");
            string? dryPath = null;
            try { dryPath = _findShareX(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
            if (string.IsNullOrWhiteSpace(dryPath))
            {
                ShareXWasNotFound();
                return;
            }
            _logInfo("SHAREX_SCREENSHOT path=" + dryPath);
            _notify(ShareXPlannedMessage);
            Record(ShareXPlannedResult, true);
            return;
        }
        OpenShareXForScreenshot();
    }

    private void OpenShareXForScreenshot()
    {
        string? path = null;
        try { path = _findShareX(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        if (string.IsNullOrWhiteSpace(path))
        {
            ShareXWasNotFound();
            return;
        }
        if (!_actions.LaunchShareXRegion(path, out var error))
        {
            _logWarn("SHAREX_SCREENSHOT_FAILED: " + Clip(error ?? "the ShareX launch failed"));
            _notify("I couldn't open ShareX.");
            Record("ShareX screenshot failed", false, error);
            return;
        }
        _logInfo("SHAREX_SCREENSHOT path=" + path);
        // Terminal hand-off wording: never leave "Opening ShareX..." as the last status/history result (0.46).
        _notify(ShareXOpenedMessage);
        Record(ShareXOpenedResult, true);
    }

    private void ShareXWasNotFound()
    {
        _logWarn("SHAREX_SCREENSHOT_FAILED: ShareX wasn't found");
        _notify("ShareX wasn't found. Install it or use the built-in screenshot.");
        Record("ShareX wasn't found", false, "ShareX executable was not detected");
    }

    private void TakeScreenshot(bool allMonitors)
    {
        var action = allMonitors ? "screenshotAllMonitors" : "screenshot";
        if (_dryRun)
        {
            DryRun(action);
            _logInfo(allMonitors ? "SCREENSHOT_ALL_MONITORS_DRY_RUN" : "SCREENSHOT_DRY_RUN");
            _notify(allMonitors ? "All-monitors screenshot captured (dry run)." : "Screenshot captured (dry run).");
            Record(allMonitors ? "All-monitors screenshot taken" : "Screenshot taken", true);
            return;
        }
        var path = allMonitors ? _actions.SaveScreenshotAllMonitors() : _actions.SaveScreenshot();
        if (string.IsNullOrWhiteSpace(path))
        {
            Fail(action, "the screen could not be captured", allMonitors ? "I couldn't take an all-monitors screenshot." : "I couldn't take a screenshot.");
            return;
        }
        if (allMonitors)
        {
            _logInfo("SCREENSHOT_SAVED monitors=all " + path);
            _notify("Screenshot saved to " + path);
            Record("Screenshot saved (all monitors)", true, path);
        }
        else
        {
            _logInfo("SCREENSHOT_SAVED " + path);
            _notify("Screenshot saved to " + path);
            Record("Screenshot saved", true, path);
        }
    }

    private void CopyScreenshotToClipboard()
    {
        if (_dryRun)
        {
            DryRun("screenshotClipboard");
            _logInfo("SCREENSHOT_CLIPBOARD_DRY_RUN");
            _notify("Screenshot copied to clipboard (dry run).");
            Record("Screenshot copied to clipboard", true);
            return;
        }
        if (!_actions.CopyScreenshotToClipboard())
        {
            Fail("screenshotClipboard", "the clipboard did not accept the image (it may be busy)", "I couldn't copy the screenshot to the clipboard. The clipboard may be busy.");
            return;
        }
        _logInfo("SCREENSHOT_CLIPBOARD");
        _notify("Screenshot copied to clipboard.");
        Record("Screenshot copied to clipboard", true);
    }

    private void ScheduleScreenshot(SystemCommand command)
    {
        var seconds = command.Value;
        if (seconds < 1 || seconds > 600)
        {
            Fail("screenshotSchedule", "delay " + seconds + " seconds is outside 1-600 seconds", "I can only schedule a screenshot between 1 second and 10 minutes.");
            return;
        }
        var delayWords = FormatDelay(seconds);
        var preferences = ReadScreenshotPreferences();
        if (preferences.UseShareX)
        {
            // 0.33 ShareX provider: delayed screenshots schedule ShareX's region capture instead of our own capture.
            string? sharexPath = null;
            try { sharexPath = _findShareX(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
            if (string.IsNullOrWhiteSpace(sharexPath))
            {
                if (_dryRun) DryRun("sharexScreenshotIn:" + seconds);
                ShareXWasNotFound(); // clear failure; never silently fall back to a built-in capture
                return;
            }
            if (_dryRun) DryRun("sharexScreenshotIn:" + seconds);
            var sharexResult = ScreenshotScheduler.Schedule(TimeSpan.FromSeconds(seconds), _dryRun, _notify, _logInfo, _logWarn,
                () => null, Record, OpenShareXForScreenshot);
            _logInfo("SCREENSHOT_SCHEDULED seconds=" + seconds + " provider=sharex" + (sharexResult.Replaced ? " replaced=true" : string.Empty));
            if (_dryRun) _logInfo("SHAREX_SCREENSHOT path=" + sharexPath); // planned action only; dry-run never launches
            if (sharexResult.Replaced)
            {
                _notify("Screenshot rescheduled for " + delayWords + ".");
                Record("Screenshot rescheduled for " + delayWords, true);
            }
            else
            {
                _notify("Screenshot in " + delayWords + "...");
                Record("Screenshot in " + delayWords, true);
            }
            return;
        }

        if (_dryRun) DryRun("screenshotIn:" + seconds);
        var result = ScreenshotScheduler.Schedule(TimeSpan.FromSeconds(seconds), _dryRun, _notify, _logInfo, _logWarn,
            () => _actions.SaveScreenshot(), Record);
        _logInfo("SCREENSHOT_SCHEDULED seconds=" + seconds + (result.Replaced ? " replaced=true" : string.Empty));
        if (result.Replaced)
        {
            _notify("Screenshot rescheduled for " + delayWords + ".");
            Record("Screenshot rescheduled for " + delayWords, true);
        }
        else
        {
            _notify("Screenshot in " + delayWords + "...");
            Record("Screenshot in " + delayWords, true);
        }
    }

    private void CancelScreenshot()
    {
        var hadPending = ScreenshotScheduler.Cancel(_logInfo, out _);
        if (hadPending)
        {
            if (_dryRun) DryRun("screenshotCancel");
            _notify("Screenshot cancelled.");
            Record("Screenshot cancelled", true);
        }
        else
        {
            _logInfo("SCREENSHOT_SCHEDULE_NONE");
            _notify("No screenshot is scheduled.");
            Record("No screenshot was scheduled", false);
        }
    }

    // ----- on-device screen reading (OCR; Pro-gated in VoiceAssistantService BEFORE this executor is reached) -----

    /// <summary>
    /// "Read this screen" / "copy text from this screen": choose a source (each monitor, or the window that was
    /// active before the picker), capture it to a temp PNG, run Windows OCR locally, then show the read-only result
    /// dialog (read) or copy the text to the clipboard (copy). Temporary images are always removed; logs and history
    /// carry counts and outcomes only (never recognized text). Dry-run skips the picker, capture, OCR, clipboard and
    /// dialogs entirely.
    /// </summary>
    private async Task ExecuteScreenReadAsync(bool copyToClipboard, CancellationToken token)
    {
        var mode = copyToClipboard ? "copy" : "read";
        if (_dryRun)
        {
            DryRun(copyToClipboard ? "screenReadCopy" : "screenRead");
            _logInfo("SCREEN_READ_DRY_RUN mode=" + mode);
            _notify(copyToClipboard ? ScreenReadMessages.DryRunCopyNotification : ScreenReadMessages.DryRunReadNotification);
            Record(copyToClipboard ? ScreenReadMessages.DryRunCopyResult : ScreenReadMessages.DryRunReadResult, true);
            return;
        }

        if (token.IsCancellationRequested)
        {
            ScreenReadCancelled("start");
            return;
        }

        IReadOnlyList<ScreenshotPromptScreen> screens;
        try
        {
            screens = _screenRead.Screens() ?? Array.Empty<ScreenshotPromptScreen>();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ScreenReadFailed("screens", "screen-list", ex.GetType().Name, ScreenReadMessages.ScreenListFailedNotification, ScreenReadMessages.ScreenListFailedResult, null);
            return;
        }

        // Snapshot the foreground window BEFORE the picker opens so "Active window" is never the picker itself.
        ActiveWindowSnapshot? activeWindow = null;
        try { activeWindow = _screenRead.ActiveWindow(); }
        catch (Exception) { activeWindow = null; }

        if (screens.Count == 0 && activeWindow is null)
        {
            ScreenReadFailed("source", "no-sources", null, ScreenReadMessages.NoSourcesNotification, ScreenReadMessages.NoSourcesResult, null);
            return;
        }

        var request = new ScreenReadPromptRequest(screens, activeWindow is not null, copyToClipboard, token);
        ScreenReadPromptChoice choice;
        try
        {
            choice = _screenRead.Prompt(request) ?? ScreenReadPromptChoice.Cancelled;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            ScreenReadCancelled("picker");
            return;
        }
        catch (Exception ex)
        {
            ScreenReadFailed("picker", "prompt-error", ex.GetType().Name, ScreenReadMessages.PromptFailedNotification, ScreenReadMessages.PromptFailedResult, null);
            return;
        }

        if (token.IsCancellationRequested || choice.Kind == ScreenReadPromptChoiceKind.Cancel)
        {
            ScreenReadCancelled("picker");
            return;
        }

        // Re-resolve against the current screen list (a display can change while the picker is open) before capturing.
        ScreenReadTarget? target;
        if (choice.Kind == ScreenReadPromptChoiceKind.Screen)
        {
            IReadOnlyList<ScreenshotPromptScreen> current;
            try
            {
                current = _screenRead.Screens() ?? Array.Empty<ScreenshotPromptScreen>();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                ScreenReadFailed("screens", "screen-list", ex.GetType().Name, ScreenReadMessages.ScreenListFailedNotification, ScreenReadMessages.ScreenListFailedResult, null);
                return;
            }
            if (!ScreenReadSourceResolver.TryResolve(choice, current, null, out target))
            {
                ScreenReadFailed("source", "screen-unavailable", null, ScreenReadMessages.ScreenUnavailableNotification, ScreenReadMessages.ScreenUnavailableResult, null);
                return;
            }
        }
        else if (!ScreenReadSourceResolver.TryResolve(choice, screens, activeWindow, out target))
        {
            ScreenReadFailed("source", "active-window-unavailable", null, ScreenReadMessages.ActiveWindowUnavailableNotification, ScreenReadMessages.ActiveWindowUnavailableResult, null);
            return;
        }

        // Put the user's pre-picker window back in front (so screen captures show what they were looking at and the
        // active-window capture is not occluded by Hex), then give the compositor a brief moment to repaint.
        if (activeWindow is not null)
        {
            try { _screenRead.RestoreForeground(activeWindow.Handle); }
            catch (Exception) { /* best-effort foreground restore */ }
        }
        if (_screenRead.PostPromptSettleDelay > TimeSpan.Zero)
        {
            try { await Task.Delay(_screenRead.PostPromptSettleDelay, token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                ScreenReadCancelled("settle");
                return;
            }
        }

        if (token.IsCancellationRequested)
        {
            ScreenReadCancelled("capture");
            return;
        }

        string? tempPath = null;
        try
        {
            try { tempPath = _screenRead.Capture(target); }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                ScreenReadCancelled("capture");
                return;
            }
            catch (Exception)
            {
                tempPath = null;
            }

            if (string.IsNullOrWhiteSpace(tempPath))
            {
                ScreenReadFailed("capture", "capture-failed", null, ScreenReadMessages.CaptureFailedNotification, ScreenReadMessages.CaptureFailedResult, target);
                return;
            }
            if (token.IsCancellationRequested)
            {
                ScreenReadCancelled("capture");
                return;
            }

            ScreenReadOcrResult ocr;
            try
            {
                ocr = await _screenRead.Ocr.RecognizeAsync(tempPath, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                ScreenReadCancelled("ocr");
                return;
            }
            catch (Exception ex)
            {
                ScreenReadFailed("ocr", "ocr-error", ex.GetType().Name, ScreenReadMessages.ReadFailedNotification, ScreenReadMessages.OcrFailedResult, target);
                return;
            }

            if (ocr is null) ocr = ScreenReadOcrResult.Failure(ScreenReadOcrStatus.Failed, "no-result");
            switch (ocr.Status)
            {
                case ScreenReadOcrStatus.Success:
                    break;
                case ScreenReadOcrStatus.NoText:
                    _logInfo("SCREEN_READ_NO_TEXT " + SourceMeta(target) + (ocr.Scaled ? " scaled=true" : string.Empty));
                    _notify(ScreenReadMessages.NoTextNotification);
                    Record(ScreenReadMessages.NoTextResult, false, SourceMeta(target));
                    return;
                case ScreenReadOcrStatus.LanguageUnavailable:
                    ScreenReadFailed("ocr", "language-unavailable", ocr.Detail, ScreenReadMessages.LanguageUnavailableNotification, ScreenReadMessages.LanguageUnavailableResult, target);
                    return;
                case ScreenReadOcrStatus.EngineUnavailable:
                    ScreenReadFailed("ocr", "ocr-unavailable", ocr.Detail, ScreenReadMessages.EngineUnavailableNotification, ScreenReadMessages.EngineUnavailableResult, target);
                    return;
                default:
                    ScreenReadFailed("ocr", "ocr-failed", ocr.Detail, ScreenReadMessages.ReadFailedNotification, ScreenReadMessages.OcrFailedResult, target);
                    return;
            }

            var text = ocr.Text ?? string.Empty;
            if (string.IsNullOrWhiteSpace(text))
            {
                _logInfo("SCREEN_READ_NO_TEXT " + SourceMeta(target));
                _notify(ScreenReadMessages.NoTextNotification);
                Record(ScreenReadMessages.NoTextResult, false, SourceMeta(target));
                return;
            }

            // Metadata only: source, line/character counts and scaling outcome. The recognized text is never logged.
            var meta = SourceMeta(target) + " lines=" + ScreenReadText.CountLines(text) + " chars=" + text.Length
                + (ocr.Scaled ? " scaled=true width=" + ocr.SourceWidth + " height=" + ocr.SourceHeight : string.Empty);
            _logInfo("SCREEN_READ_OCR_OK " + meta);

            if (copyToClipboard)
            {
                var copied = false;
                try { copied = _screenRead.CopyText(text); }
                catch (Exception) { copied = false; }
                if (!copied)
                {
                    ScreenReadFailed("clipboard", "clipboard-busy", null, ScreenReadMessages.ClipboardFailedNotification, ScreenReadMessages.ClipboardFailedResult, target);
                    return;
                }
                _logInfo("SCREEN_READ_COPIED " + meta);
                _notify(ScreenReadMessages.CopiedNotification);
                Record(ScreenReadMessages.CopyResult, true, meta);
                return;
            }

            ScreenReadDialogOutcome outcome;
            try
            {
                outcome = _screenRead.ShowResult(text, target.Label, token) ?? ScreenReadDialogOutcome.UnavailableDialog;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                ScreenReadCancelled("dialog");
                return;
            }
            catch (Exception ex)
            {
                ScreenReadFailed("dialog", "dialog-error", ex.GetType().Name, ScreenReadMessages.DialogUnavailableNotification, ScreenReadMessages.DialogUnavailableResult, target);
                return;
            }

            if (outcome.Cancelled)
            {
                ScreenReadCancelled("dialog");
                return;
            }
            if (!outcome.Shown)
            {
                ScreenReadFailed("dialog", "dialog-unavailable", null, ScreenReadMessages.DialogUnavailableNotification, ScreenReadMessages.DialogUnavailableResult, target);
                return;
            }

            var detail = meta + (outcome.Copied ? " copied=true" : string.Empty);
            _logInfo("SCREEN_READ_SHOWN " + detail);
            Record(ScreenReadMessages.ReadResult, true, detail);
            if (outcome.Copied) _notify(ScreenReadMessages.CopiedNotification);
        }
        finally
        {
            if (tempPath is not null)
            {
                var cleaned = false;
                try { cleaned = _screenRead.Cleanup(tempPath); }
                catch (Exception) { cleaned = false; }
                if (!cleaned) _logWarn("SCREEN_READ_TEMP_CLEANUP_FAILED");
            }
        }
    }

    private static string SourceMeta(ScreenReadTarget target) => "source=" + target.SourceTag;

    private void ScreenReadCancelled(string stage)
    {
        _logInfo("SCREEN_READ_CANCELLED stage=" + stage);
        _notify(ScreenReadMessages.CancelledNotification);
        Record(ScreenReadMessages.CancelledResult, true);
    }

    /// <summary>Logs and records one OCR failure with metadata only (stage, reason, source, short detail/exception type).</summary>
    private void ScreenReadFailed(string stage, string reason, string? detail, string notification, string result, ScreenReadTarget? target)
    {
        var log = "stage=" + stage + " reason=" + reason;
        if (target is not null) log += " " + SourceMeta(target);
        if (!string.IsNullOrWhiteSpace(detail)) log += " detail=" + Clip(detail);
        _logWarn("SCREEN_READ_FAILED " + log);
        _notify(notification);
        Record(result, false, log);
    }

    private void TurnOffScreen()
    {
        if (_dryRun)
        {
            DryRun("screenOff");
            _logInfo("SCREEN_OFF");
            _notify("Turning off the screen...");
            Record("Screen off", true);
            return;
        }
        if (!_actions.TurnOffScreen())
        {
            Fail("screenOff", "Windows refused the monitor-power request", "I couldn't turn off the screen.");
            return;
        }
        _logInfo("SCREEN_OFF");
        _notify("Turning off the screen...");
        Record("Screen off", true);
    }

    // ----- scheduled shutdown/restart (confirmed like immediate power; shutdown.exe /t N) -----

    private async Task ExecuteScheduledPowerAsync(SystemCommand command, CancellationToken token)
    {
        var restart = command.Kind == SystemCommandKind.RestartScheduled;
        var seconds = command.Value;
        var action = restart ? "restartScheduled" : "shutdownScheduled";
        if (seconds < 10 || seconds > 24 * 60 * 60)
        {
            Fail(action, "delay " + seconds + " seconds is outside 10 seconds to 24 hours",
                "I can only schedule a " + (restart ? "restart" : "shutdown") + " between 10 seconds and 24 hours.");
            return;
        }
        var delayWords = FormatDelay(seconds);
        var verb = restart ? "Restarting" : "Shutting down";
        var title = (restart ? "Restart in " : "Shut down in ") + delayWords + "?";
        var confirmLabel = (restart ? "Restart in " : "Shut down in ") + delayWords;
        var message = verb + " in " + delayWords + ". Say \"cancel shutdown\" to stop it. Unsaved work may be lost.";
        var notifyText = verb + " in " + delayWords + ". Say cancel shutdown to stop it.";
        var history = verb + " in " + delayWords;
        var logName = restart ? "SYSTEM_RESTART_SCHEDULED" : "SYSTEM_SHUTDOWN_SCHEDULED";
        var dryAction = (restart ? "restartScheduled:" : "shutdownScheduled:") + seconds;

        if (_confirm is null)
        {
            _logWarn("SYSTEM_ACTION_CANCELLED: action=" + action + "; reason=no-confirmation");
            _notify("I need confirmation before doing that.");
            Record("Not confirmed", false, "Confirmation is unavailable.");
            return;
        }

        _setState(AssistantState.Processing, "Waiting for confirmation to " + (restart ? "restart" : "shut down") + " in " + delayWords + "...");
        bool confirmed;
        try
        {
            confirmed = await _confirm(new SystemConfirmation(title, message, confirmLabel, true), token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            _logWarn("SYSTEM_ACTION_CANCELLED: action=" + action + "; reason=assistant-stop");
            throw;
        }
        catch (Exception ex)
        {
            _logWarn("CONFIRM_FAILED: " + ex.Message);
            confirmed = false;
        }

        if (!confirmed)
        {
            _logWarn("SYSTEM_ACTION_CANCELLED: action=" + action + "; reason=user-cancelled");
            _notify("Cancelled.");
            Record("Cancelled", true);
            return;
        }

        if (token.IsCancellationRequested)
        {
            _logWarn("SYSTEM_ACTION_CANCELLED: action=" + action + "; reason=assistant-stop");
            token.ThrowIfCancellationRequested();
        }

        if (_dryRun)
        {
            DryRun(dryAction);
        }
        else
        {
            var ok = restart ? _actions.ScheduleRestart(seconds) : _actions.ScheduleShutdown(seconds);
            if (!ok)
            {
                Fail(action, "Windows refused or failed the request", "I couldn't " + (restart ? "schedule the restart." : "schedule the shutdown."));
                return;
            }
        }

        _logInfo(logName + " seconds=" + seconds);
        _notify(notifyText);
        Record(history, true);
    }

    private static string FormatDelay(int seconds)
    {
        var total = Math.Max(0, seconds);
        var parts = new List<string>();
        var hours = total / 3600;
        var minutes = (total % 3600) / 60;
        var secs = total % 60;
        if (hours > 0) parts.Add(hours + (hours == 1 ? " hour" : " hours"));
        if (minutes > 0) parts.Add(minutes + (minutes == 1 ? " minute" : " minutes"));
        if (secs > 0) parts.Add(secs + (secs == 1 ? " second" : " seconds"));
        return parts.Count == 0 ? "0 seconds" : string.Join(", ", parts);
    }

    // ----- empty recycle bin (destructive -> themed confirmation) -----

    private async Task ExecuteEmptyRecycleBinAsync(CancellationToken token)
    {
        const string action = "emptyRecycleBin";
        if (_confirm is null)
        {
            _logWarn("SYSTEM_ACTION_CANCELLED: action=" + action + "; reason=no-confirmation");
            _notify("I need confirmation before doing that.");
            Record("Not confirmed", false, "Confirmation is unavailable.");
            return;
        }

        _setState(AssistantState.Processing, "Waiting for confirmation to empty the Recycle Bin...");
        bool confirmed;
        try
        {
            confirmed = await _confirm(new SystemConfirmation(
                "Empty Recycle Bin?",
                "This permanently deletes everything in the Recycle Bin. This can't be undone.",
                "Empty Recycle Bin",
                true), token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            _logWarn("SYSTEM_ACTION_CANCELLED: action=" + action + "; reason=assistant-stop");
            throw;
        }
        catch (Exception ex)
        {
            _logWarn("CONFIRM_FAILED: " + ex.Message);
            confirmed = false;
        }

        if (!confirmed)
        {
            _logWarn("SYSTEM_ACTION_CANCELLED: action=" + action + "; reason=user-cancelled");
            _notify("Cancelled.");
            Record("Cancelled", true);
            return;
        }

        if (token.IsCancellationRequested)
        {
            _logWarn("SYSTEM_ACTION_CANCELLED: action=" + action + "; reason=assistant-stop");
            token.ThrowIfCancellationRequested();
        }

        if (_dryRun)
        {
            DryRun(action);
        }
        else if (!_actions.EmptyRecycleBin())
        {
            Fail(action, "Windows could not empty the Recycle Bin", "I couldn't empty the Recycle Bin.");
            return;
        }
        _logInfo("EMPTY_RECYCLE_BIN");
        _notify("Recycle Bin emptied.");
        Record("Recycle Bin emptied", true);
    }

    // ----- Windows settings pages / common folders & tools (fixed whitelists) -----

    private void OpenSettingsPage(SystemCommand command)
    {
        var key = (command.Key ?? string.Empty).Trim();
        var uri = SystemCommandLocations.SettingsUri(key);
        if (uri is null || !string.Equals(uri, command.AppTarget, StringComparison.Ordinal) ||
            !SystemCommandLocations.SettingsLabels.TryGetValue(key, out var label))
        {
            Fail("openSettingsPage", "unknown or non-whitelisted settings page", "I couldn't open that settings page.");
            return;
        }
        // 0.53: "turn on night light" / "turn off focus assist" etc. have no public Windows toggle API. They are
        // parsed as OpenSettingsPage with ToggleIntent=true; say honestly that Settings is being opened, never that
        // the feature was switched. Explicit "open night light settings" keeps the normal "Opening ..." wording.
        var toggleMessage = string.Empty;
        var toggleIntent = command.ToggleIntent && TrySettingsToggleMessage(key, out toggleMessage);
        var openingMessage = toggleIntent ? toggleMessage : "Opening " + label + "...";
        if (toggleIntent) _logInfo("SETTINGS_TOGGLE_INTENT key=" + key);
        if (_dryRun)
        {
            DryRun("openSettingsPage:" + key);
            _logInfo("OPEN_SETTINGS_PAGE " + key);
            _notify(openingMessage);
            Record("Opened " + label, true);
            return;
        }
        if (!_actions.OpenTarget(uri))
        {
            Fail("openSettingsPage:" + key, "Windows refused to open " + uri, "I couldn't open " + label + ".");
            return;
        }
        _logInfo("OPEN_SETTINGS_PAGE " + key);
        _notify(openingMessage);
        Record("Opened " + label, true);
    }

    /// <summary>Honest wording for the two settings-only shortcuts; returns false for every other settings page.</summary>
    private static bool TrySettingsToggleMessage(string key, out string message)
    {
        message = key switch
        {
            "nightlight" => "Windows doesn't offer a direct Night light toggle, so I'm opening Night light settings — switch it there.",
            "focusassist" => "Windows doesn't offer a direct Focus assist or Do not disturb toggle, so I'm opening Focus assist and Do not disturb settings — switch it there.",
            _ => string.Empty,
        };
        return message.Length > 0;
    }

    private void OpenSystemFolder(SystemCommand command)
    {
        var key = (command.Key ?? string.Empty).Trim();
        if (!SystemCommandLocations.FolderLabels.TryGetValue(key, out var label))
        {
            Fail("openSystemFolder", "unknown system folder", "I couldn't open that folder.");
            return;
        }
        var target = SystemCommandLocations.ResolveFolderTarget(key);
        if (string.IsNullOrWhiteSpace(target))
        {
            Fail("openSystemFolder:" + key, "the folder location is unavailable", "I couldn't find " + label + ".");
            return;
        }
        if (_dryRun)
        {
            DryRun("openSystemFolder:" + key);
            _logInfo("OPEN_SYSTEM_FOLDER " + key);
            _notify("Opening " + label + "...");
            Record("Opened " + label, true);
            return;
        }
        if (!_actions.OpenTarget(target))
        {
            Fail("openSystemFolder:" + key, "Windows refused to open " + target, "I couldn't open " + label + ".");
            return;
        }
        _logInfo("OPEN_SYSTEM_FOLDER " + key);
        _notify("Opening " + label + "...");
        Record("Opened " + label, true);
    }

    // ----- read-only system info (never logs values; IP only logged as kind) -----

    private void ExecuteSystemInfo(SystemCommand command)
    {
        var kind = (command.Key ?? string.Empty).Trim().ToLowerInvariant();
        SystemInfoSnapshot snapshot;
        try
        {
            snapshot = _readSystemInfo();
        }
        catch (Exception ex)
        {
            _logWarn("SYSTEM_INFO_FAILED kind=" + kind + ": " + ex.Message);
            _notify("I couldn't read that system information.");
            Record("Couldn't read system information", false, ex.Message);
            return;
        }
        if (kind == "cpuusage" && snapshot.CpuUsagePercent is null)
        {
            // CPU usage needs two GetSystemTimes samples; only the cpuusage readout pays that ~250 ms cost.
            try { snapshot = snapshot with { CpuUsagePercent = SystemInfoProvider.ReadCpuUsagePercent() }; }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException) { }
        }
        var message = SystemInfoFormatter.Format(kind, snapshot, command.AppTarget);
        _logInfo("SYSTEM_INFO kind=" + kind); // metadata only: never logs the answer/IP/drive values
        _notify(message);
        Record(message, true);
    }

    // ----- window management: active foreground window or a named running app's best window -----

    private void ExecuteWindow(SystemCommand command)
    {
        var kind = command.Kind;
        var active = string.IsNullOrWhiteSpace(command.AppTarget);
        var target = (command.AppTarget ?? string.Empty).Trim();
        var dryAction = kind switch
        {
            SystemCommandKind.WindowMaximize => "windowMaximize",
            SystemCommandKind.WindowRestore => "windowRestore",
            SystemCommandKind.WindowSnapLeft => "windowSnapLeft",
            SystemCommandKind.WindowSnapRight => "windowSnapRight",
            SystemCommandKind.WindowMoveNextMonitor => "windowMoveNextMonitor",
            SystemCommandKind.WindowMovePreviousMonitor => "windowMovePreviousMonitor",
            SystemCommandKind.WindowCenter => "windowCenter",
            SystemCommandKind.WindowTopmostOn => "windowTopmostOn",
            SystemCommandKind.WindowTopmostOff => "windowTopmostOff",
            _ => "windowMoveMonitor:" + command.Value,
        };

        string display = active ? "the active window" : target;
        long hwnd = 0;
        if (!active)
        {
            var mapped = _catalog?.Resolve(target);
            var names = new List<string?> { target };
            if (mapped is not null)
            {
                names.Add(mapped.Name);
                names.AddRange(mapped.Aliases);
                names.AddRange(mapped.ProcessNames.Select(RunningAppCatalog.CleanProcessName));
            }
            var match = RunningAppCatalog.FindFirstMatch(_enumerateWindows(), names);
            if (match.Kind == RunningAppMatchKind.Ambiguous)
            {
                var candidates = string.Join(", ", (match.Candidates ?? Array.Empty<RunningApp>()).Select(a => a.DisplayName));
                _logWarn("WINDOW_AMBIGUOUS " + target + ": " + candidates);
                _notify("I found more than one running app matching " + target + ". Say the full app name.");
                Record("Couldn't tell which running app to change", false, candidates);
                return;
            }
            if (match.Kind != RunningAppMatchKind.Match || match.BestWindow is null || match.App is null)
            {
                _logInfo("WINDOW_NOT_RUNNING " + target);
                _notify(target + " doesn't appear to be running.");
                Record("Couldn't change " + target, false, "No matching running window was found.");
                return;
            }
            hwnd = match.BestWindow.Hwnd;
            display = match.App.DisplayName;
        }

        if (_dryRun)
        {
            DryRun(dryAction);
            ReportWindowSuccess(kind, display, active, kind == SystemCommandKind.WindowMoveMonitor ? command.Value : 0);
            return;
        }

        var monitorNumber = kind == SystemCommandKind.WindowMoveMonitor ? command.Value : (int?)null;
        SystemWindowManager.WindowOpResult result;
        if (active)
        {
            result = kind switch
            {
                SystemCommandKind.WindowMaximize => _windowManager.MaximizeActive(),
                SystemCommandKind.WindowRestore => _windowManager.RestoreActive(),
                SystemCommandKind.WindowSnapLeft => _windowManager.SnapActive(true),
                SystemCommandKind.WindowSnapRight => _windowManager.SnapActive(false),
                SystemCommandKind.WindowMoveNextMonitor => _windowManager.MoveActive(null, 1),
                SystemCommandKind.WindowMovePreviousMonitor => _windowManager.MoveActive(null, -1),
                SystemCommandKind.WindowCenter => _windowManager.CenterActive(),
                SystemCommandKind.WindowTopmostOn => _windowManager.TopmostActive(true),
                SystemCommandKind.WindowTopmostOff => _windowManager.TopmostActive(false),
                _ => _windowManager.MoveActive(monitorNumber, 1),
            };
        }
        else
        {
            result = kind switch
            {
                SystemCommandKind.WindowMaximize => _windowManager.MaximizeNamed(hwnd, display),
                SystemCommandKind.WindowRestore => _windowManager.RestoreNamed(hwnd, display),
                SystemCommandKind.WindowSnapLeft => _windowManager.SnapNamed(hwnd, display, true),
                SystemCommandKind.WindowSnapRight => _windowManager.SnapNamed(hwnd, display, false),
                SystemCommandKind.WindowMoveNextMonitor => _windowManager.MoveNamed(hwnd, display, null, 1),
                SystemCommandKind.WindowMovePreviousMonitor => _windowManager.MoveNamed(hwnd, display, null, -1),
                SystemCommandKind.WindowCenter => _windowManager.CenterNamed(hwnd, display),
                SystemCommandKind.WindowTopmostOn => _windowManager.TopmostNamed(hwnd, display, true),
                SystemCommandKind.WindowTopmostOff => _windowManager.TopmostNamed(hwnd, display, false),
                _ => _windowManager.MoveNamed(hwnd, display, monitorNumber, 1),
            };
        }

        var name = string.IsNullOrWhiteSpace(result.DisplayName) ? display : result.DisplayName;
        if (result.Outcome == SystemWindowManager.WindowOpOutcome.Success)
        {
            ReportWindowSuccess(kind, name, active, result.MonitorNumber);
            return;
        }

        var failLog = kind switch
        {
            SystemCommandKind.WindowMaximize => "WINDOW_MAXIMIZE_FAILED",
            SystemCommandKind.WindowRestore => "WINDOW_RESTORE_FAILED",
            SystemCommandKind.WindowSnapLeft => "WINDOW_SNAP_LEFT_FAILED",
            SystemCommandKind.WindowSnapRight => "WINDOW_SNAP_RIGHT_FAILED",
            SystemCommandKind.WindowCenter => "WINDOW_CENTER_FAILED",
            SystemCommandKind.WindowTopmostOn => "WINDOW_TOPMOST_ON_FAILED",
            SystemCommandKind.WindowTopmostOff => "WINDOW_TOPMOST_OFF_FAILED",
            _ => "WINDOW_MOVE_MONITOR_FAILED",
        };
        _logWarn(failLog + " " + name + ": " + (result.Detail ?? result.Outcome.ToString()));
        switch (result.Outcome)
        {
            case SystemWindowManager.WindowOpOutcome.MonitorNotFound:
                _notify(result.Detail ?? "I couldn't find that monitor.");
                Record("Couldn't move " + name + " to that monitor", false, result.Detail);
                break;
            case SystemWindowManager.WindowOpOutcome.NoTarget:
                _notify(result.Detail ?? "There is no active window to change.");
                Record("Couldn't change the active window", false, result.Detail);
                break;
            case SystemWindowManager.WindowOpOutcome.ShellTarget:
                _notify(result.Detail ?? "I can't change the desktop, taskbar or Start window.");
                Record("Couldn't change that window", false, result.Detail);
                break;
            default:
                if (kind is SystemCommandKind.WindowCenter or SystemCommandKind.WindowTopmostOn or SystemCommandKind.WindowTopmostOff)
                {
                    var verb = kind == SystemCommandKind.WindowCenter ? "centre" : kind == SystemCommandKind.WindowTopmostOn ? "pin" : "unpin";
                    _notify(active ? "I couldn't " + verb + " the active window." : "I found " + name + " but couldn't " + verb + " its window.");
                    Record("Couldn't " + verb + " " + name, false, result.Detail);
                }
                else
                {
                    _notify(active ? "I couldn't change the active window." : "I found " + name + " but couldn't change its window.");
                    Record("Couldn't change " + name, false, result.Detail);
                }
                break;
        }
    }

    private void ReportWindowSuccess(SystemCommandKind kind, string name, bool active, int monitorNumber)
    {
        var scope = active ? "active" : "running";
        switch (kind)
        {
            case SystemCommandKind.WindowMaximize:
                _logInfo("WINDOW_MAXIMIZE " + name + " (" + scope + ")");
                _notify("Maximized " + name + ".");
                Record("Maximized " + name + " (" + scope + ")", true);
                break;
            case SystemCommandKind.WindowRestore:
                _logInfo("WINDOW_RESTORE " + name + " (" + scope + ")");
                _notify("Restored " + name + ".");
                Record("Restored " + name + " (" + scope + ")", true);
                break;
            case SystemCommandKind.WindowSnapLeft:
            case SystemCommandKind.WindowSnapRight:
            {
                var side = kind == SystemCommandKind.WindowSnapLeft ? "left" : "right";
                _logInfo("WINDOW_SNAP_" + side.ToUpperInvariant() + " " + name + " (" + scope + ")");
                _notify("Snapped " + name + " " + side + ".");
                Record("Snapped " + name + " " + side + (active ? " (active)" : string.Empty), true);
                break;
            }
            case SystemCommandKind.WindowCenter:
                _logInfo("WINDOW_CENTER " + name + " (" + scope + ")");
                _notify("Centered " + name + ".");
                Record("Centered " + name + " (" + scope + ")", true);
                break;
            case SystemCommandKind.WindowTopmostOn:
                _logInfo("WINDOW_TOPMOST_ON " + name + " (" + scope + ")");
                _notify("Pinned " + name + " on top.");
                Record("Pinned " + name + " on top (" + scope + ")", true);
                break;
            case SystemCommandKind.WindowTopmostOff:
                _logInfo("WINDOW_TOPMOST_OFF " + name + " (" + scope + ")");
                _notify("Unpinned " + name + ".");
                Record("Unpinned " + name + " (" + scope + ")", true);
                break;
            default:
            {
                var where = monitorNumber > 0
                    ? "monitor " + monitorNumber
                    : (kind == SystemCommandKind.WindowMovePreviousMonitor ? "the previous monitor" : "the next monitor");
                _logInfo("WINDOW_MOVE_MONITOR " + name + " " + (monitorNumber > 0 ? "monitor=" + monitorNumber : where.Replace(' ', '_')) + " (" + scope + ")");
                _notify("Moved " + name + " to " + where + ".");
                Record("Moved " + name + " to " + where + (active ? " (active)" : string.Empty), true);
                break;
            }
        }
    }

    // ----- monitor brightness (DDC/CI; active monitor, optional all-monitors) -----

    private void AdjustBrightness(SystemCommand command, int direction)
    {
        var all = command.AllMonitors;
        var up = direction > 0;
        var dryAction = up ? (all ? "brightnessUpAll" : "brightnessUp") : (all ? "brightnessDownAll" : "brightnessDown");
        if (_dryRun)
        {
            DryRun(dryAction);
            _dryBrightnessPercent = Math.Clamp(_dryBrightnessPercent + direction * MonitorBrightnessService.StepPoints, 0, 100);
            ReportBrightnessSuccess(up ? BrightnessOperation.Up : BrightnessOperation.Down, new[] { _dryBrightnessPercent }, 0, all);
            return;
        }
        HandleBrightnessResult(up ? _brightnessService.Increase(all) : _brightnessService.Decrease(all), all);
    }

    private void SetBrightness(SystemCommand command)
    {
        var all = command.AllMonitors;
        var percent = Math.Clamp(command.Value, 0, 100);
        if (_dryRun)
        {
            DryRun((all ? "setBrightnessAll:" : "setBrightness:") + percent);
            _dryBrightnessPercent = percent;
            ReportBrightnessSuccess(BrightnessOperation.Set, new[] { percent }, 0, all);
            return;
        }
        HandleBrightnessResult(_brightnessService.Set(percent, all), all);
    }

    private void StatusBrightness(SystemCommand command)
    {
        var all = command.AllMonitors;
        if (_dryRun)
        {
            DryRun(all ? "brightnessStatusAll" : "brightnessStatus");
            ReportBrightnessSuccess(BrightnessOperation.Status, new[] { _dryBrightnessPercent }, 0, all);
            return;
        }
        HandleBrightnessResult(_brightnessService.Status(all), all);
    }

    private void HandleBrightnessResult(BrightnessResult result, bool all)
    {
        if (!result.Success)
        {
            var action = result.Operation switch
            {
                BrightnessOperation.Up => "brightnessUp",
                BrightnessOperation.Down => "brightnessDown",
                BrightnessOperation.Set => "setBrightness",
                _ => "brightnessStatus",
            };
            var message = result.FailureKind switch
            {
                "unsupported" => all ? "No monitors support brightness control." : "This monitor doesn't support brightness control.",
                "read" => "I couldn't read the brightness.",
                _ => "I couldn't change the brightness.",
            };
            _logWarn("BRIGHTNESS_FAILED: action=" + action + "; detail=" + Clip(result.Detail ?? result.FailureKind ?? "unknown"));
            _notify(message);
            Record(all ? "Couldn't change brightness on all monitors" : "Couldn't change the brightness", false, result.Detail);
            return;
        }
        ReportBrightnessSuccess(result.Operation, result.Levels, result.SkippedMonitors, all);
    }

    private void ReportBrightnessSuccess(BrightnessOperation operation, IReadOnlyList<int> levels, int skipped, bool all)
    {
        var levelTexts = levels.Select(v => v + "%").ToList();
        var joined = string.Join(", ", levelTexts);
        var first = (levels.Count > 0 ? levels[0] : 0) + "%";
        var logName = operation switch
        {
            BrightnessOperation.Up => "BRIGHTNESS_UP",
            BrightnessOperation.Down => "BRIGHTNESS_DOWN",
            BrightnessOperation.Set => "SET_BRIGHTNESS",
            _ => "BRIGHTNESS_STATUS",
        };
        var logValues = all ? string.Join(",", levels) : (levels.Count > 0 ? levels[0].ToString() : "0");
        _logInfo(logName + " value=" + logValues + (all ? " monitors=all" : string.Empty) + (skipped > 0 ? " skipped=" + skipped : string.Empty));

        var suffix = skipped > 0
            ? " " + skipped + (skipped == 1 ? " monitor doesn't" : " monitors don't") + " support brightness control."
            : string.Empty;

        if (operation == BrightnessOperation.Status)
        {
            var text = all ? "Brightness is " + joined + " on all monitors." : "Brightness is " + first + ".";
            _notify(text + suffix);
            Record(all ? "Brightness is " + joined + " on all monitors" : "Brightness is " + first, true);
            return;
        }

        if (all)
        {
            var prefix = operation switch
            {
                BrightnessOperation.Up => "Brightness up: ",
                BrightnessOperation.Down => "Brightness down: ",
                _ => "Brightness ",
            };
            _notify(prefix + joined + " on all monitors." + suffix);
            Record("Brightness " + joined + " on all monitors", true);
        }
        else
        {
            var prefix = operation switch
            {
                BrightnessOperation.Up => "Brightness up: ",
                BrightnessOperation.Down => "Brightness down: ",
                _ => "Brightness ",
            };
            _notify(prefix + first + ".");
            Record("Brightness " + first, true);
        }
    }

    private void Record(string result, bool success, string? detail = null) => _record(result, success, detail);

    private void DryRun(string action) => _logInfo("SYSTEM_ACTION_DRY_RUN: action=" + action);

    private void Fail(string action, string detail, string notify)
    {
        _logWarn("SYSTEM_ACTION_FAILED: action=" + action + "; detail=" + Clip(detail));
        _notify(notify);
        Record("System action failed", false, detail);
    }

    private static string Clip(string? text)
    {
        var value = (text ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
        return value.Length > 180 ? value[..177] + "..." : value;
    }

    private sealed record PowerSpec(
        string Action,
        string Title,
        string Message,
        string ConfirmLabel,
        bool Danger,
        string WaitingMessage,
        string LogName,
        string Notify,
        string Result);
}
