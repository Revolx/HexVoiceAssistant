using System.Numerics;

namespace HexVoiceAssistant;

/// <summary>Modifier keys that can take part in a push-to-talk chord.</summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Control = 1,
    Alt = 2,
    Shift = 4,
    Win = 8,
}

/// <summary>Which side of a modifier key a chord requires. Any accepts either side (or both).</summary>
public enum HotkeySide
{
    Any = 0,
    Left = 1,
    Right = 2,
}

/// <summary>
/// A push-to-talk shortcut: one or more modifier keys (optionally side-specific) plus one other key,
/// or a single F1-F24 key with no modifier. The factory default is Ctrl + Alt (either Alt).
/// A single non-modifier key on its own means Ctrl + that key (Hex-style entry), except F1-F24, which stay alone.
/// Parsing is case-insensitive and tolerant of whitespace; the canonical persisted form is lower-case
/// and looks like ctrl+alt, ctrl+shift+space or f8.
/// </summary>
public sealed class HotkeyChord : IEquatable<HotkeyChord>
{
    public const string DefaultCanonical = "ctrl+alt";

    public const int VkLControl = 0xA2;
    public const int VkRControl = 0xA3;
    public const int VkLShift = 0xA0;
    public const int VkRShift = 0xA1;
    public const int VkLAlt = 0xA4;
    public const int VkRAlt = 0xA5;
    public const int VkLWin = 0x5B;
    public const int VkRWin = 0x5C;

    private readonly struct KeyInfo
    {
        public KeyInfo(string token, int virtualKey, string display)
        {
            Token = token;
            VirtualKey = virtualKey;
            Display = display;
        }

        public string Token { get; }
        public int VirtualKey { get; }
        public string Display { get; }
    }

    private static readonly Dictionary<string, (HotkeyModifiers Modifier, HotkeySide Side)> ModifierLookup = BuildModifierLookup();
    private static readonly Dictionary<string, KeyInfo> KeyLookup;
    private static readonly Dictionary<int, KeyInfo> KeyByVirtualKey;

    static HotkeyChord()
    {
        KeyLookup = BuildKeyLookup(out KeyByVirtualKey);
        Default = ParseInternal(DefaultCanonical) ?? throw new InvalidOperationException("The default push-to-talk chord is invalid: " + DefaultCanonical);
    }

    /// <summary>Ctrl + Alt (either side of both modifiers), the recommended push-to-talk shortcut.</summary>
    public static HotkeyChord Default { get; }

    private HotkeyChord(HotkeyModifiers modifiers, HotkeySide controlSide, HotkeySide altSide, HotkeySide shiftSide, HotkeySide winSide, int keyVirtualKey, string keyToken, string keyDisplay)
    {
        Modifiers = modifiers;
        ControlSide = (modifiers & HotkeyModifiers.Control) != 0 ? controlSide : HotkeySide.Any;
        AltSide = (modifiers & HotkeyModifiers.Alt) != 0 ? altSide : HotkeySide.Any;
        ShiftSide = (modifiers & HotkeyModifiers.Shift) != 0 ? shiftSide : HotkeySide.Any;
        WinSide = (modifiers & HotkeyModifiers.Win) != 0 ? winSide : HotkeySide.Any;
        KeyVirtualKey = keyVirtualKey;
        KeyToken = keyToken;
        KeyDisplay = keyDisplay;
        Canonical = BuildCanonicalText();
        Display = BuildDisplayText();
    }

    public HotkeyModifiers Modifiers { get; }
    public HotkeySide ControlSide { get; }
    public HotkeySide AltSide { get; }
    public HotkeySide ShiftSide { get; }
    public HotkeySide WinSide { get; }

    /// <summary>The virtual-key code of the non-modifier key, or 0 when the chord is modifier-only.</summary>
    public int KeyVirtualKey { get; }
    public string KeyToken { get; }
    public string KeyDisplay { get; }
    public bool HasKey => KeyVirtualKey != 0;

    /// <summary>The canonical string saved in settings, for example ctrl+alt.</summary>
    public string Canonical { get; }

    /// <summary>Friendly text for the UI, for example Ctrl + Alt.</summary>
    public string Display { get; }

    public bool IsDefault => string.Equals(Canonical, DefaultCanonical, StringComparison.Ordinal);

    /// <summary>How many keys must be held for this chord (modifiers plus an optional other key).</summary>
    public int KeyCount => BitOperations.PopCount((uint)Modifiers) + (HasKey ? 1 : 0);

    /// <summary>"the key", "either key" or "any key" for release instructions.</summary>
    public string ReleaseSubject => KeyCount switch
    {
        1 => "the key",
        2 => "either key",
        _ => "any key",
    };

    public static bool TryParse(string? text, out HotkeyChord? chord)
    {
        chord = ParseInternal(text);
        return chord is not null;
    }

    public static HotkeyChord ParseOrDefault(string? text) => ParseInternal(text) ?? Default;

    /// <summary>Canonical text for storage. Invalid or empty input falls back to the default chord.</summary>
    public static string Normalize(string? text) => ParseOrDefault(text).Canonical;

    /// <summary>Whether a key code is one of F1-F24.</summary>
    public static bool IsFunctionKey(int virtualKey) => virtualKey >= 0x70 && virtualKey <= 0x87;

    /// <summary>Friendly display for a single virtual-key code, without any modifiers.</summary>
    public static bool TryGetKeyDisplay(int virtualKey, out string display)
    {
        if (KeyByVirtualKey.TryGetValue(virtualKey, out var info))
        {
            display = info.Display;
            return true;
        }
        display = string.Empty;
        return false;
    }

    /// <summary>Friendly text for a set of modifiers (for the capture preview), e.g. "Ctrl + Left Shift".</summary>
    public static string FormatModifiers(HotkeyModifiers modifiers, HotkeySide controlSide, HotkeySide altSide, HotkeySide shiftSide, HotkeySide winSide)
    {
        var parts = new List<string>();
        if ((modifiers & HotkeyModifiers.Control) != 0) parts.Add(SideWord(controlSide) + "Ctrl");
        if ((modifiers & HotkeyModifiers.Shift) != 0) parts.Add(SideWord(shiftSide) + "Shift");
        if ((modifiers & HotkeyModifiers.Alt) != 0) parts.Add(SideWord(altSide) + "Alt");
        if ((modifiers & HotkeyModifiers.Win) != 0) parts.Add(SideWord(winSide) + "Win");
        return string.Join(" + ", parts);
    }

    /// <summary>Builds a chord from individual key data (used by the capture dialog and tests).</summary>
    public static bool TryCreate(
        HotkeyModifiers modifiers,
        HotkeySide controlSide,
        HotkeySide altSide,
        HotkeySide shiftSide,
        HotkeySide winSide,
        int keyVirtualKey,
        out HotkeyChord? chord,
        out string? error)
    {
        chord = null;
        error = null;

        var keyToken = string.Empty;
        var keyDisplay = string.Empty;
        if (keyVirtualKey != 0)
        {
            if (!KeyByVirtualKey.TryGetValue(keyVirtualKey, out var key))
            {
                error = "That key can't be used for a shortcut. Try a letter, number, F-key, or a common key.";
                return false;
            }
            keyToken = key.Token;
            keyDisplay = key.Display;
        }

        // Hex-style single-key entry: a non-modifier key on its own (other than F1-F24) sets Ctrl + that key.
        if (keyVirtualKey != 0 && modifiers == HotkeyModifiers.None && !IsFunctionKey(keyVirtualKey))
        {
            modifiers = HotkeyModifiers.Control;
            controlSide = HotkeySide.Any;
        }
        // Ctrl + Alt is the one modifier-only shortcut; it always means either Alt (the old left-only default migrates).
        if (keyVirtualKey == 0 && modifiers == (HotkeyModifiers.Control | HotkeyModifiers.Alt))
        {
            controlSide = HotkeySide.Any;
            altSide = HotkeySide.Any;
        }

        var validation = DescribeInvalidCombination(modifiers, keyVirtualKey);
        if (validation is not null)
        {
            error = validation;
            return false;
        }

        chord = new HotkeyChord(modifiers, controlSide, altSide, shiftSide, winSide, keyVirtualKey, keyToken, keyDisplay);
        return true;
    }

    /// <summary>True when a Hex shortcut binding would also fire when this chord is pressed.</summary>
    public bool ConflictsWithHexBinding(string? hexBinding) =>
        HexBindingPattern.TryParse(hexBinding, out var pattern) && pattern.Overlaps(this);

    /// <summary>Converts the chord to the shortcut syntax Hex's CLI and settings use.</summary>
    public string ToHexBinding()
    {
        var parts = new List<string>();
        if ((Modifiers & HotkeyModifiers.Control) != 0) parts.Add(HasKey ? "control" : SideToken(ControlSide) + "control");
        if ((Modifiers & HotkeyModifiers.Shift) != 0) parts.Add(HasKey ? "shift" : SideToken(ShiftSide) + "shift");
        if ((Modifiers & HotkeyModifiers.Alt) != 0) parts.Add(HasKey ? "option" : SideToken(AltSide) + "option");
        if ((Modifiers & HotkeyModifiers.Win) != 0) parts.Add(HasKey ? "command" : SideToken(WinSide) + "command");
        if (HasKey) parts.Add(KeyToken);
        return string.Join("+", parts);
    }

    /// <summary>Friendly text for a Hex shortcut binding, for example "Left Alt" or "Ctrl + Shift + Space".</summary>
    public static string DescribeHexBinding(string? hexBinding)
    {
        var text = (hexBinding ?? string.Empty).Trim();
        if (text.Length == 0 || text.Equals("none", StringComparison.OrdinalIgnoreCase)) return "Off";
        return HexBindingPattern.TryParse(text, out var pattern) ? pattern.Display : text;
    }

    /// <summary>
    /// True when every key required by this chord is down. isKeyDown receives a virtual-key
    /// code (for example VkLAlt) and returns whether it is currently held.
    /// </summary>
    public bool IsHeld(Func<int, bool> isKeyDown)
    {
        if (isKeyDown is null) throw new ArgumentNullException(nameof(isKeyDown));
        if (HasKey && !isKeyDown(KeyVirtualKey)) return false;
        if ((Modifiers & HotkeyModifiers.Control) != 0 && !IsModifierHeld(isKeyDown, VkLControl, VkRControl, ControlSide)) return false;
        if ((Modifiers & HotkeyModifiers.Shift) != 0 && !IsModifierHeld(isKeyDown, VkLShift, VkRShift, ShiftSide)) return false;
        if ((Modifiers & HotkeyModifiers.Alt) != 0 && !IsModifierHeld(isKeyDown, VkLAlt, VkRAlt, AltSide)) return false;
        if ((Modifiers & HotkeyModifiers.Win) != 0 && !IsModifierHeld(isKeyDown, VkLWin, VkRWin, WinSide)) return false;
        return true;
    }

    private static bool IsModifierHeld(Func<int, bool> isKeyDown, int leftVirtualKey, int rightVirtualKey, HotkeySide side) => side switch
    {
        HotkeySide.Left => isKeyDown(leftVirtualKey),
        HotkeySide.Right => isKeyDown(rightVirtualKey),
        _ => isKeyDown(leftVirtualKey) || isKeyDown(rightVirtualKey),
    };

    public bool Equals(HotkeyChord? other) => other is not null && string.Equals(Canonical, other.Canonical, StringComparison.Ordinal);
    public override bool Equals(object? obj) => obj is HotkeyChord other && Equals(other);
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Canonical);
    public override string ToString() => Display;

    // ---------------------------------------------------------------- parsing helpers

    private static string CleanToken(string raw) => raw.Trim().ToLowerInvariant().Replace(' ', '-');

    private static HotkeyChord? ParseInternal(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || parts.Any(part => part.Length == 0)) return null;

        var modifiers = HotkeyModifiers.None;
        HotkeySide? control = null;
        HotkeySide? alt = null;
        HotkeySide? shift = null;
        HotkeySide? win = null;
        var keyVirtualKey = 0;
        var keyToken = string.Empty;
        var keyDisplay = string.Empty;

        foreach (var raw in parts)
        {
            var token = CleanToken(raw);
            if (token.Length == 0) return null;

            if (ModifierLookup.TryGetValue(token, out var modifier))
            {
                modifiers |= modifier.Modifier;
                switch (modifier.Modifier)
                {
                    case HotkeyModifiers.Control: control = CombinePttSide(control, modifier.Side); break;
                    case HotkeyModifiers.Alt: alt = CombinePttSide(alt, modifier.Side); break;
                    case HotkeyModifiers.Shift: shift = CombinePttSide(shift, modifier.Side); break;
                    case HotkeyModifiers.Win: win = CombinePttSide(win, modifier.Side); break;
                }
                continue;
            }

            if (KeyLookup.TryGetValue(token, out var key))
            {
                if (keyVirtualKey != 0 && keyVirtualKey != key.VirtualKey) return null;
                keyVirtualKey = key.VirtualKey;
                keyToken = key.Token;
                keyDisplay = key.Display;
                continue;
            }

            return null;
        }

        // Hex-style single-key entry: "k" and "5" mean Ctrl + K / Ctrl + 5; F1-F24 still stand alone.
        if (keyVirtualKey != 0 && modifiers == HotkeyModifiers.None && !IsFunctionKey(keyVirtualKey))
        {
            modifiers = HotkeyModifiers.Control;
            control = HotkeySide.Any;
        }
        if (keyVirtualKey == 0)
        {
            // Ctrl + Alt is the only modifier-only shortcut. Collapse all of its side variants to either side:
            // the 0.23.0 default "ctrl+left-alt" migrates to the new recommended "ctrl+alt".
            control = HotkeySide.Any;
            alt = HotkeySide.Any;
        }

        if (DescribeInvalidCombination(modifiers, keyVirtualKey) is not null) return null;

        return new HotkeyChord(
            modifiers,
            control ?? HotkeySide.Any,
            alt ?? HotkeySide.Any,
            shift ?? HotkeySide.Any,
            win ?? HotkeySide.Any,
            keyVirtualKey,
            keyToken,
            keyDisplay);
    }

    private static HotkeySide CombinePttSide(HotkeySide? current, HotkeySide added)
    {
        if (current is null) return added;
        if (current.Value == HotkeySide.Any || added == HotkeySide.Any) return HotkeySide.Any;
        return current.Value == added ? current.Value : HotkeySide.Any;
    }

    private static string? DescribeInvalidCombination(HotkeyModifiers modifiers, int keyVirtualKey)
    {
        if (keyVirtualKey == 0)
        {
            // Ctrl + Alt is the one modifier-only shortcut allowed (the default). Everything else needs a key or
            // an F1-F24 key on its own. A bare non-modifier key is promoted to Ctrl + key before validation.
            if (modifiers == (HotkeyModifiers.Control | HotkeyModifiers.Alt)) return null;
            return "Add another key. Press a key on its own to set Ctrl + that key, hold modifiers with a key, or press F1-F24 alone. Ctrl + Alt is the only modifier-only shortcut.";
        }

        return null;
    }

    private string BuildCanonicalText()
    {
        var parts = new List<string>();
        if ((Modifiers & HotkeyModifiers.Control) != 0) parts.Add(SideToken(ControlSide) + "ctrl");
        if ((Modifiers & HotkeyModifiers.Shift) != 0) parts.Add(SideToken(ShiftSide) + "shift");
        if ((Modifiers & HotkeyModifiers.Alt) != 0) parts.Add(SideToken(AltSide) + "alt");
        if ((Modifiers & HotkeyModifiers.Win) != 0) parts.Add(SideToken(WinSide) + "win");
        if (HasKey) parts.Add(KeyToken);
        return string.Join("+", parts);
    }

    private string BuildDisplayText()
    {
        var parts = new List<string>();
        if ((Modifiers & HotkeyModifiers.Control) != 0) parts.Add(SideWord(ControlSide) + "Ctrl");
        if ((Modifiers & HotkeyModifiers.Shift) != 0) parts.Add(SideWord(ShiftSide) + "Shift");
        if ((Modifiers & HotkeyModifiers.Alt) != 0) parts.Add(SideWord(AltSide) + "Alt");
        if ((Modifiers & HotkeyModifiers.Win) != 0) parts.Add(SideWord(WinSide) + "Win");
        if (HasKey) parts.Add(KeyDisplay);
        return string.Join(" + ", parts);
    }

    private static string SideToken(HotkeySide side) => side switch
    {
        HotkeySide.Left => "left-",
        HotkeySide.Right => "right-",
        _ => string.Empty,
    };

    private static string SideWord(HotkeySide side) => side switch
    {
        HotkeySide.Left => "Left ",
        HotkeySide.Right => "Right ",
        _ => string.Empty,
    };

    private static Dictionary<string, (HotkeyModifiers Modifier, HotkeySide Side)> BuildModifierLookup()
    {
        var map = new Dictionary<string, (HotkeyModifiers, HotkeySide)>(StringComparer.OrdinalIgnoreCase);

        void Add(HotkeyModifiers modifier, HotkeySide side, params string[] names)
        {
            foreach (var name in names) map[name] = (modifier, side);
        }

        Add(HotkeyModifiers.Control, HotkeySide.Any, "ctrl", "control");
        Add(HotkeyModifiers.Control, HotkeySide.Left, "left-ctrl", "left-control", "lctrl", "lcontrol");
        Add(HotkeyModifiers.Control, HotkeySide.Right, "right-ctrl", "right-control", "rctrl", "rcontrol");
        Add(HotkeyModifiers.Shift, HotkeySide.Any, "shift");
        Add(HotkeyModifiers.Shift, HotkeySide.Left, "left-shift", "lshift");
        Add(HotkeyModifiers.Shift, HotkeySide.Right, "right-shift", "rshift");
        Add(HotkeyModifiers.Alt, HotkeySide.Any, "alt", "option");
        Add(HotkeyModifiers.Alt, HotkeySide.Left, "left-alt", "left-option", "lalt", "loption");
        Add(HotkeyModifiers.Alt, HotkeySide.Right, "right-alt", "right-option", "ralt", "roption");
        Add(HotkeyModifiers.Win, HotkeySide.Any, "win", "windows", "command", "cmd", "super", "meta");
        Add(HotkeyModifiers.Win, HotkeySide.Left, "left-win", "left-windows", "left-command", "left-cmd", "left-super", "left-meta", "lwin");
        Add(HotkeyModifiers.Win, HotkeySide.Right, "right-win", "right-windows", "right-command", "right-cmd", "right-super", "right-meta", "rwin");
        return map;
    }

    private static Dictionary<string, KeyInfo> BuildKeyLookup(out Dictionary<int, KeyInfo> byVirtualKey)
    {
        var lookup = new Dictionary<string, KeyInfo>(StringComparer.OrdinalIgnoreCase);
        var reverse = new Dictionary<int, KeyInfo>();

        void Add(string token, int virtualKey, string display, params string[] aliases)
        {
            var info = new KeyInfo(token, virtualKey, display);
            lookup[token] = info;
            foreach (var alias in aliases) lookup[alias] = info;
            reverse.TryAdd(virtualKey, info);
        }

        for (var i = 1; i <= 24; i++) Add("f" + i, 0x70 + i - 1, "F" + i);
        for (var i = 0; i < 26; i++) Add(((char)('a' + i)).ToString(), 0x41 + i, ((char)('A' + i)).ToString());
        for (var i = 0; i < 10; i++) Add(i.ToString(), 0x30 + i, i.ToString(), "d" + i);

        Add("space", 0x20, "Space", "spacebar");
        Add("enter", 0x0D, "Enter", "return");
        Add("tab", 0x09, "Tab");
        Add("esc", 0x1B, "Esc", "escape");
        Add("backspace", 0x08, "Backspace", "bksp");
        Add("delete", 0x2E, "Delete", "del");
        Add("insert", 0x2D, "Insert", "ins");
        Add("home", 0x24, "Home");
        Add("end", 0x23, "End");
        Add("pageup", 0x21, "Page Up", "pgup", "page-up");
        Add("pagedown", 0x22, "Page Down", "pgdn", "page-down");
        Add("left", 0x25, "Left", "leftarrow", "arrowleft");
        Add("up", 0x26, "Up", "uparrow", "arrowup");
        Add("right", 0x27, "Right", "rightarrow", "arrowright");
        Add("down", 0x28, "Down", "downarrow", "arrowdown");
        Add("printscreen", 0x2C, "Print Screen", "prtsc", "print-screen");
        Add("pause", 0x13, "Pause");
        Add("scrolllock", 0x91, "Scroll Lock", "scroll-lock");
        Add("capslock", 0x14, "Caps Lock", "caps-lock");
        Add("numlock", 0x90, "Num Lock", "num-lock");
        Add("apps", 0x5D, "Menu", "appskey", "menu");

        for (var i = 0; i < 10; i++) Add("numpad" + i, 0x60 + i, "Num " + i, "num" + i, "num-" + i);
        Add("multiply", 0x6A, "Num *");
        Add("add", 0x6B, "Num +");
        Add("subtract", 0x6D, "Num -");
        Add("decimal", 0x6E, "Num .");
        Add("divide", 0x6F, "Num /");
        Add("separator", 0x6C, "Num Separator");

        Add("semicolon", 0xBA, ";", ";");
        Add("equals", 0xBB, "=", "=");
        Add("comma", 0xBC, ",", ",");
        Add("minus", 0xBD, "-", "-");
        Add("period", 0xBE, ".", ".");
        Add("slash", 0xBF, "/", "/");
        Add("backtick", 0xC0, "`", "`", "grave");
        Add("leftbracket", 0xDB, "[", "[");
        Add("backslash", 0xDC, "\\", "\\");
        Add("rightbracket", 0xDD, "]", "]");
        Add("quote", 0xDE, "'", "'");

        byVirtualKey = reverse;
        return lookup;
    }

    /// <summary>
    /// A parsed Hex shortcut binding. Hex chords are "the set of keys held together, in any order and nothing
    /// else", so a collision needs the same modifier set and the same optional non-modifier key, with the
    /// binding's modifier sides overlapping the chord's sides. Hex accepts "any side" modifiers and sided
    /// modifier-only bindings; both are modelled. Unrecognised bindings (mouse buttons, mac-only keys, "none")
    /// never collide.
    /// </summary>
    private readonly struct HexBindingPattern
    {
        private enum SideState
        {
            None,
            Left,
            Right,
            Both,
            Any,
        }

        private readonly SideState _control;
        private readonly SideState _alt;
        private readonly SideState _shift;
        private readonly SideState _win;

        private HexBindingPattern(HotkeyModifiers modifiers, SideState control, SideState alt, SideState shift, SideState win, int keyVirtualKey)
        {
            IsValid = true;
            Modifiers = modifiers;
            _control = control;
            _alt = alt;
            _shift = shift;
            _win = win;
            KeyVirtualKey = keyVirtualKey;
            Display = BuildDisplay(modifiers, control, alt, shift, win, keyVirtualKey);
        }

        public bool IsValid { get; }
        public HotkeyModifiers Modifiers { get; }
        public int KeyVirtualKey { get; }

        /// <summary>Friendly text for this binding, e.g. "Left Alt", "Ctrl + Alt" or "Ctrl + Shift + Space".</summary>
        public string Display { get; }

        private static string BuildDisplay(HotkeyModifiers modifiers, SideState control, SideState alt, SideState shift, SideState win, int keyVirtualKey)
        {
            var parts = new List<string>();
            AppendModifier(parts, modifiers, HotkeyModifiers.Control, control, "Ctrl");
            AppendModifier(parts, modifiers, HotkeyModifiers.Shift, shift, "Shift");
            AppendModifier(parts, modifiers, HotkeyModifiers.Alt, alt, "Alt");
            AppendModifier(parts, modifiers, HotkeyModifiers.Win, win, "Win");
            if (keyVirtualKey != 0 && KeyByVirtualKey.TryGetValue(keyVirtualKey, out var key)) parts.Add(key.Display);
            return string.Join(" + ", parts);
        }

        private static void AppendModifier(List<string> parts, HotkeyModifiers modifiers, HotkeyModifiers flag, SideState side, string name)
        {
            if ((modifiers & flag) == 0) return;
            switch (side)
            {
                case SideState.Left:
                    parts.Add("Left " + name);
                    break;
                case SideState.Right:
                    parts.Add("Right " + name);
                    break;
                case SideState.Both:
                    parts.Add("Left " + name);
                    parts.Add("Right " + name);
                    break;
                default:
                    parts.Add(name);
                    break;
            }
        }

        public static bool TryParse(string? binding, out HexBindingPattern pattern)
        {
            pattern = default;
            var text = (binding ?? string.Empty).Trim();
            if (text.Length == 0 || text.Equals("none", StringComparison.OrdinalIgnoreCase)) return false;
            var parts = text.Split('+', StringSplitOptions.TrimEntries);
            if (parts.Length == 0 || parts.Any(part => part.Length == 0)) return false;

            var modifiers = HotkeyModifiers.None;
            var control = SideState.None;
            var alt = SideState.None;
            var shift = SideState.None;
            var win = SideState.None;
            var keyVirtualKey = 0;

            foreach (var raw in parts)
            {
                var token = CleanToken(raw);
                if (token.Length == 0) return false;
                if (ModifierLookup.TryGetValue(token, out var modifier))
                {
                    modifiers |= modifier.Modifier;
                    switch (modifier.Modifier)
                    {
                        case HotkeyModifiers.Control: control = CombineHexSide(control, modifier.Side); break;
                        case HotkeyModifiers.Alt: alt = CombineHexSide(alt, modifier.Side); break;
                        case HotkeyModifiers.Shift: shift = CombineHexSide(shift, modifier.Side); break;
                        case HotkeyModifiers.Win: win = CombineHexSide(win, modifier.Side); break;
                    }
                    continue;
                }

                if (KeyLookup.TryGetValue(token, out var key))
                {
                    if (keyVirtualKey != 0 && keyVirtualKey != key.VirtualKey) return false;
                    keyVirtualKey = key.VirtualKey;
                    continue;
                }

                return false;
            }

            if (modifiers == HotkeyModifiers.None && keyVirtualKey == 0) return false;
            pattern = new HexBindingPattern(modifiers, control, alt, shift, win, keyVirtualKey);
            return true;
        }

        public bool Overlaps(HotkeyChord chord)
        {
            if (!IsValid || Modifiers != chord.Modifiers) return false;
            if ((KeyVirtualKey != 0) != chord.HasKey) return false;
            if (KeyVirtualKey != 0 && KeyVirtualKey != chord.KeyVirtualKey) return false;
            if ((Modifiers & HotkeyModifiers.Control) != 0 && !SidesOverlap(chord.ControlSide, _control)) return false;
            if ((Modifiers & HotkeyModifiers.Alt) != 0 && !SidesOverlap(chord.AltSide, _alt)) return false;
            if ((Modifiers & HotkeyModifiers.Shift) != 0 && !SidesOverlap(chord.ShiftSide, _shift)) return false;
            if ((Modifiers & HotkeyModifiers.Win) != 0 && !SidesOverlap(chord.WinSide, _win)) return false;
            return true;
        }

        private static SideState CombineHexSide(SideState current, HotkeySide added)
        {
            if (added == HotkeySide.Any) return SideState.Any;
            if (current == SideState.Any) return SideState.Any;
            if (current == SideState.Both) return SideState.Both;
            if (current == SideState.None) return added == HotkeySide.Left ? SideState.Left : SideState.Right;
            var currentIsLeft = current == SideState.Left;
            var addedIsLeft = added == HotkeySide.Left;
            return currentIsLeft == addedIsLeft ? current : SideState.Both;
        }

        private static bool SidesOverlap(HotkeySide chordSide, SideState hexSide)
        {
            if (hexSide == SideState.Any) return true;
            if (chordSide == HotkeySide.Any) return true;
            if (hexSide == SideState.Both) return true;
            return hexSide == SideState.Left ? chordSide == HotkeySide.Left : chordSide == HotkeySide.Right;
        }
    }
}
