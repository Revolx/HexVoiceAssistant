using System.Drawing;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class OverlayAndShortcutTests
{
    [Theory]
    [InlineData(null, OverlayPosition.BottomRight)]
    [InlineData("", OverlayPosition.BottomRight)]
    [InlineData("TopLeft", OverlayPosition.TopLeft)]
    [InlineData("top-left", OverlayPosition.TopLeft)]
    [InlineData("top left", OverlayPosition.TopLeft)]
    [InlineData("TopMiddle", OverlayPosition.TopMiddle)]
    [InlineData("top-center", OverlayPosition.TopMiddle)]
    [InlineData("TopRight", OverlayPosition.TopRight)]
    [InlineData("bottom left", OverlayPosition.BottomLeft)]
    [InlineData("bottommiddle", OverlayPosition.BottomMiddle)]
    [InlineData("Bottom Center", OverlayPosition.BottomMiddle)]
    [InlineData("bottom-right", OverlayPosition.BottomRight)]
    [InlineData("somewhere-else", OverlayPosition.BottomRight)]
    public void OverlayPosition_NormalizesAllSixPositionsAndFallsBack(string? input, string expected)
    {
        Assert.Equal(expected, OverlayPosition.Normalize(input));
    }

    [Fact]
    public void OverlayPosition_LabelsMatchTheSixChoices()
    {
        Assert.Equal(new[] { "Top left", "Top middle", "Top right", "Bottom left", "Bottom middle", "Bottom right" }, OverlayPosition.Labels);
        Assert.Equal(6, OverlayPosition.All.Length);
        Assert.Equal("Top middle", OverlayPosition.DisplayName("topmiddle"));
        Assert.Equal("Bottom right", OverlayPosition.DisplayName("nonsense"));
    }

    [Fact]
    public void OverlayPosition_ComputesSixWorkingAreaPointsWithMargin()
    {
        var area = new Rectangle(0, 0, 1920, 1080);
        var size = new Size(88, 40);
        Assert.Equal(new Point(24, 24), OverlayPosition.Compute(area, size, 1f, OverlayPosition.TopLeft));
        Assert.Equal(new Point(916, 24), OverlayPosition.Compute(area, size, 1f, OverlayPosition.TopMiddle));
        Assert.Equal(new Point(1808, 24), OverlayPosition.Compute(area, size, 1f, OverlayPosition.TopRight));
        Assert.Equal(new Point(24, 1016), OverlayPosition.Compute(area, size, 1f, OverlayPosition.BottomLeft));
        Assert.Equal(new Point(916, 1016), OverlayPosition.Compute(area, size, 1f, OverlayPosition.BottomMiddle));
        Assert.Equal(new Point(1808, 1016), OverlayPosition.Compute(area, size, 1f, OverlayPosition.BottomRight));
        Assert.Equal(new Point(36, 36), OverlayPosition.Compute(area, size, 1.5f, OverlayPosition.TopLeft));
        // Taskbar/offset working areas are relative to the area origin.
        var offset = new Rectangle(100, 50, 800, 600);
        Assert.Equal(new Point(124, 74), OverlayPosition.Compute(offset, size, 1f, OverlayPosition.TopLeft));
        Assert.Equal(new Point(788, 586), OverlayPosition.Compute(offset, size, 1f, OverlayPosition.BottomRight));
        // A working area smaller than the pill clamps inside the area.
        var tiny = new Rectangle(10, 20, 60, 30);
        Assert.Equal(new Point(10, 20), OverlayPosition.Compute(tiny, size, 1f, OverlayPosition.TopLeft));
        Assert.Equal(new Point(10, 20), OverlayPosition.Compute(tiny, size, 1f, OverlayPosition.BottomRight));
    }

    [Theory]
    [InlineData("control+option", true)]
    [InlineData("option+control", true)]
    [InlineData("left-option+control", true)]
    [InlineData("control+left-option", true)]
    [InlineData("control+alt", true)]
    [InlineData("control+left-alt", true)]
    [InlineData("ctrl+alt", true)]
    [InlineData("left-option", false)]
    [InlineData("option", false)]
    [InlineData("left-option+v", false)]
    [InlineData("control+shift+option", false)]
    [InlineData("control+left-option+right-option", true)]
    [InlineData("control+right-option", true)]
    [InlineData("control+option+v", false)]
    [InlineData("f18", false)]
    [InlineData("none", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void HexShortcuts_DefaultCtrlAltDetectsEitherAltCollisions(string? binding, bool conflict)
    {
        Assert.Equal(conflict, HexShortcuts.ConflictsWithPushToTalk(binding));
    }

    [Fact]
    public void HexShortcuts_ParseHotkeyReadsJsonPlainAndNone()
    {
        Assert.Equal("left-option", HexShortcuts.ParseHotkey("{\"version\":6,\"settings\":[{\"key\":\"dictation_hotkey\",\"value\":\"left-option\"}]}"));
        Assert.Equal("control+option", HexShortcuts.ParseHotkey("{\"settings\":[{\"key\":\"paste_last_hotkey\",\"value\":\"control+option\"}]}"));
        Assert.Null(HexShortcuts.ParseHotkey("{\"settings\":[{\"key\":\"paste_last_hotkey\",\"value\":null}]}"));
        Assert.Null(HexShortcuts.ParseHotkey("none"));
        Assert.Null(HexShortcuts.ParseHotkey(""));
        Assert.Equal("f18", HexShortcuts.ParseHotkey("f18"));
    }

    [Fact]
    public void HexShortcuts_FindConflictsMovesDictationToSafeKeyAndTurnsOptionalCollisionsOff()
    {
        var bindings = new Dictionary<string, string?>
        {
            [HexShortcuts.DictationKey] = "control+option",
            [HexShortcuts.RawKey] = null,
            [HexShortcuts.SecondKey] = "control+left-option",
            [HexShortcuts.TerminalKey] = null,
            [HexShortcuts.PasteLastKey] = "control+option+v",
        };
        var conflicts = HexShortcuts.FindConflicts(bindings);
        Assert.Equal(2, conflicts.Count);
        var dictation = conflicts.Single(conflict => conflict.Key == HexShortcuts.DictationKey);
        Assert.NotEqual("control+option", dictation.Replacement);
        Assert.False(HexShortcuts.ConflictsWithPushToTalk(dictation.Replacement));
        Assert.True(dictation.Replacement!.StartsWith("f", StringComparison.Ordinal));
        var second = conflicts.Single(conflict => conflict.Key == HexShortcuts.SecondKey);
        Assert.Null(second.Replacement);

        var defaults = new Dictionary<string, string?>
        {
            [HexShortcuts.DictationKey] = "left-option",
            [HexShortcuts.PasteLastKey] = "control+option+v",
        };
        Assert.Empty(HexShortcuts.FindConflicts(defaults));
    }

    [Fact]
    public void HexShortcuts_PasteLastCollisionIsAlsoDetected()
    {
        var all = new Dictionary<string, string?>
        {
            [HexShortcuts.DictationKey] = "f18",
            [HexShortcuts.RawKey] = "control+option",
            [HexShortcuts.SecondKey] = null,
            [HexShortcuts.TerminalKey] = "control+alt",
            [HexShortcuts.PasteLastKey] = "control+option",
        };
        var keys = HexShortcuts.FindConflicts(all).Select(conflict => conflict.Key).ToArray();
        Assert.Equal(new[] { HexShortcuts.RawKey, HexShortcuts.TerminalKey, HexShortcuts.PasteLastKey }, keys);
    }
}
