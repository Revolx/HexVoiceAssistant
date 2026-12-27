using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>Visual tone for the tray status pill.</summary>
internal enum TrayStatusTone { Neutral, Success, Accent, Warning, Danger }

/// <summary>Snapshot rendered by the tray flyout when it opens (and refreshed while it is open).</summary>
internal sealed record TrayFlyoutState(
    string StatusWord,
    TrayStatusTone StatusTone,
    string AssistantValue,
    string ModeValue,
    string EditionValue,
    string RecentCommandsValue,
    bool CanStart,
    bool CanStop,
    string UpdateText,
    bool UpdateEnabled,
    string VersionLabel);

/// <summary>
/// 0.47 WhatPulse-style tray flyout: a borderless, rounded, theme-aware quick-action card that replaces the
/// native tray ContextMenuStrip. Header = brand + state pill; left = four stat tiles (assistant, mode, edition,
/// recent commands); right = the existing tray actions with 'Open Hex Voice Assistant' highlighted; footer =
/// settings gear, refresh, version and close. Actions are raised only after the flyout hides so the main window can
/// be restored and brought to the foreground without the closing popup undoing it.
/// </summary>
internal sealed class TrayFlyout : Form
{
    public const string WindowTitle = "Hex Voice Assistant tray";
    public const int WmTrayTestShow = 0x8000 + 0x347; // quiet harness: re-show the flyout without a real tray click

    private ThemePalette _palette;
    private readonly TrayStatusPill _statusPill;
    private readonly TrayStatTile _assistantTile;
    private readonly TrayStatTile _modeTile;
    private readonly TrayStatTile _editionTile;
    private readonly TrayStatTile _historyTile;
    private readonly TrayButton _openButton;
    private readonly TrayButton _startButton;
    private readonly TrayButton _stopButton;
    private readonly TrayButton _commandsButton;
    private readonly TrayButton _settingsButton;
    private readonly TrayButton _updateButton;
    private readonly TrayButton _exitButton;
    private readonly TrayButton _gearButton;
    private readonly TrayButton _refreshButton;
    private readonly TrayButton _closeButton;
    private readonly Label _versionLabel;
    private readonly Label _brightnessIconLabel;
    private readonly Label _brightnessLabel;
    private readonly QuickPercentSlider _brightnessSlider = new();
    private readonly ToggleSwitch _allDisplaysToggle = new();
    private readonly Label _volumeIconLabel;
    private readonly Label _volumeLabel;
    private readonly QuickPercentSlider _volumeSlider = new();
    private readonly ToggleSwitch _muteToggle = new();
    private readonly TrayButton _quitButton;
    private readonly ToggleSwitch _keepAwakeToggle;
    private bool _keepAwakeSyncing;
    private bool _brightnessSyncing;
    private bool _volumeSyncing;
    private bool _allDisplaysSyncing;
    private bool _volumeMuted;

    public event Action<string>? ActionRequested;
    /// <summary>0.56 tray brightness slider: the user picked a new 0-100 value (the owner applies it debounced/latest-wins).</summary>
    public event Action<int>? BrightnessValueChanged;
    /// <summary>0.56 tray volume slider: the user picked a new 0-100 value (the owner applies it debounced/latest-wins).</summary>
    public event Action<int>? VolumeValueChanged;
    /// <summary>0.56 tray All displays toggle: applies the current brightness with the new all-monitors flag.</summary>
    public event Action<bool>? AllDisplaysChanged;
    /// <summary>0.56 tray Mute toggle: the new requested mute state; the owner reads back and rolls back on failure.</summary>
    public event Action<bool>? MuteToggleRequested;
    /// <summary>0.51 tray Keep awake toggle request; bound to KeepAwakeService by the owner (Changed → SetKeepAwakeState).</summary>
    public event Action<bool>? KeepAwakeToggleRequested;
    public event Action? Hidden;

    public TrayFlyout(ThemePalette palette, Image? brandImage, TrayFlyoutState state)
    {
        _palette = palette;
        Name = "TrayFlyout";
        Text = WindowTitle;
        AccessibleName = WindowTitle;
        AccessibleRole = AccessibleRole.Dialog;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        BackColor = palette.CardBackground;
        ForeColor = palette.TextPrimary;
        ClientSize = new Size(520, 520); // 0.56: brightness + volume sliders, All displays + Mute toggles, Keep awake and the Quit footer
        Padding = new Padding(0);
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

        if (brandImage is not null)
        {
            var icon = new PictureBox
            {
                Location = new Point(16, 12),
                Size = new Size(30, 30),
                SizeMode = PictureBoxSizeMode.Zoom,
                Image = brandImage,
                BackColor = palette.CardBackground,
                TabStop = false,
                AccessibleName = "Hex logo",
                AccessibleDescription = "Hex Voice Assistant logo",
            };
            Controls.Add(icon);
        }
        var brand = new Label
        {
            Text = "Hex Voice Assistant",
            AutoSize = true,
            Location = new Point(54, 16),
            Font = new Font("Segoe UI", 11.5F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = palette.TextPrimary,
            BackColor = palette.CardBackground,
            UseMnemonic = false,
        };
        Controls.Add(brand);
        _statusPill = new TrayStatusPill(palette);
        Controls.Add(_statusPill);

        _assistantTile = new TrayStatTile(palette) { Location = new Point(16, 56), Size = new Size(114, 112) };
        _modeTile = new TrayStatTile(palette) { Location = new Point(138, 56), Size = new Size(114, 112) };
        _editionTile = new TrayStatTile(palette) { Location = new Point(16, 178), Size = new Size(114, 112) };
        _historyTile = new TrayStatTile(palette) { Location = new Point(138, 178), Size = new Size(114, 112) };
        Controls.Add(_assistantTile);
        Controls.Add(_modeTile);
        Controls.Add(_editionTile);
        Controls.Add(_historyTile);

        _openButton = NewActionButton("Open Hex Voice Assistant", "\uE80F", 56, highlighted: true);
        _startButton = NewActionButton("Start assistant", "\uE768", 90);
        _stopButton = NewActionButton("Stop assistant", "\uE71A", 124);
        _commandsButton = NewActionButton("Commands...", "\uE765", 158);
        _settingsButton = NewActionButton("Settings...", "\uE713", 192);
        _updateButton = NewActionButton(StoreMode.IsPackaged ? StoreMode.UpdatesButtonText : "Check for updates", "\uE895", 226);
        _exitButton = NewActionButton("Exit", "\uE7E8", 260, danger: false);
        Controls.Add(_openButton);
        Controls.Add(_startButton);
        Controls.Add(_stopButton);
        Controls.Add(_commandsButton);
        Controls.Add(_settingsButton);
        Controls.Add(_updateButton);
        Controls.Add(_exitButton);

        _gearButton = NewIconButton("Tray settings", "\uE713", 16, 479);
        _refreshButton = NewIconButton("Refresh tray status", "\uE72C", 50, 479);
        // 0.56: X stays available immediately left of the new bottom-right Quit button.
        _closeButton = NewIconButton("Close tray menu", "\uE711", 380, 479, danger: true);
        _quitButton = new TrayButton(_palette)
        {
            Text = "Quit",
            Glyph = "\uE7E8",
            Danger = true,
            Location = new Point(416, 478),
            Size = new Size(88, 30),
        };
        _quitButton.AccessibleName = "Quit Hex Voice Assistant";
        _quitButton.AccessibleDescription = "Quits Hex Voice Assistant completely, including the tray icon.";
        Controls.Add(_gearButton);
        Controls.Add(_refreshButton);
        Controls.Add(_closeButton);
        Controls.Add(_quitButton);

        // 0.56: brightness quick row — sun icon, live value, All displays toggle + themed 0-100 slider.
        _brightnessIconLabel = new Label
        {
            Text = "\uE706",
            AutoSize = false,
            Location = new Point(16, 298),
            Size = new Size(26, 28),
            Font = new Font("Segoe MDL2 Assets", 12F, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = palette.TextSecondary,
            BackColor = palette.CardBackground,
            TextAlign = ContentAlignment.MiddleCenter,
            UseMnemonic = false,
            AccessibleName = "Brightness",
            AccessibleDescription = "Screen brightness for the active display or all displays",
        };
        _brightnessLabel = new Label
        {
            Text = "Brightness —",
            AutoSize = false,
            Location = new Point(46, 298),
            Size = new Size(310, 28),
            Font = new Font("Segoe UI", 9.25F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = palette.TextPrimary,
            BackColor = palette.CardBackground,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
        };
        _allDisplaysToggle.Location = new Point(366, 299);
        _allDisplaysToggle.Size = new Size(46, 26);
        _allDisplaysToggle.AccessibleName = "All displays";
        _allDisplaysToggle.AccessibleDescription = "Applies brightness changes to all monitors (DDC/CI-capable displays).";
        _allDisplaysToggle.Enabled = false;
        _allDisplaysToggle.CheckedChanged += OnAllDisplaysToggleChanged;
        Controls.Add(_allDisplaysToggle);
        var allDisplaysLabel = new Label
        {
            Text = "All displays",
            AutoSize = false,
            Location = new Point(418, 298),
            Size = new Size(86, 28),
            Font = new Font("Segoe UI", 9.25F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = palette.TextPrimary,
            BackColor = palette.CardBackground,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
        };
        Controls.Add(allDisplaysLabel);
        _brightnessSlider.Location = new Point(16, 326);
        _brightnessSlider.Size = new Size(488, 36);
        _brightnessSlider.Minimum = 0;
        _brightnessSlider.Maximum = 100;
        _brightnessSlider.SmallChange = 1;
        _brightnessSlider.LargeChange = 10;
        _brightnessSlider.Value = 60;
        _brightnessSlider.Enabled = false;
        _brightnessSlider.SetAccessibleName("Brightness");
        _brightnessSlider.ValueChanged += OnBrightnessSliderChanged;
        _brightnessSlider.ApplyTheme(palette, palette.CardBackground);
        Controls.Add(_brightnessIconLabel);
        Controls.Add(_brightnessLabel);
        Controls.Add(_brightnessSlider);

        // 0.56: volume quick row — speaker icon, live value, Mute toggle + the same themed 0-100 slider.
        _volumeIconLabel = new Label
        {
            Text = "\uE767",
            AutoSize = false,
            Location = new Point(16, 368),
            Size = new Size(26, 28),
            Font = new Font("Segoe MDL2 Assets", 12F, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = palette.TextSecondary,
            BackColor = palette.CardBackground,
            TextAlign = ContentAlignment.MiddleCenter,
            UseMnemonic = false,
            AccessibleName = "Volume",
            AccessibleDescription = "Default output volume",
        };
        _volumeLabel = new Label
        {
            Text = "Volume —",
            AutoSize = false,
            Location = new Point(46, 368),
            Size = new Size(310, 28),
            Font = new Font("Segoe UI", 9.25F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = palette.TextPrimary,
            BackColor = palette.CardBackground,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
        };
        _muteToggle.Location = new Point(366, 369);
        _muteToggle.Size = new Size(46, 26);
        _muteToggle.AccessibleName = "Mute";
        _muteToggle.AccessibleDescription = "Mutes or unmutes the default audio output.";
        _muteToggle.Enabled = false;
        _muteToggle.CheckedChanged += OnMuteToggleCheckedChanged;
        Controls.Add(_muteToggle);
        var muteLabel = new Label
        {
            Text = "Mute",
            AutoSize = false,
            Location = new Point(418, 368),
            Size = new Size(86, 28),
            Font = new Font("Segoe UI", 9.25F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = palette.TextPrimary,
            BackColor = palette.CardBackground,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
        };
        Controls.Add(muteLabel);
        _volumeSlider.Location = new Point(16, 392);
        _volumeSlider.Size = new Size(488, 36);
        _volumeSlider.Minimum = 0;
        _volumeSlider.Maximum = 100;
        _volumeSlider.SmallChange = 1;
        _volumeSlider.LargeChange = 10;
        _volumeSlider.Value = 50;
        _volumeSlider.Enabled = false;
        _volumeSlider.SetAccessibleName("Volume");
        _volumeSlider.ValueChanged += OnVolumeSliderChanged;
        _volumeSlider.ApplyTheme(palette, palette.CardBackground);
        _muteToggle.ApplyTheme(palette, palette.CardBackground);
        _allDisplaysToggle.ApplyTheme(palette, palette.CardBackground);
        Controls.Add(_volumeIconLabel);
        Controls.Add(_volumeLabel);
        Controls.Add(_volumeSlider);

        // 0.51: Keep awake toggle row (shares KeepAwakeService with Home and voice; free).
        _keepAwakeToggle = new ToggleSwitch
        {
            Location = new Point(16, 438),
            Size = new Size(46, 26),
            AccessibleName = "Keep this PC awake",
            AccessibleDescription = "Stops Windows sleeping or turning off the display while this is on. Turn off, or exit the app, to let the PC sleep again.",
        };
        _keepAwakeToggle.CheckedChanged += OnKeepAwakeToggleCheckedChanged;
        Controls.Add(_keepAwakeToggle);
        var keepAwakeLabel = new Label
        {
            Text = "Keep this PC awake",
            AutoSize = false,
            Location = new Point(72, 436),
            Size = new Size(360, 28),
            Font = new Font("Segoe UI", 9.25F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = palette.TextPrimary,
            BackColor = palette.CardBackground,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
            AccessibleName = "Keep this PC awake label",
        };
        Controls.Add(keepAwakeLabel);

        _versionLabel = new Label
        {
            AutoSize = false,
            Location = new Point(88, 483),
            Size = new Size(284, 20),
            Font = new Font("Segoe UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = palette.TextSecondary,
            BackColor = palette.CardBackground,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
            Text = state.VersionLabel,
            AccessibleName = "Version " + state.VersionLabel,
        };
        Controls.Add(_versionLabel);

        _openButton.Click += (_, _) => Raise("open");
        _startButton.Click += (_, _) => Raise("start");
        _stopButton.Click += (_, _) => Raise("stop");
        _commandsButton.Click += (_, _) => Raise("commands");
        _settingsButton.Click += (_, _) => Raise("settings");
        _gearButton.Click += (_, _) => Raise("settings");
        _updateButton.Click += (_, _) => Raise("update");
        _exitButton.Click += (_, _) => Raise("exit");
        _quitButton.Click += (_, _) => Raise("exit");
        _closeButton.Click += (_, _) => Raise("close");
        _refreshButton.Click += (_, _) => ActionRequested?.Invoke("refresh");

        UpdateState(state);
    }

    private TrayButton NewActionButton(string text, string glyph, int y, bool highlighted = false, bool danger = false)
    {
        return new TrayButton(_palette)
        {
            Text = text,
            Glyph = glyph,
            Highlighted = highlighted,
            Danger = danger,
            Location = new Point(264, y),
            Size = new Size(240, 30),
        };
    }

    private TrayButton NewIconButton(string accessibleName, string glyph, int x, int y, bool danger = false)
    {
        return new TrayButton(_palette, iconOnly: true)
        {
            Text = accessibleName,
            Glyph = glyph,
            Danger = danger,
            Location = new Point(x, y),
            Size = new Size(30, 28),
        };
    }

    protected override bool ShowWithoutActivation => UiTestMode.Quiet || base.ShowWithoutActivation;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW: no taskbar button / Alt+Tab entry
            cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
            if (UiTestMode.Quiet) cp.ExStyle |= 0x08000000; // quiet harness: never steal focus
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyRoundedRegion();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ApplyRoundedRegion();
    }

    private void ApplyRoundedRegion()
    {
        if (Width <= 0 || Height <= 0) return;
        using var path = UiDrawing.RoundedRect(new RectangleF(0, 0, Width, Height), 16f);
        var old = Region;
        Region = new Region(path);
        old?.Dispose();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(_palette.CardBackground);
        UiDrawing.DrawRounded(g, new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f),
            UiDrawing.Blend(_palette.CardBackground, _palette.TextSecondary, _palette.IsDark ? 0.34f : 0.26f), 16f, 1f);
        using var divider = new Pen(_palette.Divider, 1f);
        g.DrawLine(divider, 16, 470, Width - 16, 470);
    }

    /// <summary>Applies a state snapshot to the existing controls (used on open and by the refresh footer action).</summary>
    public void UpdateState(TrayFlyoutState state)
    {
        _statusPill.SetStatus(state.StatusWord, state.StatusTone);
        _statusPill.Location = new Point(ClientSize.Width - 16 - _statusPill.Width, 14);
        _assistantTile.SetContent("ASSISTANT", state.AssistantValue, "Assistant");
        _modeTile.SetContent("MODE", state.ModeValue, "Mode");
        _editionTile.SetContent("EDITION", state.EditionValue, "Edition");
        _historyTile.SetContent("COMMANDS", state.RecentCommandsValue, "Recent commands");
        _startButton.Enabled = state.CanStart;
        _stopButton.Enabled = state.CanStop;
        _updateButton.Text = state.UpdateText;
        _updateButton.Enabled = state.UpdateEnabled;
        _versionLabel.Text = state.VersionLabel;
        _versionLabel.AccessibleName = "Version " + state.VersionLabel;
        Invalidate(true);
    }

    public void ShowAt(Point topLeft)
    {
        if (IsDisposed) return;
        Location = topLeft;
        if (!Visible) Show();
        if (!UiTestMode.Quiet)
        {
            Activate();
            BringToFront();
        }
    }

    public void HideFlyout()
    {
        if (!Visible && !IsHandleCreated) return;
        if (Visible) Hide();
    }

    private void Raise(string action, bool close = true)
    {
        if (close) HideFlyout();
        try { ActionRequested?.Invoke(action); }
        catch (Exception ex) { AppLog.Warn("TRAY_FLYOUT_ACTION_FAILED: action=" + action + "; " + ex.GetType().Name + ": " + ex.Message); }
    }

    public void ApplyTheme(ThemePalette palette)
    {
        _palette = palette;
        BackColor = palette.CardBackground;
        ForeColor = palette.TextPrimary;
        foreach (Control child in Controls)
        {
            if (child is IThemedControl themed) themed.ApplyTheme(palette, palette.CardBackground);
            else if (child is Label label)
            {
                label.BackColor = palette.CardBackground;
                label.ForeColor = label == _versionLabel ? palette.TextSecondary : palette.TextPrimary;
            }
            else if (child is PictureBox picture) picture.BackColor = palette.CardBackground;
        }
        Invalidate(true);
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (!UiTestMode.Quiet && !IsDisposed) HideFlyout();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) Hidden?.Invoke();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            HideFlyout();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // The flyout is reused; a user close (Alt+F4 / system close) just hides it, keeping the app in the tray.
        if (!IsDisposed && e.CloseReason != CloseReason.ApplicationExitCall && e.CloseReason != CloseReason.TaskManagerClosing)
        {
            e.Cancel = true;
            HideFlyout();
            return;
        }
        base.OnFormClosing(e);
    }

    /// <summary>0.56: brightness read pending — em dash; the slider and All displays stay disabled until the value is known.</summary>
    public void SetBrightnessPending()
    {
        _brightnessLabel.Text = "Brightness —";
        _brightnessSlider.Enabled = false;
        _allDisplaysToggle.Enabled = false;
        Invalidate(true);
    }

    /// <summary>0.56: read-back or successful set value, e.g. 'Brightness 72%'; syncs the slider (no ValueChanged) and enables it + All displays.</summary>
    public void SetBrightnessValue(int percent)
    {
        var clean = Math.Clamp(percent, 0, 100);
        _brightnessSyncing = true;
        try { if (_brightnessSlider.Value != clean) _brightnessSlider.Value = clean; }
        finally { _brightnessSyncing = false; }
        _brightnessLabel.Text = "Brightness " + clean.ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
        _brightnessSlider.Enabled = true;
        _allDisplaysToggle.Enabled = true;
        Invalidate(true);
    }

    /// <summary>0.56: DDC/CI unsupported or failed — unavailable label, slider and All displays disabled.</summary>
    public void SetBrightnessUnavailable()
    {
        _brightnessLabel.Text = "Brightness unavailable";
        _brightnessSlider.Enabled = false;
        _allDisplaysToggle.Enabled = false;
        Invalidate(true);
    }

    /// <summary>0.56: syncs the All displays toggle from the System Quick controls toggle without raising AllDisplaysChanged.</summary>
    public void SetAllDisplaysState(bool allDisplays)
    {
        if (_allDisplaysToggle.Checked == allDisplays) return;
        _allDisplaysSyncing = true;
        try { _allDisplaysToggle.Checked = allDisplays; }
        finally { _allDisplaysSyncing = false; }
        Invalidate(true);
    }

    // ----- 0.56 volume row -----

    public void SetVolumePending()
    {
        _volumeLabel.Text = "Volume —";
        _volumeSlider.Enabled = false;
        _muteToggle.Enabled = false;
        Invalidate(true);
    }

    /// <summary>Live volume label: 'Volume 42%' or 'Volume 42% (muted)'; syncs the slider + Mute toggle and enables them.</summary>
    public void SetVolumeValue(int percent, bool muted)
    {
        var clean = Math.Clamp(percent, 0, 100);
        _volumeMuted = muted;
        _volumeSyncing = true;
        try
        {
            if (_volumeSlider.Value != clean) _volumeSlider.Value = clean;
            if (_muteToggle.Checked != muted) _muteToggle.Checked = muted;
        }
        finally { _volumeSyncing = false; }
        _volumeLabel.Text = FormatVolumeLabel(clean, muted);
        _volumeSlider.Enabled = true;
        _muteToggle.Enabled = true;
        Invalidate(true);
    }

    /// <summary>0.56: syncs the Mute toggle/label from read-back or a failed-toggle rollback without raising MuteToggleRequested.</summary>
    public void SetMuteState(bool muted)
    {
        _volumeMuted = muted;
        _volumeSyncing = true;
        try { if (_muteToggle.Checked != muted) _muteToggle.Checked = muted; }
        finally { _volumeSyncing = false; }
        if (_volumeSlider.Enabled) _volumeLabel.Text = FormatVolumeLabel(_volumeSlider.Value, muted);
        Invalidate(true);
    }

    public void SetVolumeUnavailable()
    {
        _volumeLabel.Text = "Volume unavailable";
        _volumeSlider.Enabled = false;
        _muteToggle.Enabled = false;
        Invalidate(true);
    }

    private static string FormatVolumeLabel(int percent, bool muted) =>
        "Volume " + percent.ToString(System.Globalization.CultureInfo.InvariantCulture) + "%" + (muted ? " (muted)" : string.Empty);

    private void OnBrightnessSliderChanged(object? sender, EventArgs e)
    {
        if (_brightnessSyncing) return;
        var value = Math.Clamp(_brightnessSlider.Value, 0, 100);
        _brightnessLabel.Text = "Brightness " + value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
        Invalidate(true);
        BrightnessValueChanged?.Invoke(value);
    }

    private void OnAllDisplaysToggleChanged(object? sender, EventArgs e)
    {
        if (_allDisplaysSyncing) return;
        Invalidate(true);
        AllDisplaysChanged?.Invoke(_allDisplaysToggle.Checked);
    }

    private void OnVolumeSliderChanged(object? sender, EventArgs e)
    {
        if (_volumeSyncing) return;
        var value = Math.Clamp(_volumeSlider.Value, 0, 100);
        _volumeLabel.Text = FormatVolumeLabel(value, _volumeMuted);
        Invalidate(true);
        VolumeValueChanged?.Invoke(value);
    }

    private void OnMuteToggleCheckedChanged(object? sender, EventArgs e)
    {
        if (_volumeSyncing) return;
        _volumeMuted = _muteToggle.Checked;
        if (_volumeSlider.Enabled) _volumeLabel.Text = FormatVolumeLabel(_volumeSlider.Value, _volumeMuted);
        Invalidate(true);
        MuteToggleRequested?.Invoke(_volumeMuted);
    }

    // ----- 0.51 Keep awake row -----

    /// <summary>Sync the tray toggle from KeepAwakeService without raising KeepAwakeToggleRequested.</summary>
    public void SetKeepAwakeState(bool enabled)
    {
        _keepAwakeSyncing = true;
        try { if (_keepAwakeToggle.Checked != enabled) _keepAwakeToggle.Checked = enabled; }
        finally { _keepAwakeSyncing = false; }
        Invalidate(true);
    }

    private void OnKeepAwakeToggleCheckedChanged(object? sender, EventArgs e)
    {
        if (_keepAwakeSyncing) return;
        KeepAwakeToggleRequested?.Invoke(_keepAwakeToggle.Checked);
    }
}

/// <summary>Rounded status pill in the tray flyout header: 'Assistant status: Listening', etc.</summary>
internal sealed class TrayStatusPill : Control, IThemedControl
{
    private ThemePalette _palette;
    private string _word = "Stopped";
    private TrayStatusTone _tone = TrayStatusTone.Neutral;

    public TrayStatusPill(ThemePalette palette)
    {
        _palette = palette;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        AccessibleRole = AccessibleRole.StaticText;
        Font = new Font("Segoe UI", 8.25F, FontStyle.Bold, GraphicsUnit.Point);
        BackColor = palette.CardBackground;
        Height = 26;
        Width = 90;
        SetStatus(_word, _tone);
    }

    public void SetStatus(string word, TrayStatusTone tone)
    {
        _word = word;
        _tone = tone;
        // Custom controls expose their Text as the UIA Name; keep it the full, meaningful status phrase.
        Text = "Assistant status: " + word;
        AccessibleName = Text;
        AccessibleDescription = "Current assistant state shown in the tray flyout.";
        var textWidth = TextRenderer.MeasureText(word, Font, new Size(400, 30), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
        Width = Math.Max(78, textWidth + 32);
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
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        var color = _tone switch
        {
            TrayStatusTone.Success => _palette.Success,
            TrayStatusTone.Accent => _palette.Accent,
            TrayStatusTone.Warning => _palette.Warning,
            TrayStatusTone.Danger => _palette.Danger,
            _ => _palette.TextSecondary,
        };
        var fill = UiDrawing.Blend(_palette.CardBackground, color, _palette.IsDark ? 0.20 : 0.12);
        var border = UiDrawing.Blend(_palette.CardBackground, color, 0.58);
        var bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        var radius = (Height - 1f) / 2f;
        UiDrawing.FillRounded(g, bounds, fill, radius);
        UiDrawing.DrawRounded(g, bounds, border, radius, 1f);
        using (var dot = new SolidBrush(color)) g.FillEllipse(dot, 10f, (Height - 7f) / 2f, 7f, 7f);
        var textColor = _tone == TrayStatusTone.Neutral ? _palette.TextSecondary : _palette.IsDark ? UiDrawing.Blend(color, Color.White, 0.18) : color;
        TextRenderer.DrawText(g, _word, Font, new Rectangle(23, 0, Width - 23 - 8, Height), textColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>Rounded stat tile (caption + value) used in the left column of the tray flyout.</summary>
internal sealed class TrayStatTile : Control, IThemedControl
{
    private ThemePalette _palette;
    private string _caption = string.Empty;
    private string _value = string.Empty;

    public TrayStatTile(ThemePalette palette)
    {
        _palette = palette;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        AccessibleRole = AccessibleRole.StaticText;
        BackColor = palette.CardBackground;
    }

    public void SetContent(string visualCaption, string value, string accessibleCaption)
    {
        _caption = visualCaption;
        _value = value;
        Text = accessibleCaption + ": " + value;
        AccessibleName = Text;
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
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        var bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        var fill = UiDrawing.Blend(_palette.CardBackground, _palette.TextSecondary, _palette.IsDark ? 0.10 : 0.06);
        var border = UiDrawing.Blend(_palette.CardBackground, _palette.TextSecondary, _palette.IsDark ? 0.18 : 0.14);
        UiDrawing.FillRounded(g, bounds, fill, 11f);
        UiDrawing.DrawRounded(g, bounds, border, 11f, 1f);
        using var captionFont = new Font("Segoe UI", 7.5F, FontStyle.Bold, GraphicsUnit.Point);
        TextRenderer.DrawText(g, _caption, captionFont, new Rectangle(12, 13, Width - 24, 16), _palette.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        using var valueFont = new Font("Segoe UI", 10.5F, FontStyle.Bold, GraphicsUnit.Point);
        TextRenderer.DrawText(g, _value, valueFont, new Rectangle(12, 40, Width - 24, 38), _palette.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>
/// Custom-painted button used for both the flyout's action rows (glyph + left-aligned label) and the bottom icon
/// buttons (icon only; Text stays the accessible name). Supports hover/press/disabled, focus ring and the accent
/// highlight used for 'Open Hex Voice Assistant'.
/// </summary>
internal sealed class TrayButton : Button, IThemedControl
{
    private readonly bool _iconOnly;
    private ThemePalette _palette;
    private bool _hovered;
    private bool _pressed;

    public string Glyph { get; set; } = string.Empty;
    public bool Highlighted { get; set; }
    public bool Danger { get; set; }

    public TrayButton(ThemePalette palette, bool iconOnly = false)
    {
        _palette = palette;
        _iconOnly = iconOnly;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
        TabStop = true;
        Font = new Font("Segoe UI", 9.25F, FontStyle.Bold, GraphicsUnit.Point);
        AccessibleRole = AccessibleRole.PushButton;
        BackColor = palette.CardBackground;
    }

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        BackColor = surface;
        Invalidate();
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        // Keep the UIA name in sync when the update action flips between Check for updates / Restart to update.
        if (!string.IsNullOrEmpty(Text)) AccessibleName = Text;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var palette = _palette;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        var bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        var radius = 8f;
        var accent = Danger ? palette.Danger : palette.Accent;
        Color fill, border, textColor, glyphColor;
        if (!Enabled)
        {
            fill = UiDrawing.Blend(palette.CardBackground, palette.TextSecondary, 0.035);
            border = UiDrawing.Blend(palette.CardBackground, palette.TextSecondary, 0.07);
            textColor = palette.DisabledText;
            glyphColor = palette.DisabledText;
        }
        else if (Highlighted)
        {
            fill = UiDrawing.Blend(palette.CardBackground, accent, palette.IsDark ? 0.20 : 0.10);
            border = accent;
            textColor = palette.TextPrimary;
            glyphColor = accent;
        }
        else if (_pressed)
        {
            fill = palette.SelectedBackground;
            border = UiDrawing.Blend(palette.CardBackground, palette.TextSecondary, 0.20);
            textColor = palette.TextPrimary;
            glyphColor = Danger ? palette.Danger : palette.TextPrimary;
        }
        else if (_hovered)
        {
            fill = Danger ? UiDrawing.Blend(palette.CardBackground, palette.Danger, palette.IsDark ? 0.22 : 0.12) : palette.HoverBackground;
            border = Danger ? UiDrawing.Blend(palette.CardBackground, palette.Danger, 0.55) : UiDrawing.Blend(palette.CardBackground, palette.TextSecondary, 0.20);
            textColor = palette.TextPrimary;
            glyphColor = Danger ? palette.Danger : palette.TextPrimary;
        }
        else
        {
            fill = UiDrawing.Blend(palette.CardBackground, palette.TextSecondary, palette.IsDark ? 0.05 : 0.03);
            border = UiDrawing.Blend(palette.CardBackground, palette.TextSecondary, palette.IsDark ? 0.11 : 0.09);
            textColor = palette.TextPrimary;
            glyphColor = Danger ? palette.Danger : palette.TextSecondary;
        }
        UiDrawing.FillRounded(g, bounds, fill, radius);
        UiDrawing.DrawRounded(g, bounds, border, radius, Highlighted ? 1.5f : 1f);
        if (Focused && ShowFocusCues)
        {
            var ring = RectangleF.Inflate(bounds, -1.5f, -1.5f);
            UiDrawing.DrawRounded(g, ring, palette.Accent, Math.Max(0f, radius - 1.5f), 1.4f);
        }
        if (!string.IsNullOrEmpty(Glyph))
        {
            using var glyphFont = new Font("Segoe MDL2 Assets", _iconOnly ? 11F : 10.5F, FontStyle.Regular, GraphicsUnit.Point);
            var glyphRect = _iconOnly ? ClientRectangle : new Rectangle(12, 0, 24, Height);
            TextRenderer.DrawText(g, Glyph, glyphFont, glyphRect, glyphColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
        if (!_iconOnly)
        {
            TextRenderer.DrawText(g, Text, Font, new Rectangle(40, 0, Width - 50, Height), textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; _pressed = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); if (!Enabled) { _hovered = false; _pressed = false; } Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
}
