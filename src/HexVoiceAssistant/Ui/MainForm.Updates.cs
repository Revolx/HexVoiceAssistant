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

    private CardPanel? _updateTopCard;
    private TableLayoutPanel? _updateTopLayout;
    private InlineProgressBar? _updateProgress;
    private Label? _updateProgressLabel;
    private FlowLayoutPanel? _updateActionRow;
    private ModernButton? _cancelUpdateButton;
    private ModernButton? _retryUpdateButton;
    private ModernButton? _dismissUpdateButton;
    private ModernButton? _openStoreButton;
    private ModernButton? _whatsNewButton;
    private TableLayoutPanel? _whatsNewPanel;
    private Version _whatsNewCurrent = new(0, 0, 0, 0);
    private IReadOnlyList<WhatsNewEntry> _whatsNewEntries = Array.Empty<WhatsNewEntry>();
    private Version? _whatsNewPreviousVersion;
    private bool _whatsNewExpanded;

    /// <summary>Runs before the layout is built: decides whether this launch follows an update and loads What's new entries.</summary>
    private void InitializeWhatsNew()
    {
        var pending = WhatsNew.ConsumePendingUpdate();
        _whatsNewCurrent = VersionUtil.Normalize(AppInfo.Version);
        _whatsNewPreviousVersion = null;
        var updated = false;
        if (pending.Pending)
        {
            updated = true;
            _whatsNewPreviousVersion = pending.FromVersion;
        }
        else if (VersionUtil.TryParseTag(_settings.LastRunVersion, out var lastSeen))
        {
            var normalizedLast = VersionUtil.Normalize(lastSeen);
            if (normalizedLast < _whatsNewCurrent)
            {
                updated = true;
                _whatsNewPreviousVersion = normalizedLast;
            }
        }
        _whatsNewEntries = updated ? WhatsNew.ForUpdate(_whatsNewCurrent, _whatsNewPreviousVersion) : Array.Empty<WhatsNewEntry>();
        _whatsNewExpanded = _whatsNewEntries.Count > 0;
        if (!string.Equals(_settings.LastRunVersion, AppInfo.VersionText, StringComparison.Ordinal))
        {
            _settings.LastRunVersion = AppInfo.VersionText;
            try { SettingsStore.Save(_settings); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                AppLog.Warn("LAST_RUN_VERSION_SAVE_FAILED: " + ex.Message);
            }
        }
    }

    /// <summary>Status bar, progress, and inline actions that live inside the top version card (no separate update box).</summary>
    private void AddUpdateStateControls(TableLayoutPanel layout)
    {
        _updateProgress = new InlineProgressBar { Height = 10, Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 4), Visible = false };
        AddAutoRow(layout, _updateProgress);

        _updateProgressLabel = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, "muted");
        _updateProgressLabel.Margin = new Padding(0, 0, 0, 6);
        _updateProgressLabel.Visible = false;
        AddAutoRow(layout, _updateProgressLabel);

        _cancelUpdateButton = new ModernButton { Text = "Cancel download", Kind = ButtonKind.Secondary, Size = new Size(140, 34), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point), Margin = new Padding(0, 0, 8, 0), Visible = false };
        _retryUpdateButton = new ModernButton { Text = "Try again", Kind = ButtonKind.Primary, Size = new Size(112, 34), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point), Margin = new Padding(0, 0, 8, 0), Visible = false };
        _dismissUpdateButton = new ModernButton { Text = "Dismiss", Kind = ButtonKind.Link, Size = new Size(84, 34), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point), Margin = new Padding(0), Visible = false };
        _openStoreButton = new ModernButton { Text = StoreMode.OpenStoreButtonText, Kind = ButtonKind.Secondary, Size = new Size(184, 34), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point), Margin = new Padding(0, 0, 8, 0), Visible = false };
        _cancelUpdateButton.Click += (_, _) => CancelUpdateDownload();
        _retryUpdateButton.Click += async (_, _) => await CheckForUpdatesAsync();
        _dismissUpdateButton.Click += (_, _) => DismissUpdateCard();
        _openStoreButton.Click += (_, _) => OpenStoreUpdatesPage();
        _updateActionRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Margin = new Padding(0, 4, 0, 2), Padding = new Padding(0), Visible = false };
        _updateActionRow.Controls.Add(_cancelUpdateButton);
        _updateActionRow.Controls.Add(_retryUpdateButton);
        _updateActionRow.Controls.Add(_dismissUpdateButton);
        _updateActionRow.Controls.Add(_openStoreButton);
        AddAutoRow(layout, _updateActionRow);
    }

    /// <summary>The small "What's new" summary that appears inside the version card after an update.</summary>
    private void AddWhatsNewControls(TableLayoutPanel layout)
    {
        _whatsNewPanel = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 0,
            Padding = new Padding(14, 10, 14, 10),
            Margin = new Padding(0, 8, 0, 0),
            Visible = false,
            AccessibleName = "What's new summary",
        };
        AddAutoRow(layout, _whatsNewPanel);
    }

    private void RefreshWhatsNewUi()
    {
        if (_whatsNewButton is null || _whatsNewPanel is null) return;
        if (_whatsNewEntries.Count == 0 && _whatsNewExpanded)
            _whatsNewEntries = WhatsNew.ForCurrent(_whatsNewCurrent);
        var hasAny = _whatsNewEntries.Count > 0 || WhatsNew.ForCurrent(_whatsNewCurrent).Count > 0;
        _whatsNewButton.Visible = hasAny;
        _whatsNewButton.Text = _whatsNewExpanded ? "Hide what's new" : "What's new";
        _whatsNewPanel.Visible = _whatsNewExpanded && _whatsNewEntries.Count > 0;
        if (_whatsNewPanel.Visible) RebuildWhatsNewPanel();
        RelayoutUpdateCard();
    }

    private void ToggleWhatsNew()
    {
        if (!_whatsNewExpanded && _whatsNewEntries.Count == 0)
            _whatsNewEntries = WhatsNew.ForCurrent(_whatsNewCurrent);
        if (_whatsNewEntries.Count == 0) return;
        _whatsNewExpanded = !_whatsNewExpanded;
        RefreshWhatsNewUi();
    }

    private void CollapseWhatsNew()
    {
        _whatsNewExpanded = false;
        RefreshWhatsNewUi();
    }

    private void RebuildWhatsNewPanel()
    {
        if (_whatsNewPanel is null) return;
        _whatsNewPanel.SuspendLayout();
        try
        {
            var old = _whatsNewPanel.Controls.Cast<Control>().ToArray();
            _whatsNewPanel.Controls.Clear();
            _whatsNewPanel.RowCount = 0;
            _whatsNewPanel.RowStyles.Clear();
            foreach (var control in old) control.Dispose();
            var tint = UiDrawing.Blend(_palette.CardBackground, _palette.Accent, _palette.IsDark ? 0.09 : 0.06);
            _whatsNewPanel.BackColor = tint;
            var entries = _whatsNewEntries;

            Label Tinted(string text, float size, FontStyle style, string? tag, int topMargin = 0)
            {
                var label = MakeLabel(text, size, style, tag);
                label.BackColor = tint;
                label.MaximumSize = new Size(560, 0);
                label.Margin = new Padding(0, topMargin, 0, 2);
                return label;
            }

            var header = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 2), Padding = new Padding(0), BackColor = tint };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var titleText = entries.Count == 1 ? "What's new in " + entries[0].VersionText : "What's new";
            var title = Tinted(titleText, 10F, FontStyle.Bold, null);
            title.MaximumSize = new Size(470, 0);
            title.Margin = new Padding(0, 2, 8, 0);
            var hide = new ModernButton { Text = "Hide", Kind = ButtonKind.Link, Size = new Size(56, 26), Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point), Margin = new Padding(0), AccessibleName = "Hide what's new" };
            hide.ApplyTheme(_palette, tint);
            hide.Click += (_, _) => CollapseWhatsNew();
            header.Controls.Add(title, 0, 0);
            header.Controls.Add(hide, 1, 0);
            AddWhatsNewRow(_whatsNewPanel, header);
            foreach (var entry in entries)
            {
                if (entries.Count > 1)
                    AddWhatsNewRow(_whatsNewPanel, Tinted("Version " + entry.VersionText, 9.25F, FontStyle.Bold, "accent", 7));
                foreach (var change in entry.Changes.Take(5))
                    AddWhatsNewRow(_whatsNewPanel, Tinted("•  " + change, 8.75F, FontStyle.Regular, null));
            }
        }
        finally
        {
            _whatsNewPanel.ResumeLayout(true);
        }
    }

    private static void AddWhatsNewRow(TableLayoutPanel panel, Control control)
    {
        var row = panel.RowCount;
        panel.RowCount = row + 1;
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.Controls.Add(control, 0, row);
    }

    private void RelayoutUpdatesPage()
    {
        if (_pages.TryGetValue("Updates", out var page) && page.Visible) LayoutPage(page);
    }

    /// <summary>Fits the version card to its visible contents (status, progress, actions, and What's new).</summary>
    private void RelayoutUpdateCard()
    {
        if (_updateTopCard is null || _updateTopLayout is null || _updateTopCard.IsDisposed) return;
        var width = _updateTopCard.ClientSize.Width > 0 ? _updateTopCard.ClientSize.Width - _updateTopCard.Padding.Horizontal : 620;
        var height = _updateTopCard.Padding.Vertical;
        foreach (Control child in _updateTopLayout.Controls)
        {
            if (!child.Visible) continue;
            var childHeight = child.AutoSize ? child.PreferredSize.Height : child.Height;
            if (child is Label label && label.AutoSize)
            {
                var maxWidth = label.MaximumSize.Width > 0 ? Math.Min(label.MaximumSize.Width, width) : width;
                childHeight = label.GetPreferredSize(new Size(Math.Max(80, maxWidth), 0)).Height;
            }
            height += childHeight + child.Margin.Vertical;
        }
        var newHeight = Math.Max(176, height + 6);
        if (_updateTopCard.Height == newHeight)
        {
            // Height is the only thing that affects the page layout. Status text / progress visibility often
            // changes while the card keeps the same height; forcing a page relayout for that made clicking
            // Check for updates flash the whole page. Inner control layout still updates on its own.
            return;
        }
        _updateTopCard.Height = newHeight;
        RelayoutUpdatesPage();
    }

    private void ShowUpdateCardState(UpdatePanelState state)
    {
        _updatePanelState = state;
    }

    private void HideUpdateStateControls()
    {
        if (_updateProgress is not null)
        {
            _updateProgress.Visible = false;
            _updateProgress.Value = 0;
        }
        if (_updateProgressLabel is not null)
        {
            _updateProgressLabel.Visible = false;
            _updateProgressLabel.Text = string.Empty;
        }
        if (_cancelUpdateButton is not null) _cancelUpdateButton.Visible = false;
        if (_retryUpdateButton is not null) _retryUpdateButton.Visible = false;
        if (_dismissUpdateButton is not null) _dismissUpdateButton.Visible = false;
        if (_openStoreButton is not null) _openStoreButton.Visible = false;
        if (_updateActionRow is not null) _updateActionRow.Visible = false;
    }

    private void HideUpdateCard()
    {
        HideUpdateStateControls();
        _updatePanelState = UpdatePanelState.None;
        RelayoutUpdateCard();
    }

    private void ShowUpdateDownloading(AvailableUpdate update)
    {
        _updatePanelState = UpdatePanelState.Downloading;
        HideUpdateStateControls();
        if (_updateProgress is not null) { _updateProgress.Visible = true; _updateProgress.Value = 0; }
        if (_updateProgressLabel is not null) { _updateProgressLabel.Visible = true; _updateProgressLabel.Text = "Preparing download..."; }
        if (_cancelUpdateButton is not null) { _cancelUpdateButton.Visible = true; _cancelUpdateButton.Enabled = true; }
        if (_updateActionRow is not null) _updateActionRow.Visible = true;
        SetUpdateStatus("Downloading " + update.TagName + "...", "accent");
        RelayoutUpdateCard();
        UpdateControlStates(_currentState);
    }

    private void ShowUpdateReady(AvailableUpdate update)
    {
        _updatePanelState = UpdatePanelState.Ready;
        HideUpdateStateControls();
        var exitHint = _settings.MinimizeToTray ? " (tray → Exit)" : "";
        SetUpdateStatus("Update " + update.TagName + " is ready. It will install when you exit" + exitHint + ", or click Restart to update to apply it now.", "success");
        RelayoutUpdateCard();
        UpdateControlStates(_currentState);
    }

    private void ShowUpdateError(string title, string detail)
    {
        _updatePanelState = UpdatePanelState.Error;
        HideUpdateStateControls();
        if (_retryUpdateButton is not null) _retryUpdateButton.Visible = true;
        if (_dismissUpdateButton is not null) _dismissUpdateButton.Visible = true;
        if (_updateActionRow is not null) _updateActionRow.Visible = true;
        SetUpdateStatus(title + (string.IsNullOrWhiteSpace(detail) ? string.Empty : ": " + detail), "danger");
        RelayoutUpdateCard();
    }

    private void OnUpdateDownloadProgress(UpdateDownloadProgress progress)
    {
        if (IsDisposed || _updatePanelState != UpdatePanelState.Downloading) return;
        var percent = Math.Clamp(progress.Percent, 0, 100);
        if (_updateProgress is not null) _updateProgress.Value = percent;
        if (_updateProgressLabel is not null) _updateProgressLabel.Text = progress.Message + " " + percent + "%";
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
        if (StoreMode.IsPackaged)
        {
            // 0.52 Store build: check the Store for a newer version in place. Never open the Store update panel
            // automatically; the optional Open Microsoft Store button is the only path to the Store page.
            await CheckStoreUpdatesAsync();
            return;
        }
        if (_pendingUpdatePath is not null)
        {
            // A staged update can only be applied after the assistant stops. Check for updates stays usable while
            // the assistant is active, so reaching here with pending + active should explain what to do instead of
            // silently returning.
            if (_service.IsActive)
            {
                SetUpdateStatus("The update is ready. Stop the assistant, then click Restart to update, or exit to install it.", "warning");
                return;
            }
            if (File.Exists(_pendingUpdatePath))
            {
                ApplyPendingUpdate();
                return;
            }
            _pendingUpdatePath = null;
            _pendingUpdateTag = null;
            HideUpdateCard();
            SetUpdateStatus("The staged update is no longer available. Checking GitHub for the latest release...", "warning");
            UpdateControlStates(_currentState);
        }
        if (!InstallationService.IsRunningInstalled())
        {
            SetUpdateStatus("Updates are available only for the installed app.", "warning");
            return;
        }

        CancelAutoUpdateCheck();
        await RunUpdateCheckAsync(automatic: false, _lifetimeCts.Token);
    }

    /// <summary>
    /// 0.52 Store-mode Check for updates: asks the Microsoft Store package-update API whether a newer version exists,
    /// then reports the result in the version card. It never opens the Store update panel or runs the GitHub updater.
    /// 0.53: the same check also runs quietly at launch when the setting is on (badge on Updates, no popup, no Store
    /// window; a failed automatic check leaves the initial card copy intact).
    /// </summary>
    private Task CheckStoreUpdatesAsync() => RunStoreUpdateCheckAsync(automatic: false, _lifetimeCts.Token);

    private async Task RunStoreUpdateCheckAsync(bool automatic, CancellationToken token)
    {
        if (_updateFlowRunning || _shutdownStarted || IsDisposed) return;
        _updateFlowRunning = true;
        AppLog.Info(automatic ? "STORE_UPDATE_AUTO_CHECK_REQUESTED" : "STORE_UPDATE_CHECK_REQUESTED");
        UpdateControlStates(_currentState);
        try
        {
            if (!automatic)
            {
                HideUpdateCard();
                SetUpdateStatus(StoreMode.UpdatesCheckingStatus, "accent");
                RelayoutUpdateCard();
            }
            var result = await StoreUpdateService.CheckAsync(token);
            if (IsDisposed || _shutdownStarted || token.IsCancellationRequested) return;

            switch (result.Outcome)
            {
                case StoreUpdateCheckOutcome.UpdateAvailable:
                    SetUpdateBadge(true);
                    SetUpdateStatus(StoreMode.UpdatesAvailableStatus, "success");
                    // Only an explicit click on this optional button opens the Store downloads/updates page.
                    if (_openStoreButton is not null) _openStoreButton.Visible = true;
                    if (_updateActionRow is not null) _updateActionRow.Visible = true;
                    AppLog.Info(automatic ? "STORE_UPDATE_AUTO_CHECK_AVAILABLE" : "STORE_UPDATE_CHECK_AVAILABLE");
                    break;
                case StoreUpdateCheckOutcome.UpToDate:
                    SetUpdateBadge(false);
                    SetUpdateStatus("You are up to date (v" + AppInfo.VersionText + ").", "success");
                    AppLog.Info(automatic ? "STORE_UPDATE_AUTO_CHECK_UP_TO_DATE" : "STORE_UPDATE_CHECK_UP_TO_DATE");
                    break;
                default:
                    AppLog.Warn("STORE_UPDATE_CHECK_DETAIL: " + result.Detail);
                    if (automatic)
                    {
                        // Quiet launch check: keep the initial card copy and raise no failure warning.
                        AppLog.Warn("STORE_UPDATE_AUTO_CHECK_FAILED");
                    }
                    else
                    {
                        SetUpdateBadge(false);
                        SetUpdateStatus(StoreMode.UpdatesCheckFailedStatus, "warning");
                    }
                    break;
            }
            RelayoutUpdateCard();
        }
        catch (OperationCanceledException) when (_shutdownStarted || token.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            AppLog.Error("STORE_UPDATE_CHECK_FAILED: " + ex);
            if (!IsDisposed && !_shutdownStarted)
            {
                if (!automatic)
                {
                    SetUpdateBadge(false);
                    SetUpdateStatus(StoreMode.UpdatesCheckFailedStatus, "warning");
                    RelayoutUpdateCard();
                }
                else AppLog.Warn("STORE_UPDATE_AUTO_CHECK_FAILED");
            }
        }
        finally
        {
            _updateFlowRunning = false;
            if (!IsDisposed && !_exitRequested && !_shutdownStarted) UpdateControlStates(_currentState);
        }
    }

    /// <summary>
    /// Optional Store-mode action shown only after a Store update is reported: opens the Microsoft Store updates page.
    /// Checking for updates never calls this automatically.
    /// </summary>
    private void OpenStoreUpdatesPage()
    {
        if (_updateFlowRunning || _shutdownStarted) return;
        AppLog.Info("STORE_UPDATES_REQUESTED");
        if (StoreMode.OpenUpdatesPage())
            SetUpdateStatus(StoreMode.UpdatesOpeningStatus, "accent");
        else
            SetUpdateStatus(StoreMode.UpdatesOpenFailedStatus, "warning"); // no failure popup in Store mode
        RelayoutUpdateCard();
        UpdateControlStates(_currentState);
    }

    private async Task CheckForUpdatesOnLaunchAsync()
    {
        if (StoreMode.IsPackaged)
        {
            // 0.53: Store launch check only asks the Store API (no GitHub, no download/install). It is quiet: no
            // popup, no Store window; an available update raises the Updates badge. The setting toggle controls it.
            if (!_settings.CheckForUpdatesOnLaunch || _portable) return;
            if (_maintenanceBusy || _shutdownStarted || _updateFlowRunning || IsDisposed) return;
            using var storeCts = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token);
            _autoUpdateCheckCts = storeCts;
            try { await RunStoreUpdateCheckAsync(automatic: true, storeCts.Token); }
            finally
            {
                if (ReferenceEquals(_autoUpdateCheckCts, storeCts)) _autoUpdateCheckCts = null;
            }
            return;
        }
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
        if (StoreMode.IsPackaged) return; // defence in depth: no GitHub network/update path in the Store build
        _updateFlowRunning = true;
        if (!automatic) _maintenanceBusy = true;
        UpdateControlStates(_currentState);
        try
        {
            HideUpdateCard();
            _currentUpdate = null;
            SetUpdateStatus("Checking GitHub for the latest release...", "accent");
            var latest = await UpdateService.GetLatestAvailableAsync(AppInfo.Version, token);
            if (IsDisposed || _shutdownStarted || token.IsCancellationRequested) return;
            if (latest is null)
            {
                SetUpdateBadge(false);
                SetUpdateStatus("You are up to date (v" + AppInfo.VersionText + ").", "success");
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
                SetUpdateStatus("Update download cancelled. Click Check for updates to try again.", "muted");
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
        if (StoreMode.IsPackaged) return; // defence in depth: no custom updater launch in the Store build
        var path = _pendingUpdatePath;
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            _pendingUpdatePath = null;
            _pendingUpdateTag = null;
            HideUpdateCard();
            SetUpdateStatus("The staged update is no longer available. Click Check for updates to download it again.", "warning");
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
            SetUpdateBadge(_pendingUpdatePath is not null);
            ShowUpdateError("Could not start the update", ex.Message);
            UpdateControlStates(_currentState);
        }
    }

    private void LaunchPendingUpdateOnExit()
    {
        if (StoreMode.IsPackaged) return;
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
