using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal sealed partial class MainForm
{
    private readonly NavButton _navHandsFree = new() { Text = "Hands-free", Glyph = "\uE720" };
    private readonly ToggleSwitch _handsFreeToggle = new();
    private readonly ToggleSwitch _volumeBubbleToggle = new();
    private readonly ModernButton _handsFreeStartButton = new() { Text = "Start assistant", Kind = ButtonKind.Primary, Size = new Size(150, 38), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _handsFreeStopButton = new() { Text = "Stop assistant", Kind = ButtonKind.Secondary, Size = new Size(150, 38), Enabled = false, Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _savePhrasesButton = new() { Text = "Save phrases", Kind = ButtonKind.Primary, Size = new Size(136, 38), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _resetPhrasesButton = new() { Text = "Reset defaults", Kind = ButtonKind.Link, Size = new Size(118, 38), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _privacyInfoButton = new() { Text = "How hands-free handles audio", Kind = ButtonKind.Link, Size = new Size(210, 28), Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _startupSettingsButton = new() { Text = "Startup settings", Kind = ButtonKind.Link, Size = new Size(112, 28), Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly List<ModernButton> _graceButtons = new();
    private readonly List<ModernButton> _overlayPositionButtons = new();
    private readonly Label _micChip = new() { AutoSize = true, Text = "Microphone off", Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point), UseMnemonic = false, Tag = "muted" };

    private ModernTextBox _wakePhraseBox = null!;
    private ModernTextBox _stopPhraseBox = null!;
    private Label _modeHint = null!;
    private Label _micStateLabel = null!;
    private Label _micDetailLabel = null!;
    private Label _captionLabel = null!;
    private Label _phraseStatus = null!;
    private Label _signInSummary = null!;
    private Label _homeHint = null!;
    private Label _howBody = null!;
    private Label _howNote = null!;

    private bool _handsFreeUiSyncing;
    private string? _homeLayoutSignature;
    private string? _handsFreePageLayoutSignature;
    private string _lastStatusMessage = "Assistant stopped.";
    private HandsFreeBubble? _bubble;
    private VolumeBubble? _volumeBubble;
    private double _currentInputLevel;
    private string _lastHandsFreeCaption = string.Empty;
    private bool _pttLevelsLive;

    private void WireHeaderMicChip(Panel header)
    {
        _micChip.BackColor = Color.Transparent;
        header.Controls.Add(_micChip);
        void Position() => _micChip.Location = new Point(Math.Max(0, header.ClientSize.Width - _micChip.Width), 8);
        Position();
        header.Resize += (_, _) => Position();
        _micChip.SizeChanged += (_, _) => Position();
    }

    private void BuildHandsFreePage()
    {
        var page = CreatePage("Hands-free");

        // ----- mode and live status card -----
        var modeCard = new CardPanel { Height = 390, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        var modeLayout = NewCardLayout(modeCard);
        AddCardTitle(modeLayout, "Hands-free mode", "Listen for a wake phrase while the assistant runs, then run a command. When off, use Ctrl + Left Alt push-to-talk.");

        _handsFreeToggle.AccessibleName = "Enable hands-free mode";
        _handsFreeToggle.CheckedChanged += OnHandsFreeToggleChanged;
        AddAutoRow(modeLayout, MakeSettingRow("Hands-free mode (wake phrase required)", "The microphone stays open between commands while the assistant is running.", _handsFreeToggle));

        _modeHint = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, "muted");
        _modeHint.Margin = new Padding(0, 0, 0, 8);
        AddAutoRow(modeLayout, _modeHint);

        var micRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0, 0, 0, 0), Padding = new Padding(0) };
        _micStateLabel = MakeLabel("Microphone off", 9.75F, FontStyle.Bold);
        _micStateLabel.Margin = new Padding(0, 3, 12, 0);
        _privacyInfoButton.Click += (_, _) => ShowHandsFreeInfo();
        micRow.Controls.Add(_micStateLabel);
        micRow.Controls.Add(_privacyInfoButton);
        AddAutoRow(modeLayout, micRow);

        _micDetailLabel = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, "muted");
        _micDetailLabel.AutoSize = false;
        _micDetailLabel.Dock = DockStyle.Fill;
        _micDetailLabel.Height = 34;
        _micDetailLabel.Margin = new Padding(0, 0, 0, 4);
        AddAutoRow(modeLayout, _micDetailLabel);

        var captionTitle = MakeLabel("Live caption", 9F, FontStyle.Bold);
        captionTitle.Margin = new Padding(0, 4, 0, 2);
        AddAutoRow(modeLayout, captionTitle);
        _captionLabel = MakeLabel(string.Empty, 10F, FontStyle.Regular);
        _captionLabel.AutoSize = false;
        _captionLabel.Dock = DockStyle.Fill;
        _captionLabel.Height = 38;
        _captionLabel.AutoEllipsis = true;
        _captionLabel.AccessibleName = "Live caption";
        _captionLabel.Margin = new Padding(0, 0, 0, 8);
        AddAutoRow(modeLayout, _captionLabel);

        _handsFreeStartButton.Click += async (_, _) => await StartAssistantAsync();
        _handsFreeStopButton.Click += async (_, _) => await StopAssistantAsync();
        AddAutoRow(modeLayout, MakeButtonRow(_handsFreeStartButton, _handsFreeStopButton));

        _signInSummary = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, "muted");
        _signInSummary.MaximumSize = new Size(520, 0);
        _startupSettingsButton.Click += (_, _) => ShowPage("Settings");
        var signInRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Margin = new Padding(0, 8, 0, 0), Padding = new Padding(0) };
        signInRow.Controls.Add(_signInSummary);
        signInRow.Controls.Add(_startupSettingsButton);
        AddAutoRow(modeLayout, signInRow);
        page.Controls.Add(modeCard);

        // ----- floating bubble card -----
        var bubbleCard = new CardPanel { Height = 352, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        var bubbleLayout = NewCardLayout(bubbleCard);
        AddCardTitle(bubbleLayout, "Floating bubble", "What appears on screen while voice detection is active.");
        _volumeBubbleToggle.AccessibleName = "Show compact volume bubble while listening";
        _volumeBubbleToggle.CheckedChanged += OnVolumeBubbleToggleChanged;
        AddAutoRow(bubbleLayout, MakeSettingRow("Compact volume bubble (less intrusive)", "Show only a small volume indicator while listening, instead of the larger text bubble. Also appears while recording push-to-talk.", _volumeBubbleToggle));

        var positionLabel = MakeLabel("Listening bar position", 9.25F, FontStyle.Bold);
        positionLabel.Margin = new Padding(0, 6, 0, 2);
        AddAutoRow(bubbleLayout, positionLabel);
        var positionHelp = MakeLabel("Where the compact volume wave bar appears on the primary display. When compact mode is off, the larger hands-free bubble uses the same position.", 8.75F, FontStyle.Regular, "muted");
        positionHelp.AutoSize = false;
        positionHelp.Dock = DockStyle.Fill;
        positionHelp.Height = 34;
        positionHelp.Margin = new Padding(0, 0, 0, 4);
        AddAutoRow(bubbleLayout, positionHelp);
        var positionGrid = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, RowCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 2), Padding = new Padding(0) };
        for (var column = 0; column < 3; column++) positionGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333f));
        for (var row = 0; row < 2; row++) positionGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        for (var index = 0; index < OverlayPosition.All.Length; index++)
        {
            var position = OverlayPosition.All[index];
            var label = OverlayPosition.DisplayName(position);
            var button = new ModernButton
            {
                Text = label,
                Kind = ButtonKind.Secondary,
                Size = new Size(150, 34),
                Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point),
                Tag = position,
                AccessibleName = label + " position",
                Margin = new Padding(0, 0, 8, 6),
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
            };
            button.Click += (_, _) => OnOverlayPositionClicked(position);
            _overlayPositionButtons.Add(button);
            positionGrid.Controls.Add(button, index % 3, index / 3);
        }
        AddAutoRow(bubbleLayout, positionGrid);
        var positionNote = MakeLabel("While hands-free listens, Hex's own recording HUD is hidden and restored when you stop. Push-to-talk keeps Hex's HUD. Use headphones if the wave bar and Hex's HUD overlap.", 8.25F, FontStyle.Regular, "muted");
        positionNote.AutoSize = false;
        positionNote.Dock = DockStyle.Fill;
        positionNote.Height = 28;
        positionNote.Margin = new Padding(0, 0, 0, 0);
        AddAutoRow(bubbleLayout, positionNote);
        page.Controls.Add(bubbleCard);

        BuildMicrophoneCard(page);

        // ----- phrases card -----
        var phraseCard = new CardPanel { Height = 318, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        var phraseLayout = NewCardLayout(phraseCard);
        AddCardTitle(phraseLayout, "Wake and stop phrases", "Saved changes apply the next time the assistant starts. Say the wake phrase at the very beginning of an utterance.");

        var wakeLabel = MakeLabel("Wake phrase", 9.25F, FontStyle.Bold);
        wakeLabel.Margin = new Padding(0, 2, 0, 2);
        AddAutoRow(phraseLayout, wakeLabel);
        _wakePhraseBox = CreatePhraseBox("Wake phrase", 360);
        AddAutoRow(phraseLayout, _wakePhraseBox);
        var wakeHelp = MakeLabel("Default: hey computer. The wake phrase must come first in the utterance.", 8.5F, FontStyle.Regular, "muted");
        wakeHelp.Margin = new Padding(0, 2, 0, 8);
        AddAutoRow(phraseLayout, wakeHelp);

        var stopLabel = MakeLabel("Stop phrase (leave blank to disable)", 9.25F, FontStyle.Bold);
        stopLabel.Margin = new Padding(0, 2, 0, 2);
        AddAutoRow(phraseLayout, stopLabel);
        _stopPhraseBox = CreatePhraseBox("Stop phrase", 360);
        AddAutoRow(phraseLayout, _stopPhraseBox);
        var stopHelp = MakeLabel("Default: stop listening. Ends the current command immediately; the microphone stays open for the next wake phrase.", 8.5F, FontStyle.Regular, "muted");
        stopHelp.Margin = new Padding(0, 2, 0, 6);
        AddAutoRow(phraseLayout, stopHelp);

        _phraseStatus = MakeLabel("Saved changes apply next time.", 8.5F, FontStyle.Regular, "muted");
        _phraseStatus.Margin = new Padding(0, 0, 0, 4);
        AddAutoRow(phraseLayout, _phraseStatus);

        _savePhrasesButton.Click += OnSavePhrasesClicked;
        _resetPhrasesButton.Click += OnResetPhrasesClicked;
        AddAutoRow(phraseLayout, MakeButtonRow(_savePhrasesButton, _resetPhrasesButton));
        page.Controls.Add(phraseCard);

        // ----- silence grace card -----
        var graceCard = new CardPanel { Height = 184, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        var graceLayout = NewCardLayout(graceCard);
        AddCardTitle(graceLayout, "Silence grace", "How long Hex waits after you stop speaking before it ends the command.");
        var graceRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0, 2, 0, 6), Padding = new Padding(0) };
        for (var seconds = HandsFreeSettings.MinSilenceGraceSeconds; seconds <= HandsFreeSettings.MaxSilenceGraceSeconds; seconds++)
        {
            var value = seconds;
            var button = new ModernButton { Text = value + " s", Kind = ButtonKind.Secondary, Size = new Size(44, 34), Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point), Tag = value, Margin = new Padding(0, 0, 6, 0) };
            button.AccessibleName = value + " seconds";
            button.Click += (_, _) => OnGraceClicked(value);
            _graceButtons.Add(button);
            graceRow.Controls.Add(button);
        }
        AddAutoRow(graceLayout, graceRow);
        var graceHelp = MakeLabel("3-10 seconds. Shorter is snappier; longer gives you room to pause. Applies next time hands-free starts.", 8.5F, FontStyle.Regular, "muted");
        graceHelp.Margin = new Padding(0, 0, 0, 4);
        AddAutoRow(graceLayout, graceHelp);
        page.Controls.Add(graceCard);

        var footer = MakeLabel("Microphone stays open while hands-free is on. Hex processes audio locally on this PC. Commands run only after your wake phrase. Stop the assistant to close the microphone. A floating bubble shows status and the live caption, or the compact volume bubble when that option is on.", 8.75F, FontStyle.Regular, "muted");
        footer.AutoSize = false;
        footer.Dock = DockStyle.Fill;
        footer.Height = 54;
        footer.Margin = new Padding(0, 0, 0, 8);
        page.Controls.Add(footer);

        _wakePhraseBox.Text = _settings.WakePhrase;
        _stopPhraseBox.Text = _settings.StopPhrase;
    }

    private ModernTextBox CreatePhraseBox(string accessibleName, int width)
    {
        var box = new ModernTextBox
        {
            Width = width,
            Height = 42,
            MaxLength = 80,
            Font = new Font("Segoe UI", 10F, FontStyle.Regular, GraphicsUnit.Point),
            AccessibleName = accessibleName,
            Margin = new Padding(0, 2, 0, 2),
            Tag = "phrase",
        };
        box.ApplyTheme(_palette, _palette.CardBackground);
        return box;
    }

    private void OnHandsFreeToggleChanged(object? sender, EventArgs e)
    {
        if (_handsFreeUiSyncing) return;
        var want = _handsFreeToggle.Checked;
        if (want)
        {
            if (!HandsFreeSettings.IsConsentCurrent(_settings))
            {
                if (ShowHandsFreeDialog(informational: false) != DialogResult.OK)
                {
                    _handsFreeUiSyncing = true;
                    _handsFreeToggle.Checked = false;
                    _handsFreeUiSyncing = false;
                    RefreshHandsFreeUi();
                    return;
                }
                HandsFreeSettings.AcceptConsent(_settings);
                AppLog.Info("HANDSFREE_CONSENT_ACCEPTED: version=" + HandsFreeSettings.ConsentVersion);
            }
            _settings.ActivationMode = HandsFreeSettings.OpenMic;
        }
        else
        {
            _settings.ActivationMode = HandsFreeSettings.PushToTalk;
        }
        SaveSettings();
        RefreshHandsFreeUi();
    }

    private void OnVolumeBubbleToggleChanged(object? sender, EventArgs e)
    {
        if (_handsFreeUiSyncing) return;
        _settings.CompactVolumeBubble = _volumeBubbleToggle.Checked;
        SaveSettings();
        RefreshHandsFreeUi();
    }

    private void OnOverlayPositionClicked(string position)
    {
        if (_handsFreeUiSyncing || _maintenanceBusy || _shutdownStarted) return;
        _settings.FloatingBubblePosition = OverlayPosition.Normalize(position);
        SaveSettings();
        ApplyBubblePositions();
        AppLog.Info("FLOATING_BUBBLE_POSITION: " + _settings.FloatingBubblePosition);
        RefreshHandsFreeUi();
    }

    private void ApplyBubblePositions()
    {
        try { _volumeBubble?.SetPosition(_settings.FloatingBubblePosition); } catch (ObjectDisposedException) { _volumeBubble = null; }
        try { _bubble?.SetPosition(_settings.FloatingBubblePosition); } catch (ObjectDisposedException) { _bubble = null; }
    }

    private void OnSavePhrasesClicked(object? sender, EventArgs e)
    {
        var wakeText = _wakePhraseBox.Text;
        if (VoiceCommandText.Normalize(wakeText).Length == 0)
        {
            SetPhraseStatus("Use at least one letter or number in the wake phrase.", "danger");
            _wakePhraseBox.Focus();
            return;
        }
        var stopText = _stopPhraseBox.Text;
        if (!string.IsNullOrWhiteSpace(stopText) && VoiceCommandText.Normalize(stopText).Length == 0)
        {
            SetPhraseStatus("Use at least one letter or number in the stop phrase, or leave it blank to disable it.", "danger");
            _stopPhraseBox.Focus();
            return;
        }
        var wake = HandsFreeSettings.NormalizeWakePhrase(wakeText);
        var stop = HandsFreeSettings.NormalizeStopPhrase(stopText);
        if (stop.Length > 0 && string.Equals(stop, wake, StringComparison.OrdinalIgnoreCase))
        {
            SetPhraseStatus("The wake phrase and stop phrase must be different.", "danger");
            _stopPhraseBox.Focus();
            return;
        }
        _settings.WakePhrase = wake;
        _settings.StopPhrase = stop;
        SaveSettings();
        _wakePhraseBox.Text = wake;
        _stopPhraseBox.Text = stop;
        SetPhraseStatus("Saved. Applies next time.", "success");
        RefreshHandsFreeUi();
    }

    private void OnResetPhrasesClicked(object? sender, EventArgs e)
    {
        _settings.WakePhrase = HandsFreeSettings.DefaultWakePhrase;
        _settings.StopPhrase = HandsFreeSettings.DefaultStopPhrase;
        SaveSettings();
        _wakePhraseBox.Text = _settings.WakePhrase;
        _stopPhraseBox.Text = _settings.StopPhrase;
        SetPhraseStatus("Defaults restored. Applies next time.", "success");
        RefreshHandsFreeUi();
    }

    private void OnGraceClicked(int seconds)
    {
        if (_handsFreeUiSyncing) return;
        _settings.SilenceGraceSeconds = HandsFreeSettings.NormalizeSilenceGrace(seconds);
        SaveSettings();
        SetPhraseStatus("Saved. Applies next time.", "success");
        RefreshHandsFreeUi();
    }

    private void SetPhraseStatus(string text, string tag)
    {
        _phraseStatus.Text = text;
        _phraseStatus.Tag = tag;
        _phraseStatus.ForeColor = tag switch
        {
            "success" => _palette.Success,
            "danger" => _palette.Danger,
            "warning" => _palette.Warning,
            "accent" => _palette.Accent,
            _ => _palette.TextSecondary,
        };
    }

    private DialogResult ShowHandsFreeDialog(bool informational)
    {
        using var dialog = new HandsFreeConsentDialog(_palette, _settings.WakePhrase, _settings.StopPhrase, informational);
        // A tray Start can prompt while the window is hidden; keep the dialog on screen in that case.
        if (!Visible || WindowState == FormWindowState.Minimized) dialog.StartPosition = FormStartPosition.CenterScreen;
        return dialog.ShowDialog(this);
    }

    private void ShowHandsFreeInfo()
    {
        var modeSelected = HandsFreeSettings.IsOpenMic(_settings);
        var state = _currentState;
        var active = state is AssistantState.Starting or AssistantState.Listening or AssistantState.Recording or AssistantState.Transcribing or AssistantState.Processing or AssistantState.Stopping;
        var canTurnOn = !active && !_maintenanceBusy && !_shutdownStarted;
        using var dialog = new HandsFreeConsentDialog(_palette, _settings.WakePhrase, _settings.StopPhrase, informational: true, handsFreeOn: modeSelected, canTurnOn: canTurnOn);
        if (!Visible || WindowState == FormWindowState.Minimized) dialog.StartPosition = FormStartPosition.CenterScreen;
        if (dialog.ShowDialog(this) != DialogResult.OK || modeSelected || !canTurnOn) return;

        // "Turn on hands-free" in the audio explanation leads through the same consent dialog as the mode switch.
        if (!HandsFreeSettings.IsConsentCurrent(_settings))
        {
            if (ShowHandsFreeDialog(informational: false) != DialogResult.OK) return;
            HandsFreeSettings.AcceptConsent(_settings);
            AppLog.Info("HANDSFREE_CONSENT_ACCEPTED: version=" + HandsFreeSettings.ConsentVersion);
        }
        _settings.ActivationMode = HandsFreeSettings.OpenMic;
        SaveSettings();
        AppLog.Info("HANDSFREE_ENABLED_FROM_INFO");
        RefreshHandsFreeUi();
    }

    private bool EnsureHandsFreeConsentForStart()
    {
        if (!HandsFreeSettings.IsOpenMic(_settings)) return true;
        if (HandsFreeSettings.IsConsentCurrent(_settings)) return true;
        if (ShowHandsFreeDialog(informational: false) != DialogResult.OK) return false;
        HandsFreeSettings.AcceptConsent(_settings);
        SaveSettings();
        AppLog.Info("HANDSFREE_CONSENT_ACCEPTED: version=" + HandsFreeSettings.ConsentVersion);
        RefreshHandsFreeUi();
        return true;
    }

    private void RefreshHandsFreeUi()
    {
        if (_handsFreeUiSyncing || IsDisposed || _wakePhraseBox is null) return;
        var refreshTiming = UiTiming.Enabled ? System.Diagnostics.Stopwatch.StartNew() : null;
        _handsFreeUiSyncing = true;
        try
        {
            var state = _currentState;
            var active = state is AssistantState.Starting or AssistantState.Listening or AssistantState.Recording or AssistantState.Transcribing or AssistantState.Processing or AssistantState.Stopping;
            var modeSelected = HandsFreeSettings.IsOpenMic(_settings);
            var consented = HandsFreeSettings.IsConsentCurrent(_settings);
            var openMic = modeSelected && consented;
            var canEdit = !active && !_maintenanceBusy && !_shutdownStarted;

            _handsFreeToggle.Checked = modeSelected;
            _handsFreeToggle.Enabled = canEdit;
            _volumeBubbleToggle.Checked = _settings.CompactVolumeBubble;
            _volumeBubbleToggle.Enabled = !_maintenanceBusy && !_shutdownStarted;
            var canEditMic = !active && !_maintenanceBusy && !_shutdownStarted && !_micLoading && !_micApplying && !_micTestRecording && !_micTestPlaying;
            _micSourceCombo.Enabled = canEditMic;
            _micRefreshButton.Enabled = canEditMic;
            _micTestButton.Enabled = !active && !_maintenanceBusy && !_shutdownStarted && !_micLoading && !_micApplying && !_micTestPlaying;
            _handsFreeStartButton.Enabled = state is AssistantState.Stopped or AssistantState.Error && !_maintenanceBusy && !_shutdownStarted;
            _handsFreeStopButton.Enabled = active && state != AssistantState.Stopping && !_shutdownStarted;
            _wakePhraseBox.Enabled = canEdit;
            _stopPhraseBox.Enabled = canEdit;
            _savePhrasesButton.Enabled = canEdit;
            _resetPhrasesButton.Enabled = canEdit;
            foreach (var button in _graceButtons)
            {
                button.Enabled = canEdit;
                var selected = button.Tag is int value && value == HandsFreeSettings.NormalizeSilenceGrace(_settings.SilenceGraceSeconds);
                var kind = selected ? ButtonKind.Primary : ButtonKind.Secondary;
                if (button.Kind != kind)
                {
                    button.Kind = kind;
                    button.ApplyTheme(_palette, _palette.CardBackground);
                }
            }
            foreach (var button in _overlayPositionButtons)
            {
                button.Enabled = !_maintenanceBusy && !_shutdownStarted;
                var selected = button.Tag is string value && value == OverlayPosition.Normalize(_settings.FloatingBubblePosition);
                var kind = selected ? ButtonKind.Primary : ButtonKind.Secondary;
                if (button.Kind != kind)
                {
                    button.Kind = kind;
                    button.ApplyTheme(_palette, _palette.CardBackground);
                }
            }

            _modeHint.Text = active
                ? "Stop the assistant to change hands-free settings."
                : modeSelected && !consented
                    ? "Consent needs review. Start the assistant to review and confirm, or turn hands-free off to use push-to-talk."
                    : modeSelected
                        ? "On. Changes apply the next time the assistant starts."
                        : "Off. Push-to-talk works while the assistant is running.";

            var pttRecording = !modeSelected && state == AssistantState.Recording;
            // The microphone is open while waiting for the wake phrase and during a capture. Hex ends the
            // capture before transcription/command processing, so the indicator is off during those steps.
            var micOn = (openMic && state is AssistantState.Listening or AssistantState.Recording) || pttRecording;
            var wake = _settings.WakePhrase;
            var stop = _settings.StopPhrase;
            var grace = HandsFreeSettings.NormalizeSilenceGrace(_settings.SilenceGraceSeconds);
            string micState;
            string micDetail;
            string caption;

            if (openMic)
            {
                switch (state)
                {
                    case AssistantState.Listening:
                        micState = "Microphone on - waiting for wake phrase";
                        micDetail = "Say \"" + wake + "\" to start a command. The microphone stays open while hands-free is on.";
                        caption = "Captions appear after the wake phrase.";
                        break;
                    case AssistantState.Recording:
                        micState = "Microphone on - listening";
                        micDetail = "Speak now. Pause for " + grace + " seconds" + (stop.Length > 0 ? " or say \"" + stop + "\"" : string.Empty) + " to finish.";
                        caption = string.IsNullOrWhiteSpace(_lastStatusMessage) ? "Listening..." : _lastStatusMessage;
                        break;
                    case AssistantState.Transcribing:
                        micState = "Microphone off - transcribing";
                        micDetail = "Hex is turning your speech into a command.";
                        caption = "Transcribing...";
                        break;
                    case AssistantState.Processing:
                        micState = "Microphone off - running command";
                        micDetail = "Running your command.";
                        caption = string.IsNullOrWhiteSpace(_lastStatusMessage) ? "Running command..." : _lastStatusMessage;
                        break;
                    case AssistantState.Error:
                        micState = "Microphone off";
                        micDetail = string.IsNullOrWhiteSpace(_lastStatusMessage) ? "Hands-free stopped with an error. Check Hex, then start the assistant again." : _lastStatusMessage;
                        caption = "Hands-free stopped. Check Hex or switch to push-to-talk.";
                        break;
                    case AssistantState.Starting:
                        micState = "Microphone off";
                        micDetail = "Starting hands-free...";
                        caption = "Captions appear after the wake phrase.";
                        break;
                    case AssistantState.Stopping:
                        micState = "Microphone off";
                        micDetail = "Stopping hands-free...";
                        caption = "Hands-free is stopping.";
                        break;
                    default:
                        micState = "Microphone off";
                        micDetail = "Hands-free is on, but the assistant is stopped. Start it to listen for \"" + wake + "\".";
                        caption = "Turn on hands-free and start the assistant to see live captions.";
                        break;
                }
            }
            else if (modeSelected)
            {
                // OpenMic is saved, but consent is missing or stale: stay off, explain why, and never imply PTT auto-start.
                micState = "Microphone off";
                micDetail = "Hands-free is selected, but its consent needs review. Start the assistant to review and confirm, or turn hands-free off to use push-to-talk.";
                caption = "Consent needs review before hands-free can listen.";
            }
            else if (state == AssistantState.Recording)
            {
                micState = "Microphone on - push-to-talk";
                micDetail = "Release Ctrl + Left Alt to send; Hex handles transcription.";
                caption = "Push-to-talk is active.";
            }
            else if (state == AssistantState.Error)
            {
                micState = "Microphone off";
                micDetail = string.IsNullOrWhiteSpace(_lastStatusMessage) ? "Push-to-talk stopped with an error." : _lastStatusMessage;
                caption = "Push-to-talk mode.";
            }
            else
            {
                micState = "Microphone off";
                micDetail = "Hands-free is off. Push-to-talk opens the microphone only while you hold Ctrl + Left Alt.";
                caption = "Turn on hands-free and start the assistant to see live captions.";
            }

            _micStateLabel.Text = micState;
            _micStateLabel.Tag = micOn ? "warning" : "muted";
            _micStateLabel.ForeColor = micOn ? _palette.Warning : _palette.TextSecondary;
            _micDetailLabel.Text = micDetail;
            _captionLabel.Text = caption;
            _captionLabel.Tag = openMic && state is AssistantState.Recording or AssistantState.Processing ? "accent" : "muted";
            _captionLabel.ForeColor = string.Equals(_captionLabel.Tag as string, "accent", StringComparison.Ordinal) ? _palette.Accent : _palette.TextSecondary;
            _signInSummary.Text = BuildSignInSummary(modeSelected, consented);

            _micChip.Text = micOn ? "Microphone on" : "Microphone off";
            _micChip.Tag = micOn ? "warning" : "muted";
            _micChip.ForeColor = micOn ? _palette.Warning : _palette.TextSecondary;
            _micChip.BackColor = Color.Transparent;
            if (_micChip.Parent is not null)
                _micChip.Location = new Point(Math.Max(0, _micChip.Parent.ClientSize.Width - _micChip.Width), 8);
            if (_tray is not null)
            {
                var tip = micOn ? "Hex Voice Assistant - microphone on" : AppInfo.Name;
                if (!string.Equals(_tray.Text, tip, StringComparison.Ordinal)) _tray.Text = tip;
            }

            UpdateHomeHandsFreeCopy(openMic, modeSelected, state, wake, stop, grace);
            UpdateHandsFreeBubble(openMic, state, wake, stop, grace);

            // State refreshes happen on every button click/status tick. Most of them only change text that
            // fits the same geometry; a forced page relayout on every refresh made the whole page flash as if
            // it were reloading. Track Home and Hands-free signatures separately so e.g. changing the silence
            // grace (which only rewrites Home's explanation) never touches the visible Hands-free page.
            // Only labels whose AutoSize can change card geometry belong here. Fixed-height status lines
            // (microphone status, caption, phrase status, etc.) never change the layout, so a grace save or
            // status tick must not force even a measuring pass on the visible page.
            var homeSignature = string.Join("\u001f", _detailLabel?.Text, _howBody?.Text, _howNote?.Text);
            var handsFreeSignature = string.Join("\u001f", _modeHint?.Text, _signInSummary?.Text);
            var homeChanged = !string.Equals(homeSignature, _homeLayoutSignature, StringComparison.Ordinal);
            var handsFreeChanged = !string.Equals(handsFreeSignature, _handsFreePageLayoutSignature, StringComparison.Ordinal);
            if (homeChanged) _homeLayoutSignature = homeSignature;
            if (handsFreeChanged) _handsFreePageLayoutSignature = handsFreeSignature;
            if (homeChanged || handsFreeChanged) RelayoutHandsFreePages(homeChanged, handsFreeChanged);
        }
        finally
        {
            _handsFreeUiSyncing = false;
            if (refreshTiming is not null)
                UiTiming.Log("refresh_handsfree ms=" + refreshTiming.Elapsed.TotalMilliseconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    /// <summary>
    /// Re-measures a Home/Hands-free page after a layout-relevant text change without touching unrelated pages.
    /// Hidden affected pages just lose their cached measurements so their next visit re-fits.
    /// </summary>
    private void RelayoutHandsFreePages(bool homeChanged, bool handsFreeChanged)
    {
        ModernScrollPage? visible = null;
        if (homeChanged && _pages.TryGetValue("Home", out var home))
        {
            _pageLayoutCache.Remove(home);
            if (home.Visible) visible = home;
        }
        if (handsFreeChanged && _pages.TryGetValue("Hands-free", out var handsFree))
        {
            _pageLayoutCache.Remove(handsFree);
            if (handsFree.Visible) visible = handsFree;
        }
        if (visible is null || _layoutInProgress || _pageSwitchInProgress) return;
        LayoutPageCore(visible, force: true);
    }

    private void UpdateHandsFreeBubble(bool openMic, AssistantState state, string wake, string stop, int grace)
    {
        var compact = _settings.CompactVolumeBubble;
        var pttRecording = !HandsFreeSettings.IsOpenMic(_settings) && state == AssistantState.Recording;
        if (!pttRecording) _pttLevelsLive = false;
        var compactListening = openMic && state == AssistantState.Listening;
        var compactCapturing = openMic && state == AssistantState.Recording;
        if (compact)
        {
            try { _bubble?.HideBubble(); } catch (ObjectDisposedException) { }
            if (!compactListening && !compactCapturing && !pttRecording)
            {
                if (!openMic) _lastHandsFreeCaption = string.Empty;
                try { _volumeBubble?.HideBubble(); } catch (ObjectDisposedException) { }
                return;
            }
            if (_shutdownStarted || IsDisposed || !IsHandleCreated) return;
            if (!openMic) _lastHandsFreeCaption = string.Empty;
            try
            {
                _volumeBubble ??= new VolumeBubble();
                _volumeBubble.SetPosition(_settings.FloatingBubblePosition);
                var compactAccent = compactListening ? HandsFreeBubble.ListeningAccent : HandsFreeBubble.CapturingAccent;
                _volumeBubble.ShowLevel(_currentInputLevel, compactAccent, synthetic: pttRecording && !_pttLevelsLive);
            }
            catch (ObjectDisposedException)
            {
                _volumeBubble = null;
            }
            return;
        }

        try { _volumeBubble?.HideBubble(); } catch (ObjectDisposedException) { }

        var visible = openMic && state is (AssistantState.Starting or AssistantState.Listening or AssistantState.Recording or AssistantState.Transcribing or AssistantState.Processing);
        if (!visible || _shutdownStarted || IsDisposed || !IsHandleCreated)
        {
            if (!visible) _lastHandsFreeCaption = string.Empty;
            try { _bubble?.HideBubble(); } catch (ObjectDisposedException) { }
            return;
        }

        string title;
        string detail;
        string? caption = null;
        var accent = HandsFreeBubble.ListeningAccent;
        switch (state)
        {
            case AssistantState.Starting:
                title = "Starting hands-free...";
                detail = "Checking Hex...";
                break;
            case AssistantState.Listening:
                _lastHandsFreeCaption = string.Empty;
                title = "Listening for \"" + wake + "\"";
                detail = "Say the wake phrase, then your command.";
                break;
            case AssistantState.Recording:
                title = "Listening...";
                detail = "Pause " + grace + "s" + (stop.Length > 0 ? " or say \"" + stop + "\"" : string.Empty) + " to finish.";
                accent = HandsFreeBubble.CapturingAccent;
                var heard = StripStatusPrefix(_lastStatusMessage, "Hearing: ");
                if (heard.Length > 0)
                {
                    _lastHandsFreeCaption = heard;
                    caption = "Hearing: " + ShortenBubble(heard);
                }
                break;
            case AssistantState.Transcribing:
                title = "Transcribing...";
                detail = "Hex is turning your speech into a command.";
                accent = HandsFreeBubble.CapturingAccent;
                if (_lastHandsFreeCaption.Length > 0) caption = "Hearing: " + ShortenBubble(_lastHandsFreeCaption);
                break;
            default:
                title = "Running command...";
                detail = "Matching your command to an approved action.";
                accent = HandsFreeBubble.CapturingAccent;
                var command = StripStatusPrefix(_lastStatusMessage, "Command: ");
                if (command.Length > 0)
                {
                    _lastHandsFreeCaption = command;
                    caption = "Command: " + ShortenBubble(command);
                }
                else if (_lastHandsFreeCaption.Length > 0)
                {
                    caption = "Hearing: " + ShortenBubble(_lastHandsFreeCaption);
                }
                break;
        }

        try
        {
            _bubble ??= new HandsFreeBubble();
            _bubble.SetPosition(_settings.FloatingBubblePosition);
            _bubble.ShowState(title, detail, caption, accent);
        }
        catch (ObjectDisposedException)
        {
            _bubble = null;
        }
    }

    private void UpdateVolumeBubbleLevel()
    {
        if (IsDisposed || !_settings.CompactVolumeBubble || _volumeBubble is null || !_volumeBubble.Visible) return;
        Color accent;
        bool synthetic;
        if (HandsFreeSettings.IsOpenMic(_settings))
        {
            accent = _currentState == AssistantState.Listening ? HandsFreeBubble.ListeningAccent : HandsFreeBubble.CapturingAccent;
            synthetic = false;
        }
        else
        {
            if (_currentState != AssistantState.Recording) return;
            accent = HandsFreeBubble.CapturingAccent;
            synthetic = !_pttLevelsLive;
        }
        try { _volumeBubble.SetLevel(_currentInputLevel, accent, synthetic); }
        catch (ObjectDisposedException) { _volumeBubble = null; }
    }

    private static string StripStatusPrefix(string message, string prefix) =>
        message.StartsWith(prefix, StringComparison.Ordinal) ? message[prefix.Length..].Trim() : string.Empty;

    private static string ShortenBubble(string value, int maxLength = 72)
    {
        var singleLine = value.Replace("\r", " ").Replace("\n", " ").Trim();
        if (singleLine.Length <= maxLength) return singleLine;
        return maxLength > 3 ? singleLine[..(maxLength - 3)] + "..." : singleLine[..maxLength];
    }

    private string BuildSignInSummary(bool modeSelected, bool consented)
    {
        if (_portable) return "Sign-in start is available in the installed app.";
        if (_settings.StartWithWindows && _settings.StartAssistantOnLaunch)
        {
            if (!modeSelected) return "At sign-in: Hex opens and the assistant starts with push-to-talk.";
            if (!consented) return "At sign-in: Hex opens; hands-free waits for consent review.";
            return "At sign-in: Hex opens and hands-free starts.";
        }
        if (_settings.StartWithWindows) return "At sign-in: Hex opens; the assistant does not start.";
        return "At sign-in: Hex does not start automatically.";
    }

    private void UpdateHomeHandsFreeCopy(bool openMic, bool modeSelected, AssistantState state, string wake, string stop, int grace)
    {
        if (_homeHint is null) return;
        if (!openMic)
        {
            if (modeSelected)
            {
                // Hands-free is selected but consent is missing/stale. Do not imply that push-to-talk will start.
                _homeHint.Text = "Consent needs review - open Hands-free.";
                _homeHint.Tag = "warning";
                _homeHint.ForeColor = _palette.Warning;
                _howBody.Text = "Say \"" + wake + "\"." + Environment.NewLine + "Speak your command." + Environment.NewLine + "Pause " + grace + " seconds" + (stop.Length > 0 ? " or say \"" + stop + "\"" : string.Empty) + ".";
                _howNote.Text = "Hands-free is selected, but its consent needs review. Start the assistant to review and confirm, or turn hands-free off for push-to-talk.";
                return;
            }

            _homeHint.Text = "Hold Ctrl + Left Alt to talk.";
            _homeHint.Tag = "accent";
            _homeHint.ForeColor = _palette.Accent;
            _howBody.Text = "Hold Ctrl + Left Alt together." + Environment.NewLine + "Speak your command." + Environment.NewLine + "Release either key to send it.";
            _howNote.Text = "Hex handles transcription. Only approved actions run.";
            return;
        }

        _homeHint.Tag = "warning";
        _homeHint.ForeColor = _palette.Warning;
        switch (state)
        {
            case AssistantState.Listening:
                _homeHint.Text = "Microphone on - say \"" + wake + "\" to start.";
                break;
            case AssistantState.Recording:
                _homeHint.Text = string.IsNullOrWhiteSpace(_lastStatusMessage) ? "Listening..." : _lastStatusMessage;
                break;
            case AssistantState.Transcribing:
                _homeHint.Text = "Transcribing...";
                break;
            case AssistantState.Processing:
                _homeHint.Text = string.IsNullOrWhiteSpace(_lastStatusMessage) ? "Running command..." : _lastStatusMessage;
                break;
            case AssistantState.Error:
                _homeHint.Text = "Check the Hands-free page for details.";
                break;
            case AssistantState.Stopping:
                _homeHint.Text = "Stopping hands-free...";
                break;
            default:
                _homeHint.Text = "Say \"" + wake + "\" after starting the assistant.";
                break;
        }
        _howBody.Text = "Say \"" + wake + "\"." + Environment.NewLine + "Speak your command." + Environment.NewLine + "Pause " + grace + " seconds" + (stop.Length > 0 ? " or say \"" + stop + "\"" : string.Empty) + ".";
        _howNote.Text = "Microphone stays open while hands-free is on. Pre-wake speech is discarded; commands run only after the wake phrase.";
    }
}
