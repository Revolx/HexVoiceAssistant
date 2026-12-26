using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SystemCommandParserTests
{
    private static SystemCommand Parse(string transcript)
    {
        Assert.True(SystemCommandParser.TryParse(transcript, out var command), "Expected a system command: " + transcript);
        return command!;
    }

    [Theory]
    [InlineData("play")]
    [InlineData("resume")]
    [InlineData("play music")]
    [InlineData("resume music")]
    [InlineData("pause")]
    [InlineData("pause music")]
    [InlineData("play something")]
    [InlineData("play a song")]
    [InlineData("play some music")]
    [InlineData("pause media")]
    [InlineData("hey computer, play music please")]
    [InlineData("Can you play music?")]
    public void GenericMediaPhrases_MapToPlayPause(string transcript) =>
        Assert.Equal(SystemCommandKind.MediaPlayPause, Parse(transcript).Kind);

    [Theory]
    [InlineData("skip")]
    [InlineData("skip song")]
    [InlineData("skip track")]
    [InlineData("next")]
    [InlineData("next song")]
    [InlineData("next track")]
    [InlineData("hey computer skip song")]
    public void NextPhrases_MapToNext(string transcript) =>
        Assert.Equal(SystemCommandKind.MediaNext, Parse(transcript).Kind);

    [Theory]
    [InlineData("previous")]
    [InlineData("previous song")]
    [InlineData("previous track")]
    [InlineData("last song")]
    public void PreviousPhrases_MapToPrevious(string transcript) =>
        Assert.Equal(SystemCommandKind.MediaPrevious, Parse(transcript).Kind);

    [Theory]
    [InlineData("stop music")]
    [InlineData("stop media")]
    [InlineData("stop the music")]
    public void StopMediaPhrases_MapToMediaStop(string transcript) =>
        Assert.Equal(SystemCommandKind.MediaStop, Parse(transcript).Kind);

    [Theory]
    [InlineData("stop")]
    [InlineData("cancel")]
    [InlineData("cancel that")]
    [InlineData("never mind")]
    [InlineData("close spotify")]
    [InlineData("close brave")]
    [InlineData("shut down brave")]
    [InlineData("lock computer")]
    [InlineData("lock")]
    [InlineData("open spotify")]
    [InlineData("show desktop")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("make me a sandwich")]
    [InlineData("the weather report")]
    public void ExistingBuiltinsAndUnrelatedPhrases_AreNotIntercepted(string? transcript) =>
        Assert.False(SystemCommandParser.TryParse(transcript, out var command));

    [Theory]
    [InlineData("volume up")]
    [InlineData("turn volume up")]
    [InlineData("turn the volume up")]
    [InlineData("turn it up")]
    [InlineData("increase volume")]
    [InlineData("increase the volume")]
    [InlineData("louder")]
    public void VolumeUpPhrases(string transcript) => Assert.Equal(SystemCommandKind.VolumeUp, Parse(transcript).Kind);

    [Theory]
    [InlineData("volume down")]
    [InlineData("turn volume down")]
    [InlineData("turn the volume down")]
    [InlineData("turn it down")]
    [InlineData("decrease volume")]
    [InlineData("quieter")]
    public void VolumeDownPhrases(string transcript) => Assert.Equal(SystemCommandKind.VolumeDown, Parse(transcript).Kind);

    [Theory]
    [InlineData("mute", SystemCommandKind.Mute)]
    [InlineData("mute volume", SystemCommandKind.Mute)]
    [InlineData("mute sound", SystemCommandKind.Mute)]
    [InlineData("unmute", SystemCommandKind.Unmute)]
    [InlineData("unmute volume", SystemCommandKind.Unmute)]
    public void MuteUnmutePhrases(string transcript, SystemCommandKind kind) => Assert.Equal(kind, Parse(transcript).Kind);

    [Theory]
    [InlineData("set volume to 30 percent", 30)]
    [InlineData("set volume to 30", 30)]
    [InlineData("set the volume to 30%", 30)]
    [InlineData("volume 30 percent", 30)]
    [InlineData("volume to 30", 30)]
    [InlineData("set volume to 0", 0)]
    [InlineData("set volume to 150", 100)] // clamped
    [InlineData("volume 999 percent", 100)] // clamped
    public void SetVolume_ExactPercent_ClampedTo0To100(string transcript, int expected)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.SetVolume, command.Kind);
        Assert.Equal(expected, command.Value);
    }

    // ----- 0.51: free read-only volume status (apostrophes optional; never steals volume up/down/mute/set) -----

    [Theory]
    [InlineData("what's my volume")]
    [InlineData("what is my volume")]
    [InlineData("what’s my volume")]
    [InlineData("whats my volume")]
    [InlineData("what's my volume?")]
    [InlineData("what's the volume")]
    [InlineData("what is the volume")]
    [InlineData("whats the volume")]
    [InlineData("what's my volume level")]
    [InlineData("what is my volume status")]
    [InlineData("what's the volume level")]
    [InlineData("volume level")]
    [InlineData("volume status")]
    [InlineData("the volume level")]
    [InlineData("my volume status")]
    [InlineData("how loud is it")]
    [InlineData("how loud is the volume")]
    [InlineData("how loud is my volume")]
    [InlineData("how loud is the sound")]
    [InlineData("is it muted")]
    [InlineData("is the sound muted")]
    [InlineData("is volume muted")]
    [InlineData("is my volume muted")]
    [InlineData("is the volume muted")]
    [InlineData("is sound muted")]
    [InlineData("is the audio muted")]
    [InlineData("is the output muted")]
    [InlineData("am i muted")]
    [InlineData("am I muted?")]
    [InlineData("What's my volume?")]
    [InlineData("Hey Computer, what's my volume?")]
    [InlineData("Please, is it muted?")]
    public void VolumeStatusPhrases(string transcript) =>
        Assert.Equal(SystemCommandKind.VolumeStatus, Parse(transcript).Kind);

    [Fact]
    public void VolumeStatus_DoesNotCollideWithVolumeControlsOrOtherBuiltins_AndIsFree()
    {
        Assert.Equal(SystemCommandKind.VolumeUp, Parse("volume up").Kind);
        Assert.Equal(SystemCommandKind.VolumeDown, Parse("volume down").Kind);
        Assert.Equal(SystemCommandKind.Mute, Parse("mute").Kind);
        Assert.Equal(SystemCommandKind.Mute, Parse("mute sound").Kind);
        Assert.Equal(SystemCommandKind.Unmute, Parse("unmute").Kind);
        var set = Parse("set volume to 30");
        Assert.Equal(SystemCommandKind.SetVolume, set.Kind);
        Assert.Equal(30, set.Value);
        Assert.Equal(SystemCommandKind.BrightnessStatus, Parse("what's my brightness").Kind);
        Assert.Equal(SystemCommandKind.ScreenOff, Parse("turn off the screen").Kind);
        Assert.Equal(SystemCommandKind.Sleep, Parse("sleep pc").Kind);

        Assert.False(SystemCommandParser.TryParse("volume", out _));
        Assert.False(SystemCommandParser.TryParse("volume maybe", out _));
        Assert.False(SystemCommandParser.TryParse("how loud", out _));
        Assert.False(SystemCommandParser.TryParse("is it loud", out _));

        Assert.False(ProFeaturePolicy.TryGetProOnlyFeature(SystemCommandKind.VolumeStatus, out var label));
        Assert.False(ProFeaturePolicy.IsProOnly(SystemCommandKind.VolumeStatus));
        Assert.Equal(string.Empty, label);
    }

    [Theory]
    [InlineData("sleep")]
    [InlineData("sleep computer")]
    [InlineData("sleep pc")]
    [InlineData("put the computer to sleep")]
    [InlineData("put my pc to sleep")]
    public void SleepPhrases(string transcript) => Assert.Equal(SystemCommandKind.Sleep, Parse(transcript).Kind);

    [Theory]
    [InlineData("sign out")]
    [InlineData("log off")]
    [InlineData("log out")]
    [InlineData("sign out of windows")]
    public void SignOutPhrases(string transcript) => Assert.Equal(SystemCommandKind.SignOut, Parse(transcript).Kind);

    [Theory]
    [InlineData("restart")]
    [InlineData("restart computer")]
    [InlineData("restart pc")]
    [InlineData("reboot")]
    [InlineData("reboot pc")]
    public void RestartPhrases(string transcript) => Assert.Equal(SystemCommandKind.Restart, Parse(transcript).Kind);

    [Theory]
    [InlineData("shut down")]
    [InlineData("shut down computer")]
    [InlineData("shut down pc")]
    [InlineData("turn off pc")]
    [InlineData("turn off computer")]
    [InlineData("power off")]
    [InlineData("power off pc")]
    public void ShutdownPhrases(string transcript) => Assert.Equal(SystemCommandKind.Shutdown, Parse(transcript).Kind);

    [Theory]
    [InlineData("cancel shutdown", SystemCommandKind.CancelShutdown)]
    [InlineData("abort shutdown", SystemCommandKind.CancelShutdown)]
    [InlineData("stop shutdown", SystemCommandKind.CancelShutdown)]
    [InlineData("take a screenshot", SystemCommandKind.Screenshot)]
    [InlineData("screenshot", SystemCommandKind.Screenshot)]
    [InlineData("capture screen", SystemCommandKind.Screenshot)]
    public void CancelShutdownAndScreenshotPhrases(string transcript, SystemCommandKind kind) =>
        Assert.Equal(kind, Parse(transcript).Kind);

    [Theory]
    [InlineData("play spotify", "spotify", false)]
    [InlineData("resume spotify", "spotify", false)]
    [InlineData("play the spotify app", "the spotify app", false)]
    [InlineData("play roblox", "roblox", false)]
    [InlineData("pause spotify", "spotify", true)]
    [InlineData("hey computer play Spotify please", "spotify", false)]
    public void PlayAppPhrases_MapToMediaAppWithTarget(string transcript, string target, bool pause)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.MediaApp, command.Kind);
        Assert.Equal(target, command.AppTarget);
        Assert.Equal(pause, command.Pause);
    }

    [Theory]
    [InlineData("play music")]
    [InlineData("play something")]
    [InlineData("play a song")]
    [InlineData("pause music")]
    [InlineData("resume music")]
    public void GenericMediaTargets_DoNotBecomePlayApp(string transcript)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.MediaPlayPause, command.Kind);
        Assert.Null(command.AppTarget);
    }

    [Fact]
    public void Parse_ReturnsNullForRejectedPhrases_AndHandlesNull()
    {
        Assert.Null(SystemCommandParser.Parse(null));
        Assert.Null(SystemCommandParser.Parse(""));
        Assert.Null(SystemCommandParser.Parse("stop"));
        Assert.NotNull(SystemCommandParser.Parse("volume up"));
    }
}
