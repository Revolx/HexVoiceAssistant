using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class VoiceCommandParserApplicationTests
{
    private static VoiceAction Parse(string? transcript) => VoiceCommandParser.Parse(transcript, TestSupport.Catalog);

    private static void AssertOpens(string transcript, string expectedName)
    {
        var action = Parse(transcript);
        Assert.Equal(VoiceActionKind.OpenApplication, action.Kind);
        var app = Assert.IsType<AppEntry>(action.App);
        Assert.Equal(expectedName, app.Name);
    }

    private static void AssertCloses(string transcript, string expectedName)
    {
        var action = Parse(transcript);
        Assert.Equal(VoiceActionKind.CloseApplication, action.Kind);
        var app = Assert.IsType<AppEntry>(action.App);
        Assert.Equal(expectedName, app.Name);
    }

    private static void AssertUnmatched(string transcript)
    {
        var action = Parse(transcript);
        Assert.Equal(VoiceActionKind.Unmatched, action.Kind);
        Assert.Null(action.App);
    }

    // Regression: close commands for multi-word apps used to be parsed as launches
    // (for example "close vs code" opening VS Code instead of closing it).
    [Theory]
    [InlineData("close vs code", "VS Code")]
    [InlineData("Close VS Code.", "VS Code")]
    [InlineData("close visual studio code", "VS Code")]
    [InlineData("close vscode", "VS Code")]
    [InlineData("close code", "VS Code")]
    [InlineData("close google chrome", "Chrome")]
    [InlineData("close chrome browser", "Chrome")]
    [InlineData("close chrome", "Chrome")]
    [InlineData("close task manager", "Task Manager")]
    [InlineData("close taskmanager", "Task Manager")]
    [InlineData("close op auto clicker", "OP Auto Clicker")]
    [InlineData("close op autoclicker", "OP Auto Clicker")]
    [InlineData("close auto clicker", "OP Auto Clicker")]
    [InlineData("close discord", "Discord")]
    [InlineData("shut down discord", "Discord")]
    [InlineData("shut down vs code", "VS Code")]
    [InlineData("quit notepad", "Notepad")]
    [InlineData("exit calculator", "Calculator")]
    [InlineData("close steam", "Steam")]
    [InlineData("close edge", "Edge")]
    [InlineData("close microsoft edge", "Edge")]
    [InlineData("Can you close Discord?", "Discord")]
    [InlineData("Hey Computer, close google chrome.", "Chrome")]
    [InlineData("close chrome please", "Chrome")]
    [InlineData("close chrome for me", "Chrome")]
    [InlineData("Close the chrome app.", "Chrome")]
    public void CloseCommands_ResolveToCloseApplication(string transcript, string expectedName)
    {
        AssertCloses(transcript, expectedName);
    }

    [Theory]
    [InlineData("discord", "Discord")]
    [InlineData("steam", "Steam")]
    [InlineData("chrome", "Chrome")]
    [InlineData("edge", "Edge")]
    [InlineData("notepad", "Notepad")]
    [InlineData("calculator", "Calculator")]
    [InlineData("vs code", "VS Code")]
    [InlineData("task manager", "Task Manager")]
    [InlineData("op auto clicker", "OP Auto Clicker")]
    public void CloseCommands_CoverEveryEmbeddedApplication(string appName, string expectedName)
    {
        AssertCloses("close " + appName, expectedName);
    }

    [Theory]
    [InlineData("close spotify")]
    [InlineData("close unknown app")]
    [InlineData("close nonexistent")]
    [InlineData("shut down roblox")]
    [InlineData("quit my browser")]
    [InlineData("exit the unknown program")]
    [InlineData("close settings")]
    [InlineData("close file explorer")]
    [InlineData("close downloads")]
    [InlineData("close")]
    public void CloseCommands_ForUnknownTargets_AreUnmatchedAndNeverLaunch(string transcript)
    {
        AssertUnmatched(transcript);
    }

    [Theory]
    [InlineData("open chrome", "Chrome")]
    [InlineData("open Chrome", "Chrome")]
    [InlineData("Open Chrome!", "Chrome")]
    [InlineData("open up chrome", "Chrome")]
    [InlineData("fire up chrome", "Chrome")]
    [InlineData("bring up chrome", "Chrome")]
    [InlineData("launch chrome", "Chrome")]
    [InlineData("start chrome", "Chrome")]
    [InlineData("run chrome", "Chrome")]
    [InlineData("load chrome", "Chrome")]
    [InlineData("can you launch steam", "Steam")]
    [InlineData("Can you launch Steam please?", "Steam")]
    [InlineData("Could you fire up Steam for me?", "Steam")]
    [InlineData("Would you bring up Chrome for me please?", "Chrome")]
    [InlineData("I want you to open Chrome", "Chrome")]
    [InlineData("I need you to launch Discord", "Discord")]
    [InlineData("Hey Computer, open Chrome", "Chrome")]
    [InlineData("Okay Computer, fire up steam", "Steam")]
    [InlineData("open the chrome app", "Chrome")]
    [InlineData("open up the chrome app", "Chrome")]
    [InlineData("open the op auto clicker application", "OP Auto Clicker")]
    [InlineData("launch the task manager app", "Task Manager")]
    public void OpenCommands_ResolveToOpenApplication(string transcript, string expectedName)
    {
        AssertOpens(transcript, expectedName);
    }

    [Theory]
    [InlineData("OP Auto Clicker", "OP Auto Clicker")]
    [InlineData("op auto clicker", "OP Auto Clicker")]
    [InlineData("google chrome", "Chrome")]
    [InlineData("Google Chrome", "Chrome")]
    [InlineData("visual studio code", "VS Code")]
    [InlineData("vscode", "VS Code")]
    [InlineData("code", "VS Code")]
    [InlineData("microsoft edge", "Edge")]
    [InlineData("edge browser", "Edge")]
    [InlineData("chrome browser", "Chrome")]
    [InlineData("op autoclicker", "OP Auto Clicker")]
    [InlineData("auto clicker", "OP Auto Clicker")]
    [InlineData("notepad", "Notepad")]
    [InlineData("calculator", "Calculator")]
    [InlineData("steam", "Steam")]
    [InlineData("discord", "Discord")]
    public void BareApplicationNames_ResolveToOpenApplication(string transcript, string expectedName)
    {
        AssertOpens(transcript, expectedName);
    }

    [Theory]
    [InlineData("open chrome please", "Chrome")]
    [InlineData("open Chrome for me", "Chrome")]
    [InlineData("open Chrome for me please", "Chrome")]
    [InlineData("open Chrome for me, please!", "Chrome")]
    [InlineData("chrome for me", "Chrome")]
    [InlineData("chrome please", "Chrome")]
    [InlineData("launch steam for me", "Steam")]
    [InlineData("launch steam for me please", "Steam")]
    [InlineData("can you open the chrome app for me please?", "Chrome")]
    [InlineData("Hey Computer, open chrome for me please.", "Chrome")]
    [InlineData("Hey Computer, bring up google chrome browser for me.", "Chrome")]
    public void OpenCommands_IgnoreTrailingForMeAndPlease(string transcript, string expectedName)
    {
        AssertOpens(transcript, expectedName);
    }

    // AppCatalog fuzzy matching uses word overlap with a 0.66 threshold. A two-of-three
    // word match scores 0.667 and resolves; matches below the threshold do not.
    [Theory]
    [InlineData("open op clicker", "OP Auto Clicker")]
    [InlineData("op clicker", "OP Auto Clicker")]
    [InlineData("open op auto", "OP Auto Clicker")]
    [InlineData("open op auto clicker app", "OP Auto Clicker")]
    [InlineData("the op auto clicker app", "OP Auto Clicker")]
    [InlineData("open visual studio", "VS Code")]
    [InlineData("visual studio", "VS Code")]
    [InlineData("open google chrome browser", "Chrome")]
    [InlineData("open microsoft edge browser", "Edge")]
    public void OpenCommands_ResolveFuzzyVariantsAtOrAboveThreshold(string transcript, string expectedName)
    {
        AssertOpens(transcript, expectedName);
    }

    [Theory]
    [InlineData("open op")]
    [InlineData("open auto")]
    [InlineData("open clicker")]
    [InlineData("open google")]
    [InlineData("open visual")]
    [InlineData("open chrome edge")]
    [InlineData("open chrome and steam")]
    [InlineData("open code editor")]
    [InlineData("open the app")]
    [InlineData("open the door")]
    [InlineData("open spotify")]
    [InlineData("launch foobar")]
    [InlineData("open unknown application")]
    public void OpenCommands_BelowFuzzyThresholdOrUnknown_AreUnmatched(string transcript)
    {
        AssertUnmatched(transcript);
    }

    [Theory]
    [InlineData("open brave", "brave")]
    [InlineData("Open Brave Browser.", "brave browser")]
    [InlineData("open discord canary", "discord canary")]
    [InlineData("Hey Computer, open Brave please.", "brave")]
    [InlineData("launch the Brave Browser app for me", "the brave browser app")]
    [InlineData("brave", "brave")]
    [InlineData("open the door", "the door")]
    public void GetFallbackOpenTarget_ExtractsLaunchTarget(string transcript, string expected)
    {
        Assert.Equal(expected, VoiceCommandParser.GetFallbackOpenTarget(transcript));
    }

    [Theory]
    [InlineData("close brave")]
    [InlineData("shut down discord canary")]
    [InlineData("quit spotify")]
    [InlineData("exit the unknown program")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("...")]
    public void GetFallbackOpenTarget_ReturnsNullForCloseOrEmpty(string transcript)
    {
        Assert.Null(VoiceCommandParser.GetFallbackOpenTarget(transcript));
    }

    [Theory]
    [InlineData("open spotify")]
    [InlineData("launch foobar")]
    [InlineData("open unknown application")]
    public void OpenCommands_ForUnknownTargets_AreUnmatchedInParser(string transcript)
    {
        // The parser stays deterministic; the executor's Start Menu fallback decides whether an installed
        // shortcut exists for these. See AppLauncherTests and the UI fallback test.
        AssertUnmatched(transcript);
    }
}
