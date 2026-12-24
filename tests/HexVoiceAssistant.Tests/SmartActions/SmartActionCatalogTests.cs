using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SmartActionCatalogTests
{
    private const string Hex = SmartActionCatalog.HexAppId;
    private const string Op = SmartActionCatalog.OpAutoClickerAppId;

    private static SmartSettingDefinition Setting(string appId, string id)
    {
        var setting = SmartActionCatalog.GetSetting(appId, id);
        Assert.NotNull(setting);
        return setting!;
    }

    [Fact]
    public void Catalog_HasExactlyTwoAllowlistedApps()
    {
        Assert.Equal(2, SmartActionCatalog.Apps.Count);
        Assert.Equal(new[] { Hex, Op }, SmartActionCatalog.Apps.Select(app => app.Id).ToArray());
        Assert.Equal("Hex Voice Assistant", SmartActionCatalog.GetApp(Hex).DisplayName);
        Assert.Equal("OP Auto Clicker", SmartActionCatalog.GetApp(Op).DisplayName);
        Assert.Equal(6, SmartActionCatalog.SettingsForApp(Hex).Count);
        Assert.Equal(7, SmartActionCatalog.SettingsForApp(Op).Count);
        Assert.Equal(13, SmartActionCatalog.Settings.Count);
    }

    [Fact]
    public void Catalog_ExactAllowlist_NoStartStopHotkeyOrUnlistedHexSettings()
    {
        Assert.Equal(
            new[]
            {
                "theme", "silence_grace_ms", "minimize_to_tray", "start_assistant_on_launch",
                "check_for_updates_on_launch", "compact_volume_bubble",
            },
            SmartActionCatalog.SettingsForApp(Hex).Select(setting => setting.Id).ToArray());
        Assert.Equal(
            new[]
            {
                "click_interval_ms", "random_offset_ms", "repeat_count", "cursor_x", "cursor_y",
                "mouse_button", "click_type",
            },
            SmartActionCatalog.SettingsForApp(Op).Select(setting => setting.Id).ToArray());
    }

    [Theory]
    [InlineData("wake phrase")]
    [InlineData("stop phrase")]
    [InlineData("microphone")]
    [InlineData("start with windows")]
    [InlineData("screenshot tool")]
    [InlineData("hotkey")]
    [InlineData("push to talk shortcut")]
    [InlineData("floating bubble position")]
    [InlineData("activation mode")]
    [InlineData("hands free")]
    [InlineData("smart actions")]
    public void Hex_UnlistedSettings_AreNotResolvable(string text)
    {
        Assert.Null(SmartActionCatalog.ResolveSetting(Hex, text));
    }

    [Theory]
    [InlineData("start")]
    [InlineData("stop")]
    [InlineData("start clicking")]
    [InlineData("record")]
    [InlineData("hotkey")]
    [InlineData("start hotkey")]
    [InlineData("stop hotkey")]
    [InlineData("repeat until stopped")]
    [InlineData("hours")]
    [InlineData("minutes")]
    [InlineData("seconds")]
    [InlineData("playback")]
    public void Op_ActionControlsAndUnlistedSettings_AreNotResolvable(string text)
    {
        Assert.Null(SmartActionCatalog.ResolveSetting(Op, text));
    }

    [Fact]
    public void Catalog_EveryDefinitionIsCompleteAndUnique()
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var setting in SmartActionCatalog.Settings)
        {
            Assert.True(ids.Add(setting.AppId + "/" + setting.Id), "duplicate " + setting.Id);
            Assert.False(string.IsNullOrWhiteSpace(setting.DisplayName));
            Assert.False(string.IsNullOrWhiteSpace(setting.ShortName));
            Assert.NotEmpty(setting.Aliases);
            Assert.All(setting.Aliases, alias => Assert.False(string.IsNullOrWhiteSpace(alias)));
            Assert.Equal(setting.Aliases.Count, setting.Aliases.Distinct(StringComparer.Ordinal).Count());
            Assert.NotNull(SmartActionCatalog.GetApp(setting.AppId));
            if (setting.Kind == SmartSettingKind.Choice)
            {
                Assert.NotEmpty(setting.Choices);
                foreach (var choice in setting.Choices)
                {
                    Assert.False(string.IsNullOrWhiteSpace(choice));
                    Assert.True(SmartActionValues.TryResolveChoice(setting, choice, out var canonical));
                    Assert.Equal(choice, canonical);
                }
            }
            else
            {
                Assert.Empty(setting.Choices);
            }
            if (setting.Kind == SmartSettingKind.Integer)
            {
                Assert.NotNull(setting.Min);
                Assert.NotNull(setting.Max);
                Assert.True(setting.Max > setting.Min);
            }
        }
    }

    [Fact]
    public void Catalog_AppAliasesAreLongestFirstAndUnique()
    {
        var aliases = SmartActionCatalog.AppAliases.Select(entry => entry.Alias).ToArray();
        Assert.Equal(aliases.Length, aliases.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(aliases.OrderByDescending(alias => alias.Length).ToArray(), aliases);
        foreach (var expected in new[] { "hex voice assistant", "hex assistant", "hex voice", "this app", "hex", "op auto clicker", "op autoclicker", "auto clicker", "auto click" })
            Assert.Contains(expected, aliases);
    }

    [Fact]
    public void Parser_AcceptsEveryHexAppAlias()
    {
        foreach (var app in SmartActionCatalog.Apps.Where(app => app.Id == Hex))
        {
            foreach (var alias in app.Aliases.Concat(new[] { app.DisplayName }))
            {
                var result = SmartActionParser.Parse("in " + alias + " change theme to Light");
                Assert.Equal(SmartParseStatus.Parsed, result.Status);
                Assert.Equal(Hex, result.AppId);
                Assert.Equal("Light", result.Value);
            }
        }
    }

    [Fact]
    public void Parser_AcceptsEveryOpAppAlias()
    {
        foreach (var app in SmartActionCatalog.Apps.Where(app => app.Id == Op))
        {
            foreach (var alias in app.Aliases.Concat(new[] { app.DisplayName }))
            {
                var result = SmartActionParser.Parse("in " + alias + " change the click interval to 300");
                Assert.Equal(SmartParseStatus.Parsed, result.Status);
                Assert.Equal(Op, result.AppId);
                Assert.Equal("300", result.Value);
            }
        }
    }

    [Fact]
    public void ResolveSetting_AcceptsCanonicalDisplayAndAliasesWithArticles()
    {
        Assert.Equal("click_interval_ms", SmartActionCatalog.ResolveSetting(Op, "the click interval")!.Id);
        Assert.Equal("click_interval_ms", SmartActionCatalog.ResolveSetting(Op, "Click interval (milliseconds)")!.Id);
        Assert.Equal("click_interval_ms", SmartActionCatalog.ResolveSetting(Op, "click_interval_ms")!.Id);
        Assert.Equal("click_interval_ms", SmartActionCatalog.ResolveSetting(Op, "click speed")!.Id);
        Assert.Equal("minimize_to_tray", SmartActionCatalog.ResolveSetting(Hex, "the minimize to tray setting")!.Id);
        Assert.Equal("theme", SmartActionCatalog.ResolveSetting(Hex, "the appearance")!.Id);
        Assert.Equal("repeat_count", SmartActionCatalog.ResolveSetting(Op, "repeat times")!.Id);
        Assert.Equal("mouse_button", SmartActionCatalog.ResolveSetting(Op, "click button")!.Id);
    }

    [Fact]
    public void ResolveSetting_DoesNotCrossApps()
    {
        Assert.Null(SmartActionCatalog.ResolveSetting(Hex, "click interval"));
        Assert.Null(SmartActionCatalog.ResolveSetting(Op, "theme"));
        Assert.Null(SmartActionCatalog.ResolveSetting(Hex, "mouse button"));
    }

    [Fact]
    public void MatchSettingPrefix_PrefersLongestAlias_AndKeepsRemainder()
    {
        Assert.True(SmartActionCatalog.MatchSettingPrefix(Hex, "minimize to tray from on to off", out var minimize, out var rest));
        Assert.Equal("minimize_to_tray", minimize.Id);
        Assert.Equal("from on to off", rest);

        Assert.True(SmartActionCatalog.MatchSettingPrefix(Hex, "the start listening on launch setting to off", out var start, out var startRest));
        Assert.Equal("start_assistant_on_launch", start.Id);
        Assert.Equal("setting to off", startRest);

        Assert.True(SmartActionCatalog.MatchSettingPrefix(Op, "click interval in milliseconds to 300", out var click, out var clickRest));
        Assert.Equal("click_interval_ms", click.Id);
        Assert.Equal("to 300", clickRest);

        Assert.True(SmartActionCatalog.MatchSettingPrefix(Op, "mouse button to right", out var mouse, out var mouseRest));
        Assert.Equal("mouse_button", mouse.Id);
        Assert.Equal("to right", mouseRest);
    }

    [Fact]
    public void MatchSettingPrefix_UnknownSetting_ReturnsFalse()
    {
        Assert.False(SmartActionCatalog.MatchSettingPrefix(Op, "start hotkey to F8", out _, out _));
        Assert.False(SmartActionCatalog.MatchSettingPrefix(Hex, "wake phrase to hey jarvis", out _, out _));
        Assert.False(SmartActionCatalog.MatchSettingPrefix(Hex, "themes to dark", out _, out _));
    }

    [Fact]
    public void GetApp_AndGetSetting_Unknown_BehaveSafely()
    {
        Assert.Throws<ArgumentException>(() => SmartActionCatalog.GetApp("notepad"));
        Assert.Throws<ArgumentException>(() => SmartActionCatalog.GetApp(null));
        Assert.Null(SmartActionCatalog.GetSetting(Hex, "click_interval_ms"));
        Assert.Null(SmartActionCatalog.GetSetting(Op, "theme"));
        Assert.Null(SmartActionCatalog.GetSetting("notepad", "theme"));
    }

    [Fact]
    public void Op_ControlIds_MatchVerifiedOpAutoClicker4Controls()
    {
        var expected = new Dictionary<string, (int Id, bool Combo)>
        {
            ["click_interval_ms"] = (10, false),
            ["random_offset_ms"] = (14, false),
            ["repeat_count"] = (25, false),
            ["cursor_x"] = (35, false),
            ["cursor_y"] = (37, false),
            ["mouse_button"] = (19, true),
            ["click_type"] = (21, true),
        };
        foreach (var setting in SmartActionCatalog.SettingsForApp(Op))
        {
            Assert.True(OpAutoClickerAdapter.TryGetControl(setting.Id, out var controlId, out var isCombo), setting.Id);
            Assert.Equal(expected[setting.Id].Id, controlId);
            Assert.Equal(expected[setting.Id].Combo, isCombo);
        }
        Assert.False(OpAutoClickerAdapter.TryGetControl("start_button", out _, out _));
        Assert.False(OpAutoClickerAdapter.TryGetControl("hotkey", out _, out _));
    }

    [Fact]
    public void Op_IntegerDefinitions_HaveExpectedRangesAndUnits()
    {
        var click = Setting(Op, "click_interval_ms");
        Assert.Equal(0, click.Min);
        Assert.Equal(999, click.Max);
        Assert.True(click.IsMilliseconds);
        Assert.Equal("ms", click.Unit);

        var random = Setting(Op, "random_offset_ms");
        Assert.Equal(0, random.Min);
        Assert.Equal(999, random.Max);
        Assert.True(random.IsMilliseconds);

        var repeat = Setting(Op, "repeat_count");
        Assert.Equal(1, repeat.Min);
        Assert.Equal(999999, repeat.Max);
        Assert.False(repeat.IsMilliseconds);

        var x = Setting(Op, "cursor_x");
        Assert.Equal(0, x.Min);
        Assert.Equal(99999, x.Max);
        Assert.False(x.IsMilliseconds);

        var y = Setting(Op, "cursor_y");
        Assert.Equal(0, y.Min);
        Assert.Equal(99999, y.Max);

        var silence = Setting(Hex, "silence_grace_ms");
        Assert.Equal(250, silence.Min);
        Assert.Equal(10000, silence.Max);
        Assert.Equal(250, silence.Step);
        Assert.True(silence.IsMilliseconds);
    }

    [Fact]
    public void Op_Choices_AreExactAllowlists()
    {
        Assert.Equal(new[] { "Left", "Right", "Middle" }, Setting(Op, "mouse_button").Choices);
        Assert.Equal(new[] { "Single", "Double" }, Setting(Op, "click_type").Choices);
        Assert.Equal(new[] { "System", "Light", "Dark", "Midnight", "Ocean", "Forest", "Blossom" }, Setting(Hex, "theme").Choices);
    }

    [Fact]
    public void EveryDefinition_HasAValidExample()
    {
        foreach (var setting in SmartActionCatalog.Settings)
        {
            var example = SmartActionValues.Example(setting);
            Assert.False(string.IsNullOrWhiteSpace(example));
            Assert.True(SmartActionValues.TryParse(setting, example, out var canonical, out var error), setting.Id + ": " + error);
            Assert.True(SmartActionValues.IsValidCanonical(setting, canonical), setting.Id);
        }
    }

    [Fact]
    public void EveryDefinition_HasADescribeRule()
    {
        foreach (var setting in SmartActionCatalog.Settings)
        {
            var rule = SmartActionValues.DescribeRule(setting);
            Assert.False(string.IsNullOrWhiteSpace(rule));
        }
        Assert.Equal("on or off", SmartActionValues.DescribeRule(Setting(Hex, "minimize_to_tray")));
        Assert.Equal("a whole number from 0 to 999 milliseconds", SmartActionValues.DescribeRule(Setting(Op, "click_interval_ms")));
        Assert.Equal("a whole number from 1 to 999,999", SmartActionValues.DescribeRule(Setting(Op, "repeat_count")));
        Assert.Equal("a multiple of 250 from 250 to 10,000 milliseconds", SmartActionValues.DescribeRule(Setting(Hex, "silence_grace_ms")));
        Assert.Equal("one of: Left, Right, Middle", SmartActionValues.DescribeRule(Setting(Op, "mouse_button")));
    }
}
