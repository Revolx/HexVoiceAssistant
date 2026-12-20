using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class HotkeyChordTests
{
    private static HotkeyChord Chord(string text)
    {
        Assert.True(HotkeyChord.TryParse(text, out var chord), "Expected a valid chord: " + text);
        return chord!;
    }

    private static Func<int, bool> Down(params int[] keys)
    {
        var set = keys.ToHashSet();
        return set.Contains;
    }

    [Fact]
    public void Default_IsCtrlPlusAltEitherSide()
    {
        var chord = HotkeyChord.Default;
        Assert.Equal("ctrl+alt", chord.Canonical);
        Assert.Equal("Ctrl + Alt", chord.Display);
        Assert.Equal(HotkeyModifiers.Control | HotkeyModifiers.Alt, chord.Modifiers);
        Assert.Equal(HotkeySide.Any, chord.ControlSide);
        Assert.Equal(HotkeySide.Any, chord.AltSide);
        Assert.False(chord.HasKey);
        Assert.True(chord.IsDefault);
        Assert.Equal(2, chord.KeyCount);
        Assert.Equal("either key", chord.ReleaseSubject);
    }

    [Theory]
    [InlineData("ctrl+alt")]
    [InlineData("ctrl+left-alt")]
    [InlineData("CTRL+LEFT-ALT")]
    [InlineData("Ctrl + Left Alt")]
    [InlineData("control+left-option")]
    [InlineData("left-ctrl+left-alt")]
    [InlineData("ctrl+right-alt")]
    [InlineData("right-ctrl+right-alt")]
    [InlineData("option+control")]
    public void ModifierOnlyCtrlAlt_MigratesToEitherAlt(string input)
    {
        // The 0.23.0 default was ctrl+left-alt. It must migrate to the new recommended Ctrl + Alt (either Alt).
        var chord = Chord(input);
        Assert.Equal("ctrl+alt", chord.Canonical);
        Assert.Equal("Ctrl + Alt", chord.Display);
        Assert.True(chord.IsDefault);
        Assert.Equal(HotkeySide.Any, chord.ControlSide);
        Assert.Equal(HotkeySide.Any, chord.AltSide);
        Assert.Equal("ctrl+alt", HotkeyChord.Normalize(input));
        Assert.Equal("ctrl+alt", Chord(chord.Display).Canonical);
    }

    [Theory]
    [InlineData("ctrl+alt", "ctrl+alt", "Ctrl + Alt")]
    [InlineData("control+option", "ctrl+alt", "Ctrl + Alt")]
    [InlineData("ctrl+left-alt+space", "ctrl+left-alt+space", "Ctrl + Left Alt + Space")]
    [InlineData("alt+left-ctrl+space", "left-ctrl+alt+space", "Left Ctrl + Alt + Space")]
    [InlineData("right-ctrl+right-shift+right-alt+space", "right-ctrl+right-shift+right-alt+space", "Right Ctrl + Right Shift + Right Alt + Space")]
    [InlineData("ctrl+left-shift+f5", "ctrl+left-shift+f5", "Ctrl + Left Shift + F5")]
    [InlineData("ctrl+alt+space", "ctrl+alt+space", "Ctrl + Alt + Space")]
    [InlineData("shift+k", "shift+k", "Shift + K")]
    [InlineData("f8", "f8", "F8")]
    [InlineData("f24", "f24", "F24")]
    [InlineData("shift+f8", "shift+f8", "Shift + F8")]
    [InlineData("ctrl+return", "ctrl+enter", "Ctrl + Enter")]
    [InlineData("ctrl+pgdn", "ctrl+pagedown", "Ctrl + Page Down")]
    [InlineData("ctrl+;", "ctrl+semicolon", "Ctrl + ;")]
    [InlineData("ctrl+d1", "ctrl+1", "Ctrl + 1")]
    [InlineData("ctrl+a", "ctrl+a", "Ctrl + A")]
    [InlineData("ctrl+backspace", "ctrl+backspace", "Ctrl + Backspace")]
    [InlineData("ctrl+right", "ctrl+right", "Ctrl + Right")]
    [InlineData("ctrl+numpad5", "ctrl+numpad5", "Ctrl + Num 5")]
    [InlineData("win+a", "win+a", "Win + A")]
    [InlineData("command+space", "win+space", "Win + Space")]
    [InlineData("ctrl+windows+space", "ctrl+win+space", "Ctrl + Win + Space")]
    public void Parse_NormalizesAliasesOrderCaseAndDisplay(string input, string canonical, string display)
    {
        var chord = Chord(input);
        Assert.Equal(canonical, chord.Canonical);
        Assert.Equal(display, chord.Display);
        Assert.Equal(canonical, HotkeyChord.Normalize(input));
        // The friendly display text can be parsed back to the same chord (round trip).
        Assert.Equal(canonical, Chord(chord.Display).Canonical);
    }

    [Theory]
    [InlineData("k", "ctrl+k", "Ctrl + K", 0x4B)]
    [InlineData("K", "ctrl+k", "Ctrl + K", 0x4B)]
    [InlineData("5", "ctrl+5", "Ctrl + 5", 0x35)]
    [InlineData(";", "ctrl+semicolon", "Ctrl + ;", 0xBA)]
    [InlineData("space", "ctrl+space", "Ctrl + Space", 0x20)]
    [InlineData("enter", "ctrl+enter", "Ctrl + Enter", 0x0D)]
    [InlineData("left", "ctrl+left", "Ctrl + Left", 0x25)]
    [InlineData("numpad5", "ctrl+numpad5", "Ctrl + Num 5", 0x65)]
    public void SingleKeyOnItsOwn_DefaultsToCtrlPlusThatKey(string input, string canonical, string display, int virtualKey)
    {
        // Hex-style entry: a single non-modifier key means Ctrl + that key (like typing "k" in Hex's CLI).
        var chord = Chord(input);
        Assert.Equal(canonical, chord.Canonical);
        Assert.Equal(display, chord.Display);
        Assert.Equal(HotkeyModifiers.Control, chord.Modifiers);
        Assert.Equal(HotkeySide.Any, chord.ControlSide);
        Assert.Equal(virtualKey, chord.KeyVirtualKey);
        Assert.Equal(canonical, HotkeyChord.Normalize(input));
        Assert.Equal(canonical, Chord(chord.Display).Canonical);
    }

    [Fact]
    public void FunctionKeys_StillStandAloneWithoutCtrl()
    {
        // F1-F24 are the exception: alone they stay alone (no implicit Ctrl).
        Assert.Equal("f8", Chord("f8").Canonical);
        Assert.Equal(HotkeyModifiers.None, Chord("f8").Modifiers);
        Assert.Equal("F8", Chord("f8").Display);
        Assert.Equal("f24", Chord("f24").Canonical);
        Assert.Equal("shift+f8", Chord("shift+f8").Canonical);
        Assert.Equal("ctrl+f8", Chord("ctrl+f8").Canonical);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("f8+space")]
    [InlineData("ctrl")]
    [InlineData("alt")]
    [InlineData("shift")]
    [InlineData("option")]
    [InlineData("left-option")]
    [InlineData("ctrl+shift")]
    [InlineData("ctrl+alt+shift")]
    [InlineData("win+alt")]
    [InlineData("left-ctrl")]
    [InlineData("ctrl+a+b")]
    [InlineData("ctrl+shift+space+1")]
    [InlineData("ctrl+f25")]
    [InlineData("ctrl+f0")]
    [InlineData("bogus+space")]
    [InlineData("ctrl+unknown")]
    [InlineData("ctrl+alt+")]
    [InlineData("ctrl++space")]
    public void Parse_RejectsInvalidOrUnsafeChords(string? input)
    {
        Assert.False(HotkeyChord.TryParse(input, out var chord));
        Assert.Null(chord);
        Assert.Equal(HotkeyChord.DefaultCanonical, HotkeyChord.Normalize(input));
    }

    [Theory]
    [InlineData("ctrl+alt", "control+option")]
    [InlineData("ctrl+left-alt", "control+option")]
    [InlineData("ctrl+shift+space", "control+shift+space")]
    [InlineData("ctrl+left-shift+space", "control+shift+space")]
    [InlineData("ctrl+right-alt+space", "control+option+space")]
    [InlineData("left-ctrl+left-alt+space", "control+option+space")]
    [InlineData("ctrl+left-alt+space", "control+option+space")]
    [InlineData("ctrl+alt+space", "control+option+space")]
    [InlineData("ctrl+alt+f8", "control+option+f8")]
    [InlineData("f8", "f8")]
    [InlineData("f24", "f24")]
    [InlineData("left-shift+f8", "shift+f8")]
    [InlineData("ctrl+f8", "control+f8")]
    [InlineData("win+a", "command+a")]
    [InlineData("ctrl+shift+alt+space", "control+shift+option+space")]
    [InlineData("k", "control+k")]
    [InlineData("5", "control+5")]
    [InlineData("space", "control+space")]
    [InlineData(";", "control+semicolon")]
    public void ToHexBinding_UsesHexShortcutSyntax(string input, string expected)
    {
        Assert.Equal(expected, Chord(input).ToHexBinding());
    }

    [Theory]
    [InlineData("ctrl+alt")]
    [InlineData("ctrl+shift+space")]
    [InlineData("ctrl+left-shift+space")]
    [InlineData("ctrl+left-alt+space")]
    [InlineData("ctrl+right-alt+space")]
    [InlineData("ctrl+alt+space")]
    [InlineData("left-shift+f8")]
    [InlineData("ctrl+f8")]
    [InlineData("f8")]
    [InlineData("f18")]
    [InlineData("win+a")]
    [InlineData("ctrl+win+a")]
    [InlineData("k")]
    [InlineData("5")]
    public void ToHexBinding_AlwaysConflictsWithItsOwnChord(string input)
    {
        var chord = Chord(input);
        Assert.True(chord.ConflictsWithHexBinding(chord.ToHexBinding()));
    }

    [Theory]
    // Default Ctrl + Alt (either Alt), against the previous hard-coded behaviour and the new either-side rule.
    [InlineData("ctrl+alt", "control+option", true)]
    [InlineData("ctrl+alt", "control+left-option", true)]
    [InlineData("ctrl+alt", "control+right-option", true)]
    [InlineData("ctrl+alt", "control+left-option+right-option", true)]
    [InlineData("ctrl+alt", "control+option+v", false)]
    [InlineData("ctrl+alt", "control+shift+option", false)]
    [InlineData("ctrl+alt", "left-option", false)]
    [InlineData("ctrl+alt", "option", false)]
    [InlineData("ctrl+alt", "none", false)]
    [InlineData("ctrl+alt", "control+shift", false)]
    // Legacy ctrl+left-alt now migrates to Ctrl + Alt, so right-option also collides.
    [InlineData("ctrl+left-alt", "control+right-option", true)]
    // Chords with a key, including side-specific modifiers.
    [InlineData("ctrl+shift+space", "control+shift+space", true)]
    [InlineData("ctrl+shift+space", "control+space", false)]
    [InlineData("ctrl+shift+space", "control+left-shift+space", true)]
    [InlineData("ctrl+shift+space", "control+alt+shift+space", false)]
    [InlineData("ctrl+left-shift+space", "control+shift+space", true)]
    [InlineData("ctrl+left-shift+space", "control+left-shift+space", true)]
    [InlineData("ctrl+left-shift+space", "control+right-shift+space", false)]
    [InlineData("ctrl+left-alt+space", "control+option+space", true)]
    [InlineData("ctrl+left-alt+space", "control+left-option+space", true)]
    [InlineData("ctrl+left-alt+space", "control+right-option+space", false)]
    [InlineData("ctrl+left-alt+space", "control+option", false)]
    [InlineData("ctrl+right-alt+space", "control+option+space", true)]
    [InlineData("ctrl+right-alt+space", "control+left-option+space", false)]
    [InlineData("ctrl+right-alt+space", "control+right-option+space", true)]
    [InlineData("ctrl+alt+space", "control+left-option+space", true)]
    [InlineData("ctrl+alt+space", "control+right-option+space", true)]
    [InlineData("ctrl+alt+space", "control+option+space", true)]
    [InlineData("alt+space", "option+space", true)]
    [InlineData("alt+space", "left-option+space", true)]
    [InlineData("alt+space", "left-option", false)]
    // Function keys and side-specific modifiers.
    [InlineData("f8", "f8", true)]
    [InlineData("f8", "f9", false)]
    [InlineData("f8", "control+f8", false)]
    [InlineData("f8", "shift+f8", false)]
    [InlineData("f18", "f18", true)]
    [InlineData("f18", "f17", false)]
    [InlineData("ctrl+f8", "control+f8", true)]
    [InlineData("ctrl+f8", "f8", false)]
    [InlineData("ctrl+f8", "control+shift+f8", false)]
    [InlineData("left-shift+f8", "shift+f8", true)]
    [InlineData("left-shift+f8", "left-shift+f8", true)]
    [InlineData("left-shift+f8", "right-shift+f8", false)]
    [InlineData("shift+alt+f8", "option+shift+f8", true)]
    [InlineData("shift+alt+f8", "shift+f8", false)]
    // Single-key entry becomes Ctrl + key in Hex syntax, so it collides with the matching Hex chord.
    [InlineData("k", "control+k", true)]
    [InlineData("k", "control+shift+k", false)]
    [InlineData("k", "k", false)]
    [InlineData("ctrl+k", "control+k", true)]
    [InlineData("shift+k", "shift+k", true)]
    [InlineData("shift+k", "control+shift+k", false)]
    [InlineData("shift+k", "control+k", false)]
    // Modifier-only chords (Ctrl + Alt) and both-sided Hex bindings.
    [InlineData("ctrl+alt", "control+option", true)]
    [InlineData("ctrl+alt", "control+option+space", false)]
    [InlineData("ctrl+alt", "control+shift", false)]
    [InlineData("ctrl+alt+space", "control+option", false)]
    // Windows (command) modifier and unknown Hex/mac-only bindings.
    [InlineData("ctrl+win+a", "control+command+a", true)]
    [InlineData("ctrl+win+a", "control+a", false)]
    [InlineData("win+space", "command+space", true)]
    [InlineData("ctrl+shift+a", "fn+control+shift+a", false)]
    [InlineData("ctrl+shift+a", "mouse4", false)]
    [InlineData("ctrl+shift+a", "control+option+shift+a+b", false)]
    public void ConflictsWithHexBinding_DetectsExactAndOverlappingSides(string chordText, string hexBinding, bool expected)
    {
        var chord = Chord(chordText);
        Assert.Equal(expected, chord.ConflictsWithHexBinding(hexBinding));
        Assert.Equal(expected, HexShortcuts.ConflictsWithPushToTalk(hexBinding, chord));
    }

    [Theory]
    [InlineData("ctrl+alt", new[] { 0xA2, 0xA4 }, true)]
    [InlineData("ctrl+alt", new[] { 0xA3, 0xA4 }, true)]
    [InlineData("ctrl+alt", new[] { 0xA2, 0xA5 }, true)]
    [InlineData("ctrl+alt", new[] { 0xA3, 0xA5 }, true)]
    [InlineData("ctrl+alt", new[] { 0xA2, 0xA4, 0x20 }, true)]
    [InlineData("ctrl+alt", new[] { 0xA4 }, false)]
    [InlineData("ctrl+alt", new[] { 0xA2 }, false)]
    [InlineData("ctrl+alt", new int[0], false)]
    [InlineData("ctrl+shift+space", new[] { 0xA2, 0xA0, 0x20 }, true)]
    [InlineData("ctrl+shift+space", new[] { 0xA3, 0xA1, 0x20 }, true)]
    [InlineData("ctrl+shift+space", new[] { 0xA2, 0x20 }, false)]
    [InlineData("ctrl+shift+space", new[] { 0xA2, 0xA0, 0x41 }, false)]
    [InlineData("ctrl+left-alt+space", new[] { 0xA2, 0xA4, 0x20 }, true)]
    [InlineData("ctrl+left-alt+space", new[] { 0xA2, 0xA5, 0x20 }, false)]
    [InlineData("ctrl+left-alt+space", new[] { 0xA3, 0xA4, 0x20 }, true)]
    [InlineData("ctrl+right-alt+space", new[] { 0xA2, 0xA5, 0x20 }, true)]
    [InlineData("ctrl+right-alt+space", new[] { 0xA2, 0xA4, 0x20 }, false)]
    [InlineData("left-shift+f8", new[] { 0xA0, 0x77 }, true)]
    [InlineData("left-shift+f8", new[] { 0xA1, 0x77 }, false)]
    [InlineData("left-shift+f8", new[] { 0xA0, 0x78 }, false)]
    [InlineData("f8", new[] { 0x77 }, true)]
    [InlineData("f8", new[] { 0x78 }, false)]
    [InlineData("k", new[] { 0xA2, 0x4B }, true)]
    [InlineData("k", new[] { 0xA3, 0x4B }, true)]
    [InlineData("k", new[] { 0x4B }, false)]
    [InlineData("k", new[] { 0xA2, 0x4C }, false)]
    [InlineData("right-ctrl+left-shift+alt+space", new[] { 0xA3, 0xA0, 0xA5, 0x20 }, true)]
    [InlineData("right-ctrl+left-shift+alt+space", new[] { 0xA2, 0xA0, 0xA5, 0x20 }, false)]
    public void IsHeld_ChecksEveryRequiredKeyIncludingSides(string chordText, int[] downKeys, bool expected)
    {
        Assert.Equal(expected, Chord(chordText).IsHeld(Down(downKeys)));
    }

    [Fact]
    public void IsHeld_RejectsNullDelegate()
    {
        Assert.Throws<ArgumentNullException>(() => HotkeyChord.Default.IsHeld(null!));
    }

    [Fact]
    public void TryCreate_BuildsChordsFromCapturedKeyData()
    {
        Assert.True(HotkeyChord.TryCreate(HotkeyModifiers.Control, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, 0x20, out var ctrlSpace, out var error));
        Assert.Null(error);
        Assert.Equal("ctrl+space", ctrlSpace!.Canonical);
        Assert.Equal("Ctrl + Space", ctrlSpace.Display);

        Assert.True(HotkeyChord.TryCreate(
            HotkeyModifiers.Control | HotkeyModifiers.Alt, HotkeySide.Any, HotkeySide.Left, HotkeySide.Any, HotkeySide.Any, 0x20,
            out var ctrlLeftAltSpace, out error));
        Assert.Null(error);
        Assert.Equal("ctrl+left-alt+space", ctrlLeftAltSpace!.Canonical);

        Assert.True(HotkeyChord.TryCreate(HotkeyModifiers.None, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, 0x77, out var f8, out error));
        Assert.Null(error);
        Assert.Equal("f8", f8!.Canonical);

        // Ctrl + Alt is the modifier-only default and always uses either Alt, even if a side was passed.
        Assert.True(HotkeyChord.TryCreate(HotkeyModifiers.Control | HotkeyModifiers.Alt, HotkeySide.Left, HotkeySide.Left, HotkeySide.Any, HotkeySide.Any, 0, out var modifierOnly, out error));
        Assert.Null(error);
        Assert.Equal("ctrl+alt", modifierOnly!.Canonical);
        Assert.Equal(HotkeySide.Any, modifierOnly.AltSide);

        Assert.True(HotkeyChord.TryCreate(
            HotkeyModifiers.Control | HotkeyModifiers.Shift | HotkeyModifiers.Alt | HotkeyModifiers.Win,
            HotkeySide.Any, HotkeySide.Left, HotkeySide.Left, HotkeySide.Right, 0x41, out var big, out error));
        Assert.Null(error);
        Assert.Equal("ctrl+left-shift+left-alt+right-win+a", big!.Canonical);
        Assert.Equal("Ctrl + Left Shift + Left Alt + Right Win + A", big.Display);
    }

    [Fact]
    public void TryCreate_BareKey_DefaultsToCtrlAndKeepsFunctionKeysAlone()
    {
        Assert.True(HotkeyChord.TryCreate(HotkeyModifiers.None, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, 0x4B, out var k, out var error));
        Assert.Null(error);
        Assert.Equal("ctrl+k", k!.Canonical);
        Assert.Equal("Ctrl + K", k.Display);
        Assert.Equal(HotkeyModifiers.Control, k.Modifiers);

        Assert.True(HotkeyChord.TryCreate(HotkeyModifiers.None, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, 0x35, out var five, out error));
        Assert.Equal("ctrl+5", five!.Canonical);

        Assert.True(HotkeyChord.TryCreate(HotkeyModifiers.None, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, 0x20, out var space, out error));
        Assert.Equal("ctrl+space", space!.Canonical);

        Assert.True(HotkeyChord.TryCreate(HotkeyModifiers.None, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, 0x77, out var f8, out error));
        Assert.Equal("f8", f8!.Canonical);
        Assert.Equal(HotkeyModifiers.None, f8.Modifiers);

        Assert.True(HotkeyChord.TryCreate(HotkeyModifiers.Shift, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, 0x4B, out var shiftK, out error));
        Assert.Equal("shift+k", shiftK!.Canonical);
    }

    [Fact]
    public void TryCreate_RejectsInvalidCapturesWithAFriendlyError()
    {
        Assert.False(HotkeyChord.TryCreate(HotkeyModifiers.Alt, HotkeySide.Any, HotkeySide.Left, HotkeySide.Any, HotkeySide.Any, 0, out var altOnly, out var error));
        Assert.Null(altOnly);
        Assert.Contains("another key", error, StringComparison.OrdinalIgnoreCase);

        Assert.False(HotkeyChord.TryCreate(HotkeyModifiers.Control | HotkeyModifiers.Shift, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, 0, out var ctrlShift, out error));
        Assert.Null(ctrlShift);

        Assert.False(HotkeyChord.TryCreate(HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, 0, out var threeModifiers, out error));
        Assert.Null(threeModifiers);

        Assert.False(HotkeyChord.TryCreate(HotkeyModifiers.Control, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, 0xE8, out var unknown, out error));
        Assert.Null(unknown);
        Assert.Contains("can't be used", error);

        Assert.False(HotkeyChord.TryCreate(HotkeyModifiers.None, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, 0, out var empty, out _));
        Assert.Null(empty);
    }

    [Theory]
    [InlineData("ctrl+alt", "Ctrl + Alt")]
    [InlineData("ctrl+shift+space", "Ctrl + Shift")]
    [InlineData("ctrl+left-alt+space", "Ctrl + Left Alt")]
    [InlineData("ctrl+left-shift+right-alt+win+a", "Ctrl + Left Shift + Right Alt + Win")]
    public void FormatModifiers_MatchesChordDisplayPrefix(string chordText, string expected)
    {
        var chord = Chord(chordText);
        Assert.Equal(expected, HotkeyChord.FormatModifiers(chord.Modifiers, chord.ControlSide, chord.AltSide, chord.ShiftSide, chord.WinSide));
    }

    [Theory]
    [InlineData("f8", "the key")]
    [InlineData("ctrl+space", "either key")]
    [InlineData("ctrl+alt", "either key")]
    [InlineData("k", "either key")]
    [InlineData("ctrl+shift+space", "any key")]
    [InlineData("ctrl+shift+alt+space", "any key")]
    public void ReleaseSubject_MatchesHowManyKeysAreHeld(string chordText, string expected)
    {
        Assert.Equal(expected, Chord(chordText).ReleaseSubject);
    }

    [Theory]
    [InlineData(null, "Off")]
    [InlineData("", "Off")]
    [InlineData("none", "Off")]
    [InlineData("left-option", "Left Alt")]
    [InlineData("right-option", "Right Alt")]
    [InlineData("option", "Alt")]
    [InlineData("control+option", "Ctrl + Alt")]
    [InlineData("control+shift+space", "Ctrl + Shift + Space")]
    [InlineData("control+left-option+space", "Ctrl + Left Alt + Space")]
    [InlineData("control+left-option+right-option", "Ctrl + Left Alt + Right Alt")]
    [InlineData("f8", "F8")]
    [InlineData("option+shift+v", "Shift + Alt + V")]
    [InlineData("mouse4", "mouse4")]
    public void DescribeHexBinding_FormatsHexShortcutsForTheSettingsCard(string? binding, string expected)
    {
        Assert.Equal(expected, HotkeyChord.DescribeHexBinding(binding));
    }

    [Fact]
    public void DescribeHexBinding_IsSafeForTheDefaultAndUnknownInput()
    {
        Assert.Equal("Left Alt", HotkeyChord.DescribeHexBinding(HexShortcuts.DefaultDictationBinding));
        Assert.Equal("Off", HotkeyChord.DescribeHexBinding("   "));
        Assert.Equal("fn", HotkeyChord.DescribeHexBinding("fn"));
    }

    [Fact]
    public void KeyDisplay_CoversFunctionKeysAndCommonKeys()
    {
        Assert.True(HotkeyChord.TryGetKeyDisplay(0x77, out var f8));
        Assert.Equal("F8", f8);
        Assert.True(HotkeyChord.TryGetKeyDisplay(0x20, out var space));
        Assert.Equal("Space", space);
        Assert.False(HotkeyChord.TryGetKeyDisplay(0xE8, out _));
    }
}
