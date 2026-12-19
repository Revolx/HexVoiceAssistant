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

            ShowInTaskbar = true;
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
            NativeMethods.SetForegroundWindow(Handle);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
            AppLog.Warn("SHOW_FROM_TRAY_FAILED: " + ex.Message);
        }
    }

    private void WireEngineEvents()
    {
        _service.StatusChanged += OnServiceStatusChanged;
        _service.NotificationRequested += OnServiceNotification;
        _service.CommandRecorded += OnServiceCommandRecorded;
        _service.InputLevelChanged += OnServiceInputLevelChanged;
        _service.ConfirmCloseRequested = ConfirmCloseAsync;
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

    private void OnStartWithWindowsChanged(object? sender, EventArgs e)
    {
        if (_suppressSettingEvents) return;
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

    private void SaveSettings()
    {
        try
        {
            SettingsStore.Save(_settings);
        }
        catch (Exception ex)
        {
            AppLog.Error("SETTINGS_SAVE_FAILED: " + ex.Message);
            SetUpdateStatus("Could not save settings: " + ex.Message);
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
        UpdateControlStates(status.State);
    }

    private void OnServiceNotification(string message)
    {
        PostToUi(() => ShowBalloon(message));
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
        if (_maintenanceBusy || _shutdownStarted) return;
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
        var installed = !_portable && InstallationService.IsRunningInstalled();
        var canStart = state is AssistantState.Stopped or AssistantState.Error && !_maintenanceBusy && !_shutdownStarted;
        var canStop = active && state != AssistantState.Stopping && !_shutdownStarted;
        var canMaintain = !active && !_maintenanceBusy && installed && !_shutdownStarted;
        var canChangeSettings = !_maintenanceBusy && !_shutdownStarted;

        _checkUpdatesButton.Text = _pendingUpdatePath is null ? "Check for updates" : "Restart to update";
        _trayUpdateItem.Text = _pendingUpdatePath is null ? "Check for updates" : "Restart to update";
        _startButton.Enabled = canStart;
        _stopButton.Enabled = canStop;
        _checkUpdatesButton.Enabled = canMaintain;
        _uninstallButton.Enabled = canMaintain;
        _editCommandsButton.Enabled = !_maintenanceBusy && !_shutdownStarted;
        _openLogsButton.Enabled = !_shutdownStarted;
        _trayStartItem.Enabled = canStart;
        _trayStopItem.Enabled = canStop;
        _trayUpdateItem.Enabled = canMaintain;
        _startWithWindowsToggle.Enabled = installed && canChangeSettings;
        _updateOnLaunchToggle.Enabled = installed && canChangeSettings;
        _minimizeToggle.Enabled = canChangeSettings;
        _startToggle.Enabled = canChangeSettings;
        UpdateMaintenanceHints(active);
        UpdateStatusColor();
        RefreshHandsFreeUi();
    }

    private void UpdateMaintenanceHints(bool active)
    {
        if (_updatesNote is null || _advancedNote is null) return;

        _updatesNote.Text = active
            ? "Stop the assistant to check for updates. Updates are downloaded from GitHub Releases and verified before they run."
            : "Updates are downloaded from GitHub Releases and verified before they run.";
        _updatesNote.Tag = active ? "warning" : "muted";
        _updatesNote.ForeColor = active ? _palette.Warning : _palette.TextSecondary;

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

    private void SetUpdateStatus(string text)
    {
        if (IsDisposed) return;
        _updateStatus.Text = text;
    }

    private void SetUpdateBadge(bool visible)
    {
        if (IsDisposed) return;
        _navUpdates.ShowBadge = visible;
    }

    private void ShowBalloon(string message)
    {
        if (IsDisposed || _exitRequested || _shutdownStarted || _tray is null || !_tray.Visible) return;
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

    private void EditCommands()
    {
        try
        {
            ConfigStore.EnsureDefaultConfig();
            var startInfo = new ProcessStartInfo("notepad.exe") { UseShellExecute = false };
            startInfo.ArgumentList.Add(AppPaths.ConfigPath);
            Process.Start(startInfo);
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException)
        {
            AppLog.Error("EDIT_COMMANDS_FAILED: " + ex.Message);
            ShowErrorMessage("Could not open command mappings", ex.Message);
        }
    }

    private async Task CheckForUpdatesAsync()
    {
        if (_maintenanceBusy || _shutdownStarted) return;
        if (_pendingUpdatePath is not null)
        {
            if (File.Exists(_pendingUpdatePath))
            {
                ApplyPendingUpdate();
                return;
            }
            _pendingUpdatePath = null;
            _pendingUpdateTag = null;
            SetUpdateStatus("The staged update is no longer available. Checking GitHub for the latest release...");
            UpdateControlStates(_currentState);
        }
        if (_service.IsActive) return;
        if (!InstallationService.IsRunningInstalled())
        {
            SetUpdateStatus("Updates are available only for the installed app.");
            return;
        }

        _maintenanceBusy = true;
        CancelAutoUpdateCheck();
        UpdateControlStates(_currentState);
        try
        {
            var token = _lifetimeCts.Token;
            SetUpdateStatus("Checking GitHub for the latest release...");
            var latest = await UpdateService.GetLatestAvailableAsync(AppInfo.Version, token);
            if (IsDisposed || _shutdownStarted) return;
            if (latest is null)
            {
                SetUpdateBadge(false);
                SetUpdateStatus("You are up to date (v" + AppInfo.VersionText + ").");
                return;
            }

            SetUpdateBadge(true);
            AppLog.Info("UPDATE_AVAILABLE: " + latest.TagName);

            UpdateInstallChoice choice;
            using (var choiceDialog = new UpdateChoiceDialog(latest.TagName, AppInfo.VersionText, _palette))
            {
                var dialogResult = Visible && WindowState != FormWindowState.Minimized
                    ? choiceDialog.ShowDialog(this)
                    : choiceDialog.ShowDialog();
                choice = dialogResult == DialogResult.OK ? choiceDialog.Choice : UpdateInstallChoice.Cancel;
            }
            if (choice == UpdateInstallChoice.Cancel)
            {
                SetUpdateStatus($"Update {latest.TagName} is available.");
                return;
            }

            var progress = new Progress<string>(SetUpdateStatus);
            var downloadedPath = await UpdateService.DownloadAndVerifyAsync(latest, progress, token);
            if (IsDisposed || _shutdownStarted) return;
            if (choice == UpdateInstallChoice.InstallOnExit)
            {
                _pendingUpdatePath = downloadedPath;
                _pendingUpdateTag = latest.TagName;
                AppLog.Info("UPDATE_STAGED: " + latest.TagName);
                SetUpdateBadge(true);
                var exitHint = _settings.MinimizeToTray ? " (tray → Exit)" : "";
                SetUpdateStatus($"Version {latest.TagName} is ready. It will install when you exit{exitHint}, or click Restart to update to apply it now.");
                return;
            }

            SetUpdateStatus("Starting the updater...");
            UpdateService.LaunchUpdater(downloadedPath);
            AppLog.Info("UPDATE_LAUNCHED: " + latest.TagName);
            _exitRequested = true;
            Close();
        }
        catch (OperationCanceledException) when (_shutdownStarted)
        {
        }
        catch (Exception ex)
        {
            AppLog.Error("UPDATE_FAILED: " + ex);
            if (!IsDisposed && !_shutdownStarted)
            {
                SetUpdateStatus("Update failed: " + ex.Message);
                ShowErrorMessage("Update failed", ex.Message);
            }
        }
        finally
        {
            _maintenanceBusy = false;
            if (!IsDisposed && !_exitRequested && !_shutdownStarted) UpdateControlStates(_currentState);
        }
    }

    private void ApplyPendingUpdate()
    {
        if (_maintenanceBusy || _service.IsActive || _shutdownStarted) return;
        var path = _pendingUpdatePath;
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            _pendingUpdatePath = null;
            _pendingUpdateTag = null;
            SetUpdateStatus("The staged update is no longer available. Click Check for updates to download it again.");
            UpdateControlStates(_currentState);
            return;
        }

        _maintenanceBusy = true;
        UpdateControlStates(_currentState);
        try
        {
            UpdateService.LaunchUpdater(path);
            AppLog.Info("UPDATE_LAUNCHED: " + (_pendingUpdateTag ?? "staged"));
            _pendingUpdatePath = null;
            _pendingUpdateTag = null;
            _exitRequested = true;
            Close();
        }
        catch (Exception ex)
        {
            AppLog.Error("UPDATE_LAUNCH_FAILED: " + ex);
            _maintenanceBusy = false;
            SetUpdateStatus("Could not start the update: " + ex.Message);
            UpdateControlStates(_currentState);
            ShowErrorMessage("Update failed", ex.Message);
        }
    }

    private PendingUpdateCloseChoice AskPendingUpdateClose()
    {
        using var dialog = new PendingUpdateCloseDialog(_pendingUpdateTag ?? "the latest version", _palette);
        var result = Visible && WindowState != FormWindowState.Minimized
            ? dialog.ShowDialog(this)
            : dialog.ShowDialog();
        return result == DialogResult.OK ? dialog.Choice : PendingUpdateCloseChoice.Cancel;
    }

    private void LaunchPendingUpdateOnExit()
    {
        var path = _pendingUpdatePath;
        var tag = _pendingUpdateTag;
        _pendingUpdatePath = null;
        _pendingUpdateTag = null;
        if (string.IsNullOrEmpty(path)) return;
        if (!File.Exists(path))
        {
            AppLog.Warn("UPDATE_ON_EXIT_MISSING: " + path);
            return;
        }

        try
        {
            UpdateService.LaunchUpdater(path, launch: false);
            AppLog.Info("UPDATE_ON_EXIT_LAUNCHED: " + (tag ?? "staged"));
        }
        catch (Exception ex)
        {
            AppLog.Error("UPDATE_ON_EXIT_FAILED: " + ex);
            try
            {
                ShowErrorMessage("Update on exit failed", "The pending update could not be started. It will be offered again the next time you open Hex Voice Assistant." + Environment.NewLine + Environment.NewLine + ex.Message);
            }
            catch
            {
            }
        }
    }

    private async Task CheckForUpdatesOnLaunchAsync()
    {
        if (!_settings.CheckForUpdatesOnLaunch || _portable || !InstallationService.IsRunningInstalled()) return;
        if (_maintenanceBusy || _shutdownStarted || _autoUpdateCheckRunning) return;

        _autoUpdateCheckRunning = true;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token);
        _autoUpdateCheckCts = cts;
        try
        {
            var latest = await UpdateService.GetLatestAvailableAsync(AppInfo.Version, cts.Token);
            if (IsDisposed || _shutdownStarted || cts.IsCancellationRequested || _maintenanceBusy) return;

            if (latest is null)
            {
                SetUpdateBadge(false);
                SetUpdateStatus("You are up to date (v" + AppInfo.VersionText + ").");
                return;
            }

            SetUpdateBadge(true);
            AppLog.Info("UPDATE_AVAILABLE_ON_LAUNCH: " + latest.TagName);
            var action = _service.IsActive
                ? "Stop the assistant, then click Check for updates."
                : "Click Check for updates to download it.";
            SetUpdateStatus($"Version {latest.TagName} is available. {action}");
            if (!Visible) ShowBalloon($"Hex Voice Assistant {latest.TagName} is available.");
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            AppLog.Warn("UPDATE_CHECK_ON_LAUNCH_FAILED: " + ex.Message);
            if (!IsDisposed && !_shutdownStarted && !_maintenanceBusy)
                SetUpdateStatus("Could not check for updates. Click Check for updates to try again.");
        }
        finally
        {
            _autoUpdateCheckRunning = false;
            if (ReferenceEquals(_autoUpdateCheckCts, cts)) _autoUpdateCheckCts = null;
        }
    }

    private void CancelAutoUpdateCheck()
    {
        try { _autoUpdateCheckCts?.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    private async Task UninstallAsync()
    {
        if (_maintenanceBusy || _service.IsActive || _shutdownStarted) return;
        if (!InstallationService.IsRunningInstalled()) return;

        var installDirectory = Path.GetDirectoryName(AppPaths.CurrentExecutablePath) ?? AppPaths.InstallDirectory;
        using var dialog = new UninstallDialog(_palette, installDirectory, AppPaths.DataRoot);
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
    }

    private async void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_allowClose) return;

        AppLog.Info($"CLOSE_REQUEST: reason={e.CloseReason} exitRequested={_exitRequested} minimizeToTray={_settings.MinimizeToTray} pendingUpdate={_pendingUpdatePath is not null}");
        if (!_exitRequested && _settings.MinimizeToTray && e.CloseReason == CloseReason.UserClosing)
        {
            var stayInTray = true;
            var balloon = "Still running in the system tray.";
            if (_pendingUpdatePath is not null)
            {
                if (!File.Exists(_pendingUpdatePath))
                {
                    _pendingUpdatePath = null;
                    _pendingUpdateTag = null;
                }
                else
                {
                    var closeChoice = AskPendingUpdateClose();
                    AppLog.Info("PENDING_UPDATE_CLOSE_PROMPT: " + closeChoice);
                    if (closeChoice == PendingUpdateCloseChoice.Cancel)
                    {
                        e.Cancel = true;
                        return;
                    }

                    if (closeChoice == PendingUpdateCloseChoice.StayInTray)
                    {
                        balloon = "Update ready. Use Exit from the tray menu to install it.";
                    }
                    else
                    {
                        stayInTray = false;
                        _exitRequested = true;
                    }
                }
            }

            if (stayInTray)
            {
                e.Cancel = true;
                if (_licenseDialog is { IsDisposed: false }) _licenseDialog.Close();
                Hide();
                ShowBalloon(balloon);
                return;
            }
        }

        e.Cancel = true;
        if (_shutdownStarted) return;

        _shutdownStarted = true;
        try { _bubble?.HideBubble(); } catch (ObjectDisposedException) { }
        try { _volumeBubble?.HideBubble(); } catch (ObjectDisposedException) { }
        if (_licenseDialog is { IsDisposed: false }) _licenseDialog.Close();
        _exitRequested = true;
        _maintenanceBusy = true;
        try { _lifetimeCts.Cancel(); }
        catch (ObjectDisposedException) { }
        if (_tray is not null) _tray.Visible = false;
        _startButton.Enabled = false;
        _stopButton.Enabled = false;
        _checkUpdatesButton.Enabled = false;
        _uninstallButton.Enabled = false;
        _openLogsButton.Enabled = false;
        _editCommandsButton.Enabled = false;
        _handsFreeStartButton.Enabled = false;
        _handsFreeStopButton.Enabled = false;
        _handsFreeToggle.Enabled = false;
        _volumeBubbleToggle.Enabled = false;
        _savePhrasesButton.Enabled = false;
        _resetPhrasesButton.Enabled = false;
        _wakePhraseBox.Enabled = false;
        _stopPhraseBox.Enabled = false;
        foreach (var graceButton in _graceButtons) graceButton.Enabled = false;
        _trayStartItem.Enabled = false;
        _trayStopItem.Enabled = false;
        _trayUpdateItem.Enabled = false;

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
            try
            {
                _service.StatusChanged -= OnServiceStatusChanged;
                _service.NotificationRequested -= OnServiceNotification;
                _service.CommandRecorded -= OnServiceCommandRecorded;
                _service.InputLevelChanged -= OnServiceInputLevelChanged;
                _service.ConfirmCloseRequested = null;
            }
            catch
            {
            }
            SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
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
                _trayMenu?.Dispose();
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
