using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class HexShortcutBindingTests
{
    private const int LCtrl = 0xA2;
    private const int RCtrl = 0xA3;
    private const int LShift = 0xA0;
    private const int RShift = 0xA1;
    private const int LAlt = 0xA4;
    private const int RAlt = 0xA5;
    private const int LWin = 0x5B;
    private const int RWin = 0x5C;
    private const int Space = 0x20;
    private const int K = 0x4B;
    private const int V = 0x56;
    private const int F8 = 0x77;
    private const int CapsLock = 0x14;

    private static HexShortcutBinding Binding(string text)
    {
        Assert.True(HexShortcutBinding.TryParse(text, out var binding), "Expected a valid Hex binding: " + text);
        return binding!;
    }

    private static HashSet<int> Down(params int[] keys) => keys.ToHashSet();

    [Theory]
    [InlineData("left-option", "Left Alt")]
    [InlineData("right-option", "Right Alt")]
    [InlineData("option", "Alt")]
    [InlineData("control+option", "Ctrl + Alt")]
    [InlineData("option+control", "Ctrl + Alt")]
    [InlineData("left-option+right-option", "Left Alt + Right Alt")]
    [InlineData("control+left-option+right-option", "Ctrl + Left Alt + Right Alt")]
    [InlineData("control+shift+space", "Ctrl + Shift + Space")]
    [InlineData("option+shift+v", "Shift + Alt + V")]
    [InlineData("left-ctrl+shift+space", "Left Ctrl + Shift + Space")]
    [InlineData("control+k", "Ctrl + K")]
    [InlineData("f8", "F8")]
    [InlineData("capslock", "Caps Lock")]
    public void TryParse_ParsesHexSyntaxAndBuildsFriendlyDisplay(string text, string display)
    {
        var binding = Binding(text);
        Assert.Equal(display, binding.Display);
        Assert.Equal(display, HotkeyChord.DescribeHexBinding(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("none")]
    [InlineData("mouse4")]
    [InlineData("fn")]
    [InlineData("control+a+b")]
    [InlineData("control+")]
    [InlineData("control++space")]
    [InlineData("bogus+space")]
    [InlineData("left-option+control+bogus")]
    public void TryParse_RejectsNoneMouseMacAndUnusableBindings(string? text)
    {
        Assert.False(HexShortcutBinding.TryParse(text, out var binding));
        Assert.Null(binding);
    }

    [Theory]
    // Modifier-only Left Alt (Hex's default): only Left Alt alone matches.
    [InlineData("left-option", new[] { LAlt }, true)]
    [InlineData("left-option", new[] { RAlt }, false)]
    [InlineData("left-option", new[] { LAlt, RAlt }, false)]
    [InlineData("left-option", new[] { LCtrl, LAlt }, false)]
    [InlineData("left-option", new[] { LAlt, Space }, false)]
    [InlineData("left-option", new int[0], false)]
    [InlineData("right-option", new[] { RAlt }, true)]
    [InlineData("right-option", new[] { LAlt }, false)]
    [InlineData("right-option", new[] { LAlt, RAlt }, false)]
    // Any-side option accepts one or both Options.
    [InlineData("option", new[] { LAlt }, true)]
    [InlineData("option", new[] { RAlt }, true)]
    [InlineData("option", new[] { LAlt, RAlt }, true)]
    [InlineData("option", new[] { LAlt, Space }, false)]
    [InlineData("option", new[] { LCtrl, LAlt }, false)]
    // Both Options together only matches both together.
    [InlineData("left-option+right-option", new[] { LAlt, RAlt }, true)]
    [InlineData("left-option+right-option", new[] { LAlt }, false)]
    [InlineData("left-option+right-option", new[] { LCtrl, LAlt, RAlt }, false)]
    // Modifier-only Ctrl + Alt (either Alt), the push-to-talk conflict shape.
    [InlineData("control+option", new[] { LCtrl, LAlt }, true)]
    [InlineData("control+option", new[] { RCtrl, RAlt }, true)]
    [InlineData("control+left-option", new[] { LCtrl, LAlt }, true)]
    [InlineData("control+left-option", new[] { LCtrl, RAlt }, false)]
    [InlineData("control+left-option", new[] { LCtrl, LAlt, RAlt }, false)]
    [InlineData("control+left-option", new[] { LCtrl, LAlt, Space }, false)]
    // Chords with a key: exact modifier set, any side accepted for generic modifiers.
    [InlineData("control+shift+space", new[] { LCtrl, LShift, Space }, true)]
    [InlineData("control+shift+space", new[] { RCtrl, RShift, Space }, true)]
    [InlineData("control+shift+space", new[] { LCtrl, RShift, Space }, true)]
    [InlineData("control+shift+space", new[] { LCtrl, LShift, RShift, Space }, true)]
    [InlineData("control+shift+space", new[] { LCtrl, LShift }, false)]
    [InlineData("control+shift+space", new[] { LCtrl, LShift, Space, K }, false)]
    [InlineData("control+shift+space", new[] { LCtrl, LAlt, LShift, Space }, false)]
    [InlineData("control+shift+space", new[] { LCtrl, Space }, false)]
    [InlineData("control+left-shift+space", new[] { LCtrl, LShift, Space }, true)]
    [InlineData("control+left-shift+space", new[] { RCtrl, LShift, Space }, true)]
    [InlineData("control+left-shift+space", new[] { LCtrl, RShift, Space }, false)]
    [InlineData("control+left-shift+space", new[] { LCtrl, LShift, RShift, Space }, false)]
    [InlineData("left-ctrl+right-shift+space", new[] { LCtrl, RShift, Space }, true)]
    [InlineData("left-ctrl+right-shift+space", new[] { RCtrl, RShift, Space }, false)]
    [InlineData("left-ctrl+right-shift+space", new[] { LCtrl, LShift, Space }, false)]
    [InlineData("control+option+v", new[] { LCtrl, LAlt, V }, true)]
    [InlineData("control+option+v", new[] { LCtrl, RAlt, V }, true)]
    [InlineData("control+option+v", new[] { LCtrl, LAlt }, false)]
    [InlineData("control+option+v", new[] { LCtrl, LAlt, V, K }, false)]
    [InlineData("control+k", new[] { LCtrl, K }, true)]
    [InlineData("control+k", new[] { K }, false)]
    [InlineData("control+k", new[] { LCtrl, K, LShift }, false)]
    // Keys alone (F-keys, Caps Lock) still match when nothing else is down.
    [InlineData("f8", new[] { F8 }, true)]
    [InlineData("f8", new[] { F8, Space }, false)]
    [InlineData("f8", new[] { LCtrl, F8 }, false)]
    [InlineData("capslock", new[] { CapsLock }, true)]
    [InlineData("capslock", new[] { CapsLock, K }, false)]
    public void Matches_IsExactAndSideAware(string bindingText, int[] downKeys, bool expected)
    {
        Assert.Equal(expected, Binding(bindingText).Matches(Down(downKeys)));
    }

    [Theory]
    [InlineData("control+shift+space", Space, true)]
    [InlineData("control+shift+space", LCtrl, false)]
    [InlineData("control+shift+space", LShift, false)]
    [InlineData("left-option", LAlt, true)]
    [InlineData("left-option", Space, false)]
    [InlineData("control+left-option", LCtrl, true)]
    [InlineData("control+left-option", LAlt, true)]
    [InlineData("control+left-option", Space, false)]
    [InlineData("f8", F8, true)]
    [InlineData("f8", LCtrl, false)]
    public void CanCompleteOn_KeyChordsCompleteOnTheKey_ModifierOnlyOnAModifier(string bindingText, int virtualKey, bool expected)
    {
        Assert.Equal(expected, Binding(bindingText).CanCompleteOn(virtualKey));
    }

    [Fact]
    public void ChordVirtualKeys_ReturnsThePhysicalKeysThatMakeUpTheHeldChord()
    {
        static int[] Sorted(params int[] keys) => keys.OrderBy(k => k).ToArray();
        Assert.Equal(Sorted(LCtrl, LShift, Space), Binding("control+shift+space").ChordVirtualKeys(Down(LCtrl, LShift, Space)).OrderBy(k => k).ToArray());
        Assert.Equal(Sorted(RCtrl, RShift, Space), Binding("control+shift+space").ChordVirtualKeys(Down(RCtrl, RShift, Space)).OrderBy(k => k).ToArray());
        Assert.Equal(Sorted(LCtrl, RShift, Space), Binding("left-ctrl+right-shift+space").ChordVirtualKeys(Down(LCtrl, RShift, Space)).OrderBy(k => k).ToArray());
        Assert.Equal(new[] { LAlt }, Binding("left-option").ChordVirtualKeys(Down(LAlt)).ToArray());
        Assert.Equal(Sorted(LCtrl, RAlt), Binding("control+option").ChordVirtualKeys(Down(LCtrl, RAlt)).OrderBy(k => k).ToArray());
        Assert.Equal(new[] { F8 }, Binding("f8").ChordVirtualKeys(Down(F8)).ToArray());
        Assert.Empty(Binding("left-option").ChordVirtualKeys(Down(LCtrl, Space)));
    }

    [Theory]
    [InlineData("left-option", true)]
    [InlineData("option", true)]
    [InlineData("control+shift+space", true)]
    [InlineData("f8", true)]
    [InlineData("capslock", true)]
    [InlineData("left-option+right-option", true)]
    [InlineData("k", false)]
    [InlineData("5", false)]
    [InlineData("space", false)]
    [InlineData("semicolon", false)]
    [InlineData("shift+k", true)]
    public void IsHookCompatible_RefusesBareTypingKeysOnly(string text, bool expected)
    {
        Assert.Equal(expected, Binding(text).IsHookCompatible);
    }

    [Fact]
    public void Overlaps_UsesTheSameRulesAsTheExistingConflictCheck()
    {
        // Default Ctrl + Alt (either Alt) overlaps any modifier-only Ctrl+Alt Hex binding, but not Hex's default Left Alt.
        Assert.False(Binding("left-option").Overlaps(HotkeyChord.Default));
        Assert.True(Binding("control+option").Overlaps(HotkeyChord.Default));
        Assert.True(Binding("control+left-option").Overlaps(HotkeyChord.Default));
        Assert.True(Binding("control+right-option").Overlaps(HotkeyChord.Default));
        Assert.True(Binding("control+left-option+right-option").Overlaps(HotkeyChord.Default));
        Assert.False(Binding("control+option+v").Overlaps(HotkeyChord.Default));

        var ptt = HotkeyChord.ParseOrDefault("ctrl+shift+space");
        Assert.True(Binding("control+shift+space").Overlaps(ptt));
        Assert.True(Binding("control+left-shift+space").Overlaps(ptt));
        Assert.False(Binding("control+space").Overlaps(ptt));
        Assert.False(Binding("left-option").Overlaps(ptt));
    }
}
