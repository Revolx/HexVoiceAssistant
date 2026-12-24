using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SmartActionTextTests
{
    private const string Hex = SmartActionCatalog.HexAppId;
    private const string Op = SmartActionCatalog.OpAutoClickerAppId;

    private static SmartSettingDefinition S(string appId, string id) => SmartActionCatalog.GetSetting(appId, id)!;

    [Theory]
    [InlineData("Please, in Hex Voice Assistant change the theme to Light, thanks.", "in hex voice assistant change the theme to light")]
    [InlineData("  CHANGE   THEME   TO   DARK! ", "change theme to dark")]
    [InlineData("Could you in hex voice assistant change theme to light please", "in hex voice assistant change theme to light")]
    [InlineData("in OP Auto Clicker change the click interval to 1,000", "in op auto clicker change the click interval to 1,000")]
    [InlineData("in OP Auto Clicker, auto-clicker...", "in op auto clicker auto clicker")]
    [InlineData("in op auto clicker change the millisecond to -5", "in op auto clicker change the millisecond to -5")]
    [InlineData("in hex voice assistant change theme to light…", "in hex voice assistant change theme to light")]
    [InlineData("OK. in hex voice assistant change theme to light", "in hex voice assistant change theme to light")]
    [InlineData("", "")]
    public void Normalize_HandlesPunctuationPolitenessAndNumbers(string input, string expected)
    {
        Assert.Equal(expected, SmartActionText.Normalize(input));
    }

    [Fact]
    public void Normalize_Null_IsEmpty()
    {
        Assert.Equal(string.Empty, SmartActionText.Normalize(null));
        Assert.Equal(string.Empty, SmartActionText.Normalize("   "));
        Assert.Equal(string.Empty, SmartActionText.Normalize("..."));
    }

    [Theory]
    [InlineData("please change the theme to light", "change the theme to light")]
    [InlineData("change the theme to light please", "change the theme to light")]
    [InlineData("please change the theme to light thanks", "change the theme to light")]
    [InlineData("can you change the theme to light", "change the theme to light")]
    [InlineData("could you change the theme to light", "change the theme to light")]
    [InlineData("thank you", "")]
    [InlineData("ok", "")]
    [InlineData("change the theme please to light", "change the theme please to light")]
    public void StripPoliteness_OnlyRemovesLeadingAndTrailingFillers(string input, string expected)
    {
        Assert.Equal(expected, SmartActionText.StripPoliteness(input));
    }

    [Fact]
    public void Already_Wording()
    {
        Assert.Equal("OP Auto Clicker's Click interval is already 300 milliseconds.", SmartActionText.Already(S(Op, "click_interval_ms"), "300"));
        Assert.Equal("OP Auto Clicker's Mouse button is already Left.", SmartActionText.Already(S(Op, "mouse_button"), "Left"));
        Assert.Equal("Theme is already Dark.", SmartActionText.Already(S(Hex, "theme"), "Dark"));
        Assert.Equal("Minimize to tray is already on.", SmartActionText.Already(S(Hex, "minimize_to_tray"), "true"));
        Assert.Equal("Minimize to tray is already off.", SmartActionText.Already(S(Hex, "minimize_to_tray"), "false"));
        Assert.Equal("Silence grace is already 1,000 milliseconds.", SmartActionText.Already(S(Hex, "silence_grace_ms"), "1000"));
    }

    [Fact]
    public void Applied_Wording()
    {
        Assert.Equal("Theme set to Light.", SmartActionText.Applied(S(Hex, "theme"), "Dark", "Light"));
        Assert.Equal("Silence grace set to 1,000 ms.", SmartActionText.Applied(S(Hex, "silence_grace_ms"), "500", "1000"));
        Assert.Equal("Minimize to tray turned on.", SmartActionText.Applied(S(Hex, "minimize_to_tray"), "false", "true"));
        Assert.Equal("Compact volume bubble turned off.", SmartActionText.Applied(S(Hex, "compact_volume_bubble"), "true", "false"));
        Assert.Equal("Check for updates on launch turned on.", SmartActionText.Applied(S(Hex, "check_for_updates_on_launch"), "false", "true"));
        Assert.Equal("Set OP Auto Clicker Click interval (milliseconds) to 300 ms (was 200).", SmartActionText.Applied(S(Op, "click_interval_ms"), "200", "300"));
        Assert.Equal("Set OP Auto Clicker Mouse button to Right (was Left).", SmartActionText.Applied(S(Op, "mouse_button"), "Left", "Right"));
        Assert.Equal("Set OP Auto Clicker Repeat count to 1,000 (was 1).", SmartActionText.Applied(S(Op, "repeat_count"), "1", "1000"));
    }

    [Fact]
    public void Confirmation_TitleButtonsAndOwnAppBody()
    {
        var theme = S(Hex, "theme");
        var confirmation = SmartActionText.BuildConfirmation(theme, "Dark", "Light");
        Assert.Equal("Apply app action?", confirmation.Title);
        Assert.Equal("Apply change", confirmation.ConfirmLabel);
        Assert.Equal("Cancel", confirmation.CancelLabel);
        Assert.False(confirmation.Danger);
        Assert.Equal(
            "App: Hex Voice Assistant\nSetting: Theme\nCurrent: Dark → New: Light",
            confirmation.Message);
        Assert.DoesNotContain("Instruction said", confirmation.Message);
        Assert.DoesNotContain("another app", confirmation.Message);
    }

    [Fact]
    public void Confirmation_OpBodyHasWarningAndExactValues()
    {
        var click = S(Op, "click_interval_ms");
        var confirmation = SmartActionText.BuildConfirmation(click, "200", "300");
        Assert.Equal(
            "App: OP Auto Clicker\nSetting: Click interval (milliseconds)\nCurrent: 200 ms → New: 300 ms\n" +
            "This changes a setting in another app. Nothing is clicked, and clicking is never started.",
            confirmation.Message);
        Assert.Equal("This changes a setting in another app. Nothing is clicked, and clicking is never started.", SmartActionText.OtherAppWarning);
    }

    [Fact]
    public void Confirmation_FromValueDiffers_AddsInstructionLineBeforeWarning()
    {
        var click = S(Op, "click_interval_ms");
        var message = SmartActionText.BuildConfirmation(click, "300", "400", "500").Message;
        Assert.Equal(
            "App: OP Auto Clicker\nSetting: Click interval (milliseconds)\nCurrent: 300 ms → New: 400 ms\n" +
            "Instruction said from 500, current is 300.\n" +
            "This changes a setting in another app. Nothing is clicked, and clicking is never started.",
            message);
    }

    [Fact]
    public void Confirmation_FromValueEqualsCurrent_NoInstructionLine()
    {
        var click = S(Op, "click_interval_ms");
        var message = SmartActionText.BuildConfirmation(click, "200", "300", "200").Message;
        Assert.DoesNotContain("Instruction said", message);
    }

    [Fact]
    public void Confirmation_FromValueMismatchOnOwnApp_ShowsInstructionLineWithoutWarning()
    {
        var theme = S(Hex, "theme");
        var message = SmartActionText.BuildConfirmation(theme, "Dark", "Light", "Midnight").Message;
        Assert.Contains("Instruction said from Midnight, current is Dark.", message);
        Assert.DoesNotContain("another app", message);
    }

    [Fact]
    public void ProCopy_AndFeatureName_AreExact()
    {
        // 0.44: the user-facing name is "App actions (beta)"; it is still a Pro feature and the old "free for now" copy must be gone.
        Assert.Equal("App actions (beta)", SmartActionPolicy.FeatureName);
        Assert.Equal("Pro feature — on-device intent parser; no cloud.", SmartActionPolicy.ProCopy);
        Assert.DoesNotContain("free", SmartActionPolicy.ProCopy, StringComparison.OrdinalIgnoreCase);
    }
}
