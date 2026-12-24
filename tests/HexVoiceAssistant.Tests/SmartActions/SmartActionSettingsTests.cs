using System.Text.Json;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SmartActionSettingsTests
{
    private const string Hex = SmartActionCatalog.HexAppId;
    private const string Op = SmartActionCatalog.OpAutoClickerAppId;

    [Fact]
    public void AppSettings_SmartActionsEnabled_DefaultsOff()
    {
        var settings = new AppSettings();
        Assert.False(settings.SmartActionsEnabled);
        Assert.False(SmartActionPolicy.IsEnabled(settings));
    }

    [Fact]
    public void AppSettings_SmartActionsEnabled_JsonRoundTrip()
    {
        var enabled = new AppSettings { SmartActionsEnabled = true };
        var json = JsonSerializer.Serialize(enabled);
        Assert.Contains("\"SmartActionsEnabled\":true", json);
        var back = JsonSerializer.Deserialize<AppSettings>(json)!;
        Assert.True(back.SmartActionsEnabled);

        var disabled = JsonSerializer.Deserialize<AppSettings>("{\"SmartActionsEnabled\":false}")!;
        Assert.False(disabled.SmartActionsEnabled);

        // Old settings files (no key at all) load as off; unknown extra keys are ignored.
        var old = JsonSerializer.Deserialize<AppSettings>("{\"Theme\":\"Dark\"}")!;
        Assert.False(old.SmartActionsEnabled);
        Assert.Equal("Dark", old.Theme);
    }

    [Fact]
    public void Policy_DefaultOff_NeverHandlesAnyPhrase()
    {
        var settings = new AppSettings();
        var smart = SmartActionParser.Parse("in Hex Voice Assistant change theme to Light");
        var refusal = SmartActionParser.Parse("in OP Auto Clicker change the start hotkey to F8");
        var normal = SmartActionParser.Parse("open notepad");

        Assert.False(SmartActionPolicy.ShouldHandle(settings, smart));
        Assert.False(SmartActionPolicy.ShouldHandle(settings, refusal));
        Assert.False(SmartActionPolicy.ShouldHandle(settings, normal));
        Assert.False(SmartActionPolicy.IsEnabled(settings));
        Assert.False(SmartActionPolicy.IsEnabled(null));
    }

    [Fact]
    public void Policy_Enabled_HandlesOnlySmartLookingPhrases()
    {
        var settings = new AppSettings { SmartActionsEnabled = true };
        Assert.True(SmartActionPolicy.IsEnabled(settings));
        Assert.True(SmartActionPolicy.ShouldHandle(settings, SmartActionParser.Parse("in Hex Voice Assistant change theme to Light")));
        Assert.True(SmartActionPolicy.ShouldHandle(settings, SmartActionParser.Parse("in OP Auto Clicker change the millisecond from 200 to 300")));
        Assert.False(SmartActionPolicy.ShouldHandle(settings, SmartActionParser.Parse("open notepad")));
        Assert.False(SmartActionPolicy.ShouldHandle(settings, SmartActionParser.Parse("set volume to 30")));
        Assert.False(SmartActionPolicy.ShouldHandle(settings, SmartActionParser.Parse("in OP Auto Clicker start clicking")));
        Assert.False(SmartActionPolicy.ShouldHandle(settings, SmartParseResult.NotSmart));
        Assert.False(SmartActionPolicy.ShouldHandle(settings, null));
    }

    [Fact]
    public void Policy_Enabled_RefusalsAreHandledSoTheyDoNotFallThrough()
    {
        var settings = new AppSettings { SmartActionsEnabled = true };
        var unknown = SmartActionParser.Parse("in Hex Voice Assistant change the wake phrase to hey jarvis");
        var badValue = SmartActionParser.Parse("in OP Auto Clicker change the click interval to 1000");
        Assert.Equal(SmartParseStatus.UnknownSetting, unknown.Status);
        Assert.Equal(SmartParseStatus.UnsupportedValue, badValue.Status);
        Assert.True(SmartActionPolicy.ShouldHandle(settings, unknown));
        Assert.True(SmartActionPolicy.ShouldHandle(settings, badValue));
    }

    [Fact]
    public void OwnSettings_AreTheSixAllowlistedDefinitions_WithExpectedKinds()
    {
        Assert.Equal(6, SmartActionCatalog.SettingsForApp(Hex).Count);
        Assert.Equal(SmartSettingKind.Choice, SmartActionCatalog.GetSetting(Hex, "theme")!.Kind);
        Assert.Equal(SmartSettingKind.Integer, SmartActionCatalog.GetSetting(Hex, "silence_grace_ms")!.Kind);
        foreach (var id in new[] { "minimize_to_tray", "start_assistant_on_launch", "check_for_updates_on_launch", "compact_volume_bubble" })
        {
            var setting = SmartActionCatalog.GetSetting(Hex, id);
            Assert.NotNull(setting);
            Assert.Equal(SmartSettingKind.Boolean, setting!.Kind);
            Assert.Equal(Hex, setting.AppId);
            Assert.True(SmartActionValues.IsValidCanonical(setting, "true"));
            Assert.True(SmartActionValues.IsValidCanonical(setting, "false"));
        }
    }

    [Fact]
    public void OwnSettings_AllExpectedAliasesParse()
    {
        var cases = new (string Transcript, string Id, string Value)[]
        {
            ("in Hex Voice Assistant change theme to Light", "theme", "Light"),
            ("in Hex Voice Assistant change the silence grace period to 1000", "silence_grace_ms", "1000"),
            ("in Hex Voice Assistant turn on minimize to system tray", "minimize_to_tray", "true"),
            ("in Hex Voice Assistant turn on start listening when this app opens", "start_assistant_on_launch", "true"),
            ("in Hex Voice Assistant turn on check for updates when this app opens", "check_for_updates_on_launch", "true"),
            ("in Hex Voice Assistant turn on compact volume bubble", "compact_volume_bubble", "true"),
        };
        foreach (var (transcript, id, value) in cases)
        {
            var result = SmartActionParser.Parse(transcript);
            Assert.Equal(SmartParseStatus.Parsed, result.Status);
            Assert.Equal(Hex, result.AppId);
            Assert.Equal(id, result.SettingId);
            Assert.Equal(value, result.Value);
        }
    }

    [Fact]
    public void VoiceAssistantService_SmartActionRequested_IsNullByDefault_AndAssignable()
    {
        using var service = new VoiceAssistantService();
        Assert.Null(service.SmartActionRequested);
        Func<SmartActionRequest, CancellationToken, Task<SmartActionOutcome>> handler =
            (request, _) => Task.FromResult(SmartActionOutcome.AlreadySet("no change", "300"));
        service.SmartActionRequested = handler;
        Assert.Same(handler, service.SmartActionRequested);
        service.SmartActionRequested = null;
        Assert.Null(service.SmartActionRequested);
    }

    [Fact]
    public void SmartActionRequest_RequiresParsedResult_AndExposesIds()
    {
        Assert.Throws<ArgumentNullException>(() => new SmartActionRequest(null!));
        var parsed = SmartActionParser.Parse("in OP Auto Clicker change the millisecond from 200 to 300");
        var request = new SmartActionRequest(parsed);
        Assert.Same(parsed, request.Parsed);
        Assert.Equal(Op, request.AppId);
        Assert.Equal("click_interval_ms", request.SettingId);
    }

    [Fact]
    public void Outcome_Factories_HaveExpectedShape()
    {
        var applied = SmartActionOutcome.Applied("Set it.", "200", "300");
        Assert.True(applied.Success);
        Assert.True(applied.Changed);
        Assert.False(applied.Cancelled);
        Assert.Equal("200", applied.OldValue);
        Assert.Equal("300", applied.NewValue);
        Assert.Null(applied.FailureReason);

        var already = SmartActionOutcome.AlreadySet("Already.", "300");
        Assert.True(already.Success);
        Assert.False(already.Changed);

        var cancelled = SmartActionOutcome.UserCancelled();
        Assert.False(cancelled.Success);
        Assert.False(cancelled.Changed);
        Assert.True(cancelled.Cancelled);
        Assert.Equal("Okay, cancelled.", cancelled.Message);

        var failed = SmartActionOutcome.Failed("Nope.", "read-failed");
        Assert.False(failed.Success);
        Assert.False(failed.Cancelled);
        Assert.Equal("read-failed", failed.FailureReason);
        Assert.Equal("Nope.", failed.Message);
    }
}
