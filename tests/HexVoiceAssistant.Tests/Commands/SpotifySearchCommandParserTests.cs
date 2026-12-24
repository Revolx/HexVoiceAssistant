using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SpotifySearchCommandParserTests
{
    private static string? Parse(string? transcript)
    {
        Assert.True(SpotifySearchCommandParser.TryParse(transcript, out var command));
        return command!.Query;
    }

    private static void AssertNotSpotify(string? transcript) => Assert.False(SpotifySearchCommandParser.TryParse(transcript, out _));

    [Theory]
    [InlineData("on spotify play christmas jingles", "christmas jingles")]
    [InlineData("on Spotify, play Christmas Jingles!", "christmas jingles")]
    [InlineData("on the spotify app play silent night", "silent night")]
    [InlineData("on spotify play jingle bells by mariah carey", "jingle bells by mariah carey")]
    [InlineData("play christmas jingles on spotify", "christmas jingles")]
    [InlineData("play silent night on Spotify please", "silent night")]
    [InlineData("play jingle bells by mariah carey on spotify", "jingle bells by mariah carey")]
    [InlineData("play christmas jingles on the spotify app", "christmas jingles")]
    [InlineData("spotify play christmas jingles", "christmas jingles")]
    [InlineData("spotify play jingle bells by mariah carey", "jingle bells by mariah carey")]
    [InlineData("plays christmas jingles on spotify", "christmas jingles")]
    [InlineData("playing silent night in spotify", "silent night")]
    [InlineData("can you play christmas jingles on spotify", "christmas jingles")]
    [InlineData("Hey computer, on spotify play christmas jingles", "christmas jingles")]
    [InlineData("on spotify search for christmas jingles", "christmas jingles")]
    [InlineData("on spotify search christmas jingles", "christmas jingles")]
    [InlineData("spotify search for christmas jingles", "christmas jingles")]
    [InlineData("spotify search christmas jingles", "christmas jingles")]
    [InlineData("search spotify for christmas jingles", "christmas jingles")]
    [InlineData("search spotify christmas jingles", "christmas jingles")]
    [InlineData("search christmas jingles on spotify", "christmas jingles")]
    [InlineData("search for christmas jingles on spotify", "christmas jingles")]
    [InlineData("look up christmas jingles on spotify", "christmas jingles")]
    public void SearchPhrases_ExtractQuery(string transcript, string expected)
    {
        Assert.Equal(expected, Parse(transcript));
    }

    [Theory]
    [InlineData("on spotify play")]
    [InlineData("spotify play")]
    [InlineData("on spotify play music")]
    [InlineData("on spotify play some music")]
    [InlineData("on spotify play a song")]
    [InlineData("play music on spotify")]
    [InlineData("play some songs on spotify")]
    [InlineData("play on spotify")]
    [InlineData("play music on the spotify app")]
    [InlineData("on spotify resume")]
    [InlineData("resume music on spotify")]
    [InlineData("spotify play something")]
    public void EmptyOrGenericQuery_IsPlainMediaPlay(string transcript)
    {
        Assert.Equal(string.Empty, Parse(transcript));
        Assert.True(SpotifySearchCommandParser.TryParse(transcript, out var command));
        Assert.True(command!.IsPlainMediaPlay);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("play spotify")]
    [InlineData("Play Spotify.")]
    [InlineData("open spotify")]
    [InlineData("opens spotify")]
    [InlineData("spotify")]
    [InlineData("on spotify")]
    [InlineData("spotify open")]
    [InlineData("spotify search")]
    [InlineData("spotify search for")]
    [InlineData("on spotify search for")]
    [InlineData("pause spotify")]
    [InlineData("play christmas jingles")]
    [InlineData("play christmas jingles by mariah carey")]
    [InlineData("what is spotify")]
    [InlineData("search spotify")]
    public void NonSpotifySearchPhrases_AreNotMatched(string? transcript)
    {
        AssertNotSpotify(transcript);
    }

    [Fact]
    public void OverlongQuery_IsRejected()
    {
        var tooLong = "play " + new string('a', SpotifySearchCommandParser.MaxQueryLength + 1) + " on spotify";
        AssertNotSpotify(tooLong);
        var atLimit = "play " + new string('a', SpotifySearchCommandParser.MaxQueryLength) + " on spotify";
        Assert.Equal(SpotifySearchCommandParser.MaxQueryLength, Parse(atLimit)!.Length);
    }

    [Fact]
    public void PlainPlaySpotify_StillParsesAsExistingMediaApp()
    {
        var command = SystemCommandParser.Parse("play spotify");
        Assert.NotNull(command);
        Assert.Equal(SystemCommandKind.MediaApp, command!.Kind);
        Assert.Equal("spotify", command.AppTarget);
        Assert.False(command.Pause);
        AssertNotSpotify("play spotify");
        AssertNotSpotify("pause spotify");
    }
}
