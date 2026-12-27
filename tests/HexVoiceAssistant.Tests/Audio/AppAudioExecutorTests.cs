using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.53 per-app volume &amp; mute executor tests. Everything runs against in-memory Core Audio and system-action fakes:
/// no real audio device, endpoint or session is ever read or changed. Dry-run is covered separately and must not
/// call either fake either.
/// </summary>
public class AppAudioExecutorTests
{
    private sealed class FakeSystemActions : ISystemActions
    {
        public readonly List<string> Calls = new();
        public int Volume = 40;
        public bool Muted;
        public bool VolumeOk = true;

        public bool TryReadVolume(out VolumeState state)
        {
            Calls.Add("readVolume");
            state = new VolumeState(Volume, Muted);
            return VolumeOk;
        }

        public bool TrySetVolume(int percent)
        {
            Calls.Add("setVolume:" + percent);
            if (!VolumeOk) return false;
            Volume = percent;
            return true;
        }

        public bool TryAdjustVolume(int deltaPercent, out int newPercent)
        {
            Calls.Add("adjust:" + deltaPercent);
            newPercent = Math.Clamp(Volume + deltaPercent, 0, 100);
            if (!VolumeOk) return false;
            Volume = newPercent;
            return true;
        }

        public bool TrySetMute(bool muted)
        {
            Calls.Add("mute:" + (muted ? "True" : "False"));
            if (!VolumeOk) return false;
            Muted = muted;
            return true;
        }

        public bool SendMediaKey(MediaKey key) => false;
        public bool Sleep() => false;
        public bool SignOut() => false;
        public bool Restart() => false;
        public bool ShutDown() => false;
        public bool CancelShutdown() => false;
        public bool Hibernate() => false;
        public bool EmptyRecycleBin() => false;
        public bool OpenTarget(string target) => false;
        public bool TurnOffScreen() => false;
        public bool ScheduleShutdown(int seconds) => false;
        public bool ScheduleRestart(int seconds) => false;
        public string? SaveScreenshot() => null;
        public string? SaveScreenshotAllMonitors() => null;
        public string? SaveScreenshotOfScreen(int screenIndex) => null;
        public bool CopyScreenshotToClipboard() => false;
        public bool CopyScreenshotOfScreenToClipboard(int screenIndex) => false;
        public bool CopyAllMonitorsScreenshotToClipboard() => false;
        public bool LaunchShareXRegion(string path, out string? error) { error = null; return false; }
    }

    private sealed class FakeAppAudio : IAppAudioSessions
    {
        public readonly List<AppAudioSession> Sessions = new();
        public readonly List<string> Calls = new();
        public bool ReadOk = true;
        public bool FailReadAfterFirst;
        public bool ThrowOnRead;
        public bool VolumeOk = true;
        public bool MuteOk = true;
        public bool ClearSessionsAfterSet;
        public HashSet<string> FailingKeys = new(StringComparer.Ordinal);
        public Func<int, int>? VolumeTransform;
        private int _reads;

        public bool TryReadSessions(out IReadOnlyList<AppAudioSession> sessions)
        {
            Calls.Add("read");
            _reads++;
            if (ThrowOnRead) throw new InvalidOperationException("simulated Core Audio failure");
            if (!ReadOk || (FailReadAfterFirst && _reads > 1))
            {
                sessions = Array.Empty<AppAudioSession>();
                return false;
            }
            sessions = Sessions.ToArray();
            return true;
        }

        public bool TrySetVolume(string sessionKey, int percent)
        {
            Calls.Add("setVolume:" + sessionKey + ":" + percent);
            if (!VolumeOk || FailingKeys.Contains(sessionKey)) return false;
            var index = Sessions.FindIndex(session => session.Key == sessionKey);
            if (index < 0) return false;
            var actual = VolumeTransform is null ? percent : VolumeTransform(percent);
            Sessions[index] = Sessions[index] with { Percent = Math.Clamp(actual, 0, 100) };
            if (ClearSessionsAfterSet) Sessions.Clear();
            return true;
        }

        public bool TrySetMute(string sessionKey, bool muted)
        {
            Calls.Add("setMute:" + sessionKey + ":" + (muted ? "True" : "False"));
            if (!MuteOk || FailingKeys.Contains(sessionKey)) return false;
            var index = Sessions.FindIndex(session => session.Key == sessionKey);
            if (index < 0) return false;
            Sessions[index] = Sessions[index] with { Muted = muted };
            if (ClearSessionsAfterSet) Sessions.Clear();
            return true;
        }
    }

    private sealed class Rig
    {
        public readonly FakeSystemActions Actions = new();
        public readonly FakeAppAudio AppAudio = new();
        public readonly List<string> Logs = new();
        public readonly List<string> Notifications = new();
        public readonly List<(string Result, bool Success, string? Detail)> Records = new();
        public bool DryRun;
        public AppCatalog? Catalog;
        public SystemCommandExecutor Executor = null!;

        public Rig Build()
        {
            Executor = new SystemCommandExecutor(
                Actions,
                DryRun,
                Catalog,
                confirm: null,
                Logs.Add,
                Logs.Add,
                Notifications.Add,
                (result, success, detail) => Records.Add((result, success, detail)),
                (_, _) => { },
                appAudioSessions: AppAudio);
            return this;
        }

        public async Task RunAsync(string transcript, CancellationToken token = default)
        {
            Assert.True(SystemCommandParser.TryParse(transcript, out var command), "Expected a system command: " + transcript);
            await Executor.ExecuteAsync(command!, token);
        }

        public async Task RunCommandAsync(SystemCommand command, CancellationToken token = default) =>
            await Executor.ExecuteAsync(command, token);
    }

    private static AppAudioSession Session(string key, string process, string display, int percent = 50, bool muted = false, int pid = 1000) =>
        new(key, pid, process, display, new[] { process, display }, percent, muted);

    private static void AddChromeAndSpotify(FakeAppAudio audio)
    {
        audio.Sessions.Add(Session("chrome-1", "chrome", "Chrome", 50, false, 1000));
        audio.Sessions.Add(Session("chrome-2", "chrome", "Chrome", 50, false, 1000));
        audio.Sessions.Add(Session("spotify-1", "spotify", "Spotify", 50, false, 2000));
    }

    // ----- success paths: apply to every session, re-read, report actual state -----

    [Fact]
    public async Task Mute_AppliesToEverySessionOfTheApp_ReadsBack_AndLogsMetadataOnly()
    {
        var rig = new Rig().Build();
        rig.AppAudio.Sessions.Add(Session("secret-chrome-key-1", "chrome", "Google Chrome", 50, false, 1000));
        rig.AppAudio.Sessions.Add(Session("secret-chrome-key-2", "chrome", "Google Chrome", 50, false, 1001));
        rig.AppAudio.Sessions.Add(Session("secret-spotify-key", "spotify", "Spotify", 60, false, 2000));

        await rig.RunAsync("mute Chrome");

        Assert.Equal(new[]
        {
            "read",
            "setMute:secret-chrome-key-1:True",
            "setMute:secret-chrome-key-2:True",
            "read",
        }, rig.AppAudio.Calls);
        Assert.Empty(rig.Actions.Calls); // never the master output endpoint
        Assert.True(rig.AppAudio.Sessions[0].Muted);
        Assert.True(rig.AppAudio.Sessions[1].Muted);
        Assert.False(rig.AppAudio.Sessions[2].Muted);
        Assert.Equal("Google Chrome is muted (50%).", rig.Notifications[^1]);
        Assert.Equal(("Google Chrome muted (50%)", true, (string?)null), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_MUTE app=Google Chrome sessions=2 percent=50 muted=True", rig.Logs);
        Assert.DoesNotContain("SYSTEM_ACTION_DRY_RUN", string.Join("\n", rig.Logs));
        Assert.DoesNotContain(rig.Logs, line => line.Contains("secret-chrome-key", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Notifications, note => note.Contains("secret-chrome-key", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Records, record => record.Result.Contains("secret-chrome-key", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Unmute_App_SetsEverySessionUnmuted_AndReportsActualState()
    {
        var rig = new Rig().Build();
        rig.AppAudio.Sessions.Add(Session("c1", "chrome", "Chrome", 40, muted: true));
        rig.AppAudio.Sessions.Add(Session("c2", "chrome", "Chrome", 40, muted: true));
        rig.AppAudio.Sessions.Add(Session("s1", "spotify", "Spotify", 30, muted: true));

        await rig.RunAsync("unmute Chrome");

        Assert.Equal(new[] { "read", "setMute:c1:False", "setMute:c2:False", "read" }, rig.AppAudio.Calls);
        Assert.False(rig.AppAudio.Sessions[0].Muted);
        Assert.False(rig.AppAudio.Sessions[1].Muted);
        Assert.True(rig.AppAudio.Sessions[2].Muted);
        Assert.Equal("Chrome volume is 40%.", rig.Notifications[^1]);
        Assert.Equal(("Chrome volume 40%", true, (string?)null), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_UNMUTE app=Chrome sessions=2 percent=40 muted=False", rig.Logs);
    }

    [Fact]
    public async Task SetVolume_AppliesRequestedPercent_AndReportsTheActualReadBack()
    {
        var rig = new Rig().Build();
        rig.AppAudio.Sessions.Add(Session("sp1", "spotify", "Spotify", 50));
        rig.AppAudio.VolumeTransform = requested => requested - 5; // a driver that lands somewhere other than requested

        await rig.RunAsync("set Spotify volume to 30%");

        Assert.Equal(new[] { "read", "setVolume:sp1:30", "read" }, rig.AppAudio.Calls);
        Assert.Equal(25, rig.AppAudio.Sessions[0].Percent);
        Assert.Equal("Spotify volume is 25%.", rig.Notifications[^1]);
        Assert.Equal(("Spotify volume 25%", true, (string?)null), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_SET app=Spotify sessions=1 percent=25 muted=False", rig.Logs);
        Assert.Empty(rig.Actions.Calls);
    }

    [Fact]
    public async Task SetVolume_ClampsTo0To100_ForParsedAndProgrammaticValues()
    {
        var rig = new Rig().Build();
        rig.AppAudio.Sessions.Add(Session("c1", "chrome", "Chrome", 50));

        await rig.RunAsync("set Chrome volume to 150%");
        Assert.Contains("setVolume:c1:100", rig.AppAudio.Calls);
        Assert.Equal(100, rig.AppAudio.Sessions[0].Percent);
        Assert.Equal("Chrome volume is 100%.", rig.Notifications[^1]);

        rig.AppAudio.Calls.Clear();
        await rig.RunCommandAsync(new SystemCommand(SystemCommandKind.AppSetVolume, 999, AppTarget: "chrome"));
        Assert.Equal(new[] { "read", "setVolume:c1:100", "read" }, rig.AppAudio.Calls);

        rig.AppAudio.Calls.Clear();
        await rig.RunCommandAsync(new SystemCommand(SystemCommandKind.AppSetVolume, -5, AppTarget: "chrome"));
        Assert.Contains("setVolume:c1:0", rig.AppAudio.Calls);
        Assert.Equal(0, rig.AppAudio.Sessions[0].Percent);
        Assert.Equal("Chrome volume is 0%.", rig.Notifications[^1]);
        Assert.Equal(("Chrome volume 0%", true, (string?)null), rig.Records[^1]);
    }

    [Fact]
    public async Task VolumeUpDown_AdjustsEachSessionByTen_ClampsPerSession_AndReportsEveryReadBackValue()
    {
        var rig = new Rig().Build();
        rig.AppAudio.Sessions.Add(Session("c1", "chrome", "Chrome", 50));
        rig.AppAudio.Sessions.Add(Session("c2", "chrome", "Chrome", 90));

        await rig.RunAsync("turn Chrome volume up");

        Assert.Equal(new[] { "read", "setVolume:c1:60", "setVolume:c2:100", "read" }, rig.AppAudio.Calls);
        Assert.Equal("Chrome volume: 60%, 100%.", rig.Notifications[^1]);
        Assert.Equal(("Chrome volume 60%, 100%", true, (string?)null), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_UP app=Chrome sessions=2 percent=60,100 muted=False,False", rig.Logs);

        rig.AppAudio.Calls.Clear();
        await rig.RunAsync("turn Chrome volume down");

        Assert.Equal(new[] { "read", "setVolume:c1:50", "setVolume:c2:90", "read" }, rig.AppAudio.Calls);
        Assert.Equal("Chrome volume: 50%, 90%.", rig.Notifications[^1]);
        Assert.Equal(("Chrome volume 50%, 90%", true, (string?)null), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_DOWN app=Chrome sessions=2 percent=50,90 muted=False,False", rig.Logs);

        // A session below 10% clamps to 0 instead of going negative.
        rig.AppAudio.Sessions.Clear();
        rig.AppAudio.Sessions.Add(Session("sp1", "spotify", "Spotify", 5));
        rig.AppAudio.Calls.Clear();
        await rig.RunAsync("turn Spotify volume down");
        Assert.Contains("setVolume:sp1:0", rig.AppAudio.Calls);
        Assert.Equal("Spotify volume is 0%.", rig.Notifications[^1]);
    }

    [Fact]
    public async Task Status_IsReadOnly_AndReportsMixedMuteStatePerSession()
    {
        var rig = new Rig().Build();
        rig.AppAudio.Sessions.Add(Session("c1", "chrome", "Chrome", 50, muted: false));
        rig.AppAudio.Sessions.Add(Session("c2", "chrome", "Chrome", 50, muted: true));

        await rig.RunAsync("what's Chrome's volume?");

        Assert.Equal(new[] { "read" }, rig.AppAudio.Calls);
        Assert.Empty(rig.Actions.Calls);
        Assert.Equal("Chrome volume: 50%, 50% (muted).", rig.Notifications[^1]);
        Assert.Equal(("Chrome volume 50%, 50% (muted)", true, (string?)null), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_STATUS app=Chrome sessions=2 percent=50,50 muted=False,True", rig.Logs);
    }

    [Fact]
    public async Task Status_UniformAndMutedSessions_UseTheSimpleWording()
    {
        var rig = new Rig().Build();
        rig.AppAudio.Sessions.Add(Session("c1", "chrome", "Chrome", 42, muted: false));

        await rig.RunAsync("what's Chrome's volume?");
        Assert.Equal("Chrome volume is 42%.", rig.Notifications[^1]);
        Assert.Equal(("Chrome volume 42%", true, (string?)null), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_STATUS app=Chrome sessions=1 percent=42 muted=False", rig.Logs);

        rig.AppAudio.Sessions[0] = rig.AppAudio.Sessions[0] with { Muted = true };
        await rig.RunAsync("is Chrome muted");
        Assert.Equal("Chrome is muted (42%).", rig.Notifications[^1]);
        Assert.Equal(("Chrome muted (42%)", true, (string?)null), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_STATUS app=Chrome sessions=1 percent=42 muted=True", rig.Logs);
        Assert.Equal(new[] { "read", "read" }, rig.AppAudio.Calls);
    }

    // ----- all audio / everything -----

    [Fact]
    public async Task AllAudio_MuteAppliesToEveryRenderSession_NotTheMasterOutput()
    {
        var rig = new Rig().Build();
        AddChromeAndSpotify(rig.AppAudio);

        await rig.RunAsync("mute everything");

        Assert.Equal(new[] { "read", "setMute:chrome-1:True", "setMute:chrome-2:True", "setMute:spotify-1:True", "read" }, rig.AppAudio.Calls);
        Assert.Empty(rig.Actions.Calls);
        Assert.All(rig.AppAudio.Sessions, session => Assert.True(session.Muted));
        Assert.Equal("All audio is muted (50%).", rig.Notifications[^1]);
        Assert.Equal(("All audio muted (50%)", true, (string?)null), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_MUTE app=All audio sessions=3 percent=50 muted=True", rig.Logs);
        Assert.DoesNotContain(rig.Logs, line => line.StartsWith("VOLUME_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AllAudio_SetAndAdjust_ApplyToEverySession()
    {
        var rig = new Rig().Build();
        AddChromeAndSpotify(rig.AppAudio);

        await rig.RunAsync("set all audio volume to 30%");
        Assert.All(rig.AppAudio.Sessions, session => Assert.Equal(30, session.Percent));
        Assert.Equal("All audio volume is 30%.", rig.Notifications[^1]);
        Assert.Equal(("All audio volume 30%", true, (string?)null), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_SET app=All audio sessions=3 percent=30 muted=False", rig.Logs);

        rig.AppAudio.Calls.Clear();
        await rig.RunAsync("turn all audio volume up");
        Assert.All(rig.AppAudio.Sessions, session => Assert.Equal(40, session.Percent));
        Assert.Equal("All audio volume is 40%.", rig.Notifications[^1]);
        Assert.Contains("APP_VOLUME_UP app=All audio sessions=3 percent=40 muted=False", rig.Logs);
        Assert.Empty(rig.Actions.Calls);
    }

    [Fact]
    public async Task AllAudio_StatusReadsAllSessions_AndReportsMixedValues()
    {
        var rig = new Rig().Build();
        rig.AppAudio.Sessions.Add(Session("c1", "chrome", "Chrome", 50));
        rig.AppAudio.Sessions.Add(Session("c2", "chrome", "Chrome", 50, muted: true));
        rig.AppAudio.Sessions.Add(Session("s1", "spotify", "Spotify", 40));

        await rig.RunAsync("what's all audio volume?");

        Assert.Equal(new[] { "read" }, rig.AppAudio.Calls);
        Assert.Empty(rig.Actions.Calls);
        Assert.Equal("All audio volume: 50%, 50% (muted), 40%.", rig.Notifications[^1]);
        Assert.Equal(("All audio volume 50%, 50% (muted), 40%", true, (string?)null), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_STATUS app=All audio sessions=3 percent=50,50,40 muted=False,True,False", rig.Logs);
    }

    [Fact]
    public async Task AllAudio_WithNoSessions_FallsBackToTheExistingSystemVolumeCommands()
    {
        var rig = new Rig().Build();
        rig.Actions.Volume = 40;

        await rig.RunAsync("mute everything");
        Assert.Equal(new[] { "mute:True" }, rig.Actions.Calls);
        Assert.Contains("APP_VOLUME_ALL_FALLBACK reason=no-sessions", rig.Logs);
        Assert.Equal("Muted", rig.Notifications[^1]);
        Assert.Equal(("Muted", true, (string?)null), rig.Records[^1]);
        Assert.DoesNotContain(rig.Logs, line => line.StartsWith("APP_VOLUME_MUTE", StringComparison.Ordinal));
        Assert.Equal(new[] { "read" }, rig.AppAudio.Calls);

        rig.Actions.Calls.Clear();
        await rig.RunAsync("unmute everything");
        Assert.Equal(new[] { "mute:False" }, rig.Actions.Calls);

        rig.Actions.Calls.Clear();
        await rig.RunAsync("set all audio volume to 30%");
        Assert.Equal(new[] { "setVolume:30" }, rig.Actions.Calls);
        Assert.Equal("Volume 30%", rig.Notifications[^1]);

        rig.Actions.Calls.Clear();
        rig.Actions.Volume = 40;
        await rig.RunAsync("turn everything up");
        Assert.Equal(new[] { "adjust:10" }, rig.Actions.Calls);
        Assert.Contains("Volume 50%", rig.Notifications[^1]);

        rig.Actions.Calls.Clear();
        rig.Actions.Volume = 40;
        await rig.RunAsync("turn everything down");
        Assert.Equal(new[] { "adjust:-10" }, rig.Actions.Calls);
        Assert.Contains("Volume 30%", rig.Notifications[^1]);

        rig.Actions.Calls.Clear();
        rig.Actions.Volume = 40;
        await rig.RunAsync("what's all audio volume?");
        Assert.Equal(new[] { "readVolume" }, rig.Actions.Calls);
        Assert.Equal("Volume is 40%.", rig.Notifications[^1]);
        Assert.Equal(("Volume 40%", true, (string?)null), rig.Records[^1]);
        Assert.Contains("VOLUME_STATUS percent=40 muted=False", rig.Logs);
        Assert.DoesNotContain(rig.AppAudio.Calls, call => !call.Equals("read", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AllAudio_WhenSessionsCannotBeRead_FallsBackToSystemVolume()
    {
        var rig = new Rig().Build();
        rig.AppAudio.ReadOk = false;
        rig.Actions.Volume = 40;

        await rig.RunAsync("mute everything");

        Assert.Equal(new[] { "mute:True" }, rig.Actions.Calls);
        Assert.Contains("APP_VOLUME_ALL_FALLBACK reason=read-failed", rig.Logs);
        Assert.Equal("Muted", rig.Notifications[^1]);
        Assert.DoesNotContain(rig.Logs, line => line.StartsWith("APP_VOLUME_FAILED", StringComparison.Ordinal));
    }

    // ----- no session / ambiguity / failures -----

    [Theory]
    [InlineData("mute Spotify")]
    [InlineData("unmute Spotify")]
    [InlineData("set Spotify volume to 30%")]
    [InlineData("turn Spotify volume up")]
    [InlineData("turn Spotify volume down")]
    [InlineData("what's Spotify's volume?")]
    public async Task EveryAppAudioCommand_WithNoMatchingSession_IsFriendly_AndChangesNothing(string transcript)
    {
        var rig = new Rig().Build();
        rig.AppAudio.Sessions.Add(Session("c1", "chrome", "Chrome", 50));

        await rig.RunAsync(transcript);

        Assert.Equal(new[] { "read" }, rig.AppAudio.Calls);
        Assert.Empty(rig.Actions.Calls);
        var notification = Assert.Single(rig.Notifications);
        Assert.Contains("couldn't find an audio session for spotify", notification, StringComparison.Ordinal);
        Assert.Contains("not be playing audio", notification, StringComparison.Ordinal);
        Assert.Equal(("No audio session for spotify", false, "No active audio session matched."), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_NO_SESSION app=spotify", rig.Logs);
        Assert.DoesNotContain(rig.Logs, line => line.StartsWith("APP_VOLUME_", StringComparison.Ordinal) && !line.StartsWith("APP_VOLUME_NO_SESSION", StringComparison.Ordinal));
        Assert.Equal(50, rig.AppAudio.Sessions[0].Percent);
        Assert.False(rig.AppAudio.Sessions[0].Muted);
    }

    [Fact]
    public async Task AmbiguousTarget_AsksForTheFullName_AndChangesNothing()
    {
        var rig = new Rig().Build();
        rig.AppAudio.Sessions.Add(Session("g1", "gc", "Google Chrome", 50));
        rig.AppAudio.Sessions.Add(Session("b1", "cb", "Chrome Beta", 50));

        await rig.RunAsync("mute Chrome");

        Assert.Equal(new[] { "read" }, rig.AppAudio.Calls);
        Assert.Empty(rig.Actions.Calls);
        Assert.Contains("more than one app", rig.Notifications[^1], StringComparison.Ordinal);
        Assert.Contains("Say the full app name", rig.Notifications[^1], StringComparison.Ordinal);
        Assert.Equal(("Couldn't tell which app to change", false, "Google Chrome, Chrome Beta"), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_AMBIGUOUS app=chrome candidates=Google Chrome, Chrome Beta", rig.Logs);
        Assert.DoesNotContain(rig.Logs, line => line.StartsWith("APP_VOLUME_MUTE", StringComparison.Ordinal));
        Assert.All(rig.AppAudio.Sessions, session => Assert.False(session.Muted));
    }

    [Fact]
    public async Task PerApp_ReadFailure_IsFriendly_LogsFailure_AndChangesNothing()
    {
        var rig = new Rig().Build();
        rig.AppAudio.ReadOk = false;
        rig.AppAudio.Sessions.Add(Session("c1", "chrome", "Chrome", 50));

        await rig.RunAsync("mute Chrome");

        Assert.Equal(new[] { "read" }, rig.AppAudio.Calls);
        Assert.Empty(rig.Actions.Calls);
        Assert.Equal("I couldn't read the app audio sessions.", rig.Notifications[^1]);
        Assert.Equal(("Couldn't read app audio sessions", false, "Core Audio audio sessions are unavailable."), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_FAILED action=appMute app=chrome reason=read", rig.Logs);
        Assert.DoesNotContain(rig.Logs, line => line.StartsWith("APP_VOLUME_MUTE", StringComparison.Ordinal));
        Assert.False(rig.AppAudio.Sessions[0].Muted);
    }

    [Fact]
    public async Task PerApp_ReadException_IsCaught_AndTreatedAsAReadFailure()
    {
        var rig = new Rig().Build();
        rig.AppAudio.ThrowOnRead = true;

        await rig.RunAsync("what's Chrome's volume?");

        Assert.Equal(new[] { "read" }, rig.AppAudio.Calls);
        Assert.Equal("I couldn't read the app audio sessions.", rig.Notifications[^1]);
        Assert.Equal(("Couldn't read app audio sessions", false, "Core Audio audio sessions are unavailable."), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_READ_FAILED type=InvalidOperationException", rig.Logs);
        Assert.Contains("APP_VOLUME_FAILED action=appVolumeStatus app=chrome reason=read", rig.Logs);
    }

    [Fact]
    public async Task MuteFailure_WhenNoSessionResponds_IsFriendly_AndDoesNotReadBack()
    {
        var rig = new Rig().Build();
        rig.AppAudio.Sessions.Add(Session("c1", "chrome", "Chrome", 50));
        rig.AppAudio.Sessions.Add(Session("c2", "chrome", "Chrome", 50));
        rig.AppAudio.FailingKeys.Add("c1");
        rig.AppAudio.FailingKeys.Add("c2");

        await rig.RunAsync("mute Chrome");

        Assert.Equal(new[] { "read", "setMute:c1:True", "setMute:c2:True" }, rig.AppAudio.Calls);
        Assert.Equal("I couldn't mute Chrome. The audio session may have closed.", rig.Notifications[^1]);
        Assert.Equal(("Couldn't mute Chrome", false, "The audio session could not be changed."), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_FAILED action=appMute app=Chrome reason=set-failed", rig.Logs);
        Assert.DoesNotContain(rig.Logs, line => line.StartsWith("APP_VOLUME_MUTE", StringComparison.Ordinal));
        Assert.All(rig.AppAudio.Sessions, session => Assert.False(session.Muted));
    }

    [Fact]
    public async Task VolumeChangeFailure_UsesFriendlyVolumeWording()
    {
        var rig = new Rig().Build();
        rig.AppAudio.Sessions.Add(Session("c1", "chrome", "Chrome", 50));
        rig.AppAudio.FailingKeys.Add("c1");

        await rig.RunAsync("set Chrome volume to 30%");
        Assert.Equal("I couldn't change Chrome volume. The audio session may have closed.", rig.Notifications[^1]);
        Assert.Equal(("Couldn't change Chrome volume", false, "The audio session could not be changed."), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_FAILED action=appVolumeSet app=Chrome reason=set-failed", rig.Logs);
        Assert.Equal(50, rig.AppAudio.Sessions[0].Percent);

        rig.AppAudio.Calls.Clear();
        await rig.RunAsync("turn Chrome volume up");
        Assert.Equal("I couldn't change Chrome volume. The audio session may have closed.", rig.Notifications[^1]);
        Assert.Contains("APP_VOLUME_FAILED action=appVolumeUp app=Chrome reason=set-failed", rig.Logs);
        Assert.Equal(50, rig.AppAudio.Sessions[0].Percent);
    }

    [Fact]
    public async Task PartialFailure_ChangesWhatItCan_ReportsActualReadBack_AndFlagsPartial()
    {
        var rig = new Rig().Build();
        rig.AppAudio.Sessions.Add(Session("c1", "chrome", "Chrome", 50));
        rig.AppAudio.Sessions.Add(Session("c2", "chrome", "Chrome", 50));
        rig.AppAudio.FailingKeys.Add("c2");

        await rig.RunAsync("set Chrome volume to 30%");

        Assert.Equal(new[] { "read", "setVolume:c1:30", "setVolume:c2:30", "read" }, rig.AppAudio.Calls);
        Assert.Equal(30, rig.AppAudio.Sessions[0].Percent);
        Assert.Equal(50, rig.AppAudio.Sessions[1].Percent);
        Assert.Equal("Chrome volume is 30%. Some audio sessions didn't respond.", rig.Notifications[^1]);
        Assert.Equal(("Chrome volume 30%", false, "1 of 2 audio sessions could not be changed."), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_SET app=Chrome sessions=1 percent=30 muted=False failed=1", rig.Logs);
    }

    [Fact]
    public async Task ReadBackFailure_AfterASuccessfulChange_ReportsCouldNotConfirm()
    {
        var rig = new Rig().Build();
        rig.AppAudio.Sessions.Add(Session("c1", "chrome", "Chrome", 50));
        rig.AppAudio.FailReadAfterFirst = true;

        await rig.RunAsync("mute Chrome");

        Assert.Equal(new[] { "read", "setMute:c1:True", "read" }, rig.AppAudio.Calls);
        Assert.True(rig.AppAudio.Sessions[0].Muted);
        Assert.Equal("I changed Chrome, but couldn't read the new state back.", rig.Notifications[^1]);
        Assert.Equal(("Couldn't confirm Chrome volume", false, "Read-back failed after the change."), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_READBACK_FAILED app=Chrome", rig.Logs);
        Assert.DoesNotContain(rig.Logs, line => line.StartsWith("APP_VOLUME_MUTE", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ReadBackWithoutTheChangedSession_ReportsCouldNotConfirm()
    {
        var rig = new Rig().Build();
        rig.AppAudio.Sessions.Add(Session("c1", "chrome", "Chrome", 50));
        rig.AppAudio.ClearSessionsAfterSet = true;

        await rig.RunAsync("mute Chrome");

        Assert.Equal("I changed Chrome, but couldn't read the new state back.", rig.Notifications[^1]);
        Assert.Equal(("Couldn't confirm Chrome volume", false, "Read-back failed after the change."), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_READBACK_FAILED app=Chrome", rig.Logs);
        Assert.DoesNotContain(rig.Logs, line => line.StartsWith("APP_VOLUME_MUTE", StringComparison.Ordinal));
    }

    // ----- dry run: simulated sessions only; never Core Audio or the master endpoint -----

    [Fact]
    public async Task DryRun_UsesSimulatedSessionsOnly_NeverCoreAudioOrSystemActions()
    {
        var rig = new Rig { DryRun = true }.Build();

        await rig.RunAsync("mute Chrome");
        Assert.Equal("Chrome is muted (50%).", rig.Notifications[^1]);
        Assert.Equal(("Chrome muted (50%)", true, (string?)null), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_MUTE app=Chrome sessions=2 percent=50 muted=True", rig.Logs);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=appMute", rig.Logs);

        await rig.RunAsync("what's Chrome's volume?");
        Assert.Equal("Chrome is muted (50%).", rig.Notifications[^1]);
        Assert.Contains("APP_VOLUME_STATUS app=Chrome sessions=2 percent=50 muted=True", rig.Logs);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=appVolumeStatus", rig.Logs);

        await rig.RunAsync("unmute Chrome");
        Assert.Equal("Chrome volume is 50%.", rig.Notifications[^1]);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=appUnmute", rig.Logs);

        await rig.RunAsync("set Spotify volume to 30%");
        Assert.Equal("Spotify volume is 30%.", rig.Notifications[^1]);
        Assert.Equal(("Spotify volume 30%", true, (string?)null), rig.Records[^1]);
        Assert.Contains("APP_VOLUME_SET app=Spotify sessions=1 percent=30 muted=False", rig.Logs);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=appVolumeSet:30", rig.Logs);

        await rig.RunAsync("turn Spotify volume up");
        Assert.Equal("Spotify volume is 40%.", rig.Notifications[^1]);
        Assert.Contains("APP_VOLUME_UP app=Spotify sessions=1 percent=40 muted=False", rig.Logs);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=appVolumeUp", rig.Logs);

        await rig.RunAsync("what's all audio volume?");
        Assert.Equal("All audio volume: 50%, 50%, 40%.", rig.Notifications[^1]);
        Assert.Contains("APP_VOLUME_STATUS app=All audio sessions=3 percent=50,50,40 muted=False,False,False", rig.Logs);

        await rig.RunAsync("mute Firefox");
        Assert.Contains("couldn't find an audio session for firefox", rig.Notifications[^1], StringComparison.Ordinal);
        Assert.Contains("APP_VOLUME_NO_SESSION app=firefox", rig.Logs);

        // The fakes are never touched in dry run: no real Core Audio session, no master-volume call.
        Assert.Empty(rig.AppAudio.Calls);
        Assert.Empty(rig.Actions.Calls);
        Assert.DoesNotContain(rig.Logs, line => line == "SYSTEM_ACTION_DRY_RUN: action=mute");
        Assert.DoesNotContain(rig.Logs, line => line == "SYSTEM_ACTION_DRY_RUN: action=volumeUp");
        Assert.DoesNotContain(rig.Logs, line => line.StartsWith("VOLUME_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DryRun_AllAudio_MutesAndSetsSimulatedSessions_ThroughTheAppPath()
    {
        var rig = new Rig { DryRun = true }.Build();

        await rig.RunAsync("mute everything");
        Assert.Equal("All audio is muted (50%).", rig.Notifications[^1]);
        Assert.Contains("APP_VOLUME_MUTE app=All audio sessions=3 percent=50 muted=True", rig.Logs);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=appMute", rig.Logs);

        // Setting volume keeps the muted state; the summary reports the actual read-back state.
        await rig.RunAsync("set everything to 30%");
        Assert.Equal("All audio is muted (30%).", rig.Notifications[^1]);
        Assert.Contains("APP_VOLUME_SET app=All audio sessions=3 percent=30 muted=True", rig.Logs);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=appVolumeSet:30", rig.Logs);

        await rig.RunAsync("unmute all audio");
        Assert.Equal("All audio volume is 30%.", rig.Notifications[^1]);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=appUnmute", rig.Logs);

        Assert.Empty(rig.Actions.Calls);
        Assert.Empty(rig.AppAudio.Calls);
        Assert.DoesNotContain(rig.Logs, line => line.StartsWith("VOLUME_", StringComparison.Ordinal));
    }

    // ----- integration + regression -----

    [Fact]
    public async Task ExistingGlobalVolumeAndMute_StillUseTheMasterOutput_AndNeverTheAppSessions()
    {
        var rig = new Rig().Build();
        rig.AppAudio.Sessions.Add(Session("c1", "chrome", "Chrome", 50));
        rig.Actions.Volume = 40;

        await rig.RunAsync("volume up");
        Assert.Equal(new[] { "adjust:10" }, rig.Actions.Calls);
        Assert.Contains("Volume 50%", rig.Notifications[^1]);
        Assert.Empty(rig.AppAudio.Calls);

        rig.Actions.Calls.Clear();
        await rig.RunAsync("mute");
        Assert.Equal(new[] { "mute:True" }, rig.Actions.Calls);
        Assert.Contains("Muted", rig.Notifications[^1]);
        Assert.Empty(rig.AppAudio.Calls);

        rig.Actions.Calls.Clear();
        await rig.RunAsync("set volume to 30");
        Assert.Equal(new[] { "setVolume:30" }, rig.Actions.Calls);
        Assert.Empty(rig.AppAudio.Calls);

        rig.Actions.Calls.Clear();
        await rig.RunAsync("what's my volume");
        Assert.Equal(new[] { "readVolume" }, rig.Actions.Calls);
        Assert.Equal("Volume is muted (30%).", rig.Notifications[^1]);
        Assert.Equal(("Volume muted (30%)", true, (string?)null), rig.Records[^1]);
        Assert.Empty(rig.AppAudio.Calls);

        rig.Actions.Calls.Clear();
        await rig.RunAsync("unmute");
        Assert.Equal(new[] { "mute:False" }, rig.Actions.Calls);
        Assert.Empty(rig.AppAudio.Calls);
        Assert.Equal(50, rig.AppAudio.Sessions[0].Percent);
        Assert.False(rig.AppAudio.Sessions[0].Muted);
    }

    [Fact]
    public async Task ConfiguredCatalogAlias_ResolvesTheAudioSession_ThroughTheExecutor()
    {
        var config = new AppConfig();
        config.Applications["Spotify"] = "spotify.exe";
        config.Aliases["Spotify"] = new List<string> { "music player" };
        config.Processes["Spotify"] = new List<string> { "spotify" };
        var rig = new Rig { Catalog = new AppCatalog(config) }.Build();
        rig.AppAudio.Sessions.Add(Session("sp1", "spotify", "Spotify", 50));

        await rig.RunAsync("mute music player");

        Assert.True(rig.AppAudio.Sessions[0].Muted);
        Assert.Equal("Spotify is muted (50%).", rig.Notifications[^1]);
        Assert.Equal(("Spotify muted (50%)", true, (string?)null), rig.Records[^1]);
        Assert.Empty(rig.Actions.Calls);
    }
}
