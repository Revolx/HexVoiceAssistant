using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SmartActionValuesTests
{
    private const string Hex = SmartActionCatalog.HexAppId;
    private const string Op = SmartActionCatalog.OpAutoClickerAppId;

    private static SmartSettingDefinition S(string appId, string id) => SmartActionCatalog.GetSetting(appId, id)!;

    private static string Parse(string appId, string id, string raw)
    {
        var setting = S(appId, id);
        Assert.True(SmartActionValues.TryParse(setting, raw, out var canonical, out var error), "expected valid, got: " + error);
        Assert.True(SmartActionValues.IsValidCanonical(setting, canonical));
        return canonical;
    }

    private static void Reject(string appId, string id, string? raw)
    {
        var setting = S(appId, id);
        Assert.False(SmartActionValues.TryParse(setting, raw, out _, out var error), "\"" + raw + "\" should be rejected for " + id);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Theory]
    [InlineData("System", "System")]
    [InlineData("Light", "Light")]
    [InlineData("Dark", "Dark")]
    [InlineData("Midnight", "Midnight")]
    [InlineData("Ocean", "Ocean")]
    [InlineData("Forest", "Forest")]
    [InlineData("Blossom", "Blossom")]
    [InlineData("light", "Light")]
    [InlineData("DARK", "Dark")]
    [InlineData("dark mode", "Dark")]
    [InlineData("light mode", "Light")]
    [InlineData("dark theme", "Dark")]
    [InlineData("light theme", "Light")]
    [InlineData("system mode", "System")]
    [InlineData("follow windows", "System")]
    [InlineData("follow system", "System")]
    [InlineData("auto", "System")]
    [InlineData("midnight mode", "Midnight")]
    [InlineData("ocean theme", "Ocean")]
    [InlineData("forest theme", "Forest")]
    [InlineData("blossom theme", "Blossom")]
    [InlineData("the dark mode", "Dark")]
    [InlineData(" Dark Mode ", "Dark")]
    public void Theme_ChoicesAndAliases(string raw, string expected)
    {
        Assert.Equal(expected, Parse(Hex, "theme", raw));
    }

    [Theory]
    [InlineData("Custom")]
    [InlineData("custom theme")]
    [InlineData("purple")]
    [InlineData("darkish")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("123")]
    [InlineData("on")]
    public void Theme_RejectsUnknownChoices(string raw)
    {
        Reject(Hex, "theme", raw);
    }

    [Theory]
    [InlineData("on", "true")]
    [InlineData("ON", "true")]
    [InlineData("enable", "true")]
    [InlineData("enabled", "true")]
    [InlineData("true", "true")]
    [InlineData("yes", "true")]
    [InlineData("off", "false")]
    [InlineData("OFF", "false")]
    [InlineData("disable", "false")]
    [InlineData("disabled", "false")]
    [InlineData("false", "false")]
    [InlineData("no", "false")]
    [InlineData("  off  ", "false")]
    public void Boolean_AcceptedValuesCanonicalise(string raw, string expected)
    {
        foreach (var id in new[] { "minimize_to_tray", "start_assistant_on_launch", "check_for_updates_on_launch", "compact_volume_bubble" })
            Assert.Equal(expected, Parse(Hex, id, raw));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("0")]
    [InlineData("maybe")]
    [InlineData("on off")]
    [InlineData("")]
    [InlineData("toggle")]
    [InlineData("300")]
    public void Boolean_RejectsNonBooleanValues(string raw)
    {
        Reject(Hex, "minimize_to_tray", raw);
    }

    [Theory]
    [InlineData("click_interval_ms", "0", "0")]
    [InlineData("click_interval_ms", "300", "300")]
    [InlineData("click_interval_ms", "999", "999")]
    [InlineData("click_interval_ms", "300 ms", "300")]
    [InlineData("click_interval_ms", "300ms", "300")]
    [InlineData("click_interval_ms", "300 milliseconds", "300")]
    [InlineData("click_interval_ms", "300 millisecond", "300")]
    [InlineData("click_interval_ms", "300 milli seconds", "300")]
    [InlineData("click_interval_ms", "0300", "300")]
    [InlineData("click_interval_ms", " 300 MS ", "300")]
    [InlineData("random_offset_ms", "40", "40")]
    [InlineData("random_offset_ms", "0 ms", "0")]
    [InlineData("random_offset_ms", "999 milliseconds", "999")]
    [InlineData("repeat_count", "1", "1")]
    [InlineData("repeat_count", "1,000", "1000")]
    [InlineData("repeat_count", "999999", "999999")]
    [InlineData("cursor_x", "0", "0")]
    [InlineData("cursor_x", "12345", "12345")]
    [InlineData("cursor_x", "99,999", "99999")]
    [InlineData("cursor_y", "42", "42")]
    public void OpIntegers_AcceptedAndCanonicalised(string id, string raw, string expected)
    {
        Assert.Equal(expected, Parse(Op, id, raw));
    }

    [Theory]
    [InlineData("click_interval_ms", "1000")]
    [InlineData("click_interval_ms", "-1")]
    [InlineData("click_interval_ms", "1.5")]
    [InlineData("click_interval_ms", "300 seconds")]
    [InlineData("click_interval_ms", "three hundred")]
    [InlineData("click_interval_ms", "300 ms extra")]
    [InlineData("random_offset_ms", "1000")]
    [InlineData("random_offset_ms", "-1")]
    [InlineData("random_offset_ms", "abc")]
    [InlineData("repeat_count", "0")]
    [InlineData("repeat_count", "1000000")]
    [InlineData("repeat_count", "5 ms")]
    [InlineData("repeat_count", "five")]
    [InlineData("cursor_x", "100000")]
    [InlineData("cursor_x", "-1")]
    [InlineData("cursor_x", "5 ms")]
    [InlineData("cursor_y", "100000")]
    [InlineData("cursor_y", "1,00")]
    [InlineData("cursor_y", "")]
    public void OpIntegers_Rejected(string id, string raw)
    {
        Reject(Op, id, raw);
    }

    [Theory]
    [InlineData("250", "250")]
    [InlineData("500", "500")]
    [InlineData("750", "750")]
    [InlineData("1000", "1000")]
    [InlineData("1,000", "1000")]
    [InlineData("10,000", "10000")]
    [InlineData("10000 ms", "10000")]
    [InlineData("1000 milliseconds", "1000")]
    [InlineData("500ms", "500")]
    [InlineData("250 ms", "250")]
    public void SilenceGrace_ValidValues(string raw, string expected)
    {
        Assert.Equal(expected, Parse(Hex, "silence_grace_ms", raw));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("249")]
    [InlineData("300")]
    [InlineData("10001")]
    [InlineData("1375")]
    [InlineData("-250")]
    [InlineData("1000 seconds")]
    [InlineData("half a second")]
    [InlineData("")]
    public void SilenceGrace_RejectsInvalidValues(string raw)
    {
        Reject(Hex, "silence_grace_ms", raw);
    }

    [Theory]
    [InlineData("mouse_button", "Left", "Left")]
    [InlineData("mouse_button", "left", "Left")]
    [InlineData("mouse_button", "RIGHT", "Right")]
    [InlineData("mouse_button", "middle", "Middle")]
    [InlineData("mouse_button", "left button", "Left")]
    [InlineData("mouse_button", "right click", "Right")]
    [InlineData("mouse_button", "middle mouse button", "Middle")]
    [InlineData("mouse_button", "left mouse", "Left")]
    [InlineData("mouse_button", "wheel", "Middle")]
    [InlineData("click_type", "Single", "Single")]
    [InlineData("click_type", "single", "Single")]
    [InlineData("click_type", "double", "Double")]
    [InlineData("click_type", "double click", "Double")]
    [InlineData("click_type", "single click", "Single")]
    [InlineData("click_type", "one click", "Single")]
    [InlineData("click_type", "two clicks", "Double")]
    [InlineData("click_type", "DOUBLE CLICK", "Double")]
    [InlineData("click_type", "the double click", "Double")]
    public void OpChoices_AcceptedAndCanonicalised(string id, string raw, string expected)
    {
        Assert.Equal(expected, Parse(Op, id, raw));
    }

    [Theory]
    [InlineData("mouse_button", "purple")]
    [InlineData("mouse_button", "4")]
    [InlineData("mouse_button", "left right")]
    [InlineData("mouse_button", "")]
    [InlineData("click_type", "triple")]
    [InlineData("click_type", "2")]
    [InlineData("click_type", "")]
    public void OpChoices_Rejected(string id, string raw)
    {
        Reject(Op, id, raw);
    }

    [Fact]
    public void Format_ShowsUnitsAndReadableValues()
    {
        var click = S(Op, "click_interval_ms");
        Assert.Equal("300 ms", SmartActionValues.Format(click, "300"));
        Assert.Equal("1,000 ms", SmartActionValues.Format(click, "1000"));
        Assert.Equal("300 milliseconds", SmartActionValues.FormatSpoken(click, "300"));
        Assert.Equal("1,000 milliseconds", SmartActionValues.FormatSpoken(click, "1000"));

        var repeat = S(Op, "repeat_count");
        Assert.Equal("5,000", SmartActionValues.Format(repeat, "5000"));
        Assert.Equal("5,000", SmartActionValues.FormatSpoken(repeat, "5000"));

        var bubble = S(Hex, "compact_volume_bubble");
        Assert.Equal("On", SmartActionValues.Format(bubble, "true"));
        Assert.Equal("Off", SmartActionValues.Format(bubble, "false"));
        Assert.Equal("on", SmartActionValues.FormatSpoken(bubble, "true"));
        Assert.Equal("off", SmartActionValues.FormatSpoken(bubble, "false"));

        var theme = S(Hex, "theme");
        Assert.Equal("Dark", SmartActionValues.Format(theme, "Dark"));
        Assert.Equal("Dark", SmartActionValues.FormatSpoken(theme, "Dark"));
        Assert.Equal("Custom", SmartActionValues.Format(theme, "Custom"));

        var silence = S(Hex, "silence_grace_ms");
        Assert.Equal("1,000 ms", SmartActionValues.Format(silence, "1000"));
        Assert.Equal("1,000 milliseconds", SmartActionValues.FormatSpoken(silence, "1000"));
    }

    [Fact]
    public void IsValidCanonical_RejectsNonCanonicalForms()
    {
        var click = S(Op, "click_interval_ms");
        Assert.True(SmartActionValues.IsValidCanonical(click, "300"));
        Assert.False(SmartActionValues.IsValidCanonical(click, "300 ms"));
        Assert.False(SmartActionValues.IsValidCanonical(click, "0300"));
        Assert.False(SmartActionValues.IsValidCanonical(click, "1000"));
        Assert.False(SmartActionValues.IsValidCanonical(click, "banana"));

        var mouse = S(Op, "mouse_button");
        Assert.True(SmartActionValues.IsValidCanonical(mouse, "Left"));
        Assert.False(SmartActionValues.IsValidCanonical(mouse, "left"));
        Assert.False(SmartActionValues.IsValidCanonical(mouse, "left button"));

        var bubble = S(Hex, "compact_volume_bubble");
        Assert.True(SmartActionValues.IsValidCanonical(bubble, "true"));
        Assert.True(SmartActionValues.IsValidCanonical(bubble, "false"));
        Assert.False(SmartActionValues.IsValidCanonical(bubble, "on"));
        Assert.False(SmartActionValues.IsValidCanonical(bubble, "true "));

        var theme = S(Hex, "theme");
        Assert.True(SmartActionValues.IsValidCanonical(theme, "Dark"));
        Assert.False(SmartActionValues.IsValidCanonical(theme, "dark mode"));
        Assert.False(SmartActionValues.IsValidCanonical(theme, "Custom"));
    }

    [Fact]
    public void Examples_AreValidForEveryDefinition()
    {
        Assert.Equal("300 ms", SmartActionValues.Example(S(Op, "click_interval_ms")));
        Assert.Equal("1000 ms", SmartActionValues.Example(S(Hex, "silence_grace_ms")));
        Assert.Equal("on", SmartActionValues.Example(S(Hex, "minimize_to_tray")));
        Assert.Equal("System", SmartActionValues.Example(S(Hex, "theme")));
        Assert.Equal("Left", SmartActionValues.Example(S(Op, "mouse_button")));
        Assert.Equal("10", SmartActionValues.Example(S(Op, "repeat_count")));
    }
}
