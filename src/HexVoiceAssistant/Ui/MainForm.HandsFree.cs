using System.Drawing;
using System.Drawing.Drawing2D;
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
    private readonly ModernButton _openSettingsFromHandsFreeButton = new() { Text = "Open Settings", Kind = ButtonKind.Link, Size = new Size(112, 28), Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernSlider _silenceGraceSlider = new()
    {
        Minimum = HandsFreeSettings.MinSilenceGraceMilliseconds,
        Maximum = HandsFreeSettings.MaxSilenceGraceMilliseconds,
        SmallChange = HandsFreeSettings.SilenceGraceStepMilliseconds,
        LargeChange = 1000,
        Dock = DockStyle.Fill,
        Margin = new Padding(0, 0, 0, 2),
    };
    private readonly List<ModernButton> _overlayPositionButtons = new();
    private readonly HeaderMicChip _micChip = new();
    private ToolTip? _micChipTip;
    private CardGridPanel? _handsFreeCardGrid;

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
    private Label _wakeTipLabel = null!;
    // 0.48 wake precision: persisted wake-matching mode (Strict default / Balanced / Broad) and the speaker
    // playback echo guard toggle (default on).
    private ModernComboBox _wakeSensitivityCombo = null!;
    private Label _wakeSensitivityHint = null!;
    private readonly ToggleSwitch _speakerGuardToggle = new();
    private bool _wakeSensitivityUiBuilt;

    // Transient, privacy-safe wake feedback (outcome + time only). Set from the runner's diagnostic event and
    // cleared by its expiry timer or by the next wake/recording/stop. Shown ONLY in the Hands-free page's status
    // line: Home status stays the normal listening/recording status (never hijacked by wake diagnostics).
    private string? _wakeDiagnosticText;
    private bool _wakeDiagnosticPositive;
    private DateTimeOffset _wakeDiagnosticExpiresAtUtc;
    private System.Windows.Forms.Timer? _wakeDiagnosticTimer;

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
        header.Controls.Add(_micChip);
        void Position() => _micChip.Location = new Point(Math.Max(0, header.ClientSize.Width - _micChip.Width), 7);
        Position();
        header.Resize += (_, _) => Position();
        _micChip.SizeChanged += (_, _) => Position();
        _micChip.Click += (_, _) => OpenMicrophoneSettingsFromHeader();
        _micChipTip = new ToolTip { AutoPopDelay = 9000, InitialDelay = 350, ReshowDelay = 120, ShowAlways = true };
        _micChipTip.SetToolTip(_micChip, "Open microphone settings");
    }

    /// <summary>
    /// Header shortcut: the microphone status chip jumps to Settings (where the Microphone card now lives), scrolls
    /// the Microphone card into view and focuses the microphone source picker. It never starts/stops the assistant
    /// or changes settings.
    /// </summary>
    private void OpenMicrophoneSettingsFromHeader()
    {
        if (IsDisposed || _shutdownStarted) return;
        ShowPage("Settings");
        RevealMicrophoneSettings();
    }

    private void RevealMicrophoneSettings()
    {
        if (IsDisposed || _microphoneCard is null || _micSourceCombo is null) return;
        if (!_pages.TryGetValue("Settings", out var page) || !page.Visible || page.IsDisposed) return;
        // Top is relative to the parent card grid, not the scrolling page: sum the offsets up to the page so the
        // "is the card already visible?" test and the scroll target both use viewport coordinates.
        var cardTop = 0;
        for (Control? control = _microphoneCard; control is not null && !ReferenceEquals(control, page); control = control.Parent)
            cardTop += control.Top;
        var viewport = page.ClientSize.Height;
        var cardBottom = cardTop + _microphoneCard.Height;
        if (viewport > 0 && (cardTop < 0 || cardBottom > viewport))
        {
            var contentTop = Math.Max(0, cardTop + page.ScrollOffset - 10);
            page.AnimateScrollTo(contentTop);
        }
        if (!_micSourceCombo.IsHandleCreated) _ = _micSourceCombo.Handle;
        if (!_micSourceCombo.Focus() && IsHandleCreated)
        {
            // A pending async refresh can briefly disable the picker while this reveal runs. Retry on the next
            // message-loop turn while the Settings page is still visible and the combo has become focusable.
            BeginInvoke(new Action(() =>
            {
                if (IsDisposed || _micSourceCombo.IsDisposed || _micSourceCombo.Focused) return;
                if (!_micSourceCombo.Visible || !_micSourceCombo.Enabled || !_micSourceCombo.CanFocus) return;
                if (!_pages.TryGetValue("Settings", out var page) || !page.Visible) return;
                _micSourceCombo.Focus();
            }));
        }
    }

    private void BuildHandsFreePage()
    {
        var page = CreatePage("Hands-free");
        var grid = new CardGridPanel { Width = 760 };
        _handsFreeCardGrid = grid;

        // ----- mode and live status: the compact top section (top-left on wide screens, first in the single column) -----
        var modeCard = new CardPanel { Height = 300, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        var modeLayout = NewCardLayout(modeCard);
        AddCompactCardTitle(modeLayout, "Hands-free mode", "Listen for a wake phrase while the assistant runs. When off, use " + PushToTalkDisplay + " push-to-talk.");

        _handsFreeToggle.AccessibleName = "Hands-free mode (wake phrase required)";
        _handsFreeToggle.CheckedChanged += OnHandsFreeToggleChanged;
        AddAutoRow(modeLayout, MakeCompactToggleRow("Hands-free mode (wake phrase required)", "Keeps the microphone open between commands while the assistant runs.", _handsFreeToggle));

        _modeHint = MakeLabel(string.Empty, 8.5F, FontStyle.Regular, "muted");
        _modeHint.AutoSize = false;
        _modeHint.Dock = DockStyle.Fill;
        _modeHint.Height = 32;
        _modeHint.AutoEllipsis = true;
        _modeHint.Margin = new Padding(0, 0, 0, 2);
        AddAutoRow(modeLayout, _modeHint);

        _micStateLabel = MakeLabel("Microphone off", 9.25F, FontStyle.Bold);
        _micStateLabel.Margin = new Padding(0, 2, 0, 0);
        AddAutoRow(modeLayout, _micStateLabel);

        _micDetailLabel = MakeLabel(string.Empty, 8.5F, FontStyle.Regular, "muted");
        _micDetailLabel.AutoSize = false;
        _micDetailLabel.Dock = DockStyle.Fill;
        _micDetailLabel.Height = 32;
        _micDetailLabel.Margin = new Padding(0, 0, 0, 2);
        AddAutoRow(modeLayout, _micDetailLabel);

        var captionRow = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 6), Padding = new Padding(0) };
        captionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        captionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        captionRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var captionTitle = MakeLabel("Live caption", 8.75F, FontStyle.Bold);
        captionTitle.Margin = new Padding(0, 3, 12, 0);
        captionRow.Controls.Add(captionTitle, 0, 0);
        _captionLabel = MakeLabel(string.Empty, 9.25F, FontStyle.Regular);
        _captionLabel.AutoSize = false;
        _captionLabel.Dock = DockStyle.Fill;
        _captionLabel.Height = 22;
        _captionLabel.AutoEllipsis = true;
        _captionLabel.AccessibleName = "Live caption";
        _captionLabel.Margin = new Padding(0);
        captionRow.Controls.Add(_captionLabel, 1, 0);
        AddAutoRow(modeLayout, captionRow);

        _handsFreeStartButton.Click += async (_, _) => await StartAssistantAsync();
        _handsFreeStopButton.Click += async (_, _) => await StopAssistantAsync();
        AddAutoRow(modeLayout, MakeButtonRow(_handsFreeStartButton, _handsFreeStopButton));

        _signInSummary = MakeLabel(string.Empty, 8.5F, FontStyle.Regular, "muted");
        _signInSummary.MaximumSize = new Size(520, 0);
        _startupSettingsButton.Click += (_, _) => ShowPage("Settings");
        var signInRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Margin = new Padding(0, 4, 0, 0), Padding = new Padding(0) };
        signInRow.Controls.Add(_signInSummary);
        signInRow.Controls.Add(_startupSettingsButton);
        AddAutoRow(modeLayout, signInRow);
        grid.AddCard(modeCard);

        // ----- wake and stop phrases: directly after the mode card so they stay in the top area -----
        // 0.48: the "Wake matching" row sits AFTER the Save phrases buttons so the wake/stop fields and Save keep
        // their previous position (above the fold at 1080x760); the card grows downward to host it.
        var phraseCard = new CardPanel { Height = 338, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        var phraseLayout = NewCardLayout(phraseCard);
        AddCompactCardTitle(phraseLayout, "Wake and stop phrases", "Saved changes apply the next time the assistant starts.");

        var phraseGrid = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 2), Padding = new Padding(0) };
        phraseGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        phraseGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        phraseGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var wakeField = BuildPhraseField("Wake phrase", "Wake phrase", "Default: hey computer. Say it first in the utterance.", new Padding(0, 0, 8, 0));
        _wakePhraseBox = wakeField.Box;
        var stopField = BuildPhraseField("Stop phrase (leave blank to disable)", "Stop phrase", "Default: stop listening. Ends the command and keeps listening for the next wake phrase.", new Padding(8, 0, 0, 0));
        _stopPhraseBox = stopField.Box;
        phraseGrid.Controls.Add(wakeField.Panel, 0, 0);
        phraseGrid.Controls.Add(stopField.Panel, 1, 0);
        AddAutoRow(phraseLayout, phraseGrid);

        // Advisory tip for a short one-word wake phrase (e.g. "test"); shown only when risky, never blocks saving.
        _wakeTipLabel = MakeLabel(string.Empty, 8.5F, FontStyle.Regular, "warning");
        _wakeTipLabel.AutoSize = false;
        _wakeTipLabel.Dock = DockStyle.Fill;
        _wakeTipLabel.Height = 34;
        _wakeTipLabel.Margin = new Padding(0, 2, 0, 2);
        _wakeTipLabel.Visible = false;
        AddAutoRow(phraseLayout, _wakeTipLabel);

        _phraseStatus = MakeLabel("Saved changes apply next time.", 8.5F, FontStyle.Regular, "muted");
        _phraseStatus.Margin = new Padding(0, 2, 0, 2);
        AddAutoRow(phraseLayout, _phraseStatus);

        _savePhrasesButton.Click += OnSavePhrasesClicked;
        _resetPhrasesButton.Click += OnResetPhrasesClicked;
        AddAutoRow(phraseLayout, MakeButtonRow(_savePhrasesButton, _resetPhrasesButton));

        // 0.48 wake sensitivity: Strict (default, exact phrase only), Balanced (close spellings) or Broad
        // (look-alike words). Saved immediately; applies the next time the assistant starts.
        _wakeSensitivityCombo = new ModernComboBox { Name = "WakeSensitivityCombo", AccessibleName = "Wake matching" };
        _wakeSensitivityCombo.Items.AddRange(new object[]
        {
            HandsFreeSettings.WakeSensitivityOptionLabel(HandsFreeSettings.WakeSensitivityStrict),
            HandsFreeSettings.WakeSensitivityOptionLabel(HandsFreeSettings.WakeSensitivityBalanced),
            HandsFreeSettings.WakeSensitivityOptionLabel(HandsFreeSettings.WakeSensitivityBroad),
        });
        _wakeSensitivityCombo.SelectedIndexChanged += OnWakeSensitivityChanged;
        _wakeSensitivityUiBuilt = true;
        AddAutoRow(phraseLayout, MakeWakeSensitivityRow());
        grid.AddCard(phraseCard);

        // ----- privacy links card (last in the logical order) -----
        var privacyCard = new CardPanel { Height = 204, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        var privacyLayout = NewCardLayout(privacyCard);
        AddCompactCardTitle(privacyLayout, "Privacy & audio", "Audio is processed locally on this PC. Pre-wake speech is discarded, transcripts are not saved, and the microphone stays open only while hands-free is on and the assistant is running.", 34);
        // 0.48 speaker playback echo guard (default on): pause wake detection while this PC is playing audio.
        _speakerGuardToggle.AccessibleName = "Ignore speaker playback while listening";
        _speakerGuardToggle.CheckedChanged += OnIgnoreSpeakerAudioChanged;
        AddAutoRow(privacyLayout, MakeSpeakerGuardRow());
        _privacyInfoButton.Click += (_, _) => ShowHandsFreeInfo();
        AddAutoRow(privacyLayout, MakeButtonRow(_privacyInfoButton));
        grid.AddCard(privacyCard);

        // ----- pointer to Settings: microphone, silence grace and the floating-bubble options moved there in 0.32 -----
        var settingsPointer = new CardPanel { Height = 112, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        var settingsPointerLayout = NewCardLayout(settingsPointer);
        AddCompactCardTitle(settingsPointerLayout, "Microphone, silence grace & bubble", "Microphone, silence grace and bubble options are in Settings.", 20);
        _openSettingsFromHandsFreeButton.Click += (_, _) => ShowPage("Settings");
        AddAutoRow(settingsPointerLayout, MakeButtonRow(_openSettingsFromHandsFreeButton));
        grid.AddCard(settingsPointer);

        // The single column keeps the logical reading order (mode, phrases, privacy, Settings pointer). On wide
        // screens the two-column grid pairs them: mode | phrases, privacy | pointer.
        grid.SetWideOrder(modeCard, phraseCard, privacyCard, settingsPointer);

        page.Controls.Add(grid);

        _wakePhraseBox.Text = _settings.WakePhrase;
        _stopPhraseBox.Text = _settings.StopPhrase;
    }

    /// <summary>Silence grace card, moved from the Hands-free page to Settings in 0.32. The slider keeps its handlers/state.</summary>
    private CardPanel BuildSilenceGraceCard()
    {
        var graceCard = new CardPanel { Height = 156, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        var graceLayout = NewCardLayout(graceCard);
        AddCompactCardTitle(graceLayout, "Silence grace", LegacyHexEngineMode
            ? "How long Hex waits after you stop speaking before it ends the command. Raise it if Hex cuts you off."
            : "How long the local speech engine waits after you stop speaking before it ends the command. Raise it if it cuts you off.");
        _silenceGraceSlider.ValueChanged += OnSilenceGraceChanged;
        AddAutoRow(graceLayout, _silenceGraceSlider);
        return graceCard;
    }

    /// <summary>Floating bubble card (compact toggle + listening-bar positions + note), moved from Hands-free to Settings in 0.32.</summary>
    private CardPanel BuildFloatingBubbleCard()
    {
        var bubbleCard = new CardPanel { Height = 270, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        var bubbleLayout = NewCardLayout(bubbleCard);
        AddCompactCardTitle(bubbleLayout, "Floating bubble", "What appears on screen when a command is triggered.");
        _volumeBubbleToggle.AccessibleName = "Compact volume bubble (less intrusive)";
        _volumeBubbleToggle.CheckedChanged += OnVolumeBubbleToggleChanged;
        AddAutoRow(bubbleLayout, MakeCompactToggleRow("Compact volume bubble (less intrusive)", "Show only a small animated wave while you speak instead of the speech bubble with live text. Also used for push-to-talk.", _volumeBubbleToggle));

        var positionLabel = MakeLabel("Listening bar position", 9.25F, FontStyle.Bold);
        positionLabel.Margin = new Padding(0, 4, 0, 2);
        AddAutoRow(bubbleLayout, positionLabel);
        var positionHelp = MakeLabel("Where the bubble appears. The compact wave uses the same position.", 8.5F, FontStyle.Regular, "muted");
        positionHelp.AutoSize = false;
        positionHelp.Dock = DockStyle.Fill;
        positionHelp.Height = 20;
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
        var positionNote = MakeLabel(LegacyHexEngineMode
            ? "Hex's own recording HUD is hidden while hands-free waits; it comes back when you use Hex's own shortcut, and push-to-talk keeps it."
            : "The listening bar is the only on-screen overlay while hands-free waits; the built-in local speech engine adds no popup of its own.", 8.25F, FontStyle.Regular, "muted");
        positionNote.AutoSize = false;
        positionNote.Dock = DockStyle.Fill;
        positionNote.Height = 20;
        positionNote.Margin = new Padding(0, 0, 0, 0);
        AddAutoRow(bubbleLayout, positionNote);
        return bubbleCard;
    }

    private static void AddCompactCardTitle(TableLayoutPanel layout, string title, string description, int descriptionHeight = 20)
    {
        var heading = MakeLabel(title, 11F, FontStyle.Bold);
        heading.Margin = new Padding(0, 0, 0, 1);
        AddAutoRow(layout, heading);

        var body = MakeLabel(description, 8.75F, FontStyle.Regular, "muted");
        body.AutoSize = false;
        body.Dock = DockStyle.Fill;
        body.Height = descriptionHeight;
        body.Margin = new Padding(0, 0, 0, 6);
        AddAutoRow(layout, body);
    }

    /// <summary>Compact toggle row: title, one wrapping help line and the switch on the right (no duplicate verbose copy).</summary>
    private static Panel MakeCompactToggleRow(string title, string description, ToggleSwitch toggle)
    {
        var panel = new Panel { Height = 54, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 2) };
        var titleLabel = MakeLabel(title, 9.5F, FontStyle.Bold);
        titleLabel.Location = new Point(0, 1);
        var descriptionLabel = MakeLabel(description, 8.5F, FontStyle.Regular, "muted");
        descriptionLabel.AutoSize = false;
        descriptionLabel.Location = new Point(0, 22);
        descriptionLabel.Height = 30;
        toggle.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        toggle.AccessibleName = title;
        toggle.Location = new Point(Math.Max(0, panel.Width - toggle.Width), 13);
        panel.Controls.Add(descriptionLabel);
        panel.Controls.Add(titleLabel);
        panel.Controls.Add(toggle);
        panel.Resize += (_, _) =>
        {
            toggle.Left = Math.Max(0, panel.ClientSize.Width - toggle.Width);
            toggle.Top = 13;
            descriptionLabel.Width = Math.Max(120, panel.ClientSize.Width - toggle.Width - 16);
        };
        return panel;
    }

    private (TableLayoutPanel Panel, ModernTextBox Box) BuildPhraseField(string labelText, string accessibleName, string helpText, Padding margin)
    {
        var field = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, RowCount = 3, Dock = DockStyle.Fill, Margin = margin, Padding = new Padding(0) };
        field.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        field.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        field.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        field.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var label = MakeLabel(labelText, 9.25F, FontStyle.Bold);
        label.Margin = new Padding(0, 2, 0, 2);
        field.Controls.Add(label, 0, 0);

        var box = CreatePhraseBox(accessibleName);
        box.Dock = DockStyle.Fill;
        box.Margin = new Padding(0, 2, 0, 2);
        field.Controls.Add(box, 0, 1);

        var help = MakeLabel(helpText, 8.5F, FontStyle.Regular, "muted");
        help.AutoSize = false;
        help.Dock = DockStyle.Fill;
        help.Height = 30;
        help.Margin = new Padding(0, 2, 0, 0);
        field.Controls.Add(help, 0, 2);
        return (field, box);
    }

    private ModernTextBox CreatePhraseBox(string accessibleName)
    {
        var box = new ModernTextBox
        {
            Width = 360,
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
        _settings.WakeSensitivity = WakeSensitivityFromLabel(_wakeSensitivityCombo.SelectedItem as string);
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
        _settings.WakeSensitivity = HandsFreeSettings.DefaultWakeSensitivity;
        SaveSettings();
        _wakePhraseBox.Text = _settings.WakePhrase;
        _stopPhraseBox.Text = _settings.StopPhrase;
        SetPhraseStatus("Defaults restored. Applies next time.", "success");
        RefreshHandsFreeUi();
    }

    /// <summary>Maps a "Wake matching" combo option label back to its persisted "strict"/"balanced"/"broad" value.</summary>
    private static string WakeSensitivityFromLabel(string? label)
    {
        if (string.Equals(label, HandsFreeSettings.WakeSensitivityOptionLabel(HandsFreeSettings.WakeSensitivityBalanced), StringComparison.Ordinal))
            return HandsFreeSettings.WakeSensitivityBalanced;
        if (string.Equals(label, HandsFreeSettings.WakeSensitivityOptionLabel(HandsFreeSettings.WakeSensitivityBroad), StringComparison.Ordinal))
            return HandsFreeSettings.WakeSensitivityBroad;
        return HandsFreeSettings.WakeSensitivityStrict;
    }

    /// <summary>
    /// "Wake matching" combo row: title + dynamic helper text on the left (built from the current wake phrase),
    /// the combo on the right. Same rhythm as the Settings combo rows.
    /// </summary>
    private Panel MakeWakeSensitivityRow()
    {
        var panel = new Panel { Height = 78, Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 2) };
        var titleLabel = MakeLabel("Wake matching", 9.5F, FontStyle.Bold);
        titleLabel.Location = new Point(0, 1);
        _wakeSensitivityHint = MakeLabel(string.Empty, 8.5F, FontStyle.Regular, "muted");
        _wakeSensitivityHint.AutoSize = false;
        _wakeSensitivityHint.Location = new Point(0, 22);
        _wakeSensitivityHint.Height = 44;
        _wakeSensitivityHint.UseMnemonic = false;
        _wakeSensitivityCombo.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _wakeSensitivityCombo.Size = new Size(330, 40);
        _wakeSensitivityCombo.Location = new Point(Math.Max(0, panel.Width - _wakeSensitivityCombo.Width), 12);
        panel.Controls.Add(_wakeSensitivityHint);
        panel.Controls.Add(titleLabel);
        panel.Controls.Add(_wakeSensitivityCombo);
        panel.Resize += (_, _) =>
        {
            _wakeSensitivityCombo.Left = Math.Max(0, panel.ClientSize.Width - _wakeSensitivityCombo.Width);
            _wakeSensitivityCombo.Top = 12;
            _wakeSensitivityHint.Width = Math.Max(140, panel.ClientSize.Width - _wakeSensitivityCombo.Width - 16);
        };
        return panel;
    }

    /// <summary>
    /// 0.48 speaker playback echo guard toggle row: "Ignore speaker playback while listening" with the helper
    /// explaining that music/videos on this PC cannot trigger the wake phrase (already-awake commands keep working).
    /// </summary>
    private Panel MakeSpeakerGuardRow()
    {
        var panel = new Panel { Height = 66, Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 4) };
        var titleLabel = MakeLabel("Ignore speaker playback while listening", 9.5F, FontStyle.Bold);
        titleLabel.Location = new Point(0, 1);
        var descriptionLabel = MakeLabel(
            "Music, videos or other audio playing on this PC won’t trigger the wake phrase. Wake detection pauses while system audio is audible; commands already awake still work.",
            8.5F, FontStyle.Regular, "muted");
        descriptionLabel.AutoSize = false;
        descriptionLabel.Location = new Point(0, 22);
        descriptionLabel.Height = 40;
        descriptionLabel.UseMnemonic = false;
        _speakerGuardToggle.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _speakerGuardToggle.Location = new Point(Math.Max(0, panel.Width - _speakerGuardToggle.Width), 13);
        panel.Controls.Add(descriptionLabel);
        panel.Controls.Add(titleLabel);
        panel.Controls.Add(_speakerGuardToggle);
        panel.Resize += (_, _) =>
        {
            _speakerGuardToggle.Left = Math.Max(0, panel.ClientSize.Width - _speakerGuardToggle.Width);
            _speakerGuardToggle.Top = 13;
            descriptionLabel.Width = Math.Max(140, panel.ClientSize.Width - _speakerGuardToggle.Width - 16);
        };
        return panel;
    }

    /// <summary>Persists the "Wake matching" choice immediately; it applies the next time the assistant starts.</summary>
    private void OnWakeSensitivityChanged(object? sender, EventArgs e)
    {
        if (_handsFreeUiSyncing || !_wakeSensitivityUiBuilt) return;
        var selected = WakeSensitivityFromLabel(_wakeSensitivityCombo.SelectedItem as string);
        if (string.Equals(selected, _settings.WakeSensitivity, StringComparison.Ordinal)) return;
        _settings.WakeSensitivity = selected;
        SaveSettings();
        AppLog.Info("WAKE_SENSITIVITY_SETTING: value=" + selected);
        SetPhraseStatus("Saved. Applies next time.", "success");
        RefreshHandsFreeUi();
    }

    /// <summary>Persists the 0.48 speaker playback echo guard toggle immediately; applies the next assistant start.</summary>
    private void OnIgnoreSpeakerAudioChanged(object? sender, EventArgs e)
    {
        if (_handsFreeUiSyncing) return;
        var ignore = _speakerGuardToggle.Checked;
        if (_settings.IgnoreSpeakerAudio == ignore) return;
        _settings.IgnoreSpeakerAudio = ignore;
        SaveSettings();
        AppLog.Info("SPEAKER_GUARD_SETTING: ignoreSpeakerAudio=" + (ignore ? "true" : "false"));
        SetPhraseStatus("Saved. Applies next time.", "success");
        RefreshHandsFreeUi();
    }

    private void OnSilenceGraceChanged(object? sender, EventArgs e)
    {
        if (_handsFreeUiSyncing) return;
        var milliseconds = HandsFreeSettings.NormalizeSilenceGrace(_silenceGraceSlider.Value);
        if (_settings.SilenceGraceMilliseconds == milliseconds) return;
        _settings.SilenceGraceMilliseconds = milliseconds;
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
        using var dialog = new HandsFreeConsentDialog(_palette, _settings.WakePhrase, _settings.StopPhrase, informational, HandsFreeSettings.NormalizeSilenceGrace(_settings.SilenceGraceMilliseconds), _settings.WakeSensitivity, _settings.IgnoreSpeakerAudio);
        // A tray Start can prompt while the window is hidden; keep the dialog on screen in that case.
        if (!Visible || WindowState == FormWindowState.Minimized) dialog.StartPosition = FormStartPosition.CenterScreen;
        return dialog.ShowDialog(this);
    }

    private void ShowHandsFreeInfo()
    {
        // The audio explanation is informational only: enabling hands-free is the single mode toggle's job, and
        // that toggle owns the consent dialog. There is deliberately no second "Turn on hands-free" action here.
        using var dialog = new HandsFreeConsentDialog(_palette, _settings.WakePhrase, _settings.StopPhrase, informational: true, HandsFreeSettings.NormalizeSilenceGrace(_settings.SilenceGraceMilliseconds), _settings.WakeSensitivity, _settings.IgnoreSpeakerAudio);
        if (!Visible || WindowState == FormWindowState.Minimized) dialog.StartPosition = FormStartPosition.CenterScreen;
        dialog.ShowDialog(this);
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
            // 0.44: the local engine re-reads the saved endpoint when the next push-to-talk capture or hands-free
            // session starts, so the source picker and Refresh stay usable while the assistant runs. The legacy Hex
            // path still requires the assistant to be stopped because Hex owns the microphone configuration.
            var canEditMic = (!active || LocalSpeechEngineMode) && !_maintenanceBusy && !_shutdownStarted && !_micLoading && !_micApplying && !_micTestRecording && !_micTestPlaying;
            _micSourceCombo.Enabled = canEditMic;
            _micRefreshButton.Enabled = canEditMic;
            _micTestButton.Enabled = !active && !_maintenanceBusy && !_shutdownStarted && !_micLoading && !_micApplying && !_micTestPlaying;
            _handsFreeStartButton.Enabled = state is AssistantState.Stopped or AssistantState.Error && !_maintenanceBusy && !_shutdownStarted;
            _handsFreeStopButton.Enabled = active && state != AssistantState.Stopping && !_shutdownStarted;
            _wakePhraseBox.Enabled = canEdit;
            _stopPhraseBox.Enabled = canEdit;
            _savePhrasesButton.Enabled = canEdit;
            _resetPhrasesButton.Enabled = canEdit;
            // 0.48: Wake matching (Strict default) + speaker playback echo guard (default on). Both apply the next
            // time the assistant starts, so they are disabled while the assistant is running.
            _wakeSensitivityCombo.Enabled = canEdit;
            var wakeMode = HandsFreeSettings.NormalizeWakeSensitivity(_settings.WakeSensitivity);
            var wakeModeLabel = HandsFreeSettings.WakeSensitivityOptionLabel(wakeMode);
            var wakeModeIndex = _wakeSensitivityCombo.IndexOfLabel(wakeModeLabel);
            if (wakeModeIndex >= 0 && _wakeSensitivityCombo.SelectedIndex != wakeModeIndex) _wakeSensitivityCombo.SelectedIndex = wakeModeIndex;
            _wakeSensitivityHint.Text = HandsFreeSettings.WakeSensitivityHint(_settings.WakePhrase, wakeMode);
            _wakeSensitivityCombo.AccessibleDescription = "Choose how closely speech must match the wake phrase. Current: " + HandsFreeSettings.WakeSensitivityName(wakeMode) + ".";
            _speakerGuardToggle.Checked = _settings.IgnoreSpeakerAudio;
            _speakerGuardToggle.Enabled = canEdit;
            var graceMilliseconds = HandsFreeSettings.NormalizeSilenceGrace(_settings.SilenceGraceMilliseconds);
            _silenceGraceSlider.Enabled = canEdit;
            if (_silenceGraceSlider.Value != graceMilliseconds) _silenceGraceSlider.Value = graceMilliseconds;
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

            var modeHintText = active
                ? "Stop the assistant to change hands-free settings."
                : modeSelected && !consented
                    ? "Consent needs review. Start the assistant to review and confirm, or turn hands-free off to use push-to-talk."
                    : modeSelected
                        ? "On. Changes apply the next time the assistant starts."
                        : "Off. Push-to-talk works while the assistant is running.";
            if (TryGetWakeDiagnostic(out var wakeDiagnosticText, out var wakeDiagnosticPositive))
            {
                // Transient, privacy-safe wake feedback (outcome + local time only) takes over the Hands-free
                // status line only - never Home's status - until it expires or the next wake/recording/stop clears it.
                modeHintText = wakeDiagnosticText;
                _modeHint.Tag = wakeDiagnosticPositive ? "success" : "warning";
                _modeHint.ForeColor = wakeDiagnosticPositive ? _palette.Success : _palette.Warning;
            }
            else
            {
                _modeHint.Tag = "muted";
                _modeHint.ForeColor = _palette.TextSecondary;
            }
            _modeHint.Text = modeHintText;

            // Advisory wake-phrase tip for a single short word (e.g. "test" / "bot"); based on the saved phrase and
            // the saved wake-matching mode (0.48: Strict is recommended for short one-word wakes).
            var wakeTip = HandsFreeSettings.WakePhraseTip(_settings.WakePhrase, _settings.WakeSensitivity);
            var showWakeTip = wakeTip is not null;
            if (showWakeTip && !string.Equals(_wakeTipLabel.Text, wakeTip, StringComparison.Ordinal)) _wakeTipLabel.Text = wakeTip!;
            if (_wakeTipLabel.Visible != showWakeTip) _wakeTipLabel.Visible = showWakeTip;

            var pttRecording = !modeSelected && state == AssistantState.Recording;
            // The microphone is open while waiting for the wake phrase and during a capture. Hex ends the
            // capture before transcription/command processing, so the indicator is off during those steps.
            var micOn = (openMic && state is AssistantState.Listening or AssistantState.Recording) || pttRecording;
            var wake = _settings.WakePhrase;
            var stop = _settings.StopPhrase;
            var graceText = HandsFreeSettings.FormatSilenceGrace(graceMilliseconds);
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
                        micDetail = "Speak now. Pause for " + graceText + (stop.Length > 0 ? " or say \"" + stop + "\"" : string.Empty) + " to finish.";
                        caption = string.IsNullOrWhiteSpace(_lastStatusMessage) ? "Listening..." : _lastStatusMessage;
                        break;
                    case AssistantState.Transcribing:
                        micState = "Microphone off - transcribing";
                        micDetail = LegacyHexEngineMode ? "Hex is turning your speech into a command." : "The local speech engine is turning your speech into a command.";
                        caption = "Transcribing...";
                        break;
                    case AssistantState.Processing:
                        micState = "Microphone off - running command";
                        micDetail = "Running your command.";
                        caption = string.IsNullOrWhiteSpace(_lastStatusMessage) ? "Running command..." : _lastStatusMessage;
                        break;
                    case AssistantState.Error:
                        micState = "Microphone off";
                        micDetail = string.IsNullOrWhiteSpace(_lastStatusMessage)
                            ? (LegacyHexEngineMode ? "Hands-free stopped with an error. Check Hex, then start the assistant again." : "Hands-free stopped with an error. Check the activity log, then start the assistant again.")
                            : _lastStatusMessage;
                        caption = LegacyHexEngineMode ? "Hands-free stopped. Check Hex or switch to push-to-talk." : "Hands-free stopped. Check the activity log or switch to push-to-talk.";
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
                micDetail = LegacyHexEngineMode
                    ? "Release " + _pttChord.ReleaseSubject + " to send; Hex handles transcription."
                    : "Release " + _pttChord.ReleaseSubject + " to send; the local speech engine handles transcription.";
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
                micDetail = "Hands-free is off. Push-to-talk opens the microphone only while you hold " + PushToTalkDisplay + ".";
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

            _micChip.SetStatus(micOn);
            if (_tray is not null)
            {
                var tip = micOn ? "Hex Voice Assistant - microphone on" : AppInfo.Name;
                if (!string.Equals(_tray.Text, tip, StringComparison.Ordinal)) _tray.Text = tip;
            }

            UpdateHomeHandsFreeCopy(openMic, modeSelected, state, wake, stop, graceMilliseconds);
            UpdateHandsFreeBubble(openMic, state, wake, stop, (int)Math.Round(graceMilliseconds / 1000.0, MidpointRounding.AwayFromZero));

            // State refreshes happen on every button click/status tick. Most of them only change text that
            // fits the same geometry; a forced page relayout on every refresh made the whole page flash as if
            // it were reloading. Track Home and Hands-free signatures separately so e.g. changing the silence
            // grace (which only rewrites Home's explanation) never touches the visible Hands-free page.
            // Only labels whose AutoSize can change card geometry belong here. Fixed-height status lines
            // (microphone status, caption, phrase status, etc.) never change the layout, so a grace save or
            // status tick must not force even a measuring pass on the visible page.
            var homeSignature = string.Join("\u001f", _detailLabel?.Text, _howBody?.Text, _howNote?.Text);
            var handsFreeSignature = string.Join("\u001f", _modeHint?.Text, _signInSummary?.Text, _wakeTipLabel is { Visible: true } ? _wakeTipLabel.Text : string.Empty);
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
        var handsFreeRecording = openMic && state == AssistantState.Recording;
        var handsFreeTriggered = openMic && state is AssistantState.Recording or AssistantState.Transcribing or AssistantState.Processing;
        if (compact)
        {
            try { _bubble?.HideBubble(); } catch (ObjectDisposedException) { }
            // The compact wave, like the speech bubble, appears only once a command is triggered: no permanent
            // listening ornament. It covers the Recording phase; Transcribing/Processing hide it again.
            var compactVisible = handsFreeRecording || pttRecording;
            if (!compactVisible)
            {
                if (!openMic || !handsFreeRecording) _lastHandsFreeCaption = string.Empty;
                try { _volumeBubble?.HideBubble(); } catch (ObjectDisposedException) { }
                return;
            }
            if (_shutdownStarted || IsDisposed || !IsHandleCreated) return;
            try
            {
                _volumeBubble ??= new VolumeBubble();
                _volumeBubble.SetPosition(_settings.FloatingBubblePosition);
                _volumeBubble.ShowLevel(_currentInputLevel, HandsFreeBubble.CapturingAccent, synthetic: pttRecording && !_pttLevelsLive);
            }
            catch (ObjectDisposedException)
            {
                _volumeBubble = null;
            }
            return;
        }

        try { _volumeBubble?.HideBubble(); } catch (ObjectDisposedException) { }

        // The Hex-style speech bubble is shown only while a wake-triggered command is being captured,
        // transcribed or run. Waiting for the wake phrase is silent: no persistent notification panel.
        if (!handsFreeTriggered || _shutdownStarted || IsDisposed || !IsHandleCreated)
        {
            if (!handsFreeTriggered) _lastHandsFreeCaption = string.Empty;
            try { _bubble?.HideBubble(); } catch (ObjectDisposedException) { }
            return;
        }

        string caption;
        var phase = SpeechBubblePhase.Recording;
        switch (state)
        {
            case AssistantState.Recording:
                var heard = StripStatusPrefix(_lastStatusMessage, "Hearing: ");
                if (heard.Length > 0)
                {
                    _lastHandsFreeCaption = heard;
                    caption = ShortenBubble(heard);
                }
                else
                {
                    caption = "Listening...";
                }
                break;
            case AssistantState.Transcribing:
                phase = SpeechBubblePhase.Transcribing;
                caption = "Transcribing...";
                break;
            default:
                phase = SpeechBubblePhase.Processing;
                var command = StripStatusPrefix(_lastStatusMessage, "Command: ");
                if (command.Length > 0)
                {
                    _lastHandsFreeCaption = command;
                    caption = "Command: " + ShortenBubble(command);
                }
                else if (_lastHandsFreeCaption.Length > 0)
                {
                    caption = "Command: " + ShortenBubble(_lastHandsFreeCaption);
                }
                else
                {
                    caption = "Running command...";
                }
                break;
        }

        try
        {
            _bubble ??= new HandsFreeBubble();
            _bubble.SetPosition(_settings.FloatingBubblePosition);
            _bubble.ShowSpeech(caption, phase, HandsFreeBubble.CapturingAccent);
            _bubble.SetLevel(_currentInputLevel);
        }
        catch (ObjectDisposedException)
        {
            _bubble = null;
        }
    }

    private void UpdateVolumeBubbleLevel()
    {
        if (IsDisposed) return;
        if (_settings.CompactVolumeBubble)
        {
            if (_volumeBubble is null || !_volumeBubble.Visible) return;
            var accent = _currentState == AssistantState.Listening ? HandsFreeBubble.ListeningAccent : HandsFreeBubble.CapturingAccent;
            var synthetic = !HandsFreeSettings.IsOpenMic(_settings) && _currentState == AssistantState.Recording && !_pttLevelsLive;
            if (!HandsFreeSettings.IsOpenMic(_settings) && _currentState != AssistantState.Recording) return;
            try { _volumeBubble.SetLevel(_currentInputLevel, accent, synthetic); }
            catch (ObjectDisposedException) { _volumeBubble = null; }
            return;
        }
        if (_bubble is null || !_bubble.Visible) return;
        if (HandsFreeSettings.IsOpenMic(_settings) && _currentState == AssistantState.Recording) _bubble.SetLevel(_currentInputLevel);
    }

    private static string StripStatusPrefix(string message, string prefix) =>
        message.StartsWith(prefix, StringComparison.Ordinal) ? message[prefix.Length..].Trim() : string.Empty;

    private static string ShortenBubble(string value, int maxLength = 40)
    {
        var singleLine = value.Replace("\r", " ").Replace("\n", " ").Trim();
        if (singleLine.Length <= maxLength) return singleLine;
        return maxLength > 3 ? singleLine[..(maxLength - 3)] + "..." : singleLine[..maxLength];
    }

    private string BuildSignInSummary(bool modeSelected, bool consented)
    {
        if (StoreMode.IsPackaged) return StoreMode.SignInUnavailableSummary;
        if (_portable) return "Sign-in start is available in the installed app.";
        if (_settings.StartWithWindows && _settings.StartAssistantOnLaunch)
        {
            if (!modeSelected) return "At sign-in: " + SignInAppName + " opens and the assistant starts with push-to-talk.";
            if (!consented) return "At sign-in: " + SignInAppName + " opens; hands-free waits for consent review.";
            return "At sign-in: " + SignInAppName + " opens and hands-free starts.";
        }
        if (_settings.StartWithWindows) return "At sign-in: " + SignInAppName + " opens; the assistant does not start.";
        return "At sign-in: " + SignInAppName + " does not start automatically.";
    }

    /// <summary>"Hex" is only the legacy engine's name; local mode names the product ("Hex Voice Assistant").</summary>
    private static string SignInAppName => LegacyHexEngineMode ? "Hex" : AppInfo.Name;

    /// <summary>
    /// Shows a transient, privacy-safe wake diagnostic (outcome + local time only; never pre-wake transcript text)
    /// in the Hands-free page's status line and (re)starts its expiry timer. Home is deliberately not touched:
    /// wake diagnostics never overwrite Home's normal status/detail message.
    /// </summary>
    private void ApplyWakeDiagnostic(HandsFreeWakeDiagnostic diagnostic)
    {
        if (IsDisposed) return;
        _wakeDiagnosticText = diagnostic.Message;
        _wakeDiagnosticPositive = diagnostic.Kind == HandsFreeWakeDiagnosticKind.WakeHeard;
        _wakeDiagnosticExpiresAtUtc = DateTimeOffset.UtcNow + HandsFreeDiagnostics.DisplayDurationFor(diagnostic.Kind);
        if (_wakeDiagnosticTimer is null)
        {
            _wakeDiagnosticTimer = new System.Windows.Forms.Timer { Interval = 500 };
            _wakeDiagnosticTimer.Tick += (_, _) => ExpireWakeDiagnosticIfDue();
        }
        _wakeDiagnosticTimer.Stop();
        _wakeDiagnosticTimer.Start();
        RefreshHandsFreeUi();
    }

    /// <summary>Clears the diagnostic once its display window has elapsed.</summary>
    private void ExpireWakeDiagnosticIfDue()
    {
        if (_wakeDiagnosticText is null)
        {
            _wakeDiagnosticTimer?.Stop();
            return;
        }
        if (DateTimeOffset.UtcNow < _wakeDiagnosticExpiresAtUtc) return;
        _wakeDiagnosticText = null;
        _wakeDiagnosticPositive = false;
        _wakeDiagnosticTimer?.Stop();
        RefreshHandsFreeUi();
    }

    /// <summary>
    /// Clears the diagnostic when the next wake/recording, transcription/processing or stop begins: a new
    /// successful wake replaces a no-wake notice, the positive confirmation survives Recording, and any stop or
    /// later phase clears it.
    /// </summary>
    private void ClearWakeDiagnosticForState(AssistantState state)
    {
        if (_wakeDiagnosticText is null) return;
        var clear = state is AssistantState.Starting or AssistantState.Stopping or AssistantState.Stopped or AssistantState.Error
            or AssistantState.Transcribing or AssistantState.Processing
            || (state == AssistantState.Recording && !_wakeDiagnosticPositive);
        if (!clear) return;
        _wakeDiagnosticText = null;
        _wakeDiagnosticPositive = false;
        _wakeDiagnosticTimer?.Stop();
    }

    /// <summary>Returns the diagnostic text while it is still inside its display window.</summary>
    private bool TryGetWakeDiagnostic(out string text, out bool positive)
    {
        if (_wakeDiagnosticText is not null && DateTimeOffset.UtcNow < _wakeDiagnosticExpiresAtUtc)
        {
            text = _wakeDiagnosticText;
            positive = _wakeDiagnosticPositive;
            return true;
        }
        text = string.Empty;
        positive = false;
        return false;
    }

    private void UpdateHomeHandsFreeCopy(bool openMic, bool modeSelected, AssistantState state, string wake, string stop, int graceMilliseconds)
    {
        if (_homeHint is null) return;
        var graceText = HandsFreeSettings.FormatSilenceGrace(graceMilliseconds);
        if (!openMic)
        {
            if (modeSelected)
            {
                // Hands-free is selected but consent is missing/stale. Do not imply that push-to-talk will start.
                _homeHint.Text = "Consent needs review - open Hands-free.";
                _homeHint.Tag = "warning";
                _homeHint.ForeColor = _palette.Warning;
                _howBody.Text = "Say \"" + wake + "\"." + Environment.NewLine + "Speak your command." + Environment.NewLine + "Pause for " + graceText + (stop.Length > 0 ? " or say \"" + stop + "\"" : string.Empty) + ".";
                _howNote.Text = "Hands-free is selected, but its consent needs review. Start the assistant to review and confirm, or turn hands-free off for push-to-talk.";
                return;
            }

            _homeHint.Text = PushToTalkHoldHint;
            _homeHint.Tag = "accent";
            _homeHint.ForeColor = _palette.Accent;
            _howBody.Text = PushToTalkHowBody;
            _howNote.Text = LegacyHexEngineMode
                ? "Hex handles transcription. Only approved actions run."
                : "The local speech engine transcribes on this PC. Only approved actions run.";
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
        _howBody.Text = "Say \"" + wake + "\"." + Environment.NewLine + "Speak your command." + Environment.NewLine + "Pause for " + graceText + (stop.Length > 0 ? " or say \"" + stop + "\"" : string.Empty) + ".";
        _howNote.Text = "Microphone stays open while hands-free is on. Pre-wake speech is discarded; commands run only after the wake phrase.";
    }

    /// <summary>
    /// Hands-free card grid: one column at normal widths and two columns once the page content reaches the wide
    /// breakpoint, so full-screen windows show boxes side by side instead of one stretched column. LayoutPageCore
    /// calls FitToWidth with the same card measuring pass it uses for single cards, which keeps auto-fit heights,
    /// scrolling, and the page scrollbar in sync.
    /// </summary>
    private sealed class CardGridPanel : Panel
    {
        private readonly List<CardPanel> _cards = new();
        private int[]? _wideOrder;

        internal int Columns { get; private set; } = 1;
        internal int RowCount { get; private set; }

        internal CardGridPanel()
        {
            Margin = new Padding(0);
            Padding = new Padding(0);
            Tag = "page";
        }

        internal void AddCard(CardPanel card)
        {
            card.Margin = new Padding(0);
            _cards.Add(card);
            Controls.Add(card);
        }

        /// <summary>Controls collection / tab order stays logical; only the two-column visual slots are reordered to balance rows.</summary>
        internal void SetWideOrder(params CardPanel[] wideCards)
        {
            var order = new int[wideCards.Length];
            for (var i = 0; i < wideCards.Length; i++) order[i] = _cards.IndexOf(wideCards[i]);
            if (order.Length != _cards.Count || order.Any(index => index < 0)) return;
            _wideOrder = order;
        }

        /// <summary>Measures every card at its column width, gives each row the tallest card height and places the cards.</summary>
        internal int FitToWidth(int width, Func<CardPanel, int, int> measureCard)
        {
            var columns = HandsFreeLayout.ColumnsForWidth(width);
            Columns = columns;
            var count = _cards.Count;
            if (count == 0)
            {
                Height = 0;
                RowCount = 0;
                return 0;
            }
            RowCount = (count + columns - 1) / columns;
            var gridWidth = HandsFreeLayout.GridWidthFor(width);
            var cellWidth = HandsFreeLayout.ColumnWidthFor(width);
            // On ultrawide windows the grid stops stretching at the cap and centres itself in the page.
            var side = HandsFreeLayout.SideMarginFor(width);
            var margin = new Padding(side, 0, side, 0);
            if (Margin != margin) Margin = margin;
            if (Width != gridWidth) Width = gridWidth;
            var useWideOrder = columns == 2 && _wideOrder is not null && _wideOrder.Length == count;
            int CardAt(int slot) => useWideOrder ? _wideOrder![slot] : slot;
            var rowHeights = new int[RowCount];
            for (var slot = 0; slot < count; slot++)
            {
                var card = _cards[CardAt(slot)];
                if (card.Width != cellWidth) card.Width = cellWidth;
                var measured = measureCard(card, cellWidth);
                var row = slot / columns;
                if (measured > rowHeights[row]) rowHeights[row] = measured;
            }
            var top = 0;
            for (var row = 0; row < RowCount; row++)
            {
                for (var column = 0; column < columns; column++)
                {
                    var slot = (row * columns) + column;
                    if (slot >= count) break;
                    _cards[CardAt(slot)].SetBounds(column * (cellWidth + HandsFreeLayout.CardGap), top, cellWidth, rowHeights[row]);
                }
                top += rowHeights[row] + HandsFreeLayout.CardGap;
            }
            var height = Math.Max(0, top - HandsFreeLayout.CardGap);
            if (Height != height) Height = height;
            return height;
        }
    }

    /// <summary>
    /// Header microphone status chip. It looks like a quiet status pill but is a real push button: click, Enter or
    /// Space opens Hands-free at the Microphone card. Its UI Automation name is "Microphone settings - Microphone
    /// off/on", keeping the visible status word so existing status readers still match while announcing the action.
    /// </summary>
    private sealed class HeaderMicChip : Button, IThemedControl
    {
        private ThemePalette? _palette;
        private bool _hovered;
        private bool _pressed;
        private bool _on;

        public HeaderMicChip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            TabStop = true;
            Cursor = Cursors.Hand;
            Text = "Microphone off";
            Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point);
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = "Microphone settings - Microphone off";
            AccessibleDescription = "Open Hands-free and jump to the Microphone setting.";
            Height = 30;
            RecalculateWidth();
        }

        public void ApplyTheme(ThemePalette palette, Color surface)
        {
            _palette = palette;
            BackColor = surface;
            Invalidate();
        }

        internal void SetStatus(bool on)
        {
            _on = on;
            var text = on ? "Microphone on" : "Microphone off";
            if (!string.Equals(Text, text, StringComparison.Ordinal)) Text = text;
            AccessibleName = "Microphone settings - " + text;
            AccessibleDescription = "Open Hands-free and jump to the Microphone setting.";
            RecalculateWidth();
            Invalidate();
        }

        private void RecalculateWidth()
        {
            var textWidth = TextRenderer.MeasureText(Text, Font, new Size(10000, Height), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            var width = Math.Max(112, 12 + 7 + 7 + textWidth + 8 + 10 + 12);
            if (Width != width) Width = width;
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            RecalculateWidth();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Enter or Keys.Space)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                if (Enabled) OnClick(EventArgs.Empty);
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            // Enter is activated by WinForms' dialog-key path and Space by OnKeyDown; swallow the matching key-up
            // so the base Button never treats it as a second activation or moves focus after the shortcut ran.
            if (e.KeyCode is Keys.Enter or Keys.Space)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            base.OnKeyUp(e);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; _pressed = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var palette = _palette;
            if (palette is null) { base.OnPaint(e); return; }
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var surface = BackColor;
            g.Clear(surface);

            var textColor = !Enabled ? palette.DisabledText : _on ? palette.Warning : palette.TextSecondary;
            var fill = _pressed
                ? palette.SelectedBackground
                : _hovered ? palette.HoverBackground : palette.CardBackground;
            var border = _on
                ? UiDrawing.Blend(palette.Warning, surface, palette.IsDark ? 0.34 : 0.42)
                : UiDrawing.Blend(palette.CardBorder, palette.TextSecondary, _hovered ? 0.28f : 0.08f);
            var radius = (Height - 1f) / 2f;
            var bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            UiDrawing.FillRounded(g, bounds, fill, radius);
            UiDrawing.DrawRounded(g, bounds, border, radius, 1f);
            if (Focused && ShowFocusCues)
            {
                var ring = RectangleF.Inflate(bounds, -1.5f, -1.5f);
                UiDrawing.DrawRounded(g, ring, UiDrawing.Blend(surface, palette.Accent, 0.9f), Math.Max(0f, radius - 1.5f), 1.5f);
            }

            var dotSize = 7f;
            var dotX = 12f;
            var dotY = (Height - dotSize) / 2f;
            using (var brush = new SolidBrush(_on ? palette.Warning : palette.TextSecondary))
                g.FillEllipse(brush, dotX, dotY, dotSize, dotSize);

            var textLeft = dotX + dotSize + 7f;
            var textRect = new RectangleF(textLeft, 0, Width - textLeft - 18f, Height);
            TextRenderer.DrawText(g, Text, Font, Rectangle.Round(textRect), textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

            // Small chevron hints that the status chip opens the microphone settings.
            var cx = Width - 14f;
            var cy = Height / 2f;
            using var pen = new Pen(UiDrawing.Blend(textColor, surface, 0.25f), 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, new[] { new PointF(cx - 2.5f, cy - 3.5f), new PointF(cx + 1.5f, cy), new PointF(cx - 2.5f, cy + 3.5f) });
        }
    }
}

/// <summary>
/// Pure breakpoint maths for the Hands-free responsive card grid (unit-tested without a window).
/// The threshold is applied to the page content width (window width minus sidebar, content padding and scrollbar).
/// </summary>
internal static class HandsFreeLayout
{
    internal const int WideBreakpoint = 1500;
    internal const int MaxContentWidth = 1720;
    internal const int CardGap = 16;

    internal static int ColumnsForWidth(int width) => width >= WideBreakpoint ? 2 : 1;

    /// <summary>Content wider than this is centred at the cap instead of stretching cards across an ultrawide window.</summary>
    internal static int GridWidthFor(int width) => Math.Max(0, Math.Min(width, MaxContentWidth));

    internal static int SideMarginFor(int width) => Math.Max(0, (width - GridWidthFor(width)) / 2);

    internal static int ColumnWidthFor(int width)
    {
        var columns = ColumnsForWidth(width);
        var gridWidth = GridWidthFor(width);
        return Math.Max(200, (gridWidth - (CardGap * (columns - 1))) / columns);
    }
}
