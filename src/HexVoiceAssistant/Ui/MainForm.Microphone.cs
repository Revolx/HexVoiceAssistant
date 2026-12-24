using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal sealed partial class MainForm
{
    private sealed record MicrophoneOption(string? Value, string Label)
    {
        public override string ToString() => Label;
    }

    /// <summary>True for the bundled local speech engine (default); false only when the legacy Hex path is selected.</summary>
    private static bool LocalSpeechEngineMode => SpeechEnginePolicy.Resolve() != SpeechEngineMode.Hex;

    private readonly ModernComboBox _micSourceCombo = new();
    private CardPanel? _microphoneCard;
    private readonly ModernButton _micRefreshButton = new() { Text = "Refresh", Kind = ButtonKind.Secondary, Size = new Size(104, 42), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _micTestButton = new() { Text = "Hear yourself back (5s)", Kind = ButtonKind.Secondary, Size = new Size(190, 38), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _micPauseButton = new() { Text = "Pause", Kind = ButtonKind.Secondary, Size = new Size(92, 38), Enabled = false, Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _micStopButton = new() { Text = "Stop", Kind = ButtonKind.DangerSubtle, Size = new Size(84, 38), Enabled = false, Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly MicrophoneTestMonitor _micTestMonitor = new();
    private Label? _micSourceStatus;
    private Label? _micTestStatus;
    private bool _micUiSyncing;
    private bool _micLoaded;
    private bool _micLoading;
    private bool _micApplying;
    private bool _micTestRecording;
    private bool _micTestPlaying;
    private MicrophoneTestStage? _micTestStage;
    private MicrophoneTestSession? _micTestSession;
    private int _micTestGeneration;
    private string? _currentHexMic;
    private string? _currentSpeechMic;
    private SpeechMicrophone[] _speechMicCatalog = Array.Empty<SpeechMicrophone>();
    private List<string> _micDevices = new();
    private CancellationTokenSource? _micTestCts;

    // ---- 0.46 Speech engine choice (Settings -> LISTENING) --------------------------------------------------
    private const string SpeechEngineLocalLabel = "Bundled local (default)";
    private const string SpeechEngineHexLabel = "Hex (installed)";
    private readonly ModernComboBox _speechEngineCombo = new() { Name = "SpeechEngineCombo", AccessibleName = "Speech engine" };
    private Label? _speechEngineStatus;
    private bool _speechEngineUiBuilt;
    private bool _speechEngineUiSyncing;

    /// <summary>
    /// 0.46 Settings -> LISTENING: choose the bundled local speech stack (default) or the installed Hex app's
    /// local dictation / local API. Saved immediately to AppSettings.SpeechEngine ("local"/"hex"); SpeechEnginePolicy
    /// reads the saved preference once per app run, so the choice applies after restarting Hex Voice Assistant.
    /// Environment/test overrides (HEXVOICE_E2E_SPEECH_ENGINE, HEXVOICE_HEX_PATH) still win at startup.
    /// </summary>
    private CardPanel BuildSpeechEngineCard()
    {
        var card = new CardPanel { Height = 246, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16), AccessibleName = "Speech engine" };
        var layout = NewCardLayout(card);
        AddCardTitle(layout, "Speech engine", "Choose which engine turns your voice into text. The choice is saved for this Windows user and applies after you restart Hex Voice Assistant.");

        _speechEngineCombo.Items.Clear();
        _speechEngineCombo.Items.Add(SpeechEngineLocalLabel);
        _speechEngineCombo.Items.Add(SpeechEngineHexLabel);
        _speechEngineCombo.SelectedIndexChanged += OnSpeechEngineChanged;
        AddAutoRow(layout, MakeSoundComboRow(
            "Speech engine",
            "Bundled local (default) records and transcribes on this PC with the bundled Whisper models. Hex (installed) uses the installed Hex app's local dictation and local API for capture and transcription.",
            _speechEngineCombo));

        _speechEngineStatus = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, "muted");
        _speechEngineStatus.AutoSize = false;
        _speechEngineStatus.Dock = DockStyle.Fill;
        _speechEngineStatus.Height = 46;
        _speechEngineStatus.Margin = new Padding(0, 0, 0, 0);
        _speechEngineStatus.UseMnemonic = false;
        AddAutoRow(layout, _speechEngineStatus);

        _speechEngineUiBuilt = true;
        RefreshSpeechEngineSettingsUi();
        return card;
    }

    /// <summary>Syncs the Speech engine combo/status with the saved preference and whether Hex is installed.</summary>
    private void RefreshSpeechEngineSettingsUi()
    {
        if (!_speechEngineUiBuilt || IsDisposed || _speechEngineCombo is null || _speechEngineStatus is null) return;
        var previous = _speechEngineUiSyncing;
        _speechEngineUiSyncing = true;
        try
        {
            var preference = SpeechEnginePolicy.NormalizePreference(_settings.SpeechEngine);
            var label = preference == SpeechEnginePolicy.HexValue ? SpeechEngineHexLabel : SpeechEngineLocalLabel;
            var index = _speechEngineCombo.IndexOfLabel(label);
            if (index >= 0 && _speechEngineCombo.SelectedIndex != index) _speechEngineCombo.SelectedIndex = index;
            var hexInstalled = SpeechEnginePolicy.HexInstalled();
            _speechEngineCombo.Enabled = !_shutdownStarted && !_maintenanceBusy;
            _speechEngineCombo.AccessibleDescription = "Choose the speech engine. Bundled local uses the bundled Whisper models on this PC; Hex (installed) uses the installed Hex app's local dictation and local API. Changes apply after restarting Hex Voice Assistant.";
            string status;
            string tag;
            if (preference == SpeechEnginePolicy.HexValue && !hexInstalled)
            {
                status = "Hex was not found on this PC, so the bundled local engine is used instead. Install Hex (hex.com in %APPDATA%\\hex\\bin or on PATH) and restart the app to use it.";
                tag = "warning";
            }
            else if (preference == SpeechEnginePolicy.HexValue)
            {
                status = "Hex was found on this PC. Hex will capture and transcribe through the installed app's local dictation and local API the next time Hex Voice Assistant starts.";
                tag = "muted";
            }
            else
            {
                status = "Bundled local is selected: capture and transcription run on this PC with the bundled Whisper models, with no Hex needed.";
                tag = "muted";
            }
            if (!string.Equals(preference, SpeechEnginePolicy.StartupPreference, StringComparison.Ordinal))
                status += " Restart Hex Voice Assistant to apply the new engine.";
            if (SpeechEnginePolicy.HasEnvironmentOverride())
                status += " (A test environment override is selecting the engine for this run.)";
            _speechEngineStatus.Text = status;
            _speechEngineStatus.Tag = tag;
            _speechEngineStatus.ForeColor = tag == "warning" ? _palette.Warning : _palette.TextSecondary;
        }
        finally
        {
            _speechEngineUiSyncing = previous;
        }
    }

    private void OnSpeechEngineChanged(object? sender, EventArgs e)
    {
        if (_speechEngineUiSyncing || !_speechEngineUiBuilt || _speechEngineCombo is null) return;
        var label = _speechEngineCombo.SelectedItem as string;
        var preference = string.Equals(label, SpeechEngineHexLabel, StringComparison.Ordinal)
            ? SpeechEnginePolicy.HexValue
            : SpeechEnginePolicy.LocalValue;
        if (string.Equals(preference, SpeechEnginePolicy.NormalizePreference(_settings.SpeechEngine), StringComparison.Ordinal))
        {
            RefreshSpeechEngineSettingsUi();
            return;
        }
        _settings.SpeechEngine = preference;
        SaveSettings();
        RefreshSpeechEngineSettingsUi();
        AppLog.Info("SPEECH_ENGINE_SETTING: value=" + preference + "; hexInstalled=" + (SpeechEnginePolicy.HexInstalled() ? "true" : "false") + "; applies=restart");
    }

    private CardPanel BuildMicrophoneCard()
    {
        var card = new CardPanel { Height = 330, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        _microphoneCard = card;
        var layout = NewCardLayout(card);
        AddCompactCardTitle(layout, "Microphone", LocalSpeechEngineMode
            ? "Choose the microphone the built-in local speech engine uses for push-to-talk and hands-free, and hear yourself back to check it."
            : "Choose the microphone Hex uses for push-to-talk and hands-free, and hear yourself back to check it.");

        var sourceLabel = MakeLabel("Microphone source", 9.25F, FontStyle.Bold);
        sourceLabel.Margin = new Padding(0, 2, 0, 3);
        AddAutoRow(layout, sourceLabel);

        var sourceRow = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 4), Padding = new Padding(0) };
        sourceRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        sourceRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        sourceRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _micSourceCombo.AccessibleName = "Microphone source";
        _micSourceCombo.Dock = DockStyle.Fill;
        _micSourceCombo.MinimumSize = new Size(160, 42);
        _micSourceCombo.Margin = new Padding(0, 0, 10, 0);
        _micSourceCombo.SelectedIndexChanged += OnMicrophoneSelectedIndexChanged;
        _micRefreshButton.Click += async (_, _) => await LoadMicrophoneAsync(force: true);
        sourceRow.Controls.Add(_micSourceCombo, 0, 0);
        sourceRow.Controls.Add(_micRefreshButton, 1, 0);
        AddAutoRow(layout, sourceRow);

        _micSourceStatus = MakeLabel(LocalSpeechEngineMode ? "Loading microphones..." : "Loading microphones from Hex...", 8.75F, FontStyle.Regular, "muted");
        _micSourceStatus.AutoSize = false;
        _micSourceStatus.Dock = DockStyle.Fill;
        _micSourceStatus.Height = 52;
        _micSourceStatus.Margin = new Padding(0, 0, 0, 6);
        AddAutoRow(layout, _micSourceStatus);

        _micTestMonitor.Dock = DockStyle.Fill;
        AddAutoRow(layout, _micTestMonitor);

        var testRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Margin = new Padding(0, 0, 0, 2), Padding = new Padding(0) };
        _micTestButton.Margin = new Padding(0, 0, 8, 0);
        _micTestButton.Click += async (_, _) => await ToggleMicrophoneTestAsync();
        _micPauseButton.Margin = new Padding(0, 0, 8, 0);
        _micPauseButton.AccessibleDescription = "Pause or resume the microphone test";
        _micPauseButton.Click += OnMicPauseClicked;
        _micStopButton.Margin = new Padding(0, 0, 8, 0);
        _micStopButton.AccessibleDescription = "Stop the microphone test";
        _micStopButton.Click += OnMicStopClicked;
        testRow.Controls.Add(_micTestButton);
        testRow.Controls.Add(_micPauseButton);
        testRow.Controls.Add(_micStopButton);
        AddAutoRow(layout, testRow);

        _micTestStatus = MakeLabel("Records up to 5 seconds from the selected source and plays it back. Pause holds; Stop ends. Nothing is saved or sent. Use headphones; stop the assistant first.", 8.5F, FontStyle.Regular, "muted");
        _micTestStatus.AutoSize = false;
        _micTestStatus.Dock = DockStyle.Fill;
        _micTestStatus.Height = 34;
        _micTestStatus.Margin = new Padding(0, 0, 0, 0);
        AddAutoRow(layout, _micTestStatus);

        return card;
    }

    private async Task EnsureMicrophoneLoadedAsync()
    {
        if (_micLoaded || _micLoading || IsDisposed) return;
        await LoadMicrophoneAsync(force: false);
    }

    private async Task LoadMicrophoneAsync(bool force)
    {
        if (_micLoading || _micApplying || _micTestRecording || _micTestPlaying || IsDisposed) return;
        if (_micLoaded && !force) return;
        _micLoading = true;
        SetMicSourceStatus(LocalSpeechEngineMode ? "Reading microphones..." : "Reading Hex's microphones...", "muted");
        if (_micRefreshButton is not null) _micRefreshButton.Enabled = false;
        RefreshHandsFreeUi();
        try
        {
            if (LocalSpeechEngineMode)
            {
                // Own WASAPI catalog (or the test-only fake device list): no Hex CLI or Hex setting is read.
                var devices = SpeechMicrophones.List();
                if (IsDisposed) return;
                _speechMicCatalog = devices.ToArray();
                _currentSpeechMic = SpeechMicrophones.LoadSelectedDeviceId();
                _micLoaded = true;
                PopulateMicrophoneCombo();
                SetMicSourceStatus("The built-in local speech engine uses " + SpeechMicrophones.DisplayName(_currentSpeechMic, devices) + " for push-to-talk and hands-free. You can change it while the assistant runs; changes apply to the next push-to-talk capture or hands-free session.", "muted");
            }
            else
            {
                var info = await HexMicrophone.ReadAsync(_lifetimeCts.Token);
                if (IsDisposed) return;
                _currentHexMic = info.ConfiguredDevice;
                _micDevices = info.Devices.ToList();
                _micLoaded = true;
                PopulateMicrophoneCombo();
                SetMicSourceStatus("Hex is using " + HexMicrophone.DisplayName(_currentHexMic) + " for both push-to-talk and hands-free. Changes apply to the next capture; stop the assistant first.", "muted");
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!IsDisposed) SetMicSourceStatus((LocalSpeechEngineMode ? "Could not read microphones: " : "Could not read Hex's microphones: ") + ShortenHistory(ex.Message, 180) + " Click Refresh to try again.", "danger");
        }
        finally
        {
            _micLoading = false;
            if (!IsDisposed) RefreshHandsFreeUi();
        }
    }

    private void PopulateMicrophoneCombo()
    {
        if (LocalSpeechEngineMode)
        {
            PopulateLocalMicrophoneCombo();
            return;
        }
        _micUiSyncing = true;
        try
        {
            var options = new List<MicrophoneOption> { new(null, HexMicrophone.DefaultLabel) };
            foreach (var device in _micDevices) options.Add(new MicrophoneOption(device, device));
            if (_currentHexMic is not null && !_micDevices.Any(device => string.Equals(device, _currentHexMic, StringComparison.OrdinalIgnoreCase)))
                options.Add(new MicrophoneOption(_currentHexMic, _currentHexMic + " (not currently detected)"));
            var selected = 0;
            for (var i = 0; i < options.Count; i++)
            {
                if (SameMicrophone(options[i].Value, _currentHexMic)) { selected = i; break; }
            }
            // Only rebuild when the device list actually changed; selecting a microphone then re-reading Hex
            // should not clear/re-add rows (which makes the field and dropdown flicker).
            var unchanged = _micSourceCombo.Items.Count == options.Count;
            if (unchanged)
            {
                for (var i = 0; i < options.Count; i++)
                {
                    if (_micSourceCombo.Items[i] is not MicrophoneOption existing || !string.Equals(existing.Label, options[i].Label, StringComparison.Ordinal))
                    {
                        unchanged = false;
                        break;
                    }
                }
            }
            if (!unchanged)
            {
                _micSourceCombo.BeginUpdate();
                try
                {
                    _micSourceCombo.Items.Clear();
                    _micSourceCombo.Items.AddRange(options.Cast<object>().ToArray());
                }
                finally
                {
                    _micSourceCombo.EndUpdate();
                }
            }
            if (_micSourceCombo.SelectedIndex != selected) _micSourceCombo.SelectedIndex = selected;
            _micSourceCombo.Invalidate();
        }
        finally
        {
            _micUiSyncing = false;
        }
    }

    /// <summary>Fills the source picker from the local WASAPI catalog (System default + endpoint ids, by friendly name).</summary>
    private void PopulateLocalMicrophoneCombo()
    {
        _micUiSyncing = true;
        try
        {
            var options = new List<MicrophoneOption> { new(null, SpeechMicrophones.DefaultLabel) };
            foreach (var device in _speechMicCatalog) options.Add(new MicrophoneOption(device.Id, device.Name));
            if (!string.IsNullOrEmpty(_currentSpeechMic) && !_speechMicCatalog.Any(device => string.Equals(device.Id, _currentSpeechMic, StringComparison.OrdinalIgnoreCase)))
                options.Add(new MicrophoneOption(_currentSpeechMic, SpeechMicrophones.UnavailableLabel + " (not currently detected)"));
            var selected = 0;
            for (var i = 0; i < options.Count; i++)
            {
                if (SameMicrophone(options[i].Value, _currentSpeechMic)) { selected = i; break; }
            }
            var unchanged = _micSourceCombo.Items.Count == options.Count;
            if (unchanged)
            {
                for (var i = 0; i < options.Count; i++)
                {
                    if (_micSourceCombo.Items[i] is not MicrophoneOption existing || !string.Equals(existing.Label, options[i].Label, StringComparison.Ordinal))
                    {
                        unchanged = false;
                        break;
                    }
                }
            }
            if (!unchanged)
            {
                _micSourceCombo.BeginUpdate();
                try
                {
                    _micSourceCombo.Items.Clear();
                    _micSourceCombo.Items.AddRange(options.Cast<object>().ToArray());
                }
                finally
                {
                    _micSourceCombo.EndUpdate();
                }
            }
            if (_micSourceCombo.SelectedIndex != selected) _micSourceCombo.SelectedIndex = selected;
            _micSourceCombo.Invalidate();
        }
        finally
        {
            _micUiSyncing = false;
        }
    }

    private async void OnMicrophoneSelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_micUiSyncing || _micLoading || _micApplying || _micTestRecording || _micTestPlaying || IsDisposed) return;
        if (_micSourceCombo.SelectedItem is not MicrophoneOption option) return;
        if (SameMicrophone(option.Value, LocalSpeechEngineMode ? _currentSpeechMic : _currentHexMic)) return;
        await ApplyMicrophoneAsync(option);
    }

    private async Task ApplyMicrophoneAsync(MicrophoneOption option)
    {
        if (_micApplying || _micLoading || _micTestRecording || _micTestPlaying || IsDisposed) return;
        _micApplying = true;
        if (LocalSpeechEngineMode)
        {
            var previousLocal = _currentSpeechMic;
            SetMicSourceStatus("Applying " + option.Label + "...", "muted");
            RefreshHandsFreeUi();
            try
            {
                // Persist the stable WASAPI endpoint id (null = system default) in app-settings.json. The local
                // speech engine reads this same setting for push-to-talk and hands-free; no Hex CLI/setting is touched.
                _settings.SpeechMicrophoneDevice = SpeechMicrophones.NormalizeDeviceId(option.Value);
                SaveSettings();
                if (IsDisposed) return;
                _currentSpeechMic = _settings.SpeechMicrophoneDevice;
                AppLog.Info("MICROPHONE_SET: " + (option.Value ?? "system-default"));
                var devices = SpeechMicrophones.List();
                if (!IsDisposed)
                {
                    _speechMicCatalog = devices.ToArray();
                    _currentSpeechMic = _settings.SpeechMicrophoneDevice;
                    PopulateMicrophoneCombo();
                    var appliedText = "Microphone set to " + SpeechMicrophones.DisplayName(_currentSpeechMic, devices) + " for the built-in local speech engine. It applies to the next push-to-talk capture and the next hands-free session.";
                    if (_service.IsActive) appliedText += " If a capture is already open, restart the assistant or use push-to-talk.";
                    SetMicSourceStatus(appliedText, "success");
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    _currentSpeechMic = previousLocal;
                    PopulateMicrophoneCombo();
                    SetMicSourceStatus("Could not change the microphone: " + ShortenHistory(ex.Message, 200) + " Click Refresh to try again.", "danger");
                }
            }
            finally
            {
                _micApplying = false;
                if (!IsDisposed) RefreshHandsFreeUi();
            }
            return;
        }

        var previous = _currentHexMic;
        SetMicSourceStatus("Applying " + option.Label + " in Hex...", "muted");
        RefreshHandsFreeUi();
        try
        {
            await HexMicrophone.SetAsync(option.Value, _lifetimeCts.Token);
            if (IsDisposed) return;
            _currentHexMic = option.Value;
            AppLog.Info("MICROPHONE_SET: " + (option.Value ?? "system-default"));
            try
            {
                var info = await HexMicrophone.ReadAsync(_lifetimeCts.Token);
                if (!IsDisposed)
                {
                    _currentHexMic = info.ConfiguredDevice;
                    _micDevices = info.Devices.ToList();
                    PopulateMicrophoneCombo();
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The change succeeded; keep the selection we just applied if re-reading fails.
                PopulateMicrophoneCombo();
            }
            if (!IsDisposed) SetMicSourceStatus("Microphone set to " + HexMicrophone.DisplayName(_currentHexMic) + " in Hex. It applies to push-to-talk and hands-free; if a capture still uses the old source, stop and start the assistant.", "success");
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _currentHexMic = previous;
                PopulateMicrophoneCombo();
                SetMicSourceStatus("Could not change the microphone: " + ShortenHistory(ex.Message, 200) + " Check that Hex is running, then try again.", "danger");
            }
        }
        finally
        {
            _micApplying = false;
            if (!IsDisposed) RefreshHandsFreeUi();
        }
    }

    private async Task ToggleMicrophoneTestAsync()
    {
        if (IsDisposed) return;
        if (_micTestRecording)
        {
            // Legacy "Stop and play back": finish recording early and play what was captured.
            _micTestSession?.FinishRecording();
            return;
        }
        if (_micTestPlaying || _service.IsActive || _maintenanceBusy || _shutdownStarted || _micLoading || _micApplying) return;
        var option = _micSourceCombo.SelectedItem as MicrophoneOption ?? new MicrophoneOption(null, LocalSpeechEngineMode ? SpeechMicrophones.DefaultLabel : HexMicrophone.DefaultLabel);
        var stopCts = new CancellationTokenSource();
        _micTestCts = stopCts;
        var generation = ++_micTestGeneration;
        _micTestRecording = true;
        _micTestPlaying = false;
        _micTestStage = MicrophoneTestStage.Starting;
        _micTestButton.Text = "Stop and play back";
        _micPauseButton.Text = "Pause";
        _micPauseButton.Enabled = true;
        _micStopButton.Enabled = true;
        _micTestMonitor.SetState(MicrophoneMonitorState.Idle);
        SetMicTestStatus("Starting the microphone test...", "muted");
        RefreshHandsFreeUi();
        // The hear-yourself test uses Windows Multimedia device names; the local source picker stores WASAPI endpoint ids.
        var testDevice = LocalSpeechEngineMode ? SpeechMicrophones.Find(option.Value, _speechMicCatalog)?.Name : option.Value;
        var session = new MicrophoneTestSession(testDevice, 5,
            progress => PostToUi(() => { if (_micTestGeneration == generation) OnMicrophoneTestProgress(progress); }));
        _micTestSession = session;
        try
        {
            var outcome = await session.RunAsync(stopCts.Token);
            if (!IsDisposed && _micTestGeneration == generation)
            {
                if (outcome == MicrophoneTestOutcome.Finished)
                {
                    SetMicTestStatus("Playback finished. If you heard yourself, this microphone works; if not, check the source, volume, or headphones.", "success");
                    _micTestMonitor.SetState(MicrophoneMonitorState.Finished);
                }
                else
                {
                    SetMicTestStatus("Microphone test stopped.", "muted");
                    _micTestMonitor.SetState(MicrophoneMonitorState.Stopped);
                }
            }
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed)
            {
                SetMicTestStatus("Microphone test stopped.", "muted");
                _micTestMonitor.SetState(MicrophoneMonitorState.Stopped);
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                SetMicTestStatus("Microphone test failed: " + ShortenHistory(ex.Message, 210), "danger");
                _micTestMonitor.SetState(MicrophoneMonitorState.Idle);
            }
        }
        finally
        {
            // Invalidate queued progress from this run before resetting the controls.
            _micTestGeneration++;
            _micTestRecording = false;
            _micTestPlaying = false;
            _micTestStage = null;
            _micTestSession = null;
            try { _micTestCts?.Dispose(); } catch { }
            _micTestCts = null;
            if (!IsDisposed)
            {
                _micTestButton.Text = "Hear yourself back (5s)";
                _micPauseButton.Text = "Pause";
                _micPauseButton.Enabled = false;
                _micStopButton.Enabled = false;
                RefreshHandsFreeUi();
            }
        }
    }

    private void OnMicPauseClicked(object? sender, EventArgs e)
    {
        var session = _micTestSession;
        if (session is null || IsDisposed) return;
        if (_micTestStage is MicrophoneTestStage.RecordingPaused or MicrophoneTestStage.PlaybackPaused)
            session.Resume();
        else if (_micTestStage is MicrophoneTestStage.Recording or MicrophoneTestStage.Playing)
            session.Pause();
    }

    private void OnMicStopClicked(object? sender, EventArgs e)
    {
        if (IsDisposed) return;
        _micTestSession?.Stop();
    }

    /// <summary>Applies one progress snapshot on the UI thread: monitor first, then stage-driven controls and copy.</summary>
    private void OnMicrophoneTestProgress(MicrophoneTestProgress progress)
    {
        if (IsDisposed) return;
        _micTestMonitor.SetProgress(progress.Stage, progress.InputLevel, progress.PlaybackLevel, progress.ElapsedSeconds, progress.DurationSeconds);
        if (_micTestStage == progress.Stage) return;
        _micTestStage = progress.Stage;
        switch (progress.Stage)
        {
            case MicrophoneTestStage.Starting:
                SetMicTestStatus("Starting the microphone test...", "muted");
                break;
            case MicrophoneTestStage.Recording:
                _micTestRecording = true;
                _micTestPlaying = false;
                _micTestButton.Text = "Stop and play back";
                _micPauseButton.Text = "Pause";
                SetMicTestStatus("Recording... speak now (up to 5 s). Use Pause to hold the recording, Stop and play back to finish early, or Stop to end the test.", "accent");
                break;
            case MicrophoneTestStage.RecordingPaused:
                _micTestRecording = true;
                _micTestPlaying = false;
                _micPauseButton.Text = "Resume";
                SetMicTestStatus("Recording paused. Click Resume to continue, Stop and play back to hear what you have, or Stop to end the test.", "warning");
                break;
            case MicrophoneTestStage.Playing:
                _micTestRecording = false;
                _micTestPlaying = true;
                _micPauseButton.Text = "Pause";
                SetMicTestStatus("Playing your recording through the default speakers... Use Pause to hold playback or Stop to end the test.", "accent");
                break;
            case MicrophoneTestStage.PlaybackPaused:
                _micTestRecording = false;
                _micTestPlaying = true;
                _micPauseButton.Text = "Resume";
                SetMicTestStatus("Playback paused. Click Resume to continue or Stop to end the test.", "warning");
                break;
            case MicrophoneTestStage.Finished:
                _micTestRecording = false;
                _micTestPlaying = false;
                SetMicTestStatus("Playback finished. If you heard yourself, this microphone works; if not, check the source, volume, or headphones.", "success");
                break;
            case MicrophoneTestStage.Stopped:
                _micTestRecording = false;
                _micTestPlaying = false;
                SetMicTestStatus("Microphone test stopped.", "muted");
                break;
        }
        SyncMicTestButtons();
        RefreshHandsFreeUi();
    }

    private void SyncMicTestButtons()
    {
        var active = _micTestStage is MicrophoneTestStage.Recording or MicrophoneTestStage.RecordingPaused or MicrophoneTestStage.Playing or MicrophoneTestStage.PlaybackPaused;
        _micPauseButton.Enabled = active;
        _micStopButton.Enabled = active;
    }

    private void SetMicSourceStatus(string text, string tag)
    {
        if (_micSourceStatus is null) return;
        _micSourceStatus.Text = text;
        _micSourceStatus.Tag = tag;
        _micSourceStatus.ForeColor = tag switch
        {
            "danger" => _palette.Danger,
            "success" => _palette.Success,
            "accent" => _palette.Accent,
            "warning" => _palette.Warning,
            _ => _palette.TextSecondary,
        };
    }

    private void SetMicTestStatus(string text, string tag)
    {
        if (_micTestStatus is null) return;
        _micTestStatus.Text = text;
        _micTestStatus.Tag = tag;
        _micTestStatus.ForeColor = tag switch
        {
            "danger" => _palette.Danger,
            "success" => _palette.Success,
            "accent" => _palette.Accent,
            "warning" => _palette.Warning,
            _ => _palette.TextSecondary,
        };
    }

    private static bool SameMicrophone(string? left, string? right)
    {
        var a = HexMicrophone.IsDefault(left) ? null : left!.Trim();
        var b = HexMicrophone.IsDefault(right) ? null : right!.Trim();
        return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
