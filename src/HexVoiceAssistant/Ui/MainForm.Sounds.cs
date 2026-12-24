using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// 0.44 Settings: jump navigation at the top of the page, the Sounds &amp; notifications card, and the
/// Show tray notification popups gate helpers shared by ShowBalloon and the Pro alert balloon.
/// </summary>
internal sealed partial class MainForm
{
    // Pill order mirrors the visual order of the Settings sections on the page.
    private static readonly (string Key, string Label)[] SettingsJumpSections =
    {
        ("shortcuts", "Shortcuts"),
        ("listening", "Listening"),
        ("screenshots", "Screenshots"),
        ("application", "Application"),
        ("app-actions", "App actions"),
        ("sounds", "Sounds & notifications"),
        ("advanced", "Advanced"),
    };

    private readonly Dictionary<string, Control> _settingsJumpAnchors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ModernButton> _settingsJumpButtons = new(StringComparer.Ordinal);

    private readonly ToggleSwitch _soundsEnabledToggle = new();
    private readonly ModernComboBox _soundStyleCombo = new();
    private readonly ModernButton _soundChooseButton = new() { Text = "Choose WAV...", Kind = ButtonKind.Secondary, Size = new Size(128, 36), Margin = new Padding(0, 0, 8, 4), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point), AccessibleName = "Choose WAV...", AccessibleDescription = "Choose a custom .wav notification sound" };
    private readonly ModernButton _soundTestButton = new() { Text = "Test sound", Kind = ButtonKind.Secondary, Size = new Size(108, 36), Margin = new Padding(0, 0, 8, 4), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point), AccessibleName = "Test sound", AccessibleDescription = "Play the current notification sound style" };
    private readonly ToggleSwitch _showTrayNotificationsToggle = new();
    private Label? _soundStatusLabel;
    private Label? _soundCustomFileLabel;
    private bool _soundsUiBuilt;
    private bool _soundsUiSyncing;

    /// <summary>Adds a Settings section eyebrow to the page and records it as a jump target.</summary>
    private Label AddSettingsSection(ModernScrollPage page, string key, string text)
    {
        var label = MakeSettingsSectionLabel(text);
        page.Controls.Add(label);
        if (!string.IsNullOrEmpty(key)) _settingsJumpAnchors[key] = label;
        return label;
    }

    /// <summary>The "Jump to" card shown before SHORTCUTS. Each pill scrolls smoothly to its section anchor.</summary>
    private CardPanel BuildSettingsJumpCard()
    {
        var card = new CardPanel { Height = 132, Padding = new Padding(20, 14, 20, 12), Margin = new Padding(0, 0, 0, 10), AccessibleName = "Settings sections" };
        var layout = NewCardLayout(card);
        AddCompactCardTitle(layout, "Jump to", "Go straight to a section of Settings.", 18);
        var flow = new FlowLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Margin = new Padding(0),
            Padding = new Padding(0),
            AccessibleName = "Settings sections",
        };
        var font = new Font("Segoe UI", 8.5F, FontStyle.Bold, GraphicsUnit.Point);
        foreach (var (key, label) in SettingsJumpSections)
        {
            var measured = TextRenderer.MeasureText(label, font);
            var button = new ModernButton
            {
                Text = label,
                Kind = ButtonKind.Secondary,
                Size = new Size(Math.Max(78, measured.Width + 26), 32),
                Margin = new Padding(0, 0, 8, 6),
                Font = font,
                AccessibleName = "Jump to " + label,
                AccessibleDescription = "Scrolls Settings to the " + label + " section.",
            };
            var jumpKey = key;
            button.Click += (_, _) => JumpToSettingsSection(jumpKey);
            _settingsJumpButtons[key] = button;
            flow.Controls.Add(button);
        }
        AddAutoRow(layout, flow);
        return card;
    }

    /// <summary>
    /// Finds the App actions eyebrow at runtime. The label text is owned by the Smart actions work (now
    /// "APP ACTIONS", previously "SMART ACTIONS"); matching either keeps this jump target alive across that
    /// copy rename without coupling the jump bar to one string.
    /// </summary>
    private void RegisterLateSettingsAnchors(ModernScrollPage page)
    {
        if (_settingsJumpAnchors.ContainsKey("app-actions")) return;
        foreach (Control child in page.Controls)
        {
            if (child is Label label && label.Text.IndexOf("ACTIONS", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _settingsJumpAnchors["app-actions"] = label;
                return;
            }
        }
    }

    /// <summary>Smoothly scrolls Settings to a recorded section anchor (or the top). Missing sections are a no-op.</summary>
    private void JumpToSettingsSection(string key)
    {
        if (IsDisposed) return;
        if (!_pages.TryGetValue("Settings", out var page) || page.IsDisposed) return;
        if (string.Equals(key, "top", StringComparison.Ordinal))
        {
            page.AnimateScrollTo(0);
            AppLog.Info("SETTINGS_JUMP: section=top");
            return;
        }
        if (!_settingsJumpAnchors.TryGetValue(key, out var anchor) || anchor is null || anchor.IsDisposed || !anchor.Visible)
        {
            AppLog.Info("SETTINGS_JUMP_UNAVAILABLE: section=" + key);
            return;
        }
        // Top is relative to the parent, not to the scrolling page: sum the offsets up to the page and add the
        // current scroll offset so the target is in content coordinates (same approach as RevealMicrophoneSettings).
        var top = 0;
        for (Control? control = anchor; control is not null && !ReferenceEquals(control, page); control = control.Parent)
            top += control.Top;
        var contentTop = Math.Max(0, top + page.ScrollOffset - 10);
        page.AnimateScrollTo(contentTop);
        AppLog.Info("SETTINGS_JUMP: section=" + key);
    }

    /// <summary>Builds the 0.44 "Sounds &amp; notifications" card and wires its immediate-save handlers.</summary>
    private CardPanel BuildSoundsSettingsCard()
    {
        var card = new CardPanel { Height = 430, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0, 0, 0, 4), AccessibleName = "Sounds & notifications" };
        var layout = NewCardLayout(card);
        AddCompactCardTitle(layout, "Sounds & notifications", "Choose the sounds this app plays for push-to-talk and timer alerts, and whether tray notification popups appear.", 36);

        _soundsEnabledToggle.AccessibleName = "Play sounds";
        _soundsEnabledToggle.CheckedChanged += OnSoundsEnabledChanged;
        AddAutoRow(layout, MakeCompactToggleRow("Play sounds", "Play a cue when push-to-talk starts and stops, and a tone when a timer finishes.", _soundsEnabledToggle));

        _soundStyleCombo.AccessibleName = "Sound style";
        _soundStyleCombo.SelectedIndexChanged += OnSoundStyleChanged;
        AddAutoRow(layout, MakeSoundComboRow("Sound style", "Default uses Windows' sounds. Soft and Chime are built-in tones. Custom plays your own .wav.", _soundStyleCombo));

        _soundCustomFileLabel = MakeLabel("Custom file: none", 8.75F, FontStyle.Regular, "muted");
        _soundCustomFileLabel.AutoSize = true;
        _soundCustomFileLabel.UseMnemonic = false;
        _soundCustomFileLabel.Margin = new Padding(0, 9, 14, 0);

        _soundChooseButton.Click += OnChooseCustomSound;
        _soundTestButton.Click += OnTestSound;
        var actionsRow = new FlowLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Margin = new Padding(0, 4, 0, 0),
            Padding = new Padding(0),
        };
        actionsRow.Controls.Add(_soundCustomFileLabel);
        actionsRow.Controls.Add(_soundChooseButton);
        actionsRow.Controls.Add(_soundTestButton);
        AddAutoRow(layout, actionsRow);

        _soundStatusLabel = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, "muted");
        _soundStatusLabel.AutoSize = false;
        _soundStatusLabel.Dock = DockStyle.Fill;
        _soundStatusLabel.Height = 46;
        _soundStatusLabel.Margin = new Padding(0, 2, 0, 6);
        _soundStatusLabel.UseMnemonic = false;
        AddAutoRow(layout, _soundStatusLabel);

        _showTrayNotificationsToggle.AccessibleName = "Show tray notification popups";
        _showTrayNotificationsToggle.CheckedChanged += OnShowTrayNotificationsChanged;
        AddAutoRow(layout, MakeCompactToggleRow("Show tray notification popups", "Show a system tray popup for timer alerts and other app messages. Errors and dialogs still appear.", _showTrayNotificationsToggle));

        var helper = MakeLabel("Tray popups use Windows' own notification sound. For a silent app, turn off both Play sounds and Show tray notification popups.", 8.5F, FontStyle.Regular, "muted");
        helper.AutoSize = false;
        helper.Dock = DockStyle.Fill;
        helper.Height = 40;
        helper.Margin = new Padding(0, 6, 0, 0);
        helper.UseMnemonic = false;
        AddAutoRow(layout, helper);

        _soundsUiBuilt = true;
        RefreshSoundsUi();
        return card;
    }

    /// <summary>Title + one wrapping help line on the left, a ModernComboBox on the right (same rhythm as a setting row).</summary>
    private static Panel MakeSoundComboRow(string title, string description, ModernComboBox combo)
    {
        var panel = new Panel { Height = 72, Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 2) };
        var titleLabel = MakeLabel(title, 9.5F, FontStyle.Bold);
        titleLabel.Location = new Point(0, 1);
        var descriptionLabel = MakeLabel(description, 8.5F, FontStyle.Regular, "muted");
        descriptionLabel.AutoSize = false;
        descriptionLabel.Location = new Point(0, 22);
        descriptionLabel.Height = 40;
        combo.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        combo.Size = new Size(210, 40);
        combo.Location = new Point(Math.Max(0, panel.Width - combo.Width), 12);
        panel.Controls.Add(descriptionLabel);
        panel.Controls.Add(titleLabel);
        panel.Controls.Add(combo);
        panel.Resize += (_, _) =>
        {
            combo.Left = Math.Max(0, panel.ClientSize.Width - combo.Width);
            combo.Top = 12;
            descriptionLabel.Width = Math.Max(140, panel.ClientSize.Width - combo.Width - 16);
        };
        return panel;
    }

    private void OnSoundsEnabledChanged(object? sender, EventArgs e)
    {
        if (_soundsUiSyncing || !_soundsUiBuilt) return;
        var enabled = _soundsEnabledToggle.Checked;
        if (_settings.SoundsEnabled == enabled) return;
        _settings.SoundsEnabled = enabled;
        SaveSettings();
        AppLog.Info("SOUNDS_SETTING: soundsEnabled=" + (enabled ? "true" : "false"));
        RefreshSoundsUi();
    }

    private void OnSoundStyleChanged(object? sender, EventArgs e)
    {
        if (_soundsUiSyncing || !_soundsUiBuilt) return;
        var style = SoundStyles.Normalize(_soundStyleCombo.SelectedItem as string);
        if (string.Equals(style, _settings.SoundStyle, StringComparison.Ordinal)) return;
        _settings.SoundStyle = style;
        SaveSettings();
        AppLog.Info("SOUNDS_SETTING: style=" + style);
        RefreshSoundsUi();
    }

    private void OnShowTrayNotificationsChanged(object? sender, EventArgs e)
    {
        if (_soundsUiSyncing || !_soundsUiBuilt) return;
        var show = _showTrayNotificationsToggle.Checked;
        if (_settings.ShowTrayNotifications == show) return;
        _settings.ShowTrayNotifications = show;
        SaveSettings();
        AppLog.Info("TRAY_NOTIFICATIONS_SETTING: " + (show ? "on" : "off"));
        RefreshSoundsUi();
    }

    private void OnTestSound(object? sender, EventArgs e)
    {
        if (_maintenanceBusy || _shutdownStarted || !_settings.SoundsEnabled) return;
        AppLog.Info("SOUND_TEST: style=" + SoundStyles.Normalize(_settings.SoundStyle));
        AppSounds.PlayNotification();
    }

    private void OnChooseCustomSound(object? sender, EventArgs e)
    {
        if (_maintenanceBusy || _shutdownStarted) return;
        using var dialog = new OpenFileDialog
        {
            Title = "Choose a notification sound",
            Filter = "WAV audio (*.wav)|*.wav",
            CheckFileExists = true,
            Multiselect = false,
            AddExtension = false,
            RestoreDirectory = true,
        };
        var current = AppSounds.ValidateCustomSound(_settings.CustomSoundPath);
        if (current.IsValid && current.FullPath is not null)
        {
            try
            {
                dialog.InitialDirectory = Path.GetDirectoryName(current.FullPath);
                dialog.FileName = current.FileName ?? string.Empty;
            }
            catch (Exception)
            {
                // A stale current path must not stop the picker from opening.
            }
        }
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        var check = AppSounds.ValidateCustomSound(dialog.FileName);
        if (!check.IsValid || check.FullPath is null)
        {
            AppLog.Warn("SOUND_CUSTOM_REJECTED: " + (check.Error ?? "invalid"));
            SetSoundStatus("Could not use that file: " + (check.Error ?? "choose a valid .wav file."), "danger");
            return;
        }

        _settings.CustomSoundPath = check.FullPath;
        _settings.SoundStyle = SoundStyles.Custom;
        SaveSettings();
        long size = 0;
        try { size = new FileInfo(check.FullPath).Length; } catch (Exception) { }
        AppLog.Info("SOUND_CUSTOM_SET: file=" + check.FileName + "; bytes=" + size.ToString(System.Globalization.CultureInfo.InvariantCulture));
        RefreshSoundsUi();
    }

    /// <summary>Refreshes the Sounds card from saved settings: controls, custom file name and status/fallback note.</summary>
    private void RefreshSoundsUi()
    {
        if (!_soundsUiBuilt || IsDisposed || _soundStatusLabel is null || _soundCustomFileLabel is null) return;
        var previous = _soundsUiSyncing;
        _soundsUiSyncing = true;
        try
        {
            _soundsEnabledToggle.Checked = _settings.SoundsEnabled;
            _showTrayNotificationsToggle.Checked = _settings.ShowTrayNotifications;
            if (_soundStyleCombo.Items.Count == 0)
                _soundStyleCombo.Items.AddRange(SoundStyles.All.Cast<object>().ToArray());
            var style = SoundStyles.Normalize(_settings.SoundStyle);
            var index = _soundStyleCombo.IndexOfLabel(style);
            if (index >= 0 && _soundStyleCombo.SelectedIndex != index) _soundStyleCombo.SelectedIndex = index;

            var canConfigure = !_maintenanceBusy && !_shutdownStarted;
            _soundsEnabledToggle.Enabled = canConfigure;
            _showTrayNotificationsToggle.Enabled = canConfigure;
            _soundStyleCombo.Enabled = canConfigure;
            _soundChooseButton.Enabled = canConfigure && style == SoundStyles.Custom;
            _soundTestButton.Enabled = canConfigure && _settings.SoundsEnabled;

            var check = AppSounds.ValidateCustomSound(_settings.CustomSoundPath);
            var fileName = check.FileName;
            // File name only: never echo the user's full folder path in the UI.
            _soundCustomFileLabel.Text = "Custom file: " + (string.IsNullOrWhiteSpace(fileName) ? "none" : fileName);

            if (style == SoundStyles.Custom)
            {
                if (check.IsValid)
                    SetSoundStatus("Custom sound ready: " + fileName + ". Timer alerts and Test sound play this WAV.", "success");
                else if (string.IsNullOrWhiteSpace(_settings.CustomSoundPath))
                    SetSoundStatus("Choose a .wav file for Custom. Until then, Custom falls back to Default.", "warning");
                else
                    SetSoundStatus("Custom sound unavailable (" + fileName + "): " + (check.Error ?? "invalid file.") + " Default will be used instead.", "warning");
            }
            else if (style == SoundStyles.Soft)
                SetSoundStatus("Soft plays a short, gentle tone when push-to-talk starts and stops, and when a timer finishes.", "muted");
            else if (style == SoundStyles.Chime)
                SetSoundStatus("Chime plays a two-note chime when push-to-talk starts and stops, and when a timer finishes.", "muted");
            else
                SetSoundStatus("Default uses Windows' own cue and notification sounds.", "muted");
        }
        finally
        {
            _soundsUiSyncing = previous;
        }
    }

    private void SetSoundStatus(string text, string tag)
    {
        if (_soundStatusLabel is null) return;
        _soundStatusLabel.Text = text;
        _soundStatusLabel.Tag = tag;
        _soundStatusLabel.ForeColor = tag switch
        {
            "danger" => _palette.Danger,
            "success" => _palette.Success,
            "accent" => _palette.Accent,
            "warning" => _palette.Warning,
            _ => _palette.TextSecondary,
        };
    }

    /// <summary>
    /// Single gate for system tray balloons: returns false (and logs metadata only) when the user turned off
    /// "Show tray notification popups". Dialogs and error MessageBoxes are deliberately not routed through here.
    /// </summary>
    private bool TrayNotificationsAllowed(string source)
    {
        if (_settings.ShowTrayNotifications) return true;
        AppLog.Info("TRAY_BALLOON_SUPPRESSED: source=" + source + "; setting=off");
        return false;
    }
}
