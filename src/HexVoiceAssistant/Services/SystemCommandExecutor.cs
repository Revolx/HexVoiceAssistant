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
    private int _dryVolumePercent = 50;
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
        TimeSpan? mediaReadyPollInterval = null)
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
                TakeScreenshot();
                break;
        }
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

    // ----- power / system (always confirmed) -----

    private async Task ExecutePowerAsync(SystemCommand command, CancellationToken token)
    {
        var spec = command.Kind switch
        {
            SystemCommandKind.Sleep => new PowerSpec(
                "sleep", "Sleep this PC?", "Sleep puts this PC to sleep. Unsaved work may be lost.", "Sleep", false,
                "Waiting for confirmation to sleep this PC...", "SYSTEM_SLEEP", "Sleeping...", "Sleeping"),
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

    private void TakeScreenshot()
    {
        if (_dryRun)
        {
            DryRun("screenshot");
            _logInfo("SCREENSHOT_DRY_RUN");
            _notify("Screenshot captured (dry run).");
            Record("Screenshot taken", true);
            return;
        }
        var path = _actions.SaveScreenshot();
        if (string.IsNullOrWhiteSpace(path))
        {
            Fail("screenshot", "the screen could not be captured", "I couldn't take a screenshot.");
            return;
        }
        _logInfo("SCREENSHOT_SAVED " + path);
        _notify("Screenshot saved to " + path);
        Record("Screenshot saved", true, path);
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
