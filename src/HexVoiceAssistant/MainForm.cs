using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32;

namespace HexVoiceAssistant;

internal sealed class MainForm : Form
{
    private readonly VoiceAssistantService _service;
    private readonly bool _startMinimized;
    private readonly bool _portable;
    private readonly AppSettings _settings;
    private readonly CancellationTokenSource _lifetimeCts = new();

    private readonly Button _startButton = new() { Text = "Start assistant", Width = 155, Height = 40, Margin = new Padding(0, 0, 10, 0) };
    private readonly Button _stopButton = new() { Text = "Stop assistant", Width = 155, Height = 40, Enabled = false };
    private readonly Button _updateButton = new() { Text = "Check for updates", Width = 170, Height = 34, Margin = new Padding(0, 0, 0, 4) };
    private readonly Button _logsButton = new() { Text = "Open logs", Width = 105, Height = 34, Margin = new Padding(0, 0, 8, 8) };
    private readonly Button _configButton = new() { Text = "Edit commands", Width = 125, Height = 34, Margin = new Padding(0, 0, 8, 8) };
    private readonly Button _uninstallButton = new() { Text = "Uninstall", Width = 95, Height = 34, Margin = new Padding(0, 0, 8, 8) };
    private readonly Label _statusLabel = new() { AutoSize = true, Text = "Assistant stopped", Font = new Font("Segoe UI", 12F, FontStyle.Bold), Location = new Point(18, 14) };
    private readonly Label _detailLabel = new() { Text = "Start the assistant to begin using voice commands.", ForeColor = Color.DimGray, Tag = "muted" };
    private readonly Label _updateStatus = new() { AutoSize = true, Tag = "muted", MaximumSize = new Size(330, 0), Margin = new Padding(0, 0, 0, 8), Text = "Updates are checked against GitHub Releases." };
    private readonly ComboBox _themeBox = new() { Width = 140, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 2, 0, 0) };
    private readonly CheckBox _trayCheck = new() { Text = "Minimize to system tray when closed", AutoSize = true, Margin = new Padding(0, 4, 0, 0) };
    private readonly CheckBox _startCheck = new() { Text = "Start assistant when this app opens", AutoSize = true, Margin = new Padding(0, 4, 0, 0) };
    private readonly CheckBox _updateOnLaunchCheck = new() { Text = "Check for updates when this app opens", AutoSize = true, Margin = new Padding(0, 4, 0, 0) };
    private readonly CheckBox _startWithWindowsCheck = new() { Text = "Start with Windows (runs minimized to the tray)", AutoSize = true, Margin = new Padding(0, 4, 0, 0) };

    private NotifyIcon _tray = null!;
    private ContextMenuStrip _trayMenu = null!;
    private ToolStripMenuItem _trayStartItem = null!;
    private ToolStripMenuItem _trayStopItem = null!;
    private ToolStripMenuItem _trayUpdateItem = null!;

    private AssistantState _currentState;
    private bool _exitRequested;
    private bool _allowClose;
    private bool _shutdownStarted;
    private bool _maintenanceBusy;
    private bool _suppressSettingEvents;
    private bool _trayHintShown;
    private bool _autoUpdateCheckRunning;
    private CancellationTokenSource? _autoUpdateCheckCts;

    public MainForm(VoiceAssistantService service, CommandLineOptions options)
    {
        _service = service;
        _startMinimized = options.StartMinimized;
        _portable = options.Mode == AppMode.Portable;
        _settings = SettingsStore.Load();

        try { AppPaths.EnsureDataDirectories(); }
        catch (Exception ex) { AppLog.Warn("DATA_DIRECTORY_FAILED: " + ex.Message); }

        if (!_portable)
        {
            try { ConfigStore.EnsureDefaultConfig(); }
            catch (Exception ex) { AppLog.Error("DEFAULT_CONFIG_FAILED: " + ex.Message); }
        }

        Text = AppInfo.Name;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(760, 610);
        Size = new Size(840, 680);
        Font = new Font("Segoe UI", 9F);
        BackColor = Color.FromArgb(246, 247, 250);

        try
        {
            var appIcon = System.Drawing.Icon.ExtractAssociatedIcon(AppPaths.CurrentExecutablePath);
            if (appIcon is not null) Icon = appIcon;
        }
        catch
        {
            // The default form icon is fine if the embedded icon cannot be read.
        }

        BuildLayout();
        BuildTray();
        WireEngineEvents();
        ApplyTheme();
        _currentState = _service.State;
        _statusLabel.Text = TitleForState(_currentState);
        UpdateControlStates(_currentState);

        if (InstallationService.IsRunningInstalled())
            InstallationService.SyncStartWithWindows(_settings.StartWithWindows);

        if (_startMinimized)
        {
            WindowState = FormWindowState.Minimized;
            ShowInTaskbar = false;
        }

        FormClosing += OnFormClosing;
        SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;
    }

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

                using var dialog = new ConfirmDialog(appName, IsDarkTheme(), cancellationToken);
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

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(24),
            ColumnCount = 1,
            RowCount = 5,
            Tag = "page",
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        var header = new Panel { Dock = DockStyle.Fill };
        var title = new Label { Text = AppInfo.Name, Font = new Font("Segoe UI", 20F, FontStyle.Bold), AutoSize = true, Location = new Point(0, 0) };
        var version = new Label { Text = "Windows desktop · v" + AppInfo.VersionText, AutoSize = true, Tag = "muted", Location = new Point(2, 42) };
        header.Controls.Add(title);
        header.Controls.Add(version);
        root.Controls.Add(header, 0, 0);

        var statusCard = new Panel { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, Padding = new Padding(18), Tag = "card" };
        _statusLabel.Location = new Point(18, 14);
        _detailLabel.Location = new Point(18, 46);
        _detailLabel.AutoSize = false;
        _detailLabel.Height = 40;
        _detailLabel.AutoEllipsis = true;
        _detailLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        statusCard.Controls.Add(_statusLabel);
        statusCard.Controls.Add(_detailLabel);
        statusCard.Resize += (_, _) => _detailLabel.Width = Math.Max(100, statusCard.ClientSize.Width - 36);
        root.Controls.Add(statusCard, 0, 1);

        var controls = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0, 8, 0, 0),
        };
        StylePrimary(_startButton);
        StyleSecondary(_stopButton);
        _startButton.Click += async (_, _) => await StartAssistantAsync();
        _stopButton.Click += async (_, _) => await StopAssistantAsync();
        controls.Controls.Add(_startButton);
        controls.Controls.Add(_stopButton);
        root.Controls.Add(controls, 0, 2);

        var helpCard = new Panel { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, Padding = new Padding(18), Tag = "card" };
        var helpTitle = new Label { Text = "Voice controls", Font = new Font("Segoe UI", 10.5F, FontStyle.Bold), AutoSize = true, Location = new Point(18, 12) };
        var helpText = new Label
        {
            Text = "Hold Ctrl + Left Alt while speaking, then release either key to send your command." + Environment.NewLine +
                   "Examples: \"Open Discord\", \"Open VS Code\", \"Minimize this window\", \"Restore all windows\".",
            AutoSize = true,
            Location = new Point(18, 38),
            Tag = "muted",
        };
        helpCard.Controls.Add(helpTitle);
        helpCard.Controls.Add(helpText);
        helpCard.Resize += (_, _) => helpText.MaximumSize = new Size(Math.Max(200, helpCard.ClientSize.Width - 36), 0);
        root.Controls.Add(helpCard, 0, 3);

        var settingsCard = new Panel { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, Padding = new Padding(18), Tag = "card" };
        var settingsTitle = new Label { Text = "Settings & updates", UseMnemonic = false, Font = new Font("Segoe UI", 10.5F, FontStyle.Bold), AutoSize = true, Location = new Point(18, 12) };
        var settingsGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(0, 36, 0, 0),
        };
        settingsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        settingsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        settingsGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var leftFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Margin = new Padding(0, 0, 18, 0),
        };
        var rightFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Margin = new Padding(18, 0, 0, 0),
        };

        var themeRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0, 0, 0, 4) };
        themeRow.Controls.Add(new Label { Text = "Theme", AutoSize = true, Margin = new Padding(0, 6, 8, 0) });
        themeRow.Controls.Add(_themeBox);
        leftFlow.Controls.Add(themeRow);
        leftFlow.Controls.Add(_trayCheck);
        leftFlow.Controls.Add(_startCheck);
        leftFlow.Controls.Add(_updateOnLaunchCheck);
        leftFlow.Controls.Add(_startWithWindowsCheck);

        StyleSecondary(_updateButton);
        StyleSecondary(_logsButton);
        StyleSecondary(_configButton);
        StyleSecondary(_uninstallButton);
        _updateButton.Click += async (_, _) => await CheckForUpdatesAsync();
        _logsButton.Click += (_, _) => OpenLogsFolder();
        _configButton.Click += (_, _) => EditCommands();
        _uninstallButton.Click += async (_, _) => await UninstallAsync();

        rightFlow.Controls.Add(_updateButton);
        rightFlow.Controls.Add(_updateStatus);
        var maintenanceRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, MaximumSize = new Size(360, 0) };
        maintenanceRow.Controls.Add(_logsButton);
        maintenanceRow.Controls.Add(_configButton);
        maintenanceRow.Controls.Add(_uninstallButton);
        rightFlow.Controls.Add(maintenanceRow);

        settingsGrid.Controls.Add(leftFlow, 0, 0);
        settingsGrid.Controls.Add(rightFlow, 1, 0);
        settingsCard.Controls.Add(settingsTitle);
        settingsCard.Controls.Add(settingsGrid);
        root.Controls.Add(settingsCard, 0, 4);

        _themeBox.Items.AddRange(new object[] { "System", "Light", "Dark" });
        _themeBox.SelectedItem = _settings.Theme;
        if (_themeBox.SelectedIndex < 0) _themeBox.SelectedIndex = 0;
        _trayCheck.Checked = _settings.MinimizeToTray;
        _startCheck.Checked = _settings.StartAssistantOnLaunch;
        _updateOnLaunchCheck.Checked = _settings.CheckForUpdatesOnLaunch;
        _startWithWindowsCheck.Checked = _settings.StartWithWindows;
        _startWithWindowsCheck.Enabled = !_portable && InstallationService.IsRunningInstalled();

        _themeBox.SelectedIndexChanged += OnThemeChanged;
        _trayCheck.CheckedChanged += OnMinimizeToTrayChanged;
        _startCheck.CheckedChanged += OnStartAssistantOnLaunchChanged;
        _updateOnLaunchCheck.CheckedChanged += OnCheckForUpdatesOnLaunchChanged;
        _startWithWindowsCheck.CheckedChanged += OnStartWithWindowsChanged;
    }

    private void BuildTray()
    {
        _trayMenu = new ContextMenuStrip();
        _trayStartItem = new ToolStripMenuItem("Start assistant", null, async (_, _) => await StartAssistantAsync());
        _trayStopItem = new ToolStripMenuItem("Stop assistant", null, async (_, _) => await StopAssistantAsync());
        _trayUpdateItem = new ToolStripMenuItem("Check for updates", null, async (_, _) => await CheckForUpdatesAsync());
        _trayMenu.Items.Add(new ToolStripMenuItem("Open Hex Voice Assistant", null, (_, _) => ShowFromTray()));
        _trayMenu.Items.Add(_trayStartItem);
        _trayMenu.Items.Add(_trayStopItem);
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add(_trayUpdateItem);
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add(new ToolStripMenuItem("Exit", null, (_, _) => ExitApplication()));

        _tray = new NotifyIcon
        {
            Text = AppInfo.Name,
            Icon = Icon ?? SystemIcons.Application,
            ContextMenuStrip = _trayMenu,
            Visible = true,
        };
        _tray.DoubleClick += (_, _) => ShowFromTray();
    }

    private void WireEngineEvents()
    {
        _service.StatusChanged += OnServiceStatusChanged;
        _service.NotificationRequested += OnServiceNotification;
        _service.ConfirmCloseRequested = ConfirmCloseAsync;
    }

    private static void StylePrimary(Button button)
    {
        button.BackColor = Color.FromArgb(45, 93, 180);
        button.ForeColor = Color.White;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
        button.Cursor = Cursors.Hand;
    }

    private static void StyleSecondary(Button button)
    {
        button.BackColor = Color.FromArgb(232, 235, 241);
        button.ForeColor = Color.FromArgb(40, 45, 55);
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        button.Cursor = Cursors.Hand;
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        if (_suppressSettingEvents) return;
        if (_themeBox.SelectedItem?.ToString() is not { Length: > 0 } theme) return;
        _settings.Theme = theme;
        SaveSettings();
        ApplyTheme();
    }

    private void OnMinimizeToTrayChanged(object? sender, EventArgs e)
    {
        if (_suppressSettingEvents) return;
        _settings.MinimizeToTray = _trayCheck.Checked;
        SaveSettings();
    }

    private void OnStartAssistantOnLaunchChanged(object? sender, EventArgs e)
    {
        if (_suppressSettingEvents) return;
        _settings.StartAssistantOnLaunch = _startCheck.Checked;
        SaveSettings();
    }

    private void OnCheckForUpdatesOnLaunchChanged(object? sender, EventArgs e)
    {
        if (_suppressSettingEvents) return;
        _settings.CheckForUpdatesOnLaunch = _updateOnLaunchCheck.Checked;
        SaveSettings();
    }

    private void OnStartWithWindowsChanged(object? sender, EventArgs e)
    {
        if (_suppressSettingEvents) return;
        var enabled = _startWithWindowsCheck.Checked;
        try
        {
            InstallationService.SetStartWithWindows(enabled);
            _settings.StartWithWindows = enabled;
            SaveSettings();
        }
        catch (Exception ex)
        {
            _suppressSettingEvents = true;
            _startWithWindowsCheck.Checked = !enabled;
            _suppressSettingEvents = false;
            AppLog.Error("STARTUP_SHORTCUT_FAILED: " + ex.Message);
            Ask("Could not update the Windows startup shortcut:" + Environment.NewLine + Environment.NewLine + ex.Message, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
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
        _statusLabel.Text = TitleForState(status.State);
        _detailLabel.Text = status.Message;
        UpdateControlStates(status.State);
    }

    private void OnServiceNotification(string message)
    {
        PostToUi(() => ShowBalloon(message));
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

    private async Task StartAssistantAsync()
    {
        if (_maintenanceBusy || _shutdownStarted) return;
        try
        {
            await _service.StartAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (AssistantStartException ex)
        {
            ShowErrorMessage("Cannot start assistant", ex.Message);
        }
        catch (Exception ex)
        {
            AppLog.Error("START_UI_FAILED: " + ex);
            ShowErrorMessage("Cannot start assistant", ex.Message);
        }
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

        _startButton.Enabled = canStart;
        _stopButton.Enabled = canStop;
        _updateButton.Enabled = canMaintain;
        _uninstallButton.Enabled = canMaintain;
        _trayStartItem.Enabled = canStart;
        _trayStopItem.Enabled = canStop;
        _trayUpdateItem.Enabled = canMaintain;
        _startWithWindowsCheck.Enabled = installed && !_maintenanceBusy && !_shutdownStarted;
        _updateOnLaunchCheck.Enabled = installed && !_maintenanceBusy && !_shutdownStarted;
        UpdateStatusColor();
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

    private void UpdateStatusColor()
    {
        if (IsDisposed) return;
        var dark = IsDarkTheme();
        _statusLabel.ForeColor = _currentState switch
        {
            AssistantState.Listening => dark ? Color.FromArgb(110, 210, 150) : Color.FromArgb(32, 135, 83),
            AssistantState.Recording => dark ? Color.FromArgb(255, 150, 110) : Color.FromArgb(190, 80, 40),
            AssistantState.Starting or AssistantState.Transcribing or AssistantState.Processing or AssistantState.Stopping =>
                dark ? Color.FromArgb(130, 170, 255) : Color.FromArgb(45, 93, 180),
            AssistantState.Error => dark ? Color.FromArgb(255, 120, 120) : Color.FromArgb(190, 44, 44),
            _ => dark ? Color.Gainsboro : Color.FromArgb(50, 55, 65),
        };
    }

    private bool IsDarkTheme()
    {
        if (string.Equals(_settings.Theme, "Dark", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(_settings.Theme, "Light", StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            var value = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
            if (value is int intValue) return intValue == 0;
            return string.Equals(value?.ToString(), "0", StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }

    private void ApplyTheme()
    {
        var dark = IsDarkTheme();
        var page = dark ? Color.FromArgb(32, 33, 36) : Color.FromArgb(246, 247, 250);
        var card = dark ? Color.FromArgb(45, 47, 52) : Color.White;
        var text = dark ? Color.Gainsboro : Color.FromArgb(35, 38, 44);
        var muted = dark ? Color.FromArgb(178, 180, 185) : Color.FromArgb(105, 110, 120);

        BackColor = page;
        ForeColor = text;
        foreach (Control child in Controls) ApplyThemeToControl(child, dark, page, card, text, muted);
        UpdateStatusColor();
    }

    private static void ApplyThemeToControl(Control control, bool dark, Color page, Color card, Color text, Color muted)
    {
        if (control.Tag as string == "card")
        {
            control.BackColor = card;
        }
        else if (control.Tag as string == "page")
        {
            control.BackColor = page;
        }
        else if (control is Panel or TableLayoutPanel or FlowLayoutPanel)
        {
            control.BackColor = IsInsideCard(control) ? card : page;
        }

        if (control is Label label)
        {
            label.ForeColor = string.Equals(label.Tag as string, "muted", StringComparison.Ordinal) ? muted : text;
        }
        else if (control is CheckBox checkBox)
        {
            checkBox.ForeColor = text;
        }
        else if (control is ComboBox comboBox)
        {
            comboBox.BackColor = dark ? Color.FromArgb(52, 54, 58) : Color.White;
            comboBox.ForeColor = text;
        }

        foreach (Control child in control.Controls) ApplyThemeToControl(child, dark, page, card, text, muted);
    }

    private static bool IsInsideCard(Control control)
    {
        for (Control? current = control.Parent; current is not null; current = current.Parent)
        {
            if (string.Equals(current.Tag as string, "card", StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private void OnSystemPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General || IsDisposed) return;
        PostToUi(ApplyTheme);
    }

    private void SetUpdateStatus(string text)
    {
        if (IsDisposed) return;
        _updateStatus.Text = text;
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
        if (_maintenanceBusy || _service.IsActive || _shutdownStarted) return;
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
                SetUpdateStatus("You are up to date (v" + AppInfo.VersionText + ").");
                return;
            }

            AppLog.Info("UPDATE_AVAILABLE: " + latest.TagName);
            var answer = Ask(
                $"Version {latest.TagName} is available. You have v{AppInfo.VersionText}." + Environment.NewLine + Environment.NewLine +
                "Download and install it now? The assistant will restart.",
                AppInfo.Name,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);
            if (answer != DialogResult.Yes)
            {
                SetUpdateStatus($"Update {latest.TagName} is available.");
                return;
            }

            var progress = new Progress<string>(SetUpdateStatus);
            var downloadedPath = await UpdateService.DownloadAndVerifyAsync(latest, progress, token);
            if (IsDisposed || _shutdownStarted) return;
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
                SetUpdateStatus("You are up to date (v" + AppInfo.VersionText + ").");
                return;
            }

            AppLog.Info("UPDATE_AVAILABLE_ON_LAUNCH: " + latest.TagName);
            var action = _service.IsActive
                ? "Stop the assistant, then click Check for updates."
                : "Click Check for updates to install it.";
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

        var choice = Ask(
            "Uninstall Hex Voice Assistant?" + Environment.NewLine + Environment.NewLine +
            "Yes: also remove settings, logs and command mappings." + Environment.NewLine +
            "No: keep them." + Environment.NewLine +
            "Cancel: do nothing.",
            "Uninstall",
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Warning);
        if (choice == DialogResult.Cancel) return;

        _maintenanceBusy = true;
        UpdateControlStates(_currentState);
        try
        {
            await _service.StopAsync();
            if (IsDisposed) return;
            InstallationService.LaunchUninstallWorker(removeData: choice == DialogResult.Yes);
            AppLog.Info("UNINSTALL_STARTED removeData=" + (choice == DialogResult.Yes));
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

        if (_settings.StartAssistantOnLaunch) _ = StartAssistantAsync();
        if (_settings.CheckForUpdatesOnLaunch) _ = CheckForUpdatesOnLaunchAsync();
    }

    private async void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_allowClose) return;

        if (!_exitRequested && _settings.MinimizeToTray && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            ShowBalloon("Still running in the system tray.");
            return;
        }

        e.Cancel = true;
        if (_shutdownStarted) return;

        _shutdownStarted = true;
        _exitRequested = true;
        _maintenanceBusy = true;
        try { _lifetimeCts.Cancel(); }
        catch (ObjectDisposedException) { }
        if (_tray is not null) _tray.Visible = false;
        _startButton.Enabled = false;
        _stopButton.Enabled = false;
        _updateButton.Enabled = false;
        _uninstallButton.Enabled = false;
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
                _service.ConfirmCloseRequested = null;
            }
            catch
            {
            }
            SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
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
        }
        base.Dispose(disposing);
    }
}
