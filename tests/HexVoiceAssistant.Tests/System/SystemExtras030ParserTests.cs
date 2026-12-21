using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SystemExtras030ParserTests
{
    private static SystemCommand Parse(string transcript)
    {
        Assert.True(SystemCommandParser.TryParse(transcript, out var command), "Expected a system command: " + transcript);
        return command!;
    }

    // ----- screenshots: immediate / scheduled / cancel / all monitors / clipboard -----

    [Theory]
    [InlineData("take a screenshot in 5 seconds", 5)]
    [InlineData("screenshot in 10 seconds", 10)]
    [InlineData("take a screenshot after 5 seconds", 5)]
    [InlineData("capture the screen in 5 seconds", 5)]
    [InlineData("take a screenshot in 1 minute", 60)]
    [InlineData("screenshot in 1 second", 1)]
    [InlineData("screenshot after 2 minutes", 120)]
    [InlineData("screenshot in 0 seconds", 0)]      // validated by executor with a clear message
    [InlineData("screenshot in 601 seconds", 601)]  // validated by executor with a clear message
    [InlineData("screenshot in 24 hours", 86400)]   // parsed; rejected by the 600 s screenshot limit
    public void ScheduledScreenshotPhrases_ParseDelaySeconds(string transcript, int seconds)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.ScreenshotScheduled, command.Kind);
        Assert.Equal(seconds, command.Value);
    }

    [Theory]
    [InlineData("cancel screenshot")]
    [InlineData("cancel the screenshot")]
    [InlineData("cancel the screenshot timer")]
    [InlineData("stop the screenshot timer")]
    public void ScreenshotCancelPhrases(string transcript) => Assert.Equal(SystemCommandKind.ScreenshotCancel, Parse(transcript).Kind);

    [Theory]
    [InlineData("take a screenshot of all monitors")]
    [InlineData("screenshot all screens")]
    [InlineData("capture all monitors")]
    [InlineData("take a screenshot of all screens")]
    [InlineData("screenshot all monitors")]
    public void AllMonitorsScreenshotPhrases(string transcript) => Assert.Equal(SystemCommandKind.ScreenshotAllMonitors, Parse(transcript).Kind);

    [Theory]
    [InlineData("copy screenshot to clipboard")]
    [InlineData("copy a screenshot")]
    [InlineData("screenshot to clipboard")]
    [InlineData("capture the screen to clipboard")]
    public void ClipboardScreenshotPhrases(string transcript) => Assert.Equal(SystemCommandKind.ScreenshotClipboard, Parse(transcript).Kind);

    [Theory]
    [InlineData("take a screenshot")]
    [InlineData("screenshot")]
    [InlineData("capture the screen")]
    public void ImmediateScreenshot_Unchanged(string transcript) => Assert.Equal(SystemCommandKind.Screenshot, Parse(transcript).Kind);

    [Theory]
    [InlineData("cancel timer")]
    [InlineData("stop")]
    [InlineData("cancel the timer")]
    public void ScreenshotCancel_DoesNotHijackOtherCancelPhrases(string transcript) =>
        Assert.False(SystemCommandParser.TryParse(transcript, out _));

    [Fact]
    public void CancelShutdown_IsStillTheImmediateShutdownCancellation()
    {
        var command = Parse("cancel shutdown");
        Assert.Equal(SystemCommandKind.CancelShutdown, command.Kind);
    }

    // ----- screen off -----

    [Theory]
    [InlineData("turn off the screen")]
    [InlineData("turn off screen")]
    [InlineData("turn off the monitor")]
    [InlineData("turn off monitors")]
    [InlineData("turn off the displays")]
    [InlineData("screen off")]
    [InlineData("monitor off")]
    public void ScreenOffPhrases(string transcript) => Assert.Equal(SystemCommandKind.ScreenOff, Parse(transcript).Kind);

    [Theory]
    [InlineData("turn off the computer", SystemCommandKind.Shutdown)]
    [InlineData("turn off pc", SystemCommandKind.Shutdown)]
    [InlineData("shut down computer", SystemCommandKind.Shutdown)]
    [InlineData("restart computer", SystemCommandKind.Restart)]
    public void ExistingPowerPhrases_StillWin(string transcript, SystemCommandKind kind) => Assert.Equal(kind, Parse(transcript).Kind);

    // ----- scheduled shutdown/restart -----

    [Theory]
    [InlineData("shut down in 30 minutes", 1800)]
    [InlineData("shutdown in 1 hour", 3600)]
    [InlineData("turn off the computer in 20 minutes", 1200)]
    [InlineData("power off in 2 hours", 7200)]
    [InlineData("shut down the pc in 45 seconds", 45)]
    [InlineData("shut down in 5 seconds", 5)]        // parsed; executor rejects below 10 s with a message
    [InlineData("shut down in 0 seconds", 0)]        // parsed; executor rejects
    [InlineData("shutdown in 25 hours", 90000)]      // parsed; executor rejects above 24 h
    public void ScheduledShutdownPhrases_ParseSeconds(string transcript, int seconds)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.ShutdownScheduled, command.Kind);
        Assert.Equal(seconds, command.Value);
    }

    [Theory]
    [InlineData("restart in 10 minutes", 600)]
    [InlineData("reboot in 15 minutes", 900)]
    [InlineData("restart the computer in 1 hour", 3600)]
    [InlineData("restart pc in 30 seconds", 30)]
    public void ScheduledRestartPhrases_ParseSeconds(string transcript, int seconds)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.RestartScheduled, command.Kind);
        Assert.Equal(seconds, command.Value);
    }

    [Theory]
    [InlineData("shut down", SystemCommandKind.Shutdown)]
    [InlineData("restart", SystemCommandKind.Restart)]
    [InlineData("reboot", SystemCommandKind.Restart)]
    [InlineData("power off", SystemCommandKind.Shutdown)]
    public void ImmediatePower_NotHijackedByScheduledPhrases(string transcript, SystemCommandKind kind) =>
        Assert.Equal(kind, Parse(transcript).Kind);

    // ----- window center -----

    [Theory]
    [InlineData("center this window")]
    [InlineData("centre this window")]
    [InlineData("center the window")]
    [InlineData("center current window")]
    [InlineData("center active window")]
    [InlineData("centre current window")]
    public void CenterActivePhrases_HaveNoTarget(string transcript)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.WindowCenter, command.Kind);
        Assert.Null(command.AppTarget);
    }

    [Theory]
    [InlineData("center Spotify", "spotify")]
    [InlineData("centre Chrome", "chrome")]
    [InlineData("center Notepad", "notepad")]
    public void CenterNamedPhrases_CarryTarget(string transcript, string target)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.WindowCenter, command.Kind);
        Assert.Equal(target, command.AppTarget);
    }

    // ----- always on top -----

    [Theory]
    [InlineData("keep this window on top")]
    [InlineData("keep the window on top")]
    [InlineData("pin this window")]
    [InlineData("always on top this window")]
    [InlineData("this window always on top")]
    public void TopmostOnActivePhrases(string transcript)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.WindowTopmostOn, command.Kind);
        Assert.Null(command.AppTarget);
    }

    [Theory]
    [InlineData("keep Spotify on top", "spotify")]
    [InlineData("pin Spotify", "spotify")]
    [InlineData("always on top Spotify", "spotify")]
    public void TopmostOnNamedPhrases(string transcript, string target)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.WindowTopmostOn, command.Kind);
        Assert.Equal(target, command.AppTarget);
    }

    [Theory]
    [InlineData("unpin this window")]
    [InlineData("stop keeping this window on top")]
    [InlineData("take this window off top")]
    [InlineData("turn off always on top")]
    [InlineData("always on top off")]
    public void TopmostOffActivePhrases(string transcript)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.WindowTopmostOff, command.Kind);
        Assert.Null(command.AppTarget);
    }

    [Theory]
    [InlineData("unpin Spotify", "spotify")]
    [InlineData("stop keeping Spotify on top", "spotify")]
    [InlineData("take Spotify off top", "spotify")]
    [InlineData("always on top off Spotify", "spotify")]
    public void TopmostOffNamedPhrases(string transcript, string target)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.WindowTopmostOff, command.Kind);
        Assert.Equal(target, command.AppTarget);
    }

    // ----- extra system info -----

    [Theory]
    [InlineData("what CPU do I have", "cpu")]
    [InlineData("what processor do I have", "cpu")]
    [InlineData("what's my CPU", "cpu")]
    [InlineData("how much CPU is being used", "cpuusage")]
    [InlineData("CPU usage", "cpuusage")]
    [InlineData("what's my CPU usage", "cpuusage")]
    [InlineData("what version of Windows", "windowsversion")]
    [InlineData("what Windows version", "windowsversion")]
    [InlineData("Windows version", "windowsversion")]
    [InlineData("what's my computer name", "computername")]
    [InlineData("what is my computer name", "computername")]
    [InlineData("what's my PC name", "computername")]
    [InlineData("computer name", "computername")]
    [InlineData("what's my screen resolution", "screen")]
    [InlineData("screen resolution", "screen")]
    [InlineData("what is my display resolution", "screen")]
    public void ExtraInfoPhrases_MapToKinds(string transcript, string kind)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.SystemInfo, command.Kind);
        Assert.Equal(kind, command.Key);
        Assert.Null(command.AppTarget);
    }

    [Theory]
    [InlineData("how much disk space is left on D:", "D")]
    [InlineData("how much space is left on the D drive", "D")]
    [InlineData("free space on the D drive", "D")]
    [InlineData("how much disk space is left on drive C", "C")]
    [InlineData("D drive free space", "D")]
    [InlineData("how much free space on the E drive", "E")]
    public void DriveSpecificSpacePhrases_CarryLetter(string transcript, string letter)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.SystemInfo, command.Kind);
        Assert.Equal("drive", command.Key);
        Assert.Equal(letter, command.AppTarget);
    }

    [Theory]
    [InlineData("how much disk space is left", "disk")]
    [InlineData("how much memory is free", "memory")]
    [InlineData("what time is it", "time")]
    [InlineData("system status", "status")]
    public void OriginalInfoPhrases_StillMapToOriginalKinds(string transcript, string kind)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.SystemInfo, command.Kind);
        Assert.Equal(kind, command.Key);
    }
}
