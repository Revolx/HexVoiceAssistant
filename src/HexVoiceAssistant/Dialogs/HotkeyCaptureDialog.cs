using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Modal shortcut recorder used for push-to-talk and for Hex's separate dictation shortcut. Press a chord
/// (modifiers plus a key) and it is accepted on the key press; a single non-modifier key on its own becomes
/// Ctrl + that key (F1-F24 stay alone). Esc cancels. Ctrl + Alt can be re-recorded by holding and releasing both
/// keys and the optional conflict check can reject a candidate with an inline warning without closing.
/// </summary>
internal sealed class HotkeyCaptureDialog : Form
{
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;

    private const int VkShift = 0x10;
    private const int VkControl = 0x11;
    private const int VkMenu = 0x12;
    private const int VkEscape = 0x1B;

    private const string DefaultHint = "Press a key on its own to set Ctrl + that key. Hold modifiers with a key, or press F1-F24 alone.";

    private readonly ThemePalette _palette;
    private readonly Func<HotkeyChord, string?>? _conflictCheck;
    private readonly Label _previewLabel;
    private readonly Label _hintLabel;
    private readonly ModernButton _useButton;
    private readonly ModernButton _cancelButton;
    private readonly HashSet<int> _heldKeys = new();
    private HotkeyChord? _candidate;
    private HotkeyChord? _modifierOnlyCandidate;
    private bool _completed;

    public HotkeyCaptureDialog(ThemePalette palette, string currentDisplay, string heading = "Change push-to-talk shortcut", Func<HotkeyChord, string?>? conflictCheck = null)
    {
        _palette = palette;
        _conflictCheck = conflictCheck;
        Text = heading + " - " + AppInfo.Name;
        Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = FormStartPosition.CenterParent;
        if (UiTestMode.Quiet)
        {
            StartPosition = FormStartPosition.Manual;
            Location = UiTestMode.Offscreen;
            ShowInTaskbar = false;
        }
        TopMost = true;
        ShowInTaskbar = false;
        ShowIcon = false;
        MinimizeBox = false;
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        BackColor = palette.CardBackground;
        ForeColor = palette.TextPrimary;
        KeyPreview = true;
        ClientSize = new Size(520, 360);

        var headingLabel = new Label
        {
            Text = heading,
            AutoSize = true,
            Font = new Font("Segoe UI", 14F, FontStyle.Bold),
            ForeColor = palette.TextPrimary,
            UseMnemonic = false,
            BackColor = palette.CardBackground,
            Location = new Point(24, 20),
        };
        var intro = new Label
        {
            Text = "Current shortcut: " + currentDisplay + ". Press the keys you want to set, or press Esc to cancel.",
            AutoSize = false,
            Size = new Size(472, 36),
            Font = new Font("Segoe UI", 9F, FontStyle.Regular),
            ForeColor = palette.TextSecondary,
            UseMnemonic = false,
            BackColor = palette.CardBackground,
            Location = new Point(24, 56),
        };

        var previewPanel = new Panel
        {
            Location = new Point(24, 100),
            Size = new Size(472, 72),
            BackColor = palette.WindowBackground,
            AccessibleName = "Shortcut preview",
        };
        _previewLabel = new Label
        {
            Text = "Press a shortcut...",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 14F, FontStyle.Bold),
            ForeColor = palette.Accent,
            UseMnemonic = false,
            AutoEllipsis = true,
            BackColor = palette.WindowBackground,
        };
        previewPanel.Controls.Add(_previewLabel);

        _hintLabel = new Label
        {
            Text = DefaultHint,
            AutoSize = false,
            Size = new Size(472, 58),
            Font = new Font("Segoe UI", 9F, FontStyle.Regular),
            ForeColor = palette.TextSecondary,
            UseMnemonic = false,
            BackColor = palette.CardBackground,
            Location = new Point(24, 180),
        };
        var note = new Label
        {
            Text = "A single key sets Ctrl + that key. Ctrl and Shift work from either side; Alt keeps the side you press.",
            AutoSize = false,
            Size = new Size(472, 32),
            Font = new Font("Segoe UI", 8.5F, FontStyle.Regular),
            ForeColor = palette.TextSecondary,
            UseMnemonic = false,
            BackColor = palette.CardBackground,
            Location = new Point(24, 242),
        };

        _useButton = new ModernButton
        {
            Text = "Set shortcut",
            Kind = ButtonKind.Primary,
            Size = new Size(140, 36),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
            Location = new Point(520 - 24 - 140, 300),
            Enabled = false,
        };
        _cancelButton = new ModernButton
        {
            Text = "Cancel",
            Kind = ButtonKind.Secondary,
            Size = new Size(100, 36),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
            Location = new Point(520 - 24 - 140 - 10 - 100, 300),
        };
        _useButton.ApplyTheme(palette, palette.CardBackground);
        _cancelButton.ApplyTheme(palette, palette.CardBackground);
        _useButton.Click += (_, _) => { if (_candidate is not null) Accept(_candidate); };
        _cancelButton.Click += (_, _) => CancelCapture();
        _useButton.AccessibleName = "Set shortcut";
        _cancelButton.AccessibleName = "Cancel shortcut capture";
        CancelButton = _cancelButton;

        Controls.Add(headingLabel);
        Controls.Add(intro);
        Controls.Add(previewPanel);
        Controls.Add(_hintLabel);
        Controls.Add(note);
        Controls.Add(_useButton);
        Controls.Add(_cancelButton);
    }

    /// <summary>The chosen chord when the dialog closed with OK; null when cancelled.</summary>
    public HotkeyChord? Chord { get; private set; }

    protected override bool ShowWithoutActivation => UiTestMode.Quiet || base.ShowWithoutActivation;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            return UiTestMode.ApplyNoActivate(cp);
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowChrome.Apply(Handle, _palette);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!UiTestMode.Quiet)
        {
            Activate();
            Focus();
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_completed) return base.ProcessCmdKey(ref msg, keyData);
        if (msg.Msg == WmKeyDown || msg.Msg == WmSysKeyDown)
        {
            HandleKeyDown((int)msg.WParam & 0xFFFF);
            return true;
        }
        if (msg.Msg == WmKeyUp || msg.Msg == WmSysKeyUp)
        {
            HandleKeyUp((int)msg.WParam & 0xFFFF);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void WndProc(ref Message m)
    {
        // ProcessCmdKey handles focused-key input (KeyPreview is on). This also covers key messages posted straight
        // to the dialog window in quiet UI tests, and key-up messages, which are not pre-processed as commands.
        if (!_completed && (m.Msg == WmKeyDown || m.Msg == WmSysKeyDown || m.Msg == WmKeyUp || m.Msg == WmSysKeyUp))
        {
            var virtualKey = (int)m.WParam & 0xFFFF;
            if (m.Msg == WmKeyDown || m.Msg == WmSysKeyDown) HandleKeyDown(virtualKey);
            else HandleKeyUp(virtualKey);
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_completed) Chord = null;
        base.OnFormClosing(e);
    }

    private void HandleKeyDown(int virtualKey)
    {
        if (_completed) return;
        if (virtualKey == VkEscape)
        {
            CancelCapture();
            return;
        }

        if (!_heldKeys.Add(virtualKey)) return; // auto-repeat

        if (IsModifierKey(virtualKey))
        {
            UpdateModifierPreview();
            return;
        }

        _modifierOnlyCandidate = null;
        var modifiers = HeldModifiers(out var controlSide, out var altSide, out var shiftSide, out var winSide);
        if (HotkeyChord.TryCreate(modifiers, controlSide, altSide, shiftSide, winSide, virtualKey, out var chord, out var error) && chord is not null)
        {
            // A bare letter/number/other key is promoted to Ctrl + that key inside HotkeyChord; F1-F24 stay alone.
            Accept(chord);
            return;
        }

        _candidate = null;
        _useButton.Enabled = false;
        var keyName = HotkeyChord.TryGetKeyDisplay(virtualKey, out var keyDisplay) ? keyDisplay : "This key";
        _previewLabel.Text = modifiers == HotkeyModifiers.None
            ? keyName
            : HotkeyChord.FormatModifiers(modifiers, controlSide, altSide, shiftSide, winSide) + " + " + keyName;
        _previewLabel.ForeColor = _palette.Warning;
        SetHint(error ?? "That key can't be used for a shortcut.", "warning");
    }

    private void HandleKeyUp(int virtualKey)
    {
        if (_completed) return;
        var wasModifier = IsModifierKey(virtualKey);
        _heldKeys.Remove(virtualKey);

        if (_heldKeys.Count == 0)
        {
            if (_modifierOnlyCandidate is not null)
            {
                var chord = _modifierOnlyCandidate;
                _modifierOnlyCandidate = null;
                Accept(chord);
                return;
            }
            if (wasModifier)
            {
                _candidate = null;
                _useButton.Enabled = false;
                _previewLabel.Text = "Press a shortcut...";
                _previewLabel.ForeColor = _palette.Accent;
                SetHint(DefaultHint, "muted");
            }
            return;
        }

        if (wasModifier) UpdateModifierPreview();
    }

    private void UpdateModifierPreview()
    {
        var modifiers = HeldModifiers(out var controlSide, out var altSide, out var shiftSide, out var winSide);
        if (modifiers == HotkeyModifiers.None)
        {
            _candidate = null;
            _modifierOnlyCandidate = null;
            _useButton.Enabled = false;
            _previewLabel.Text = "Press a shortcut...";
            _previewLabel.ForeColor = _palette.Accent;
            SetHint(DefaultHint, "muted");
            return;
        }

        if (HotkeyChord.TryCreate(modifiers, controlSide, altSide, shiftSide, winSide, 0, out var chord, out _) && chord is not null)
        {
            _candidate = chord;
            _modifierOnlyCandidate = chord;
            _useButton.Enabled = true;
            _previewLabel.Text = chord.Display;
            _previewLabel.ForeColor = _palette.Accent;
            SetHint("Release the keys to use " + chord.Display + ", or add another key to make a longer shortcut.", "success");
            return;
        }

        _candidate = null;
        _modifierOnlyCandidate = null;
        _useButton.Enabled = false;
        _previewLabel.Text = HotkeyChord.FormatModifiers(modifiers, controlSide, altSide, shiftSide, winSide) + " + ...";
        _previewLabel.ForeColor = _palette.TextPrimary;
        SetHint("Add another key, or press F1-F24 alone. Ctrl + Alt is the only modifier-only shortcut.", "muted");
    }

    private HotkeyModifiers HeldModifiers(out HotkeySide controlSide, out HotkeySide altSide, out HotkeySide shiftSide, out HotkeySide winSide)
    {
        controlSide = HotkeySide.Any;
        altSide = HotkeySide.Any;
        shiftSide = HotkeySide.Any;
        winSide = HotkeySide.Any;

        var hasControl = false;
        var hasShift = false;
        var hasWin = false;
        var leftAlt = false;
        var rightAlt = false;
        var genericAlt = false;

        foreach (var vk in _heldKeys)
        {
            switch (vk)
            {
                case 0xA0:
                case 0xA1:
                case VkShift:
                    hasShift = true;
                    break;
                case 0xA2:
                case 0xA3:
                case VkControl:
                    hasControl = true;
                    break;
                case HotkeyChord.VkLAlt:
                    leftAlt = true;
                    break;
                case HotkeyChord.VkRAlt:
                    rightAlt = true;
                    break;
                case VkMenu:
                    genericAlt = true;
                    break;
                case HotkeyChord.VkLWin:
                case HotkeyChord.VkRWin:
                    hasWin = true;
                    break;
            }
        }

        var modifiers = HotkeyModifiers.None;
        if (hasControl) modifiers |= HotkeyModifiers.Control;
        if (hasShift) modifiers |= HotkeyModifiers.Shift;
        if (hasWin) modifiers |= HotkeyModifiers.Win;
        if (leftAlt || rightAlt || genericAlt)
        {
            modifiers |= HotkeyModifiers.Alt;
            altSide = genericAlt || (leftAlt && rightAlt)
                ? HotkeySide.Any
                : leftAlt ? HotkeySide.Left : HotkeySide.Right;
        }
        return modifiers;
    }

    private static bool IsModifierKey(int virtualKey) => virtualKey is
        VkShift or VkControl or VkMenu or
        0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5 or
        0x5B or 0x5C;

    private void SetHint(string text, string tag)
    {
        _hintLabel.Text = text;
        _hintLabel.Tag = tag;
        _hintLabel.ForeColor = tag switch
        {
            "success" => _palette.Success,
            "warning" => _palette.Warning,
            "danger" => _palette.Danger,
            "accent" => _palette.Accent,
            _ => _palette.TextSecondary,
        };
    }

    private void Accept(HotkeyChord chord)
    {
        if (_completed) return;
        var conflict = _conflictCheck?.Invoke(chord);
        if (!string.IsNullOrEmpty(conflict))
        {
            // Rejected inline: stay open so the user can pick a different shortcut straight away.
            _candidate = null;
            _modifierOnlyCandidate = null;
            _useButton.Enabled = false;
            _previewLabel.Text = chord.Display;
            _previewLabel.ForeColor = _palette.Warning;
            SetHint(conflict, "warning");
            return;
        }
        _completed = true;
        Chord = chord;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void CancelCapture()
    {
        if (_completed) return;
        _completed = true;
        Chord = null;
        DialogResult = DialogResult.Cancel;
        Close();
    }
}
