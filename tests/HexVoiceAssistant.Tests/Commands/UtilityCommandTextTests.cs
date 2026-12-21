using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class UtilityCommandTextTests
{
    [Theory]
    [InlineData("hey computer what is 20% of 80", "what is 20 of 80", "what is 20% of 80")]
    [InlineData("hey computer what is 10 / 0", "what is 10 0", "what is 10 / 0")]
    [InlineData("hey computer calculate (12+8)*3", "calculate 12 8 3", "calculate (12+8)*3")]
    [InlineData("hey computer calculate (12 + 8) * 3", "calculate 12 8 3", "calculate (12 + 8) * 3")]
    [InlineData("hey computer what is 2.5 plus 1.25", "what is 2 5 plus 1 25", "what is 2.5 plus 1.25")]
    [InlineData("hey computer what is 15 divided by 4", "what is 15 divided by 4", "what is 15 divided by 4")]
    [InlineData("hey computer what is 6 x 7", "what is 6 x 7", "what is 6 x 7")]
    [InlineData("hey computer google 7zip", "google 7zip", "google 7zip")]
    [InlineData("hey computer search Google for C# tips", "search google for c tips", "search Google for C# tips")]
    [InlineData("hey computer youtube lofi beats", "youtube lofi beats", "youtube lofi beats")]
    [InlineData("hey computer search the web for windows timer", "search the web for windows timer", "search the web for windows timer")]
    public void UtilityUtterances_RecoverTheVerbatimPostWakeCommand(string raw, string normalized, string expected)
    {
        Assert.Equal(expected, UtilityCommandText.PreserveVerbatim(raw, normalized));
    }

    [Theory]
    [InlineData("Hey, P.C. open example app now", "open example app now")]
    [InlineData("hey pc what time is it", "what time is it")]
    [InlineData("hey pc what is my ip address", "what is my ip address")]
    [InlineData("hey pc what is 5", "what is 5")]
    [InlineData("hey pc set a timer for 5 minutes", "set a timer for 5 minutes")]
    [InlineData("hey pc open YouTube", "open youtube")]
    [InlineData("hey pc play music", "play music")]
    public void NonUtilityCommands_KeepTheNormalizedCommandText(string raw, string normalized)
    {
        Assert.Equal(normalized, UtilityCommandText.PreserveVerbatim(raw, normalized));
    }

    [Fact]
    public void WakeWordSharingTheFirstCommandLetter_StillFindsTheCommand()
    {
        Assert.Equal("what is 2 + 2", UtilityCommandText.PreserveVerbatim("wake up computer what is 2 + 2", "what is 2 2"));
        Assert.Equal("google 7zip", UtilityCommandText.PreserveVerbatim("hey good morning google 7zip", "google 7zip"));
    }

    [Fact]
    public void TrailingStopPhrase_IsNotIncluded()
    {
        Assert.Equal("what is 20% of 80", UtilityCommandText.PreserveVerbatim("hey computer what is 20% of 80 stop listening", "what is 20 of 80"));
        Assert.Equal("google 7zip", UtilityCommandText.PreserveVerbatim("hey computer google 7zip stop listening", "google 7zip"));
    }

    [Fact]
    public void TrailingSentencePunctuation_IsNotIncluded()
    {
        Assert.Equal("What is 20% of 80", UtilityCommandText.PreserveVerbatim("What is 20% of 80?", "what is 20 of 80"));
        Assert.Equal("what is 12 * 8", UtilityCommandText.PreserveVerbatim("what is 12 * 8.", "what is 12 8"));
        Assert.Equal("What's 12 * 8", UtilityCommandText.PreserveVerbatim("What's 12 * 8?", "whats 12 8"));
    }

    [Fact]
    public void LeadingDecimalPoint_IsKept()
    {
        Assert.Equal(".5 + .5", UtilityCommandText.PreserveVerbatim(".5 + .5", "5 5"));
    }

    [Fact]
    public void CaptionFallbackOrMissingRaw_ReturnsTheNormalizedCommand()
    {
        Assert.Equal("what is 20 of 80", UtilityCommandText.PreserveVerbatim("", "what is 20 of 80"));
        Assert.Equal("what is 20 of 80", UtilityCommandText.PreserveVerbatim(null, "what is 20 of 80"));
        Assert.Equal("what is 20 of 80", UtilityCommandText.PreserveVerbatim("something completely different", "what is 20 of 80"));
    }
}
