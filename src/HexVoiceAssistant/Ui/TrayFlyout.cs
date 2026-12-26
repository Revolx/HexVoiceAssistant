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
    private readonly TrayButton _brightnessDownButton;
    private readonly TrayButton _brightnessUpButton;
    private bool _brightnessAvailable;
    private readonly Label _volumeIconLabel;
    private readonly Label _volumeLabel;
    private readonly TrayButton _volumeDownButton;
    private readonly TrayButton _volumeUpButton;
    private readonly TrayButton _muteButton;
    private readonly ToggleSwitch _keepAwakeToggle;
    private bool _keepAwakeSyncing;

    public event Action<string>? ActionRequested;
    /// <summary>0.50 tray brightness row: asks the owner to apply a ±10 step (latest wins, active display only).</summary>
    public event Action<int>? BrightnessStepRequested;
    /// <summary>0.51 tray volume row: ±10 step and mute toggle requests; the owner applies them through QuickControlsService.</summary>
    public event Action<int>? VolumeStepRequested;
    public event Action? MuteToggleRequested;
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
        ClientSize = new Size(520, 480); // 0.51: brightness + volume + Keep awake rows above the footer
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

        _gearButton = NewIconButton("Tray settings", "\uE713", 16, 440);
        _refreshButton = NewIconButton("Refresh tray status", "\uE72C", 50, 440);
        _closeButton = NewIconButton("Close tray menu", "\uE711", 474, 440, danger: true);
        Controls.Add(_gearButton);
        Controls.Add(_refreshButton);
        Controls.Add(_closeButton);

        // 0.50: compact brightness quick row (sun icon + live value + -10/+10 buttons), above the footer divider.
        _brightnessIconLabel = new Label
        {
            Text = "\uE706",
            AutoSize = false,
            Location = new Point(16, 300),
            Size = new Size(26, 28),
            Font = new Font("Segoe MDL2 Assets", 12F, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = palette.TextSecondary,
            BackColor = palette.CardBackground,
            TextAlign = ContentAlignment.MiddleCenter,
            UseMnemonic = false,
            AccessibleName = "Brightness",
            AccessibleDescription = "Screen brightness for the active display",
        };
        _brightnessLabel = new Label
        {
            Text = "Brightness —",
            AutoSize = false,
            Location = new Point(46, 300),
            Size = new Size(370, 28),
            Font = new Font("Segoe UI", 9.25F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = palette.TextPrimary,
            BackColor = palette.CardBackground,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
        };
        _brightnessDownButton = NewIconButton("Brightness down", "\uE738", 428, 300);
        _brightnessUpButton = NewIconButton("Brightness up", "\uE710", 470, 300);
        _brightnessDownButton.Enabled = false;
        _brightnessUpButton.Enabled = false;
        _brightnessDownButton.Click += (_, _) => BrightnessStepRequested?.Invoke(-10);
        _brightnessUpButton.Click += (_, _) => BrightnessStepRequested?.Invoke(10);
        Controls.Add(_brightnessIconLabel);
        Controls.Add(_brightnessLabel);
        Controls.Add(_brightnessDownButton);
        Controls.Add(_brightnessUpButton);

        // 0.51: volume quick row (speaker icon + live value + -10/+10 + Mute/Unmute).
        _volumeIconLabel = new Label
        {
            Text = "\uE767",
            AutoSize = false,
            Location = new Point(16, 344),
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
            Location = new Point(46, 344),
            Size = new Size(330, 28),
            Font = new Font("Segoe UI", 9.25F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = palette.TextPrimary,
            BackColor = palette.CardBackground,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
        };
        _volumeDownButton = NewIconButton("Volume down", "\uE738", 390, 344);
        _volumeUpButton = NewIconButton("Volume up", "\uE710", 430, 344);
        _muteButton = NewIconButton("Mute", "\uE74F", 470, 344);
        _volumeDownButton.Enabled = false;
        _volumeUpButton.Enabled = false;
        _muteButton.Enabled = false;
        _volumeDownButton.Click += (_, _) => VolumeStepRequested?.Invoke(-10);
        _volumeUpButton.Click += (_, _) => VolumeStepRequested?.Invoke(10);
        _muteButton.Click += (_, _) => MuteToggleRequested?.Invoke();
        Controls.Add(_volumeIconLabel);
        Controls.Add(_volumeLabel);
        Controls.Add(_volumeDownButton);
        Controls.Add(_volumeUpButton);
        Controls.Add(_muteButton);

        // 0.51: Keep awake toggle row (shares KeepAwakeService with Home and voice; free).
        _keepAwakeToggle = new ToggleSwitch
        {
            Location = new Point(16, 390),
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
            Location = new Point(72, 388),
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
            Location = new Point(88, 444),
            Size = new Size(380, 20),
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
        g.DrawLine(divider, 16, 430, Width - 16, 430);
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

    /// <summary>0.50: brightness read pending — show the em dash and keep both step buttons disabled.</summary>
    public void SetBrightnessPending()
    {
        _brightnessAvailable = false;
        _brightnessLabel.Text = "Brightness —";
        _brightnessDownButton.Enabled = false;
        _brightnessUpButton.Enabled = false;
        Invalidate(true);
    }

    /// <summary>0.50: read-back or successful set value, e.g. 'Brightness 72%'; enables Brightness down/up.</summary>
    public void SetBrightnessValue(int percent)
    {
        _brightnessAvailable = true;
        _brightnessLabel.Text = "Brightness " + Math.Clamp(percent, 0, 100).ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
        _brightnessDownButton.Enabled = true;
        _brightnessUpButton.Enabled = true;
        Invalidate(true);
    }

    /// <summary>0.50: DDC/CI unsupported or failed — unavailable label and both step buttons disabled.</summary>
    public void SetBrightnessUnavailable()
    {
        _brightnessAvailable = false;
        _brightnessLabel.Text = "Brightness unavailable";
        _brightnessDownButton.Enabled = false;
        _brightnessUpButton.Enabled = false;
        Invalidate(true);
    }

    /// <summary>0.50: a ±10 apply is in flight; disable both buttons until the read-back result arrives.</summary>
    public void SetBrightnessBusy(bool busy)
    {
        _brightnessAvailable = !busy && _brightnessAvailable;
        _brightnessDownButton.Enabled = !busy;
        _brightnessUpButton.Enabled = !busy;
        Invalidate(true);
    }

    // ----- 0.51 volume row -----

    public void SetVolumePending()
    {
        _volumeLabel.Text = "Volume —";
        _volumeDownButton.Enabled = false;
        _volumeUpButton.Enabled = false;
        _muteButton.Enabled = false;
        Invalidate(true);
    }

    /// <summary>Live volume label: 'Volume 42%' or 'Volume 42% (muted)'; enables down/up + Mute/Unmute.</summary>
    public void SetVolumeValue(int percent, bool muted)
    {
        var clean = Math.Clamp(percent, 0, 100).ToString(System.Globalization.CultureInfo.InvariantCulture);
        _volumeLabel.Text = "Volume " + clean + "%" + (muted ? " (muted)" : string.Empty);
        _muteButton.Text = muted ? "Unmute" : "Mute";
        _muteButton.Glyph = muted ? "\uE767" : "\uE74F";
        _volumeDownButton.Enabled = true;
        _volumeUpButton.Enabled = true;
        _muteButton.Enabled = true;
        Invalidate(true);
    }

    public void SetVolumeUnavailable()
    {
        _volumeLabel.Text = "Volume unavailable";
        _volumeDownButton.Enabled = false;
        _volumeUpButton.Enabled = false;
        _muteButton.Enabled = false;
        Invalidate(true);
    }

    public void SetVolumeBusy(bool busy)
    {
        _volumeDownButton.Enabled = !busy;
        _volumeUpButton.Enabled = !busy;
        _muteButton.Enabled = !busy;
        Invalidate(true);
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
