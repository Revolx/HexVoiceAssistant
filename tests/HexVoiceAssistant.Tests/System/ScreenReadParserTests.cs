using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.53 on-device screen reading (OCR) parser + gate surface. Pure: no screen capture, no OCR engine, no dialogs.
/// </summary>
public class ScreenReadParserTests
{
    public static IEnumerable<object[]> ReadPhrases() => new[]
    {
        "read this screen",
        "read the screen",
        "read my screen",
        "read screen",
        "read this display",
        "read the monitor",
        "read the current screen",
        "read the active screen",
        "read the screen text",
        "read the text on this screen",
        "read text from my screen",
        "read all the text on this screen",
        "read the contents of the screen",
        "reads this screen",
        "read the screen aloud",
        "read the screen to me",
        "read out the screen",
        "read me the screen",
        "read this screen for me",
        "what's on my screen",
        "what is on my screen",
        "whats on my screen",
        "what's on the screen",
        "what's on this screen",
        "what's on my display",
        "what is currently on my screen",
        "what's on my screen right now",
        "what's on my screen now",
        "what's on my screen at the moment",
        "tell me what's on my screen",
        "read what's on my screen",
        "read what is on my screen",
        "Can you read this screen?",
        "please read this screen",
        "read this screen please",
        "hey computer read my screen",
    }.Select(phrase => new object[] { phrase });

    public static IEnumerable<object[]> CopyPhrases() => new[]
    {
        "copy text from this screen",
        "copy text from the screen",
        "copy text from my screen",
        "copy the text from this screen",
        "copy the text on the screen",
        "copy text on this screen",
        "copy all text from this screen",
        "copy all the text from my screen",
        "copy the contents of this screen",
        "copy this screen's text",
        "copy this screen text",
        "copy screen text",
        "copy what's on my screen",
        "copy what is on my screen",
        "copy everything on my screen",
        "copy everything from this screen",
        "copy text from this screen to clipboard",
        "copy the text from this screen to the clipboard",
        "copy the text on my screen to the clipboard",
        "copy what's on the screen right now",
        "copy text from my display",
        "copy text from this monitor",
        "copies text from this screen",
        "can you copy the text from this screen",
        "please copy the text from this screen for me",
    }.Select(phrase => new object[] { phrase });

    [Theory]
    [MemberData(nameof(ReadPhrases))]
    public void ReadPhrases_MapToScreenRead(string transcript) =>
        Assert.Equal(SystemCommandKind.ScreenRead, Parse(transcript).Kind);

    [Theory]
    [MemberData(nameof(CopyPhrases))]
    public void CopyPhrases_MapToScreenReadCopy(string transcript) =>
        Assert.Equal(SystemCommandKind.ScreenReadCopy, Parse(transcript).Kind);

    [Fact]
    public void EveryOcrPhrase_IsProGatedAsScreenReading_WithTheSharedUpsell()
    {
        var phrases = ReadPhrases().Select(row => (string)row[0]).Concat(CopyPhrases().Select(row => (string)row[0]));
        foreach (var transcript in phrases)
        {
            var command = Parse(transcript);
            Assert.True(ProFeaturePolicy.TryGetProOnlyFeature(command.Kind, out var label), transcript);
            Assert.Equal("screen reading (OCR)", label);
            Assert.True(ProFeaturePolicy.IsProOnly(command.Kind), transcript);
            Assert.Equal("That's a Pro feature: screen reading (OCR). Unlock Pro on the Pro page, or redeem a Pro code there.", ProFeaturePolicy.GateMessage(label));
        }
    }

    [Fact]
    public void WhatIsOnMyScreen_IsNowOcr_NotUnrelatedOrSystemInfo()
    {
        var command = Parse("what's on my screen");
        Assert.Equal(SystemCommandKind.ScreenRead, command.Kind);
        Assert.True(ProFeaturePolicy.TryGetProOnlyFeature(command.Kind, out var label));
        Assert.Equal("screen reading (OCR)", label);
    }

    [Fact]
    public void ExistingPhrases_KeepTheirPreOcrMeaning()
    {
        Assert.Equal(SystemCommandKind.Screenshot, Parse("take a screenshot").Kind);
        Assert.Equal(SystemCommandKind.ScreenshotClipboard, Parse("copy a screenshot to the clipboard").Kind);
        Assert.Equal(SystemCommandKind.ScreenshotShareX, Parse("take a ShareX screenshot").Kind);
        var resolution = Parse("what's my screen resolution");
        Assert.Equal(SystemCommandKind.SystemInfo, resolution.Kind);
        Assert.Equal("screen", resolution.Key);
        Assert.Equal(SystemCommandKind.BrightnessStatus, Parse("what's my brightness").Kind);
        Assert.Equal(SystemCommandKind.ScreenOff, Parse("turn off the screen").Kind);
        Assert.Equal(SystemCommandKind.BrightnessUp, Parse("turn up the screen brightness").Kind);
    }

    [Theory]
    [InlineData("read a book")]
    [InlineData("read my email")]
    [InlineData("read the news")]
    [InlineData("read the screen resolution")]
    [InlineData("read this window")]
    [InlineData("copy text")]
    [InlineData("copy this file")]
    [InlineData("copy all")]
    [InlineData("copy the screen")]
    [InlineData("what's my screen brightness")]
    [InlineData("what's on tv")]
    [InlineData("show me the screen")]
    public void NonOcrPhrases_DoNotParseAsScreenRead(string transcript)
    {
        var parsed = SystemCommandParser.TryParse(transcript, out var command);
        if (parsed) Assert.NotEqual(SystemCommandKind.ScreenRead, command!.Kind);
        // The phrases above that do parse must never be one of the two OCR kinds.
        if (parsed) Assert.NotEqual(SystemCommandKind.ScreenReadCopy, command!.Kind);
    }

    private static SystemCommand Parse(string transcript)
    {
        Assert.True(SystemCommandParser.TryParse(transcript, out var command), "expected an OCR system command for: " + transcript);
        return Assert.IsType<SystemCommand>(command);
    }
}
