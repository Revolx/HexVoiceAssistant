using HexVoiceAssistant;
using Xunit;
using RadioState = Windows.Devices.Radios.RadioState;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.53 more system toggles: Wi-Fi/Bluetooth radio toggles + status (WinRT Radio via the injectable IRadioActions
/// seam), default audio output status/list/switch by friendly name (IAudioOutputActions + pure AudioOutputMatcher),
/// and honest Night light / Focus assist Settings shortcuts (no public toggle API -> OpenSettingsPage with
/// ToggleIntent). Real radios/audio endpoints/settings are never touched: every executor test uses fakes, and the
/// dry-run seam is asserted to make zero platform calls.
/// </summary>
public class System053SystemTogglesTests
{
    private static readonly AudioOutputDevice[] SampleDevices =
    {
        new("id-speakers", "Speakers (Realtek(R) Audio)"),
        new("id-headphones", "Headphones (Realtek(R) Audio)"),
        new("id-hdmi", "Samsung Odessa (NVIDIA High Definition Audio)"),
    };

    private static SystemCommand Parse(string transcript)
    {
        Assert.True(SystemCommandParser.TryParse(transcript, out var command), "Expected a system command: " + transcript);
        return command!;
    }

    private static void AssertNotSystemCommand(string transcript) =>
        Assert.False(SystemCommandParser.TryParse(transcript, out _), "Did not expect a system command: " + transcript);

    // ---------------------------------------------------------------------------------------------------------
    // fakes / rig (no real Wi-Fi, Bluetooth, audio endpoint or settings call is reachable from these tests)
    // ---------------------------------------------------------------------------------------------------------

    private sealed class FakeRadios : IRadioActions
    {
        public readonly List<string> Calls = new();
        public RadioResult ReadResult = new(RadioOutcome.Ok, RadioPowerState.On);
        public RadioResult SetResult = new(RadioOutcome.Changed, RadioPowerState.On);

        public Task<RadioResult> ReadAsync(RadioKind kind, CancellationToken token)
        {
            Calls.Add("read:" + kind);
            return Task.FromResult(ReadResult);
        }

        public Task<RadioResult> SetAsync(RadioKind kind, bool on, CancellationToken token)
        {
            Calls.Add("set:" + kind + ":" + (on ? "on" : "off"));
            return Task.FromResult(SetResult);
        }
    }

    private sealed class FakeAudioOutputs : IAudioOutputActions
    {
        public readonly List<string> Calls = new();
        public readonly List<AudioOutputDevice> Devices = new()
        {
            new AudioOutputDevice("id-speakers", "Speakers (Realtek(R) Audio)"),
            new AudioOutputDevice("id-headphones", "Headphones (Realtek(R) Audio)"),
        };
        public string? DefaultId = "id-speakers";
        public bool ReadOk = true;
        public AudioOutputSwitchOutcome SwitchOutcome = AudioOutputSwitchOutcome.Switched;
        public bool SwitchChangesDefault = true;

        public AudioOutputSnapshot Read()
        {
            Calls.Add("read");
            return ReadOk
                ? new AudioOutputSnapshot(true, Devices, DefaultId)
                : AudioOutputSnapshot.ReadFailed("simulated audio endpoint failure");
        }

        public AudioOutputSwitchResult SetDefault(string deviceId)
        {
            Calls.Add("setDefault:" + deviceId);
            if (SwitchOutcome == AudioOutputSwitchOutcome.Switched && SwitchChangesDefault) DefaultId = deviceId;
            return new AudioOutputSwitchResult(SwitchOutcome, SwitchOutcome == AudioOutputSwitchOutcome.Switched ? null : "simulated " + SwitchOutcome);
        }
    }

    private sealed class FakeActions : ISystemActions
    {
        public readonly List<string> Calls = new();
        public bool OpenOk = true;

        public bool TryReadVolume(out VolumeState state) { state = new VolumeState(40, false); return true; }
        public bool TrySetVolume(int percent) => true;
        public bool TryAdjustVolume(int deltaPercent, out int newPercent) { newPercent = 50; return true; }
        public bool TrySetMute(bool muted) => true;
        public bool SendMediaKey(MediaKey key) => true;
        public bool Sleep() => true;
        public bool SignOut() => true;
        public bool Restart() => true;
        public bool ShutDown() => true;
        public bool CancelShutdown() => true;
        public bool Hibernate() => true;
        public bool EmptyRecycleBin() => true;
        public bool OpenTarget(string target) { Calls.Add("open:" + target); return OpenOk; }
        public bool TurnOffScreen() => true;
        public bool ScheduleShutdown(int seconds) => true;
        public bool ScheduleRestart(int seconds) => true;
        public string? SaveScreenshot() => null;
        public string? SaveScreenshotAllMonitors() => null;
        public string? SaveScreenshotOfScreen(int screenIndex) => null;
        public bool CopyScreenshotToClipboard() => true;
        public bool CopyScreenshotOfScreenToClipboard(int screenIndex) => true;
        public bool CopyAllMonitorsScreenshotToClipboard() => true;
        public bool LaunchShareXRegion(string path, out string? error) { error = null; return true; }
    }

    private sealed class Rig
    {
        public readonly FakeActions Actions = new();
        public readonly FakeRadios Radios = new();
        public readonly FakeAudioOutputs Audio = new();
        public readonly List<string> Logs = new();
        public readonly List<string> Notifications = new();
        public readonly List<(string Result, bool Success, string? Detail)> Records = new();
        public bool DryRun;
        public SystemCommandExecutor Executor = null!;

        public Rig Build()
        {
            Executor = new SystemCommandExecutor(
                Actions,
                DryRun,
                catalog: null,
                confirm: (_, _) => Task.FromResult(true),
                logInfo: Logs.Add,
                logWarn: Logs.Add,
                notify: Notifications.Add,
                record: (result, success, detail) => Records.Add((result, success, detail)),
                setState: (_, _) => { },
                radios: Radios,
                audioOutputs: Audio);
            return this;
        }

        public async Task RunAsync(string transcript, CancellationToken token = default)
        {
            var command = SystemCommandParser.Parse(transcript);
            Assert.NotNull(command);
            await Executor.ExecuteAsync(command!, token);
        }

        public async Task RunCommandAsync(SystemCommand command, CancellationToken token = default) =>
            await Executor.ExecuteAsync(command, token);
    }

    // ---------------------------------------------------------------------------------------------------------
    // parser: Wi-Fi / Bluetooth
    // ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("wifi status")]
    [InlineData("wi-fi status")]
    [InlineData("WiFi state")]
    [InlineData("what's my wifi status")]
    [InlineData("what is my Wi-Fi status")]
    [InlineData("whats my wifi state")]
    [InlineData("tell me my wifi status")]
    [InlineData("show my wi-fi status")]
    [InlineData("check wifi status")]
    [InlineData("is wifi on")]
    [InlineData("is wi-fi off")]
    [InlineData("is my wifi enabled")]
    [InlineData("is the wifi radio disabled")]
    [InlineData("is wifi turned on")]
    [InlineData("what's my wifi")]
    public void WifiStatusPhrases(string transcript) =>
        Assert.Equal(SystemCommandKind.WifiStatus, Parse(transcript).Kind);

    [Theory]
    [InlineData("turn on wifi")]
    [InlineData("turn on the Wi-Fi")]
    [InlineData("turn on my wifi radio")]
    [InlineData("turn wifi on")]
    [InlineData("turn the wi-fi on")]
    [InlineData("turn wifi back on")]
    [InlineData("turn wifi on again")]
    [InlineData("switch on wifi")]
    [InlineData("switch the wifi on")]
    [InlineData("enable wifi")]
    [InlineData("enable the wifi radio")]
    [InlineData("start wifi")]
    [InlineData("wifi on")]
    [InlineData("hey computer, turn on wifi please")]
    public void WifiOnPhrases(string transcript) =>
        Assert.Equal(SystemCommandKind.WifiOn, Parse(transcript).Kind);

    [Theory]
    [InlineData("turn off wifi")]
    [InlineData("turn off the Wi-Fi")]
    [InlineData("turn off my wifi radio")]
    [InlineData("turn wifi off")]
    [InlineData("turn the wi-fi off")]
    [InlineData("turn wifi back off")]
    [InlineData("switch off wifi")]
    [InlineData("switch the wifi off")]
    [InlineData("disable wifi")]
    [InlineData("disable the wifi radio")]
    [InlineData("shut off wifi")]
    [InlineData("wifi off")]
    public void WifiOffPhrases(string transcript) =>
        Assert.Equal(SystemCommandKind.WifiOff, Parse(transcript).Kind);

    [Theory]
    [InlineData("bluetooth status")]
    [InlineData("what's my bluetooth status")]
    [InlineData("what is my bluetooth state")]
    [InlineData("tell me my bluetooth status")]
    [InlineData("is bluetooth on")]
    [InlineData("is the bluetooth radio off")]
    [InlineData("is my bluetooth enabled")]
    [InlineData("what's bluetooth")]
    public void BluetoothStatusPhrases(string transcript) =>
        Assert.Equal(SystemCommandKind.BluetoothStatus, Parse(transcript).Kind);

    [Theory]
    [InlineData("turn on bluetooth")]
    [InlineData("turn on the bluetooth")]
    [InlineData("turn on my bluetooth radio")]
    [InlineData("turn bluetooth on")]
    [InlineData("turn bluetooth back on")]
    [InlineData("switch on bluetooth")]
    [InlineData("switch bluetooth on")]
    [InlineData("enable bluetooth")]
    [InlineData("bluetooth on")]
    public void BluetoothOnPhrases(string transcript) =>
        Assert.Equal(SystemCommandKind.BluetoothOn, Parse(transcript).Kind);

    [Theory]
    [InlineData("turn off bluetooth")]
    [InlineData("turn off the bluetooth")]
    [InlineData("turn off my bluetooth radio")]
    [InlineData("turn bluetooth off")]
    [InlineData("turn bluetooth back off")]
    [InlineData("switch off bluetooth")]
    [InlineData("switch bluetooth off")]
    [InlineData("disable bluetooth")]
    [InlineData("bluetooth off")]
    public void BluetoothOffPhrases(string transcript) =>
        Assert.Equal(SystemCommandKind.BluetoothOff, Parse(transcript).Kind);

    [Theory]
    [InlineData("turn off the screen", SystemCommandKind.ScreenOff)]
    [InlineData("turn off the computer", SystemCommandKind.Shutdown)]
    [InlineData("what's my ip address", SystemCommandKind.SystemInfo)]
    [InlineData("what's my volume", SystemCommandKind.VolumeStatus)]
    [InlineData("open bluetooth settings", SystemCommandKind.OpenSettingsPage)]
    [InlineData("open wifi settings", SystemCommandKind.OpenSettingsPage)]
    public void RadioPhrases_DoNotCollideWithExistingCommands(string transcript, SystemCommandKind expected) =>
        Assert.Equal(expected, Parse(transcript).Kind);

    [Theory]
    [InlineData("my wifi password is hunter2")]
    [InlineData("what's my wifi password")]
    [InlineData("wifi password")]
    [InlineData("turn on the tv")]
    [InlineData("turn off the lights")]
    [InlineData("bluetooth headphones")]
    [InlineData("wifi connected")]
    public void UnrelatedWifiBluetoothWords_AreNotMatched(string transcript) =>
        AssertNotSystemCommand(transcript);

    // ---------------------------------------------------------------------------------------------------------
    // parser: audio output status / list / switch
    // ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("what audio output is active")]
    [InlineData("what audio output is active?")]
    [InlineData("what audio output is currently active")]
    [InlineData("what's my audio output")]
    [InlineData("what is my audio output device")]
    [InlineData("what's the current audio output")]
    [InlineData("what's the default audio output")]
    [InlineData("what's the active audio output device")]
    [InlineData("which audio output is active")]
    [InlineData("which audio output is default")]
    [InlineData("which audio output am i using")]
    [InlineData("what audio output am i using")]
    [InlineData("which audio device is active")]
    [InlineData("what sound output is active")]
    [InlineData("what's the default playback device")]
    [InlineData("what's my default output device")]
    [InlineData("audio output status")]
    [InlineData("audio output")]
    [InlineData("audio output device")]
    [InlineData("sound output state")]
    [InlineData("playback device status")]
    [InlineData("what am i listening on")]
    public void AudioOutputStatusPhrases(string transcript) =>
        Assert.Equal(SystemCommandKind.AudioOutputStatus, Parse(transcript).Kind);

    [Theory]
    [InlineData("list audio outputs")]
    [InlineData("list audio output devices")]
    [InlineData("list audio devices")]
    [InlineData("list the audio outputs")]
    [InlineData("list my audio devices")]
    [InlineData("list playback devices")]
    [InlineData("show audio outputs")]
    [InlineData("show me the audio devices")]
    [InlineData("show available audio outputs")]
    [InlineData("what audio outputs are available")]
    [InlineData("show playback devices")]
    [InlineData("available playback devices")]
    [InlineData("what audio devices are available")]
    [InlineData("what audio outputs are connected")]
    [InlineData("what audio outputs do i have")]
    [InlineData("what audio devices do i have")]
    [InlineData("which audio outputs are available")]
    [InlineData("what audio outputs can i use")]
    [InlineData("available audio outputs")]
    [InlineData("audio outputs")]
    [InlineData("playback devices")]
    public void AudioOutputListPhrases(string transcript) =>
        Assert.Equal(SystemCommandKind.AudioOutputList, Parse(transcript).Kind);

    [Theory]
    [InlineData("switch audio to headphones", "headphones")]
    [InlineData("switch audio output to headphones", "headphones")]
    [InlineData("switch the audio output to the headphones", "the headphones")]
    [InlineData("switch the audio output device to headphones", "headphones")]
    [InlineData("switch audio output device to headphones", "headphones")]
    [InlineData("change audio output to speakers", "speakers")]
    [InlineData("change the audio to speakers", "speakers")]
    [InlineData("change sound output to speakers", "speakers")]
    [InlineData("set audio output to speakers", "speakers")]
    [InlineData("set the default audio output to headphones", "headphones")]
    [InlineData("set default audio output device to headphones", "headphones")]
    [InlineData("switch output to speakers", "speakers")]
    [InlineData("change playback device to headphones", "headphones")]
    [InlineData("route audio to headphones", "headphones")]
    [InlineData("move audio to headphones", "headphones")]
    [InlineData("use speakers", "speakers")]
    [InlineData("use the speakers", "the speakers")]
    [InlineData("use my headphones", "my headphones")]
    [InlineData("use my headphones for audio", "my headphones")]
    [InlineData("use headphones as output", "headphones")]
    [InlineData("use the headphones as my audio output", "the headphones")]
    [InlineData("hey computer, switch audio to headphones please", "headphones")]
    [InlineData("switch audio to headphones for me", "headphones")]
    [InlineData("switches audio to headphones", "headphones")]
    [InlineData("switch to headphones", "headphones")]
    [InlineData("switch to my speakers", "my speakers")]
    [InlineData("change to headphones", "headphones")]
    public void AudioOutputSwitchPhrases_CaptureDeviceQuery(string transcript, string expectedQuery)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.AudioOutputSwitch, command.Kind);
        Assert.Equal(expectedQuery, command.AppTarget);
    }

    [Theory]
    [InlineData("switch to spotify")]
    [InlineData("switch to brave")]
    [InlineData("open audio output")]
    [InlineData("switch audio")]
    [InlineData("set audio output")]
    [InlineData("audio output to")]
    public void AudioSwitch_DoesNotHijackBareAppLaunchOrIncompletePhrases(string transcript) =>
        AssertNotSystemCommand(transcript);

    // ---------------------------------------------------------------------------------------------------------
    // parser: Night light / Focus assist settings shortcuts (honest, no toggle pretence)
    // ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("turn on night light")]
    [InlineData("turn off the night light")]
    [InlineData("turn night light on")]
    [InlineData("turn night light off")]
    [InlineData("switch on night light")]
    [InlineData("switch night light off")]
    [InlineData("enable nightlight")]
    [InlineData("disable night light")]
    [InlineData("toggle night light")]
    [InlineData("night light on")]
    [InlineData("night light off")]
    [InlineData("nightlight")]
    [InlineData("is night light on")]
    [InlineData("turn on my night light")]
    public void NightLightTogglePhrases_OpenTheSettingsPageWithToggleIntent(string transcript)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.OpenSettingsPage, command.Kind);
        Assert.Equal("nightlight", command.Key);
        Assert.Equal("ms-settings:nightlight", command.AppTarget);
        Assert.True(command.ToggleIntent);
    }

    [Theory]
    [InlineData("open night light settings")]
    [InlineData("open nightlight settings")]
    [InlineData("open the night light settings")]
    [InlineData("open night light")]
    [InlineData("open nightlight")]
    [InlineData("night light settings")]
    public void NightLightOpenPhrases_UseNormalSettingsPageWithoutToggleIntent(string transcript)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.OpenSettingsPage, command.Kind);
        Assert.Equal("nightlight", command.Key);
        Assert.Equal("ms-settings:nightlight", command.AppTarget);
        Assert.False(command.ToggleIntent);
    }

    [Theory]
    [InlineData("turn on focus assist")]
    [InlineData("turn off focus assist")]
    [InlineData("turn focus assist on")]
    [InlineData("turn focus assist off")]
    [InlineData("switch on focus assist")]
    [InlineData("enable focus assist")]
    [InlineData("disable focus assist")]
    [InlineData("focus assist on")]
    [InlineData("focus assist off")]
    [InlineData("focus assist")]
    [InlineData("is focus assist on")]
    [InlineData("turn on focus mode")]
    [InlineData("turn on do not disturb")]
    [InlineData("turn off do not disturb")]
    [InlineData("do not disturb on")]
    [InlineData("do not disturb")]
    [InlineData("enable dnd")]
    [InlineData("disable dnd")]
    [InlineData("turn on quiet hours")]
    [InlineData("quiet hours off")]
    public void FocusAssistTogglePhrases_OpenTheSettingsPageWithToggleIntent(string transcript)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.OpenSettingsPage, command.Kind);
        Assert.Equal("focusassist", command.Key);
        Assert.Equal("ms-settings:quiethours", command.AppTarget);
        Assert.True(command.ToggleIntent);
    }

    [Theory]
    [InlineData("open focus assist settings")]
    [InlineData("open focus assist")]
    [InlineData("open focus mode")]
    [InlineData("open do not disturb settings")]
    [InlineData("open do not disturb")]
    [InlineData("open quiet hours")]
    [InlineData("open quiet hours settings")]
    [InlineData("focus assist settings")]
    [InlineData("do not disturb settings")]
    [InlineData("open focus assist and do not disturb settings")]
    public void FocusAssistOpenPhrases_UseNormalSettingsPageWithoutToggleIntent(string transcript)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.OpenSettingsPage, command.Kind);
        Assert.Equal("focusassist", command.Key);
        Assert.Equal("ms-settings:quiethours", command.AppTarget);
        Assert.False(command.ToggleIntent);
    }

    [Fact]
    public void NightLightFocusAssist_AddUrisAndLabels_LeaveExistingMappingsIntact()
    {
        Assert.Equal("ms-settings:nightlight", SystemCommandLocations.SettingsUri("nightlight"));
        Assert.Equal("Night light settings", SystemCommandLocations.SettingsLabels["nightlight"]);
        Assert.Equal("ms-settings:quiethours", SystemCommandLocations.SettingsUri("focusassist"));
        Assert.Equal("Focus assist and Do not disturb settings", SystemCommandLocations.SettingsLabels["focusassist"]);
        Assert.True(SystemCommandLocations.IsKnownSettingsKey("nightlight"));
        Assert.True(SystemCommandLocations.IsKnownSettingsKey("focusassist"));

        // Existing pages are unchanged.
        Assert.Equal("ms-settings:bluetooth", SystemCommandLocations.SettingsUri("bluetooth"));
        Assert.Equal("ms-settings:network-wifi", SystemCommandLocations.SettingsUri("wifi"));
        Assert.Equal("ms-settings:notifications", SystemCommandLocations.SettingsUri("notifications"));
        Assert.Equal("Bluetooth settings", SystemCommandLocations.SettingsLabels["bluetooth"]);
        var notifications = Parse("open notifications settings");
        Assert.Equal("notifications", notifications.Key);
        Assert.Equal("ms-settings:notifications", notifications.AppTarget);
        Assert.False(notifications.ToggleIntent);
        var bluetooth = Parse("open Bluetooth settings");
        Assert.Equal("bluetooth", bluetooth.Key);
        Assert.Equal("ms-settings:bluetooth", bluetooth.AppTarget);
        Assert.False(bluetooth.ToggleIntent);
    }

    [Fact]
    public void NightLightAndFocusAssistCommands_AreFree_NotProGated()
    {
        foreach (var kind in new[] { SystemCommandKind.WifiOn, SystemCommandKind.WifiOff, SystemCommandKind.WifiStatus,
                     SystemCommandKind.BluetoothOn, SystemCommandKind.BluetoothOff, SystemCommandKind.BluetoothStatus,
                     SystemCommandKind.AudioOutputStatus, SystemCommandKind.AudioOutputList, SystemCommandKind.AudioOutputSwitch })
        {
            Assert.False(ProFeaturePolicy.TryGetProOnlyFeature(kind, out var label), kind.ToString());
            Assert.False(ProFeaturePolicy.IsProOnly(kind), kind.ToString());
            Assert.Equal(string.Empty, label);
        }
        Assert.False(ProFeaturePolicy.TryGetProOnlyFeature(Parse("turn on night light").Kind, out _));
        Assert.False(ProFeaturePolicy.TryGetProOnlyFeature(Parse("turn on focus assist").Kind, out _));
        Assert.False(ProFeaturePolicy.TryGetProOnlyFeature(Parse("turn on wifi").Kind, out _));
        Assert.False(ProFeaturePolicy.TryGetProOnlyFeature(Parse("use speakers").Kind, out _));
    }

    // ---------------------------------------------------------------------------------------------------------
    // pure friendly-name matcher
    // ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("speakers", "id-speakers")]
    [InlineData("speaker", "id-speakers")]
    [InlineData("SPEAKERS", "id-speakers")]
    [InlineData("the speakers", "id-speakers")]
    [InlineData("my speakers", "id-speakers")]
    [InlineData("Speakers (Realtek(R) Audio)", "id-speakers")]
    [InlineData("speakers realtek r audio", "id-speakers")]
    [InlineData("realtek speakers", "id-speakers")]
    [InlineData("headphones", "id-headphones")]
    [InlineData("headphone", "id-headphones")]
    [InlineData("the headphones", "id-headphones")]
    [InlineData("my headphones please", "id-headphones")]
    [InlineData("headset", "id-headphones")]
    [InlineData("earphones", "id-headphones")]
    [InlineData("earbuds", "id-headphones")]
    [InlineData("Headphones (Realtek(R) Audio)", "id-headphones")]
    [InlineData("realtek headphones", "id-headphones")]
    [InlineData("samsung", "id-hdmi")]
    [InlineData("odessa", "id-hdmi")]
    [InlineData("nvidia", "id-hdmi")]
    [InlineData("samsung odessa", "id-hdmi")]
    [InlineData("nvidia high definition audio", "id-hdmi")]
    [InlineData("Samsung Odessa (NVIDIA High Definition Audio)", "id-hdmi")]
    public void Matcher_UniqueMatches_ReturnsTheDevice(string query, string expectedId)
    {
        var match = AudioOutputMatcher.Match(query, SampleDevices);
        Assert.Equal(AudioOutputMatchKind.Unique, match.Kind);
        Assert.NotNull(match.Device);
        Assert.Equal(expectedId, match.Device!.Id);
        Assert.Single(match.Candidates);
    }

    [Theory]
    [InlineData("realtek")]
    [InlineData("realtek audio")]
    [InlineData("audio")]
    public void Matcher_AmbiguousMatches_ReturnAllCandidatesAndNeverGuess(string query)
    {
        var match = AudioOutputMatcher.Match(query, SampleDevices);
        Assert.Equal(AudioOutputMatchKind.Ambiguous, match.Kind);
        Assert.Null(match.Device);
        Assert.True(match.Candidates.Count > 1, "Expected more than one candidate for " + query);
        Assert.All(match.Candidates, device => Assert.Contains(device, SampleDevices));
    }

    [Fact]
    public void Matcher_AmbiguousRealtek_ReturnsSpeakersAndHeadphonesInDeviceOrder()
    {
        var match = AudioOutputMatcher.Match("realtek", SampleDevices);
        Assert.Equal(AudioOutputMatchKind.Ambiguous, match.Kind);
        Assert.Equal(new[] { "id-speakers", "id-headphones" }, match.Candidates.Select(device => device.Id).ToArray());
    }

    [Fact]
    public void Matcher_TwoSpeakers_AreAmbiguous_ButFullNameIsUnique()
    {
        var devices = new[]
        {
            new AudioOutputDevice("usb", "Speakers (USB Audio Device)"),
            new AudioOutputDevice("realtek", "Speakers (Realtek(R) Audio)"),
        };
        var ambiguous = AudioOutputMatcher.Match("speakers", devices);
        Assert.Equal(AudioOutputMatchKind.Ambiguous, ambiguous.Kind);
        Assert.Null(ambiguous.Device);
        Assert.Equal(2, ambiguous.Candidates.Count);

        var exact = AudioOutputMatcher.Match("Speakers (USB Audio Device)", devices);
        Assert.Equal(AudioOutputMatchKind.Unique, exact.Kind);
        Assert.Equal("usb", exact.Device!.Id);

        var byBrand = AudioOutputMatcher.Match("usb audio", devices);
        Assert.Equal(AudioOutputMatchKind.Unique, byBrand.Kind);
        Assert.Equal("usb", byBrand.Device!.Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("the")]
    [InlineData("bluetooth")]
    [InlineData("bluetooth headphones")]
    [InlineData("hdmi")]
    [InlineData("microphone")]
    [InlineData("speakers usb")]
    [InlineData("not a real output")]
    public void Matcher_NoMatch_ReturnsNone(string? query)
    {
        var match = AudioOutputMatcher.Match(query, SampleDevices);
        Assert.Equal(AudioOutputMatchKind.None, match.Kind);
        Assert.Null(match.Device);
        Assert.Empty(match.Candidates);
    }

    [Fact]
    public void Matcher_NoDevices_IsAlwaysNone()
    {
        Assert.Equal(AudioOutputMatchKind.None, AudioOutputMatcher.Match("speakers", Array.Empty<AudioOutputDevice>()).Kind);
        Assert.Equal(AudioOutputMatchKind.None, AudioOutputMatcher.Match("speakers", null).Kind);
    }

    [Fact]
    public void Matcher_PrefersExactCoreLabel_OverBroaderWordMatches()
    {
        var devices = new[]
        {
            new AudioOutputDevice("headphones", "Headphones (Realtek(R) Audio)"),
            new AudioOutputDevice("headset", "Headset Earphone (HyperX Cloud)"),
        };
        Assert.Equal("headset", AudioOutputMatcher.Match("headset", devices).Device!.Id);
        Assert.Equal("headphones", AudioOutputMatcher.Match("headphones", devices).Device!.Id);
        // "headset" is not ambiguous even though the Headphones device has a headset-ish synonym: tiered matching
        // stops at the first tier (exact core label) that has any hit.
        Assert.Equal(AudioOutputMatchKind.Unique, AudioOutputMatcher.Match("headset", devices).Kind);
    }

    // ---------------------------------------------------------------------------------------------------------
    // platform seam safety: pure mapping + cancellation before any WinRT call
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void RadioStateMapping_IsTotalAndPredictable()
    {
        Assert.Equal(RadioPowerState.On, WindowsRadioActions.MapState(RadioState.On));
        Assert.Equal(RadioPowerState.Off, WindowsRadioActions.MapState(RadioState.Off));
        Assert.Equal(RadioPowerState.Disabled, WindowsRadioActions.MapState(RadioState.Disabled));
        Assert.Equal(RadioPowerState.Unknown, WindowsRadioActions.MapState(RadioState.Unknown));
        Assert.Equal(RadioPowerState.Unknown, WindowsRadioActions.MapState((RadioState)99));
    }

    [Fact]
    public async Task RealRadioSeam_HonoursCancellationBeforeTouchingWinRT()
    {
        var radios = new WindowsRadioActions();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => radios.ReadAsync(RadioKind.Wifi, cancelled.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => radios.SetAsync(RadioKind.Bluetooth, on: true, cancelled.Token));
    }


    // ---------------------------------------------------------------------------------------------------------
    // executor: Wi-Fi / Bluetooth status
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task WifiStatus_OnOffDisabled_ReportReadState_WithMetadataOnlyLogs()
    {
        var rig = new Rig().Build();

        rig.Radios.ReadResult = new RadioResult(RadioOutcome.Ok, RadioPowerState.On);
        await rig.RunAsync("what's my wifi status");
        Assert.Equal(new[] { "read:Wifi" }, rig.Radios.Calls.ToArray());
        Assert.Contains("Wi-Fi is on.", rig.Notifications);
        Assert.Equal(("Wi-Fi on", true, (string?)null), rig.Records[^1]);
        Assert.Contains("WIFI_STATUS state=on", rig.Logs);
        Assert.DoesNotContain(rig.Logs, line => line.StartsWith("WIFI_STATUS_FAILED", StringComparison.Ordinal));

        rig.Radios.ReadResult = new RadioResult(RadioOutcome.Ok, RadioPowerState.Off);
        await rig.RunAsync("is wifi on");
        Assert.Contains("Wi-Fi is off.", rig.Notifications);
        Assert.Equal(("Wi-Fi off", true, (string?)null), rig.Records[^1]);
        Assert.Contains("WIFI_STATUS state=off", rig.Logs);

        rig.Radios.ReadResult = new RadioResult(RadioOutcome.Ok, RadioPowerState.Disabled);
        await rig.RunAsync("wifi status");
        Assert.Contains("Wi-Fi is disabled on this PC.", rig.Notifications);
        Assert.Equal(("Wi-Fi disabled", true, (string?)null), rig.Records[^1]);
        Assert.Contains("WIFI_STATUS state=disabled", rig.Logs);

        Assert.DoesNotContain(rig.Radios.Calls, call => call.StartsWith("set:", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Records, record => !record.Success);
        Assert.Empty(rig.Audio.Calls);
        Assert.Empty(rig.Actions.Calls);
    }

    [Fact]
    public async Task BluetoothStatus_OnOff_ReadsBluetoothRadioAndReports()
    {
        var rig = new Rig().Build();
        rig.Radios.ReadResult = new RadioResult(RadioOutcome.Ok, RadioPowerState.On);
        await rig.RunAsync("is bluetooth on");
        Assert.Equal(new[] { "read:Bluetooth" }, rig.Radios.Calls.ToArray());
        Assert.Contains("Bluetooth is on.", rig.Notifications);
        Assert.Equal(("Bluetooth on", true, (string?)null), rig.Records[^1]);
        Assert.Contains("BLUETOOTH_STATUS state=on", rig.Logs);

        rig.Radios.ReadResult = new RadioResult(RadioOutcome.Ok, RadioPowerState.Off);
        await rig.RunAsync("what's my bluetooth status");
        Assert.Contains("Bluetooth is off.", rig.Notifications);
        Assert.Equal(("Bluetooth off", true, (string?)null), rig.Records[^1]);
        Assert.Contains("BLUETOOTH_STATUS state=off", rig.Logs);
        Assert.DoesNotContain(rig.Radios.Calls, call => call.StartsWith("set:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WifiStatus_Failures_AreFriendly_Logged_AndNeverToggle()
    {
        var rig = new Rig().Build();

        rig.Radios.ReadResult = new RadioResult(RadioOutcome.NotFound);
        await rig.RunAsync("wifi status");
        Assert.Contains("I couldn't find a Wi-Fi radio on this PC.", rig.Notifications);
        Assert.Equal(("Couldn't read Wi-Fi status", false, "not-found"), rig.Records[^1]);
        Assert.Contains("WIFI_STATUS_FAILED reason=not-found", rig.Logs);

        rig.Radios.ReadResult = new RadioResult(RadioOutcome.DeniedByUser);
        await rig.RunAsync("wifi status");
        Assert.Contains("Windows denied radio access. Check Privacy > Radios in Windows settings and try again.", rig.Notifications);
        Assert.False(rig.Records[^1].Success);
        Assert.Contains("WIFI_STATUS_FAILED reason=denied-by-user", rig.Logs);

        rig.Radios.ReadResult = new RadioResult(RadioOutcome.DeniedBySystem);
        await rig.RunAsync("wifi status");
        Assert.Contains("Windows is blocking radio access on this PC. Check Privacy > Radios in Windows settings.", rig.Notifications);
        Assert.Contains("WIFI_STATUS_FAILED reason=denied-by-system", rig.Logs);

        rig.Radios.ReadResult = new RadioResult(RadioOutcome.Denied);
        await rig.RunAsync("wifi status");
        Assert.Contains("Windows couldn't grant radio access.", rig.Notifications);
        Assert.Contains("WIFI_STATUS_FAILED reason=denied", rig.Logs);

        rig.Radios.ReadResult = new RadioResult(RadioOutcome.UnknownState, RadioPowerState.Unknown);
        await rig.RunAsync("wifi status");
        Assert.Contains("Windows didn't report the Wi-Fi state.", rig.Notifications);
        Assert.Contains("WIFI_STATUS_FAILED reason=unknown-state", rig.Logs);

        rig.Radios.ReadResult = new RadioResult(RadioOutcome.Failed, RadioPowerState.Unknown, "simulated radio failure");
        await rig.RunAsync("wifi status");
        Assert.Contains("I couldn't read the Wi-Fi status.", rig.Notifications);
        Assert.Equal(("Couldn't read Wi-Fi status", false, "simulated radio failure"), rig.Records[^1]);
        Assert.Contains("WIFI_STATUS_FAILED reason=failed detail=simulated radio failure", rig.Logs);

        Assert.DoesNotContain(rig.Radios.Calls, call => call.StartsWith("set:", StringComparison.Ordinal));
        Assert.All(rig.Records, record => Assert.False(record.Success));
        Assert.All(rig.Notifications, notification => Assert.DoesNotContain(" is on.", notification, StringComparison.Ordinal));
    }

    // ---------------------------------------------------------------------------------------------------------
    // executor: Wi-Fi / Bluetooth toggles
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task WifiOnOff_ChangedAndAlready_ReportSuccessWithReadBackLogs()
    {
        var rig = new Rig().Build();

        rig.Radios.SetResult = new RadioResult(RadioOutcome.Changed, RadioPowerState.On);
        await rig.RunAsync("turn on wifi");
        Assert.Equal(new[] { "set:Wifi:on" }, rig.Radios.Calls.ToArray());
        Assert.Contains("Wi-Fi is on.", rig.Notifications);
        Assert.Equal(("Wi-Fi on", true, (string?)null), rig.Records[^1]);
        Assert.Contains("WIFI_ON already=false", rig.Logs);

        rig.Radios.Calls.Clear();
        rig.Radios.SetResult = new RadioResult(RadioOutcome.Changed, RadioPowerState.Off);
        await rig.RunAsync("turn off wifi");
        Assert.Equal(new[] { "set:Wifi:off" }, rig.Radios.Calls.ToArray());
        Assert.Contains("Wi-Fi is off.", rig.Notifications);
        Assert.Equal(("Wi-Fi off", true, (string?)null), rig.Records[^1]);
        Assert.Contains("WIFI_OFF already=false", rig.Logs);

        rig.Radios.SetResult = new RadioResult(RadioOutcome.AlreadyInState, RadioPowerState.On);
        await rig.RunAsync("turn on wifi");
        Assert.Contains("Wi-Fi is already on.", rig.Notifications);
        Assert.Equal(("Wi-Fi on", true, (string?)null), rig.Records[^1]);
        Assert.Contains("WIFI_ON already=true", rig.Logs);

        rig.Radios.SetResult = new RadioResult(RadioOutcome.AlreadyInState, RadioPowerState.Off);
        await rig.RunAsync("turn off wifi");
        Assert.Contains("Wi-Fi is already off.", rig.Notifications);
        Assert.Equal(("Wi-Fi off", true, (string?)null), rig.Records[^1]);
        Assert.Contains("WIFI_OFF already=true", rig.Logs);

        Assert.DoesNotContain(rig.Logs, line => line.Contains("_FAILED", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Records, record => !record.Success);
        Assert.Empty(rig.Audio.Calls);
        Assert.Empty(rig.Actions.Calls);
    }

    [Fact]
    public async Task BluetoothOnOff_UsesBluetoothRadio()
    {
        var rig = new Rig().Build();
        rig.Radios.SetResult = new RadioResult(RadioOutcome.Changed, RadioPowerState.On);
        await rig.RunAsync("turn on bluetooth");
        Assert.Equal(new[] { "set:Bluetooth:on" }, rig.Radios.Calls.ToArray());
        Assert.Contains("Bluetooth is on.", rig.Notifications);
        Assert.Equal(("Bluetooth on", true, (string?)null), rig.Records[^1]);
        Assert.Contains("BLUETOOTH_ON already=false", rig.Logs);

        rig.Radios.SetResult = new RadioResult(RadioOutcome.Changed, RadioPowerState.Off);
        await rig.RunAsync("turn off bluetooth");
        Assert.Contains("set:Bluetooth:off", rig.Radios.Calls);
        Assert.Contains("Bluetooth is off.", rig.Notifications);
        Assert.Equal(("Bluetooth off", true, (string?)null), rig.Records[^1]);
        Assert.Contains("BLUETOOTH_OFF already=false", rig.Logs);
    }

    [Fact]
    public async Task RadioSet_Failures_AreClear_Logged_AndRecordedAsFailures()
    {
        var rig = new Rig().Build();

        rig.Radios.SetResult = new RadioResult(RadioOutcome.NotFound);
        await rig.RunAsync("turn on wifi");
        Assert.Contains("I couldn't find a Wi-Fi radio on this PC.", rig.Notifications);
        Assert.Equal(("Couldn't turn Wi-Fi on", false, "not-found"), rig.Records[^1]);
        Assert.Contains("WIFI_ON_FAILED reason=not-found", rig.Logs);

        rig.Radios.SetResult = new RadioResult(RadioOutcome.Disabled, RadioPowerState.Disabled);
        await rig.RunAsync("turn on wifi");
        Assert.Contains("Wi-Fi is disabled on this PC. Turn it on in Windows settings or with the hardware switch.", rig.Notifications);
        Assert.Equal(("Couldn't turn Wi-Fi on", false, "disabled"), rig.Records[^1]);
        Assert.Contains("WIFI_ON_FAILED reason=disabled", rig.Logs);

        rig.Radios.SetResult = new RadioResult(RadioOutcome.DeniedByUser, RadioPowerState.Off);
        await rig.RunAsync("turn on wifi");
        Assert.Contains("Windows denied radio access. Check Privacy > Radios in Windows settings and try again.", rig.Notifications);
        Assert.Contains("WIFI_ON_FAILED reason=denied-by-user", rig.Logs);

        rig.Radios.SetResult = new RadioResult(RadioOutcome.DeniedBySystem, RadioPowerState.Off);
        await rig.RunAsync("turn on wifi");
        Assert.Contains("Windows is blocking radio access on this PC. Check Privacy > Radios in Windows settings.", rig.Notifications);
        Assert.Contains("WIFI_ON_FAILED reason=denied-by-system", rig.Logs);

        rig.Radios.SetResult = new RadioResult(RadioOutcome.Denied, RadioPowerState.Off);
        await rig.RunAsync("turn on wifi");
        Assert.Contains("Windows couldn't grant radio access.", rig.Notifications);
        Assert.Contains("WIFI_ON_FAILED reason=denied", rig.Logs);

        rig.Radios.SetResult = new RadioResult(RadioOutcome.ReadBackMismatch, RadioPowerState.Off);
        await rig.RunAsync("turn on wifi");
        Assert.Contains("I asked Windows to turn Wi-Fi on, but it's still off.", rig.Notifications);
        Assert.Equal(("Couldn't turn Wi-Fi on", false, "read-back-mismatch"), rig.Records[^1]);
        Assert.Contains("WIFI_ON_FAILED reason=read-back-mismatch", rig.Logs);

        rig.Radios.SetResult = new RadioResult(RadioOutcome.ReadBackMismatch, RadioPowerState.On);
        await rig.RunAsync("turn off wifi");
        Assert.Contains("I asked Windows to turn Wi-Fi off, but it's still on.", rig.Notifications);
        Assert.Equal(("Couldn't turn Wi-Fi off", false, "read-back-mismatch"), rig.Records[^1]);
        Assert.Contains("WIFI_OFF_FAILED reason=read-back-mismatch", rig.Logs);

        rig.Radios.SetResult = new RadioResult(RadioOutcome.ReadBackMismatch, RadioPowerState.Disabled);
        await rig.RunAsync("turn off wifi");
        Assert.Contains("I asked Windows to turn Wi-Fi off, but it's still disabled.", rig.Notifications);

        rig.Radios.SetResult = new RadioResult(RadioOutcome.Failed, RadioPowerState.Unknown, "simulated radio failure");
        await rig.RunAsync("turn on wifi");
        Assert.Contains("I couldn't turn Wi-Fi on. Try again.", rig.Notifications);
        Assert.Equal(("Couldn't turn Wi-Fi on", false, "simulated radio failure"), rig.Records[^1]);
        Assert.Contains("WIFI_ON_FAILED reason=failed detail=simulated radio failure", rig.Logs);

        rig.Radios.SetResult = new RadioResult(RadioOutcome.UnknownState, RadioPowerState.Unknown);
        await rig.RunAsync("turn off wifi");
        Assert.Contains("Windows didn't confirm the Wi-Fi state.", rig.Notifications);
        Assert.Contains("WIFI_OFF_FAILED reason=unknown-state", rig.Logs);

        rig.Radios.SetResult = new RadioResult(RadioOutcome.NotFound);
        await rig.RunAsync("turn on bluetooth");
        Assert.Contains("I couldn't find a Bluetooth radio on this PC.", rig.Notifications);
        Assert.Equal(("Couldn't turn Bluetooth on", false, "not-found"), rig.Records[^1]);
        Assert.Contains("BLUETOOTH_ON_FAILED reason=not-found", rig.Logs);

        Assert.All(rig.Records, record => Assert.False(record.Success));
        Assert.DoesNotContain(rig.Logs, line => line.StartsWith("WIFI_ON already=", StringComparison.Ordinal));
        Assert.All(rig.Notifications, notification => Assert.DoesNotContain(" is on.", notification, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Radio_DryRun_NeverCallsSeam_AndSimulatesToggles()
    {
        var rig = new Rig { DryRun = true }.Build();

        await rig.RunAsync("what's my wifi status");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=wifiStatus", rig.Logs);
        Assert.Contains("WIFI_STATUS state=on", rig.Logs);
        Assert.Contains("Wi-Fi is on.", rig.Notifications);
        Assert.Equal(("Wi-Fi on", true, (string?)null), rig.Records[^1]);

        await rig.RunAsync("turn off wifi");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=wifiOff", rig.Logs);
        Assert.Contains("WIFI_OFF already=false", rig.Logs);
        Assert.Contains("Wi-Fi is off.", rig.Notifications);
        Assert.Equal(("Wi-Fi off", true, (string?)null), rig.Records[^1]);

        await rig.RunAsync("wifi status");
        Assert.Contains("WIFI_STATUS state=off", rig.Logs);
        Assert.Contains("Wi-Fi is off.", rig.Notifications);

        await rig.RunAsync("turn off wifi");
        Assert.Contains("WIFI_OFF already=true", rig.Logs);
        Assert.Contains("Wi-Fi is already off.", rig.Notifications);
        Assert.Equal(("Wi-Fi off", true, (string?)null), rig.Records[^1]);

        await rig.RunAsync("turn on wifi");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=wifiOn", rig.Logs);
        Assert.Contains("WIFI_ON already=false", rig.Logs);
        Assert.Contains("Wi-Fi is on.", rig.Notifications);

        await rig.RunAsync("turn on wifi");
        Assert.Contains("WIFI_ON already=true", rig.Logs);
        Assert.Contains("Wi-Fi is already on.", rig.Notifications);

        await rig.RunAsync("turn off bluetooth");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=bluetoothOff", rig.Logs);
        Assert.Contains("BLUETOOTH_OFF already=false", rig.Logs);
        Assert.Contains("Bluetooth is off.", rig.Notifications);
        await rig.RunAsync("is bluetooth on");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=bluetoothStatus", rig.Logs);
        Assert.Contains("BLUETOOTH_STATUS state=off", rig.Logs);
        Assert.Contains("Bluetooth is off.", rig.Notifications);

        Assert.Empty(rig.Radios.Calls);
        Assert.Empty(rig.Audio.Calls);
        Assert.Empty(rig.Actions.Calls);
        Assert.DoesNotContain(rig.Records, record => !record.Success);
        Assert.DoesNotContain(rig.Logs, line => line.Contains("_FAILED", StringComparison.Ordinal));
    }

    // ---------------------------------------------------------------------------------------------------------
    // executor: audio output status / list / switch
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task AudioOutputStatus_ReportsActiveDefault_WithMetadataOnlyLogs()
    {
        var rig = new Rig().Build();
        await rig.RunAsync("what audio output is active?");

        Assert.Equal(new[] { "read" }, rig.Audio.Calls.ToArray());
        Assert.Contains("The active audio output is Speakers (Realtek(R) Audio).", rig.Notifications);
        Assert.Equal(("Audio output: Speakers (Realtek(R) Audio)", true, (string?)null), rig.Records[^1]);
        Assert.Contains("AUDIO_OUTPUT_STATUS devices=2 default=0", rig.Logs);
        Assert.DoesNotContain(rig.Logs, line => line.Contains("Realtek", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(rig.Logs, line => line.Contains("Speakers", StringComparison.OrdinalIgnoreCase));

        rig.Audio.DefaultId = "id-headphones";
        await rig.RunAsync("which audio output is active");
        Assert.Contains("The active audio output is Headphones (Realtek(R) Audio).", rig.Notifications);
        Assert.Equal(("Audio output: Headphones (Realtek(R) Audio)", true, (string?)null), rig.Records[^1]);
        Assert.Contains("AUDIO_OUTPUT_STATUS devices=2 default=1", rig.Logs);

        Assert.DoesNotContain(rig.Audio.Calls, call => call.StartsWith("setDefault:", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Records, record => !record.Success);
        Assert.Empty(rig.Actions.Calls);
    }

    [Fact]
    public async Task AudioOutputList_ListsDevices_MarksTheActiveOne_AndLogsOnlyMetadata()
    {
        var rig = new Rig().Build();
        await rig.RunAsync("list audio outputs");

        Assert.Equal(new[] { "read" }, rig.Audio.Calls.ToArray());
        Assert.Contains("Audio outputs: Speakers (Realtek(R) Audio) (active), Headphones (Realtek(R) Audio).", rig.Notifications);
        Assert.Equal(("Audio outputs: Speakers (Realtek(R) Audio) (active), Headphones (Realtek(R) Audio)", true, (string?)null), rig.Records[^1]);
        Assert.Contains("AUDIO_OUTPUT_LIST devices=2 default=0", rig.Logs);
        Assert.DoesNotContain(rig.Logs, line => line.Contains("Realtek", StringComparison.OrdinalIgnoreCase));

        rig.Audio.DefaultId = "id-headphones";
        await rig.RunAsync("what audio outputs are available");
        Assert.Contains("Audio outputs: Speakers (Realtek(R) Audio), Headphones (Realtek(R) Audio) (active).", rig.Notifications);
        Assert.Contains("AUDIO_OUTPUT_LIST devices=2 default=1", rig.Logs);
    }

    [Fact]
    public async Task AudioOutputList_WithNoDefault_StillListsDevices_WithoutActiveMarker()
    {
        var rig = new Rig().Build();
        rig.Audio.DefaultId = null;
        await rig.RunAsync("list audio outputs");
        Assert.Contains("Audio outputs: Speakers (Realtek(R) Audio), Headphones (Realtek(R) Audio).", rig.Notifications);
        Assert.Equal(("Audio outputs: Speakers (Realtek(R) Audio), Headphones (Realtek(R) Audio)", true, (string?)null), rig.Records[^1]);
        Assert.Contains("AUDIO_OUTPUT_LIST devices=2 default=-1", rig.Logs);
    }

    [Fact]
    public async Task AudioOutputSwitch_ByFriendlyName_SwitchesVerifiesAndReports()
    {
        var rig = new Rig().Build();
        await rig.RunAsync("switch audio to headphones");

        Assert.Equal(new[] { "read", "setDefault:id-headphones" }, rig.Audio.Calls.ToArray());
        Assert.Equal("id-headphones", rig.Audio.DefaultId);
        Assert.Contains("Default audio output is now Headphones (Realtek(R) Audio).", rig.Notifications);
        Assert.Equal(("Audio output: Headphones (Realtek(R) Audio)", true, (string?)null), rig.Records[^1]);
        Assert.Contains("AUDIO_OUTPUT_SWITCH matched=1 changed=true", rig.Logs);
        Assert.DoesNotContain(rig.Logs, line => line.Contains("Realtek", StringComparison.OrdinalIgnoreCase));

        await rig.RunAsync("what audio output is active");
        Assert.Contains("The active audio output is Headphones (Realtek(R) Audio).", rig.Notifications);

        rig.Audio.Calls.Clear();
        await rig.RunAsync("use speakers");
        Assert.Equal(new[] { "read", "setDefault:id-speakers" }, rig.Audio.Calls.ToArray());
        Assert.Equal("id-speakers", rig.Audio.DefaultId);
        Assert.Contains("Default audio output is now Speakers (Realtek(R) Audio).", rig.Notifications);

        // Spoken synonyms and determiners resolve to the same device.
        rig.Audio.Calls.Clear();
        await rig.RunAsync("use headset");
        Assert.Equal(new[] { "read", "setDefault:id-headphones" }, rig.Audio.Calls.ToArray());
        Assert.Contains("Default audio output is now Headphones (Realtek(R) Audio).", rig.Notifications);

        rig.Audio.Calls.Clear();
        await rig.RunAsync("use my headphones for audio");
        Assert.Equal("id-headphones", rig.Audio.DefaultId);
        Assert.Equal(new[] { "read" }, rig.Audio.Calls.ToArray());
        Assert.Contains("Headphones (Realtek(R) Audio) is already the active audio output.", rig.Notifications);
        Assert.Equal(("Audio output: Headphones (Realtek(R) Audio)", true, (string?)null), rig.Records[^1]);
        Assert.Contains("AUDIO_OUTPUT_SWITCH matched=1 changed=false", rig.Logs);

        rig.Audio.Calls.Clear();
        await rig.RunAsync("switch the audio output to the speakers");
        Assert.Equal(new[] { "read", "setDefault:id-speakers" }, rig.Audio.Calls.ToArray());
        Assert.Contains("Default audio output is now Speakers (Realtek(R) Audio).", rig.Notifications);

        Assert.DoesNotContain(rig.Logs, line => line.Contains("_FAILED", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Records, record => !record.Success);
        Assert.Empty(rig.Actions.Calls);
    }

    [Fact]
    public async Task AudioOutputSwitch_NoMatch_IsFriendly_AndLeavesDefaultUnchanged()
    {
        var rig = new Rig().Build();
        await rig.RunAsync("switch audio to bluetooth");

        Assert.Equal(new[] { "read" }, rig.Audio.Calls.ToArray());
        Assert.Equal("id-speakers", rig.Audio.DefaultId);
        Assert.Contains("I couldn't find an audio output matching \"bluetooth\". Available outputs: Speakers (Realtek(R) Audio), Headphones (Realtek(R) Audio).", rig.Notifications);
        Assert.Equal(("Couldn't find that audio output", false, "bluetooth"), rig.Records[^1]);
        Assert.Contains("AUDIO_OUTPUT_SWITCH_FAILED reason=no-match", rig.Logs);
        Assert.DoesNotContain(rig.Audio.Calls, call => call.StartsWith("setDefault:", StringComparison.Ordinal));
        Assert.False(rig.Records[^1].Success);
    }

    [Fact]
    public async Task AudioOutputSwitch_Ambiguous_AsksForTheFullName_AndLeavesDefaultUnchanged()
    {
        var rig = new Rig().Build();
        await rig.RunAsync("switch audio to realtek");

        Assert.Equal(new[] { "read" }, rig.Audio.Calls.ToArray());
        Assert.Equal("id-speakers", rig.Audio.DefaultId);
        Assert.Contains("More than one audio output matches \"realtek\": Speakers (Realtek(R) Audio), Headphones (Realtek(R) Audio). Try the full device name.", rig.Notifications);
        Assert.Equal(("Couldn't switch audio output", false, "ambiguous: 2 audio outputs matched"), rig.Records[^1]);
        Assert.Contains("AUDIO_OUTPUT_SWITCH_FAILED reason=ambiguous candidates=2", rig.Logs);
        Assert.False(rig.Records[^1].Success);
        Assert.DoesNotContain(rig.Audio.Calls, call => call.StartsWith("setDefault:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AudioOutputSwitch_PlatformFailures_AreClear_AndRecordedAsFailures()
    {
        var rig = new Rig().Build();
        rig.Audio.SwitchOutcome = AudioOutputSwitchOutcome.ReadBackMismatch;
        rig.Audio.SwitchChangesDefault = false;
        await rig.RunAsync("switch audio to headphones");
        Assert.Contains("I asked Windows to switch to Headphones (Realtek(R) Audio), but the active audio output didn't change.", rig.Notifications);
        Assert.Equal(("Couldn't switch audio output", false, "simulated ReadBackMismatch"), rig.Records[^1]);
        Assert.Contains("AUDIO_OUTPUT_SWITCH_FAILED reason=read-back-mismatch", rig.Logs);
        Assert.Equal("id-speakers", rig.Audio.DefaultId);
        Assert.False(rig.Records[^1].Success);

        rig.Audio.Calls.Clear();
        rig.Audio.SwitchOutcome = AudioOutputSwitchOutcome.Unsupported;
        await rig.RunAsync("switch audio to headphones");
        Assert.Contains("Windows didn't let me change the default audio output.", rig.Notifications);
        Assert.Equal(("Couldn't switch audio output", false, "simulated Unsupported"), rig.Records[^1]);
        Assert.Contains("AUDIO_OUTPUT_SWITCH_FAILED reason=unsupported detail=simulated Unsupported", rig.Logs);

        rig.Audio.Calls.Clear();
        rig.Audio.SwitchOutcome = AudioOutputSwitchOutcome.Failed;
        await rig.RunAsync("use headphones");
        Assert.Contains("I couldn't switch the audio output to Headphones (Realtek(R) Audio).", rig.Notifications);
        Assert.Equal(("Couldn't switch audio output", false, "simulated Failed"), rig.Records[^1]);
        Assert.Contains("AUDIO_OUTPUT_SWITCH_FAILED reason=failed detail=simulated Failed", rig.Logs);
        Assert.Equal("id-speakers", rig.Audio.DefaultId);
    }

    [Fact]
    public async Task AudioOutput_ReadFailures_AreFriendly_ForStatusListAndSwitch()
    {
        var rig = new Rig().Build();
        rig.Audio.ReadOk = false;

        await rig.RunAsync("what audio output is active");
        Assert.Contains("I couldn't read the audio outputs.", rig.Notifications);
        Assert.Equal(("Couldn't read the audio output", false, "simulated audio endpoint failure"), rig.Records[^1]);
        Assert.Contains("AUDIO_OUTPUT_STATUS_FAILED reason=read detail=simulated audio endpoint failure", rig.Logs);

        await rig.RunAsync("list audio outputs");
        Assert.Equal(("Couldn't read the audio outputs", false, "simulated audio endpoint failure"), rig.Records[^1]);
        Assert.Contains("AUDIO_OUTPUT_LIST_FAILED reason=read detail=simulated audio endpoint failure", rig.Logs);

        await rig.RunAsync("use speakers");
        Assert.Equal(("Couldn't switch audio output", false, "simulated audio endpoint failure"), rig.Records[^1]);
        Assert.Contains("AUDIO_OUTPUT_SWITCH_FAILED reason=read detail=simulated audio endpoint failure", rig.Logs);

        Assert.All(rig.Records, record => Assert.False(record.Success));
        Assert.DoesNotContain(rig.Audio.Calls, call => call.StartsWith("setDefault:", StringComparison.Ordinal));
        Assert.Equal("id-speakers", rig.Audio.DefaultId);
    }

    [Fact]
    public async Task AudioOutput_NoDevices_IsFriendly_ForStatusListAndSwitch()
    {
        var rig = new Rig().Build();
        rig.Audio.Devices.Clear();
        rig.Audio.DefaultId = null;

        await rig.RunAsync("what audio output is active");
        Assert.Contains("I couldn't find any audio output devices.", rig.Notifications);
        Assert.Equal(("Couldn't read the audio output", false, "no audio output devices were found"), rig.Records[^1]);
        Assert.Contains("AUDIO_OUTPUT_STATUS_FAILED reason=no-devices", rig.Logs);

        await rig.RunAsync("list audio outputs");
        Assert.Equal(("No audio outputs found", false, "no audio output devices were found"), rig.Records[^1]);
        Assert.Contains("AUDIO_OUTPUT_LIST_FAILED reason=no-devices", rig.Logs);

        await rig.RunAsync("switch audio to headphones");
        Assert.Contains("I couldn't find any audio output devices.", rig.Notifications);
        Assert.Equal(("Couldn't switch audio output", false, "no audio output devices were found"), rig.Records[^1]);
        Assert.Contains("AUDIO_OUTPUT_SWITCH_FAILED reason=no-devices", rig.Logs);

        Assert.All(rig.Records, record => Assert.False(record.Success));
        Assert.DoesNotContain(rig.Audio.Calls, call => call.StartsWith("setDefault:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AudioOutputStatus_NoDefault_IsReportedAsUnavailable()
    {
        var rig = new Rig().Build();
        rig.Audio.DefaultId = null;
        await rig.RunAsync("what audio output is active");
        Assert.Contains("I couldn't tell which audio output is active.", rig.Notifications);
        Assert.Equal(("Couldn't read the audio output", false, "Windows didn't report a default audio output"), rig.Records[^1]);
        Assert.Contains("AUDIO_OUTPUT_STATUS_FAILED reason=no-default", rig.Logs);
        Assert.False(rig.Records[^1].Success);
    }

    [Fact]
    public async Task AudioOutput_DryRun_NeverCallsSeam_AndSimulatesDevices()
    {
        var rig = new Rig { DryRun = true }.Build();

        await rig.RunAsync("what audio output is active");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=audioOutputStatus", rig.Logs);
        Assert.Contains("AUDIO_OUTPUT_STATUS devices=2 default=0", rig.Logs);
        Assert.Contains("The active audio output is Speakers (dry run).", rig.Notifications);
        Assert.Equal(("Audio output: Speakers (dry run)", true, (string?)null), rig.Records[^1]);

        await rig.RunAsync("list audio outputs");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=audioOutputList", rig.Logs);
        Assert.Contains("AUDIO_OUTPUT_LIST devices=2 default=0", rig.Logs);
        Assert.Contains("Audio outputs: Speakers (dry run) (active), Headphones (dry run).", rig.Notifications);

        await rig.RunAsync("switch audio to headphones");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=audioOutputSet", rig.Logs);
        Assert.Contains("AUDIO_OUTPUT_SWITCH matched=1 changed=true", rig.Logs);
        Assert.Contains("Default audio output is now Headphones (dry run).", rig.Notifications);
        Assert.Equal(("Audio output: Headphones (dry run)", true, (string?)null), rig.Records[^1]);

        await rig.RunAsync("what audio output is active");
        Assert.Contains("AUDIO_OUTPUT_STATUS devices=2 default=1", rig.Logs);
        Assert.Contains("The active audio output is Headphones (dry run).", rig.Notifications);

        await rig.RunAsync("use speakers");
        Assert.Contains("Default audio output is now Speakers (dry run).", rig.Notifications);

        await rig.RunAsync("switch audio to bluetooth");
        Assert.Contains("AUDIO_OUTPUT_SWITCH_FAILED reason=no-match", rig.Logs);
        Assert.Contains("I couldn't find an audio output matching \"bluetooth\". Available outputs: Speakers (dry run), Headphones (dry run).", rig.Notifications);

        Assert.Empty(rig.Audio.Calls);
        Assert.Empty(rig.Radios.Calls);
        Assert.Empty(rig.Actions.Calls);
        Assert.DoesNotContain(rig.Logs, line => line.Contains("Realtek", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(rig.Notifications, notification => notification.Contains("Realtek", StringComparison.OrdinalIgnoreCase));
    }

    // ---------------------------------------------------------------------------------------------------------
    // executor: Night light / Focus assist honest Settings shortcuts
    // ---------------------------------------------------------------------------------------------------------

    private const string NightLightHonestMessage = "Windows doesn't offer a direct Night light toggle, so I'm opening Night light settings — switch it there.";
    private const string FocusAssistHonestMessage = "Windows doesn't offer a direct Focus assist or Do not disturb toggle, so I'm opening Focus assist and Do not disturb settings — switch it there.";

    [Theory]
    [InlineData("turn on night light")]
    [InlineData("turn off night light")]
    [InlineData("enable nightlight")]
    [InlineData("night light on")]
    [InlineData("is night light on")]
    public async Task NightLight_ToggleIntent_OpensSettingsHonestly_AndNeverClaimsItToggled(string transcript)
    {
        var rig = new Rig().Build();
        await rig.RunAsync(transcript);

        Assert.Equal(new[] { "open:ms-settings:nightlight" }, rig.Actions.Calls.ToArray());
        Assert.Contains(NightLightHonestMessage, rig.Notifications);
        Assert.Equal(("Opened Night light settings", true, (string?)null), rig.Records[^1]);
        Assert.Contains("SETTINGS_TOGGLE_INTENT key=nightlight", rig.Logs);
        Assert.Contains("OPEN_SETTINGS_PAGE nightlight", rig.Logs);
        Assert.DoesNotContain(rig.Logs, line => line.StartsWith("SYSTEM_ACTION_FAILED", StringComparison.Ordinal));

        var joined = string.Join("\n", rig.Notifications.Concat(rig.Records.Select(record => record.Result)));
        Assert.DoesNotContain("Night light is on", joined, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Night light on", joined, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("turned on", joined, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("turned off", joined, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("opening", joined, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("settings", joined, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(rig.Radios.Calls);
        Assert.Empty(rig.Audio.Calls);
    }

    [Fact]
    public async Task NightLight_ExplicitOpen_UsesNormalOpeningWording_AndSettingsOpenerSeam()
    {
        var rig = new Rig().Build();
        await rig.RunAsync("open night light settings");

        Assert.Equal(new[] { "open:ms-settings:nightlight" }, rig.Actions.Calls.ToArray());
        Assert.Contains("Opening Night light settings...", rig.Notifications);
        Assert.Equal(("Opened Night light settings", true, (string?)null), rig.Records[^1]);
        Assert.Contains("OPEN_SETTINGS_PAGE nightlight", rig.Logs);
        Assert.DoesNotContain("SETTINGS_TOGGLE_INTENT", string.Join("\n", rig.Logs));
        Assert.DoesNotContain(rig.Notifications, notification => notification.Contains("doesn't offer a direct", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Logs, line => line.StartsWith("SYSTEM_ACTION_DRY_RUN", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("turn on focus assist")]
    [InlineData("turn off focus assist")]
    [InlineData("turn on do not disturb")]
    [InlineData("turn off do not disturb")]
    [InlineData("disable dnd")]
    [InlineData("focus assist on")]
    [InlineData("do not disturb")]
    [InlineData("enable quiet hours")]
    public async Task FocusAssist_ToggleIntent_OpensTheRightSettingsPageHonestly(string transcript)
    {
        var rig = new Rig().Build();
        await rig.RunAsync(transcript);

        Assert.Equal(new[] { "open:ms-settings:quiethours" }, rig.Actions.Calls.ToArray());
        Assert.Contains(FocusAssistHonestMessage, rig.Notifications);
        Assert.Equal(("Opened Focus assist and Do not disturb settings", true, (string?)null), rig.Records[^1]);
        Assert.Contains("SETTINGS_TOGGLE_INTENT key=focusassist", rig.Logs);
        Assert.Contains("OPEN_SETTINGS_PAGE focusassist", rig.Logs);
        Assert.DoesNotContain(rig.Logs, line => line.StartsWith("SYSTEM_ACTION_FAILED", StringComparison.Ordinal));

        var joined = string.Join("\n", rig.Notifications.Concat(rig.Records.Select(record => record.Result)));
        Assert.DoesNotContain("Focus assist is on", joined, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("turned on", joined, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("turned off", joined, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("opening", joined, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("settings", joined, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(rig.Radios.Calls);
        Assert.Empty(rig.Audio.Calls);
    }

    [Theory]
    [InlineData("open focus assist settings")]
    [InlineData("open do not disturb settings")]
    [InlineData("open quiet hours")]
    public async Task FocusAssist_ExplicitOpen_UsesNormalOpeningWording_AndSettingsOpenerSeam(string transcript)
    {
        var rig = new Rig().Build();
        await rig.RunAsync(transcript);

        Assert.Equal(new[] { "open:ms-settings:quiethours" }, rig.Actions.Calls.ToArray());
        Assert.Contains("Opening Focus assist and Do not disturb settings...", rig.Notifications);
        Assert.Equal(("Opened Focus assist and Do not disturb settings", true, (string?)null), rig.Records[^1]);
        Assert.Contains("OPEN_SETTINGS_PAGE focusassist", rig.Logs);
        Assert.DoesNotContain("SETTINGS_TOGGLE_INTENT", string.Join("\n", rig.Logs));
        Assert.DoesNotContain(rig.Notifications, notification => notification.Contains("doesn't offer a direct", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SettingsShortcut_Failure_IsFriendly_AndDryRunNeverOpensSettings()
    {
        var failing = new Rig().Build();
        failing.Actions.OpenOk = false;
        await failing.RunAsync("turn on focus assist");

        Assert.Equal(new[] { "open:ms-settings:quiethours" }, failing.Actions.Calls.ToArray());
        Assert.Contains("I couldn't open Focus assist and Do not disturb settings.", failing.Notifications);
        Assert.False(failing.Records[^1].Success);
        Assert.Equal("System action failed", failing.Records[^1].Result);
        Assert.Contains("SETTINGS_TOGGLE_INTENT key=focusassist", failing.Logs);
        Assert.Contains(failing.Logs, line => line.StartsWith("SYSTEM_ACTION_FAILED: action=openSettingsPage:focusassist", StringComparison.Ordinal));

        var dry = new Rig { DryRun = true }.Build();
        await dry.RunAsync("turn on night light");
        Assert.Empty(dry.Actions.Calls);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=openSettingsPage:nightlight", dry.Logs);
        Assert.Contains(NightLightHonestMessage, dry.Notifications);
        Assert.Equal(("Opened Night light settings", true, (string?)null), dry.Records[^1]);
        Assert.Contains("SETTINGS_TOGGLE_INTENT key=nightlight", dry.Logs);
        Assert.Contains("OPEN_SETTINGS_PAGE nightlight", dry.Logs);
        Assert.DoesNotContain(dry.Logs, line => line.StartsWith("SYSTEM_ACTION_FAILED", StringComparison.Ordinal));
    }
}
