using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal sealed partial class MainForm
{
    private enum UpdatePanelState { None, Downloading, Ready, Error }

    private string? _pendingUpdatePath;
    private string? _pendingUpdateTag;
    private AvailableUpdate? _currentUpdate;
    private CancellationTokenSource? _autoUpdateCheckCts;
    private CancellationTokenSource? _updateDownloadCts;
    private bool _updateFlowRunning;
    private UpdatePanelState _updatePanelState = UpdatePanelState.None;

    private CardPanel? _updateCard;
    private Label? _updateCardTitle;
    private Label? _updateCardDetail;
    private InlineProgressBar? _updateProgress;
    private Label? _updateProgressLabel;
    private FlowLayoutPanel? _updateButtons;
    private ModernButton? _restartToUpdateButton;
    private ModernButton? _cancelUpdateButton;
    private ModernButton? _retryUpdateButton;
    private ModernButton? _dismissUpdateButton;

    private void BuildUpdateCard(FlowLayoutPanel page)
    {
        _updateCard = new CardPanel { Height = 240, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16), Visible = false };
        _updateCard.AccessibleName = "Update status";
        var layout = NewCardLayout(_updateCard);

        _updateCardTitle = MakeLabel("Update available", 11.5F, FontStyle.Bold);
        _updateCardTitle.Margin = new Padding(0, 0, 0, 2);
        AddAutoRow(layout, _updateCardTitle);

        _updateCardDetail = MakeLabel(string.Empty, 9F, FontStyle.Regular, "muted");
        _updateCardDetail.AutoSize = false;
        _updateCardDetail.Dock = DockStyle.Fill;
        _updateCardDetail.Height = 42;
        _updateCardDetail.AutoEllipsis = true;
        _updateCardDetail.Margin = new Padding(0, 0, 0, 8);
        AddAutoRow(layout, _updateCardDetail);

        _updateProgress = new InlineProgressBar { Height = 10, Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 4), Visible = false };
        AddAutoRow(layout, _updateProgress);

        _updateProgressLabel = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, "muted");
        _updateProgressLabel.Margin = new Padding(0, 0, 0, 6);
        _updateProgressLabel.Visible = false;
        AddAutoRow(layout, _updateProgressLabel);

        _restartToUpdateButton = new ModernButton { Text = "Restart to update", Kind = ButtonKind.Primary, Size = new Size(168, 38), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point), Margin = new Padding(0, 0, 8, 0) };
        _cancelUpdateButton = new ModernButton { Text = "Cancel download", Kind = ButtonKind.Secondary, Size = new Size(140, 38), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point), Margin = new Padding(0, 0, 8, 0) };
        _retryUpdateButton = new ModernButton { Text = "Try again", Kind = ButtonKind.Primary, Size = new Size(120, 38), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point), Margin = new Padding(0, 0, 8, 0) };
        _dismissUpdateButton = new ModernButton { Text = "Dismiss", Kind = ButtonKind.Link, Size = new Size(88, 38), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point), Margin = new Padding(0) };
        _restartToUpdateButton.Click += (_, _) => ApplyPendingUpdate();
        _cancelUpdateButton.Click += (_, _) => CancelUpdateDownload();
        _retryUpdateButton.Click += async (_, _) => await CheckForUpdatesAsync();
        _dismissUpdateButton.Click += (_, _) => DismissUpdateCard();
        _updateButtons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Margin = new Padding(0, 6, 0, 0), Padding = new Padding(0) };
        _updateButtons.Controls.Add(_restartToUpdateButton);
        _updateButtons.Controls.Add(_cancelUpdateButton);
        _updateButtons.Controls.Add(_retryUpdateButton);
        _updateButtons.Controls.Add(_dismissUpdateButton);
        AddAutoRow(layout, _updateButtons);

        page.Controls.Add(_updateCard);
    }

    private void RelayoutUpdatesPage()
    {
        if (_pages.TryGetValue("Updates", out var page) && page.Visible) LayoutPage(page);
    }

    private void ShowUpdateCard(UpdatePanelState state, string title, string detail)
    {
        if (_updateCard is null || _updateCardTitle is null || _updateCardDetail is null || _updateProgress is null || _updateProgressLabel is null) return;
        _updatePanelState = state;
        _updateCardTitle.Text = title;
        _updateCardDetail.Text = detail;
        _updateCard.Height = state switch
        {
            UpdatePanelState.Downloading => 236,
            UpdatePanelState.Ready => 172,
            UpdatePanelState.Error => 204,
            _ => 200,
        };
        _updateCard.Visible = true;
        _updateProgress.Visible = state == UpdatePanelState.Downloading;
        _updateProgressLabel.Visible = state == UpdatePanelState.Downloading;
        if (_cancelUpdateButton is not null) _cancelUpdateButton.Visible = state == UpdatePanelState.Downloading;
        if (_restartToUpdateButton is not null) _restartToUpdateButton.Visible = state == UpdatePanelState.Ready;
        if (_retryUpdateButton is not null) _retryUpdateButton.Visible = state == UpdatePanelState.Error;
        if (_dismissUpdateButton is not null) _dismissUpdateButton.Visible = state == UpdatePanelState.Error;
        _updateProgressLabel.Text = string.Empty;
        if (state == UpdatePanelState.Downloading) _updateProgress.Value = 0;
        RelayoutUpdatesPage();
    }

    private void HideUpdateCard()
    {
        if (_updateCard is null) return;
        _updateCard.Visible = false;
        if (_updateProgress is not null) _updateProgress.Visible = false;
        if (_updateProgressLabel is not null) _updateProgressLabel.Visible = false;
        _updatePanelState = UpdatePanelState.None;
        RelayoutUpdatesPage();
    }

    private void ShowUpdateDownloading(AvailableUpdate update)
    {
        ShowUpdateCard(UpdatePanelState.Downloading, "Downloading " + update.TagName + "...",
            "You are on v" + AppInfo.VersionText + ". The update is downloaded from GitHub Releases and verified before it installs. It will apply when you exit, or use Restart to update when it is ready.");
        SetUpdateStatus("Downloading " + update.TagName + "...");
    }

    private void ShowUpdateReady(AvailableUpdate update)
    {
        ShowUpdateCard(UpdatePanelState.Ready, "Update " + update.TagName + " is ready",
            "It will install the next time you fully exit (with minimize-to-tray on, use tray → Exit). Or click Restart to update to apply it now.");
        if (_restartToUpdateButton is not null) _restartToUpdateButton.Enabled = true;
    }

    private void ShowUpdateError(string title, string detail)
    {
        ShowUpdateCard(UpdatePanelState.Error, title, detail);
        if (_updateProgress is not null) _updateProgress.Value = 0;
    }

    private void OnUpdateDownloadProgress(UpdateDownloadProgress progress)
    {
        if (IsDisposed || _updatePanelState != UpdatePanelState.Downloading) return;
        var percent = Math.Clamp(progress.Percent, 0, 100);
        if (_updateProgress is not null) _updateProgress.Value = percent;
        if (_updateProgressLabel is not null) _updateProgressLabel.Text = progress.Message + " " + percent + "%";
        SetUpdateStatus(progress.Message + " " + percent + "%");
    }

    private void CancelUpdateDownload()
    {
        try { _updateDownloadCts?.Cancel(); }
        catch (ObjectDisposedException) { }
        if (_cancelUpdateButton is not null) _cancelUpdateButton.Enabled = false;
    }

    private void DismissUpdateCard()
    {
        HideUpdateCard();
        _currentUpdate = null;
        _updateFlowRunning = false;
        SetUpdateBadge(_pendingUpdatePath is not null);
        SetUpdateStatus(_pendingUpdatePath is not null
            ? "The update is still ready. Click Restart to update to apply it, or exit to install it."
            : "Update failed. Click Check for updates to try again.");
        UpdateControlStates(_currentState);
    }

    private async Task CheckForUpdatesAsync()
    {
        if (_maintenanceBusy || _updateFlowRunning || _shutdownStarted) return;
        if (_pendingUpdatePath is not null)
        {
            if (File.Exists(_pendingUpdatePath))
            {
                ApplyPendingUpdate();
                return;
            }
            _pendingUpdatePath = null;
            _pendingUpdateTag = null;
            HideUpdateCard();
            SetUpdateStatus("The staged update is no longer available. Checking GitHub for the latest release...");
            UpdateControlStates(_currentState);
        }
        if (_service.IsActive) return;
        if (!InstallationService.IsRunningInstalled())
        {
            SetUpdateStatus("Updates are available only for the installed app.");
            return;
        }

        CancelAutoUpdateCheck();
        await RunUpdateCheckAsync(automatic: false, _lifetimeCts.Token);
    }

    private async Task CheckForUpdatesOnLaunchAsync()
    {
        if (!_settings.CheckForUpdatesOnLaunch || _portable || !InstallationService.IsRunningInstalled()) return;
        if (_maintenanceBusy || _shutdownStarted || _updateFlowRunning) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token);
        _autoUpdateCheckCts = cts;
        try { await RunUpdateCheckAsync(automatic: true, cts.Token); }
        finally
        {
            if (ReferenceEquals(_autoUpdateCheckCts, cts)) _autoUpdateCheckCts = null;
        }
    }

    private async Task RunUpdateCheckAsync(bool automatic, CancellationToken token)
    {
        if (_updateFlowRunning || _shutdownStarted || IsDisposed) return;
        _updateFlowRunning = true;
        if (!automatic) _maintenanceBusy = true;
        UpdateControlStates(_currentState);
        try
        {
            HideUpdateCard();
            _currentUpdate = null;
            SetUpdateStatus("Checking GitHub for the latest release...");
            var latest = await UpdateService.GetLatestAvailableAsync(AppInfo.Version, token);
            if (IsDisposed || _shutdownStarted || token.IsCancellationRequested) return;
            if (latest is null)
            {
                SetUpdateBadge(false);
                SetUpdateStatus("You are up to date (v" + AppInfo.VersionText + ").");
                return;
            }

            _currentUpdate = latest;
            SetUpdateBadge(true);
            AppLog.Info((automatic ? "UPDATE_AVAILABLE_ON_LAUNCH: " : "UPDATE_AVAILABLE: ") + latest.TagName);
            using var downloadCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            _updateDownloadCts = downloadCts;
            ShowUpdateDownloading(latest);
            string downloadedPath;
            try
            {
                var progress = new Progress<UpdateDownloadProgress>(OnUpdateDownloadProgress);
                downloadedPath = await UpdateService.DownloadAndVerifyAsync(latest, progress, downloadCts.Token);
            }
            catch (OperationCanceledException) when (downloadCts.IsCancellationRequested && !token.IsCancellationRequested)
            {
                AppLog.Info("UPDATE_DOWNLOAD_CANCELLED: " + latest.TagName);
                _currentUpdate = null;
                HideUpdateCard();
                SetUpdateBadge(false);
                SetUpdateStatus("Update download cancelled. Click Check for updates to try again.");
                return;
            }
            finally
            {
                _updateDownloadCts = null;
            }

            if (IsDisposed || _shutdownStarted) return;
            _pendingUpdatePath = downloadedPath;
            _pendingUpdateTag = latest.TagName;
            AppLog.Info("UPDATE_STAGED: " + latest.TagName);
            ShowUpdateReady(latest);
            var exitHint = _settings.MinimizeToTray ? " (tray → Exit)" : "";
            SetUpdateStatus("Version " + latest.TagName + " is ready. It will install when you exit" + exitHint + ", or click Restart to update to apply it now.");
            if (!Visible || WindowState == FormWindowState.Minimized)
                ShowBalloon("Update " + latest.TagName + " is ready. Use Exit from the tray to install it.");
        }
        catch (OperationCanceledException) when (_shutdownStarted || token.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            AppLog.Error((automatic ? "UPDATE_ON_LAUNCH_FAILED: " : "UPDATE_FAILED: ") + ex);
            if (!IsDisposed && !_shutdownStarted)
            {
                SetUpdateStatus("Update failed: " + ex.Message);
                SetUpdateBadge(_pendingUpdatePath is not null);
                if (automatic)
                {
                    HideUpdateCard();
                    if (!Visible) ShowBalloon("Could not check for or download updates. Open Updates to try again.");
                }
                else
                {
                    ShowUpdateError("Update failed", ex.Message);
                }
            }
        }
        finally
        {
            _updateFlowRunning = false;
            _updateDownloadCts = null;
            if (!automatic) _maintenanceBusy = false;
            if (!IsDisposed && !_exitRequested && !_shutdownStarted) UpdateControlStates(_currentState);
        }
    }

    private void ApplyPendingUpdate()
    {
        if (_maintenanceBusy || _updateFlowRunning || _service.IsActive || _shutdownStarted) return;
        var path = _pendingUpdatePath;
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            _pendingUpdatePath = null;
            _pendingUpdateTag = null;
            HideUpdateCard();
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
            SetUpdateBadge(_pendingUpdatePath is not null);
            ShowUpdateError("Could not start the update", ex.Message);
            UpdateControlStates(_currentState);
        }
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
            // No popup during exit: log it; the next launch check will offer the update again.
            AppLog.Error("UPDATE_ON_EXIT_FAILED: " + ex);
        }
    }

    private void CancelAutoUpdateCheck()
    {
        try { _autoUpdateCheckCts?.Cancel(); }
        catch (ObjectDisposedException) { }
    }
}
