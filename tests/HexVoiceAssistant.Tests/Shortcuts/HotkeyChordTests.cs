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
    public void Default_IsCtrlAnyPlusLeftAlt()
    {
        var chord = HotkeyChord.Default;
        Assert.Equal("ctrl+left-alt", chord.Canonical);
        Assert.Equal("Ctrl + Left Alt", chord.Display);
        Assert.Equal(HotkeyModifiers.Control | HotkeyModifiers.Alt, chord.Modifiers);
        Assert.Equal(HotkeySide.Any, chord.ControlSide);
        Assert.Equal(HotkeySide.Left, chord.AltSide);
        Assert.False(chord.HasKey);
        Assert.True(chord.IsDefault);
        Assert.Equal(2, chord.KeyCount);
        Assert.Equal("either key", chord.ReleaseSubject);
    }

    [Theory]
    [InlineData("ctrl+left-alt", "ctrl+left-alt", "Ctrl + Left Alt")]
    [InlineData("CTRL+LEFT-ALT", "ctrl+left-alt", "Ctrl + Left Alt")]
    [InlineData("Ctrl + Left Alt", "ctrl+left-alt", "Ctrl + Left Alt")]
    [InlineData("control+option", "ctrl+alt", "Ctrl + Alt")]
    [InlineData("option+control", "ctrl+alt", "Ctrl + Alt")]
    [InlineData("control+left-option", "ctrl+left-alt", "Ctrl + Left Alt")]
    [InlineData("left-ctrl+left-alt", "left-ctrl+left-alt", "Left Ctrl + Left Alt")]
    [InlineData("ctrl+alt", "ctrl+alt", "Ctrl + Alt")]
    [InlineData("ctrl+shift+space", "ctrl+shift+space", "Ctrl + Shift + Space")]
    [InlineData(" Shift + Ctrl + Space ", "ctrl+shift+space", "Ctrl + Shift + Space")]
    [InlineData("ctrl+left-alt+space", "ctrl+left-alt+space", "Ctrl + Left Alt + Space")]
    [InlineData("alt+left-ctrl+space", "left-ctrl+alt+space", "Left Ctrl + Alt + Space")]
    [InlineData("right-ctrl+right-shift+right-alt+space", "right-ctrl+right-shift+right-alt+space", "Right Ctrl + Right Shift + Right Alt + Space")]
    [InlineData("ctrl+left-shift+f5", "ctrl+left-shift+f5", "Ctrl + Left Shift + F5")]
    [InlineData("ctrl+alt+space", "ctrl+alt+space", "Ctrl + Alt + Space")]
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
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a")]
    [InlineData("space")]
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
    public void Parse_RejectsInvalidOrUnsafeChords(string? input)
    {
        Assert.False(HotkeyChord.TryParse(input, out var chord));
        Assert.Null(chord);
        Assert.Equal(HotkeyChord.DefaultCanonical, HotkeyChord.Normalize(input));
    }

    [Theory]
    [InlineData("ctrl+left-alt", "control+left-option")]
    [InlineData("ctrl+alt", "control+option")]
    [InlineData("left-ctrl+left-alt", "left-control+left-option")]
    [InlineData("ctrl+shift+space", "control+shift+space")]
    [InlineData("ctrl+left-shift+space", "control+shift+space")]
    [InlineData("ctrl+right-alt+space", "control+option+space")]
    [InlineData("left-ctrl+left-alt+space", "control+option+space")]
    [InlineData("ctrl+alt+space", "control+option+space")]
    [InlineData("ctrl+alt+f8", "control+option+f8")]
    [InlineData("f8", "f8")]
    [InlineData("f24", "f24")]
    [InlineData("left-shift+f8", "shift+f8")]
    [InlineData("ctrl+f8", "control+f8")]
    [InlineData("win+a", "command+a")]
    [InlineData("ctrl+shift+alt+space", "control+shift+option+space")]
    public void ToHexBinding_UsesHexShortcutSyntax(string input, string expected)
    {
        Assert.Equal(expected, Chord(input).ToHexBinding());
    }

    [Theory]
    [InlineData("ctrl+left-alt")]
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
    public void ToHexBinding_AlwaysConflictsWithItsOwnChord(string input)
    {
        var chord = Chord(input);
        Assert.True(chord.ConflictsWithHexBinding(chord.ToHexBinding()));
    }

    [Theory]
    // Default Ctrl(any) + Left Alt, against the previous hard-coded behaviour.
    [InlineData("ctrl+left-alt", "control+option", true)]
    [InlineData("ctrl+left-alt", "control+left-option", true)]
    [InlineData("ctrl+left-alt", "control+alt", true)]
    [InlineData("ctrl+left-alt", "control+right-option", false)]
    [InlineData("ctrl+left-alt", "control+option+v", false)]
    [InlineData("ctrl+left-alt", "control+shift+option", false)]
    [InlineData("ctrl+left-alt", "left-option", false)]
    [InlineData("ctrl+left-alt", "option", false)]
    [InlineData("ctrl+left-alt", "none", false)]
    // Chosen chords with a key.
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
    // Modifier-only chords (the default family) and both-sided Hex bindings.
    [InlineData("ctrl+alt", "control+option", true)]
    [InlineData("ctrl+alt", "control+left-option", true)]
    [InlineData("ctrl+alt", "control+right-option", true)]
    [InlineData("ctrl+alt", "control+option+v", false)]
    [InlineData("ctrl+alt", "control+left-option+right-option", true)]
    [InlineData("ctrl+left-alt", "control+left-option+right-option", true)]
    [InlineData("ctrl+right-alt", "control+left-option+right-option", true)]
    [InlineData("ctrl+alt", "control+option+space", false)]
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
    [InlineData("ctrl+left-alt", new[] { 0xA2, 0xA4 }, true)]
    [InlineData("ctrl+left-alt", new[] { 0xA3, 0xA4 }, true)]
    [InlineData("ctrl+left-alt", new[] { 0xA2, 0xA5 }, false)]
    [InlineData("ctrl+left-alt", new[] { 0xA2, 0xA4, 0x20 }, true)]
    [InlineData("ctrl+left-alt", new[] { 0xA4 }, false)]
    [InlineData("ctrl+left-alt", new[] { 0xA2 }, false)]
    [InlineData("ctrl+left-alt", new int[0], false)]
    [InlineData("ctrl+alt", new[] { 0xA3, 0xA5 }, true)]
    [InlineData("ctrl+shift+space", new[] { 0xA2, 0xA0, 0x20 }, true)]
    [InlineData("ctrl+shift+space", new[] { 0xA3, 0xA1, 0x20 }, true)]
    [InlineData("ctrl+shift+space", new[] { 0xA2, 0x20 }, false)]
    [InlineData("ctrl+shift+space", new[] { 0xA2, 0xA0, 0x41 }, false)]
    [InlineData("ctrl+left-alt+space", new[] { 0xA2, 0xA4, 0x20 }, true)]
    [InlineData("ctrl+left-alt+space", new[] { 0xA2, 0xA5, 0x20 }, false)]
    [InlineData("ctrl+right-alt+space", new[] { 0xA2, 0xA5, 0x20 }, true)]
    [InlineData("ctrl+right-alt+space", new[] { 0xA2, 0xA4, 0x20 }, false)]
    [InlineData("left-shift+f8", new[] { 0xA0, 0x77 }, true)]
    [InlineData("left-shift+f8", new[] { 0xA1, 0x77 }, false)]
    [InlineData("left-shift+f8", new[] { 0xA0, 0x78 }, false)]
    [InlineData("f8", new[] { 0x77 }, true)]
    [InlineData("f8", new[] { 0x78 }, false)]
    [InlineData("ctrl+alt", new[] { 0xA2 }, false)]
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

        Assert.True(HotkeyChord.TryCreate(HotkeyModifiers.Control | HotkeyModifiers.Alt, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, 0, out var modifierOnly, out error));
        Assert.Null(error);
        Assert.Equal("ctrl+alt", modifierOnly!.Canonical);

        Assert.True(HotkeyChord.TryCreate(
            HotkeyModifiers.Control | HotkeyModifiers.Shift | HotkeyModifiers.Alt | HotkeyModifiers.Win,
            HotkeySide.Any, HotkeySide.Left, HotkeySide.Left, HotkeySide.Right, 0x41, out var big, out error));
        Assert.Null(error);
        Assert.Equal("ctrl+left-shift+left-alt+right-win+a", big!.Canonical);
        Assert.Equal("Ctrl + Left Shift + Left Alt + Right Win + A", big.Display);
    }

    [Fact]
    public void TryCreate_RejectsInvalidCapturesWithAFriendlyError()
    {
        Assert.False(HotkeyChord.TryCreate(HotkeyModifiers.None, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, HotkeySide.Any, 0x20, out var noModifier, out var error));
        Assert.Null(noModifier);
        Assert.Contains("modifier", error, StringComparison.OrdinalIgnoreCase);

        Assert.False(HotkeyChord.TryCreate(HotkeyModifiers.Alt, HotkeySide.Any, HotkeySide.Left, HotkeySide.Any, HotkeySide.Any, 0, out var altOnly, out error));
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
    [InlineData("ctrl+left-alt", "Ctrl + Left Alt")]
    [InlineData("ctrl+shift+space", "Ctrl + Shift")]
    [InlineData("ctrl+left-shift+right-alt+win+a", "Ctrl + Left Shift + Right Alt + Win")]
    public void FormatModifiers_MatchesChordDisplayPrefix(string chordText, string expected)
    {
        var chord = Chord(chordText);
        Assert.Equal(expected, HotkeyChord.FormatModifiers(chord.Modifiers, chord.ControlSide, chord.AltSide, chord.ShiftSide, chord.WinSide));
    }

    [Theory]
    [InlineData("f8", "the key")]
    [InlineData("ctrl+space", "either key")]
    [InlineData("ctrl+left-alt", "either key")]
    [InlineData("ctrl+shift+space", "any key")]
    [InlineData("ctrl+shift+alt+space", "any key")]
    public void ReleaseSubject_MatchesHowManyKeysAreHeld(string chordText, string expected)
    {
        Assert.Equal(expected, Chord(chordText).ReleaseSubject);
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
