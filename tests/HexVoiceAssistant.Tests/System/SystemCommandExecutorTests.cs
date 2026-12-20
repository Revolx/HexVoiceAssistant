using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SystemCommandExecutorTests
{
    private sealed class FakeActions : ISystemActions
    {
        public readonly List<string> Calls = new();
        public int Volume = 40;
        public bool Muted;
        public bool VolumeOk = true;
        public bool MediaOk = true;
        public bool PowerOk = true;
        public bool ScreenshotOk = true;
        public string? ScreenshotPath = @"C:\Pictures\HexVoiceAssistant\Screenshot test.png";

        public bool TryReadVolume(out VolumeState state) { state = new VolumeState(Volume, Muted); return VolumeOk; }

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
            Calls.Add("mute:" + (muted ? "true" : "false"));
            if (!VolumeOk) return false;
            Muted = muted;
            return true;
        }

        public bool SendMediaKey(MediaKey key) { Calls.Add("media:" + key); return MediaOk; }
        public bool Sleep() { Calls.Add("sleep"); return PowerOk; }
        public bool SignOut() { Calls.Add("signOut"); return PowerOk; }
        public bool Restart() { Calls.Add("restart"); return PowerOk; }
        public bool ShutDown() { Calls.Add("shutdown"); return PowerOk; }
        public bool CancelShutdown() { Calls.Add("cancelShutdown"); return PowerOk; }
        public string? SaveScreenshot() { Calls.Add("screenshot"); return ScreenshotOk ? ScreenshotPath : null; }
    }

    private sealed class Rig
    {
        public readonly FakeActions Actions = new();
        public readonly List<string> Logs = new();
        public readonly List<string> Notifications = new();
        public readonly List<(string Result, bool Success, string? Detail)> Records = new();
        public readonly List<SystemConfirmation> Confirmations = new();
        public readonly List<AssistantState> States = new();
        public readonly List<RunningAppWindow> Windows = new();
        public readonly List<string> Focused = new();
        public readonly List<string> OpenedMapped = new();
        public readonly List<string> OpenedFallback = new();
        public AppCatalog? Catalog;
        public Func<SystemConfirmation, CancellationToken, Task<bool>>? ConfirmHandler = (_, _) => Task.FromResult(true);
        public bool DryRun;
        public bool FocusResult = true;
        public bool MappedOpenResult = true;
        public bool FallbackOpenResult = true;
        public bool AddWindowOnOpen = true;
        public TimeSpan MediaTimeout = TimeSpan.Zero;
        public SystemCommandExecutor Executor = null!;

        public Rig Build()
        {
            Executor = new SystemCommandExecutor(
                Actions,
                DryRun,
                Catalog,
                ConfirmHandler is null ? null : async (confirmation, token) =>
                {
                    Confirmations.Add(confirmation);
                    return await ConfirmHandler(confirmation, token);
                },
                Logs.Add,
                Logs.Add,
                Notifications.Add,
                (result, success, detail) => Records.Add((result, success, detail)),
                (state, _) => States.Add(state),
                () => Windows,
                match => { if (!FocusResult) return false; Focused.Add(match.App?.DisplayName ?? string.Empty); return true; },
                entry =>
                {
                    OpenedMapped.Add(entry.Name);
                    if (!MappedOpenResult) return false;
                    if (AddWindowOnOpen) Windows.Add(Window("Spotify", "Spotify", "Spotify", hwnd: 77, pid: 4321));
                    return true;
                },
                target =>
                {
                    OpenedFallback.Add(target);
                    if (!FallbackOpenResult) return (false, string.Empty, "not found");
                    if (AddWindowOnOpen) Windows.Add(Window("Spotify", "Spotify", "Spotify", hwnd: 78, pid: 4322));
                    return (true, "Spotify", (string?)null);
                },
                MediaTimeout,
                TimeSpan.FromMilliseconds(5));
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

    private static RunningAppWindow Window(string display, string process, string title, long hwnd, int pid) =>
        new(display, process, title, null, hwnd, pid, display, display, "FakeWindow", true, 900, 600);

    private static AppCatalog CatalogWith(params string[] names) =>
        new(new AppConfig
        {
            Applications = names.ToDictionary(name => name, _ => "spotify.exe"),
            Aliases = new(),
            Processes = new(),
        });

    [Fact]
    public async Task GenericMedia_SendsExactKeys_AndRecordsExpectedResults()
    {
        var rig = new Rig().Build();
        await rig.RunAsync("play music");
        Assert.Equal(new[] { "media:PlayPause" }, rig.Actions.Calls);
        Assert.Contains("MEDIA_PLAYPAUSE", rig.Logs);
        Assert.Contains("Play/pause", rig.Notifications);
        Assert.Equal(("Play/pause", true, (string?)null), rig.Records[^1]);

        rig.Actions.Calls.Clear();
        await rig.RunAsync("skip song");
        Assert.Equal(new[] { "media:Next" }, rig.Actions.Calls);
        Assert.Contains("Next track", rig.Notifications);
        Assert.Equal(("Next track", true, (string?)null), rig.Records[^1]);

        rig.Actions.Calls.Clear();
        await rig.RunAsync("previous track");
        Assert.Equal(new[] { "media:Previous" }, rig.Actions.Calls);
        Assert.Contains("Previous track", rig.Notifications);

        rig.Actions.Calls.Clear();
        await rig.RunAsync("stop music");
        Assert.Equal(new[] { "media:Stop" }, rig.Actions.Calls);
        Assert.Contains("Stopped media", rig.Notifications);
        Assert.Empty(rig.Confirmations);
    }

    [Fact]
    public async Task Volume_CallsAdjustExactAndSet_WithNotifications()
    {
        var rig = new Rig().Build();
        rig.Actions.Volume = 40;
        await rig.RunAsync("volume up");
        Assert.Equal(new[] { "adjust:10" }, rig.Actions.Calls);
        Assert.Contains("Volume 50%", rig.Notifications);
        Assert.Equal(("Volume 50%", true, (string?)null), rig.Records[^1]);

        rig.Actions.Calls.Clear();
        await rig.RunAsync("turn it down");
        Assert.Equal(new[] { "adjust:-10" }, rig.Actions.Calls);
        Assert.Contains("Volume 40%", rig.Notifications);

        rig.Actions.Calls.Clear();
        await rig.RunAsync("set volume to 30 percent");
        Assert.Equal(new[] { "setVolume:30" }, rig.Actions.Calls);
        Assert.Contains("Volume 30%", rig.Notifications);
        Assert.Equal(30, rig.Actions.Volume);

        rig.Actions.Calls.Clear();
        await rig.RunAsync("mute");
        Assert.Equal(new[] { "mute:true" }, rig.Actions.Calls);
        Assert.Contains("Muted", rig.Notifications);

        rig.Actions.Calls.Clear();
        await rig.RunAsync("unmute");
        Assert.Equal(new[] { "mute:false" }, rig.Actions.Calls);
        Assert.Contains("Unmuted", rig.Notifications);
        Assert.Empty(rig.Confirmations);
    }

    [Fact]
    public async Task VolumeSet_IsClamped_EvenForProgrammaticValues()
    {
        var rig = new Rig().Build();
        await rig.RunAsync("set volume to 150 percent");
        Assert.Equal(new[] { "setVolume:100" }, rig.Actions.Calls);
        Assert.Contains("Volume 100%", rig.Notifications);

        rig.Actions.Calls.Clear();
        await rig.RunCommandAsync(new SystemCommand(SystemCommandKind.SetVolume, 999));
        Assert.Equal(new[] { "setVolume:100" }, rig.Actions.Calls);

        rig.Actions.Calls.Clear();
        await rig.RunCommandAsync(new SystemCommand(SystemCommandKind.SetVolume, -5));
        Assert.Equal(new[] { "setVolume:0" }, rig.Actions.Calls);

        // Adjust clamps at the endpoints too.
        rig.Actions.Calls.Clear();
        rig.Actions.Volume = 95;
        await rig.RunAsync("volume up");
        Assert.Equal(new[] { "adjust:10" }, rig.Actions.Calls);
        Assert.Contains("Volume 100%", rig.Notifications);
    }

    [Fact]
    public async Task Volume_Failure_IsHandledGracefully()
    {
        var rig = new Rig().Build();
        rig.Actions.VolumeOk = false;
        await rig.RunAsync("volume up");
        Assert.Contains(rig.Logs, line => line.StartsWith("SYSTEM_ACTION_FAILED: action=volumeUp;", StringComparison.Ordinal));
        Assert.Contains(rig.Notifications, message => message.Contains("couldn't change the volume", StringComparison.Ordinal));
        Assert.False(rig.Records[^1].Success);
        Assert.Contains("SYSTEM_ACTION_FAILED", string.Join("\n", rig.Logs));
        Assert.DoesNotContain("Volume 50%", rig.Notifications);
    }

    [Fact]
    public async Task DryRun_LogsEveryAction_AndSkipsAllRealCalls()
    {
        var rig = new Rig { DryRun = true, ConfirmHandler = (_, _) => Task.FromResult(true) }.Build();

        await rig.RunAsync("volume up");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=volumeUp", rig.Logs);
        Assert.Contains("Volume 60%", rig.Notifications); // simulated from 50%
        await rig.RunAsync("volume down");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=volumeDown", rig.Logs);
        await rig.RunAsync("set volume to 30 percent");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=volumeSet:30", rig.Logs);
        Assert.Contains("Volume 30%", rig.Notifications);
        await rig.RunAsync("mute");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=mute", rig.Logs);
        await rig.RunAsync("unmute");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=unmute", rig.Logs);

        await rig.RunAsync("play music");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=mediaPlayPause", rig.Logs);
        await rig.RunAsync("skip song");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=mediaNext", rig.Logs);
        await rig.RunAsync("previous song");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=mediaPrevious", rig.Logs);
        await rig.RunAsync("stop music");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=mediaStop", rig.Logs);

        await rig.RunAsync("shut down computer");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=shutdown", rig.Logs);
        await rig.RunAsync("restart");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=restart", rig.Logs);
        await rig.RunAsync("sleep");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=sleep", rig.Logs);
        await rig.RunAsync("sign out");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=signOut", rig.Logs);
        await rig.RunAsync("cancel shutdown");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=cancelShutdown", rig.Logs);
        await rig.RunAsync("take a screenshot");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=screenshot", rig.Logs);

        Assert.Empty(rig.Actions.Calls); // no media/volume/power/screenshot action executed
        Assert.Equal(4, rig.Confirmations.Count); // shutdown, restart, sleep, sign out still confirmed
    }

    [Fact]
    public async Task PowerConfirmations_HaveExactTitlesLabelsDangerAndCountdownWording()
    {
        var rig = new Rig().Build();
        await rig.RunAsync("shut down computer");
        var shut = rig.Confirmations[^1];
        Assert.Equal("Shut down this PC?", shut.Title);
        Assert.Equal("Shut down", shut.ConfirmLabel);
        Assert.True(shut.Danger);
        Assert.Contains("Unsaved work may be lost", shut.Message);
        Assert.Contains("5 seconds", shut.Message);
        Assert.Contains("cancel shutdown", shut.Message);
        Assert.Equal(new[] { "shutdown" }, rig.Actions.Calls);
        Assert.Contains("SYSTEM_SHUTDOWN", rig.Logs);
        Assert.Contains("Shutting down in 5 seconds. Say cancel shutdown to stop it.", rig.Notifications);
        Assert.Equal(("Shutting down in 5 seconds", true, (string?)null), rig.Records[^1]);
        Assert.Contains(AssistantState.Processing, rig.States);

        rig.Actions.Calls.Clear();
        await rig.RunAsync("restart");
        var restart = rig.Confirmations[^1];
        Assert.Equal("Restart this PC?", restart.Title);
        Assert.Equal("Restart", restart.ConfirmLabel);
        Assert.True(restart.Danger);
        Assert.Contains("5 seconds", restart.Message);
        Assert.Contains("cancel shutdown", restart.Message);
        Assert.Equal(new[] { "restart" }, rig.Actions.Calls);
        Assert.Contains("SYSTEM_RESTART", rig.Logs);
        Assert.Contains("Restarting in 5 seconds...", rig.Notifications);
        Assert.Equal(("Restarting in 5 seconds", true, (string?)null), rig.Records[^1]);

        rig.Actions.Calls.Clear();
        await rig.RunAsync("sleep pc");
        var sleep = rig.Confirmations[^1];
        Assert.Equal("Sleep this PC?", sleep.Title);
        Assert.Equal("Sleep", sleep.ConfirmLabel);
        Assert.False(sleep.Danger);
        Assert.Contains("Unsaved work may be lost", sleep.Message);
        Assert.Equal(new[] { "sleep" }, rig.Actions.Calls);
        Assert.Contains("SYSTEM_SLEEP", rig.Logs);
        Assert.Contains("Sleeping...", rig.Notifications);
        Assert.Equal(("Sleeping", true, (string?)null), rig.Records[^1]);

        rig.Actions.Calls.Clear();
        await rig.RunAsync("sign out");
        var signOut = rig.Confirmations[^1];
        Assert.Equal("Sign out of this PC?", signOut.Title);
        Assert.Equal("Sign out", signOut.ConfirmLabel);
        Assert.True(signOut.Danger);
        Assert.Equal(new[] { "signOut" }, rig.Actions.Calls);
        Assert.Contains("SYSTEM_SIGNOUT", rig.Logs);
        Assert.Contains("Signing out...", rig.Notifications);
        Assert.Equal(("Signing out", true, (string?)null), rig.Records[^1]);
    }

    [Fact]
    public async Task Power_CancelConfirmation_DoesNotAct_AndLogsSystemActionCancelled()
    {
        var rig = new Rig { ConfirmHandler = (_, _) => Task.FromResult(false) }.Build();
        await rig.RunAsync("shut down computer");
        Assert.Empty(rig.Actions.Calls);
        Assert.Contains(rig.Logs, line => line.StartsWith("SYSTEM_ACTION_CANCELLED: action=shutdown; reason=user-cancelled", StringComparison.Ordinal));
        Assert.Contains("Cancelled.", rig.Notifications);
        Assert.Equal(("Cancelled", true, (string?)null), rig.Records[^1]);
        Assert.DoesNotContain("SYSTEM_SHUTDOWN", rig.Logs);
        Assert.DoesNotContain("SYSTEM_ACTION_DRY_RUN", rig.Logs);
    }

    [Fact]
    public async Task Power_NullConfirmation_IsSafe_AndNeverActs()
    {
        var rig = new Rig { ConfirmHandler = null }.Build();
        await rig.RunAsync("restart");
        Assert.Empty(rig.Actions.Calls);
        Assert.Contains(rig.Logs, line => line.StartsWith("SYSTEM_ACTION_CANCELLED: action=restart; reason=no-confirmation", StringComparison.Ordinal));
        Assert.Contains("I need confirmation before doing that.", rig.Notifications);
        Assert.False(rig.Records[^1].Success);
        Assert.DoesNotContain("SYSTEM_RESTART", rig.Logs);
    }

    [Fact]
    public async Task Power_ConfirmationException_TreatedAsCancelled()
    {
        var rig = new Rig { ConfirmHandler = (_, _) => throw new InvalidOperationException("dialog unavailable") }.Build();
        await rig.RunAsync("shut down");
        Assert.Empty(rig.Actions.Calls);
        Assert.Contains(rig.Logs, line => line.Contains("CONFIRM_FAILED", StringComparison.Ordinal));
        Assert.Contains(rig.Logs, line => line.Contains("SYSTEM_ACTION_CANCELLED: action=shutdown", StringComparison.Ordinal));
        Assert.DoesNotContain("SYSTEM_SHUTDOWN", rig.Logs);
    }

    [Fact]
    public async Task Power_StopAssistantDuringConfirmation_CancelsWithoutExecuting()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var rig = new Rig
        {
            ConfirmHandler = async (_, token) =>
            {
                entered.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
                return true;
            },
        }.Build();
        using var cts = new CancellationTokenSource();
        var run = rig.RunAsync("shut down computer", cts.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        Assert.Empty(rig.Actions.Calls);
        Assert.Contains(rig.Logs, line => line.StartsWith("SYSTEM_ACTION_CANCELLED: action=shutdown; reason=assistant-stop", StringComparison.Ordinal));
        Assert.DoesNotContain("SYSTEM_SHUTDOWN", rig.Logs);
        Assert.DoesNotContain("SYSTEM_ACTION_DRY_RUN", rig.Logs);
    }

    [Fact]
    public async Task CancelShutdown_NeedsNoConfirmation_CallsAction_AndLogs()
    {
        var rig = new Rig().Build();
        await rig.RunAsync("cancel shutdown");
        Assert.Empty(rig.Confirmations);
        Assert.Equal(new[] { "cancelShutdown" }, rig.Actions.Calls);
        Assert.Contains("SYSTEM_SHUTDOWN_CANCELLED", rig.Logs);
        Assert.Contains("Shutdown cancelled.", rig.Notifications);
        Assert.Equal(("Shutdown cancelled", true, (string?)null), rig.Records[^1]);
    }

    [Fact]
    public async Task Power_ActionFailure_LogsFailedWithoutSuccessLog()
    {
        var rig = new Rig().Build();
        rig.Actions.PowerOk = false;
        await rig.RunAsync("shut down computer");
        Assert.Equal(new[] { "shutdown" }, rig.Actions.Calls);
        Assert.Contains(rig.Logs, line => line.StartsWith("SYSTEM_ACTION_FAILED: action=shutdown;", StringComparison.Ordinal));
        Assert.DoesNotContain("SYSTEM_SHUTDOWN", rig.Logs);
        Assert.False(rig.Records[^1].Success);
    }

    [Fact]
    public async Task PlayMediaApp_RunningMatch_FocusesThenSendsPlayPause()
    {
        var rig = new Rig { Catalog = CatalogWith("Spotify") }.Build();
        rig.Windows.Add(Window("Spotify", "Spotify", "Spotify", hwnd: 10, pid: 1234));
        await rig.RunAsync("play spotify");

        Assert.Equal(new[] { "Spotify" }, rig.Focused);
        Assert.Empty(rig.OpenedMapped);
        Assert.Empty(rig.OpenedFallback);
        Assert.Equal(new[] { "media:PlayPause" }, rig.Actions.Calls);
        Assert.Contains("PLAY_MEDIA Spotify", rig.Logs);
        Assert.Contains("MEDIA_PLAYPAUSE", rig.Logs);
        Assert.Contains("Playing Spotify", rig.Notifications);
        Assert.Equal(("Play Spotify (media)", true, (string?)null), rig.Records[^1]);
    }

    [Fact]
    public async Task PlayMediaApp_NotRunning_LaunchesThenSendsPlayPause()
    {
        // Configured catalog app, not running: launches the mapped app and waits for its window.
        var mapped = new Rig { Catalog = CatalogWith("Spotify") }.Build();
        await mapped.RunAsync("play spotify");
        Assert.Equal(new[] { "Spotify" }, mapped.OpenedMapped);
        Assert.Empty(mapped.Focused);
        Assert.Equal(new[] { "media:PlayPause" }, mapped.Actions.Calls);
        Assert.Equal(("Play Spotify (media)", true, (string?)null), mapped.Records[^1]);

        // Unmapped app: Start Menu / Store fallback launches it.
        var fallback = new Rig().Build();
        await fallback.RunAsync("play spotify");
        Assert.Equal(new[] { "spotify" }, fallback.OpenedFallback);
        Assert.Equal(new[] { "media:PlayPause" }, fallback.Actions.Calls);
        Assert.Contains("Playing Spotify", fallback.Notifications);
    }

    [Fact]
    public async Task PlayMediaApp_UnresolvableOrNotReady_DoesNotSendMediaKey()
    {
        var missing = new Rig { FallbackOpenResult = false, MediaTimeout = TimeSpan.Zero }.Build();
        await missing.RunAsync("play spotify");
        Assert.Empty(missing.Actions.Calls);
        Assert.Contains(missing.Logs, line => line.StartsWith("MEDIA_APP_NOT_FOUND", StringComparison.Ordinal));
        Assert.Contains(missing.Notifications, message => message.Contains("couldn't find spotify", StringComparison.Ordinal));
        Assert.False(missing.Records[^1].Success);
        Assert.DoesNotContain("MEDIA_PLAYPAUSE", missing.Logs);

        // Launch reports success but no window ever appears within the ready timeout.
        var neverReady = new Rig
        {
            Catalog = CatalogWith("Spotify"),
            AddWindowOnOpen = false,
            MediaTimeout = TimeSpan.Zero,
        }.Build();
        await neverReady.RunAsync("play spotify");
        Assert.Empty(neverReady.Actions.Calls);
        Assert.Contains(neverReady.Logs, line => line.StartsWith("MEDIA_APP_NOT_READY", StringComparison.Ordinal));
        Assert.Contains(neverReady.Notifications, message => message.Contains("wasn't ready", StringComparison.Ordinal));
        Assert.False(neverReady.Records[^1].Success);
    }

    [Fact]
    public async Task PlayMediaApp_AmbiguousOrFocusFailed_DoesNotSendMediaKey()
    {
        var ambiguous = new Rig().Build();
        ambiguous.Windows.Add(Window("Brave Beta", "BraveBeta", "Brave Beta", hwnd: 21, pid: 5001));
        ambiguous.Windows.Add(Window("Brave Nightly", "BraveNightly", "Brave Nightly", hwnd: 22, pid: 5002));
        await ambiguous.RunAsync("play brave");
        Assert.Empty(ambiguous.Actions.Calls);
        Assert.Empty(ambiguous.Focused);
        Assert.Contains(ambiguous.Logs, line => line.StartsWith("MEDIA_APP_AMBIGUOUS", StringComparison.Ordinal));
        Assert.False(ambiguous.Records[^1].Success);

        var failed = new Rig { FocusResult = false }.Build();
        failed.Windows.Add(Window("Spotify", "Spotify", "Spotify", hwnd: 23, pid: 5003));
        await failed.RunAsync("play spotify");
        Assert.Empty(failed.Actions.Calls);
        Assert.Contains(failed.Logs, line => line.StartsWith("MEDIA_APP_FOCUS_FAILED", StringComparison.Ordinal));
        Assert.Contains(failed.Notifications, message => message.Contains("couldn't switch to it", StringComparison.Ordinal));
        Assert.False(failed.Records[^1].Success);
    }

    [Fact]
    public async Task PlayMediaApp_PauseVariant_StillFocusesAndSendsPlayPause()
    {
        var rig = new Rig().Build();
        rig.Windows.Add(Window("Spotify", "Spotify", "Spotify", hwnd: 31, pid: 6001));
        await rig.RunAsync("pause spotify");
        Assert.Equal(new[] { "media:PlayPause" }, rig.Actions.Calls);
        Assert.Contains("PAUSE_MEDIA Spotify", rig.Logs);
        Assert.Contains("Pausing Spotify", rig.Notifications);
        Assert.Equal(("Pause Spotify (media)", true, (string?)null), rig.Records[^1]);
    }

    [Fact]
    public async Task Screenshot_SavesWithoutConfirmation_AndReportsPath()
    {
        var rig = new Rig().Build();
        await rig.RunAsync("take a screenshot");
        Assert.Empty(rig.Confirmations);
        Assert.Equal(new[] { "screenshot" }, rig.Actions.Calls);
        Assert.Contains(rig.Logs, line => line.StartsWith("SCREENSHOT_SAVED ", StringComparison.Ordinal));
        Assert.Contains(rig.Notifications, message => message.Contains("Screenshot saved to ", StringComparison.Ordinal));
        Assert.True(rig.Records[^1].Success);

        var failed = new Rig().Build();
        failed.Actions.ScreenshotOk = false;
        await failed.RunAsync("screenshot");
        Assert.Contains(failed.Logs, line => line.StartsWith("SYSTEM_ACTION_FAILED: action=screenshot;", StringComparison.Ordinal));
        Assert.False(failed.Records[^1].Success);
    }
}
