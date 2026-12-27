using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// 0.50/0.51 Quick controls card (now at the TOP of the System page, 0.51) + tray brightness/volume/Keep awake rows. Free for everyone: manual brightness (DDC/CI active display or
/// all DDC/CI-capable displays), volume/mute, media transport and (after the core merge) keep awake. Hardware calls
/// always run off the UI thread via Task.Run; brightness/volume slider edits are debounced (300 ms) latest-wins and
/// programmatic reads never trigger writes. Harness builds get an in-memory fake via QuickControlsService.CreateDefault
/// (HEXVOICE_E2E_QUICK_CONTROLS_FAKE=1 or quiet mode); normal builds use the real platform and ignore the seam.
/// </summary>
internal sealed partial class MainForm
{
    private const int QuickControlsDebounceMs = 300;
    /// <summary>Harness-only message: simulate a non-UI/voice thread toggling KeepAwakeService to test Changed → toggle sync.</summary>
    private const int WmQuickKeepAwakeTestToggle = 0x8000 + 0x350;
    private const string QuickBrightnessUnavailableText = "Brightness unavailable on this display (DDC/CI)";
    private const string QuickVolumeUnavailableText = "Volume unavailable on this device";

    private readonly record struct QuickBrightnessRequest(int Percent, bool AllMonitors);

    private QuickControlsService? _quickControls;
    private readonly QuickPercentSlider _quickBrightnessSlider = new();
    private readonly QuickPercentSlider _quickVolumeSlider = new();
    private readonly ToggleSwitch _quickAllDisplaysToggle = new() { AccessibleName = "All displays", Margin = new Padding(0, 1, 8, 0) };
    private readonly ToggleSwitch _quickMuteToggle = new() { AccessibleName = "Mute", Margin = new Padding(0, 1, 8, 0) };
    private readonly ToggleSwitch _quickKeepAwakeToggle = new() { AccessibleName = "Keep this PC awake", Margin = new Padding(0, 1, 8, 0) };
    private Label _quickBrightnessValue = null!;
    private Label _quickVolumeValue = null!;
    private Label _quickTimerLabel = null!;
    private readonly List<ModernButton> _quickBrightnessPresetButtons = new();
    private readonly List<ModernButton> _quickTimerButtons = new();
    private ModernButton? _quickCancelTimerButton;
    private System.Windows.Forms.Timer? _quickTimerTick;
    private bool _quickUiBuilt;
    private bool _quickBrightnessAvailable;
    private bool _quickVolumeAvailable;
    private bool _quickBrightnessSyncing;
    private bool _quickVolumeSyncing;
    private bool _quickKeepAwakeSyncing;
    private bool _quickControlsRefreshInFlight;
    private long _quickSystemLastRefreshAt;
    private CardPanel? _systemQuickControlsCard;
    private ModernButton? _quickControlsShortcutButton;
    private int _quickControlsRefreshGeneration;
    private int _quickVolumeGeneration;
    private LatestWinsDebouncer<QuickBrightnessRequest>? _quickBrightnessDebouncer;
    private LatestWinsDebouncer<int>? _quickVolumeDebouncer;

    // 0.56 tray brightness/volume sliders: debounced latest-wins writes like System; All displays is shared with
    // _quickAllDisplaysToggle (guarded so mirroring the two toggles never echoes a write).
    private LatestWinsDebouncer<QuickBrightnessRequest>? _trayBrightnessDebouncer;
    private LatestWinsDebouncer<int>? _trayVolumeDebouncer;
    private bool _quickAllDisplaysSyncing;
    private int? _trayBrightnessPercent;
    private bool _trayBrightnessAvailable;
    private int _trayBrightnessGeneration;
    private int? _trayVolumePercent;
    private bool _trayVolumeMuted;
    private bool _trayVolumeAvailable;
    private int _trayVolumeGeneration;

    /// <summary>Builds the Quick controls card. 0.51: placed at the TOP of the System page (after the Basic hint row, before Live overview/dashboard); never duplicated on Home.</summary>
    private CardPanel BuildQuickControlsCard()
    {
        _quickControls ??= QuickControlsService.CreateDefault();
        var card = new CardPanel { Height = 400, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16), AccessibleName = "Quick controls" };
        var layout = NewCardLayout(card);
        AddCardTitle(layout, "Quick controls", "Brightness, volume, timers, media and sleep controls for this PC. All Quick controls are available on Free.");

        _quickBrightnessValue = MakeLabel("Brightness: —", 9.5F, FontStyle.Bold);
        _quickBrightnessValue.Margin = new Padding(0, 4, 16, 0);
        _quickBrightnessValue.UseMnemonic = false;
        var brightnessHeader = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Margin = new Padding(0, 0, 0, 2), Padding = new Padding(0) };
        brightnessHeader.Controls.Add(_quickBrightnessValue);
        brightnessHeader.Controls.Add(_quickAllDisplaysToggle);
        var allDisplaysLabel = MakeLabel("All displays", 9F, FontStyle.Regular, "muted");
        allDisplaysLabel.Margin = new Padding(0, 5, 0, 0);
        allDisplaysLabel.UseMnemonic = false;
        brightnessHeader.Controls.Add(allDisplaysLabel);
        AddAutoRow(layout, brightnessHeader);
        _quickBrightnessSlider.Minimum = 0;
        _quickBrightnessSlider.Maximum = 100;
        _quickBrightnessSlider.SmallChange = 1;
        _quickBrightnessSlider.LargeChange = 10;
        _quickBrightnessSlider.Value = 60;
        _quickBrightnessSlider.Dock = DockStyle.Fill;
        _quickBrightnessSlider.Height = 40;
        _quickBrightnessSlider.Margin = new Padding(0, 0, 0, 6);
        _quickBrightnessSlider.SetAccessibleName("Brightness");
        _quickBrightnessSlider.ValueChanged += OnQuickBrightnessSliderChanged;
        _quickBrightnessSlider.Enabled = false;
        AddAutoRow(layout, _quickBrightnessSlider);

        // 0.51: quick brightness presets (verified against All displays, through the same debounced QuickControlsService path).
        var presetLabel = MakeLabel("Brightness presets", 8.75F, FontStyle.Regular, "muted");
        presetLabel.Margin = new Padding(0, 0, 10, 4);
        presetLabel.UseMnemonic = false;
        var presetRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Margin = new Padding(0, 0, 0, 8), Padding = new Padding(0) };
        presetRow.Controls.Add(presetLabel);
        foreach (var percent in new[] { 25, 50, 75, 100 })
        {
            var presetValue = percent;
            var presetButton = new ModernButton
            {
                Text = percent.ToString(CultureInfo.InvariantCulture) + "%",
                AccessibleName = "Brightness " + percent.ToString(CultureInfo.InvariantCulture) + "%",
                AccessibleDescription = "Set brightness to " + percent.ToString(CultureInfo.InvariantCulture) + " percent.",
                Kind = ButtonKind.Secondary,
                Size = new Size(60, 30),
                Margin = new Padding(0, 0, 8, 6),
                Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point),
                Enabled = false,
            };
            presetButton.Click += (_, _) => OnQuickBrightnessPresetClicked(presetValue);
            _quickBrightnessPresetButtons.Add(presetButton);
            presetRow.Controls.Add(presetButton);
        }
        AddAutoRow(layout, presetRow);

        _quickVolumeValue = MakeLabel("Volume: —", 9.5F, FontStyle.Bold);
        _quickVolumeValue.Margin = new Padding(0, 4, 16, 0);
        _quickVolumeValue.UseMnemonic = false;
        var volumeHeader = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Margin = new Padding(0, 0, 0, 2), Padding = new Padding(0) };
        volumeHeader.Controls.Add(_quickVolumeValue);
        volumeHeader.Controls.Add(_quickMuteToggle);
        var muteLabel = MakeLabel("Mute", 9F, FontStyle.Regular, "muted");
        muteLabel.Margin = new Padding(0, 5, 0, 0);
        muteLabel.UseMnemonic = false;
        volumeHeader.Controls.Add(muteLabel);
        AddAutoRow(layout, volumeHeader);
        _quickVolumeSlider.Minimum = 0;
        _quickVolumeSlider.Maximum = 100;
        _quickVolumeSlider.SmallChange = 1;
        _quickVolumeSlider.LargeChange = 10;
        _quickVolumeSlider.Value = 50;
        _quickVolumeSlider.Dock = DockStyle.Fill;
        _quickVolumeSlider.Height = 40;
        _quickVolumeSlider.Margin = new Padding(0, 0, 0, 8);
        _quickVolumeSlider.SetAccessibleName("Volume");
        _quickVolumeSlider.ValueChanged += OnQuickVolumeSliderChanged;
        _quickVolumeSlider.Enabled = false;
        AddAutoRow(layout, _quickVolumeSlider);

        var mediaRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Margin = new Padding(0, 0, 0, 6), Padding = new Padding(0) };
        var previousButton = QuickMediaButton("Previous");
        var playPauseButton = QuickMediaButton("Play/Pause");
        var nextButton = QuickMediaButton("Next");
        previousButton.Click += (_, _) => SendQuickMedia(MediaKey.Previous, "previous");
        playPauseButton.Click += (_, _) => SendQuickMedia(MediaKey.PlayPause, "play-pause");
        nextButton.Click += (_, _) => SendQuickMedia(MediaKey.Next, "next");
        mediaRow.Controls.Add(previousButton);
        mediaRow.Controls.Add(playPauseButton);
        mediaRow.Controls.Add(nextButton);
        AddAutoRow(layout, mediaRow);

        // 0.50 core merge: Keep awake is a Free control bound to the process-wide KeepAwakeService (voice also changes it).
        _quickKeepAwakeToggle.CheckedChanged += OnQuickKeepAwakeToggleChanged;
        var keepAwakeRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0, 0, 0, 2), Padding = new Padding(0) };
        keepAwakeRow.Controls.Add(_quickKeepAwakeToggle);
        var keepAwakeLabel = MakeLabel("Keep this PC awake", 9.5F, FontStyle.Bold);
        keepAwakeLabel.Margin = new Padding(0, 5, 0, 0);
        keepAwakeLabel.UseMnemonic = false;
        keepAwakeRow.Controls.Add(keepAwakeLabel);
        AddAutoRow(layout, keepAwakeRow);
        var keepAwakeHelper = MakeLabel("Stops Windows sleeping or turning off the display while this is on. Turn off, or exit the app, to let the PC sleep again.", 8.5F, FontStyle.Regular, "muted");
        keepAwakeHelper.AutoSize = true;
        keepAwakeHelper.MaximumSize = new Size(620, 0);
        keepAwakeHelper.Margin = new Padding(0, 0, 0, 6);
        keepAwakeHelper.UseMnemonic = false;
        AddAutoRow(layout, keepAwakeHelper);

        // 0.51: Quick timer (same single SystemTimerService timer as voice): 5/10/15/25 min + Cancel, live countdown.
        var timerHeader = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Margin = new Padding(0, 4, 0, 4), Padding = new Padding(0) };
        var timerTitle = MakeLabel("Quick timer", 9.5F, FontStyle.Bold);
        timerTitle.Margin = new Padding(0, 0, 14, 0);
        timerTitle.UseMnemonic = false;
        timerHeader.Controls.Add(timerTitle);
        _quickTimerLabel = MakeLabel("No timer is running.", 9.5F, FontStyle.Bold);
        _quickTimerLabel.Margin = new Padding(0, 0, 0, 0);
        _quickTimerLabel.UseMnemonic = false;
        _quickTimerLabel.AccessibleDescription = "Countdown for the active one-shot timer, or a note that no timer is running.";
        timerHeader.Controls.Add(_quickTimerLabel);
        AddAutoRow(layout, timerHeader);
        var timerRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Margin = new Padding(0, 0, 0, 4), Padding = new Padding(0) };
        foreach (var minutes in new[] { 5, 10, 15, 25 })
        {
            var presetMinutes = minutes;
            var timerButton = new ModernButton
            {
                Text = minutes.ToString(CultureInfo.InvariantCulture) + " min",
                AccessibleName = minutes.ToString(CultureInfo.InvariantCulture) + " min",
                AccessibleDescription = "Start a " + minutes.ToString(CultureInfo.InvariantCulture) + " minute timer.",
                Kind = ButtonKind.Secondary,
                Size = new Size(76, 32),
                Margin = new Padding(0, 0, 8, 6),
                Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
            };
            timerButton.Click += (_, _) => StartQuickTimer(presetMinutes);
            _quickTimerButtons.Add(timerButton);
            timerRow.Controls.Add(timerButton);
        }
        _quickCancelTimerButton = new ModernButton
        {
            Text = "Cancel timer",
            AccessibleName = "Cancel timer",
            Kind = ButtonKind.Secondary,
            Size = new Size(110, 32),
            Margin = new Padding(0, 0, 8, 6),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
            Enabled = false,
        };
        _quickCancelTimerButton.Click += (_, _) => CancelQuickTimer();
        timerRow.Controls.Add(_quickCancelTimerButton);
        AddAutoRow(layout, timerRow);
        var timerNote = MakeLabel("One timer, shared with the System page and voice commands (for example, 'set a timer for 10 minutes').", 8.5F, FontStyle.Regular, "muted");
        timerNote.AutoSize = true;
        timerNote.MaximumSize = new Size(620, 0);
        timerNote.Margin = new Padding(0, 0, 0, 6);
        timerNote.UseMnemonic = false;
        AddAutoRow(layout, timerNote);

        var note = MakeLabel("Manual controls only — nothing here needs Pro or sends anything to Hex. Brightness uses DDC/CI, so some monitors may not support it.", 8.5F, FontStyle.Regular, "muted");
        note.AutoSize = true;
        note.MaximumSize = new Size(620, 0);
        note.Margin = new Padding(0, 2, 0, 0);
        note.UseMnemonic = false;
        AddAutoRow(layout, note);

        _quickAllDisplaysToggle.CheckedChanged += OnQuickAllDisplaysChanged;
        _quickMuteToggle.CheckedChanged += OnQuickMuteChanged;
        _quickUiBuilt = true;
        KeepAwakeService.Changed += OnKeepAwakeServiceChanged;
        ApplyQuickKeepAwakeState(KeepAwakeService.IsEnabled);
        _quickTimerTick = new System.Windows.Forms.Timer { Interval = 500 };
        _quickTimerTick.Tick += (_, _) => UpdateQuickTimerUi();
        _quickTimerTick.Start();
        UpdateQuickTimerUi();
        VisibleChanged += (_, _) =>
        {
            if (Visible && _interfaceReady && string.Equals(_currentPageName, "System", StringComparison.Ordinal)) RefreshQuickControlsOnSystemVisible();
        };
        return card;
    }

    private static ModernButton QuickMediaButton(string text) => new()
    {
        Text = text,
        AccessibleName = text,
        Kind = ButtonKind.Secondary,
        Size = new Size(104, 34),
        Margin = new Padding(0, 0, 8, 6),
        Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
    };

    /// <summary>Called when System becomes actually visible (sidebar navigation, Home shortcut, restore from tray, view switch).</summary>
    private void RefreshQuickControlsOnSystemVisible()
    {
        if (!_quickUiBuilt || _quickControls is null || IsDisposed || _shutdownStarted) return;
        if (!Visible || WindowState == FormWindowState.Minimized) return;
        if (!string.Equals(_currentPageName, "System", StringComparison.Ordinal)) return;
        var now = Environment.TickCount64;
        if (_quickControlsRefreshInFlight || now - _quickSystemLastRefreshAt < 400) return;
        _quickSystemLastRefreshAt = now;
        RefreshQuickControlsUi();
    }

    /// <summary>Refreshes brightness + volume from the OS asynchronously. Never blocks the UI thread and never runs before the System page is shown.</summary>
    private void RefreshQuickControlsUi()
    {
        if (!_quickUiBuilt || _quickControls is null || IsDisposed) return;
        var generation = ++_quickControlsRefreshGeneration;
        _quickControlsRefreshInFlight = true;
        _quickBrightnessAvailable = false;
        _quickVolumeAvailable = false;
        _quickBrightnessValue.Text = "Brightness: —";
        _quickVolumeValue.Text = "Volume: —";
        _quickBrightnessSlider.Enabled = false;
        _quickAllDisplaysToggle.Enabled = false;
        _quickVolumeSlider.Enabled = false;
        _quickMuteToggle.Enabled = false;
        foreach (var presetButton in _quickBrightnessPresetButtons) presetButton.Enabled = false;
        ApplyQuickKeepAwakeState(KeepAwakeService.IsEnabled);
        UpdateQuickTimerUi();
        _ = ReadQuickControlsAsync(generation);
    }

    private async Task ReadQuickControlsAsync(int generation)
    {
        var service = _quickControls;
        if (service is null) return;
        try
        {
            var brightness = await Task.Run(() => service.ReadBrightness(false, "system"));
            if (IsDisposed || generation != _quickControlsRefreshGeneration) return;
            ApplyQuickBrightnessResult(brightness);
            var volume = await Task.Run(() =>
            {
                return service.TryReadVolume(out var state, "system") ? state : null;
            });
            if (IsDisposed || generation != _quickControlsRefreshGeneration) return;
            if (volume is VolumeState state) ApplyQuickVolumeState(state);
            else SetQuickVolumeUnavailable();
        }
        catch (Exception ex)
        {
            if (IsDisposed || generation != _quickControlsRefreshGeneration) return;
            AppLog.Warn("QUICK_CONTROLS_REFRESH_FAILED: " + ex.GetType().Name);
            SetQuickBrightnessUnavailable();
            SetQuickVolumeUnavailable();
        }
        finally
        {
            if (generation == _quickControlsRefreshGeneration) _quickControlsRefreshInFlight = false;
        }
    }

    private void ApplyQuickBrightnessResult(BrightnessResult result)
    {
        if (result.Success && result.Value is int value)
        {
            _quickBrightnessAvailable = true;
            _quickBrightnessSyncing = true;
            try { _quickBrightnessSlider.Value = value; } finally { _quickBrightnessSyncing = false; }
            _quickBrightnessValue.Text = "Brightness: " + value.ToString(CultureInfo.InvariantCulture) + "%";
            _quickBrightnessSlider.Enabled = true;
            _quickAllDisplaysToggle.Enabled = true;
            foreach (var presetButton in _quickBrightnessPresetButtons) presetButton.Enabled = true;
        }
        else SetQuickBrightnessUnavailable();
    }

    private void SetQuickBrightnessUnavailable()
    {
        _quickBrightnessAvailable = false;
        _quickBrightnessValue.Text = QuickBrightnessUnavailableText;
        _quickBrightnessSlider.Enabled = false;
        _quickAllDisplaysToggle.Enabled = false;
        foreach (var presetButton in _quickBrightnessPresetButtons) presetButton.Enabled = false;
    }

    private void ApplyQuickVolumeState(VolumeState state)
    {
        _quickVolumeAvailable = true;
        _quickVolumeSyncing = true;
        try
        {
            _quickVolumeSlider.Value = state.Percent;
            _quickMuteToggle.Checked = state.Muted;
        }
        finally { _quickVolumeSyncing = false; }
        _quickVolumeValue.Text = "Volume: " + state.Percent.ToString(CultureInfo.InvariantCulture) + "%";
        _quickVolumeSlider.Enabled = true;
        _quickMuteToggle.Enabled = true;
    }

    private void SetQuickVolumeUnavailable()
    {
        _quickVolumeAvailable = false;
        _quickVolumeValue.Text = QuickVolumeUnavailableText;
        _quickVolumeSlider.Enabled = false;
        _quickMuteToggle.Enabled = false;
    }

    private void OnQuickBrightnessSliderChanged(object? sender, EventArgs e)
    {
        if (_quickBrightnessSyncing || !_quickBrightnessAvailable) return;
        _quickBrightnessValue.Text = "Brightness: " + _quickBrightnessSlider.Value.ToString(CultureInfo.InvariantCulture) + "%";
        ScheduleQuickBrightnessApply(_quickBrightnessSlider.Value);
    }

    private void OnQuickAllDisplaysChanged(object? sender, EventArgs e)
    {
        if (_quickAllDisplaysSyncing) return;
        // 0.56: share the state with the tray All displays toggle without letting the mirror raise a write in the tray.
        if (_trayFlyout is { IsDisposed: false }) _trayFlyout.SetAllDisplaysState(_quickAllDisplaysToggle.Checked);
        if (_quickBrightnessSyncing || !_quickBrightnessAvailable) return;
        // Re-schedule the current slider value with the new all-monitors flag so a pending edit cannot use the old flag.
        ScheduleQuickBrightnessApply(_quickBrightnessSlider.Value);
    }

    private void ScheduleQuickBrightnessApply(int percent)
    {
        if (_quickControls is null) return;
        _quickBrightnessDebouncer ??= new LatestWinsDebouncer<QuickBrightnessRequest>(ApplyQuickBrightnessRequestAsync,
            ex => AppLog.Warn("QUICK_CONTROLS_ERROR: brightness; " + ex.GetType().Name));
        var request = new QuickBrightnessRequest(percent, _quickAllDisplaysToggle.Checked);
        _quickBrightnessDebouncer.Schedule(request, QuickControlsDebounceMs);
    }

    private async Task ApplyQuickBrightnessRequestAsync(QuickBrightnessRequest request, CancellationToken token)
    {
        var service = _quickControls;
        if (service is null || IsDisposed || !_quickBrightnessAvailable) return;
        var result = await Task.Run(() => service.SetBrightness(request.Percent, request.AllMonitors, "system"));
        if (IsDisposed || token.IsCancellationRequested) return;
        if (result.Success && result.Value is int value)
        {
            _quickBrightnessAvailable = true;
            _quickBrightnessSyncing = true;
            try { _quickBrightnessSlider.Value = value; } finally { _quickBrightnessSyncing = false; }
            _quickBrightnessValue.Text = "Brightness: " + value.ToString(CultureInfo.InvariantCulture) + "%";
            _quickBrightnessSlider.Enabled = true;
            _quickAllDisplaysToggle.Enabled = true;
            foreach (var presetButton in _quickBrightnessPresetButtons) presetButton.Enabled = true;
        }
        else SetQuickBrightnessUnavailable();
    }

    private void OnQuickVolumeSliderChanged(object? sender, EventArgs e)
    {
        if (_quickVolumeSyncing || !_quickVolumeAvailable) return;
        _quickVolumeValue.Text = "Volume: " + _quickVolumeSlider.Value.ToString(CultureInfo.InvariantCulture) + "%";
        if (_quickControls is null) return;
        _quickVolumeDebouncer ??= new LatestWinsDebouncer<int>(ApplyQuickVolumeRequestAsync,
            ex => AppLog.Warn("QUICK_CONTROLS_ERROR: volume; " + ex.GetType().Name));
        _quickVolumeDebouncer.Schedule(_quickVolumeSlider.Value, QuickControlsDebounceMs);
    }

    private async Task ApplyQuickVolumeRequestAsync(int percent, CancellationToken token)
    {
        var service = _quickControls;
        if (service is null || IsDisposed || !_quickVolumeAvailable) return;
        var ok = await Task.Run(() => service.SetVolume(percent, "system"));
        if (IsDisposed || token.IsCancellationRequested) return;
        if (!ok)
        {
            SetQuickVolumeUnavailable();
            return;
        }
        var state = await Task.Run(() => service.TryReadVolume(out var current, "system") ? current : (VolumeState?)null);
        if (IsDisposed || token.IsCancellationRequested) return;
        if (state is VolumeState volume) ApplyQuickVolumeState(volume);
        else _quickVolumeValue.Text = "Volume: " + percent.ToString(CultureInfo.InvariantCulture) + "%";
    }

    private async void OnQuickMuteChanged(object? sender, EventArgs e)
    {
        if (_quickVolumeSyncing || !_quickVolumeAvailable) return;
        var service = _quickControls;
        if (service is null || IsDisposed) return;
        var want = _quickMuteToggle.Checked;
        var generation = ++_quickVolumeGeneration;
        var ok = await Task.Run(() => service.SetMute(want, "system"));
        if (IsDisposed || generation != _quickVolumeGeneration) return;
        if (!ok)
        {
            _quickMuteToggle.Checked = !want; // roll back: the OS refused the change
            AppLog.Warn("QUICK_MUTE_ROLLBACK: wanted=" + want);
            return;
        }
        var state = await Task.Run(() => service.TryReadVolume(out var current, "system") ? current : (VolumeState?)null);
        if (IsDisposed || generation != _quickVolumeGeneration) return;
        if (state is VolumeState volume) ApplyQuickVolumeState(volume);
    }

    private void SendQuickMedia(MediaKey key, string action)
    {
        var service = _quickControls;
        if (service is null) return;
        var ok = service.SendMedia(key, action);
        if (!ok) AppLog.Warn("QUICK_MEDIA_FAILED: action=" + action);
    }

    // ----- 0.51 brightness presets (share the same debounced QuickControlsService path and All displays flag) -----

    private void OnQuickBrightnessPresetClicked(int percent)
    {
        if (!_quickUiBuilt || !_quickBrightnessAvailable || _quickControls is null) return;
        var value = Math.Clamp(percent, 0, 100);
        _quickBrightnessSyncing = true;
        try { _quickBrightnessSlider.Value = value; } finally { _quickBrightnessSyncing = false; }
        _quickBrightnessValue.Text = "Brightness: " + value.ToString(CultureInfo.InvariantCulture) + "%";
        AppLog.Info("QUICK_BRIGHTNESS_PRESET value=" + value.ToString(CultureInfo.InvariantCulture) + "; all=" + (_quickAllDisplaysToggle.Checked ? "True" : "False"));
        ScheduleQuickBrightnessApply(value);
    }

    // ----- 0.51 Quick timer: same single SystemTimerService timer as voice and the System page -----

    private void StartQuickTimer(int minutes)
    {
        if (minutes <= 0) return;
        try
        {
            var started = _service.StartTimerFromUi(TimeSpan.FromMinutes(minutes));
            if (!started) AppLog.Warn("QUICK_TIMER_START_FAILED: minutes=" + minutes.ToString(CultureInfo.InvariantCulture));
            else AppLog.Info("QUICK_TIMER_START minutes=" + minutes.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception ex)
        {
            AppLog.Warn("QUICK_TIMER_START_FAILED: " + ex.GetType().Name);
        }
        UpdateQuickTimerUi();
    }

    private void CancelQuickTimer()
    {
        try { _service.CancelTimerFromUi(); }
        catch (Exception ex) { AppLog.Warn("QUICK_TIMER_CANCEL_FAILED: " + ex.GetType().Name); }
        UpdateQuickTimerUi();
    }

    /// <summary>Live countdown (500 ms UI timer): 'Timer: 04:32 left.' while active, 'No timer is running.' otherwise; Cancel enabled only while active.</summary>
    private void UpdateQuickTimerUi()
    {
        if (!_quickUiBuilt || _quickTimerLabel is null || _quickTimerLabel.IsDisposed || IsDisposed) return;
        SystemTimerService.TimerSnapshot? timer = null;
        try { timer = _service.CurrentTimer; } catch { }
        var active = timer is not null;
        var text = active ? "Timer: " + QuickControlsService.FormatTimerCountdown(timer!.Remaining) + " left." : "No timer is running.";
        if (!string.Equals(_quickTimerLabel.Text, text, StringComparison.Ordinal)) _quickTimerLabel.Text = text;
        if (_quickCancelTimerButton is not null && _quickCancelTimerButton.Enabled != active) _quickCancelTimerButton.Enabled = active;
    }

    // ----- keep awake (bound to the process-wide KeepAwakeService; voice and the toggle share one state) -----

    private void OnKeepAwakeServiceChanged(bool enabled)
    {
        // Changed is raised on the calling thread (voice executor worker or our Task.Run); always marshal to the UI thread.
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(new Action(() => ApplyQuickKeepAwakeState(enabled))); }
        catch (InvalidOperationException) { } // includes ObjectDisposedException
    }

    private void ApplyQuickKeepAwakeState(bool enabled)
    {
        if (!_quickUiBuilt || _quickKeepAwakeToggle.IsDisposed) return;
        _quickKeepAwakeSyncing = true;
        try { _quickKeepAwakeToggle.Checked = enabled; } finally { _quickKeepAwakeSyncing = false; }
        if (_trayFlyout is { IsDisposed: false }) _trayFlyout.SetKeepAwakeState(enabled);
    }

    private async void OnQuickKeepAwakeToggleChanged(object? sender, EventArgs e)
    {
        if (_quickKeepAwakeSyncing) return;
        var want = _quickKeepAwakeToggle.Checked;
        if (KeepAwakeService.IsEnabled == want) return;
        var dryRun = KeepAwakeService.IsDryRunRequested();
        AppLog.Info("QUICK_KEEP_AWAKE_TOGGLE: want=" + (want ? "true" : "false"));
        bool actual;
        try { actual = await Task.Run(() => want ? KeepAwakeService.Enable(dryRun) : KeepAwakeService.Disable(dryRun)); }
        catch (Exception ex)
        {
            AppLog.Warn("QUICK_KEEP_AWAKE_FAILED: " + ex.GetType().Name);
            actual = KeepAwakeService.IsEnabled;
        }
        if (IsDisposed) return;
        // The Changed event also marshals the new state here; re-sync from the service as the single source of truth.
        ApplyQuickKeepAwakeState(actual);
    }

    /// <summary>0.51 Home shortcut: open the System page (whatever Basic/Detailed view is active) and bring Quick controls into view.</summary>
    private void OpenQuickControlsFromHome()
    {
        if (IsDisposed) return;
        AppLog.Info("QUICK_CONTROLS_SHORTCUT: from=Home; to=System");
        ShowPage("System");
        RevealQuickControls();
    }

    /// <summary>Scrolls the System page so the Quick controls card is at the top of the viewport (same pattern as the mic-chip reveal).</summary>
    private void RevealQuickControls()
    {
        if (_systemQuickControlsCard is null || _systemQuickControlsCard.IsDisposed || IsDisposed) return;
        if (!_pages.TryGetValue("System", out var page) || page is null || !page.Visible || page.IsDisposed) return;
        var cardTop = 0;
        for (Control? control = _systemQuickControlsCard; control is not null && !ReferenceEquals(control, page); control = control.Parent)
            cardTop += control.Top;
        var viewport = page.ClientSize.Height;
        var cardBottom = cardTop + _systemQuickControlsCard.Height;
        if (viewport > 0 && (cardTop < 0 || cardBottom > viewport))
        {
            var contentTop = Math.Max(0, cardTop + page.ScrollOffset - 10);
            page.AnimateScrollTo(contentTop);
        }
    }
    // ----- 0.56 tray brightness row: shared All displays + debounced latest-wins slider writes (source=tray) -----

    private void BeginTrayBrightnessRead()
    {
        if (_trayFlyout is null || _trayFlyout.IsDisposed || _quickControls is null || IsDisposed) return;
        var generation = ++_trayBrightnessGeneration;
        _trayBrightnessDebouncer?.CancelLatest();
        _trayBrightnessPercent = null;
        _trayBrightnessAvailable = false;
        // Opening/refreshing syncs the shared All displays state and reads the real OS value asynchronously.
        var allDisplays = _quickAllDisplaysToggle.Checked;
        _trayFlyout.SetAllDisplaysState(allDisplays);
        _trayFlyout.SetBrightnessPending();
        _ = ReadTrayBrightnessAsync(generation, allDisplays);
    }

    private async Task ReadTrayBrightnessAsync(int generation, bool allDisplays)
    {
        var service = _quickControls;
        if (service is null) return;
        BrightnessResult result;
        try { result = await Task.Run(() => service.ReadBrightness(allDisplays, "tray")); }
        catch (Exception ex)
        {
            AppLog.Warn("QUICK_CONTROLS_ERROR: tray brightness read; " + ex.GetType().Name);
            result = new BrightnessResult(false, BrightnessOperation.Status, Array.Empty<int>(), 0, "read", ex.Message);
        }
        if (IsDisposed || generation != _trayBrightnessGeneration || _trayFlyout is null || _trayFlyout.IsDisposed) return;
        if (result.Success && result.Value is int value)
        {
            _trayBrightnessPercent = value;
            _trayBrightnessAvailable = true;
            _trayFlyout.SetBrightnessValue(value);
        }
        else
        {
            _trayBrightnessPercent = null;
            _trayBrightnessAvailable = false;
            _trayFlyout.SetBrightnessUnavailable();
        }
    }

    private void OnTrayBrightnessSliderChanged(int percent)
    {
        if (!_trayBrightnessAvailable || _quickControls is null || IsDisposed) return;
        var value = Math.Clamp(percent, 0, 100);
        _trayBrightnessPercent = value;
        ScheduleTrayBrightnessApply(value, _quickAllDisplaysToggle.Checked);
    }

    private void OnTrayAllDisplaysChanged(bool allDisplays)
    {
        if (IsDisposed) return;
        // Share one All displays state with the System Quick controls toggle; the guard prevents a write/echo loop.
        _quickAllDisplaysSyncing = true;
        try { _quickAllDisplaysToggle.Checked = allDisplays; }
        finally { _quickAllDisplaysSyncing = false; }
        if (!_trayBrightnessAvailable || _trayBrightnessPercent is not int current || _quickControls is null) return;
        // Like System: toggling re-applies the current brightness with the new all-monitors flag (a pending edit is replaced).
        ScheduleTrayBrightnessApply(current, allDisplays);
    }

    private void ScheduleTrayBrightnessApply(int percent, bool allMonitors)
    {
        if (_quickControls is null) return;
        _trayBrightnessDebouncer ??= new LatestWinsDebouncer<QuickBrightnessRequest>(ApplyTrayBrightnessRequestAsync,
            ex => AppLog.Warn("QUICK_CONTROLS_ERROR: tray brightness; " + ex.GetType().Name));
        _trayBrightnessDebouncer.Schedule(new QuickBrightnessRequest(Math.Clamp(percent, 0, 100), allMonitors), QuickControlsDebounceMs);
    }

    private async Task ApplyTrayBrightnessRequestAsync(QuickBrightnessRequest request, CancellationToken token)
    {
        var service = _quickControls;
        if (service is null || IsDisposed || !_trayBrightnessAvailable) return;
        var generation = _trayBrightnessGeneration;
        BrightnessResult result;
        try { result = await Task.Run(() => service.SetBrightness(request.Percent, request.AllMonitors, "tray")); }
        catch (Exception ex)
        {
            AppLog.Warn("QUICK_CONTROLS_ERROR: tray brightness set; " + ex.GetType().Name);
            result = new BrightnessResult(false, BrightnessOperation.Set, Array.Empty<int>(), 0, "set", ex.Message);
        }
        // Latest-wins: a newer slider/toggle edit or a fresh read cancels this request before it may touch the UI.
        // The slider stays enabled while a write is in flight.
        if (IsDisposed || token.IsCancellationRequested || generation != _trayBrightnessGeneration || _trayFlyout is null || _trayFlyout.IsDisposed) return;
        if (result.Success && result.Value is int value)
        {
            _trayBrightnessPercent = value;
            _trayBrightnessAvailable = true;
            _trayFlyout.SetBrightnessValue(value);
        }
        else
        {
            _trayBrightnessPercent = null;
            _trayBrightnessAvailable = false;
            _trayFlyout.SetBrightnessUnavailable();
        }
    }

    // ----- 0.56 tray volume row: debounced latest-wins slider + Mute toggle with read-back and rollback -----

    private void BeginTrayVolumeRead()
    {
        if (_trayFlyout is null || _trayFlyout.IsDisposed || _quickControls is null || IsDisposed) return;
        var generation = ++_trayVolumeGeneration;
        _trayVolumeDebouncer?.CancelLatest();
        _trayVolumePercent = null;
        _trayVolumeMuted = false;
        _trayVolumeAvailable = false;
        _trayFlyout.SetVolumePending();
        _ = ReadTrayVolumeAsync(generation);
    }

    private async Task ReadTrayVolumeAsync(int generation)
    {
        var service = _quickControls;
        if (service is null) return;
        var ok = false; VolumeState state = new(0, false);
        try { ok = await Task.Run(() => { var read = service.TryReadVolume(out var value, "tray"); state = value; return read; }); }
        catch (Exception ex) { AppLog.Warn("QUICK_CONTROLS_ERROR: tray volume read; " + ex.GetType().Name); }
        if (IsDisposed || generation != _trayVolumeGeneration || _trayFlyout is null || _trayFlyout.IsDisposed) return;
        if (ok)
        {
            _trayVolumePercent = Math.Clamp(state.Percent, 0, 100);
            _trayVolumeMuted = state.Muted;
            _trayVolumeAvailable = true;
            _trayFlyout.SetVolumeValue(_trayVolumePercent.Value, _trayVolumeMuted);
        }
        else
        {
            _trayVolumePercent = null;
            _trayVolumeAvailable = false;
            _trayFlyout.SetVolumeUnavailable();
        }
    }

    private void OnTrayVolumeSliderChanged(int percent)
    {
        if (!_trayVolumeAvailable || _quickControls is null || IsDisposed) return;
        var value = Math.Clamp(percent, 0, 100);
        _trayVolumePercent = value;
        // A newer slider edit supersedes any queued/in-flight debounced write or read-back so the live label cannot snap back.
        _trayVolumeGeneration++;
        ScheduleTrayVolumeApply(value);
    }

    private void ScheduleTrayVolumeApply(int percent)
    {
        if (_quickControls is null) return;
        _trayVolumeDebouncer ??= new LatestWinsDebouncer<int>(ApplyTrayVolumeRequestAsync,
            ex => AppLog.Warn("QUICK_CONTROLS_ERROR: tray volume; " + ex.GetType().Name));
        _trayVolumeDebouncer.Schedule(Math.Clamp(percent, 0, 100), QuickControlsDebounceMs);
    }

    private async Task ApplyTrayVolumeRequestAsync(int percent, CancellationToken token)
    {
        var service = _quickControls;
        if (service is null || IsDisposed || !_trayVolumeAvailable) return;
        var generation = _trayVolumeGeneration;
        var ok = false;
        try { ok = await Task.Run(() => service.SetVolume(percent, "tray")); }
        catch (Exception ex) { AppLog.Warn("QUICK_CONTROLS_ERROR: tray volume set; " + ex.GetType().Name); }
        if (IsDisposed || token.IsCancellationRequested || generation != _trayVolumeGeneration || _trayFlyout is null || _trayFlyout.IsDisposed) return;
        if (!ok)
        {
            _trayVolumePercent = null;
            _trayVolumeAvailable = false;
            _trayFlyout.SetVolumeUnavailable();
            return;
        }
        await ReadBackTrayVolumeAsync(generation, token);
    }

    private async void OnTrayMuteToggleRequested(bool muted)
    {
        if (!_trayVolumeAvailable || _quickControls is null || IsDisposed) return;
        var service = _quickControls;
        var generation = ++_trayVolumeGeneration;
        var ok = false;
        try { ok = await Task.Run(() => service.SetMute(muted, "tray")); }
        catch (Exception ex) { AppLog.Warn("QUICK_CONTROLS_ERROR: tray mute; " + ex.GetType().Name); }
        if (IsDisposed || generation != _trayVolumeGeneration || _trayFlyout is null || _trayFlyout.IsDisposed) return;
        if (!ok)
        {
            _trayFlyout.SetMuteState(_trayVolumeMuted); // roll back: the OS refused the change
            AppLog.Warn("QUICK_MUTE_ROLLBACK: source=tray; wanted=" + (muted ? "True" : "False"));
            return;
        }
        await ReadBackTrayVolumeAsync(generation, CancellationToken.None);
    }

    /// <summary>Reads VolumeState back after a tray slider/mute apply and shows the live value (or unavailable on failure).</summary>
    private async Task ReadBackTrayVolumeAsync(int generation, CancellationToken token)
    {
        var service = _quickControls;
        if (service is null || _trayFlyout is null || _trayFlyout.IsDisposed) return;
        var readOk = false; VolumeState state = new(0, false);
        try { readOk = await Task.Run(() => { var read = service.TryReadVolume(out var value, "tray"); state = value; return read; }); }
        catch (Exception ex) { AppLog.Warn("QUICK_CONTROLS_ERROR: tray volume readback; " + ex.GetType().Name); }
        if (IsDisposed || token.IsCancellationRequested || generation != _trayVolumeGeneration || _trayFlyout is null || _trayFlyout.IsDisposed) return;
        if (readOk)
        {
            _trayVolumePercent = Math.Clamp(state.Percent, 0, 100);
            _trayVolumeMuted = state.Muted;
            _trayVolumeAvailable = true;
            _trayFlyout.SetVolumeValue(_trayVolumePercent.Value, _trayVolumeMuted);
        }
        else
        {
            _trayVolumePercent = null;
            _trayVolumeAvailable = false;
            _trayFlyout.SetVolumeUnavailable();
        }
    }

    // ----- 0.51 tray Keep awake toggle (same KeepAwakeService + Changed sync as System/voice; dry-run aware) -----

    private async void OnTrayKeepAwakeToggleRequested(bool want)
    {
        if (KeepAwakeService.IsEnabled == want) return;
        AppLog.Info("QUICK_KEEP_AWAKE_TRAY_TOGGLE: want=" + (want ? "true" : "false"));
        var dryRun = KeepAwakeService.IsDryRunRequested();
        bool actual;
        try { actual = await Task.Run(() => want ? KeepAwakeService.Enable(dryRun) : KeepAwakeService.Disable(dryRun)); }
        catch (Exception ex)
        {
            AppLog.Warn("QUICK_KEEP_AWAKE_TRAY_FAILED: " + ex.GetType().Name);
            actual = KeepAwakeService.IsEnabled;
        }
        if (IsDisposed) return;
        ApplyQuickKeepAwakeState(actual);
        if (_trayFlyout is { IsDisposed: false }) _trayFlyout.SetKeepAwakeState(actual);
    }
}
