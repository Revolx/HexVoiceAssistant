using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace HexVoiceAssistant;

internal sealed partial class MainForm
{
    public async Task<bool> ConfirmCloseAsync(string appName, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (IsDisposed)
        {
            completion.TrySetResult(false);
            return await completion.Task.ConfigureAwait(false);
        }

        try
        {
            BeginInvoke(new Action(() =>
            {
                if (IsDisposed)
                {
                    completion.TrySetResult(false);
                    return;
                }

                using var dialog = new ConfirmDialog(appName, _palette, cancellationToken);
                var result = Visible && WindowState != FormWindowState.Minimized
                    ? dialog.ShowDialog(this)
                    : dialog.ShowDialog();
                completion.TrySetResult(result == DialogResult.Yes);
            }));
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
            completion.TrySetResult(false);
        }

        return await completion.Task.ConfigureAwait(false);
    }

    /// <summary>Themed confirmation for sleep / sign out / restart / shut down (ConfirmActionDialog).</summary>
    public async Task<bool> ConfirmSystemActionAsync(SystemConfirmation confirmation, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (IsDisposed)
        {
            completion.TrySetResult(false);
            return await completion.Task.ConfigureAwait(false);
        }

        try
        {
            BeginInvoke(new Action(() =>
            {
                if (IsDisposed)
                {
                    completion.TrySetResult(false);
                    return;
                }

                using var dialog = new ConfirmActionDialog(
                    _palette, confirmation.Title, confirmation.Message, confirmation.ConfirmLabel, confirmation.Danger);
                var result = Visible && WindowState != FormWindowState.Minimized
                    ? dialog.ShowDialog(this)
                    : dialog.ShowDialog();
                completion.TrySetResult(result == DialogResult.OK);
            }));
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
            completion.TrySetResult(false);
        }

        return await completion.Task.ConfigureAwait(false);
    }

    // 0.55: tray restore state. TrayRestorePolicy holds the pure timing/decision rules (unit tested).
    private System.Windows.Forms.Timer? _trayActionTimer;
    private readonly Queue<(string Action, Action Work)> _pendingTrayActions = new();
    private int _trayActionFlyoutWaits;
    private System.Windows.Forms.Timer? _trayRestoreVerifyTimer;
    private int _trayRestoreAttempt;

    /// <summary>
    /// 0.55: brings the main window back from the tray. Runs on the UI thread, then verifies the result: visible,
    /// restored (not minimized) and, outside quiet tests, foreground + taskbar button. A failed verification is
    /// retried a few times on a short timer (TrayRestorePolicy) because restoring right as the flyout hides can race
    /// Windows' own activation change; every attempt/retry is logged (SHOW_FROM_TRAY_VERIFY / _RETRY / _GAVE_UP).
    /// Quiet test windows stay off-screen/without a taskbar button: state restoration runs identically, no focus is
    /// stolen.
    /// </summary>
    public void ShowFromTray()
    {
        if (IsDisposed || _exitRequested || _shutdownStarted) return;
        try
        {
            if (!IsHandleCreated) CreateHandle();
            if (InvokeRequired)
            {
                BeginInvoke(new Action(ShowFromTray));
                return;
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
            AppLog.Warn("SHOW_FROM_TRAY_FAILED: " + UiResilience.Describe(ex));
            return;
        }
        _trayRestoreAttempt = 0;
        StopTrayRestoreVerifyTimer();
        ShowFromTrayAttempt();
    }

    private void ShowFromTrayAttempt()
    {
        if (IsDisposed || _exitRequested || _shutdownStarted)
        {
            StopTrayRestoreVerifyTimer();
            return;
        }

        _trayRestoreAttempt++;
        var quiet = UiTestMode.Quiet;
        var wasHidden = !Visible;
        var before = WindowState;
        // Remember what the window should come back to: minimising a maximized window loses that state in
        // Windows' own restore path, and restoring from the tray used to force Normal unconditionally.
        var restoreTo = _lastNonMinimizedWindowState == FormWindowState.Maximized
            ? FormWindowState.Maximized
            : FormWindowState.Normal;

        try
        {
            // Quiet test windows are off-screen with no taskbar button; ShowInTaskbar/Activate would recreate the
            // handle, move the window on-screen and steal focus. State restoration still runs identically so the
            // quiet harness can drive tray / second-instance restore.
            if (!quiet) ShowInTaskbar = true;
            if (wasHidden) Show();
            if ((wasHidden || WindowState == FormWindowState.Minimized) && WindowState != restoreTo)
                WindowState = restoreTo;
            UiTiming.Log("tray-show wasHidden=" + wasHidden + " before=" + before + " after=" + WindowState + " restoreTo=" + restoreTo + " visible=" + Visible);
            if (!quiet && !ActivateTrayWindow())
                AppLog.Warn("SHOW_FROM_TRAY_ACTIVATE_RETRY: attempt=" + _trayRestoreAttempt + "; foreground=" + (NativeMethods.GetForegroundWindow() == Handle));
            AppLog.Info("SHOW_FROM_TRAY: wasHidden=" + wasHidden + "; before=" + before + "; after=" + WindowState + "; visible=" + Visible + "; quiet=" + quiet);
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            AppLog.Warn("SHOW_FROM_TRAY_FAILED: attempt=" + _trayRestoreAttempt + "; " + UiResilience.Describe(ex));
        }

        var snapshot = CaptureTrayRestoreSnapshot(quiet, restoreTo);
        var decision = TrayRestorePolicy.Evaluate(snapshot);
        AppLog.Info("SHOW_FROM_TRAY_VERIFY: " + TrayRestorePolicy.Describe(snapshot) + "; decision=" + decision);
        switch (decision)
        {
            case TrayRestorePolicy.TrayRestoreDecision.Satisfied:
                _trayRestoreAttempt = 0;
                return;
            case TrayRestorePolicy.TrayRestoreDecision.GiveUp:
                AppLog.Warn("SHOW_FROM_TRAY_GAVE_UP: " + TrayRestorePolicy.Describe(snapshot));
                _trayRestoreAttempt = 0;
                return;
            default:
                AppLog.Warn("SHOW_FROM_TRAY_RETRY: " + TrayRestorePolicy.Describe(snapshot) + "; next=" + decision + "; waitMs=" + TrayRestorePolicy.VerifyRetryDelayMs);
                ScheduleTrayRestoreVerify();
                return;
        }
    }

    /// <summary>
    /// 0.55: foreground activation that can survive the closing flyout's pending activation change. The first pass
    /// is the ordinary WinForms Activate/BringToFront/SetForegroundWindow; when another window still owns the
    /// foreground it attaches to that window's input thread (the documented SetForegroundWindow restriction
    /// workaround) and retries with ShowWindowAsync(SW_SHOW) + BringWindowToTop + SetForegroundWindow.
    /// </summary>
    private bool ActivateTrayWindow()
    {
        var handle = Handle;
        Activate();
        BringToFront();
        NativeMethods.SetForegroundWindow(handle);
        if (NativeMethods.GetForegroundWindow() == handle) return true;

        var current = NativeMethods.GetCurrentThreadId();
        var foreground = NativeMethods.GetForegroundWindow();
        var foregroundThread = foreground != IntPtr.Zero ? NativeMethods.GetWindowThreadProcessId(foreground, out _) : 0;
        var attached = false;
        try
        {
            if (foregroundThread != 0 && foregroundThread != current)
                attached = NativeMethods.AttachThreadInput(current, foregroundThread, true);
            NativeMethods.ShowWindowAsync(handle, NativeMethods.SwShow);
            NativeMethods.BringWindowToTop(handle);
            NativeMethods.SetForegroundWindow(handle);
            return NativeMethods.GetForegroundWindow() == handle;
        }
        finally
        {
            if (attached) NativeMethods.AttachThreadInput(current, foregroundThread, false);
        }
    }

    private TrayRestorePolicy.TrayRestoreSnapshot CaptureTrayRestoreSnapshot(bool quiet, FormWindowState desired)
    {
        var handle = IsHandleCreated ? Handle : IntPtr.Zero;
        var windowVisible = handle != IntPtr.Zero && NativeMethods.IsWindowVisible(handle);
        var foreground = handle != IntPtr.Zero && NativeMethods.GetForegroundWindow() == handle;
        return new TrayRestorePolicy.TrayRestoreSnapshot(
            Visible,
            WindowState == FormWindowState.Minimized,
            windowVisible,
            foreground,
            WindowState == desired,
            ShowInTaskbar,
            quiet,
            _trayRestoreAttempt);
    }

    private void ScheduleTrayRestoreVerify()
    {
        try
        {
            if (_trayRestoreVerifyTimer is null)
            {
                var timer = new System.Windows.Forms.Timer();
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    try { ShowFromTrayAttempt(); }
                    catch (Exception ex) when (UiResilience.IsNonFatal(ex)) { AppLog.Warn("SHOW_FROM_TRAY_RETRY_FAILED: " + UiResilience.Describe(ex)); }
                };
                _trayRestoreVerifyTimer = timer;
            }
            _trayRestoreVerifyTimer.Stop();
            _trayRestoreVerifyTimer.Interval = TrayRestorePolicy.VerifyRetryDelayMs;
            _trayRestoreVerifyTimer.Start();
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            AppLog.Warn("SHOW_FROM_TRAY_RETRY_FAILED: " + UiResilience.Describe(ex));
        }
    }

    private void StopTrayRestoreVerifyTimer()
    {
        try { _trayRestoreVerifyTimer?.Stop(); }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException) { }
    }

    /// <summary>
    /// 0.55 tray flyout actions. Page/open actions are queued and run from a short WinForms timer AFTER the flyout has
    /// fully hidden and its pending activation change has settled: the old native ToolStripItem handlers called
    /// ShowFromTray()/ShowPage() synchronously while the menu was closing, and 0.47's immediate BeginInvoke could still
    /// land in the same turn as the closing flyout and leave the window hidden or behind (process alive, no UI
    /// exception, Commands looked like it closed the app). Failures are logged as TRAY_ACTION_FAILED and never
    /// propagate out of the tray handler.
    /// </summary>
    private void OnTrayFlyoutActionRequested(string action)
    {
        AppLog.Info("TRAY_ACTION: action=" + action + "; page=" + _currentPageName);
        switch (action)
        {
            case "close":
                return;
            case "refresh":
                RefreshTrayFlyoutState();
                return;
            case "open":
                DeferTrayAction(action, () => RestoreTrayWindowAndPage(action, null));
                return;
            case "commands":
                DeferTrayAction(action, () => RestoreTrayWindowAndPage(action, "Commands"));
                return;
            case "settings":
                DeferTrayAction(action, () => RestoreTrayWindowAndPage(action, "Settings"));
                return;
            case "start":
                DeferTrayAsyncAction(action, () => StartAssistantAsync());
                return;
            case "stop":
                DeferTrayAsyncAction(action, () => StopAssistantAsync());
                return;
            case "update":
                DeferTrayAsyncAction(action, () => CheckForUpdatesAsync());
                return;
            case "exit":
                DeferTrayAction(action, () => { LogTrayActionDone(action, _currentPageName); ExitApplication(); });
                return;
            default:
                AppLog.Warn("TRAY_ACTION_UNKNOWN: action=" + action);
                return;
        }
    }

    /// <summary>
    /// 0.55: tray Open / Commands / Settings restore. The window is shown and verified first, then the page switch is
    /// guarded so a Commands failure cannot take down the tray handler. ShowPage logs PAGE_SWITCH_FAILED and recovers
    /// to the previous/Home page; this method adds the tray-specific COMMANDS_RESTORE_FAILED / TRAY_RESTORE_FAILED and
    /// re-verifies the window is visible either way, before TRAY_ACTION_DONE reports the actual page.
    /// </summary>
    private void RestoreTrayWindowAndPage(string action, string? page)
    {
        ShowFromTray();
        if (page is not null)
        {
            bool switched;
            try
            {
                switched = ShowPage(page);
            }
            catch (Exception ex) when (UiResilience.IsNonFatal(ex))
            {
                AppLog.Error("TRAY_RESTORE_FAILED: action=" + action + "; page=" + page + "; " + UiResilience.Describe(ex));
                switched = false;
            }
            if (!switched)
            {
                AppLog.Error(string.Equals(page, "Commands", StringComparison.Ordinal)
                    ? "COMMANDS_RESTORE_FAILED: action=" + action + "; page=" + page + "; current=" + _currentPageName
                    : "TRAY_RESTORE_FAILED: action=" + action + "; page=" + page + "; current=" + _currentPageName);
                // Last resort: never leave the app hidden with no way back after a failed tray restore.
                ShowFromTray();
            }
        }
        LogTrayActionDone(action, _currentPageName);
    }

    private void LogTrayActionDone(string action, string page)
    {
        AppLog.Info("TRAY_ACTION_DONE: action=" + action + "; page=" + page + "; visible=" + Visible + "; state=" + WindowState);
    }

    /// <summary>0.55: queues a tray action until the flyout has fully hidden + settled, catching and logging any failure.</summary>
    private void DeferTrayAction(string action, Action work)
    {
        if (IsDisposed || _shutdownStarted) return;
        try
        {
            if (!IsHandleCreated)
            {
                RunTrayActionWork(action, work);
                return;
            }
            _pendingTrayActions.Enqueue((action, work));
            _trayActionFlyoutWaits = 0;
            ScheduleTrayActionTimer();
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            AppLog.Warn("TRAY_ACTION_DEFER_FAILED: action=" + action + "; " + UiResilience.Describe(ex));
        }
    }

    private void ScheduleTrayActionTimer()
    {
        if (_trayActionTimer is null)
        {
            var timer = new System.Windows.Forms.Timer();
            timer.Tick += OnTrayActionTimerTick;
            _trayActionTimer = timer;
        }
        _trayActionTimer.Stop();
        _trayActionTimer.Interval = TrayRestorePolicy.FlyoutSettleDelayMs;
        _trayActionTimer.Start();
    }

    private void OnTrayActionTimerTick(object? sender, EventArgs e)
    {
        _trayActionTimer?.Stop();
        if (IsDisposed || _shutdownStarted)
        {
            _pendingTrayActions.Clear();
            return;
        }
        // The flyout normally hides synchronously before raising its action; if it is still visible (a slow close or
        // a reopen) wait a bounded number of short intervals, then run anyway so a queued action can never be lost.
        var flyoutVisible = _trayFlyout is { IsDisposed: false, Visible: true };
        if (TrayRestorePolicy.WaitForFlyoutHidden(flyoutVisible, _trayActionFlyoutWaits))
        {
            _trayActionFlyoutWaits++;
            AppLog.Warn("TRAY_ACTION_WAIT_FLYOUT: waits=" + _trayActionFlyoutWaits + "; pending=" + _pendingTrayActions.Count);
            _trayActionTimer!.Interval = TrayRestorePolicy.VerifyRetryDelayMs;
            _trayActionTimer.Start();
            return;
        }
        _trayActionFlyoutWaits = 0;
        while (_pendingTrayActions.Count > 0 && !IsDisposed && !_shutdownStarted)
        {
            var pending = _pendingTrayActions.Dequeue();
            RunTrayActionWork(pending.Action, pending.Work);
        }
    }

    private void RunTrayActionWork(string action, Action work)
    {
        try
        {
            work();
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            AppLog.Warn("TRAY_ACTION_FAILED: action=" + action + "; " + UiResilience.Describe(ex));
            // A failed window-restoring action must never leave the app hidden with no way back.
            if (action is "open" or "commands" or "settings")
            {
                try { ShowFromTray(); }
                catch (Exception showEx) when (UiResilience.IsNonFatal(showEx)) { AppLog.Warn("SHOW_FROM_TRAY_FAILED: " + UiResilience.Describe(showEx)); }
            }
        }
    }

    private void DeferTrayAsyncAction(string action, Func<Task> work)
    {
        DeferTrayAction(action, () => { _ = RunTrayAsyncActionAsync(action, work); });
    }

    private async Task RunTrayAsyncActionAsync(string action, Func<Task> work)
    {
        try
        {
            await work();
            LogTrayActionDone(action, _currentPageName);
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            AppLog.Warn("TRAY_ACTION_FAILED: action=" + action + "; " + UiResilience.Describe(ex));
        }
    }

    private void WireEngineEvents()
    {
        _service.StatusChanged += OnServiceStatusChanged;
        _service.NotificationRequested += OnServiceNotification;
        _service.CommandRecorded += OnServiceCommandRecorded;
        _service.InputLevelChanged += OnServiceInputLevelChanged;
        _service.WakeDiagnostic += OnServiceWakeDiagnostic;
        _service.SpeechEngineFallback += OnServiceSpeechEngineFallback;
        _service.ConfirmCloseRequested = ConfirmCloseAsync;
        _service.ConfirmSystemActionRequested = ConfirmSystemActionAsync;
        _service.SmartActionRequested = HandleSmartActionRequestedAsync;
    }

    private void OnMinimizeToTrayChanged(object? sender, EventArgs e)
    {
        if (_suppressSettingEvents) return;
        _settings.MinimizeToTray = _minimizeToggle.Checked;
        SaveSettings();
    }

    private void OnStartAssistantOnLaunchChanged(object? sender, EventArgs e)
    {
        if (_suppressSettingEvents) return;
        _settings.StartAssistantOnLaunch = _startToggle.Checked;
        SaveSettings();
        RefreshHandsFreeUi();
    }

    private void OnCheckForUpdatesOnLaunchChanged(object? sender, EventArgs e)
    {
        if (_suppressSettingEvents) return;
        _settings.CheckForUpdatesOnLaunch = _updateOnLaunchToggle.Checked;
        SaveSettings();
    }

    private async void OnStartWithWindowsChanged(object? sender, EventArgs e)
    {
        if (_suppressSettingEvents) return;
        if (StoreMode.IsPackaged)
        {
            await ApplyStoreStartupTaskAsync(_startWithWindowsToggle.Checked);
            return;
        }
        var enabled = _startWithWindowsToggle.Checked;
        try
        {
            InstallationService.SetStartWithWindows(enabled);
            _settings.StartWithWindows = enabled;
            SaveSettings();
        }
        catch (Exception ex)
        {
            _suppressSettingEvents = true;
            _startWithWindowsToggle.Checked = !enabled;
            _suppressSettingEvents = false;
            AppLog.Error("STARTUP_SHORTCUT_FAILED: " + ex.Message);
            Ask("Could not update the Windows startup shortcut:" + Environment.NewLine + Environment.NewLine + ex.Message, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        RefreshHandsFreeUi();
    }

    /// <summary>0.58: reads the real Windows startup-task state after a packaged launch and syncs the saved toggle.</summary>
    private async Task SyncStoreStartupTaskAsync()
    {
        if (!StoreMode.IsPackaged) return;
        try
        {
            var registration = StartupTaskService.CreateDefault();
            var state = await registration.ReadStateAsync();
            if (IsDisposed || _shutdownStarted) return;
            if (state == StartupRegistrationState.Disabled && _settings.StartWithWindows)
            {
                // 0.58 migration: a saved Start with Windows preference from the direct build (Startup-folder shortcut)
                // should carry over to the Store startup task after an update. Windows only reports Disabled (not
                // DisabledByUser) when the task has not been turned on, so this does not override a user refusal.
                AppLog.Info("STORE_STARTUP_MIGRATING_FROM_SETTING: saved StartWithWindows=true; task=Disabled");
                var migrated = await registration.SetEnabledAsync(true);
                if (IsDisposed || _shutdownStarted) return;
                PostToUi(() => ApplyStoreStartupStateFromSync(migrated.State));
                return;
            }
            PostToUi(() => ApplyStoreStartupStateFromSync(state));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Warn("STORE_STARTUP_SYNC_FAILED: " + ex.GetType().Name + ": " + ex.Message);
        }
    }

    private void ApplyStoreStartupStateFromSync(StartupRegistrationState state)
    {
        if (IsDisposed || _shutdownStarted || state == StartupRegistrationState.Unavailable) return;
        var enabled = StartupTaskService.IsEnabledState(state);
        var changed = _settings.StartWithWindows != enabled;
        _settings.StartWithWindows = enabled;
        if (changed) SaveSettings();
        _suppressSettingEvents = true;
        _startWithWindowsToggle.Checked = enabled;
        _suppressSettingEvents = false;
        AppLog.Info("STORE_STARTUP_SYNC state=" + state + "; enabled=" + enabled + "; changed=" + changed);
        if (enabled) InstallationService.RemoveLegacyStartupShortcutForStoreStartup();
        RefreshHandsFreeUi();
    }

    /// <summary>
    /// 0.58: Store-mode Start with Windows uses Windows.ApplicationModel.StartupTask through the manifest
    /// windows.startupTask extension. Windows may refuse (DisabledByUser / policy); the result is then read back,
    /// the toggle reflects the actual state, and a clear message tells the user where to change it.
    /// </summary>
    private async Task ApplyStoreStartupTaskAsync(bool enabled)
    {
        if (_storeStartupBusy || _shutdownStarted || IsDisposed) return;
        _storeStartupBusy = true;
        _startWithWindowsToggle.Enabled = false;
        try
        {
            var result = await StartupTaskService.CreateDefault().SetEnabledAsync(enabled);
            if (IsDisposed || _shutdownStarted) return;
            _suppressSettingEvents = true;
            _startWithWindowsToggle.Checked = result.IsEnabled;
            _suppressSettingEvents = false;
            var changed = _settings.StartWithWindows != result.IsEnabled;
            _settings.StartWithWindows = result.IsEnabled;
            if (changed) SaveSettings();
            if (result.IsEnabled) InstallationService.RemoveLegacyStartupShortcutForStoreStartup();
            RefreshHandsFreeUi();
            if (!result.Succeeded && result.Message is not null)
            {
                AppLog.Warn("STORE_STARTUP_CHANGE_REFUSED requested=" + (enabled ? "enable" : "disable") + "; state=" + result.State);
                Ask(result.Message, "Start with Windows", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Error("STORE_STARTUP_CHANGE_UI_FAILED: " + ex.GetType().Name + ": " + ex.Message);
            _suppressSettingEvents = true;
            _startWithWindowsToggle.Checked = _settings.StartWithWindows;
            _suppressSettingEvents = false;
        }
        finally
        {
            _storeStartupBusy = false;
            if (!IsDisposed) _startWithWindowsToggle.Enabled = true;
        }
    }

    private void SaveSettings()
    {
        var timing = UiTiming.Enabled ? System.Diagnostics.Stopwatch.StartNew() : null;
        try
        {
            SettingsStore.Save(_settings);
        }
        catch (Exception ex)
        {
            AppLog.Error("SETTINGS_SAVE_FAILED: " + ex.Message);
            SetUpdateStatus("Could not save settings: " + ex.Message);
        }
        finally
        {
            if (timing is not null) UiTiming.Log("savesettings ms=" + timing.Elapsed.TotalMilliseconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    private async Task ChangePushToTalkShortcutAsync()
    {
        if (_pttShortcutBusy || _service.IsActive || _maintenanceBusy || _shutdownStarted) return;
        await RefreshHexDictationAsync();
        using var dialog = new HotkeyCaptureDialog(_palette, _pttChord.Display, "Change push-to-talk shortcut", BuildPushToTalkConflictCheck());
        if (!Visible || WindowState == FormWindowState.Minimized) dialog.StartPosition = FormStartPosition.CenterScreen;
        var result = dialog.ShowDialog(this);
        if (result != DialogResult.OK || dialog.Chord is null) return;
        var candidate = dialog.Chord;
        if (candidate.Canonical == _pttChord.Canonical)
        {
            SetPushToTalkStatus("That is already the current shortcut (" + _pttChord.Display + ").", "muted");
            return;
        }

        // Re-read Hex's dictation_hotkey at save time: never save a push-to-talk chord that overlaps it.
        await RefreshHexDictationAsync();
        var conflict = PushToTalkConflictMessage(candidate, _hexDictationKnown ? _hexDictationBinding : null);
        if (conflict is not null)
        {
            SetPushToTalkStatus(conflict, "warning");
            return;
        }
        ApplyPushToTalkChordAsync(candidate);
    }

    private async Task ResetPushToTalkShortcutAsync()
    {
        if (_pttShortcutBusy || _service.IsActive || _maintenanceBusy || _shutdownStarted) return;
        if (_pttChord.IsDefault)
        {
            SetPushToTalkStatus("Already using the default shortcut, " + HotkeyChord.Default.Display + ".", "muted");
            return;
        }
        await RefreshHexDictationAsync();
        var conflict = PushToTalkConflictMessage(HotkeyChord.Default, _hexDictationKnown ? _hexDictationBinding : null);
        if (conflict is not null)
        {
            SetPushToTalkStatus(conflict, "warning");
            return;
        }
        ApplyPushToTalkChordAsync(HotkeyChord.Default);
    }

    /// <summary>
    /// Saves the chosen push-to-talk chord only; Hex's dictation shortcut is never changed here (so the two can
    /// never end up on the same keys through this button).
    /// </summary>
    private void ApplyPushToTalkChordAsync(HotkeyChord chord)
    {
        _pttChord = chord;
        _settings.PushToTalkShortcut = chord.Canonical;
        SaveSettings();
        AppLog.Info("PTT_SHORTCUT_SAVED: " + chord.Canonical);
        UpdatePushToTalkUi(_service.IsActive);
        ApplyHexDictationDisplay();
        RefreshHandsFreeUi();
        if (_historyEmpty is not null) _historyEmpty.Text = BuildHistoryEmptyText();
        SetPushToTalkStatus("Saved. The assistant will use " + chord.Display + " the next time you start it.", "success");
    }

    private async Task ChangeHexDictationShortcutAsync()
    {
        if (!LegacyHexEngineMode) return;
        if (_pttShortcutBusy || _service.IsActive || _maintenanceBusy || _shutdownStarted) return;
        await RefreshHexDictationAsync();
        var currentText = _hexDictationKnown
            ? HotkeyChord.DescribeHexBinding(_hexDictationBinding) + " (" + (_hexDictationBinding ?? "none") + ")"
            : "unavailable";
        using var dialog = new HotkeyCaptureDialog(_palette, currentText, "Change Hex dictation shortcut", HexDictationConflictMessage);
        if (!Visible || WindowState == FormWindowState.Minimized) dialog.StartPosition = FormStartPosition.CenterScreen;
        var result = dialog.ShowDialog(this);
        if (result != DialogResult.OK || dialog.Chord is null) return;
        var conflict = HexDictationConflictMessage(dialog.Chord);
        if (conflict is not null)
        {
            SetHexDictationStatus(conflict, "warning");
            return;
        }
        await WriteHexDictationAsync(dialog.Chord.ToHexBinding());
    }

    private async Task SetHexDictationDefaultAsync()
    {
        if (!LegacyHexEngineMode) return;
        if (_pttShortcutBusy || _service.IsActive || _maintenanceBusy || _shutdownStarted) return;
        var binding = HexShortcuts.DefaultDictationBinding;
        if (_pttChord.ConflictsWithHexBinding(binding))
        {
            SetHexDictationStatus("Hex's default Left Alt shortcut conflicts with your push-to-talk shortcut (" + _pttChord.Display + "). Pick a different Hex shortcut, or change the push-to-talk chord first.", "warning");
            return;
        }
        await WriteHexDictationAsync(binding);
    }

    /// <summary>
    /// Writes only Hex's dictation_hotkey through hex settings apply (never push-to-talk) and reports success or
    /// failure inline. A missing CLI, refused shortcut or timeout is reported in the card and never thrown.
    /// </summary>
    private async Task WriteHexDictationAsync(string hexBinding)
    {
        if (!LegacyHexEngineMode) return;
        _pttShortcutBusy = true;
        UpdatePushToTalkUi(_service.IsActive);
        SetHexDictationStatus("Updating Hex's dictation shortcut...", "muted");
        try
        {
            var hex = HexCli.Locate();
            if (hex is null)
            {
                AppLog.Warn("HEX_DICTATION_SET_SKIPPED: Hex CLI not found.");
                SetHexDictationStatus("Hex CLI was not found, so Hex's dictation shortcut was not changed. Install Hex or make sure hex.com is on PATH, then try again.", "danger");
                return;
            }
            var values = new Dictionary<string, string?> { [HexShortcuts.DictationKey] = hexBinding };
            await HexShortcutGuard.ApplySettingsAsync(hex, values, CancellationToken.None);
            _hexDictationKnown = true;
            _hexDictationBinding = hexBinding;
            _hexDictationError = null;
            AppLog.Info("HEX_DICTATION_SET: " + hexBinding);
            ApplyHexDictationDisplay();
            SetHexDictationStatus(HexDictationSuccessText(hexBinding), "success");
        }
        catch (Exception ex)
        {
            var detail = (ex.Message ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
            if (detail.Length > 220) detail = detail[..217] + "...";
            AppLog.Warn("HEX_DICTATION_SET_FAILED: " + detail);
            SetHexDictationStatus("Could not update Hex's dictation shortcut: " + detail, "danger");
        }
        finally
        {
            _pttShortcutBusy = false;
            UpdatePushToTalkUi(_service.IsActive);
        }
    }

    private void OnServiceStatusChanged(AssistantStatus status)
    {
        PostToUi(() => ApplyEngineStatus(status));
    }

    private void ApplyEngineStatus(AssistantStatus status)
    {
        if (IsDisposed) return;
        _currentState = status.State;
        _lastStatusMessage = status.Message;
        _statusLabel.Text = TitleForState(status.State);
        _detailLabel.Text = status.Message;
        // A new wake, recording, transcription/processing phase or stop clears the transient wake diagnostic.
        ClearWakeDiagnosticForState(status.State);
        UpdateControlStates(status.State);
    }

    private void OnServiceWakeDiagnostic(HandsFreeWakeDiagnostic diagnostic)
    {
        PostToUi(() => ApplyWakeDiagnostic(diagnostic));
    }

    /// <summary>
    /// 0.55: legacy Hex hands-free automatically switched this run to the bundled local speech engine. Reflect the
    /// saved preference in the Settings UI (marshalled to the UI thread): update the in-memory settings, save (the
    /// service has already persisted SpeechEngine=local too), and refresh the Speech engine card so combo + status
    /// match the engine that is now listening.
    /// </summary>
    private void OnServiceSpeechEngineFallback(SpeechEngineFallbackInfo info)
    {
        PostToUi(() =>
        {
            if (IsDisposed) return;
            _settings.SpeechEngine = SpeechEnginePolicy.LocalValue;
            SaveSettings();
            RefreshSpeechEngineSettingsUi();
            AppLog.Info("SPEECH_ENGINE_FALLBACK_APPLIED: value=local; persisted=" + (info.Persisted ? "true" : "false"));
        });
    }

    private void OnServiceNotification(string message)
    {
        PostToUi(() =>
        {
            // While hands-free is active with the on-screen bubble, the bubble is the single status surface.
            // Don't also pop a tray balloon at the notification corner for start/success updates; failures
            // still surface as a balloon (and the bubble hides on Error). Hex's own HUD is hidden separately
            // by HexIndicatorGuard so there is no second popup with the Hex logo in the middle of the screen.
            var bubbleMode = HandsFreeSettings.IsOpenMic(_settings) && !_settings.CompactVolumeBubble;
            // 0.53: snippet/note readback is content the user asked to hear; let it through as a tray notification
            // instead of dropping it just because the speech bubble is the usual hands-free status surface.
            if (bubbleMode && _service.IsActive && !IsHandsFreeFailureNotice(message) && !IsHandsFreeReadbackNotice(message)) return;
            ShowBalloon(message);
        });
    }

    /// <summary>Content readback (snippet names / note text) must not be swallowed in hands-free bubble mode.</summary>
    internal static bool IsHandsFreeReadbackNotice(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return false;
        if (message.StartsWith("You don't have any notes", StringComparison.Ordinal) ||
            message.StartsWith("You don't have any snippets", StringComparison.Ordinal)) return true;
        return message.StartsWith("You have ", StringComparison.Ordinal) &&
               (message.Contains(" note", StringComparison.Ordinal) || message.Contains(" snippet", StringComparison.Ordinal));
    }

    private static bool IsHandsFreeFailureNotice(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return false;
        foreach (var term in new[]
                 {
                     "couldn't", "could not", "failed", "didn't catch", "I heard:", "No matching", "No close-process",
                     "doesn't appear", "not running", "not available", "unavailable", "busy", "needs ", "Something went wrong",
                 })
        {
            if (message.Contains(term, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private void OnServiceCommandRecorded(VoiceCommandHistoryEntry entry)
    {
        PostToUi(() => AddHistoryEntry(entry));
    }

    private void OnServiceInputLevelChanged(double level)
    {
        PostToUi(() =>
        {
            _currentInputLevel = level;
            if (_currentState == AssistantState.Recording && !HandsFreeSettings.IsOpenMic(_settings)) _pttLevelsLive = true;
            UpdateVolumeBubbleLevel();
        });
    }

    private void PostToUi(Action action)
    {
        if (IsDisposed) return;
        try
        {
            if (!IsHandleCreated) return;
            BeginInvoke(action);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
        }
    }

    private async Task StartAssistantAsync(bool autoStart = false)
    {
        if (_maintenanceBusy || _shutdownStarted || _micTestRecording || _micTestPlaying) return;
        if (!autoStart && !EnsureHandsFreeConsentForStart()) return;
        try
        {
            await _service.StartAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (AssistantStartException ex)
        {
            if (autoStart) AutoStartFailed(ex.Message, ex);
            else ShowErrorMessage("Cannot start assistant", ex.Message);
        }
        catch (Exception ex)
        {
            AppLog.Error("START_UI_FAILED: " + ex);
            if (autoStart) AutoStartFailed(ex.Message, ex);
            else ShowErrorMessage("Cannot start assistant", ex.Message);
        }
    }

    private void AutoStartFailed(string message, Exception ex)
    {
        AppLog.Warn("AUTO_START_FAILED: " + ex.GetType().Name + ": " + message);
        _lastStatusMessage = message;
        _detailLabel.Text = message;
        RefreshHandsFreeUi();
        ShowBalloon(message);
    }

    private async Task StopAssistantAsync()
    {
        try
        {
            await _service.StopAsync();
        }
        catch (Exception ex)
        {
            AppLog.Error("STOP_UI_FAILED: " + ex);
            ShowErrorMessage("Could not stop assistant", ex.Message);
        }
    }

    private void UpdateControlStates(AssistantState state)
    {
        var active = state is AssistantState.Starting or AssistantState.Listening or AssistantState.Recording or
            AssistantState.Transcribing or AssistantState.Processing or AssistantState.Stopping;
        var store = StoreMode.IsPackaged;
        // Store mode is "installed-like" for update checks even though InstallationService.IsRunningInstalled() is
        // false inside an MSIX package; uninstall/start-with stay based on the real unpackaged install flag.
        var installed = !_portable && InstallationService.IsRunningInstalled();
        var canStart = state is AssistantState.Stopped or AssistantState.Error && !_maintenanceBusy && !_shutdownStarted && !_micTestRecording && !_micTestPlaying;
        var canStop = active && state != AssistantState.Stopping && !_shutdownStarted;
        var canMaintain = !active && !_maintenanceBusy && !_updateFlowRunning && installed && !_shutdownStarted;
        // Checking for updates never touches the microphone or the assistant, so it is allowed while the assistant
        // is active (hands-free users should be able to re-check any time, including when up to date). Only a
        // staged "Restart to update" still needs the assistant stopped; uninstall keeps using canMaintain.
        // 0.52: in Store mode Check for updates is enabled even though IsRunningInstalled() is false, and it is
        // always allowed while the assistant runs (there is never an in-app staged/restarting update). It checks the
        // Store API in place and never opens the Store update panel automatically.
        var canCheckUpdates = (installed || store) && !_maintenanceBusy && !_updateFlowRunning && !_shutdownStarted
            && (_pendingUpdatePath is null || !active);
        var canChangeSettings = !_maintenanceBusy && !_shutdownStarted;

        var updateDownloading = !store && _updatePanelState == UpdatePanelState.Downloading;
        if (store)
        {
            // Store builds never show Restart to update / Downloading... — Store owns downloading and installing.
            _checkUpdatesButton.Text = StoreMode.UpdatesButtonText;
            _trayUpdateText = StoreMode.UpdatesButtonText;
        }
        else
        {
            _checkUpdatesButton.Text = _pendingUpdatePath is not null ? "Restart to update" : updateDownloading ? "Downloading..." : "Check for updates";
            _trayUpdateText = _pendingUpdatePath is not null ? "Restart to update" : "Check for updates";
        }
        // 0.47: the custom flyout reads the same booleans/label as the main controls (no ToolStripItems any more).
        _trayCanStart = canStart;
        _trayCanStop = canStop;
        _trayCanCheckUpdates = canCheckUpdates;
        _startButton.Enabled = canStart;
        _stopButton.Enabled = canStop;
        _checkUpdatesButton.Enabled = canCheckUpdates;
        _uninstallButton.Enabled = canMaintain && !store;
        _addCommandButton.Enabled = !_commandsLoadFailed && !_maintenanceBusy && !_shutdownStarted;
        _restoreCommandsButton.Enabled = !_maintenanceBusy && !_shutdownStarted;
        _openLogsButton.Enabled = !_shutdownStarted;
        _startWithWindowsToggle.Enabled = !store && installed && canChangeSettings;
        // 0.53: the Store build has the quiet availability check at launch too, so its toggle is usable (no download).
        _updateOnLaunchToggle.Enabled = canChangeSettings && (store || installed);
        _minimizeToggle.Enabled = canChangeSettings;
        _startToggle.Enabled = canChangeSettings;
        UpdatePushToTalkUi(active);
        UpdateMaintenanceHints(active);
        UpdateStatusColor();
        RefreshHandsFreeUi();
        RefreshTrayFlyoutIfOpen();
    }

    private void UpdateMaintenanceHints(bool active)
    {
        if (_updatesNote is null || _advancedNote is null) return;

        if (StoreMode.IsPackaged)
        {
            // 0.38 Microsoft Store copy: Store-managed updates/removal, never the GitHub/uninstaller hints.
            _updatesNote.Text = StoreMode.UpdatesNote;
            _updatesNote.Tag = "muted";
            _updatesNote.ForeColor = _palette.TextSecondary;
            _advancedNote.Text = StoreMode.UninstallNote;
            _advancedNote.Tag = "muted";
            _advancedNote.ForeColor = _palette.TextSecondary;
            return;
        }

        // Update checks work while the assistant is running (they never stop or interrupt listening), so the
        // note no longer asks the user to stop first. Uninstall still requires stopping (see _advancedNote).
        _updatesNote.Text = "You can check for updates while the assistant is running. Updates are downloaded from GitHub Releases and verified before they run.";
        _updatesNote.Tag = "muted";
        _updatesNote.ForeColor = _palette.TextSecondary;

        _advancedNote.Text = active
            ? "Stop the assistant to uninstall it. Uninstalling asks whether to also remove your settings, logs, and command mappings."
            : "Uninstalling asks whether to also remove your settings, logs, and command mappings.";
        _advancedNote.Tag = active ? "warning" : "muted";
        _advancedNote.ForeColor = active ? _palette.Warning : _palette.TextSecondary;
    }

    private static string TitleForState(AssistantState state) => state switch
    {
        AssistantState.Starting => "Assistant starting...",
        AssistantState.Listening => "Assistant listening",
        AssistantState.Recording => "Recording...",
        AssistantState.Transcribing => "Transcribing...",
        AssistantState.Processing => "Running command...",
        AssistantState.Stopping => "Stopping...",
        AssistantState.Error => "Assistant error",
        _ => "Assistant stopped",
    };

    private void SetUpdateStatus(string text, string tag = "muted")
    {
        if (IsDisposed) return;
        _updateStatus.Text = text;
        _updateStatus.Tag = tag;
        _updateStatus.ForeColor = tag switch
        {
            "accent" => _palette.Accent,
            "success" => _palette.Success,
            "warning" => _palette.Warning,
            "danger" => _palette.Danger,
            _ => _palette.TextSecondary,
        };
    }

    private void SetUpdateBadge(bool visible)
    {
        if (IsDisposed) return;
        _navUpdates.ShowBadge = visible;
    }

    private void ShowBalloon(string message)
    {
        if (IsDisposed || _exitRequested || _shutdownStarted) return;
        // 0.44: "Show tray notification popups" off -> no balloon (and therefore no Windows notification sound).
        // The setting gate is checked before the tray-visibility guard so the quiet harness (where the tray icon is
        // deliberately hidden) can verify that popups are suppressed. Errors/dialogs never go through here.
        if (!TrayNotificationsAllowed("general")) return;
        if (_tray is null || !_tray.Visible) return;
        try
        {
            _tray.ShowBalloonTip(2200, AppInfo.Name, message, ToolTipIcon.Info);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
        }
    }

    private void ShowErrorMessage(string title, string message)
    {
        Ask(message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    private DialogResult Ask(string message, string title, MessageBoxButtons buttons, MessageBoxIcon icon)
    {
        return Visible && WindowState != FormWindowState.Minimized
            ? MessageBox.Show(this, message, title, buttons, icon)
            : MessageBox.Show(message, title, buttons, icon);
    }

    private void OpenLogsFolder()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.LogDirectory);
            Process.Start(new ProcessStartInfo { FileName = AppPaths.LogDirectory, UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            AppLog.Error("OPEN_LOGS_FAILED: " + ex.Message);
            ShowErrorMessage("Could not open logs", ex.Message);
        }
    }

    private async Task UninstallAsync()
    {
        if (_maintenanceBusy || _service.IsActive || _shutdownStarted) return;
        if (StoreMode.IsPackaged)
        {
            // 0.38: Store builds use Windows Settings -> Apps or the Microsoft Store to uninstall; never our worker.
            AppLog.Info("STORE_MODE_COMMAND_SKIPPED mode=Uninstall handledByStore=true");
            return;
        }
        if (!InstallationService.IsRunningInstalled()) return;

        var installDirectory = Path.GetDirectoryName(AppPaths.CurrentExecutablePath) ?? AppPaths.InstallDirectory;
        using var dialog = new UninstallDialog(_palette, installDirectory);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var removeData = dialog.RemoveEverything;

        _pendingUpdatePath = null;
        _pendingUpdateTag = null;
        _maintenanceBusy = true;
        UpdateControlStates(_currentState);
        try
        {
            await _service.StopAsync();
            if (IsDisposed) return;
            InstallationService.LaunchUninstallWorker(removeData: removeData, installDirectory);
            AppLog.Info("UNINSTALL_STARTED removeData=" + removeData + " source=settings; dir=" + installDirectory);
            _exitRequested = true;
            Close();
        }
        catch (Exception ex)
        {
            AppLog.Error("UNINSTALL_START_FAILED: " + ex);
            _maintenanceBusy = false;
            UpdateControlStates(_currentState);
            ShowErrorMessage("Uninstall failed", ex.Message);
        }
    }

    private void ExitApplication()
    {
        HideTrayFlyout();
        _exitRequested = true;
        Close();
    }

    /// <summary>Called from the single-instance listener when Windows Installed apps launches --uninstall.</summary>
    internal void RequestExitForUninstall()
    {
        if (IsDisposed) return;
        try
        {
            BeginInvoke(new Action(() =>
            {
                if (IsDisposed) return;
                _pendingUpdatePath = null;
                _pendingUpdateTag = null;
                _maintenanceBusy = false;
                _exitRequested = true;
                Close();
            }));
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!_interfaceReady)
        {
            // Keep the loading view on screen until it has painted, then build the workspace.
            Refresh();
            Update();
            BeginInvoke(new Action(async () => await BuildInterfaceWithLoadingAsync()));
            return;
        }
        RunPostShowStartup();
    }

    /// <summary>Startup work that must happen only once the real workspace exists and is visible.</summary>
    private void RunPostShowStartup()
    {
        if (!_interfaceReady || IsDisposed) return;
        // 0.58: read the real Windows startup-task state only once the window/handle exists (InitializeInterfaceCore
        // runs before the handle in quiet/minimized launches), then sync the saved setting/toggle from it.
        if (StoreMode.IsPackaged) _ = SyncStoreStartupTaskAsync();
        if (_startMinimized)
        {
            Hide();
            if (!_trayHintShown)
            {
                _trayHintShown = true;
                ShowBalloon("Running in the system tray.");
            }
        }

        if (_pages.TryGetValue(_currentPageName, out var page)) LayoutPage(page);
        if (_settings.StartAssistantOnLaunch)
        {
            if (HandsFreeSettings.IsOpenMic(_settings) && !HandsFreeSettings.IsConsentCurrent(_settings))
            {
                var message = "Hands-free listening did not start automatically because your consent needs review. Open Hands-free, then choose Start assistant to review and confirm.";
                AppLog.Warn("AUTO_START_SKIPPED: hands-free consent missing or stale");
                _lastStatusMessage = message;
                _detailLabel.Text = message;
                RefreshHandsFreeUi();
                ShowBalloon(message);
            }
            else
            {
                _ = StartAssistantAsync(autoStart: true);
            }
        }
        if (_settings.CheckForUpdatesOnLaunch) _ = CheckForUpdatesOnLaunchAsync();
        // 0.51: Quick controls moved to System; read brightness/volume only when System is actually visible (never at startup/minimized on Home).
        if (_currentPageName == "System" && Visible && WindowState != FormWindowState.Minimized) RefreshQuickControlsOnSystemVisible();
        PreviewTrayMenuForTestIfRequested();
    }

    private async void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_allowClose) return;
        if (!_interfaceReady)
        {
            // Closed while still loading: no tray/settings UI exists yet, so let the window close cleanly.
            _allowClose = true;
            return;
        }

        AppLog.Info($"CLOSE_REQUEST: reason={e.CloseReason} exitRequested={_exitRequested} minimizeToTray={_settings.MinimizeToTray} pendingUpdate={_pendingUpdatePath is not null}");
        if (!_exitRequested && _settings.MinimizeToTray && e.CloseReason == CloseReason.UserClosing)
        {
            // No popup on close: a pending update stays staged and installs on a full exit. Closing the
            // window with minimize-to-tray on just hides to the tray and shows a non-modal balloon.
            var balloon = "Still running in the system tray.";
            if (_pendingUpdatePath is not null)
            {
                if (File.Exists(_pendingUpdatePath))
                {
                    balloon = "Update ready. Use Exit from the tray menu to install it.";
                }
                else
                {
                    _pendingUpdatePath = null;
                    _pendingUpdateTag = null;
                }
            }

            e.Cancel = true;
            if (_licenseDialog is { IsDisposed: false }) _licenseDialog.Close();
            Hide();
            ShowBalloon(balloon);
            return;
        }

        e.Cancel = true;
        if (_shutdownStarted) return;

        _shutdownStarted = true;
        try { KeepAwakeService.DisableForShutdown(); } catch (Exception ex) { AppLog.Warn("KEEP_AWAKE_SHUTDOWN_FAILED: " + ex.GetType().Name); }
        try { _micTestCts?.Cancel(); } catch (ObjectDisposedException) { }
        try { _bubble?.HideBubble(); } catch (ObjectDisposedException) { }
        try { _volumeBubble?.HideBubble(); } catch (ObjectDisposedException) { }
        if (_licenseDialog is { IsDisposed: false }) _licenseDialog.Close();
        _exitRequested = true;
        _maintenanceBusy = true;
        try { _lifetimeCts.Cancel(); }
        catch (ObjectDisposedException) { }
        if (_tray is not null) _tray.Visible = false;
        HideTrayFlyout();
        _startButton.Enabled = false;
        _stopButton.Enabled = false;
        _checkUpdatesButton.Enabled = false;
        _uninstallButton.Enabled = false;
        _openLogsButton.Enabled = false;
        _addCommandButton.Enabled = false;
        _restoreCommandsButton.Enabled = false;
        _handsFreeStartButton.Enabled = false;
        _handsFreeStopButton.Enabled = false;
        _handsFreeToggle.Enabled = false;
        _volumeBubbleToggle.Enabled = false;
        _savePhrasesButton.Enabled = false;
        _resetPhrasesButton.Enabled = false;
        _wakePhraseBox.Enabled = false;
        _stopPhraseBox.Enabled = false;
        _silenceGraceSlider.Enabled = false;
        _trayCanStart = false;
        _trayCanStop = false;
        _trayCanCheckUpdates = false;
        RefreshTrayFlyoutIfOpen();

        try
        {
            await _service.StopAsync();
        }
        catch (Exception ex)
        {
            AppLog.Error("SHUTDOWN_STOP_FAILED: " + ex);
        }

        LaunchPendingUpdateOnExit();
        _allowClose = true;
        if (!IsDisposed) Close();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            try { KeepAwakeService.Changed -= OnKeepAwakeServiceChanged; } catch { }
            try { KeepAwakeService.DisableForShutdown(); } catch { }
            try { _quickTimerTick?.Stop(); _quickTimerTick?.Dispose(); _quickTimerTick = null; } catch { }
            try { _trayActionTimer?.Stop(); _trayActionTimer?.Dispose(); _trayActionTimer = null; } catch { }
            try { _trayRestoreVerifyTimer?.Stop(); _trayRestoreVerifyTimer?.Dispose(); _trayRestoreVerifyTimer = null; } catch { }
            _pendingTrayActions.Clear();
            StopLoadingSplash();
            DisposeProIntegration();
            try { _dragPreviewImage?.Dispose(); } catch { }
            _dragPreviewImage = null;
            if (_inputActivityInstalled && _inputActivity is not null)
            {
                Application.RemoveMessageFilter(_inputActivity);
                _inputActivityInstalled = false;
                _inputActivity = null;
            }
            try
            {
                _service.StatusChanged -= OnServiceStatusChanged;
                _service.NotificationRequested -= OnServiceNotification;
                _service.CommandRecorded -= OnServiceCommandRecorded;
                _service.InputLevelChanged -= OnServiceInputLevelChanged;
                _service.WakeDiagnostic -= OnServiceWakeDiagnostic;
                _service.SpeechEngineFallback -= OnServiceSpeechEngineFallback;
                _service.ConfirmCloseRequested = null;
                _service.ConfirmSystemActionRequested = null;
                _service.SmartActionRequested = null;
            }
            catch
            {
            }
            SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
            try { _wakeDiagnosticTimer?.Stop(); _wakeDiagnosticTimer?.Dispose(); } catch { }
            CancelAutoUpdateCheck();
            try { _lifetimeCts.Cancel(); }
            catch (ObjectDisposedException) { }
            _lifetimeCts.Dispose();
            try
            {
                if (_tray is not null)
                {
                    _tray.Visible = false;
                    _tray.Dispose();
                }
                _trayFlyout?.Dispose();
                _trayFlyout = null;
            }
            catch
            {
            }
            try
            {
                _bubble?.Close();
                _bubble?.Dispose();
                _bubble = null;
            }
            catch
            {
            }
            try
            {
                _volumeBubble?.Close();
                _volumeBubble?.Dispose();
                _volumeBubble = null;
            }
            catch
            {
            }
        }
        base.Dispose(disposing);
        _brandImage?.Dispose();
        _brandImage = null;
    }
}
