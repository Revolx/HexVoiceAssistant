using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SmartActionParserTests
{
    private const string Hex = SmartActionCatalog.HexAppId;
    private const string Op = SmartActionCatalog.OpAutoClickerAppId;

    private static void Parsed(string transcript, string appId, string settingId, string value, string? from = null)
    {
        var result = SmartActionParser.Parse(transcript);
        Assert.Equal(SmartParseStatus.Parsed, result.Status);
        Assert.Equal(appId, result.AppId);
        Assert.Equal(settingId, result.SettingId);
        Assert.Equal(value, result.Value);
        Assert.Equal(from, result.FromValue);
        Assert.NotNull(result.Setting);
        Assert.Null(result.Message);
    }

    private static void Refused(string transcript, SmartParseStatus status, string appId)
    {
        var result = SmartActionParser.Parse(transcript);
        Assert.Equal(status, result.Status);
        Assert.Equal(appId, result.AppId);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
        Assert.Null(result.Value);
    }

    // ----- Hex Voice Assistant: theme (all phrase forms, aliases, choice values) -----

    [Theory]
    [InlineData("in Hex Voice Assistant change theme to Light", "Light")]
    [InlineData("in Hex Voice Assistant change the theme to Dark", "Dark")]
    [InlineData("in hex assistant set the appearance to Midnight", "Midnight")]
    [InlineData("in hex voice set the look to Ocean", "Ocean")]
    [InlineData("in this app change theme to Forest", "Forest")]
    [InlineData("in hex change the colour theme to Blossom", "Blossom")]
    [InlineData("in Hex Voice Assistant change the color theme to System", "System")]
    [InlineData("in hex voice assistant set theme to dark mode", "Dark")]
    [InlineData("in hex voice assistant set theme to light mode", "Light")]
    [InlineData("in hex voice assistant set theme to system mode", "System")]
    [InlineData("change theme in Hex Voice Assistant to Light", "Light")]
    [InlineData("change the theme in hex voice assistant to Dark", "Dark")]
    [InlineData("set theme in hex voice assistant to dark mode", "Dark")]
    [InlineData("update the appearance in hex assistant to ocean", "Ocean")]
    [InlineData("adjust colour theme in hex voice assistant to midnight", "Midnight")]
    [InlineData("modify the theme in this app to forest", "Forest")]
    [InlineData("in Hex Voice Assistant change the theme to light theme", "Light")]
    [InlineData("change theme in hex voice assistant to the dark mode", "Dark")]
    public void Theme_PhraseFormsAndAliases(string transcript, string expected)
    {
        Parsed(transcript, Hex, "theme", expected);
    }

    [Fact]
    public void Theme_FromValue_IsPreserved()
    {
        Parsed("in Hex Voice Assistant change the theme from dark mode to light mode", Hex, "theme", "Light", "Dark");
        Parsed("in Hex Voice Assistant change theme from Midnight to Ocean", Hex, "theme", "Ocean", "Midnight");
        Parsed("change the theme from Dark to Light in hex voice assistant", Hex, "theme", "Light", "Dark");
    }

    [Fact]
    public void Theme_CasePolitenessAndPunctuation_AreTolerated()
    {
        Parsed("  IN HEX VOICE ASSISTANT, CHANGE THE THEME TO LIGHT!  ", Hex, "theme", "Light");
        Parsed("Please, in the Hex Voice Assistant change the theme to Light, thanks!", Hex, "theme", "Light");
        Parsed("in the app hex voice assistant change theme to light", Hex, "theme", "Light");
        Parsed("could you in hex voice assistant change the theme to dark please", Hex, "theme", "Dark");
        Parsed("in hex voice assistant change theme to light…", Hex, "theme", "Light");
    }

    [Theory]
    [InlineData("in hex voice assistant change theme to custom")]
    [InlineData("in hex voice assistant change theme to purple")]
    [InlineData("in hex voice assistant set appearance to midnight mode extra")]
    [InlineData("in hex voice assistant turn on the theme")]
    [InlineData("in hex voice assistant disable the theme")]
    [InlineData("in hex voice assistant turn the theme off")]
    public void Theme_UnsupportedValuesAndToggle_AreRefusedNotSmart(string transcript)
    {
        Refused(transcript, SmartParseStatus.UnsupportedValue, Hex);
    }

    // ----- Hex Voice Assistant: silence grace (integer range, 250 ms step, unit) -----

    [Theory]
    [InlineData("in Hex Voice Assistant change the silence grace to 1000", "1000")]
    [InlineData("in Hex Voice Assistant set silence timeout to 1,000 ms", "1000")]
    [InlineData("in Hex Voice Assistant change silence grace period to 250", "250")]
    [InlineData("in Hex Voice Assistant change the silence delay to 10,000 milliseconds", "10000")]
    [InlineData("in Hex Voice Assistant set the wait after silence to 500 milli seconds", "500")]
    [InlineData("change the silence grace in hex voice assistant to 750", "750")]
    [InlineData("change silence grace to 1500 in this app", "1500")]
    [InlineData("set grace period in hex voice assistant to 2000 ms", "2000")]
    [InlineData("in hex voice assistant update silence grace to 10000", "10000")]
    public void SilenceGrace_ValidValues(string transcript, string expected)
    {
        Parsed(transcript, Hex, "silence_grace_ms", expected);
    }

    [Fact]
    public void SilenceGrace_FromValue_IsPreserved()
    {
        Parsed("in Hex Voice Assistant change the silence grace period from 500 to 750 milliseconds", Hex, "silence_grace_ms", "750", "500");
        Parsed("change silence grace from 1,000 to 2,000 in hex voice assistant", Hex, "silence_grace_ms", "2000", "1000");
    }

    [Theory]
    [InlineData("in hex voice assistant change silence grace to 0")]
    [InlineData("in hex voice assistant change silence grace to 249")]
    [InlineData("in hex voice assistant change silence grace to 225")]
    [InlineData("in hex voice assistant change silence grace to 10001")]
    [InlineData("in hex voice assistant change silence grace to 300")]
    [InlineData("in hex voice assistant change silence grace to 1375")]
    [InlineData("in hex voice assistant change silence grace to banana")]
    [InlineData("in hex voice assistant change silence grace to 500 seconds")]
    [InlineData("in hex voice assistant change silence grace to -500")]
    [InlineData("in hex voice assistant change silence grace to 1.5 seconds")]
    [InlineData("in hex voice assistant change silence grace")]
    [InlineData("in hex voice assistant change silence grace from 500")]
    public void SilenceGrace_InvalidOrMissingValues_AreRefused(string transcript)
    {
        Refused(transcript, SmartParseStatus.UnsupportedValue, Hex);
    }

    [Fact]
    public void SilenceGrace_MessageExplainsTheRule()
    {
        var outOfRange = SmartActionParser.Parse("in hex voice assistant change silence grace to 10001");
        Assert.Equal("silence_grace_ms", outOfRange.SettingId);
        Assert.Contains("250", outOfRange.Message);
        Assert.Contains("10,000", outOfRange.Message);
        Assert.Contains("milliseconds", outOfRange.Message);

        var wrongStep = SmartActionParser.Parse("in hex voice assistant change silence grace to 300");
        Assert.Contains("multiple of 250", wrongStep.Message);
    }

    // ----- Hex Voice Assistant: boolean settings (toggle forms + set to) -----

    [Theory]
    [InlineData("in Hex Voice Assistant turn on minimize to tray", "minimize_to_tray", "true")]
    [InlineData("in Hex Voice Assistant turn off minimize to tray", "minimize_to_tray", "false")]
    [InlineData("in hex voice assistant turn the minimize to tray off", "minimize_to_tray", "false")]
    [InlineData("in hex voice assistant turn the minimize to tray on", "minimize_to_tray", "true")]
    [InlineData("in Hex Voice Assistant enable minimize to system tray", "minimize_to_tray", "true")]
    [InlineData("in Hex Voice Assistant disable minimize to system tray", "minimize_to_tray", "false")]
    [InlineData("enable minimize to tray in hex voice assistant", "minimize_to_tray", "true")]
    [InlineData("disable minimize on close in this app", "minimize_to_tray", "false")]
    [InlineData("turn on tray on close in hex voice assistant", "minimize_to_tray", "true")]
    [InlineData("in hex voice assistant set minimize to tray to on", "minimize_to_tray", "true")]
    [InlineData("in hex voice assistant set minimize to tray to off", "minimize_to_tray", "false")]
    [InlineData("in hex voice assistant change the minimize to tray setting to off", "minimize_to_tray", "false")]
    [InlineData("in hex voice assistant turn the minimize to tray setting off", "minimize_to_tray", "false")]
    [InlineData("in Hex Voice Assistant turn on start listening when this app opens", "start_assistant_on_launch", "true")]
    [InlineData("in Hex Voice Assistant turn off start listening when this app opens", "start_assistant_on_launch", "false")]
    [InlineData("in hex voice assistant turn on start listening on launch", "start_assistant_on_launch", "true")]
    [InlineData("in hex voice assistant turn start listening on launch off", "start_assistant_on_launch", "false")]
    [InlineData("enable start assistant on launch in hex voice assistant", "start_assistant_on_launch", "true")]
    [InlineData("disable start on launch in this app", "start_assistant_on_launch", "false")]
    [InlineData("in hex voice assistant enable auto start listening", "start_assistant_on_launch", "true")]
    [InlineData("set auto start listening to on in hex voice assistant", "start_assistant_on_launch", "true")]
    [InlineData("in Hex Voice Assistant turn check for updates on launch off", "check_for_updates_on_launch", "false")]
    [InlineData("in Hex Voice Assistant enable check for updates when this app opens", "check_for_updates_on_launch", "true")]
    [InlineData("in hex voice assistant disable update check on launch", "check_for_updates_on_launch", "false")]
    [InlineData("in hex voice assistant turn on automatic update check", "check_for_updates_on_launch", "true")]
    [InlineData("enable check for updates at launch in hex voice assistant", "check_for_updates_on_launch", "true")]
    [InlineData("in Hex Voice Assistant turn on compact volume bubble", "compact_volume_bubble", "true")]
    [InlineData("in Hex Voice Assistant turn off compact volume bubble", "compact_volume_bubble", "false")]
    [InlineData("in hex voice assistant turn compact bubble off", "compact_volume_bubble", "false")]
    [InlineData("enable small volume bubble in hex voice assistant", "compact_volume_bubble", "true")]
    [InlineData("disable compact volume indicator in this app", "compact_volume_bubble", "false")]
    [InlineData("in hex voice assistant set compact volume bubble to on", "compact_volume_bubble", "true")]
    [InlineData("in hex voice assistant change compact volume bubble to false", "compact_volume_bubble", "false")]
    [InlineData("in hex voice assistant set check for updates on launch to true", "check_for_updates_on_launch", "true")]
    public void BooleanSettings_AllToggleForms(string transcript, string settingId, string expected)
    {
        Parsed(transcript, Hex, settingId, expected);
    }

    [Fact]
    public void BooleanSettings_FromValue_IsCanonicalised()
    {
        Parsed("in hex voice assistant change minimize to tray from on to off", Hex, "minimize_to_tray", "false", "true");
        Parsed("in hex voice assistant change minimize to tray from true to false", Hex, "minimize_to_tray", "false", "true");
        Parsed("in hex voice assistant change check for updates on launch from off to on", Hex, "check_for_updates_on_launch", "true", "false");
        Parsed("in hex voice assistant change compact volume bubble from enabled to disabled", Hex, "compact_volume_bubble", "false", "true");
    }

    [Theory]
    [InlineData("in hex voice assistant set minimize to tray to maybe")]
    [InlineData("in hex voice assistant set minimize to tray to 5")]
    [InlineData("in hex voice assistant turn on the silence grace")]
    [InlineData("in hex voice assistant turn off the silence grace")]
    [InlineData("in hex voice assistant enable the silence grace")]
    [InlineData("in hex voice assistant turn silence grace on")]
    [InlineData("in hex voice assistant set silence grace to on")]
    public void BooleanSettings_WrongKindValues_AreRefused(string transcript)
    {
        Refused(transcript, SmartParseStatus.UnsupportedValue, Hex);
    }

    // ----- OP Auto Clicker: all seven allowlisted settings -----

    [Theory]
    [InlineData("in OP Auto Clicker change the millisecond from 200 to 300", "click_interval_ms", "300", "200")]
    [InlineData("in OP Auto Clicker set the click interval to 300", "click_interval_ms", "300", null)]
    [InlineData("in op auto clicker change the milliseconds to 300 ms", "click_interval_ms", "300", null)]
    [InlineData("in op autoclicker set the click interval from 200 to 300 milliseconds", "click_interval_ms", "300", "200")]
    [InlineData("in op autoclick set the click speed to 250", "click_interval_ms", "250", null)]
    [InlineData("in auto clicker set the click delay to 0", "click_interval_ms", "0", null)]
    [InlineData("in auto click change click interval to 999", "click_interval_ms", "999", null)]
    [InlineData("change the click interval in op auto clicker to 300", "click_interval_ms", "300", null)]
    [InlineData("change the millisecond from 200 to 300 in op auto clicker", "click_interval_ms", "300", "200")]
    [InlineData("set click interval in op auto clicker from 200 to 300", "click_interval_ms", "300", "200")]
    [InlineData("set the click interval in op auto clicker to 300", "click_interval_ms", "300", null)]
    [InlineData("in op auto clicker change the click interval in milliseconds to 300", "click_interval_ms", "300", null)]
    [InlineData("in op auto clicker set click interval milliseconds to 300", "click_interval_ms", "300", null)]
    [InlineData("in OP Auto Clicker 4.0 change the millisecond from 200 to 300", "click_interval_ms", "300", "200")]
    [InlineData("in op auto clicker app change the millisecond to 300", "click_interval_ms", "300", null)]
    [InlineData("in OP Auto Clicker update the click interval to 350", "click_interval_ms", "350", null)]
    [InlineData("in OP Auto Clicker adjust the click speed to 400", "click_interval_ms", "400", null)]
    public void Op_ClickInterval(string transcript, string settingId, string value, string? from)
    {
        Parsed(transcript, Op, settingId, value, from);
    }

    [Theory]
    [InlineData("in OP Auto Clicker change random offset from 0 to 50", "random_offset_ms", "50", "0")]
    [InlineData("in OP Auto Clicker change the jitter to 25 ms", "random_offset_ms", "25", null)]
    [InlineData("in OP Auto Clicker change random variance to 500", "random_offset_ms", "500", null)]
    [InlineData("in OP Auto Clicker change the offset to 10", "random_offset_ms", "10", null)]
    [InlineData("in OP Auto Clicker change random jitter to 0", "random_offset_ms", "0", null)]
    public void Op_RandomOffset(string transcript, string settingId, string value, string? from)
    {
        Parsed(transcript, Op, settingId, value, from);
    }

    [Theory]
    [InlineData("in OP Auto Clicker change repeat count from 1 to 1000", "repeat_count", "1000", "1")]
    [InlineData("in OP Auto Clicker change the repeat times to 5000", "repeat_count", "5000", null)]
    [InlineData("in OP Auto Clicker change repeat to 10", "repeat_count", "10", null)]
    [InlineData("in OP Auto Clicker set times to 5", "repeat_count", "5", null)]
    [InlineData("in OP Auto Clicker set the repeat number to 1,000", "repeat_count", "1000", null)]
    [InlineData("in OP Auto Clicker change number of repeats to 999999", "repeat_count", "999999", null)]
    [InlineData("in OP Auto Clicker set how many times to 7", "repeat_count", "7", null)]
    public void Op_RepeatCount(string transcript, string settingId, string value, string? from)
    {
        Parsed(transcript, Op, settingId, value, from);
    }

    [Theory]
    [InlineData("in OP Auto Clicker change cursor x to 500", "cursor_x", "500")]
    [InlineData("in OP Auto Clicker change the x position to 100", "cursor_x", "100")]
    [InlineData("in OP Auto Clicker set the x coordinate to 0", "cursor_x", "0")]
    [InlineData("in OP Auto Clicker change cursor x position to 99999", "cursor_x", "99999")]
    [InlineData("in OP Auto Clicker change the position x to 42", "cursor_x", "42")]
    [InlineData("in OP Auto Clicker change cursor y to 200", "cursor_y", "200")]
    [InlineData("in OP Auto Clicker change the y position to 100", "cursor_y", "100")]
    [InlineData("in OP Auto Clicker set the y coordinate to 0", "cursor_y", "0")]
    [InlineData("in OP Auto Clicker change cursor y position to 99999", "cursor_y", "99999")]
    [InlineData("in OP Auto Clicker change the position y to 42", "cursor_y", "42")]
    public void Op_CursorPositions(string transcript, string settingId, string value)
    {
        Parsed(transcript, Op, settingId, value);
    }

    [Theory]
    [InlineData("in OP Auto Clicker change the mouse button from left to right", "Right", "Left")]
    [InlineData("in OP Auto Clicker change the click button to middle", "Middle", null)]
    [InlineData("in OP Auto Clicker set the button to left click", "Left", null)]
    [InlineData("in OP Auto Clicker change the mouse button to right button", "Right", null)]
    [InlineData("in OP Auto Clicker change mouse button from middle to left", "Left", "Middle")]
    [InlineData("set the mouse button in op auto clicker to middle mouse button", "Middle", null)]
    [InlineData("in OP Auto Clicker change the click button to the right", "Right", null)]
    public void Op_MouseButton(string transcript, string value, string? from)
    {
        Parsed(transcript, Op, "mouse_button", value, from);
    }

    [Theory]
    [InlineData("in OP Auto Clicker change the click type from single to double", "Double", "Single")]
    [InlineData("in OP Auto Clicker change the click mode to double click", "Double", null)]
    [InlineData("in OP Auto Clicker set type of click to single click", "Single", null)]
    [InlineData("in OP Auto Clicker change the click type to single", "Single", null)]
    [InlineData("in OP Auto Clicker set the click type to double", "Double", null)]
    [InlineData("in OP Auto Clicker change the click style to one click", "Single", null)]
    [InlineData("in OP Auto Clicker change the clicking type to two clicks", "Double", null)]
    public void Op_ClickType(string transcript, string value, string? from)
    {
        Parsed(transcript, Op, "click_type", value, from);
    }

    [Fact]
    public void Op_FromValue_IsPreservedEvenWhenItCannotBeCurrent()
    {
        Parsed("in OP Auto Clicker change the click interval from 500 to 300", Op, "click_interval_ms", "300", "500");
        // An unparseable spoken "from" is ignored (it is only a hint); the instruction still applies.
        Parsed("in OP Auto Clicker change the click interval from banana to 300", Op, "click_interval_ms", "300");
        Parsed("in OP Auto Clicker change the click interval from 1000 to 300", Op, "click_interval_ms", "300");
    }

    [Theory]
    [InlineData("in OP Auto Clicker change the click interval to 1000")]
    [InlineData("in OP Auto Clicker change the click interval to -1")]
    [InlineData("in OP Auto Clicker change the click interval to banana")]
    [InlineData("in OP Auto Clicker change the click interval to 12.5")]
    [InlineData("in OP Auto Clicker change the click interval to 300 seconds")]
    [InlineData("in OP Auto Clicker change the click interval to 300 ms extra")]
    [InlineData("in OP Auto Clicker change the click interval")]
    [InlineData("in OP Auto Clicker change the click interval from 200")]
    [InlineData("in OP Auto Clicker change random offset to 1000")]
    [InlineData("in OP Auto Clicker change random offset to -1")]
    [InlineData("in OP Auto Clicker change repeat count to 0")]
    [InlineData("in OP Auto Clicker change repeat count to 1000000")]
    [InlineData("in OP Auto Clicker change repeat count to 5 ms")]
    [InlineData("in OP Auto Clicker change repeat count to 0 ms")]
    [InlineData("in OP Auto Clicker change cursor x to 100000")]
    [InlineData("in OP Auto Clicker change cursor y to -5")]
    [InlineData("in OP Auto Clicker change cursor x to 10 ms")]
    [InlineData("in OP Auto Clicker change the mouse button to purple")]
    [InlineData("in OP Auto Clicker change the click type to triple")]
    [InlineData("in OP Auto Clicker change the click type to 2")]
    public void Op_InvalidValues_AreRefusedWithAppAndSetting(string transcript)
    {
        var result = SmartActionParser.Parse(transcript);
        Assert.Equal(SmartParseStatus.UnsupportedValue, result.Status);
        Assert.Equal(Op, result.AppId);
        Assert.NotNull(result.SettingId);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
    }

    [Fact]
    public void Op_OutOfRangeMessageIsHelpful()
    {
        var click = SmartActionParser.Parse("in OP Auto Clicker change the click interval to 1000");
        Assert.Contains("0 to 999", click.Message);
        Assert.Contains("Click interval", click.Message);

        var repeat = SmartActionParser.Parse("in OP Auto Clicker change repeat count to 0");
        Assert.Contains("1 to 999,999", repeat.Message);

        var jitter = SmartActionParser.Parse("in OP Auto Clicker change random offset to 1000");
        Assert.Contains("0 to 999", jitter.Message);
    }

    // ----- Unknown settings: a clearly addressed known app must refuse, not fall through -----

    [Theory]
    [InlineData("in OP Auto Clicker change the start hotkey to F8")]
    [InlineData("in OP Auto Clicker change the hotkey from F8 to F9")]
    [InlineData("in OP Auto Clicker change the stop hotkey to F10")]
    [InlineData("in OP Auto Clicker change the repeat until stopped to on")]
    [InlineData("in OP Auto Clicker change the stop button to space")]
    [InlineData("in OP Auto Clicker change the hours to 1")]
    [InlineData("in OP Auto Clicker change the volume to 30")]
    [InlineData("in OP Auto Clicker change the widget to 5")]
    [InlineData("in auto clicker change the recording hotkey to F2")]
    [InlineData("change the start hotkey in op auto clicker to F8")]
    [InlineData("in OP Auto Clicker enable the hotkey setting")]
    public void Op_UnknownSettings_AreUnknownSetting(string transcript)
    {
        var result = SmartActionParser.Parse(transcript);
        Assert.Equal(SmartParseStatus.UnknownSetting, result.Status);
        Assert.Equal(Op, result.AppId);
        Assert.Null(result.SettingId);
        Assert.Null(result.Value);
        Assert.Contains("OP Auto Clicker", result.Message);
        Assert.Contains("Supported settings are", result.Message);
    }

    [Theory]
    [InlineData("in Hex Voice Assistant change the wake phrase to hey jarvis")]
    [InlineData("in Hex Voice Assistant change the stop phrase to stop now")]
    [InlineData("in Hex Voice Assistant change the microphone to headset")]
    [InlineData("in Hex Voice Assistant change the start with windows setting to on")]
    [InlineData("in Hex Voice Assistant enable the screenshot prompt setting")]
    [InlineData("in Hex Voice Assistant change the hotkey to ctrl shift x")]
    [InlineData("in Hex Voice Assistant change the custom theme colour to red")]
    [InlineData("in Hex Voice Assistant change the push to talk shortcut to ctrl shift space")]
    [InlineData("in Hex Voice Assistant change the floating bubble position to top")]
    [InlineData("in Hex Voice Assistant change the volume to 30")]
    [InlineData("in this app set the widget to 5")]
    [InlineData("change the wake phrase in hex voice assistant to hey jarvis")]
    [InlineData("in Hex Voice Assistant turn on the wake phrase")]
    public void Hex_UnknownSettings_AreUnknownSetting(string transcript)
    {
        var result = SmartActionParser.Parse(transcript);
        Assert.Equal(SmartParseStatus.UnknownSetting, result.Status);
        Assert.Equal(Hex, result.AppId);
        Assert.Null(result.Value);
        Assert.Contains("Hex Voice Assistant", result.Message);
        Assert.Contains("Supported settings are", result.Message);
    }

    [Fact]
    public void UnknownSetting_MessageNamesTheRequestedSetting()
    {
        var result = SmartActionParser.Parse("in OP Auto Clicker change the start hotkey to F8");
        Assert.Contains("start hotkey", result.Message);
        Assert.Contains("click interval", result.Message);
    }

    // ----- 0.44 "open APP and ..." phrasing (parser only; launching a closed app is the UI's launch-first step) -----

    [Theory]
    [InlineData("Open OP Auto Clicker and change the milliseconds to 300.", "click_interval_ms", "300", null)]
    [InlineData("open op auto clicker and change the millisecond from 200 to 300", "click_interval_ms", "300", "200")]
    [InlineData("open OP Auto Clicker then set the mouse button to right", "mouse_button", "Right", null)]
    [InlineData("Open OP Auto Clicker and turn the click type to double", "click_type", "Double", null)]
    [InlineData("please open OP Auto Clicker and set the click interval to 300 ms", "click_interval_ms", "300", null)]
    [InlineData("open the OP Auto Clicker app, change the repeat count to 5", "repeat_count", "5", null)]
    [InlineData("could you open OP Auto Clicker and set the cursor x to 123 thanks", "cursor_x", "123", null)]
    [InlineData("open up op autoclicker and change the click speed to 250", "click_interval_ms", "250", null)]
    public void OpenApp_OpPhrases_Parse(string transcript, string settingId, string value, string? from)
    {
        Parsed(transcript, Op, settingId, value, from);
        Assert.True(SmartActionParser.Parse(transcript).OpensApp);
    }

    [Theory]
    [InlineData("open Hex Voice Assistant and change theme to Light", "theme", "Light")]
    [InlineData("open hex voice assistant and turn off compact volume bubble", "compact_volume_bubble", "false")]
    [InlineData("Open Hex Voice Assistant, change the silence grace to 1,000 ms.", "silence_grace_ms", "1000")]
    [InlineData("open this app and change the theme to Dark", "theme", "Dark")]
    [InlineData("open Hex Voice Assistant then turn the theme to Light", "theme", "Light")]
    public void OpenApp_HexPhrases_Parse(string transcript, string settingId, string value)
    {
        Parsed(transcript, Hex, settingId, value);
        Assert.True(SmartActionParser.Parse(transcript).OpensApp);
    }

    [Fact]
    public void OpensApp_IsOnlySetForTheOpenAppForm()
    {
        Assert.False(SmartActionParser.Parse("in OP Auto Clicker change the millisecond to 300").OpensApp);
        Assert.False(SmartActionParser.Parse("in Hex Voice Assistant change theme to Light").OpensApp);
        Assert.False(SmartActionParser.Parse("change theme in Hex Voice Assistant to Dark").OpensApp);
        Assert.False(SmartActionParser.Parse("turn on minimize to tray in this app").OpensApp);
        Assert.False(SmartActionParser.Parse("open OP Auto Clicker").OpensApp);
        Assert.False(SmartActionParser.Parse("open notepad and change the theme to Light").OpensApp);
    }

    [Fact]
    public void OpenApp_KnownAppWithUnsupportedSettingOrValue_IsRefused()
    {
        var unknown = SmartActionParser.Parse("open OP Auto Clicker and change the start hotkey to F8");
        Assert.Equal(SmartParseStatus.UnknownSetting, unknown.Status);
        Assert.Equal(Op, unknown.AppId);
        Assert.True(unknown.OpensApp);
        Assert.Contains("App actions", unknown.Message);
        Assert.Contains("Supported settings are", unknown.Message);

        var bad = SmartActionParser.Parse("open OP Auto Clicker and change the milliseconds to 1000");
        Assert.Equal(SmartParseStatus.UnsupportedValue, bad.Status);
        Assert.Equal(Op, bad.AppId);
        Assert.True(bad.OpensApp);

        var hexUnknown = SmartActionParser.Parse("open Hex Voice Assistant and change the wake phrase to hey jarvis");
        Assert.Equal(SmartParseStatus.UnknownSetting, hexUnknown.Status);
        Assert.Equal(Hex, hexUnknown.AppId);
        Assert.True(hexUnknown.OpensApp);
    }

    [Theory]
    [InlineData("in OP Auto Clicker turn the click type to double", "click_type", "Double")]
    [InlineData("in OP Auto Clicker switch the mouse button to right", "mouse_button", "Right")]
    [InlineData("in Hex Voice Assistant turn the theme to Light", "theme", "Light")]
    public void TurnTo_SettingValue_Forms(string transcript, string settingId, string value)
    {
        Parsed(transcript, transcript.Contains("Hex", StringComparison.Ordinal) ? Hex : Op, settingId, value);
        Assert.False(SmartActionParser.Parse(transcript).OpensApp);
    }

    // ----- NotSmart: unrecognised app, no app, or not a setting-change instruction -----

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("...")]
    [InlineData("please")]
    [InlineData("open notepad")]
    [InlineData("set volume to 30")]
    [InlineData("take a screenshot")]
    [InlineData("set a timer for 5 minutes")]
    [InlineData("what is 12 times 8")]
    [InlineData("lock")]
    [InlineData("minimize the window")]
    [InlineData("close notepad")]
    [InlineData("turn on the lights")]
    [InlineData("enable dark mode")]
    [InlineData("change the theme to dark")]
    [InlineData("open notepad in hex voice assistant")]
    [InlineData("open OP Auto Clicker")]
    [InlineData("open OP Auto Clicker.")]
    [InlineData("open Hex Voice Assistant")]
    [InlineData("open up OP Auto Clicker")]
    [InlineData("open notepad and change the font size to 12")]
    [InlineData("open notepad and change the theme to Light")]
    [InlineData("open Firefox and change the homepage to google")]
    [InlineData("open OP Auto Clicker and start clicking")]
    [InlineData("open OP Auto Clicker and press start")]
    [InlineData("open OP Auto Clicker and stop")]
    [InlineData("open OP Auto Clicker and change")]
    [InlineData("open OP Auto Clicker and turn on")]
    [InlineData("open OP Auto Clicker and play music")]
    [InlineData("open the app")]
    [InlineData("take a screenshot in hex voice assistant")]
    [InlineData("in hex voice assistant start listening")]
    [InlineData("in hex voice assistant stop listening")]
    [InlineData("in hex voice assistant open settings")]
    [InlineData("in hex voice assistant")]
    [InlineData("in op auto clicker")]
    [InlineData("in the hex voice assistant")]
    [InlineData("in OP Auto Clicker start clicking")]
    [InlineData("in OP Auto Clicker stop")]
    [InlineData("in OP Auto Clicker click the left button")]
    [InlineData("in OP Auto Clicker press start")]
    [InlineData("in OP Auto Clicker click start")]
    [InlineData("in OP Auto Clicker start the auto clicker")]
    [InlineData("in OP Auto Clicker pause clicking")]
    [InlineData("in OP Auto Clicker change")]
    [InlineData("in OP Auto Clicker turn on")]
    [InlineData("in OP Auto Clicker enable")]
    [InlineData("in hex voice assistant change")]
    [InlineData("in Notepad change the font size to 12")]
    [InlineData("in Firefox change the homepage to google")]
    [InlineData("in explorer turn off the preview pane")]
    [InlineData("in visual studio code change the theme to dark")]
    [InlineData("in chrome change the zoom to 100")]
    [InlineData("in op auto clicker plus change the millisecond to 300")]
    [InlineData("hello there, how are you")]
    public void NotSmart_NormalCommandsAndNonInstructions(string transcript)
    {
        var result = SmartActionParser.Parse(transcript);
        Assert.Equal(SmartParseStatus.NotSmart, result.Status);
        Assert.Null(result.AppId);
        Assert.Null(result.SettingId);
        Assert.Null(result.Value);
        Assert.Null(result.Message);
    }

    [Fact]
    public void NullTranscript_IsNotSmart()
    {
        var result = SmartActionParser.Parse(null);
        Assert.Equal(SmartParseStatus.NotSmart, result.Status);
        Assert.False(result.IsSmart);
    }

    [Fact]
    public void ParsedResult_IsSmartAndExposesItsDefinition()
    {
        var result = SmartActionParser.Parse("in OP Auto Clicker change the millisecond from 200 to 300");
        Assert.True(result.IsSmart);
        Assert.Equal("Click interval (milliseconds)", result.Setting!.DisplayName);
        Assert.Equal(Op, result.Setting.AppId);
    }

    [Fact]
    public void NotSmart_IsNotSmart()
    {
        Assert.False(SmartParseResult.NotSmart.IsSmart);
        Assert.Equal(SmartParseStatus.NotSmart, SmartParseResult.NotSmart.Status);
    }
}
