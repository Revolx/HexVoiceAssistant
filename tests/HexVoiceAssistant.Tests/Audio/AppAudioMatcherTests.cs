using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>0.53 pure app-to-audio-session resolver: exact/alias matching, multi-session grouping and ambiguity.</summary>
public class AppAudioMatcherTests
{
    private static AppAudioSession Session(string key, string process, string display, int percent = 50, bool muted = false, int pid = 1000, string[]? candidates = null) =>
        new(key, pid, process, display, candidates ?? new[] { process, display }, percent, muted);

    private static AppEntry Entry(string name, string[]? aliases = null, string[]? processes = null) =>
        new(name, "app.exe", aliases ?? Array.Empty<string>(), processes ?? Array.Empty<string>());

    [Fact]
    public void ExactProcessName_MatchesEverySessionOfTheApp_AcrossProcessIds()
    {
        var sessions = new[]
        {
            Session("c1", "chrome", "Google Chrome", pid: 1000),
            Session("c2", "chrome", "Google Chrome", pid: 1001),
            Session("s1", "spotify", "Spotify", pid: 2000),
        };

        var match = AppAudioMatcher.Find(sessions, "chrome");

        Assert.Equal(AppAudioMatchKind.Match, match.Kind);
        Assert.Equal("Google Chrome", match.DisplayName);
        Assert.Equal(new[] { "c1", "c2" }, match.Sessions!.Select(s => s.Key).ToArray());
    }

    [Fact]
    public void FriendlyDisplayName_AndWholeWord_TargetMatch()
    {
        var sessions = new[] { Session("e1", "msedge", "Microsoft Edge", candidates: new[] { "Microsoft Edge", "msedge" }) };

        Assert.Equal(AppAudioMatchKind.Match, AppAudioMatcher.Find(sessions, "Microsoft Edge").Kind);
        Assert.Equal(AppAudioMatchKind.Match, AppAudioMatcher.Find(sessions, "edge").Kind);
        Assert.Equal("Microsoft Edge", AppAudioMatcher.Find(sessions, "edge").DisplayName);
        Assert.Equal(AppAudioMatchKind.None, AppAudioMatcher.Find(sessions, "chrome").Kind);
    }

    [Theory]
    [InlineData("Chrome")]
    [InlineData("chrome")]
    [InlineData("CHROME")]
    [InlineData("Chrome's")]
    [InlineData("the Chrome app")]
    [InlineData("my Chrome")]
    [InlineData("Chrome browser")]
    [InlineData("chrome.exe")]
    public void CasePossessiveArticleAndExeSuffix_AllResolveToTheSameApp(string target)
    {
        var sessions = new[] { Session("c1", "chrome", "Google Chrome", candidates: new[] { "chrome", "Google Chrome" }) };
        var match = AppAudioMatcher.Find(sessions, target);
        Assert.Equal(AppAudioMatchKind.Match, match.Kind);
        Assert.Equal("c1", Assert.Single(match.Sessions!).Key);
    }

    [Fact]
    public void ConfiguredCatalogAlias_AndProcessName_ResolveTheApp_EvenWhenSpokenNameIsNotInTheSession()
    {
        var sessions = new[] { Session("s1", "spotify", "Spotify") };
        var mapped = Entry("Spotify Music", aliases: new[] { "music app", "tunes" }, processes: new[] { "spotify" });

        Assert.Equal("s1", Assert.Single(AppAudioMatcher.Find(sessions, "music app", mapped).Sessions!).Key);
        Assert.Equal("s1", Assert.Single(AppAudioMatcher.Find(sessions, "tunes", mapped).Sessions!).Key);
        Assert.Equal(AppAudioMatchKind.Match, AppAudioMatcher.Find(sessions, "Spotify Music", mapped).Kind);
        // Without the catalog, an unrelated alias is not guessed from thin air.
        Assert.Equal(AppAudioMatchKind.None, AppAudioMatcher.Find(sessions, "music app").Kind);
    }

    [Fact]
    public void ExactName_BeatsAWordContainmentCandidate()
    {
        var sessions = new[]
        {
            Session("c1", "chrome", "Google Chrome"),
            Session("b1", "chrome beta", "Chrome Beta"),
        };

        var match = AppAudioMatcher.Find(sessions, "chrome");

        Assert.Equal(AppAudioMatchKind.Match, match.Kind);
        Assert.Equal(new[] { "c1" }, match.Sessions!.Select(s => s.Key).ToArray());
    }

    [Fact]
    public void TwoDifferentAppsMatchingEqually_IsAmbiguous_AndSelectsNothing()
    {
        var sessions = new[]
        {
            Session("g1", "gc", "Google Chrome"),
            Session("b1", "cb", "Chrome Beta"),
        };

        var match = AppAudioMatcher.Find(sessions, "chrome");

        Assert.Equal(AppAudioMatchKind.Ambiguous, match.Kind);
        Assert.Null(match.Sessions);
        Assert.Equal(new[] { "Google Chrome", "Chrome Beta" }, match.Candidates!.ToArray());
    }

    [Fact]
    public void NoSession_MissingApp_BlankTarget_AndSystemSounds()
    {
        Assert.Equal(AppAudioMatchKind.None, AppAudioMatcher.Find(Array.Empty<AppAudioSession>(), "chrome").Kind);
        var sessions = new[] { Session("c1", "chrome", "Google Chrome") };
        Assert.Equal(AppAudioMatchKind.None, AppAudioMatcher.Find(sessions, "spotify").Kind);
        Assert.Equal(AppAudioMatchKind.None, AppAudioMatcher.Find(sessions, "   ").Kind);
        Assert.Equal(AppAudioMatchKind.None, AppAudioMatcher.Find(sessions, null).Kind);

        var withSystem = sessions.Append(Session("sys", "system sounds", "System Sounds")).ToArray();
        var systemMatch = AppAudioMatcher.Find(withSystem, "system sounds");
        Assert.Equal(AppAudioMatchKind.Match, systemMatch.Kind);
        Assert.Equal("sys", Assert.Single(systemMatch.Sessions!).Key);
    }

    [Fact]
    public void ForAll_ReturnsEverySession_UnderTheAllAudioDisplay()
    {
        var sessions = new[] { Session("c1", "chrome", "Chrome"), Session("s1", "spotify", "Spotify") };
        var match = AppAudioMatch.ForAll(sessions);
        Assert.Equal(AppAudioMatchKind.Match, match.Kind);
        Assert.Equal(AppAudioText.AllAudioDisplay, match.DisplayName);
        Assert.Equal(new[] { "c1", "s1" }, match.Sessions!.Select(s => s.Key).ToArray());
    }

    [Theory]
    [InlineData("all audio")]
    [InlineData("all sound")]
    [InlineData("all sounds")]
    [InlineData("all apps")]
    [InlineData("all applications")]
    [InlineData("everything")]
    [InlineData("Everything")]
    [InlineData("everything audio")]
    [InlineData("all volume")]
    [InlineData("all of them")]
    [InlineData("all of audio")]
    [InlineData("all the audio")]
    [InlineData("all of the audio")]
    [InlineData("the all audio")]
    [InlineData("everything's")]
    public void AllAudioTargets_AreRecognised(string target) => Assert.True(AppAudioTargets.IsAll(target), target);

    [Theory]
    [InlineData("chrome")]
    [InlineData("Spotify")]
    [InlineData("all audio player")]
    [InlineData("alloy")]
    [InlineData("wall of sound")]
    [InlineData("everything else")]
    [InlineData("")]
    [InlineData(null)]
    public void OrdinaryAppNames_AreNotAllAudioTargets(string? target) => Assert.False(AppAudioTargets.IsAll(target), target ?? "<null>");

    [Theory]
    [InlineData("Chrome's", "chrome")]
    [InlineData("  The Chrome App  ", "chrome app")]
    [InlineData("my Spotify", "spotify")]
    [InlineData("Chrome for me", "chrome")]
    [InlineData("Google Chrome", "google chrome")]
    [InlineData("Chrome.exe", "chrome exe")]
    [InlineData("", "")]
    public void Clean_NormalisesSpokenTargets(string raw, string expected) => Assert.Equal(expected, AppAudioTargets.Clean(raw));
}
