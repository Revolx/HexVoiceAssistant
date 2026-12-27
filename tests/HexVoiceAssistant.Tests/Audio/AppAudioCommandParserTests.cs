using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.53 per-app volume &amp; mute parser: new phrase shapes map to the new kinds; global volume/mute, brightness,
/// window, timer and other built-ins keep their exact existing handler.
/// </summary>
public class AppAudioCommandParserTests
{
    private static SystemCommand Parse(string transcript)
    {
        Assert.True(SystemCommandParser.TryParse(transcript, out var command), "Expected a system command: " + transcript);
        return command!;
    }

    private static void AssertApp(SystemCommand command, SystemCommandKind kind, string? target, int value = 0)
    {
        Assert.Equal(kind, command.Kind);
        Assert.Equal(target, command.AppTarget);
        Assert.False(command.AllAudio);
        Assert.Equal(value, command.Value);
    }

    [Theory]
    [InlineData("mute Chrome", "chrome")]
    [InlineData("mute chrome", "chrome")]
    [InlineData("Mute Google Chrome", "google chrome")]
    [InlineData("mute the Chrome app", "chrome app")]
    [InlineData("mute Chrome's audio", "chrome")]
    [InlineData("mute Chrome audio", "chrome")]
    [InlineData("mute the audio for Chrome", "chrome")]
    [InlineData("mute sound from Chrome", "chrome")]
    [InlineData("mute the volume of Chrome", "chrome")]
    [InlineData("silence Spotify", "spotify")]
    [InlineData("hey computer, mute Chrome please", "chrome")]
    [InlineData("mutes Chrome", "chrome")]
    [InlineData("mute my Chrome", "chrome")]
    [InlineData("mute the chrome", "chrome")]
    [InlineData("mute Chrome for me", "chrome")]
    public void MutePhrases_MapToAppMute(string transcript, string target) =>
        AssertApp(Parse(transcript), SystemCommandKind.AppMute, target);

    [Theory]
    [InlineData("unmute Chrome", "chrome")]
    [InlineData("unmute Chrome's audio", "chrome")]
    [InlineData("unmute the audio for Chrome", "chrome")]
    [InlineData("unmute sound from Chrome", "chrome")]
    [InlineData("unsilence Spotify", "spotify")]
    [InlineData("unmutes Chrome", "chrome")]
    [InlineData("unmute the chrome", "chrome")]
    public void UnmutePhrases_MapToAppUnmute(string transcript, string target) =>
        AssertApp(Parse(transcript), SystemCommandKind.AppUnmute, target);

    [Theory]
    [InlineData("set Spotify volume to 30%", "spotify", 30)]
    [InlineData("set Spotify volume to 30", "spotify", 30)]
    [InlineData("set Spotify to 30%", "spotify", 30)]
    [InlineData("set spotify to 30", "spotify", 30)]
    [InlineData("set the volume for Spotify to 30", "spotify", 30)]
    [InlineData("set volume for Spotify to 30 percent", "spotify", 30)]
    [InlineData("set the volume of Spotify to 30", "spotify", 30)]
    [InlineData("set volume on Spotify to 30", "spotify", 30)]
    [InlineData("set Spotify's volume to 30", "spotify", 30)]
    [InlineData("set Spotify's volume to 30%", "spotify", 30)]
    [InlineData("set the Spotify volume to 30", "spotify", 30)]
    [InlineData("set Chrome volume to 150", "chrome", 100)]
    [InlineData("set Chrome volume to 999 percent", "chrome", 100)]
    [InlineData("set Chrome to 0", "chrome", 0)]
    [InlineData("set Chrome volume to 100", "chrome", 100)]
    [InlineData("change Chrome volume to 45", "chrome", 45)]
    [InlineData("turn Spotify volume to 30", "spotify", 30)]
    [InlineData("adjust Chrome volume to 30", "chrome", 30)]
    [InlineData("put Spotify volume at 40", "spotify", 40)]
    [InlineData("set Spotify volume 30", "spotify", 30)]
    [InlineData("set Spotify volume level to 30", "spotify", 30)]
    [InlineData("spotify volume to 30", "spotify", 30)]
    [InlineData("spotify volume 30 percent", "spotify", 30)]
    [InlineData("set Google Chrome volume to 30%", "google chrome", 30)]
    [InlineData("sets Spotify volume to 30", "spotify", 30)]
    [InlineData("set my Chrome volume to 30", "chrome", 30)]
    [InlineData("set the audio for Chrome to 30", "chrome", 30)]
    [InlineData("set Chrome audio to 30", "chrome", 30)]
    [InlineData("set Chrome's audio to 30", "chrome", 30)]
    public void SetPhrases_MapToAppSetVolume_WithExactOrClampedPercent(string transcript, string target, int percent)
    {
        var command = Parse(transcript);
        AssertApp(command, SystemCommandKind.AppSetVolume, target, percent);
        Assert.InRange(command.Value, 0, 100);
    }

    [Theory]
    [InlineData("turn Chrome volume up", "chrome")]
    [InlineData("turn Chrome's volume up", "chrome")]
    [InlineData("Chrome volume up", "chrome")]
    [InlineData("Chrome's volume up", "chrome")]
    [InlineData("turn up Chrome volume", "chrome")]
    [InlineData("turn up the Chrome volume", "chrome")]
    [InlineData("increase Chrome volume", "chrome")]
    [InlineData("increase Chrome's volume", "chrome")]
    [InlineData("raise Chrome volume", "chrome")]
    [InlineData("bump Chrome volume", "chrome")]
    [InlineData("boost Chrome volume", "chrome")]
    [InlineData("turn up the volume for Chrome", "chrome")]
    [InlineData("increase volume for Chrome", "chrome")]
    [InlineData("turn the volume up for Chrome", "chrome")]
    [InlineData("volume up for Chrome", "chrome")]
    [InlineData("turn Chrome up", "chrome")]
    [InlineData("turn the Chrome up", "chrome")]
    [InlineData("turn up Chrome", "chrome")]
    [InlineData("increase Chrome", "chrome")]
    [InlineData("turn my Chrome volume up", "chrome")]
    [InlineData("turns Chrome volume up", "chrome")]
    public void VolumeUpPhrases_MapToAppVolumeUp(string transcript, string target) =>
        AssertApp(Parse(transcript), SystemCommandKind.AppVolumeUp, target);

    [Theory]
    [InlineData("turn Chrome volume down", "chrome")]
    [InlineData("turn Chrome's volume down", "chrome")]
    [InlineData("Chrome volume down", "chrome")]
    [InlineData("Chrome's volume down", "chrome")]
    [InlineData("turn down Chrome volume", "chrome")]
    [InlineData("turn down the Chrome volume", "chrome")]
    [InlineData("lower Chrome volume", "chrome")]
    [InlineData("lower Chrome's volume", "chrome")]
    [InlineData("decrease Chrome volume", "chrome")]
    [InlineData("decrease the volume of Chrome", "chrome")]
    [InlineData("reduce Chrome volume", "chrome")]
    [InlineData("drop Chrome volume", "chrome")]
    [InlineData("turn the volume down for Chrome", "chrome")]
    [InlineData("turn volume down for Chrome", "chrome")]
    [InlineData("volume down for Chrome", "chrome")]
    [InlineData("turn Chrome down", "chrome")]
    [InlineData("turn the Chrome down", "chrome")]
    [InlineData("turn down Chrome", "chrome")]
    [InlineData("lower Chrome", "chrome")]
    [InlineData("turn my Chrome volume down", "chrome")]
    public void VolumeDownPhrases_MapToAppVolumeDown(string transcript, string target) =>
        AssertApp(Parse(transcript), SystemCommandKind.AppVolumeDown, target);

    [Theory]
    [InlineData("what's Chrome's volume?", "chrome")]
    [InlineData("what is Chrome's volume", "chrome")]
    [InlineData("whats Chrome volume", "chrome")]
    [InlineData("what's Chrome volume status", "chrome")]
    [InlineData("what is Chrome volume level", "chrome")]
    [InlineData("Chrome volume status", "chrome")]
    [InlineData("Chrome's volume status", "chrome")]
    [InlineData("Chrome sound level", "chrome")]
    [InlineData("Chrome audio status", "chrome")]
    [InlineData("what's the volume of Chrome", "chrome")]
    [InlineData("what is the volume level for Chrome", "chrome")]
    [InlineData("what's Chrome's audio level", "chrome")]
    [InlineData("how loud is Chrome", "chrome")]
    [InlineData("how loud is Chrome's volume", "chrome")]
    [InlineData("how loud is the volume for Chrome", "chrome")]
    [InlineData("is Chrome muted", "chrome")]
    [InlineData("is Chrome's audio muted", "chrome")]
    [InlineData("is Chrome's volume muted", "chrome")]
    [InlineData("is the volume for Chrome muted", "chrome")]
    [InlineData("is the chrome muted", "chrome")]
    [InlineData("is my Chrome muted", "chrome")]
    [InlineData("what's my Chrome volume", "chrome")]
    [InlineData("what's my Chrome's volume", "chrome")]
    [InlineData("What's Chrome's volume?", "chrome")]
    [InlineData("Hey Computer, what's Chrome's volume?", "chrome")]
    public void VolumeStatusPhrases_MapToAppVolumeStatus(string transcript, string target) =>
        AssertApp(Parse(transcript), SystemCommandKind.AppVolumeStatus, target);

    [Theory]
    [InlineData("mute all audio", SystemCommandKind.AppMute, 0)]
    [InlineData("mute everything", SystemCommandKind.AppMute, 0)]
    [InlineData("mute all sound", SystemCommandKind.AppMute, 0)]
    [InlineData("mute all apps", SystemCommandKind.AppMute, 0)]
    [InlineData("mute all", SystemCommandKind.AppMute, 0)]
    [InlineData("silence everything", SystemCommandKind.AppMute, 0)]
    [InlineData("mute the audio for everything", SystemCommandKind.AppMute, 0)]
    [InlineData("mute all of them", SystemCommandKind.AppMute, 0)]
    [InlineData("unmute all audio", SystemCommandKind.AppUnmute, 0)]
    [InlineData("unmute everything", SystemCommandKind.AppUnmute, 0)]
    [InlineData("set all audio volume to 30%", SystemCommandKind.AppSetVolume, 30)]
    [InlineData("set all audio to 30%", SystemCommandKind.AppSetVolume, 30)]
    [InlineData("set everything to 30%", SystemCommandKind.AppSetVolume, 30)]
    [InlineData("set everything volume to 30", SystemCommandKind.AppSetVolume, 30)]
    [InlineData("set the volume for everything to 30", SystemCommandKind.AppSetVolume, 30)]
    [InlineData("set all to 30", SystemCommandKind.AppSetVolume, 30)]
    [InlineData("turn all audio volume up", SystemCommandKind.AppVolumeUp, 0)]
    [InlineData("turn up all audio", SystemCommandKind.AppVolumeUp, 0)]
    [InlineData("turn up everything", SystemCommandKind.AppVolumeUp, 0)]
    [InlineData("all audio volume up", SystemCommandKind.AppVolumeUp, 0)]
    [InlineData("volume up for everything", SystemCommandKind.AppVolumeUp, 0)]
    [InlineData("increase everything volume", SystemCommandKind.AppVolumeUp, 0)]
    [InlineData("turn everything up", SystemCommandKind.AppVolumeUp, 0)]
    [InlineData("turn all audio volume down", SystemCommandKind.AppVolumeDown, 0)]
    [InlineData("turn down all audio", SystemCommandKind.AppVolumeDown, 0)]
    [InlineData("turn everything down", SystemCommandKind.AppVolumeDown, 0)]
    [InlineData("all audio volume down", SystemCommandKind.AppVolumeDown, 0)]
    [InlineData("everything volume down", SystemCommandKind.AppVolumeDown, 0)]
    [InlineData("lower everything", SystemCommandKind.AppVolumeDown, 0)]
    [InlineData("what's all audio volume?", SystemCommandKind.AppVolumeStatus, 0)]
    [InlineData("what's everything's volume", SystemCommandKind.AppVolumeStatus, 0)]
    [InlineData("everything volume status", SystemCommandKind.AppVolumeStatus, 0)]
    [InlineData("all audio volume status", SystemCommandKind.AppVolumeStatus, 0)]
    [InlineData("is everything muted", SystemCommandKind.AppVolumeStatus, 0)]
    [InlineData("how loud is everything", SystemCommandKind.AppVolumeStatus, 0)]
    [InlineData("what's the volume of everything", SystemCommandKind.AppVolumeStatus, 0)]
    [InlineData("what's all the audio volume", SystemCommandKind.AppVolumeStatus, 0)]
    public void AllAudioAndEverythingPhrases_SetAllAudioFlag_WithNoAppTarget(string transcript, SystemCommandKind kind, int value)
    {
        var command = Parse(transcript);
        Assert.Equal(kind, command.Kind);
        Assert.True(command.AllAudio);
        Assert.Null(command.AppTarget);
        Assert.Equal(value, command.Value);
    }

    [Theory]
    [InlineData("mute", SystemCommandKind.Mute, 0)]
    [InlineData("mute volume", SystemCommandKind.Mute, 0)]
    [InlineData("mute sound", SystemCommandKind.Mute, 0)]
    [InlineData("mute the audio", SystemCommandKind.Mute, 0)]
    [InlineData("unmute", SystemCommandKind.Unmute, 0)]
    [InlineData("volume up", SystemCommandKind.VolumeUp, 0)]
    [InlineData("turn the volume down", SystemCommandKind.VolumeDown, 0)]
    [InlineData("set volume to 30", SystemCommandKind.SetVolume, 30)]
    [InlineData("set the volume to 30", SystemCommandKind.SetVolume, 30)]
    [InlineData("volume 30 percent", SystemCommandKind.SetVolume, 30)]
    [InlineData("what's my volume", SystemCommandKind.VolumeStatus, 0)]
    [InlineData("is it muted", SystemCommandKind.VolumeStatus, 0)]
    [InlineData("volume status", SystemCommandKind.VolumeStatus, 0)]
    [InlineData("am i muted", SystemCommandKind.VolumeStatus, 0)]
    public void ExistingGlobalVolumeAndMutePhrases_KeepTheirExactKindAndNoAppTarget(string transcript, SystemCommandKind kind, int value)
    {
        var command = Parse(transcript);
        Assert.Equal(kind, command.Kind);
        Assert.Equal(value, command.Value);
        Assert.Null(command.AppTarget);
        Assert.False(command.AllAudio);
    }

    [Theory]
    [InlineData("brightness up", SystemCommandKind.BrightnessUp, 0, false)]
    [InlineData("turn up brightness", SystemCommandKind.BrightnessUp, 0, false)]
    [InlineData("increase the screen brightness", SystemCommandKind.BrightnessUp, 0, false)]
    [InlineData("turn up brightness on all monitors", SystemCommandKind.BrightnessUp, 0, true)]
    [InlineData("brightness down", SystemCommandKind.BrightnessDown, 0, false)]
    [InlineData("turn down the brightness", SystemCommandKind.BrightnessDown, 0, false)]
    [InlineData("lower the display brightness", SystemCommandKind.BrightnessDown, 0, false)]
    [InlineData("decrease screen brightness", SystemCommandKind.BrightnessDown, 0, false)]
    [InlineData("turn down the screen brightness on all monitors", SystemCommandKind.BrightnessDown, 0, true)]
    [InlineData("set brightness to 30", SystemCommandKind.BrightnessSet, 30, false)]
    [InlineData("set the brightness to 30", SystemCommandKind.BrightnessSet, 30, false)]
    [InlineData("set the brightness to 40 on all monitors", SystemCommandKind.BrightnessSet, 40, true)]
    [InlineData("what's my brightness", SystemCommandKind.BrightnessStatus, 0, false)]
    public void BrightnessPhrases_AreNotStolenByPerAppVolume(string transcript, SystemCommandKind kind, int value, bool allMonitors)
    {
        var command = Parse(transcript);
        Assert.Equal(kind, command.Kind);
        Assert.Equal(value, command.Value);
        Assert.Equal(allMonitors, command.AllMonitors);
        Assert.False(command.AllAudio);
        Assert.Null(command.AppTarget);
    }

    [Theory]
    [InlineData("take a screenshot", SystemCommandKind.Screenshot)]
    [InlineData("maximize Chrome", SystemCommandKind.WindowMaximize)]
    [InlineData("snap Chrome left", SystemCommandKind.WindowSnapLeft)]
    [InlineData("sleep pc", SystemCommandKind.Sleep)]
    [InlineData("keep awake", SystemCommandKind.KeepAwakeOn)]
    [InlineData("keep awake status", SystemCommandKind.KeepAwakeStatus)]
    public void OtherBuiltins_StillWinOverPerAppVolume(string transcript, SystemCommandKind kind) =>
        Assert.Equal(kind, Parse(transcript).Kind);

    [Theory]
    [InlineData("open Chrome")]
    [InlineData("close Chrome")]
    [InlineData("stop")]
    [InlineData("cancel")]
    [InlineData("lock")]
    [InlineData("show desktop")]
    [InlineData("volume")]
    [InlineData("volume maybe")]
    [InlineData("how loud")]
    [InlineData("is it loud")]
    [InlineData("set timer to 30")]
    [InlineData("set a timer to 30")]
    [InlineData("set the sound to 30")]
    [InlineData("what's the weather")]
    [InlineData("make me a sandwich")]
    [InlineData("")]
    public void UnrelatedOrOtherParserPhrases_AreNotInterceptedAsPerAppVolume(string transcript) =>
        Assert.False(SystemCommandParser.TryParse(transcript, out _), "Unexpectedly parsed: " + transcript);

    [Fact]
    public void AppAudioKinds_AreFree_NotProGated()
    {
        var kinds = new[]
        {
            SystemCommandKind.AppVolumeUp, SystemCommandKind.AppVolumeDown, SystemCommandKind.AppMute,
            SystemCommandKind.AppUnmute, SystemCommandKind.AppSetVolume, SystemCommandKind.AppVolumeStatus,
        };
        foreach (var kind in kinds)
        {
            Assert.False(ProFeaturePolicy.TryGetProOnlyFeature(kind, out var label), kind.ToString());
            Assert.False(ProFeaturePolicy.IsProOnly(kind), kind.ToString());
            Assert.Equal(string.Empty, label);
        }
    }
}
