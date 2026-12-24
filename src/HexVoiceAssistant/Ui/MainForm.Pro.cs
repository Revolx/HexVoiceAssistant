using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal sealed partial class MainForm
{
    /// <summary>
    /// 0.46: visible label for the Profiles &amp; backup button. ModernButton paints with TextFormatFlags.NoPrefix, so
    /// a single &amp; is shown literally (the old &quot;&amp;&amp;&quot; rendered as two). The explicit AccessibleName keeps
    /// the same single-&amp; text in UI Automation instead of letting Button treat &amp;b as a mnemonic prefix.
    /// </summary>
    internal const string ProProfilesButtonText = "Manage profiles & backups...";

    private readonly ModernButton _proUnlockButton = new() { Text = "Unlock Pro", Kind = ButtonKind.Primary, Size = new Size(176, 40), Margin = new Padding(0, 0, 8, 8), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _proRefreshButton = new() { Text = "Refresh licence", Kind = ButtonKind.Link, Size = new Size(140, 40), Margin = new Padding(0, 0, 8, 8), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _proRedeemButton = new() { Text = "Redeem a code", AccessibleName = "Redeem a code", Kind = ButtonKind.Secondary, Size = new Size(142, 40), Margin = new Padding(0, 0, 8, 8), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _proRoutinesButton = new() { Text = "Manage routines...", Kind = ButtonKind.Secondary, Size = new Size(176, 38), Margin = new Padding(0, 0, 8, 8), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _proAlertsButton = new() { Text = "Configure alerts...", Kind = ButtonKind.Secondary, Size = new Size(176, 38), Margin = new Padding(0, 0, 8, 8), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _proProfilesButton = new() { Text = ProProfilesButtonText, AccessibleName = ProProfilesButtonText, Kind = ButtonKind.Secondary, Size = new Size(226, 38), Margin = new Padding(0, 0, 8, 8), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private Label _proStatusLabel = null!;
    private Label _proDetailLabel = null!;
    private Label _proRoutinesSummary = null!;
    private Label _proAlertsSummary = null!;
    private Label _proProfilesSummary = null!;
    private Label _proPurchaseNote = null!;
    private SystemAlertMonitor? _alertsMonitor;
    private RoutineScheduler? _routineScheduler;
    private bool _proRoutineSchedulerStarted;
    private bool _proIntegrationStarted;
    private bool _proPurchaseBusy;
    private bool _proRedeemDialogOpen;
    private bool _proMonitorStarted;
    private ProBadge? _proBadge;

    private void BuildProPage()
    {
        var page = CreatePage("Pro");

        // 1. Edition / purchase card.
        var edition = new CardPanel { Height = 260, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        edition.AccessibleName = "Hex Voice Assistant Pro";
        var editionLayout = NewCardLayout(edition);
        AddCardTitle(editionLayout, "Hex Voice Assistant Pro", "The core app stays free. Pro removes the free limits and adds routines, alerts, profiles, backup, App actions, screenshots by voice, window control, brightness by voice and custom colour themes.");
        _proStatusLabel = MakeLabel("Checking your licence...", 14F, FontStyle.Bold, "accent");
        _proStatusLabel.AutoSize = true;
        _proStatusLabel.MaximumSize = new Size(620, 0);
        _proStatusLabel.Margin = new Padding(0, 2, 0, 4);
        AddAutoRow(editionLayout, _proStatusLabel);
        _proDetailLabel = MakeLabel("", 9F, FontStyle.Regular, "muted");
        _proDetailLabel.AutoSize = true;
        _proDetailLabel.MaximumSize = new Size(620, 0);
        _proDetailLabel.Margin = new Padding(0, 0, 0, 2);
        AddAutoRow(editionLayout, _proDetailLabel);
        AddAutoRow(editionLayout, MakeButtonRow(_proUnlockButton, _proRedeemButton, _proRefreshButton));
        _proPurchaseNote = MakeLabel("Unlock Pro is a one-time purchase through the Microsoft Store. Prices are shown in your local currency by the Store; Microsoft handles payment, tax and refunds. Pro follows your Microsoft Store account - or redeem a Pro code to unlock Pro on this PC only. A code is not a purchase.", 8.75F, FontStyle.Regular, "muted");
        _proPurchaseNote.AutoSize = true;
        _proPurchaseNote.MaximumSize = new Size(620, 0);
        _proPurchaseNote.Margin = new Padding(0, 2, 0, 0);
        AddAutoRow(editionLayout, _proPurchaseNote);
        _proUnlockButton.Click += async (_, _) => await UnlockProAsync();
        _proRedeemButton.Click += async (_, _) => await OpenProRedeemAsync();
        _proRefreshButton.Click += async (_, _) => await RefreshProLicenceAsync();
        page.Controls.Add(edition);

        // 2. 0.40 free vs Pro limits summary + account copy. The card auto-fits its wrapped labels at every width.
        var more = new CardPanel { Height = 240, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        more.AccessibleName = "More with Pro";
        var moreLayout = NewCardLayout(more);
        AddCardTitle(moreLayout, "More with Pro", "Free covers the essentials. Pro removes the limits and adds the power tools.");
        var limitApplications = MakeLabel("Applications: up to 20 on Free \u2014 unlimited with Pro.", 9.25F, FontStyle.Regular);
        limitApplications.AutoSize = true;
        limitApplications.MaximumSize = new Size(620, 0);
        limitApplications.Margin = new Padding(0, 2, 0, 2);
        AddAutoRow(moreLayout, limitApplications);
        var limitHistory = MakeLabel("Activity history: the 2 most recent commands on Free \u2014 20 recent on Pro, or Unlimited in Settings.", 9.25F, FontStyle.Regular);
        limitHistory.AutoSize = true;
        limitHistory.MaximumSize = new Size(620, 0);
        limitHistory.Margin = new Padding(0, 2, 0, 2);
        AddAutoRow(moreLayout, limitHistory);
        var limitSystem = MakeLabel("System Detailed view: 2 free previews \u2014 unlimited with Pro.", 9.25F, FontStyle.Regular);
        limitSystem.AutoSize = true;
        limitSystem.MaximumSize = new Size(620, 0);
        limitSystem.Margin = new Padding(0, 2, 0, 2);
        AddAutoRow(moreLayout, limitSystem);
        var limitAlso = MakeLabel("Also included with Pro: Voice Routines, System alerts, command profiles & backup, App actions, screenshots by voice, window control by voice, and brightness by voice, plus custom colour themes.", 9.25F, FontStyle.Regular);
        limitAlso.AutoSize = true;
        limitAlso.MaximumSize = new Size(620, 0);
        limitAlso.Margin = new Padding(0, 2, 0, 6);
        AddAutoRow(moreLayout, limitAlso);
        var accountNote = MakeLabel("No separate Hex account: Pro follows your Microsoft Store account. A redeemed Pro code unlocks Pro on this PC only. Your routines, alerts, profiles, history and settings stay on this PC.", 8.75F, FontStyle.Regular, "muted");
        accountNote.AutoSize = true;
        accountNote.MaximumSize = new Size(620, 0);
        accountNote.Margin = new Padding(0, 4, 0, 0);
        AddAutoRow(moreLayout, accountNote);
        page.Controls.Add(more);

        // 3. Voice Routines.
        var routines = new CardPanel { Height = 190, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        routines.AccessibleName = "Voice Routines";
        var routinesLayout = NewCardLayout(routines);
        AddCardTitle(routinesLayout, "Voice Routines", "Chain existing voice commands into one phrase, run them on a schedule, or both: for example say \"start work\" to open your apps, set the volume and arrange the desktop in order. Choose Add action to pick an app, a common task or your own command. Schedules run only while Hex Voice Assistant is open.");
        _proRoutinesSummary = MakeLabel("", 9F, FontStyle.Regular, "muted");
        _proRoutinesSummary.AutoSize = true;
        _proRoutinesSummary.MaximumSize = new Size(620, 0);
        _proRoutinesSummary.Margin = new Padding(0, 2, 0, 3);
        AddAutoRow(routinesLayout, _proRoutinesSummary);
        AddAutoRow(routinesLayout, MakeButtonRow(_proRoutinesButton));
        _proRoutinesButton.Click += (_, _) => OpenProRoutines();
        page.Controls.Add(routines);

        // 4. System alerts.
        var alerts = new CardPanel { Height = 190, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        alerts.AccessibleName = "System alerts";
        var alertsLayout = NewCardLayout(alerts);
        AddCardTitle(alertsLayout, "System alerts", "Get a tray notification when CPU or memory usage stays high, or when a fixed drive is running low on free space. Alerts run only while Hex Voice Assistant is open.");
        _proAlertsSummary = MakeLabel("", 9F, FontStyle.Regular, "muted");
        _proAlertsSummary.AutoSize = true;
        _proAlertsSummary.MaximumSize = new Size(620, 0);
        _proAlertsSummary.Margin = new Padding(0, 2, 0, 3);
        AddAutoRow(alertsLayout, _proAlertsSummary);
        AddAutoRow(alertsLayout, MakeButtonRow(_proAlertsButton));
        _proAlertsButton.Click += (_, _) => OpenProAlerts();
        page.Controls.Add(alerts);

        // 5. Command profiles + backup.
        var profiles = new CardPanel { Height = 190, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        profiles.AccessibleName = "Command profiles and backup";
        var profilesLayout = NewCardLayout(profiles);
        AddCardTitle(profilesLayout, "Command profiles & backup", "Save the current Commands list as a named profile, switch between profiles, and export a portable backup of your commands, routines, alert settings and profiles. Import restores them on another PC.");
        _proProfilesSummary = MakeLabel("Save, switch, export and import your command setup.", 9F, FontStyle.Regular, "muted");
        _proProfilesSummary.AutoSize = true;
        _proProfilesSummary.MaximumSize = new Size(620, 0);
        _proProfilesSummary.Margin = new Padding(0, 2, 0, 3);
        AddAutoRow(profilesLayout, _proProfilesSummary);
        AddAutoRow(profilesLayout, MakeButtonRow(_proProfilesButton));
        _proProfilesButton.Click += (_, _) => OpenProProfiles();
        page.Controls.Add(profiles);
    }

    /// <summary>Starts the Pro licence refresh and the system-alert monitor once the tray exists.</summary>
    private void InitializeProIntegration()
    {
        if (_proIntegrationStarted) return;
        _proIntegrationStarted = true;
        ProEntitlement.Changed += OnProEntitlementChanged;
        try
        {
            _alertsMonitor = new SystemAlertMonitor(OnProAlert);
        }
        catch (Exception ex)
        {
            AppLog.Warn("ALERTS_INIT_FAILED: " + ex.Message);
            _alertsMonitor = null;
        }
        try
        {
            // 0.46: an in-app schedule runner; started only while Pro is unlocked (see SyncProRoutineScheduler), and
            // independent of whether the assistant is listening. Runs the normal routine step pipeline via the service.
            _routineScheduler = new RoutineScheduler((routine, token) => _service.RunScheduledRoutineAsync(routine, token));
        }
        catch (Exception ex)
        {
            AppLog.Warn("ROUTINE_SCHEDULER_INIT_FAILED: " + ex.Message);
            _routineScheduler = null;
        }
        _ = RefreshProLicenceOnStartupAsync();
    }

    private async Task RefreshProLicenceOnStartupAsync()
    {
        try { await ProEntitlement.RefreshAsync(); }
        catch (Exception ex) { AppLog.Warn("PRO_REFRESH_FAILED: " + ex.Message); }
        SyncProAlertMonitor();
        RefreshProUi();
    }

    /// <summary>
    /// System alerts and scheduled routines are Pro: both background monitors run only while Pro is unlocked, and stop
    /// if entitlement goes away. Every entitlement refresh path calls this one sync.
    /// </summary>
    private void SyncProAlertMonitor()
    {
        SyncProRoutineScheduler();
        if (_alertsMonitor is null) return;
        try
        {
            if (ProEntitlement.IsPro)
            {
                if (!_proMonitorStarted)
                {
                    _alertsMonitor.Start();
                    _proMonitorStarted = true;
                }
                else
                {
                    _alertsMonitor.ReloadSettings();
                }
            }
            else if (_proMonitorStarted)
            {
                _alertsMonitor.Stop();
                _proMonitorStarted = false;
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("ALERTS_SYNC_FAILED: " + ex.Message);
        }
    }

    /// <summary>0.46: starts/stops the scheduled-routine timer with the Pro entitlement (same lifecycle as alerts).</summary>
    private void SyncProRoutineScheduler()
    {
        if (_routineScheduler is null) return;
        try
        {
            if (ProEntitlement.IsPro)
            {
                if (!_proRoutineSchedulerStarted)
                {
                    _routineScheduler.Start();
                    _proRoutineSchedulerStarted = true;
                }
            }
            else if (_proRoutineSchedulerStarted)
            {
                _routineScheduler.Stop();
                _proRoutineSchedulerStarted = false;
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("ROUTINE_SCHEDULER_SYNC_FAILED: " + ex.Message);
        }
    }

    private void DisposeProIntegration()
    {
        ProEntitlement.Changed -= OnProEntitlementChanged;
        try { _routineScheduler?.Dispose(); } catch { }
        _routineScheduler = null;
        _proRoutineSchedulerStarted = false;
        try { _alertsMonitor?.Dispose(); } catch { }
        _alertsMonitor = null;
        _proMonitorStarted = false;
    }

    private void OnProEntitlementChanged()
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(OnProEntitlementChanged)); } catch { }
            return;
        }
        SyncProAlertMonitor();
        RefreshProUi();
        RelayoutProPage();
        // 0.40: free-tier limits must re-render immediately when the entitlement changes (history preview, the
        // Commands application note and the System Detailed view label/fallback).
        RefreshHistoryUi();
        RefreshCommandsLimitUi();
        RefreshSystemLimitUi();
        // 0.46: a saved Custom theme locks behind the built-in fallback when Pro lapses and restores when Pro returns.
        RefreshThemeEntitlement();
    }

    private async Task RefreshProLicenceAsync()
    {
        AppLog.Info("PRO_REFRESH_REQUESTED");
        try { await ProEntitlement.RefreshAsync(); }
        catch (Exception ex) { AppLog.Warn("PRO_REFRESH_FAILED: " + ex.Message); }
        SyncProAlertMonitor();
        RefreshProUi();
        RelayoutProPage();
    }

    /// <summary>
    /// 0.43: shows the themed "Redeem a Pro code" dialog. On success the licence file has already been written and
    /// re-verified by the dialog; refresh ProEntitlement so the page (and every gated feature) updates immediately.
    /// </summary>
    private async Task OpenProRedeemAsync()
    {
        if (_proRedeemDialogOpen || IsDisposed) return;
        _proRedeemDialogOpen = true;
        AppLog.Info("PRO_REDEEM_DIALOG_OPENED");
        var redeemed = false;
        try
        {
            using var dialog = new ProRedeemDialog(this, _palette);
            dialog.ShowDialog(this);
            redeemed = dialog.Redeemed;
            AppLog.Info("PRO_REDEEM_DIALOG_CLOSED redeemed=" + (redeemed ? "true" : "false"));
        }
        catch (Exception ex)
        {
            AppLog.Warn("PRO_REDEEM_DIALOG_FAILED: " + ex.GetType().Name + ": " + ex.Message);
            _proDetailLabel.Text = "Could not open the redeem dialog. Try again in a moment.";
            _proDetailLabel.ForeColor = _palette.Warning;
        }
        finally
        {
            _proRedeemDialogOpen = false;
        }

        if (!redeemed) return;

        try { await ProEntitlement.RefreshAsync(); }
        catch (Exception ex) { AppLog.Warn("PRO_REFRESH_FAILED: " + ex.Message); }
        SyncProAlertMonitor();
        RefreshProUi();
        RelayoutProPage();
        if (ProEntitlement.IsPro)
        {
            ShowBalloon("Pro is unlocked on this PC. Unlimited applications, full history, the Detailed System view, Voice Routines, System alerts, command profiles, App actions, screenshots, window control, brightness by voice and custom colour themes are now available.");
        }
        else
        {
            _proDetailLabel.Text = "The code was saved, but Pro could not be unlocked yet. Restart Hex Voice Assistant and try again.";
            _proDetailLabel.ForeColor = _palette.Warning;
            AppLog.Warn("PRO_REDEEM_REFRESH_NOT_PRO");
        }
    }

    private async Task UnlockProAsync()
    {
        if (_proPurchaseBusy) return;
        if (ProEntitlement.IsPro) { RefreshProUi(); return; }
        if (!ProEntitlement.IsStoreBuild)
        {
            AppLog.Info("PRO_PURCHASE_UNAVAILABLE reason=not_store_build");
            RefreshProUi();
            return;
        }
        _proPurchaseBusy = true;
        AppLog.Info("PRO_PURCHASE_STARTED storeId=" + ProEntitlement.AddOnStoreId);
        RefreshProUi();
        try
        {
            var outcome = await ProEntitlement.PurchaseAsync();
            AppLog.Info("PRO_PURCHASE_RESULT outcome=" + outcome.ToString().ToLowerInvariant());
            if (outcome == ProPurchaseOutcome.Succeeded || outcome == ProPurchaseOutcome.AlreadyOwned)
            {
                RefreshProUi();
                RelayoutProPage();
                ShowBalloon("Pro is unlocked. Unlimited applications, full history, the Detailed System view, Voice Routines, System alerts, command profiles and custom colour themes are now available.");
                return;
            }
            RefreshProUi();
            if (outcome == ProPurchaseOutcome.Failed)
            {
                _proDetailLabel.Text = "The Microsoft Store could not finish the purchase. Check your connection and try again.";
                _proDetailLabel.ForeColor = _palette.Warning;
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("PRO_PURCHASE_FAILED: " + ex.Message);
            _proDetailLabel.Text = "The Microsoft Store could not start the purchase. Try again in a moment.";
            _proDetailLabel.ForeColor = _palette.Warning;
        }
        finally
        {
            _proPurchaseBusy = false;
            SyncProAlertMonitor();
            RefreshProUi();
            RelayoutProPage();
        }
    }

    private void RefreshProUi()
    {
        if (IsDisposed) return;
        var pro = ProEntitlement.IsPro;
        // 0.45: the sidebar PRO badge follows the same live entitlement state as this page (startup refresh,
        // ProEntitlement.Changed after a redeem/purchase, and the Refresh licence button all end up here).
        UpdateProBadge(pro);
        if (_proStatusLabel is null) return;
        var store = ProEntitlement.IsStoreBuild;
        var checkedNow = ProEntitlement.HasChecked;
        if (pro)
        {
            _proStatusLabel.Text = "Pro is unlocked";
            _proStatusLabel.ForeColor = _palette.Success;
            _proDetailLabel.Text = ProEntitlement.Detail.Length > 0 ? ProEntitlement.Detail : "Unlimited applications, full history, the Detailed System view, Voice Routines, System alerts, command profiles, App actions, screenshots by voice, window control by voice, brightness by voice and custom colour themes are available.";
            _proDetailLabel.ForeColor = _palette.TextSecondary;
        }
        else if (!checkedNow)
        {
            _proStatusLabel.Text = "Free edition";
            _proStatusLabel.ForeColor = _palette.Accent;
            _proDetailLabel.Text = "Checking whether Pro is unlocked on this PC...";
            _proDetailLabel.ForeColor = _palette.TextSecondary;
        }
        else
        {
            _proStatusLabel.Text = "Free edition";
            _proStatusLabel.ForeColor = _palette.Accent;
            _proDetailLabel.Text = ProEntitlement.Detail.Length > 0 ? ProEntitlement.Detail : "Unlimited applications, full history, the Detailed System view, Voice Routines, System alerts, command profiles, App actions, screenshots by voice, window control by voice, brightness by voice and custom colour themes are Pro features.";
            _proDetailLabel.ForeColor = ProEntitlement.CheckFailed ? _palette.Warning : _palette.TextSecondary;
        }

        _proUnlockButton.Visible = !pro;
        _proUnlockButton.Enabled = store && !_proPurchaseBusy && !pro;
        _proUnlockButton.Text = _proPurchaseBusy ? "Opening Microsoft Store..." : "Unlock Pro - " + ProEntitlement.DisplayPrice;
        _proRefreshButton.Visible = store && !pro;
        _proRefreshButton.Enabled = !_proPurchaseBusy;
        // 0.43: redeem is the only route in the direct build and an alternative to buying in the Store build.
        _proRedeemButton.Visible = !pro;
        _proRedeemButton.Enabled = !_proPurchaseBusy;
        _proPurchaseNote.Visible = !pro;
        _proPurchaseNote.Text = store
            ? "Unlock Pro is a one-time purchase through the Microsoft Store. Prices are shown in your local currency by the Store; Microsoft handles payment, tax and refunds. Pro follows your Microsoft Store account - or redeem a Pro code to unlock Pro on this PC only. A code is not a purchase."
            : "Pro is available in the Microsoft Store version of Hex Voice Assistant. The direct download edition can't buy it through the Store - redeem a Pro code to unlock Pro on this PC, or buy Pro in the Store version.";

        _proRoutinesButton.Enabled = pro;
        _proAlertsButton.Enabled = pro;
        _proProfilesButton.Enabled = pro;
        _proRoutinesSummary.Text = pro ? DescribeProRoutines() : "Pro feature - unlock to create and run multi-step voice routines.";
        _proAlertsSummary.Text = pro ? DescribeProAlerts() : "Pro feature - unlock to configure CPU, memory and low-disk alerts.";
        _proProfilesSummary.Text = pro ? "Save, load and delete command profiles, and export or import a portable backup." : "Pro feature - unlock to save command profiles and export or import backups.";
        if (pro)
        {
            _proRoutinesSummary.ForeColor = _palette.TextSecondary;
            _proAlertsSummary.ForeColor = _palette.TextSecondary;
            _proProfilesSummary.ForeColor = _palette.TextSecondary;
        }
        else
        {
            _proRoutinesSummary.ForeColor = _palette.TextSecondary;
            _proAlertsSummary.ForeColor = _palette.TextSecondary;
            _proProfilesSummary.ForeColor = _palette.TextSecondary;
        }
    }

    private static string DescribeProRoutines()
    {
        try
        {
            var routines = RoutineStore.Load();
            var count = routines.Count;
            if (count == 0) return "No routines yet - choose Manage routines to create your first one.";
            var scheduled = routines.Count(routine => routine.Schedule is not null);
            if (scheduled == 0) return count + (count == 1 ? " routine saved and ready to run by voice." : " routines saved and ready to run by voice.");
            return count + (count == 1 ? " routine saved" : " routines saved") + " - " + scheduled + " scheduled to run while Hex Voice Assistant is open.";
        }
        catch (InvalidDataException)
        {
            return "The routines file needs attention. Open Manage routines to repair it.";
        }
        catch (Exception)
        {
            return "Could not read routines right now.";
        }
    }

    private static string DescribeProAlerts()
    {
        try
        {
            var settings = new AlertSettingsStore().Load();
            if (!settings.Enabled) return "Alerts are off - choose Configure alerts to set thresholds.";
            return "Alerts are on - CPU " + settings.CpuPercent + "%, memory " + settings.MemoryPercent + "%, disk free " + settings.DiskFreePercent + "%, cooldown " + settings.CooldownMinutes + " min.";
        }
        catch (InvalidDataException)
        {
            return "The alerts file needs attention. Open Configure alerts to repair it.";
        }
        catch (Exception)
        {
            return "Could not read alert settings right now.";
        }
    }

    private void RelayoutProPage()
    {
        if (IsDisposed || !IsHandleCreated || _pageSwitchInProgress) return;
        if (!_pages.TryGetValue("Pro", out var page) || page is null || page.IsDisposed || !page.Visible) return;
        _pageLayoutCache.Remove(page);
        LayoutPageCore(page, force: true);
    }

    private void OpenProRoutines()
    {
        if (!RequirePro("Voice Routines")) return;
        try
        {
            using var dialog = new RoutinesDialog(this, _palette);
            dialog.ShowDialog(this);
            AppLog.Info("PRO_ROUTINES_CLOSED changed=" + (dialog.Changed ? "true" : "false"));
            // A saved schedule may already be due: check now instead of waiting for the next timer tick.
            if (dialog.Changed) _routineScheduler?.RequestCheck();
        }
        catch (InvalidDataException ex)
        {
            AppLog.Warn("PRO_ROUTINES_DATA_INVALID: " + ex.Message);
            ShowErrorMessage("Voice Routines", ex.Message);
        }
        RefreshProUi();
        RelayoutProPage();
    }

    private void OpenProAlerts()
    {
        if (!RequirePro("System alerts")) return;
        try
        {
            using var dialog = new ProAlertsDialog(this, _palette);
            dialog.ShowDialog(this);
            if (dialog.Saved)
            {
                if (_proMonitorStarted) _alertsMonitor?.ReloadSettings();
                else SyncProAlertMonitor();
                AppLog.Info("PRO_ALERTS_SAVED");
            }
        }
        catch (InvalidDataException ex)
        {
            AppLog.Warn("PRO_ALERTS_DATA_INVALID: " + ex.Message);
            ShowErrorMessage("System alerts", ex.Message);
        }
        RefreshProUi();
        RelayoutProPage();
    }

    private void OpenProProfiles()
    {
        if (!RequirePro("Command profiles and backup")) return;
        try
        {
            using var dialog = new ProProfilesDialog(this, _palette);
            dialog.ShowDialog(this);
            AppLog.Info("PRO_PROFILES_CLOSED commandsChanged=" + (dialog.CommandsChanged ? "true" : "false"));
            // A backup import may also have replaced alerts.json; reload the monitor without restarting it.
            SyncProAlertMonitor();
            if (dialog.CommandsChanged)
            {
                RefreshCommandsList();
                _commandsSourceStamp = ReadCommandsSourceStamp();
                if (_pages.TryGetValue("Commands", out var commandsPage)) _pageLayoutCache.Remove(commandsPage);
            }
        }
        catch (InvalidDataException ex)
        {
            AppLog.Warn("PRO_PROFILES_DATA_INVALID: " + ex.Message);
            ShowErrorMessage("Command profiles", ex.Message);
        }
        RefreshProUi();
        RelayoutProPage();
    }

    private bool RequirePro(string feature)
    {
        if (ProEntitlement.IsPro) return true;
        AppLog.Info("PRO_FEATURE_LOCKED feature=" + feature);
        RefreshProUi();
        return false;
    }

    private void OnProAlert(ProAlertEvent alert)
    {
        if (IsDisposed || _exitRequested || _shutdownStarted) return;
        try
        {
            // 0.44: the Pro system-alert balloon follows the same Show tray notification popups setting.
            if (_tray is not null && _tray.Visible && TrayNotificationsAllowed("pro-alert"))
                _tray.ShowBalloonTip(6000, alert.Title, alert.Message, ToolTipIcon.Warning);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
        }
    }

    /// <summary>
    /// 0.45: places the PRO pill 8 px right of the sidebar "Hex" wordmark, vertically centred on it. The sidebar is
    /// a fixed 220 px column, so this leaves the badge clear of the subtitle and well above the nav list at every
    /// supported window width (minimum 980).
    /// </summary>
    private void AddSidebarProBadge(Label brand)
    {
        // Use the auto-sized label's real bounds (it includes the label's small text padding) so the pill clears
        // the whole wordmark control, not just the measured glyphs. Fall back to a measured width if the label has
        // not been auto-sized yet.
        brand.PerformLayout();
        var brandRight = brand.Width > 0
            ? brand.Left + brand.Width
            : brand.Left + TextRenderer.MeasureText(brand.Text, brand.Font, new Size(400, 80), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
        _proBadge = new ProBadge
        {
            Name = "ProBadge",
            Location = new Point(brandRight + 8, 17),
        };
        _sidebar.Controls.Add(_proBadge);
        _proBadge.BringToFront();
    }

    /// <summary>Shows the sidebar PRO pill only while Pro is unlocked; hidden on Free and if entitlement is lost.</summary>
    private void UpdateProBadge(bool pro)
    {
        if (_proBadge is null || _proBadge.IsDisposed) return;
        if (_proBadge.IsUnlocked == pro) return;
        _proBadge.SetUnlocked(pro);
        AppLog.Info("PRO_BADGE: visible=" + (pro ? "true" : "false"));
    }
}

/// <summary>
/// 0.45 sidebar PRO pill: a small, non-interactive accent capsule shown beside the "Hex" wordmark only while Pro is
/// unlocked. Themed through <see cref="IThemedControl"/> (accent / accent-text, including custom accent gradients)
/// and exposed to accessibility as "Pro status: Pro" when visible ("Pro status: Free" while hidden).
/// </summary>
internal sealed class ProBadge : Control, IThemedControl
{
    public const string TextValue = "PRO";
    public const string UnlockedAccessibleName = "Pro status: Pro";
    public const string FreeAccessibleName = "Pro status: Free";
    public const string AccessibleHelp = "Pro is unlocked on this PC.";

    private ThemePalette? _palette;
    private bool _unlocked;

    public ProBadge()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        // The visible wordmark is always painted as "PRO" (TextValue). Text/AccessibleName both carry the
        // accessibility label so UI Automation announces the status no matter which one the bridge reads.
        Text = FreeAccessibleName;
        Font = new Font("Segoe UI", 8F, FontStyle.Bold, GraphicsUnit.Point);
        TabStop = false;
        AccessibleRole = AccessibleRole.StaticText;
        AccessibleName = FreeAccessibleName;
        AccessibleDescription = AccessibleHelp;
        var textWidth = TextRenderer.MeasureText(TextValue, Font, new Size(200, 40), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
        Size = new Size(Math.Max(38, textWidth + 18), 20);
        Visible = false;
    }

    internal bool IsUnlocked => _unlocked;

    /// <summary>True = show the pill and announce "Pro status: Pro"; false = hide it for Free.</summary>
    internal void SetUnlocked(bool isPro)
    {
        _unlocked = isPro;
        var label = isPro ? UnlockedAccessibleName : FreeAccessibleName;
        AccessibleName = label;
        if (!string.Equals(Text, label, StringComparison.Ordinal)) Text = label;
        if (Visible != isPro) Visible = isPro;
        Invalidate();
    }

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        BackColor = surface;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var palette = _palette;
        if (palette is null) { base.OnPaint(e); return; }
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(BackColor);
        var bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        var radius = (Height - 1f) / 2f;
        if (palette.HasAccentGradient)
            UiDrawing.FillRoundedGradient(graphics, bounds, palette.Accent, palette.AccentGradient, radius, LinearGradientMode.Horizontal);
        else
            UiDrawing.FillRounded(graphics, bounds, palette.Accent, radius);
        // A soft rim keeps the pill legible on both dark/light sidebars and over custom accent colours.
        UiDrawing.DrawRounded(graphics, bounds, UiDrawing.Blend(palette.Accent, palette.AccentText, palette.IsDark ? 0.18f : 0.10f), radius, 1f);
        TextRenderer.DrawText(graphics, TextValue, Font, ClientRectangle, palette.AccentText,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }
}
