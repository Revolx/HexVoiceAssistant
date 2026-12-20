namespace HexVoiceAssistant;

/// <summary>Which side(s) of a modifier a Hex shortcut binding requires.</summary>
internal enum HexShortcutSide
{
    Any,
    Left,
    Right,
    Both,
}

/// <summary>
/// Side-aware parser and physical-key matcher for a Hex shortcut binding (the syntax stored in Hex's
/// dictation_hotkey / other shortcut settings, e.g. "left-option", "control+shift+space", "f8").
/// Hex chords are "the set of keys held together, in any order and nothing else": the modifier set must match
/// exactly, with any-side modifiers accepting one or both sides and sided modifiers rejecting the other side.
/// The push-to-talk overlap check and the hands-free Hex-shortcut hook both use this type.
/// </summary>
internal sealed class HexShortcutBinding
{
    private HexShortcutBinding(
        HotkeyModifiers modifiers,
        HexShortcutSide controlSide,
        HexShortcutSide altSide,
        HexShortcutSide shiftSide,
        HexShortcutSide winSide,
        int keyVirtualKey,
        string keyToken,
        string keyDisplay)
    {
        Modifiers = modifiers;
        ControlSide = controlSide;
        AltSide = altSide;
        ShiftSide = shiftSide;
        WinSide = winSide;
        KeyVirtualKey = keyVirtualKey;
        KeyToken = keyToken;
        KeyDisplay = keyDisplay;
        Display = BuildDisplay();
    }

    public HotkeyModifiers Modifiers { get; }
    public HexShortcutSide ControlSide { get; }
    public HexShortcutSide AltSide { get; }
    public HexShortcutSide ShiftSide { get; }
    public HexShortcutSide WinSide { get; }

    /// <summary>The non-modifier key, or 0 when the binding is modifier-only (Hex's default left-option etc.).</summary>
    public int KeyVirtualKey { get; }
    public string KeyToken { get; }
    public string KeyDisplay { get; }
    public bool IsModifierOnly => KeyVirtualKey == 0;

    /// <summary>
    /// False for a bare typing key (letter/digit/punctuation/space without any modifier): installing a global
    /// hook for such a Hex binding would swallow normal typing, so the hands-free handoff skips it. F-keys and
    /// other special keys alone, modifier-only bindings (left-option) and all modifier+key chords are fine.
    /// </summary>
    public bool IsHookCompatible => Modifiers != HotkeyModifiers.None || KeyVirtualKey == 0 || !IsTypingKey(KeyVirtualKey);

    /// <summary>Friendly text, e.g. "Left Alt", "Ctrl + Alt" or "Ctrl + Shift + Space".</summary>
    public string Display { get; }

    public static bool TryParse(string? binding, out HexShortcutBinding? result)
    {
        result = null;
        var text = (binding ?? string.Empty).Trim();
        if (text.Length == 0 || text.Equals("none", StringComparison.OrdinalIgnoreCase)) return false;
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || parts.Any(part => part.Length == 0)) return false;

        var modifiers = HotkeyModifiers.None;
        HexShortcutSide? control = null;
        HexShortcutSide? alt = null;
        HexShortcutSide? shift = null;
        HexShortcutSide? win = null;
        var keyVirtualKey = 0;
        var keyToken = string.Empty;
        var keyDisplay = string.Empty;

        foreach (var raw in parts)
        {
            var token = HotkeyChord.CleanToken(raw);
            if (token.Length == 0) return false;
            if (HotkeyChord.TryLookupModifierToken(token, out var modifier, out var side))
            {
                modifiers |= modifier;
                switch (modifier)
                {
                    case HotkeyModifiers.Control: control = CombineHexSide(control, side); break;
                    case HotkeyModifiers.Alt: alt = CombineHexSide(alt, side); break;
                    case HotkeyModifiers.Shift: shift = CombineHexSide(shift, side); break;
                    case HotkeyModifiers.Win: win = CombineHexSide(win, side); break;
                }
                continue;
            }
            if (HotkeyChord.TryLookupKeyToken(token, out var virtualKey, out var canonicalToken, out var display))
            {
                if (keyVirtualKey != 0 && keyVirtualKey != virtualKey) return false;
                keyVirtualKey = virtualKey;
                keyToken = canonicalToken;
                keyDisplay = display;
                continue;
            }
            return false;
        }

        if (modifiers == HotkeyModifiers.None && keyVirtualKey == 0) return false;
        result = new HexShortcutBinding(
            modifiers,
            control ?? HexShortcutSide.Any,
            alt ?? HexShortcutSide.Any,
            shift ?? HexShortcutSide.Any,
            win ?? HexShortcutSide.Any,
            keyVirtualKey,
            keyToken,
            keyDisplay);
        return true;
    }

    /// <summary>
    /// True when every modifier the binding requires is physically down (GetAsyncKeyState-style check) and the
    /// key (if any) is down. Used to recover a released hold when the hook missed the key-up (for example Hex's
    /// hook swallowed it after re-arming above ours).
    /// </summary>
    public bool IsPhysicallyHeld(Func<int, bool> isDown)
    {
        if ((Modifiers & HotkeyModifiers.Control) != 0 && !SideHeld(isDown, 0xA2, 0xA3, ControlSide)) return false;
        if ((Modifiers & HotkeyModifiers.Alt) != 0 && !SideHeld(isDown, 0xA4, 0xA5, AltSide)) return false;
        if ((Modifiers & HotkeyModifiers.Shift) != 0 && !SideHeld(isDown, 0xA0, 0xA1, ShiftSide)) return false;
        if ((Modifiers & HotkeyModifiers.Win) != 0 && !SideHeld(isDown, 0x5B, 0x5C, WinSide)) return false;
        return KeyVirtualKey == 0 || isDown(KeyVirtualKey);
    }

    private static bool SideHeld(Func<int, bool> isDown, int left, int right, HexShortcutSide side) => side switch
    {
        HexShortcutSide.Left => isDown(left),
        HexShortcutSide.Right => isDown(right),
        HexShortcutSide.Both => isDown(left) && isDown(right),
        _ => isDown(left) || isDown(right),
    };

    /// <summary>Same overlap rules used by the push-to-talk / Hex dictation collision checks.</summary>
    public bool Overlaps(HotkeyChord chord)
    {
        if (Modifiers != chord.Modifiers) return false;
        if ((KeyVirtualKey != 0) != chord.HasKey) return false;
        if (KeyVirtualKey != 0 && KeyVirtualKey != chord.KeyVirtualKey) return false;
        if ((Modifiers & HotkeyModifiers.Control) != 0 && !SidesOverlap(chord.ControlSide, ControlSide)) return false;
        if ((Modifiers & HotkeyModifiers.Alt) != 0 && !SidesOverlap(chord.AltSide, AltSide)) return false;
        if ((Modifiers & HotkeyModifiers.Shift) != 0 && !SidesOverlap(chord.ShiftSide, ShiftSide)) return false;
        if ((Modifiers & HotkeyModifiers.Win) != 0 && !SidesOverlap(chord.WinSide, WinSide)) return false;
        return true;
    }

    /// <summary>
    /// True when the physical keys currently down (left/right-specific virtual-key codes) are exactly this
    /// binding's chord and nothing else. Modifiers outside the binding and any extra key mean no match.
    /// </summary>
    public bool Matches(IReadOnlySet<int> downKeys)
    {
        if (!ModifierSidesMatch(downKeys)) return false;
        var nonModifierCount = 0;
        foreach (var vk in downKeys)
            if (!IsModifierVirtualKey(vk)) nonModifierCount++;
        if (KeyVirtualKey != 0) return nonModifierCount == 1 && downKeys.Contains(KeyVirtualKey);
        return nonModifierCount == 0;
    }

    /// <summary>
    /// For key chords the non-modifier key must be the key that completes the chord (a modifier pressed after the
    /// key has already reached the app cannot be un-sent without leaking the key). For modifier-only bindings a
    /// modifier completes the chord.
    /// </summary>
    public bool CanCompleteOn(int virtualKey) =>
        KeyVirtualKey != 0 ? virtualKey == KeyVirtualKey : IsModifierVirtualKey(virtualKey);

    /// <summary>The actual physical keys (left/right-specific) that make up the currently held chord.</summary>
    public IReadOnlyList<int> ChordVirtualKeys(IReadOnlySet<int> downKeys)
    {
        var keys = new List<int>();
        AppendModifierKeys(keys, downKeys, Modifiers, HotkeyModifiers.Control, ControlSide, HotkeyChord.VkLControl, HotkeyChord.VkRControl);
        AppendModifierKeys(keys, downKeys, Modifiers, HotkeyModifiers.Shift, ShiftSide, HotkeyChord.VkLShift, HotkeyChord.VkRShift);
        AppendModifierKeys(keys, downKeys, Modifiers, HotkeyModifiers.Alt, AltSide, HotkeyChord.VkLAlt, HotkeyChord.VkRAlt);
        AppendModifierKeys(keys, downKeys, Modifiers, HotkeyModifiers.Win, WinSide, HotkeyChord.VkLWin, HotkeyChord.VkRWin);
        if (KeyVirtualKey != 0 && downKeys.Contains(KeyVirtualKey)) keys.Add(KeyVirtualKey);
        return keys;
    }

    private static bool IsTypingKey(int virtualKey) =>
        (virtualKey >= 0x41 && virtualKey <= 0x5A) || (virtualKey >= 0x30 && virtualKey <= 0x39) ||
        (virtualKey >= 0x60 && virtualKey <= 0x69) || (virtualKey >= 0xBA && virtualKey <= 0xC0) ||
        (virtualKey >= 0xDB && virtualKey <= 0xDE) || virtualKey == 0x20;

    public static bool IsModifierVirtualKey(int virtualKey) => virtualKey is
        HotkeyChord.VkLControl or HotkeyChord.VkRControl or 0x11 or
        HotkeyChord.VkLShift or HotkeyChord.VkRShift or 0x10 or
        HotkeyChord.VkLAlt or HotkeyChord.VkRAlt or 0x12 or
        HotkeyChord.VkLWin or HotkeyChord.VkRWin;

    /// <summary>Alt and Windows are menu/Start modifiers; a release that reached the foreground app is masked.</summary>
    public static bool IsMenuModifier(int virtualKey) => virtualKey is
        HotkeyChord.VkLAlt or HotkeyChord.VkRAlt or 0x12 or
        HotkeyChord.VkLWin or HotkeyChord.VkRWin;

    private bool ModifierSidesMatch(IReadOnlySet<int> downKeys)
    {
        if (!SideMatches(downKeys, Modifiers, HotkeyModifiers.Control, ControlSide, HotkeyChord.VkLControl, HotkeyChord.VkRControl)) return false;
        if (!SideMatches(downKeys, Modifiers, HotkeyModifiers.Shift, ShiftSide, HotkeyChord.VkLShift, HotkeyChord.VkRShift)) return false;
        if (!SideMatches(downKeys, Modifiers, HotkeyModifiers.Alt, AltSide, HotkeyChord.VkLAlt, HotkeyChord.VkRAlt)) return false;
        if (!SideMatches(downKeys, Modifiers, HotkeyModifiers.Win, WinSide, HotkeyChord.VkLWin, HotkeyChord.VkRWin)) return false;
        return true;
    }

    private static bool SideMatches(IReadOnlySet<int> downKeys, HotkeyModifiers modifiers, HotkeyModifiers flag, HexShortcutSide side, int leftVk, int rightVk)
    {
        var left = downKeys.Contains(leftVk);
        var right = downKeys.Contains(rightVk);
        if ((modifiers & flag) == 0) return !left && !right;
        return side switch
        {
            HexShortcutSide.Any => left || right,
            HexShortcutSide.Left => left && !right,
            HexShortcutSide.Right => right && !left,
            HexShortcutSide.Both => left && right,
            _ => false,
        };
    }

    private static void AppendModifierKeys(List<int> keys, IReadOnlySet<int> downKeys, HotkeyModifiers modifiers, HotkeyModifiers flag, HexShortcutSide side, int leftVk, int rightVk)
    {
        if ((modifiers & flag) == 0) return;
        var left = downKeys.Contains(leftVk);
        var right = downKeys.Contains(rightVk);
        if ((side == HexShortcutSide.Any || side == HexShortcutSide.Left || side == HexShortcutSide.Both) && left) keys.Add(leftVk);
        if ((side == HexShortcutSide.Any || side == HexShortcutSide.Right || side == HexShortcutSide.Both) && right) keys.Add(rightVk);
    }

    private static HexShortcutSide CombineHexSide(HexShortcutSide? current, HotkeySide added)
    {
        if (added == HotkeySide.Any) return HexShortcutSide.Any;
        if (current == HexShortcutSide.Any) return HexShortcutSide.Any;
        if (current == HexShortcutSide.Both) return HexShortcutSide.Both;
        var wanted = added == HotkeySide.Left ? HexShortcutSide.Left : HexShortcutSide.Right;
        if (current is null) return wanted;
        return current.Value == wanted ? wanted : HexShortcutSide.Both;
    }

    private static bool SidesOverlap(HotkeySide chordSide, HexShortcutSide hexSide)
    {
        if (hexSide == HexShortcutSide.Any) return true;
        if (chordSide == HotkeySide.Any) return true;
        if (hexSide == HexShortcutSide.Both) return true;
        return hexSide == HexShortcutSide.Left ? chordSide == HotkeySide.Left : chordSide == HotkeySide.Right;
    }

    private string BuildDisplay()
    {
        var parts = new List<string>();
        AppendModifierDisplay(parts, Modifiers, HotkeyModifiers.Control, ControlSide, "Ctrl");
        AppendModifierDisplay(parts, Modifiers, HotkeyModifiers.Shift, ShiftSide, "Shift");
        AppendModifierDisplay(parts, Modifiers, HotkeyModifiers.Alt, AltSide, "Alt");
        AppendModifierDisplay(parts, Modifiers, HotkeyModifiers.Win, WinSide, "Win");
        if (KeyVirtualKey != 0 && KeyDisplay.Length > 0) parts.Add(KeyDisplay);
        return string.Join(" + ", parts);
    }

    private static void AppendModifierDisplay(List<string> parts, HotkeyModifiers modifiers, HotkeyModifiers flag, HexShortcutSide side, string name)
    {
        if ((modifiers & flag) == 0) return;
        switch (side)
        {
            case HexShortcutSide.Left:
                parts.Add("Left " + name);
                break;
            case HexShortcutSide.Right:
                parts.Add("Right " + name);
                break;
            case HexShortcutSide.Both:
                parts.Add("Left " + name);
                parts.Add("Right " + name);
                break;
            default:
                parts.Add(name);
                break;
        }
    }
}
