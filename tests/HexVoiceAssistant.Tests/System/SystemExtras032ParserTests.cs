using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SystemExtras032ParserTests
{
    private static SystemCommand Parse(string transcript)
    {
        Assert.True(SystemCommandParser.TryParse(transcript, out var command), "Expected a system command: " + transcript);
        return command!;
    }

    [Theory]
    [InlineData("take a ShareX screenshot")]
    [InlineData("ShareX screenshot")]
    [InlineData("screenshot with ShareX")]
    [InlineData("take a screenshot with ShareX")]
    [InlineData("use ShareX to take a screenshot")]
    [InlineData("take a screenshot using ShareX")]
    public void DirectShareXPhrases_ParseAsShareX(string transcript) =>
        Assert.Equal(SystemCommandKind.ScreenshotShareX, Parse(transcript).Kind);

    [Theory]
    [InlineData("take a screenshot", SystemCommandKind.Screenshot)]
    [InlineData("screenshot", SystemCommandKind.Screenshot)]
    [InlineData("capture the screen", SystemCommandKind.Screenshot)]
    [InlineData("take a screenshot of all monitors", SystemCommandKind.ScreenshotAllMonitors)]
    [InlineData("screenshot all screens", SystemCommandKind.ScreenshotAllMonitors)]
    [InlineData("copy screenshot to clipboard", SystemCommandKind.ScreenshotClipboard)]
    [InlineData("capture the screen to clipboard", SystemCommandKind.ScreenshotClipboard)]
    [InlineData("cancel screenshot", SystemCommandKind.ScreenshotCancel)]
    [InlineData("cancel the screenshot timer", SystemCommandKind.ScreenshotCancel)]
    [InlineData("take a screenshot in 5 seconds", SystemCommandKind.ScreenshotScheduled)]
    [InlineData("screenshot in 1 second", SystemCommandKind.ScreenshotScheduled)]
    public void ExistingScreenshotPhrases_AreUnchanged(string transcript, SystemCommandKind kind) =>
        Assert.Equal(kind, Parse(transcript).Kind);

    [Theory]
    [InlineData("open ShareX")]
    [InlineData("launch ShareX")]
    [InlineData("sharex")]
    [InlineData("take a screenshot sharex")]
    [InlineData("screenshot sharex")]
    public void ShareXNonPhrases_AreNotIntercepted(string transcript) =>
        Assert.False(SystemCommandParser.TryParse(transcript, out _));

    [Theory]
    [InlineData("take a screenshot with ShareX", SystemCommandKind.ScreenshotShareX)]
    [InlineData("take a screenshot of all monitors", SystemCommandKind.ScreenshotAllMonitors)]
    [InlineData("take a screenshot in 5 seconds", SystemCommandKind.ScreenshotScheduled)]
    [InlineData("copy screenshot to clipboard", SystemCommandKind.ScreenshotClipboard)]
    [InlineData("take a screenshot", SystemCommandKind.Screenshot)]
    public void ShareX_PrecedenceAgainstScreenshotVariants(string transcript, SystemCommandKind kind) =>
        Assert.Equal(kind, Parse(transcript).Kind);
}
