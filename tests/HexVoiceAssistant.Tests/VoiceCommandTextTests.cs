using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class VoiceCommandTextTests
{
    [Theory]
    [InlineData("Open Chrome!", "open chrome")]
    [InlineData("  OP   Auto   Clicker  ", "op auto clicker")]
    [InlineData("VS-Code", "vs code")]
    [InlineData("google-chrome", "google chrome")]
    [InlineData("Open Chrome & Steam", "open chrome and steam")]
    [InlineData("AT&T", "at and t")]
    [InlineData("Chrome, Edge, and (Steam)", "chrome edge and steam")]
    [InlineData("Minimize all.", "minimize all")]
    [InlineData("Show me the desktop...", "show me the desktop")]
    [InlineData("Lock my computer?!", "lock my computer")]
    [InlineData("Can you open Chrome?", "can you open chrome")]
    [InlineData("HELLO\tWORLD", "hello world")]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData("!!!", "")]
    [InlineData("...---...", "")]
    public void Normalize_LowercasesAndStripsPunctuation(string? input, string expected)
    {
        Assert.Equal(expected, VoiceCommandText.Normalize(input));
    }

    [Theory]
    [InlineData("Can you please open Chrome", "open chrome")]
    [InlineData("Can you please open Chrome?", "open chrome")]
    [InlineData("Could you open Chrome for me please?", "open chrome for me")]
    [InlineData("Would you open Chrome please", "open chrome")]
    [InlineData("Please open Chrome", "open chrome")]
    [InlineData("Please, open Chrome!", "open chrome")]
    [InlineData("Please open Chrome, please!", "open chrome")]
    [InlineData("I want you to open Chrome", "open chrome")]
    [InlineData("I need you to launch Steam", "launch steam")]
    [InlineData("Hey Computer open Chrome", "open chrome")]
    [InlineData("Hey Computer, open Chrome", "open chrome")]
    [InlineData("Okay Computer, open Chrome", "open chrome")]
    [InlineData("OK Computer, open Chrome", "open chrome")]
    [InlineData("Computer, open Chrome", "open chrome")]
    [InlineData("Hey Computer, can you please open Chrome?", "open chrome")]
    [InlineData("Open Chrome please", "open chrome")]
    [InlineData("Open Chrome please please", "open chrome")]
    [InlineData("Open Chrome, please!", "open chrome")]
    [InlineData("Lock my computer please.", "lock my computer")]
    [InlineData("  Show   Desktop  ", "show desktop")]
    [InlineData("Open Chrome for me please", "open chrome for me")]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   !!!  ", "")]
    public void PrepareCommandText_RemovesWakeWordsPoliteLeadInsAndTrailingPlease(string? transcript, string expected)
    {
        Assert.Equal(expected, VoiceCommandText.PrepareCommandText(transcript));
    }

    [Theory]
    [InlineData("chrome", "chrome")]
    [InlineData("chrome for me", "chrome")]
    [InlineData("chrome please", "chrome")]
    [InlineData("chrome for me please", "chrome")]
    [InlineData("chrome please for me", "chrome")]
    [InlineData("chrome for me for me", "chrome")]
    [InlineData("the chrome app for me", "the chrome app")]
    [InlineData("chrome browser", "chrome browser")]
    [InlineData("chrome for me now", "chrome for me now")]
    [InlineData("", "")]
    public void CleanRequestedTarget_RemovesTrailingSofteningOnly(string input, string expected)
    {
        Assert.Equal(expected, VoiceCommandText.CleanRequestedTarget(input));
    }
}
