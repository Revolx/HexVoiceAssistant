using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class WebSearchCommandParserTests
{
    private static WebSearchCommand Parse(string transcript)
    {
        Assert.True(WebSearchCommandParser.TryParse(transcript, out var command), "Expected a web search: " + transcript);
        return command!;
    }

    [Theory]
    [InlineData("google 7zip", "7zip")]
    [InlineData("google for 7zip", "7zip")]
    [InlineData("Google 7zip", "7zip")]
    [InlineData("google search for 7zip", "7zip")]
    [InlineData("google search 7zip", "7zip")]
    [InlineData("search Google for 7zip", "7zip")]
    [InlineData("search google 7zip", "7zip")]
    [InlineData("search the web for windows timer", "windows timer")]
    [InlineData("search web for windows timer", "windows timer")]
    [InlineData("web search for windows timer", "windows timer")]
    [InlineData("web search windows timer", "windows timer")]
    [InlineData("search the web windows timer", "windows timer")]
    [InlineData("search Google for C# tips", "C# tips")]
    [InlineData("hey computer, google 7zip", "7zip")]
    [InlineData("can you google 7zip", "7zip")]
    [InlineData("please search the web for 7zip", "7zip")]
    [InlineData("google 7zip please", "7zip")]
    [InlineData("google   lofi    beats", "lofi beats")]
    [InlineData("google lofi beats  ", "lofi beats")]
    public void GooglePhrases_ParseProviderAndQuery(string transcript, string expectedQuery)
    {
        var command = Parse(transcript);
        Assert.Equal(WebSearchProvider.Google, command.Provider);
        Assert.Equal(expectedQuery, command.Query);
        Assert.Equal("google", command.ProviderKey);
        Assert.Equal("Google", command.ProviderName);
    }

    [Theory]
    [InlineData("youtube lofi beats", "lofi beats")]
    [InlineData("youtube for lofi beats", "lofi beats")]
    [InlineData("YouTube lofi beats", "lofi beats")]
    [InlineData("youtube search for lofi beats", "lofi beats")]
    [InlineData("youtube search lofi beats", "lofi beats")]
    [InlineData("search YouTube for lofi beats", "lofi beats")]
    [InlineData("search youtube lofi beats", "lofi beats")]
    [InlineData("search youtube for Lofi Beats", "Lofi Beats")]
    [InlineData("hey computer, youtube lofi beats", "lofi beats")]
    [InlineData("youtube lofi beats please", "lofi beats")]
    public void YouTubePhrases_ParseProviderAndQuery(string transcript, string expectedQuery)
    {
        var command = Parse(transcript);
        Assert.Equal(WebSearchProvider.YouTube, command.Provider);
        Assert.Equal(expectedQuery, command.Query);
        Assert.Equal("youtube", command.ProviderKey);
        Assert.Equal("YouTube", command.ProviderName);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("google")]
    [InlineData("google ")]
    [InlineData("google for")]
    [InlineData("google for ")]
    [InlineData("youtube")]
    [InlineData("youtube for")]
    [InlineData("search google for")]
    [InlineData("search youtube for")]
    [InlineData("search the web for")]
    [InlineData("search for cats")]
    [InlineData("search cats")]
    [InlineData("look up cats")]
    [InlineData("open youtube")]
    [InlineData("open youtube app")]
    [InlineData("open Google")]
    [InlineData("launch youtube")]
    [InlineData("close google")]
    [InlineData("switch to youtube")]
    [InlineData("what is 12 times 8")]
    [InlineData("what time is it")]
    [InlineData("youtubecats")]
    [InlineData("googlefor cats")]
    public void NonSearchAndOpenPhrases_AreNotIntercepted(string? transcript)
    {
        Assert.False(WebSearchCommandParser.TryParse(transcript, out var command));
    }

    [Fact]
    public void QueryLength_IsCappedAt300Characters()
    {
        var ok = "google " + new string('a', 300);
        Assert.True(WebSearchCommandParser.TryParse(ok, out var command));
        Assert.Equal(300, command!.Query.Length);
        var tooLong = "google " + new string('a', 301);
        Assert.False(WebSearchCommandParser.TryParse(tooLong, out _));
    }

    [Fact]
    public void OpenYouTube_IsNotAWebSearch_AndStillHasTheNormalLaunchFallback()
    {
        Assert.False(WebSearchCommandParser.TryParse("open YouTube", out _));
        Assert.False(WebSearchCommandParser.TryParse("open Google", out _));
        Assert.Equal("youtube", VoiceCommandParser.GetFallbackOpenTarget("open YouTube"));
        Assert.Equal("google", VoiceCommandParser.GetFallbackOpenTarget("open Google"));
    }

    [Theory]
    [InlineData("google 7zip")]
    [InlineData("search the web for windows timer")]
    [InlineData("youtube lofi beats")]
    public void SearchPhrases_AreNotSystemCommands_OrCatalogApps(string transcript)
    {
        Assert.False(SystemCommandParser.TryParse(transcript, out _));
        Assert.Equal(VoiceActionKind.Unmatched, VoiceCommandParser.Parse(transcript, TestSupport.Catalog).Kind);
    }
}
