using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class TimerCommandParserTests
{
    private static TimerCommand Parse(string? transcript)
    {
        Assert.True(TimerCommandParser.TryParse(transcript, out var command), "Expected a timer command: " + transcript);
        return command!;
    }

    private static void AssertStart(string transcript, int seconds, bool capped = false)
    {
        var command = Parse(transcript);
        Assert.Equal(TimerCommandKind.Start, command.Kind);
        Assert.Equal(TimeSpan.FromSeconds(seconds), command.Duration);
        Assert.Equal(capped, command.Capped);
    }

    [Theory]
    [InlineData("set a timer for 5 minutes", 300)]
    [InlineData("set timer for 30 seconds", 30)]
    [InlineData("set a timer for 1 hour 30 minutes", 5400)]
    [InlineData("start a timer for 10 minutes", 600)]
    [InlineData("timer for 2 minutes", 120)]
    [InlineData("set a 5 minute timer", 300)]
    [InlineData("set a 30 second timer", 30)]
    [InlineData("start a 10 minute timer", 600)]
    [InlineData("set a timer for 1 hour 30 minutes 15 seconds", 5415)]
    [InlineData("set a timer for 1 hour and 30 minutes", 5400)]
    [InlineData("set a timer for 1 minute 30 seconds", 90)]
    [InlineData("set a timer for 90 seconds", 90)]
    [InlineData("set a timer for 1 hour and 2 minutes and 3 seconds", 3723)]
    [InlineData("set a timer for 1 second", 1)]
    [InlineData("set a timer for 1 sec", 1)]
    [InlineData("set a timer for 2 mins", 120)]
    [InlineData("set a timer for 1 hr", 3600)]
    [InlineData("set the timer for 45 seconds", 45)]
    [InlineData("timer 5 minutes", 300)]
    [InlineData("set a timer for 24 hours", 86400)]
    [InlineData("set a timer for 1440 minutes", 86400)]
    public void StartPhrases_ParseWithExpectedDuration(string transcript, int seconds) =>
        AssertStart(transcript, seconds);

    [Theory]
    [InlineData("set a timer for five minutes", 300)]
    [InlineData("set a timer for twenty five minutes", 1500)]
    [InlineData("set a timer for sixty seconds", 60)]
    [InlineData("set a timer for forty five seconds", 45)]
    [InlineData("set a timer for one minute thirty seconds", 90)]
    [InlineData("set a timer for nineteen minutes", 1140)]
    [InlineData("set a timer for ninety seconds", 90)]
    [InlineData("set a timer for seventy five seconds", 75)]
    [InlineData("set a timer for an hour", 3600)]
    [InlineData("set a timer for a minute", 60)]
    [InlineData("set a timer for half an hour", 1800)]
    [InlineData("set a timer for half a minute", 30)]
    [InlineData("set a timer for two hours", 7200)]
    public void NumberWords_AndHalfHour_AreAccepted(string transcript, int seconds) =>
        AssertStart(transcript, seconds);

    [Theory]
    [InlineData("set a timer for 5 minutes please", 300)]
    [InlineData("can you set a timer for 5 minutes", 300)]
    [InlineData("hey computer set a timer for 5 minutes", 300)]
    [InlineData("Set a timer for 5 minutes.", 300)]
    public void WakeWordAndPoliteness_AreCleanedBeforeParsing(string transcript, int seconds) =>
        AssertStart(transcript, seconds);

    [Theory]
    [InlineData("set a timer for 25 hours", 86400)]
    [InlineData("set a timer for 24 hours 1 minute", 86400)]
    [InlineData("set a timer for 1441 minutes", 86400)]
    [InlineData("set a timer for 90000 seconds", 86400)]
    [InlineData("set a timer for 1500 minutes", 86400)]
    public void LongerThan24Hours_IsClampedAndFlaggedCapped(string transcript, int seconds) =>
        AssertStart(transcript, seconds, capped: true);

    [Fact]
    public void Exactly24Hours_IsAllowedWithoutCap() => AssertStart("set a timer for 24 hours", 86400);

    [Theory]
    [InlineData("cancel the timer")]
    [InlineData("cancel timer")]
    [InlineData("stop the timer")]
    [InlineData("stop timer")]
    [InlineData("cancel all timers")]
    [InlineData("cancel my timer")]
    [InlineData("stop all timers")]
    [InlineData("cancel the timers")]
    [InlineData("please cancel the timer")]
    [InlineData("hey computer, stop the timer")]
    [InlineData("Cancel the timer.")]
    public void CancelPhrases_MapToCancel(string transcript)
    {
        var command = Parse(transcript);
        Assert.Equal(TimerCommandKind.Cancel, command.Kind);
    }

    [Theory]
    [InlineData("timer status")]
    [InlineData("Timer status.")]
    [InlineData("how much time is left on the timer")]
    [InlineData("how long is left on the timer")]
    [InlineData("how much time is left")]
    [InlineData("how long is left")]
    [InlineData("how much time is left on my timer")]
    [InlineData("how much time remains on the timer")]
    [InlineData("how long is remaining on the timer")]
    [InlineData("check the timer")]
    [InlineData("show me the timer")]
    [InlineData("what is the timer status")]
    [InlineData("what's the timer status")]
    [InlineData("time left on the timer")]
    [InlineData("hey computer, how much time is left on the timer?")]
    public void StatusPhrases_MapToStatus(string transcript)
    {
        var command = Parse(transcript);
        Assert.Equal(TimerCommandKind.Status, command.Kind);
    }

    [Theory]
    [InlineData("set a timer")]
    [InlineData("set a timer for")]
    [InlineData("set timer")]
    [InlineData("start a timer")]
    [InlineData("timer")]
    [InlineData("timer for")]
    [InlineData("set a timer for 0 seconds")]
    [InlineData("set a timer for zero minutes")]
    [InlineData("set a timer for 0 hours 0 minutes")]
    [InlineData("set a timer for -5 minutes")]
    [InlineData("set a timer for minus five minutes")]
    [InlineData("set a timer for 5")]
    [InlineData("set a timer for five")]
    [InlineData("set a timer for 5 bananas")]
    [InlineData("set a timer for one hour thirty")]
    [InlineData("set a timer for 5 minutes extra")]
    [InlineData("set a timer for 5 minutes and blah")]
    [InlineData("set a timer for half a second")]
    [InlineData("set a timer for 5.5 minutes")]
    [InlineData("set a timer for 5 fortnight")]
    [InlineData("set a timer for a small forever")]
    [InlineData("timer status extra")]
    [InlineData("cancel timer now")]
    [InlineData("what time is it")]
    [InlineData("what time is it now")]
    [InlineData("set an alarm for 5 minutes")]
    [InlineData("remind me in 5 minutes")]
    [InlineData("stop")]
    [InlineData("cancel")]
    [InlineData("stop music")]
    [InlineData("cancel shutdown")]
    [InlineData("")]
    [InlineData(null)]
    public void InvalidAndNonTimerPhrases_DoNotMatch(string? transcript) =>
        Assert.False(TimerCommandParser.TryParse(transcript, out var command));

    [Theory]
    [InlineData("set a timer for 5 minutes")]
    [InlineData("start a timer for 10 minutes")]
    [InlineData("timer for 2 minutes")]
    [InlineData("set a 30 second timer")]
    [InlineData("timer status")]
    [InlineData("how much time is left on the timer")]
    [InlineData("cancel the timer")]
    [InlineData("stop timer")]
    public void TimerPhrases_AreNotSystemOrCatalogCommands(string transcript)
    {
        Assert.False(SystemCommandParser.TryParse(transcript, out _));
        // Without the timer hook these phrases would fall through to the catalog parser (and then Start Menu):
        // they must not map to an app launch, close, cancel, or any other built-in command.
        Assert.Equal(VoiceActionKind.Unmatched, VoiceCommandParser.Parse(transcript, TestSupport.Catalog).Kind);
    }

    [Theory]
    [InlineData(300, "5 minutes")]
    [InlineData(90, "1 minute 30 seconds")]
    [InlineData(5400, "1 hour 30 minutes")]
    [InlineData(1, "1 second")]
    [InlineData(3600, "1 hour")]
    [InlineData(60, "1 minute")]
    [InlineData(3661, "1 hour 1 minute 1 second")]
    [InlineData(86400, "24 hours")]
    public void FormatDuration_UsesReadableSingularPluralText(int seconds, string expected) =>
        Assert.Equal(expected, TimerCommandParser.FormatDuration(TimeSpan.FromSeconds(seconds)));

    [Theory]
    [InlineData(200, "3 minutes 20 seconds")]
    [InlineData(179.2, "3 minutes")]
    [InlineData(0.2, "1 second")]
    [InlineData(1, "1 second")]
    [InlineData(60, "1 minute")]
    public void FormatCountdown_RoundsUpToWholeSeconds(double seconds, string expected) =>
        Assert.Equal(expected, TimerCommandParser.FormatCountdown(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void FormatCountdown_ZeroOrOverdue_ShowsLessThanASecond()
    {
        Assert.Equal("less than a second", TimerCommandParser.FormatCountdown(TimeSpan.Zero));
        Assert.Equal("less than a second", TimerCommandParser.FormatCountdown(TimeSpan.FromMilliseconds(-200)));
    }
}
