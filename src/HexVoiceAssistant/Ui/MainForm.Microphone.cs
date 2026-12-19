using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal sealed partial class MainForm
{
    private sealed record MicrophoneOption(string? Value, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly ModernComboBox _micSourceCombo = new();
    private readonly ModernButton _micRefreshButton = new() { Text = "Refresh", Kind = ButtonKind.Secondary, Size = new Size(104, 42), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _micTestButton = new() { Text = "Hear yourself back (5s)", Kind = ButtonKind.Secondary, Size = new Size(190, 38), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private Label? _micSourceStatus;
    private Label? _micTestStatus;
    private bool _micUiSyncing;
    private bool _micLoaded;
    private bool _micLoading;
    private bool _micApplying;
    private bool _micTestRecording;
    private bool _micTestPlaying;
    private string? _currentHexMic;
    private List<string> _micDevices = new();
    private CancellationTokenSource? _micTestCts;

    private void BuildMicrophoneCard(ModernScrollPage page)
    {
        var card = new CardPanel { Height = 326, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        var layout = NewCardLayout(card);
        AddCardTitle(layout, "Microphone", "Choose the microphone Hex uses for both push-to-talk and hands-free, and hear yourself back to check it.");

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

        _micSourceStatus = MakeLabel("Loading microphones from Hex...", 8.75F, FontStyle.Regular, "muted");
        _micSourceStatus.AutoSize = false;
        _micSourceStatus.Dock = DockStyle.Fill;
        _micSourceStatus.Height = 34;
        _micSourceStatus.Margin = new Padding(0, 0, 0, 6);
        AddAutoRow(layout, _micSourceStatus);

        var testRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Margin = new Padding(0, 0, 0, 2), Padding = new Padding(0) };
        _micTestButton.Margin = new Padding(0, 0, 10, 0);
        _micTestButton.Click += async (_, _) => await ToggleMicrophoneTestAsync();
        testRow.Controls.Add(_micTestButton);
        AddAutoRow(layout, testRow);

        _micTestStatus = MakeLabel("Records up to 5 seconds from the selected source, then plays it back through your default speakers. Nothing is saved or sent. Use headphones to avoid feedback; stop the assistant first.", 8.5F, FontStyle.Regular, "muted");
        _micTestStatus.AutoSize = false;
        _micTestStatus.Dock = DockStyle.Fill;
        _micTestStatus.Height = 40;
        _micTestStatus.Margin = new Padding(0, 0, 0, 0);
        AddAutoRow(layout, _micTestStatus);

        page.Controls.Add(card);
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
        SetMicSourceStatus("Reading Hex's microphones...", "muted");
        if (_micRefreshButton is not null) _micRefreshButton.Enabled = false;
        RefreshHandsFreeUi();
        try
        {
            var info = await HexMicrophone.ReadAsync(_lifetimeCts.Token);
            if (IsDisposed) return;
            _currentHexMic = info.ConfiguredDevice;
            _micDevices = info.Devices.ToList();
            _micLoaded = true;
            PopulateMicrophoneCombo();
            SetMicSourceStatus("Hex is using " + HexMicrophone.DisplayName(_currentHexMic) + " for both push-to-talk and hands-free. Changes apply to the next capture; stop the assistant first.", "muted");
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!IsDisposed) SetMicSourceStatus("Could not read Hex's microphones: " + ShortenHistory(ex.Message, 180) + " Click Refresh to try again.", "danger");
        }
        finally
        {
            _micLoading = false;
            if (!IsDisposed) RefreshHandsFreeUi();
        }
    }

    private void PopulateMicrophoneCombo()
    {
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

    private async void OnMicrophoneSelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_micUiSyncing || _micLoading || _micApplying || _micTestRecording || _micTestPlaying || IsDisposed) return;
        if (_micSourceCombo.SelectedItem is not MicrophoneOption option) return;
        if (SameMicrophone(option.Value, _currentHexMic)) return;
        await ApplyMicrophoneAsync(option);
    }

    private async Task ApplyMicrophoneAsync(MicrophoneOption option)
    {
        if (_micApplying || _micLoading || _micTestRecording || _micTestPlaying || IsDisposed) return;
        _micApplying = true;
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
        if (_micTestPlaying || IsDisposed) return;
        if (_micTestRecording)
        {
            try { _micTestCts?.Cancel(); }
            catch (ObjectDisposedException) { }
            return;
        }
        if (_service.IsActive || _maintenanceBusy || _shutdownStarted || _micLoading || _micApplying) return;
        var option = _micSourceCombo.SelectedItem as MicrophoneOption ?? new MicrophoneOption(null, HexMicrophone.DefaultLabel);
        var stopCts = new CancellationTokenSource();
        _micTestCts = stopCts;
        _micTestRecording = true;
        _micTestButton.Text = "Stop and play back";
        SetMicTestStatus("Starting the microphone test...", "muted");
        RefreshHandsFreeUi();
        try
        {
            await MicrophoneTest.RunAsync(option.Value, 5, message => PostToUi(() => OnMicrophoneTestStatus(message)), stopCts.Token);
            if (!IsDisposed) SetMicTestStatus("Playback finished. If you heard yourself, this microphone works; if not, check the source, volume, or headphones.", "success");
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed) SetMicTestStatus("Microphone test stopped.", "muted");
        }
        catch (Exception ex)
        {
            if (!IsDisposed) SetMicTestStatus("Microphone test failed: " + ShortenHistory(ex.Message, 210), "danger");
        }
        finally
        {
            _micTestRecording = false;
            _micTestPlaying = false;
            try { _micTestCts?.Dispose(); } catch { }
            _micTestCts = null;
            if (!IsDisposed)
            {
                _micTestButton.Text = "Hear yourself back (5s)";
                RefreshHandsFreeUi();
            }
        }
    }

    private void OnMicrophoneTestStatus(string message)
    {
        if (IsDisposed || _micTestStatus is null) return;
        if (message.StartsWith("Playing back", StringComparison.OrdinalIgnoreCase))
        {
            _micTestRecording = false;
            _micTestPlaying = true;
            _micTestButton.Text = "Playing back...";
            SetMicTestStatus("Playing your recording through the default speakers...", "accent");
            RefreshHandsFreeUi();
            return;
        }
        if (message.StartsWith("Recording", StringComparison.OrdinalIgnoreCase))
        {
            _micTestRecording = true;
            _micTestPlaying = false;
            _micTestButton.Text = "Stop and play back";
            SetMicTestStatus(message + " Click Stop and play back when finished.", "accent");
            RefreshHandsFreeUi();
            return;
        }
        SetMicTestStatus(message, "muted");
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