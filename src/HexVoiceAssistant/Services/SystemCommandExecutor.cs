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
    private readonly ScreenReadDependencies _screenRead;
    private int _dryVolumePercent = 50;
    private int _dryBrightnessPercent = 50;
    private bool _dryMuted;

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
        _screenRead = screenRead ?? ScreenReadDependencies.Default;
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
        if (_dryRun)
        {
            DryRun("openSettingsPage:" + key);
            _logInfo("OPEN_SETTINGS_PAGE " + key);
            _notify("Opening " + label + "...");
            Record("Opened " + label, true);
            return;
        }
        if (!_actions.OpenTarget(uri))
        {
            Fail("openSettingsPage:" + key, "Windows refused to open " + uri, "I couldn't open " + label + ".");
            return;
        }
        _logInfo("OPEN_SETTINGS_PAGE " + key);
        _notify("Opening " + label + "...");
        Record("Opened " + label, true);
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
