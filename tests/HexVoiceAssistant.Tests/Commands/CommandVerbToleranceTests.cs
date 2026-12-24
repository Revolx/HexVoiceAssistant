using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>0.47: leading-verb inflection tolerance (opens -> open, closes -> close, plays -> play, ...) across
/// the command parsers, without ever rewriting app names, targets or media queries.</summary>
public class CommandVerbToleranceTests
{
    private static VoiceAction Parse(string? transcript) => VoiceCommandParser.Parse(transcript, TestSupport.Catalog);

    [Theory]
    [InlineData("opens spotify", "open spotify")]
    [InlineData("Opened Spotify", "open spotify")]
    [InlineData("OPENING Spotify", "open spotify")]
    [InlineData("closes spotify", "close spotify")]
    [InlineData("closed spotify", "close spotify")]
    [InlineData("closing spotify", "close spotify")]
    [InlineData("minimises spotify", "minimize spotify")]
    [InlineData("Minimized spotify", "minimize spotify")]
    [InlineData("maximises spotify", "maximize spotify")]
    [InlineData("maximized spotify", "maximize spotify")]
    [InlineData("plays spotify", "play spotify")]
    [InlineData("played spotify", "play spotify")]
    [InlineData("playing spotify", "play spotify")]
    [InlineData("pauses spotify", "pause spotify")]
    [InlineData("paused spotify", "pause spotify")]
    [InlineData("resumes spotify", "resume spotify")]
    [InlineData("switches to spotify", "switch to spotify")]
    [InlineData("focuses spotify", "focus spotify")]
    [InlineData("launches spotify", "launch spotify")]
    [InlineData("starts spotify", "start spotify")]
    [InlineData("goes to spotify", "go to spotify")]
    [InlineData("hides spotify", "hide spotify")]
    [InlineData("locks my computer", "lock my computer")]
    [InlineData("restarts the pc", "restart the pc")]
    [InlineData("sets the volume to 30", "set the volume to 30")]
    [InlineData("turns the volume up", "turn the volume up")]
    [InlineData("clears the recycle bin", "clear the recycle bin")]
    [InlineData("takes a screenshot", "take a screenshot")]
    [InlineData("mutes the volume", "mute the volume")]
    [InlineData("unmutes", "unmute")]
    [InlineData("shows desktop", "show desktop")]
    [InlineData("brings up spotify", "bring up spotify")]
    [InlineData("fires up spotify", "fire up spotify")]
    [InlineData("searches google for cats", "search google for cats")]
    [InlineData("googles cats", "google cats")]
    [InlineData("calculates 12 plus 8", "calculate 12 plus 8")]
    [InlineData("works out 12 times 8", "work out 12 times 8")]
    [InlineData("cancels the timer", "cancel the timer")]
    [InlineData("sets a timer for 5 minutes", "set a timer for 5 minutes")]
    public void PrepareCommandText_CanonicalisesLeadingVerbInflections(string input, string expected)
    {
        Assert.Equal(expected, VoiceCommandText.PrepareCommandText(input));
    }

    [Theory]
    [InlineData("open openai", "open openai")]
    [InlineData("opens openai", "open openai")]
    [InlineData("open spotify open", "open spotify open")]
    [InlineData("spotify open", "spotify open")]
    [InlineData("open red dead redemption", "open red dead redemption")]
    [InlineData("red dead redemption", "red dead redemption")]
    [InlineData("open play store", "open play store")]
    [InlineData("open sets", "open sets")]
    [InlineData("open the open source app", "open the open source app")]
    [InlineData("play red dead redemption", "play red dead redemption")]
    [InlineData("play silent night on spotify", "play silent night on spotify")]
    [InlineData("on spotify play christmas jingles", "on spotify play christmas jingles")]
    [InlineData("open smart watch", "open smart watch")]
    [InlineData("clean the screen", "clean the screen")]
    [InlineData("power off the pc", "power off the pc")]
    [InlineData("plan a trip", "plan a trip")]
    public void PrepareCommandText_NeverRewritesTargetsOrQueries(string input, string expected)
    {
        Assert.Equal(expected, VoiceCommandText.PrepareCommandText(input));
    }

    [Theory]
    [InlineData("clsoe spotify", "close spotify")]
    [InlineData("opnes spotify", "open spotify")]
    [InlineData("paly spotify", "play spotify")]
    [InlineData("opne spotify", "open spotify")]
    [InlineData("stpo the timer", "stop the timer")]
    [InlineData("luanch spotify", "launch spotify")]
    [InlineData("seach spotify", "search spotify")]
    [InlineData("restar the pc", "restart the pc")]
    public void PrepareCommandText_CorrectsSafeOneEditLeadingVerbTypos(string input, string expected)
    {
        Assert.Equal(expected, VoiceCommandText.PrepareCommandText(input));
    }

    [Theory]
    [InlineData("smart watch", "smart watch")]
    [InlineData("clean the screen", "clean the screen")]
    [InlineData("power off the pc", "power off the pc")]
    [InlineData("cause problems", "cause problems")]
    [InlineData("enter the matrix", "enter the matrix")]
    public void PrepareCommandText_DoesNotCorrectExcludedCommonWords(string input, string expected)
    {
        Assert.Equal(expected, VoiceCommandText.PrepareCommandText(input));
    }

    [Theory]
    [InlineData("opens spotify's", "spotify")]
    [InlineData("opens spotify", "spotify")]
    [InlineData("opened openai", "openai")]
    [InlineData("launches spotify", "spotify")]
    [InlineData("starts spotify", "spotify")]
    [InlineData("goes to spotify", "spotify")]
    [InlineData("open spotify open", "spotify open")]
    [InlineData("red dead redemption", "red dead redemption")]
    public void GetFallbackOpenTarget_AcceptsInflectedLaunchVerbs_AndKeepsTargetsIntact(string transcript, string expected)
    {
        Assert.Equal(expected, VoiceCommandParser.GetFallbackOpenTarget(transcript));
    }

    [Theory]
    [InlineData("closes spotify", "spotify")]
    [InlineData("closed spotify", "spotify")]
    [InlineData("closing spotify's", "spotify")]
    [InlineData("shuts down spotify", "spotify")]
    public void GetCloseTarget_AcceptsInflectedCloseVerbs(string transcript, string expected)
    {
        Assert.Equal(expected, VoiceCommandParser.GetCloseTarget(transcript));
    }

    [Theory]
    [InlineData("opens chrome", "Chrome")]
    [InlineData("opened chrome", "Chrome")]
    [InlineData("launches chrome", "Chrome")]
    [InlineData("starts chrome", "Chrome")]
    [InlineData("goes to chrome", "Chrome")]
    public void OpenApplication_AcceptsInflectedLeadingVerbs(string transcript, string expectedName)
    {
        var action = Parse(transcript);
        Assert.Equal(VoiceActionKind.OpenApplication, action.Kind);
        Assert.Equal(expectedName, action.App!.Name);
    }

    [Theory]
    [InlineData("closes chrome", "Chrome")]
    [InlineData("closed chrome", "Chrome")]
    [InlineData("closing chrome", "Chrome")]
    [InlineData("shuts down chrome", "Chrome")]
    public void CloseApplication_AcceptsInflectedLeadingVerbs(string transcript, string expectedName)
    {
        var action = Parse(transcript);
        Assert.Equal(VoiceActionKind.CloseApplication, action.Kind);
        Assert.Equal(expectedName, action.App!.Name);
    }

    [Fact]
    public void VoiceCommandParser_InflectedBuiltInsAndMinimize()
    {
        Assert.Equal(VoiceActionKind.LockComputer, Parse("locks my computer").Kind);
        Assert.Equal(VoiceActionKind.ShowDesktop, Parse("shows desktop").Kind);
        Assert.Equal(VoiceActionKind.ShowDesktop, Parse("goes to desktop").Kind);
        Assert.Equal(VoiceActionKind.OpenFileExplorer, Parse("opens file explorer").Kind);
        Assert.Equal(VoiceActionKind.OpenTaskManager, Parse("opens task manager").Kind);
        Assert.Equal(VoiceActionKind.OpenDownloads, Parse("opens downloads").Kind);
        var hide = Parse("hides chrome");
        Assert.Equal(VoiceActionKind.MinimizeApplication, hide.Kind);
        Assert.Equal("Chrome", hide.App!.Name);
    }

    [Fact]
    public void SystemCommandParser_InflectedVerbForms()
    {
        var play = SystemCommandParser.Parse("plays spotify");
        Assert.NotNull(play);
        Assert.Equal(SystemCommandKind.MediaApp, play!.Kind);
        Assert.Equal("spotify", play.AppTarget);
        Assert.False(play.Pause);
        var pause = SystemCommandParser.Parse("pauses spotify");
        Assert.NotNull(pause);
        Assert.Equal(SystemCommandKind.MediaApp, pause!.Kind);
        Assert.True(pause.Pause);

        Assert.Equal(SystemCommandKind.MediaPlayPause, SystemCommandParser.Parse("resumes")!.Kind);
        Assert.Equal(SystemCommandKind.MediaNext, SystemCommandParser.Parse("skips the song")!.Kind);
        Assert.Equal(SystemCommandKind.VolumeUp, SystemCommandParser.Parse("turns the volume up")!.Kind);
        Assert.Equal(SystemCommandKind.VolumeDown, SystemCommandParser.Parse("lowers the volume")!.Kind);
        Assert.Equal(30, SystemCommandParser.Parse("sets the volume to 30")!.Value);
        Assert.Equal(SystemCommandKind.Mute, SystemCommandParser.Parse("mutes the volume")!.Kind);
        Assert.Equal(SystemCommandKind.Unmute, SystemCommandParser.Parse("unmutes the volume")!.Kind);
        Assert.Equal(SystemCommandKind.Screenshot, SystemCommandParser.Parse("takes a screenshot")!.Kind);
        Assert.Equal(SystemCommandKind.EmptyRecycleBin, SystemCommandParser.Parse("clears the recycle bin")!.Kind);
        Assert.Equal(SystemCommandKind.Restart, SystemCommandParser.Parse("restarts the computer")!.Kind);
        Assert.Equal(SystemCommandKind.Shutdown, SystemCommandParser.Parse("shuts down the pc")!.Kind);
        Assert.Equal(SystemCommandKind.OpenSettingsPage, SystemCommandParser.Parse("opens bluetooth settings")!.Kind);
        Assert.Equal("bluetooth", SystemCommandParser.Parse("opens bluetooth settings")!.Key);
        Assert.Equal(SystemCommandKind.OpenSystemFolder, SystemCommandParser.Parse("opens documents")!.Kind);
        Assert.Equal(SystemCommandKind.WindowMaximize, SystemCommandParser.Parse("maximises chrome")!.Kind);
        Assert.Equal("chrome", SystemCommandParser.Parse("maximises chrome")!.AppTarget);
        Assert.Equal(SystemCommandKind.WindowSnapLeft, SystemCommandParser.Parse("snaps chrome left")!.Kind);
        Assert.Equal("chrome", SystemCommandParser.Parse("centres chrome")!.AppTarget);
        Assert.Null(SystemCommandParser.Parse("powers off the pc"));
    }

    [Fact]
    public void Calculator_WebSearch_Timer_AcceptInflectedLeadingVerbs()
    {
        Assert.True(CalculatorCommandParser.TryParse("works out 12 times 8", out var works));
        Assert.Equal("12 * 8", works!.Expression);
        Assert.True(CalculatorCommandParser.TryParse("calculates 12 plus 8", out var calculates));
        Assert.Equal("12 + 8", calculates!.Expression);
        Assert.True(CalculatorCommandParser.TryParse("computes 6 minus 2", out var computes));
        Assert.Equal("6 - 2", computes!.Expression);

        Assert.True(WebSearchCommandParser.TryParse("googles 7zip", out var googles));
        Assert.Equal(WebSearchProvider.Google, googles!.Provider);
        Assert.Equal("7zip", googles.Query);
        Assert.True(WebSearchCommandParser.TryParse("searches youtube for lofi beats", out var searches));
        Assert.Equal(WebSearchProvider.YouTube, searches!.Provider);
        Assert.Equal("lofi beats", searches.Query);

        Assert.True(TimerCommandParser.TryParse("sets a timer for 5 minutes", out var timer));
        Assert.Equal(TimerCommandKind.Start, timer!.Kind);
        Assert.Equal(TimeSpan.FromMinutes(5), timer.Duration);
        Assert.True(TimerCommandParser.TryParse("cancels the timer", out var cancel));
        Assert.Equal(TimerCommandKind.Cancel, cancel!.Kind);

        // "play spotify" stays an app/media command, never a Spotify text search.
        Assert.False(SpotifySearchCommandParser.TryParse("play spotify", out _));
    }
}
