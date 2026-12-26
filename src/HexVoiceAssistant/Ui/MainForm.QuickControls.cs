using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// 0.50 Home Quick controls card + tray brightness row. Free for everyone: manual brightness (DDC/CI active display or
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
    private bool _quickUiBuilt;
    private bool _quickBrightnessAvailable;
    private bool _quickVolumeAvailable;
    private bool _quickBrightnessSyncing;
    private bool _quickVolumeSyncing;
    private bool _quickKeepAwakeSyncing;
    private bool _quickControlsRefreshInFlight;
    private long _quickHomeLastRefreshAt;
    private int _quickControlsRefreshGeneration;
    private int _quickVolumeGeneration;
    private LatestWinsDebouncer<QuickBrightnessRequest>? _quickBrightnessDebouncer;
    private LatestWinsDebouncer<int>? _quickVolumeDebouncer;

    // Tray brightness row state (active display only).
    private int? _trayBrightnessPercent;
    private bool _trayBrightnessAvailable;
    private bool _trayBrightnessBusy;
    private int _trayBrightnessGeneration;

    /// <summary>Builds the Home Quick controls card. Inserted between the hero and the bottom two cards.</summary>
    private CardPanel BuildQuickControlsCard()
    {
        _quickControls ??= QuickControlsService.CreateDefault();
        var card = new CardPanel { Height = 400, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16), AccessibleName = "Quick controls" };
        var layout = NewCardLayout(card);
        AddCardTitle(layout, "Quick controls", "Brightness, volume, media and sleep controls for this PC. All Quick controls are available on Free.");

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
        VisibleChanged += (_, _) =>
        {
            if (Visible && _interfaceReady && string.Equals(_currentPageName, "Home", StringComparison.Ordinal)) RefreshQuickControlsOnHomeVisible();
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

    /// <summary>Called when Home becomes actually visible (startup post-show, sidebar navigation, restore from tray).</summary>
    private void RefreshQuickControlsOnHomeVisible()
    {
        if (!_quickUiBuilt || _quickControls is null || IsDisposed || _shutdownStarted) return;
        if (!Visible || WindowState == FormWindowState.Minimized) return;
        if (!string.Equals(_currentPageName, "Home", StringComparison.Ordinal)) return;
        var now = Environment.TickCount64;
        if (_quickControlsRefreshInFlight || now - _quickHomeLastRefreshAt < 400) return;
        _quickHomeLastRefreshAt = now;
        RefreshQuickControlsUi();
    }

    /// <summary>Refreshes brightness + volume from the OS asynchronously. Never blocks the UI thread and never runs at startup before Home is shown.</summary>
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
        ApplyQuickKeepAwakeState(KeepAwakeService.IsEnabled);
        _ = ReadQuickControlsAsync(generation);
    }

    private async Task ReadQuickControlsAsync(int generation)
    {
        var service = _quickControls;
        if (service is null) return;
        try
        {
            var brightness = await Task.Run(() => service.ReadBrightness(false, "home"));
            if (IsDisposed || generation != _quickControlsRefreshGeneration) return;
            ApplyQuickBrightnessResult(brightness);
            var volume = await Task.Run(() =>
            {
                return service.TryReadVolume(out var state, "home") ? state : null;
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
        }
        else SetQuickBrightnessUnavailable();
    }

    private void SetQuickBrightnessUnavailable()
    {
        _quickBrightnessAvailable = false;
        _quickBrightnessValue.Text = QuickBrightnessUnavailableText;
        _quickBrightnessSlider.Enabled = false;
        _quickAllDisplaysToggle.Enabled = false;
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
        var result = await Task.Run(() => service.SetBrightness(request.Percent, request.AllMonitors, "home"));
        if (IsDisposed || token.IsCancellationRequested) return;
        if (result.Success && result.Value is int value)
        {
            _quickBrightnessAvailable = true;
            _quickBrightnessSyncing = true;
            try { _quickBrightnessSlider.Value = value; } finally { _quickBrightnessSyncing = false; }
            _quickBrightnessValue.Text = "Brightness: " + value.ToString(CultureInfo.InvariantCulture) + "%";
            _quickBrightnessSlider.Enabled = true;
            _quickAllDisplaysToggle.Enabled = true;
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
        var ok = await Task.Run(() => service.SetVolume(percent, "home"));
        if (IsDisposed || token.IsCancellationRequested) return;
        if (!ok)
        {
            SetQuickVolumeUnavailable();
            return;
        }
        var state = await Task.Run(() => service.TryReadVolume(out var current, "home") ? current : (VolumeState?)null);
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
        var ok = await Task.Run(() => service.SetMute(want, "home"));
        if (IsDisposed || generation != _quickVolumeGeneration) return;
        if (!ok)
        {
            _quickMuteToggle.Checked = !want; // roll back: the OS refused the change
            AppLog.Warn("QUICK_MUTE_ROLLBACK: wanted=" + want);
            return;
        }
        var state = await Task.Run(() => service.TryReadVolume(out var current, "home") ? current : (VolumeState?)null);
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

    // ----- tray brightness row (active display; opens pending -> value/unavailable) -----

    private void BeginTrayBrightnessRead()
    {
        if (_trayFlyout is null || _trayFlyout.IsDisposed || _quickControls is null || IsDisposed) return;
        var generation = ++_trayBrightnessGeneration;
        _trayBrightnessPercent = null;
        _trayBrightnessAvailable = false;
        _trayBrightnessBusy = false;
        _trayFlyout.SetBrightnessPending();
        _ = ReadTrayBrightnessAsync(generation);
    }

    private async Task ReadTrayBrightnessAsync(int generation)
    {
        var service = _quickControls;
        if (service is null) return;
        BrightnessResult result;
        try { result = await Task.Run(() => service.ReadBrightness(false, "tray")); }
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

    private void OnTrayBrightnessStepRequested(int delta)
    {
        if (_trayBrightnessBusy || !_trayBrightnessAvailable || _trayBrightnessPercent is not int current || _quickControls is null || IsDisposed) return;
        var target = Math.Clamp(current + delta, 0, 100);
        var generation = ++_trayBrightnessGeneration;
        _trayBrightnessBusy = true;
        _trayFlyout?.SetBrightnessBusy(true);
        _ = ApplyTrayBrightnessAsync(target, generation);
    }

    private async Task ApplyTrayBrightnessAsync(int target, int generation)
    {
        var service = _quickControls;
        if (service is null) return;
        BrightnessResult result;
        try { result = await Task.Run(() => service.SetBrightness(target, false, "tray")); }
        catch (Exception ex)
        {
            AppLog.Warn("QUICK_CONTROLS_ERROR: tray brightness set; " + ex.GetType().Name);
            result = new BrightnessResult(false, BrightnessOperation.Set, Array.Empty<int>(), 0, "set", ex.Message);
        }
        if (IsDisposed || generation != _trayBrightnessGeneration || _trayFlyout is null || _trayFlyout.IsDisposed) return;
        _trayBrightnessBusy = false;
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
}
