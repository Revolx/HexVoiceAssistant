using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

[Collection("KeepAwake")]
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
        public bool OpenOk = true;
        public bool ScreenshotOk = true;
        public bool ClipboardOk = true;
        public bool ShareXOk = true;
        public string? ShareXError;
        public bool ScheduleOk = true;
        public string? ScreenshotPath = @"C:\Pictures\HexVoiceAssistant\Screenshot test.png";
        public string? AllMonitorsPath = @"C:\Pictures\HexVoiceAssistant\Screenshot test (all monitors).png";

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
        public bool Hibernate() { Calls.Add("hibernate"); return PowerOk; }
        public bool EmptyRecycleBin() { Calls.Add("emptyRecycleBin"); return PowerOk; }
        public bool OpenTarget(string target) { Calls.Add("open:" + target); return OpenOk; }
        public string? SaveScreenshot() { Calls.Add("screenshot"); return ScreenshotOk ? ScreenshotPath : null; }
        public string? SaveScreenshotAllMonitors() { Calls.Add("screenshotAll"); return ScreenshotOk ? AllMonitorsPath : null; }
        public string? SaveScreenshotOfScreen(int screenIndex) { Calls.Add("screenshotScreen:" + screenIndex); return ScreenshotOk ? ScreenshotPath : null; }
        public bool CopyScreenshotToClipboard() { Calls.Add("screenshotClipboard"); return ClipboardOk; }
        public bool CopyScreenshotOfScreenToClipboard(int screenIndex) { Calls.Add("clipboardScreen:" + screenIndex); return ClipboardOk; }
        public bool CopyAllMonitorsScreenshotToClipboard() { Calls.Add("clipboardAll"); return ClipboardOk; }
        public bool LaunchShareXRegion(string path, out string? error) { Calls.Add("launchShareX:" + path); error = ShareXOk ? null : (ShareXError ?? "simulated ShareX launch failure"); return ShareXOk; }
        public bool TurnOffScreen() { Calls.Add("turnOffScreen"); return PowerOk; }
        public bool ScheduleShutdown(int seconds) { Calls.Add("scheduleShutdown:" + seconds); return ScheduleOk; }
        public bool ScheduleRestart(int seconds) { Calls.Add("scheduleRestart:" + seconds); return ScheduleOk; }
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
        public SystemWindowManager? WindowManager;
        public Func<SystemInfoSnapshot>? InfoSnapshot;
        public MonitorBrightnessService? BrightnessService;
        public Func<ScreenshotPromptRequest, ScreenshotPromptChoice>? ScreenshotPrompt;
        public Func<IReadOnlyList<ScreenshotPromptScreen>>? ScreenshotScreens;
        public Func<string?>? FindShareX;
        public Func<ScreenshotPreferences>? ScreenshotPreferences;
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
                TimeSpan.FromMilliseconds(5),
                WindowManager,
                InfoSnapshot,
                BrightnessService,
                ScreenshotPrompt,
                ScreenshotScreens,
                FindShareX,
                ScreenshotPreferences ?? (() => HexVoiceAssistant.ScreenshotPreferences.Default));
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
        static IReadOnlyList<ScreenshotPromptScreen> Screens() => new[] { new ScreenshotPromptScreen(0, "Screen 1 (Primary) - 1920 x 1080", true, 1920, 1080) };
        var rig = new Rig
        {
            ScreenshotScreens = Screens,
            ScreenshotPrompt = _ => ScreenshotPromptChoice.ForScreen(0),
            FindShareX = () => null,
        }.Build();
        await rig.RunAsync("take a screenshot");
        Assert.Empty(rig.Confirmations);
        Assert.Equal(new[] { "screenshotScreen:0" }, rig.Actions.Calls); // 0.32: immediate capture goes through the prompt choice
        Assert.Contains(rig.Logs, line => line.StartsWith("SCREENSHOT_SAVED screen=1 ", StringComparison.Ordinal));
        Assert.Contains(rig.Notifications, message => message.Contains("Screenshot saved to ", StringComparison.Ordinal));
        Assert.True(rig.Records[^1].Success);

        var failed = new Rig
        {
            ScreenshotScreens = Screens,
            ScreenshotPrompt = _ => ScreenshotPromptChoice.ForScreen(0),
            FindShareX = () => null,
        }.Build();
        failed.Actions.ScreenshotOk = false;
        await failed.RunAsync("screenshot");
        Assert.Contains(failed.Logs, line => line.StartsWith("SYSTEM_ACTION_FAILED: action=screenshot;", StringComparison.Ordinal));
        Assert.False(failed.Records[^1].Success);
    }

    // ----- 0.29: settings pages, folders, recycle bin, hibernate, info, window dry-run -----

    [Fact]
    public async Task SettingsPage_DryRun_LogsPageAndSkipsOpenTarget()
    {
        var rig = new Rig { DryRun = true }.Build();
        await rig.RunAsync("open Bluetooth settings");
        Assert.Empty(rig.Actions.Calls);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=openSettingsPage:bluetooth", rig.Logs);
        Assert.Contains("OPEN_SETTINGS_PAGE bluetooth", rig.Logs);
        Assert.Contains("Opening Bluetooth settings...", rig.Notifications);
        Assert.Equal(("Opened Bluetooth settings", true, (string?)null), rig.Records[^1]);
        Assert.Empty(rig.Confirmations);
    }

    [Fact]
    public async Task SettingsPage_Real_CallsOpenTarget_AndFailureIsHandled()
    {
        var rig = new Rig().Build();
        await rig.RunAsync("open display settings");
        Assert.Equal(new[] { "open:ms-settings:display" }, rig.Actions.Calls);
        Assert.Contains("OPEN_SETTINGS_PAGE display", rig.Logs);
        Assert.Contains("Opening Display settings...", rig.Notifications);
        Assert.Equal(("Opened Display settings", true, (string?)null), rig.Records[^1]);

        var failed = new Rig().Build();
        failed.Actions.OpenOk = false;
        await failed.RunAsync("open Wi-Fi settings");
        Assert.Empty(failed.Notifications.Where(m => m.StartsWith("Opening", StringComparison.Ordinal)));
        Assert.Contains(failed.Logs, line => line.StartsWith("SYSTEM_ACTION_FAILED: action=openSettingsPage:wifi;", StringComparison.Ordinal));
        Assert.False(failed.Records[^1].Success);
    }

    [Fact]
    public async Task SystemFolders_DryRunLogsKey_RealCallsFixedTargets()
    {
        var dry = new Rig { DryRun = true }.Build();
        await dry.RunAsync("open documents");
        Assert.Empty(dry.Actions.Calls);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=openSystemFolder:documents", dry.Logs);
        Assert.Contains("OPEN_SYSTEM_FOLDER documents", dry.Logs);
        Assert.Contains("Opening Documents...", dry.Notifications);
        Assert.Equal(("Opened Documents", true, (string?)null), dry.Records[^1]);

        var real = new Rig().Build();
        await real.RunAsync("open recycle bin");
        Assert.Equal(new[] { "open:shell:RecycleBinFolder" }, real.Actions.Calls);
        Assert.Contains("OPEN_SYSTEM_FOLDER recyclebin", real.Logs);
        Assert.Equal(("Opened Recycle Bin", true, (string?)null), real.Records[^1]);

        real.Actions.Calls.Clear();
        await real.RunAsync("open device manager");
        Assert.Equal(new[] { "open:" + SystemCommandLocations.ResolveFolderTarget("devicemanager") }, real.Actions.Calls);
        Assert.Contains("OPEN_SYSTEM_FOLDER devicemanager", real.Logs);

        var failed = new Rig().Build();
        failed.Actions.OpenOk = false;
        await failed.RunAsync("open event viewer");
        Assert.Contains(failed.Logs, line => line.StartsWith("SYSTEM_ACTION_FAILED: action=openSystemFolder:eventviewer;", StringComparison.Ordinal));
        Assert.False(failed.Records[^1].Success);
    }

    [Fact]
    public async Task EmptyRecycleBin_Confirms_CallsAction_AndCancelNeverActs()
    {
        var rig = new Rig().Build();
        await rig.RunAsync("empty the recycle bin");
        var confirm = rig.Confirmations[^1];
        Assert.Equal("Empty Recycle Bin?", confirm.Title);
        Assert.Equal("Empty Recycle Bin", confirm.ConfirmLabel);
        Assert.True(confirm.Danger);
        Assert.Contains("permanently deletes", confirm.Message);
        Assert.Equal(new[] { "emptyRecycleBin" }, rig.Actions.Calls);
        Assert.Contains("EMPTY_RECYCLE_BIN", rig.Logs);
        Assert.Contains("Recycle Bin emptied.", rig.Notifications);
        Assert.Equal(("Recycle Bin emptied", true, (string?)null), rig.Records[^1]);

        var cancelled = new Rig { ConfirmHandler = (_, _) => Task.FromResult(false) }.Build();
        await cancelled.RunAsync("clear recycle bin");
        Assert.Empty(cancelled.Actions.Calls);
        Assert.Contains(cancelled.Logs, line => line.StartsWith("SYSTEM_ACTION_CANCELLED: action=emptyRecycleBin; reason=user-cancelled", StringComparison.Ordinal));
        Assert.DoesNotContain("EMPTY_RECYCLE_BIN", cancelled.Logs);
        Assert.Contains("Cancelled.", cancelled.Notifications);

        var noConfirm = new Rig { ConfirmHandler = null }.Build();
        await noConfirm.RunAsync("empty recycle bin");
        Assert.Empty(noConfirm.Actions.Calls);
        Assert.Contains(noConfirm.Logs, line => line.StartsWith("SYSTEM_ACTION_CANCELLED: action=emptyRecycleBin; reason=no-confirmation", StringComparison.Ordinal));
        Assert.False(noConfirm.Records[^1].Success);

        var dry = new Rig { DryRun = true }.Build();
        await dry.RunAsync("empty recycle bin");
        Assert.Empty(dry.Actions.Calls);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=emptyRecycleBin", dry.Logs);
        Assert.Contains("EMPTY_RECYCLE_BIN", dry.Logs);
        Assert.Equal(("Recycle Bin emptied", true, (string?)null), dry.Records[^1]);

        var failed = new Rig().Build();
        failed.Actions.PowerOk = false;
        await failed.RunAsync("empty recycle bin");
        Assert.Contains(failed.Logs, line => line.StartsWith("SYSTEM_ACTION_FAILED: action=emptyRecycleBin;", StringComparison.Ordinal));
        Assert.DoesNotContain("EMPTY_RECYCLE_BIN", failed.Logs);
        Assert.False(failed.Records[^1].Success);
    }

    [Fact]
    public async Task Hibernate_ConfirmSpecDryRunAndCancel()
    {
        var rig = new Rig().Build();
        await rig.RunAsync("hibernate this computer");
        var confirm = rig.Confirmations[^1];
        Assert.Equal("Hibernate this PC?", confirm.Title);
        Assert.Equal("Hibernate", confirm.ConfirmLabel);
        Assert.False(confirm.Danger); // consistent with Sleep
        Assert.Contains("Unsaved work may be lost", confirm.Message);
        Assert.Equal(new[] { "hibernate" }, rig.Actions.Calls);
        Assert.Contains("SYSTEM_HIBERNATE", rig.Logs);
        Assert.Contains("Hibernating...", rig.Notifications);
        Assert.Equal(("Hibernating", true, (string?)null), rig.Records[^1]);

        var cancelled = new Rig { ConfirmHandler = (_, _) => Task.FromResult(false) }.Build();
        await cancelled.RunAsync("hibernate");
        Assert.Empty(cancelled.Actions.Calls);
        Assert.Contains(cancelled.Logs, line => line.StartsWith("SYSTEM_ACTION_CANCELLED: action=hibernate; reason=user-cancelled", StringComparison.Ordinal));
        Assert.DoesNotContain("SYSTEM_HIBERNATE", cancelled.Logs);

        var dry = new Rig { DryRun = true }.Build();
        await dry.RunAsync("hibernate");
        Assert.Empty(dry.Actions.Calls);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=hibernate", dry.Logs);
        Assert.Contains("SYSTEM_HIBERNATE", dry.Logs);
        Assert.Equal(1, dry.Confirmations.Count);

        var failed = new Rig().Build();
        failed.Actions.PowerOk = false;
        await failed.RunAsync("hibernate");
        Assert.Contains(failed.Logs, line => line.StartsWith("SYSTEM_ACTION_FAILED: action=hibernate;", StringComparison.Ordinal));
        Assert.DoesNotContain("SYSTEM_HIBERNATE", failed.Logs);
    }

    private static SystemInfoSnapshot InfoSnapshot() => new(
        new DateTime(2026, 12, 21, 13, 45, 0),
        TimeSpan.FromMinutes(5 * 60 + 12),
        32L * 1024 * 1024 * 1024,
        5L * 1024 * 1024 * 1024,
        "C:",
        (long)(500.0 * 1024 * 1024 * 1024),
        (long)(60.0 * 1024 * 1024 * 1024),
        new[] { "192.168.1.50" },
        true, 82, true, false);

    [Fact]
    public async Task SystemInfo_NotifiesAndRecordsMessages_AndLogsKindOnly()
    {
        var rig = new Rig { DryRun = true, InfoSnapshot = InfoSnapshot }.Build();
        await rig.RunAsync("what time is it");
        Assert.Contains("SYSTEM_INFO kind=time", rig.Logs);
        Assert.Contains("It's 1:45 PM.", rig.Notifications);
        Assert.Equal(("It's 1:45 PM.", true, (string?)null), rig.Records[^1]);
        Assert.DoesNotContain(rig.Logs, line => line.Contains("1:45", StringComparison.Ordinal)); // values only in notify/history

        await rig.RunAsync("what's the date");
        Assert.Contains("Today is Monday, 21 December 2026.", rig.Notifications);
        Assert.Contains("SYSTEM_INFO kind=date", rig.Logs);

        await rig.RunAsync("how much memory is free");
        Assert.Contains("Memory: 5.0 GB free of 32.0 GB (84% in use).", rig.Notifications);
        Assert.Contains("SYSTEM_INFO kind=memory", rig.Logs);

        await rig.RunAsync("how much disk space is left");
        Assert.Contains("C: has 60.0 GB free of 500.0 GB.", rig.Notifications);
        Assert.Contains("SYSTEM_INFO kind=disk", rig.Logs);

        await rig.RunAsync("how long has my PC been running");
        Assert.Contains("This PC has been running for 5 hours, 12 minutes.", rig.Notifications);
        Assert.Contains("SYSTEM_INFO kind=uptime", rig.Logs);

        await rig.RunAsync("battery level");
        Assert.Contains("Battery is 82% (plugged in).", rig.Notifications);
        Assert.Contains("SYSTEM_INFO kind=battery", rig.Logs);

        await rig.RunAsync("system status");
        Assert.Contains("This PC is up 5h 12m. Memory: 5.0 GB free of 32.0 GB (84% in use). C: has 60.0 GB free of 500.0 GB. Battery is 82% (plugged in).", rig.Notifications);
        Assert.Contains("SYSTEM_INFO kind=status", rig.Logs);

        await rig.RunAsync("what's my IP address");
        Assert.Contains("Your IP address is 192.168.1.50.", rig.Notifications);
        Assert.Equal(("Your IP address is 192.168.1.50.", true, (string?)null), rig.Records[^1]);
        Assert.Contains("SYSTEM_INFO kind=ip", rig.Logs);
        Assert.DoesNotContain(rig.Logs, line => line.Contains("192.168", StringComparison.Ordinal)); // IP never logged
    }

    [Fact]
    public async Task Window_DryRun_LogsAndDoesNotCallRealWindowManager()
    {
        var rig = new Rig { DryRun = true }.Build();
        rig.Windows.Add(Window("Spotify", "Spotify", "Spotify", hwnd: 10, pid: 1001));
        await rig.RunAsync("maximize spotify");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=windowMaximize", rig.Logs);
        Assert.Contains("WINDOW_MAXIMIZE Spotify (running)", rig.Logs);
        Assert.Contains("Maximized Spotify.", rig.Notifications);
        Assert.Equal(("Maximized Spotify (running)", true, (string?)null), rig.Records[^1]);

        await rig.RunAsync("snap this window left");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=windowSnapLeft", rig.Logs);
        Assert.Contains("WINDOW_SNAP_LEFT the active window (active)", rig.Logs);
        Assert.Contains("Snapped the active window left.", rig.Notifications);

        await rig.RunAsync("move spotify to monitor 2");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=windowMoveMonitor:2", rig.Logs);
        Assert.Contains("Moved Spotify to monitor 2.", rig.Notifications);
    }

    [Fact]
    public async Task Window_NamedNotRunningAndAmbiguous_DoNotAct()
    {
        var notRunning = new Rig().Build();
        await notRunning.RunAsync("maximize spotify");
        Assert.Contains("WINDOW_NOT_RUNNING spotify", notRunning.Logs);
        Assert.Contains("spotify doesn't appear to be running.", notRunning.Notifications);
        Assert.False(notRunning.Records[^1].Success);

        var ambiguous = new Rig().Build();
        ambiguous.Windows.Add(Window("Brave Beta", "BraveBeta", "Brave Beta", hwnd: 20, pid: 2001));
        ambiguous.Windows.Add(Window("Brave Nightly", "BraveNightly", "Brave Nightly", hwnd: 21, pid: 2002));
        await ambiguous.RunAsync("snap brave left");
        Assert.Contains(ambiguous.Logs, line => line.StartsWith("WINDOW_AMBIGUOUS brave:", StringComparison.Ordinal));
        Assert.Contains(ambiguous.Notifications, message => message.Contains("more than one running app", StringComparison.Ordinal));
        Assert.False(ambiguous.Records[^1].Success);
    }

    [Fact]
    public async Task Window_Named_RealManagerOps_RecordHistoryAndLogs()
    {
        var platform = new SystemWindowManagementTests.FakePlatform();
        platform.Add(10, new WindowBounds(100, 100, 800, 600));
        var rig = new Rig { WindowManager = new SystemWindowManager(platform) }.Build();
        rig.Windows.Add(Window("Fake Window", "fake", "Fake Window", hwnd: 10, pid: 1234));

        await rig.RunAsync("maximize fake window");
        Assert.True(platform.Windows[10].Zoomed);
        Assert.Contains("WINDOW_MAXIMIZE Fake Window (running)", rig.Logs);
        Assert.Contains("Maximized Fake Window.", rig.Notifications);
        Assert.Equal(("Maximized Fake Window (running)", true, (string?)null), rig.Records[^1]);

        await rig.RunAsync("restore fake window");
        Assert.False(platform.Windows[10].Zoomed);
        Assert.Contains("WINDOW_RESTORE Fake Window (running)", rig.Logs);
        Assert.Equal(("Restored Fake Window (running)", true, (string?)null), rig.Records[^1]);

        await rig.RunAsync("snap fake window left");
        Assert.Equal(new WindowBounds(0, 0, 960, 1040), platform.Windows[10].Bounds);
        Assert.Contains("WINDOW_SNAP_LEFT Fake Window (running)", rig.Logs);
        Assert.Contains("Snapped Fake Window left.", rig.Notifications);
        Assert.Equal(("Snapped Fake Window left", true, (string?)null), rig.Records[^1]);

        await rig.RunAsync("snap fake window right");
        Assert.Equal(new WindowBounds(960, 0, 960, 1040), platform.Windows[10].Bounds);
        Assert.Contains("WINDOW_SNAP_RIGHT Fake Window (running)", rig.Logs);
        Assert.Equal(("Snapped Fake Window right", true, (string?)null), rig.Records[^1]);

        await rig.RunAsync("move fake window to monitor 2");
        // After the right snap the normal size is 960x1040; height clamps to the second monitor's 960 and it centres.
        Assert.Equal(new WindowBounds(2080, 0, 960, 960), platform.Windows[10].Bounds);
        Assert.Contains("WINDOW_MOVE_MONITOR Fake Window monitor=2 (running)", rig.Logs);
        Assert.Contains("Moved Fake Window to monitor 2.", rig.Notifications);
        Assert.Equal(("Moved Fake Window to monitor 2", true, (string?)null), rig.Records[^1]);

        // Invalid monitor number -> handled failure, no move.
        var before = platform.Windows[10].Bounds;
        await rig.RunAsync("move fake window to monitor 9");
        Assert.Equal(before, platform.Windows[10].Bounds);
        Assert.Contains(rig.Logs, line => line.StartsWith("WINDOW_MOVE_MONITOR_FAILED Fake Window:", StringComparison.Ordinal));
        Assert.Contains(rig.Notifications, message => message.Contains("no monitor 9", StringComparison.Ordinal));
        Assert.False(rig.Records[^1].Success);
    }

    [Fact]
    public async Task Window_MaximizeFailure_IsReportedNotClaimed()
    {
        var platform = new SystemWindowManagementTests.FakePlatform { MaximizeWorks = false };
        platform.Add(11, new WindowBounds(100, 100, 800, 600));
        var rig = new Rig { WindowManager = new SystemWindowManager(platform) }.Build();
        rig.Windows.Add(Window("Fake Window", "fake", "Fake Window", hwnd: 11, pid: 1234));
        await rig.RunAsync("maximize fake window");
        Assert.Contains(rig.Logs, line => line.StartsWith("WINDOW_MAXIMIZE_FAILED Fake Window:", StringComparison.Ordinal));
        Assert.Contains(rig.Notifications, message => message.Contains("couldn't change its window", StringComparison.Ordinal));
        Assert.False(rig.Records[^1].Success);
    }

    // ----- 0.30: screenshot suite -----

    [Fact]
    public async Task AllMonitorsScreenshot_DryRunAndReal_UsesAllCaptureAndLogsMonitorsAll()
    {
        var dry = new Rig { DryRun = true }.Build();
        await dry.RunAsync("take a screenshot of all monitors");
        Assert.Empty(dry.Actions.Calls);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=screenshotAllMonitors", dry.Logs);
        Assert.Contains("SCREENSHOT_ALL_MONITORS_DRY_RUN", dry.Logs);
        Assert.Contains("All-monitors screenshot captured (dry run).", dry.Notifications);
        Assert.Equal(("All-monitors screenshot taken", true, (string?)null), dry.Records[^1]);

        var rig = new Rig().Build();
        await rig.RunAsync("screenshot all screens");
        Assert.Equal(new[] { "screenshotAll" }, rig.Actions.Calls);
        Assert.Contains("SCREENSHOT_SAVED monitors=all " + rig.Actions.AllMonitorsPath, rig.Logs);
        Assert.Contains("Screenshot saved to " + rig.Actions.AllMonitorsPath, rig.Notifications);
        Assert.Equal(("Screenshot saved (all monitors)", true, rig.Actions.AllMonitorsPath), rig.Records[^1]);
        Assert.Empty(rig.Confirmations);

        var failed = new Rig().Build();
        failed.Actions.ScreenshotOk = false;
        await failed.RunAsync("capture all monitors");
        Assert.Contains(failed.Logs, line => line.StartsWith("SYSTEM_ACTION_FAILED: action=screenshotAllMonitors;", StringComparison.Ordinal));
        Assert.Contains(failed.Notifications, message => message.Contains("all-monitors screenshot", StringComparison.Ordinal));
        Assert.False(failed.Records[^1].Success);
    }

    [Fact]
    public async Task ClipboardScreenshot_DryRunRealFailure_NoFileAndGracefulBusyMessage()
    {
        var dry = new Rig { DryRun = true }.Build();
        await dry.RunAsync("copy screenshot to clipboard");
        Assert.Empty(dry.Actions.Calls);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=screenshotClipboard", dry.Logs);
        Assert.Contains("SCREENSHOT_CLIPBOARD_DRY_RUN", dry.Logs);
        Assert.Contains("Screenshot copied to clipboard (dry run).", dry.Notifications);
        Assert.Equal(("Screenshot copied to clipboard", true, (string?)null), dry.Records[^1]);

        var rig = new Rig().Build();
        await rig.RunAsync("screenshot to clipboard");
        Assert.Equal(new[] { "screenshotClipboard" }, rig.Actions.Calls);
        Assert.Contains("SCREENSHOT_CLIPBOARD", rig.Logs);
        Assert.Contains("Screenshot copied to clipboard.", rig.Notifications);
        Assert.Equal(("Screenshot copied to clipboard", true, (string?)null), rig.Records[^1]);

        var busy = new Rig().Build();
        busy.Actions.ClipboardOk = false;
        await busy.RunAsync("capture the screen to clipboard");
        Assert.Contains(busy.Logs, line => line.StartsWith("SYSTEM_ACTION_FAILED: action=screenshotClipboard;", StringComparison.Ordinal));
        Assert.Contains(busy.Notifications, message => message.Contains("clipboard may be busy", StringComparison.Ordinal));
        Assert.DoesNotContain("SCREENSHOT_CLIPBOARD", busy.Logs);
        Assert.False(busy.Records[^1].Success);
    }

    [Fact]
    public async Task ScheduledScreenshot_DryRun_ReschedulesCancelsAndReportsNone()
    {
        ScreenshotScheduler.ResetForTests();
        try
        {
            var rig = new Rig { DryRun = true }.Build();
            await rig.RunAsync("take a screenshot in 5 seconds");
            Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=screenshotIn:5", rig.Logs);
            Assert.Contains("SCREENSHOT_SCHEDULED seconds=5", rig.Logs);
            Assert.Contains("Screenshot in 5 seconds...", rig.Notifications);
            Assert.Equal(("Screenshot in 5 seconds", true, (string?)null), rig.Records[^1]);
            Assert.True(ScreenshotScheduler.HasPending);
            Assert.Empty(rig.Actions.Calls);
            Assert.Empty(rig.Confirmations);

            await rig.RunAsync("screenshot in 10 seconds");
            Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=screenshotIn:10", rig.Logs);
            Assert.Contains("SCREENSHOT_SCHEDULED seconds=10 replaced=true", rig.Logs);
            Assert.Contains("Screenshot rescheduled for 10 seconds.", rig.Notifications);
            Assert.Equal(("Screenshot rescheduled for 10 seconds", true, (string?)null), rig.Records[^1]);

            await rig.RunAsync("take a screenshot in 1 minute");
            Assert.Contains("Screenshot rescheduled for 1 minute.", rig.Notifications);
            Assert.Equal(("Screenshot rescheduled for 1 minute", true, (string?)null), rig.Records[^1]);

            await rig.RunAsync("cancel the screenshot timer");
            Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=screenshotCancel", rig.Logs);
            Assert.Contains("SCREENSHOT_SCHEDULED_CANCELLED", rig.Logs);
            Assert.Contains("Screenshot cancelled.", rig.Notifications);
            Assert.Equal(("Screenshot cancelled", true, (string?)null), rig.Records[^1]);
            Assert.False(ScreenshotScheduler.HasPending);

            await rig.RunAsync("cancel screenshot");
            Assert.Contains("No screenshot is scheduled.", rig.Notifications);
            Assert.Contains("SCREENSHOT_SCHEDULE_NONE", rig.Logs);
            Assert.False(rig.Records[^1].Success);

            // Out-of-range delays are rejected with a clear message, no pending timer.
            await rig.RunAsync("screenshot in 0 seconds");
            Assert.Contains(rig.Logs, line => line.StartsWith("SYSTEM_ACTION_FAILED: action=screenshotSchedule;", StringComparison.Ordinal));
            Assert.Contains(rig.Notifications, message => message.Contains("between 1 second and 10 minutes", StringComparison.Ordinal));
            Assert.False(ScreenshotScheduler.HasPending);
            await rig.RunAsync("screenshot in 11 minutes");
            Assert.Contains(rig.Notifications, message => message.Contains("between 1 second and 10 minutes", StringComparison.Ordinal));
            Assert.False(ScreenshotScheduler.HasPending);
        }
        finally
        {
            ScreenshotScheduler.ResetForTests();
        }
    }

    [Fact]
    public async Task ScheduledScreenshot_RealFiresOnce_CapturesAndLogsSaved()
    {
        ScreenshotScheduler.ResetForTests();
        try
        {
            var rig = new Rig().Build();
            await rig.RunAsync("take a screenshot in 1 second");
            Assert.Contains("Screenshot in 1 second...", rig.Notifications);
            Assert.Equal(("Screenshot in 1 second", true, (string?)null), rig.Records[^1]);
            Assert.True(ScreenshotScheduler.HasPending);
            Assert.Empty(rig.Actions.Calls); // capture happens at fire time, not when scheduled

            var deadline = DateTime.UtcNow.AddSeconds(6);
            while (!rig.Actions.Calls.Contains("screenshot") && DateTime.UtcNow < deadline) await Task.Delay(25);
            Assert.Contains("screenshot", rig.Actions.Calls);
            deadline = DateTime.UtcNow.AddSeconds(2);
            while (!rig.Logs.Any(l => l.StartsWith("SCREENSHOT_SAVED ", StringComparison.Ordinal)) && DateTime.UtcNow < deadline) await Task.Delay(25);
            await Task.Delay(250);
            Assert.True(rig.Logs.Contains("SCREENSHOT_TIMER_FIRED seconds=1"), "logs: " + string.Join(" | ", rig.Logs));
            Assert.Contains("SCREENSHOT_SAVED " + rig.Actions.ScreenshotPath, rig.Logs);
            Assert.Contains("Screenshot saved to " + rig.Actions.ScreenshotPath, rig.Notifications);
            Assert.Equal(("Screenshot saved", true, rig.Actions.ScreenshotPath), rig.Records[^1]);
            Assert.False(ScreenshotScheduler.HasPending);
            Assert.Equal(1, rig.Actions.Calls.Count(c => c == "screenshot")); // no double fire
            await Task.Delay(1300);
            Assert.Equal(1, rig.Actions.Calls.Count(c => c == "screenshot"));
            Assert.Single(rig.Logs.Where(l => l.StartsWith("SCREENSHOT_SAVED ", StringComparison.Ordinal)));
        }
        finally
        {
            ScreenshotScheduler.ResetForTests();
        }
    }

    [Fact]
    public async Task ScheduledScreenshot_CancelPreventsAnyCapture()
    {
        ScreenshotScheduler.ResetForTests();
        try
        {
            var rig = new Rig().Build();
            await rig.RunAsync("take a screenshot in 1 second");
            await rig.RunAsync("stop the screenshot timer");
            Assert.Contains("Screenshot cancelled.", rig.Notifications);
            await Task.Delay(1400);
            Assert.DoesNotContain("screenshot", rig.Actions.Calls);
            Assert.DoesNotContain(rig.Logs, l => l.StartsWith("SCREENSHOT_SAVED ", StringComparison.Ordinal));
            Assert.False(ScreenshotScheduler.HasPending);
        }
        finally
        {
            ScreenshotScheduler.ResetForTests();
        }
    }

    [Fact]
    public async Task ScreenshotScheduler_FiresOnce_Replaces_Cancels_DryRunNeverFires()
    {
        ScreenshotScheduler.ResetForTests();
        try
        {
            var fires = 0;
            var logs = new List<string>();
            var notes = new List<string>();
            var first = ScreenshotScheduler.Schedule(TimeSpan.FromMilliseconds(80), false, notes.Add, logs.Add, logs.Add,
                () => { Interlocked.Increment(ref fires); return @"C:\fake\shot.png"; }, (_, _, _) => { });
            Assert.False(first.Replaced);
            await Task.Delay(400);
            Assert.Equal(1, fires);
            Assert.Contains(logs, l => l == "SCREENSHOT_TIMER_FIRED seconds=0");
            Assert.Contains(logs, l => l == @"SCREENSHOT_SAVED C:\fake\shot.png");
            Assert.Contains(notes, n => n == @"Screenshot saved to C:\fake\shot.png");
            Assert.False(ScreenshotScheduler.HasPending);
            await Task.Delay(160);
            Assert.Equal(1, fires); // one-shot, no double fire

            var cancelledFires = 0;
            ScreenshotScheduler.Schedule(TimeSpan.FromMilliseconds(140), false, _ => { }, _ => { }, _ => { },
                () => { Interlocked.Increment(ref cancelledFires); return "x"; });
            Assert.True(ScreenshotScheduler.Cancel(_ => { }, out _));
            Assert.False(ScreenshotScheduler.Cancel(_ => { }, out _));
            await Task.Delay(300);
            Assert.Equal(0, cancelledFires);

            var firstFires = 0;
            var secondFires = 0;
            ScreenshotScheduler.Schedule(TimeSpan.FromMilliseconds(260), false, _ => { }, _ => { }, _ => { },
                () => { Interlocked.Increment(ref firstFires); return "a"; });
            var replaced = ScreenshotScheduler.Schedule(TimeSpan.FromMilliseconds(70), false, _ => { }, _ => { }, _ => { },
                () => { Interlocked.Increment(ref secondFires); return "b"; });
            Assert.True(replaced.Replaced);
            await Task.Delay(430);
            Assert.Equal(0, firstFires);
            Assert.Equal(1, secondFires);

            var dryFires = 0;
            ScreenshotScheduler.Schedule(TimeSpan.FromMilliseconds(60), true, _ => { }, _ => { }, _ => { },
                () => { Interlocked.Increment(ref dryFires); return "dry"; });
            await Task.Delay(220);
            Assert.Equal(0, dryFires);
            Assert.True(ScreenshotScheduler.HasPending);
            Assert.True(ScreenshotScheduler.Cancel(_ => { }, out _));
            Assert.False(ScreenshotScheduler.HasPending);

            var failedNotice = "";
            ScreenshotScheduler.Schedule(TimeSpan.FromMilliseconds(40), false, n => failedNotice = n, _ => { }, _ => { }, () => null);
            await Task.Delay(300);
            Assert.Equal("I couldn't take the scheduled screenshot.", failedNotice);
        }
        finally
        {
            ScreenshotScheduler.ResetForTests();
        }
    }

    // ----- 0.30: screen off -----

    [Fact]
    public async Task ScreenOff_DryRunRealAndFailure_NoConfirmation()
    {
        var dry = new Rig { DryRun = true }.Build();
        await dry.RunAsync("turn off the screen");
        Assert.Empty(dry.Actions.Calls);
        Assert.Empty(dry.Confirmations);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=screenOff", dry.Logs);
        Assert.Contains("SCREEN_OFF", dry.Logs);
        Assert.Contains("Turning off the screen...", dry.Notifications);
        Assert.Equal(("Screen off", true, (string?)null), dry.Records[^1]);

        var rig = new Rig().Build();
        await rig.RunAsync("turn off monitors");
        Assert.Equal(new[] { "turnOffScreen" }, rig.Actions.Calls);
        Assert.Contains("SCREEN_OFF", rig.Logs);
        Assert.Equal(("Screen off", true, (string?)null), rig.Records[^1]);

        var failed = new Rig().Build();
        failed.Actions.PowerOk = false;
        await failed.RunAsync("screen off");
        Assert.Contains(failed.Logs, line => line.StartsWith("SYSTEM_ACTION_FAILED: action=screenOff;", StringComparison.Ordinal));
        Assert.Contains("I couldn't turn off the screen.", failed.Notifications);
        Assert.DoesNotContain("SCREEN_OFF", failed.Logs);
        Assert.False(failed.Records[^1].Success);
    }

    // ----- 0.30: scheduled shutdown/restart -----

    [Fact]
    public async Task ScheduledShutdown_Confirms_DryRunAndRealUseShutdownTimer()
    {
        var rig = new Rig().Build();
        await rig.RunAsync("shut down in 30 minutes");
        var confirm = rig.Confirmations[^1];
        Assert.Equal("Shut down in 30 minutes?", confirm.Title);
        Assert.Equal("Shut down in 30 minutes", confirm.ConfirmLabel);
        Assert.True(confirm.Danger);
        Assert.Contains("Shutting down in 30 minutes.", confirm.Message);
        Assert.Contains("Say \"cancel shutdown\" to stop it.", confirm.Message);
        Assert.Equal(new[] { "scheduleShutdown:1800" }, rig.Actions.Calls);
        Assert.Contains("SYSTEM_SHUTDOWN_SCHEDULED seconds=1800", rig.Logs);
        Assert.Contains("Shutting down in 30 minutes. Say cancel shutdown to stop it.", rig.Notifications);
        Assert.Equal(("Shutting down in 30 minutes", true, (string?)null), rig.Records[^1]);

        var dry = new Rig { DryRun = true }.Build();
        await dry.RunAsync("turn off the computer in 20 minutes");
        Assert.Empty(dry.Actions.Calls);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=shutdownScheduled:1200", dry.Logs);
        Assert.Contains("SYSTEM_SHUTDOWN_SCHEDULED seconds=1200", dry.Logs);
        Assert.Equal("Shut down in 20 minutes?", dry.Confirmations[^1].Title);
        Assert.Equal(("Shutting down in 20 minutes", true, (string?)null), dry.Records[^1]);
    }

    [Fact]
    public async Task ScheduledRestart_ConfirmsAndUsesRestartTimer()
    {
        var rig = new Rig().Build();
        await rig.RunAsync("restart in 10 minutes");
        var confirm = rig.Confirmations[^1];
        Assert.Equal("Restart in 10 minutes?", confirm.Title);
        Assert.Equal("Restart in 10 minutes", confirm.ConfirmLabel);
        Assert.True(confirm.Danger);
        Assert.Contains("Restarting in 10 minutes.", confirm.Message);
        Assert.Equal(new[] { "scheduleRestart:600" }, rig.Actions.Calls);
        Assert.Contains("SYSTEM_RESTART_SCHEDULED seconds=600", rig.Logs);
        Assert.Contains("Restarting in 10 minutes. Say cancel shutdown to stop it.", rig.Notifications);
        Assert.Equal(("Restarting in 10 minutes", true, (string?)null), rig.Records[^1]);

        var dry = new Rig { DryRun = true }.Build();
        await dry.RunAsync("restart in 1 hour");
        Assert.Empty(dry.Actions.Calls);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=restartScheduled:3600", dry.Logs);
        Assert.Contains("SYSTEM_RESTART_SCHEDULED seconds=3600", dry.Logs);
        Assert.Equal("Restart in 1 hour?", dry.Confirmations[^1].Title);
        Assert.Equal(("Restarting in 1 hour", true, (string?)null), dry.Records[^1]);
    }

    [Fact]
    public async Task ScheduledShutdown_CancelInvalidAndFailure_AreHandledBeforeAnyShutdown()
    {
        var cancelled = new Rig { ConfirmHandler = (_, _) => Task.FromResult(false) }.Build();
        await cancelled.RunAsync("shutdown in 1 hour");
        Assert.Empty(cancelled.Actions.Calls);
        Assert.Contains(cancelled.Logs, line => line.StartsWith("SYSTEM_ACTION_CANCELLED: action=shutdownScheduled; reason=user-cancelled", StringComparison.Ordinal));
        Assert.DoesNotContain(cancelled.Logs, line => line.StartsWith("SYSTEM_SHUTDOWN_SCHEDULED", StringComparison.Ordinal));

        var tooSoon = new Rig().Build();
        await tooSoon.RunAsync("shut down in 5 seconds");
        Assert.Empty(tooSoon.Actions.Calls);
        Assert.Empty(tooSoon.Confirmations); // rejected before asking for confirmation
        Assert.Contains(tooSoon.Logs, line => line.StartsWith("SYSTEM_ACTION_FAILED: action=shutdownScheduled;", StringComparison.Ordinal));
        Assert.Contains(tooSoon.Notifications, message => message.Contains("between 10 seconds and 24 hours", StringComparison.Ordinal));
        Assert.DoesNotContain(tooSoon.Logs, line => line.StartsWith("SYSTEM_SHUTDOWN_SCHEDULED", StringComparison.Ordinal));

        var tooLate = new Rig().Build();
        await tooLate.RunAsync("shutdown in 25 hours");
        Assert.Empty(tooLate.Actions.Calls);
        Assert.Contains(tooLate.Notifications, message => message.Contains("between 10 seconds and 24 hours", StringComparison.Ordinal));

        var failed = new Rig().Build();
        failed.Actions.ScheduleOk = false;
        await failed.RunAsync("restart in 5 minutes");
        Assert.Contains(failed.Logs, line => line.StartsWith("SYSTEM_ACTION_FAILED: action=restartScheduled;", StringComparison.Ordinal));
        Assert.DoesNotContain(failed.Logs, line => line.StartsWith("SYSTEM_RESTART_SCHEDULED", StringComparison.Ordinal));
        Assert.False(failed.Records[^1].Success);
    }

    // ----- 0.30: extra info executor routing (kind only in logs) -----

    private static SystemInfoSnapshot ExtrasInfoSnapshot() => InfoSnapshot() with
    {
        CpuName = "Intel(R) Core(TM) i7-9700 CPU @ 3.00GHz",
        CpuUsagePercent = 12,
        WindowsVersion = "Windows 11 Pro 24H2 (build 26100.1234)",
        ComputerName = "DESKTOP-ABC123",
        Drives = new[]
        {
            new SystemDriveInfo("C", (long)(500.0 * 1024 * 1024 * 1024), (long)(60.0 * 1024 * 1024 * 1024), Ready: true),
            new SystemDriveInfo("D", 0, 0, Ready: false),
        },
        Display = new SystemDisplayInfo(2560, 1440, 2),
    };

    [Fact]
    public async Task ExtraInfo_NotifiesRecords_AndLogsKindOnly()
    {
        var rig = new Rig { DryRun = true, InfoSnapshot = ExtrasInfoSnapshot }.Build();
        await rig.RunAsync("what CPU do I have");
        Assert.Contains("Your processor is Intel(R) Core(TM) i7-9700 CPU @ 3.00GHz.", rig.Notifications);
        Assert.Contains("SYSTEM_INFO kind=cpu", rig.Logs);
        Assert.DoesNotContain(rig.Logs, l => l.Contains("i7-9700", StringComparison.Ordinal));

        await rig.RunAsync("CPU usage");
        Assert.Contains("CPU usage is 12%.", rig.Notifications);
        Assert.Contains("SYSTEM_INFO kind=cpuusage", rig.Logs);

        await rig.RunAsync("what version of Windows");
        Assert.Contains("This PC is running Windows 11 Pro 24H2 (build 26100.1234).", rig.Notifications);
        Assert.Contains("SYSTEM_INFO kind=windowsversion", rig.Logs);

        await rig.RunAsync("what's my computer name");
        Assert.Contains("This PC is named DESKTOP-ABC123.", rig.Notifications);
        Assert.Contains("SYSTEM_INFO kind=computername", rig.Logs);
        Assert.DoesNotContain(rig.Logs, l => l.Contains("DESKTOP-ABC123", StringComparison.Ordinal));

        await rig.RunAsync("how much disk space is left on D:");
        Assert.Contains("The D: drive isn't ready.", rig.Notifications);
        Assert.Contains("SYSTEM_INFO kind=drive", rig.Logs);
        await rig.RunAsync("free space on the C drive");
        Assert.Contains("C: has 60.0 GB free of 500.0 GB.", rig.Notifications);
        Assert.Contains("SYSTEM_INFO kind=drive", rig.Logs);
        Assert.DoesNotContain(rig.Logs, l => l.Contains("60.0 GB", StringComparison.Ordinal));
        await rig.RunAsync("how much disk space is left on Z:");
        Assert.Contains("There is no Z: drive.", rig.Notifications);

        await rig.RunAsync("screen resolution");
        Assert.Contains("Display: 2560 × 1440 across 2 monitors.", rig.Notifications);
        Assert.Contains("SYSTEM_INFO kind=screen", rig.Logs);

        // Existing readouts unchanged on the same extended snapshot.
        await rig.RunAsync("what time is it");
        Assert.Contains("It's 1:45 PM.", rig.Notifications);
        Assert.Contains("SYSTEM_INFO kind=time", rig.Logs);
    }

    // ----- 0.30: window center + always-on-top executor path -----

    [Fact]
    public async Task Window_CenterAndTopmost_RealManagerOps_RecordHistoryAndLogs()
    {
        var platform = new SystemWindowManagementTests.FakePlatform();
        platform.Add(10, new WindowBounds(100, 100, 800, 600));
        var rig = new Rig { WindowManager = new SystemWindowManager(platform) }.Build();
        rig.Windows.Add(Window("Fake Window", "fake", "Fake Window", hwnd: 10, pid: 1234));

        await rig.RunAsync("center fake window");
        Assert.Equal(new WindowBounds(560, 220, 800, 600), platform.Windows[10].Bounds);
        Assert.Contains("WINDOW_CENTER Fake Window (running)", rig.Logs);
        Assert.Contains("Centered Fake Window.", rig.Notifications);
        Assert.Equal(("Centered Fake Window (running)", true, (string?)null), rig.Records[^1]);

        await rig.RunAsync("pin fake window");
        Assert.True(platform.Windows[10].Topmost);
        Assert.Contains("WINDOW_TOPMOST_ON Fake Window (running)", rig.Logs);
        Assert.Contains("Pinned Fake Window on top.", rig.Notifications);
        Assert.Equal(("Pinned Fake Window on top (running)", true, (string?)null), rig.Records[^1]);

        await rig.RunAsync("unpin fake window");
        Assert.False(platform.Windows[10].Topmost);
        Assert.Contains("WINDOW_TOPMOST_OFF Fake Window (running)", rig.Logs);
        Assert.Contains("Unpinned Fake Window.", rig.Notifications);
        Assert.Equal(("Unpinned Fake Window (running)", true, (string?)null), rig.Records[^1]);
    }

    [Fact]
    public async Task Window_CenterAndTopmost_DryRun_LogsPlannedActionsAndHistory()
    {
        var rig = new Rig { DryRun = true }.Build();
        rig.Windows.Add(Window("Spotify", "Spotify", "Spotify", hwnd: 10, pid: 1001));

        await rig.RunAsync("center spotify");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=windowCenter", rig.Logs);
        Assert.Contains("WINDOW_CENTER Spotify (running)", rig.Logs);
        Assert.Contains("Centered Spotify.", rig.Notifications);
        Assert.Equal(("Centered Spotify (running)", true, (string?)null), rig.Records[^1]);

        await rig.RunAsync("keep spotify on top");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=windowTopmostOn", rig.Logs);
        Assert.Contains("WINDOW_TOPMOST_ON Spotify (running)", rig.Logs);
        Assert.Contains("Pinned Spotify on top.", rig.Notifications);
        Assert.Equal(("Pinned Spotify on top (running)", true, (string?)null), rig.Records[^1]);

        await rig.RunAsync("always on top off spotify");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=windowTopmostOff", rig.Logs);
        Assert.Contains("WINDOW_TOPMOST_OFF Spotify (running)", rig.Logs);
        Assert.Contains("Unpinned Spotify.", rig.Notifications);
        Assert.Equal(("Unpinned Spotify (running)", true, (string?)null), rig.Records[^1]);
    }

    // ----- 0.31: monitor brightness executor (dry-run + fake DDC service) -----

    [Fact]
    public async Task Brightness_DryRun_UsesSimulatedStateAndNeverCallsDdc()
    {
        var platform = new SystemExtras031BrightnessTests.FakePlatform();
        platform.Monitors.Add(new SystemExtras031BrightnessTests.FakeMonitorState { Current = 100 });
        var rig = new Rig { DryRun = true, BrightnessService = new MonitorBrightnessService(platform) }.Build();

        await rig.RunAsync("brightness up");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=brightnessUp", rig.Logs);
        Assert.Contains("BRIGHTNESS_UP value=60", rig.Logs);
        Assert.Contains("Brightness up: 60%.", rig.Notifications);
        Assert.Equal(("Brightness 60%", true, (string?)null), rig.Records[^1]);

        await rig.RunAsync("brightness down");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=brightnessDown", rig.Logs);
        Assert.Contains("BRIGHTNESS_DOWN value=50", rig.Logs);
        Assert.Contains("Brightness down: 50%.", rig.Notifications);
        Assert.Equal(("Brightness 50%", true, (string?)null), rig.Records[^1]);

        await rig.RunAsync("set brightness to 40%");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=setBrightness:40", rig.Logs);
        Assert.Contains("SET_BRIGHTNESS value=40", rig.Logs);
        Assert.Contains("Brightness 40%.", rig.Notifications);
        Assert.Equal(("Brightness 40%", true, (string?)null), rig.Records[^1]);

        await rig.RunAsync("what's my brightness");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=brightnessStatus", rig.Logs);
        Assert.Contains("BRIGHTNESS_STATUS value=40", rig.Logs);
        Assert.Contains("Brightness is 40%.", rig.Notifications);
        Assert.Equal(("Brightness is 40%", true, (string?)null), rig.Records[^1]);

        await rig.RunAsync("brightness up on all monitors");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=brightnessUpAll", rig.Logs);
        Assert.Contains("BRIGHTNESS_UP value=50 monitors=all", rig.Logs);
        Assert.Contains("Brightness up: 50% on all monitors.", rig.Notifications);
        Assert.Equal(("Brightness 50% on all monitors", true, (string?)null), rig.Records[^1]);

        await rig.RunAsync("set brightness on all monitors to 30%");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=setBrightnessAll:30", rig.Logs);
        Assert.Contains("SET_BRIGHTNESS value=30 monitors=all", rig.Logs);
        Assert.Contains("Brightness 30% on all monitors.", rig.Notifications);
        Assert.Equal(("Brightness 30% on all monitors", true, (string?)null), rig.Records[^1]);

        Assert.Equal(0, platform.GetCalls); // dry-run never touches the real DDC service
        Assert.Empty(rig.Confirmations);
    }

    [Fact]
    public async Task Brightness_Real_FakeDdc_UpDownSetStatusAndAllMonitors()
    {
        var platform = new SystemExtras031BrightnessTests.FakePlatform();
        platform.Monitors.Add(new SystemExtras031BrightnessTests.FakeMonitorState { Current = 60 });
        var rig = new Rig { BrightnessService = new MonitorBrightnessService(platform) }.Build();

        await rig.RunAsync("brightness up");
        Assert.Contains("BRIGHTNESS_UP value=70", rig.Logs);
        Assert.Contains("Brightness up: 70%.", rig.Notifications);
        Assert.Equal(("Brightness 70%", true, (string?)null), rig.Records[^1]);
        Assert.Equal(70, platform.Monitors[0].Current);
        Assert.Equal(1, platform.Monitors[0].DisposeCount);

        await rig.RunAsync("brightness down");
        Assert.Contains("BRIGHTNESS_DOWN value=60", rig.Logs);
        Assert.Contains("Brightness down: 60%.", rig.Notifications);
        Assert.Equal(("Brightness 60%", true, (string?)null), rig.Records[^1]);
        Assert.Equal(60, platform.Monitors[0].Current);

        await rig.RunAsync("set brightness to 30%");
        Assert.Contains("SET_BRIGHTNESS value=30", rig.Logs);
        Assert.Contains("Brightness 30%.", rig.Notifications);
        Assert.Equal(("Brightness 30%", true, (string?)null), rig.Records[^1]);

        await rig.RunAsync("brightness level");
        Assert.Contains("BRIGHTNESS_STATUS value=30", rig.Logs);
        Assert.Contains("Brightness is 30%.", rig.Notifications);
        Assert.Equal(("Brightness is 30%", true, (string?)null), rig.Records[^1]);

        // All monitors: one supported + one unsupported -> supported changes, unsupported skipped with a message.
        platform.Monitors.Clear();
        var supported = new SystemExtras031BrightnessTests.FakeMonitorState { Current = 70 };
        platform.Monitors.Add(supported);
        platform.Monitors.Add(new SystemExtras031BrightnessTests.FakeMonitorState { Unsupported = true });
        await rig.RunAsync("brightness up on all monitors");
        Assert.Contains("BRIGHTNESS_UP value=80 monitors=all skipped=1", rig.Logs);
        Assert.Contains("Brightness up: 80% on all monitors. 1 monitor doesn't support brightness control.", rig.Notifications);
        Assert.Equal(("Brightness 80% on all monitors", true, (string?)null), rig.Records[^1]);
        Assert.Equal(80, supported.Current);
    }

    [Fact]
    public async Task Brightness_Failures_NotifyAndLogBrightnessFailed()
    {
        var unsupportedPlatform = new SystemExtras031BrightnessTests.FakePlatform();
        unsupportedPlatform.Monitors.Add(new SystemExtras031BrightnessTests.FakeMonitorState { Unsupported = true });
        var unsupported = new Rig { BrightnessService = new MonitorBrightnessService(unsupportedPlatform) }.Build();
        await unsupported.RunAsync("brightness up");
        Assert.Contains(unsupported.Logs, l => l.StartsWith("BRIGHTNESS_FAILED: action=brightnessUp;", StringComparison.Ordinal));
        Assert.Contains("This monitor doesn't support brightness control.", unsupported.Notifications);
        Assert.False(unsupported.Records[^1].Success);
        Assert.DoesNotContain(unsupported.Logs, l => l.StartsWith("BRIGHTNESS_UP", StringComparison.Ordinal));

        var mismatchPlatform = new SystemExtras031BrightnessTests.FakePlatform();
        mismatchPlatform.Monitors.Add(new SystemExtras031BrightnessTests.FakeMonitorState { Current = 50, ReadbackDelta = 5 });
        var mismatch = new Rig { BrightnessService = new MonitorBrightnessService(mismatchPlatform) }.Build();
        await mismatch.RunAsync("set brightness to 40%");
        Assert.Contains(mismatch.Logs, l => l.StartsWith("BRIGHTNESS_FAILED: action=setBrightness;", StringComparison.Ordinal));
        Assert.Contains("I couldn't change the brightness.", mismatch.Notifications);
        Assert.False(mismatch.Records[^1].Success);

        var readPlatform = new SystemExtras031BrightnessTests.FakePlatform();
        readPlatform.Monitors.Add(new SystemExtras031BrightnessTests.FakeMonitorState { ReadFails = true });
        var readRig = new Rig { BrightnessService = new MonitorBrightnessService(readPlatform) }.Build();
        await readRig.RunAsync("what's my brightness");
        Assert.Contains("I couldn't read the brightness.", readRig.Notifications);
        Assert.Contains(readRig.Logs, l => l.StartsWith("BRIGHTNESS_FAILED: action=brightnessStatus;", StringComparison.Ordinal));
        Assert.False(readRig.Records[^1].Success);

        var nonePlatform = new SystemExtras031BrightnessTests.FakePlatform();
        var noneRig = new Rig { BrightnessService = new MonitorBrightnessService(nonePlatform) }.Build();
        await noneRig.RunAsync("brightness up on all monitors");
        Assert.Contains("No monitors support brightness control.", noneRig.Notifications);
        Assert.Contains(noneRig.Logs, l => l.StartsWith("BRIGHTNESS_FAILED: action=brightnessUp;", StringComparison.Ordinal));
        Assert.False(noneRig.Records[^1].Success);
    }

    // ----- 0.31: new tools + settings pages (reuse OpenSystemFolder / OpenSettingsPage) -----

    [Fact]
    public async Task NewToolsAndSettings_DryRunAndReal_UseWhitelistedKeysAndExistingLogs()
    {
        var dry = new Rig { DryRun = true }.Build();
        await dry.RunAsync("open Notepad");
        Assert.Empty(dry.Actions.Calls);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=openSystemFolder:notepad", dry.Logs);
        Assert.Contains("OPEN_SYSTEM_FOLDER notepad", dry.Logs);
        Assert.Contains("Opening Notepad...", dry.Notifications);
        Assert.Equal(("Opened Notepad", true, (string?)null), dry.Records[^1]);

        await dry.RunAsync("open Command Prompt");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=openSystemFolder:cmd", dry.Logs);
        Assert.Contains("OPEN_SYSTEM_FOLDER cmd", dry.Logs);
        Assert.Equal(("Opened Command Prompt", true, (string?)null), dry.Records[^1]);

        await dry.RunAsync("open Windows Terminal");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=openSystemFolder:terminal", dry.Logs);
        Assert.Contains("OPEN_SYSTEM_FOLDER terminal", dry.Logs);
        Assert.Equal(("Opened Windows Terminal", true, (string?)null), dry.Records[^1]);

        await dry.RunAsync("open Task Scheduler");
        Assert.Contains("OPEN_SYSTEM_FOLDER taskscheduler", dry.Logs);

        await dry.RunAsync("open default apps");
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=openSettingsPage:defaultapps", dry.Logs);
        Assert.Contains("OPEN_SETTINGS_PAGE defaultapps", dry.Logs);
        Assert.Contains("Opening Default apps settings...", dry.Notifications);
        Assert.Equal(("Opened Default apps settings", true, (string?)null), dry.Records[^1]);

        await dry.RunAsync("open microphone privacy settings");
        Assert.Contains("OPEN_SETTINGS_PAGE microphoneprivacy", dry.Logs);
        await dry.RunAsync("open VPN settings");
        Assert.Contains("OPEN_SETTINGS_PAGE vpn", dry.Logs);
        await dry.RunAsync("open accessibility");
        Assert.Contains("OPEN_SETTINGS_PAGE accessibility", dry.Logs);
        await dry.RunAsync("open sign-in options");
        Assert.Contains("OPEN_SETTINGS_PAGE signinoptions", dry.Logs);
        await dry.RunAsync("open personalization");
        Assert.Contains("OPEN_SETTINGS_PAGE personalization", dry.Logs);
        await dry.RunAsync("open advanced network settings");
        Assert.Contains("OPEN_SETTINGS_PAGE advancednetwork", dry.Logs);
        await dry.RunAsync("open recovery");
        Assert.Contains("OPEN_SETTINGS_PAGE recovery", dry.Logs);
        await dry.RunAsync("open lock screen");
        Assert.Contains("OPEN_SETTINGS_PAGE lockscreen", dry.Logs);
        Assert.Empty(dry.Actions.Calls);
        Assert.Empty(dry.Confirmations);

        var real = new Rig().Build();
        await real.RunAsync("open Notepad");
        Assert.Equal(new[] { "open:" + SystemCommandLocations.ResolveFolderTarget("notepad") }, real.Actions.Calls);
        Assert.Contains("OPEN_SYSTEM_FOLDER notepad", real.Logs);
        await real.RunAsync("open proxy");
        Assert.Equal("open:ms-settings:network-proxy", real.Actions.Calls[^1]);
        Assert.Contains("OPEN_SETTINGS_PAGE proxy", real.Logs);
        await real.RunAsync("open camera");
        Assert.Equal("open:ms-settings:camera", real.Actions.Calls[^1]);
        Assert.Contains("OPEN_SETTINGS_PAGE camera", real.Logs);
        await real.RunAsync("open Command Prompt");
        Assert.Equal("open:" + SystemCommandLocations.ResolveFolderTarget("cmd"), real.Actions.Calls[^1]);
    }

    // ----- 0.32: screenshot prompt choices, per-screen capture, direct ShareX -----

    private static IReadOnlyList<ScreenshotPromptScreen> PromptScreens() => new[]
    {
        new ScreenshotPromptScreen(0, "Screen 1 (Primary) - 1920 x 1080", true, 1920, 1080),
        new ScreenshotPromptScreen(1, "Screen 2 - 1280 x 720", false, 1280, 720),
    };

    [Fact]
    public async Task ImmediateScreenshot_PromptsWithScreensAndShareX_ChoiceScreen2CapturesThatScreen()
    {
        ScreenshotPromptRequest? seen = null;
        var promptCalls = 0;
        var rig = new Rig
        {
            ScreenshotScreens = PromptScreens,
            FindShareX = () => @"C:\Fake\ShareX.exe",
            ScreenshotPrompt = request =>
            {
                promptCalls++;
                seen = request;
                return ScreenshotPromptChoice.ForScreen(1);
            },
        }.Build();
        await rig.RunAsync("take a screenshot");

        Assert.Equal(1, promptCalls);
        Assert.NotNull(seen);
        Assert.Equal(2, seen!.Screens.Count);
        Assert.Equal("Screen 1 (Primary) - 1920 x 1080", seen.Screens[0].Label);
        Assert.True(seen.Screens[0].IsPrimary);
        Assert.Equal("Screen 2 - 1280 x 720", seen.Screens[1].Label);
        Assert.False(seen.Screens[1].IsPrimary);
        Assert.True(seen.ShareXAvailable);
        Assert.Equal(@"C:\Fake\ShareX.exe", seen.ShareXPath);
        Assert.Equal(new[] { "screenshotScreen:1" }, rig.Actions.Calls);
        Assert.Contains("SCREENSHOT_SAVED screen=2 " + rig.Actions.ScreenshotPath, rig.Logs);
        Assert.Contains("Screenshot saved to " + rig.Actions.ScreenshotPath, rig.Notifications);
        Assert.Equal(("Screenshot saved", true, rig.Actions.ScreenshotPath), rig.Records[^1]);
        Assert.Empty(rig.Confirmations);
    }

    [Fact]
    public async Task ImmediateScreenshot_ChoiceScreen1_UsesOsIndexZero()
    {
        var rig = new Rig
        {
            ScreenshotScreens = PromptScreens,
            FindShareX = () => null,
            ScreenshotPrompt = request =>
            {
                Assert.False(request.ShareXAvailable); // button omitted when ShareX is unavailable
                Assert.Null(request.ShareXPath);
                return ScreenshotPromptChoice.ForScreen(0);
            },
        }.Build();
        await rig.RunAsync("screenshot");
        Assert.Equal(new[] { "screenshotScreen:0" }, rig.Actions.Calls);
        Assert.Contains("SCREENSHOT_SAVED screen=1 " + rig.Actions.ScreenshotPath, rig.Logs);
        Assert.Contains("Screenshot saved to " + rig.Actions.ScreenshotPath, rig.Notifications);
    }

    [Fact]
    public async Task ImmediateScreenshot_ChoiceAllMonitors_UsesVirtualScreenCapture()
    {
        var rig = new Rig
        {
            ScreenshotScreens = PromptScreens,
            FindShareX = () => null,
            ScreenshotPrompt = _ => ScreenshotPromptChoice.AllMonitors,
        }.Build();
        await rig.RunAsync("take a screenshot");
        Assert.Equal(new[] { "screenshotAll" }, rig.Actions.Calls);
        Assert.Contains("SCREENSHOT_SAVED monitors=all " + rig.Actions.AllMonitorsPath, rig.Logs);
        Assert.Equal(("Screenshot saved (all monitors)", true, rig.Actions.AllMonitorsPath), rig.Records[^1]);
    }

    [Fact]
    public async Task ImmediateScreenshot_ChoiceShareX_LaunchesWithFixedArgsNoBuiltinFile()
    {
        var rig = new Rig
        {
            ScreenshotScreens = PromptScreens,
            FindShareX = () => @"C:\Fake\ShareX.exe",
            ScreenshotPrompt = _ => ScreenshotPromptChoice.ShareX,
        }.Build();
        await rig.RunAsync("take a screenshot");
        Assert.Equal(new[] { "launchShareX:C:\\Fake\\ShareX.exe" }, rig.Actions.Calls);
        Assert.Contains("SHAREX_SCREENSHOT path=C:\\Fake\\ShareX.exe", rig.Logs);
        Assert.Contains(SystemCommandExecutor.ShareXOpenedMessage, rig.Notifications);
        Assert.Equal(("Opened ShareX", true, (string?)null), rig.Records[^1]);
        Assert.DoesNotContain("SCREENSHOT_SAVED", rig.Logs);
    }

    [Fact]
    public async Task ImmediateScreenshot_ChoiceCancel_NoCaptureLogsAndRecordsCancelled()
    {
        var rig = new Rig
        {
            ScreenshotScreens = PromptScreens,
            FindShareX = () => null,
            ScreenshotPrompt = _ => ScreenshotPromptChoice.Cancelled,
        }.Build();
        await rig.RunAsync("take a screenshot");
        Assert.Empty(rig.Actions.Calls);
        Assert.Contains("SCREENSHOT_CANCELLED", rig.Logs);
        Assert.Contains("Screenshot cancelled.", rig.Notifications);
        Assert.Equal(("Screenshot cancelled", true, (string?)null), rig.Records[^1]);
        Assert.DoesNotContain(rig.Logs, l => l.StartsWith("SCREENSHOT_SAVED", StringComparison.Ordinal));
    }

    // ----- 0.46: the ShareX hand-off must end in a terminal status/history entry, never a lingering "Opening ..." -----

    [Fact]
    public async Task ShareXHandoff_IsTerminalAndNeverLeavesOpeningAsLastStatusOrHistory()
    {
        var rig = new Rig
        {
            ScreenshotScreens = PromptScreens,
            FindShareX = () => @"C:\Fake\ShareX.exe",
            ScreenshotPrompt = _ => ScreenshotPromptChoice.ShareX,
        }.Build();
        await rig.RunAsync("take a screenshot");

        Assert.Equal(new[] { "launchShareX:C:\\Fake\\ShareX.exe" }, rig.Actions.Calls);
        Assert.Equal(("Opened ShareX", true, (string?)null), rig.Records[^1]);
        Assert.Contains(SystemCommandExecutor.ShareXOpenedMessage, rig.Notifications);
        Assert.DoesNotContain(rig.Notifications, n => n.Contains("Opening ShareX", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Records, r => r.Result.Contains("Opening", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ShareXThenPromptCancel_LastStatusAndHistoryAreCancelled_NoOpeningShareXLingers()
    {
        var promptChoices = new Queue<ScreenshotPromptChoice>(new[] { ScreenshotPromptChoice.ShareX, ScreenshotPromptChoice.Cancelled });
        var rig = new Rig
        {
            ScreenshotScreens = PromptScreens,
            FindShareX = () => @"C:\Fake\ShareX.exe",
            ScreenshotPrompt = _ => promptChoices.Dequeue(),
        }.Build();

        await rig.RunAsync("take a screenshot");
        Assert.Equal(("Opened ShareX", true, (string?)null), rig.Records[^1]);
        Assert.Contains(SystemCommandExecutor.ShareXOpenedMessage, rig.Notifications);

        // Cancelling the next screenshot prompt must replace the previous ShareX hand-off, and no "Opening ShareX..."
        // wording may linger as the last status/history entry.
        await rig.RunAsync("take a screenshot");
        Assert.Equal(("Screenshot cancelled", true, (string?)null), rig.Records[^1]);
        Assert.Contains("Screenshot cancelled.", rig.Notifications);
        Assert.DoesNotContain(rig.Actions.Calls, c => c == "screenshot" || c == "screenshotAll" || c == "screenshotClipboard");
        Assert.Equal(1, rig.Actions.Calls.Count(c => c == "launchShareX:C:\\Fake\\ShareX.exe"));
        Assert.DoesNotContain(rig.Notifications, n => n.Contains("Opening ShareX", StringComparison.Ordinal));
        Assert.True(rig.Notifications.LastIndexOf(SystemCommandExecutor.ShareXOpenedMessage) < rig.Notifications.LastIndexOf("Screenshot cancelled."));
        Assert.Equal(0, rig.Logs.Count(l => l.StartsWith("SCREENSHOT_SAVED", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ShareXLaunchFailure_ReportsActualFailure_NoOpeningOrCancelledStatus()
    {
        var rig = new Rig
        {
            ScreenshotScreens = PromptScreens,
            FindShareX = () => @"C:\Fake\ShareX.exe",
            ScreenshotPrompt = _ => ScreenshotPromptChoice.ShareX,
        }.Build();
        rig.Actions.ShareXOk = false;
        rig.Actions.ShareXError = "simulated launch failure";
        await rig.RunAsync("take a screenshot");

        Assert.Contains("I couldn't open ShareX.", rig.Notifications);
        Assert.False(rig.Records[^1].Success);
        Assert.Equal("ShareX screenshot failed", rig.Records[^1].Result);
        Assert.DoesNotContain(rig.Notifications, n => n.Contains("Opening ShareX", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Records, r => r.Result.StartsWith("Opening", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ImmediateScreenshot_PromptFailureNoScreensAndStaleIndex_AreHandledWithoutCapture()
    {
        var thrown = new Rig
        {
            ScreenshotScreens = PromptScreens,
            FindShareX = () => null,
            ScreenshotPrompt = _ => throw new InvalidOperationException("dialog boom"),
        }.Build();
        await thrown.RunAsync("take a screenshot");
        Assert.Empty(thrown.Actions.Calls);
        Assert.Contains(thrown.Logs, l => l.StartsWith("SYSTEM_ACTION_FAILED: action=screenshot;", StringComparison.Ordinal));
        Assert.Contains("I couldn't show the screenshot options.", thrown.Notifications);
        Assert.False(thrown.Records[^1].Success);

        var noScreens = new Rig
        {
            ScreenshotScreens = () => Array.Empty<ScreenshotPromptScreen>(),
            FindShareX = () => null,
            ScreenshotPrompt = _ => { throw new InvalidOperationException("must not prompt without screens"); },
        }.Build();
        await noScreens.RunAsync("take a screenshot");
        Assert.Empty(noScreens.Actions.Calls);
        Assert.Contains(noScreens.Logs, l => l.StartsWith("SYSTEM_ACTION_FAILED: action=screenshot;", StringComparison.Ordinal));

        // Display configuration changed while the prompt was open: re-read has only Screen 1, chosen index 1 is stale.
        var reads = 0;
        var stale = new Rig
        {
            ScreenshotScreens = () => ++reads == 1 ? PromptScreens() : new[] { PromptScreens()[0] },
            FindShareX = () => null,
            ScreenshotPrompt = _ => ScreenshotPromptChoice.ForScreen(1),
        }.Build();
        await stale.RunAsync("take a screenshot");
        Assert.Equal(2, reads);
        Assert.Empty(stale.Actions.Calls);
        Assert.Contains("That screen is no longer available. Try again.", stale.Notifications);
        Assert.Contains(stale.Logs, l => l.StartsWith("SYSTEM_ACTION_FAILED: action=screenshot;", StringComparison.Ordinal));
        Assert.False(stale.Records[^1].Success);
    }

    [Fact]
    public async Task ImmediateScreenshot_TokenCancelledDuringPrompt_NoCapture()
    {
        using var cts = new CancellationTokenSource();
        var rig = new Rig
        {
            ScreenshotScreens = PromptScreens,
            FindShareX = () => null,
            ScreenshotPrompt = _ =>
            {
                cts.Cancel();
                return ScreenshotPromptChoice.ForScreen(0);
            },
        }.Build();
        await rig.RunCommandAsync(new SystemCommand(SystemCommandKind.Screenshot), cts.Token);
        Assert.Empty(rig.Actions.Calls);
        Assert.Contains("SCREENSHOT_CANCELLED", rig.Logs);
        Assert.Contains("Screenshot cancelled.", rig.Notifications);
        Assert.Equal(("Screenshot cancelled", true, (string?)null), rig.Records[^1]);
    }

    [Fact]
    public async Task ImmediateScreenshot_DryRun_NeverPrompts_AndDirectVariantsNeverPrompt()
    {
        var promptCalls = 0;
        var dry = new Rig
        {
            DryRun = true,
            ScreenshotScreens = PromptScreens,
            FindShareX = () => @"C:\Fake\ShareX.exe",
            ScreenshotPrompt = _ => { promptCalls++; return ScreenshotPromptChoice.Cancelled; },
        }.Build();
        await dry.RunAsync("take a screenshot");
        Assert.Equal(0, promptCalls);
        Assert.Empty(dry.Actions.Calls);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=screenshot", dry.Logs);
        Assert.Contains("SCREENSHOT_DRY_RUN", dry.Logs);
        Assert.Equal(("Screenshot taken", true, (string?)null), dry.Records[^1]);

        var real = new Rig
        {
            ScreenshotScreens = PromptScreens,
            FindShareX = () => @"C:\Fake\ShareX.exe",
            ScreenshotPrompt = _ => { promptCalls++; return ScreenshotPromptChoice.Cancelled; },
        }.Build();
        await real.RunAsync("take a screenshot of all monitors");
        await real.RunAsync("copy screenshot to clipboard");
        Assert.Equal(0, promptCalls); // direct all-monitors + clipboard keep their existing direct behavior
        Assert.Equal(new[] { "screenshotAll", "screenshotClipboard" }, real.Actions.Calls);
    }

    [Fact]
    public async Task DirectShareXPhrases_LaunchFake_NoBuiltinFile_AndReportMissingOrFailure()
    {
        var promptCalls = 0;
        var rig = new Rig
        {
            ScreenshotScreens = PromptScreens,
            FindShareX = () => @"C:\Fake\ShareX.exe",
            ScreenshotPrompt = _ => { promptCalls++; return ScreenshotPromptChoice.Cancelled; },
        }.Build();
        await rig.RunAsync("take a ShareX screenshot");
        await rig.RunAsync("take a screenshot with ShareX");

        Assert.Equal(0, promptCalls);
        Assert.Equal(new[] { "launchShareX:C:\\Fake\\ShareX.exe", "launchShareX:C:\\Fake\\ShareX.exe" }, rig.Actions.Calls);
        Assert.Equal(2, rig.Logs.Count(l => l == "SHAREX_SCREENSHOT path=C:\\Fake\\ShareX.exe"));
        Assert.Contains(SystemCommandExecutor.ShareXOpenedMessage, rig.Notifications);
        Assert.Equal(("Opened ShareX", true, (string?)null), rig.Records[^1]);
        Assert.DoesNotContain(rig.Logs, l => l.StartsWith("SCREENSHOT_SAVED", StringComparison.Ordinal));

        var missing = new Rig
        {
            ScreenshotScreens = PromptScreens,
            FindShareX = () => null,
            ScreenshotPrompt = _ => { promptCalls++; return ScreenshotPromptChoice.Cancelled; },
        }.Build();
        await missing.RunAsync("ShareX screenshot");
        Assert.Equal(0, promptCalls);
        Assert.Empty(missing.Actions.Calls);
        Assert.Contains(missing.Logs, l => l.StartsWith("SHAREX_SCREENSHOT_FAILED:", StringComparison.Ordinal));
        Assert.Contains("ShareX wasn't found. Install it or use the built-in screenshot.", missing.Notifications);
        Assert.False(missing.Records[^1].Success);

        var failed = new Rig
        {
            ScreenshotScreens = PromptScreens,
            FindShareX = () => @"C:\Fake\ShareX.exe",
            ScreenshotPrompt = _ => ScreenshotPromptChoice.ShareX,
        }.Build();
        failed.Actions.ShareXOk = false;
        failed.Actions.ShareXError = "simulated launch failure";
        await failed.RunAsync("screenshot with ShareX");
        Assert.Contains(failed.Logs, l => l.StartsWith("SHAREX_SCREENSHOT_FAILED: simulated launch failure", StringComparison.Ordinal));
        Assert.Contains("I couldn't open ShareX.", failed.Notifications);
        Assert.False(failed.Records[^1].Success);
        Assert.DoesNotContain(failed.Logs, l => l.StartsWith("SCREENSHOT_SAVED", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DirectShareX_DryRun_LogsPlannedActionAndNeverLaunchesOrPrompts()
    {
        var promptCalls = 0;
        var dry = new Rig
        {
            DryRun = true,
            ScreenshotScreens = PromptScreens,
            FindShareX = () => @"C:\Fake\ShareX.exe",
            ScreenshotPrompt = _ => { promptCalls++; return ScreenshotPromptChoice.Cancelled; },
        }.Build();
        await dry.RunAsync("take a ShareX screenshot");
        Assert.Equal(0, promptCalls);
        Assert.Empty(dry.Actions.Calls);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=sharexScreenshot", dry.Logs);
        Assert.Contains("SHAREX_SCREENSHOT path=C:\\Fake\\ShareX.exe", dry.Logs);
        Assert.Contains(SystemCommandExecutor.ShareXPlannedMessage, dry.Notifications);
        Assert.Equal(("ShareX screenshot planned", true, (string?)null), dry.Records[^1]);
        Assert.DoesNotContain("Opening ShareX", string.Join(" | ", dry.Notifications));

        var missing = new Rig
        {
            DryRun = true,
            ScreenshotScreens = PromptScreens,
            FindShareX = () => null,
            ScreenshotPrompt = _ => { promptCalls++; return ScreenshotPromptChoice.Cancelled; },
        }.Build();
        await missing.RunAsync("use ShareX to take a screenshot");
        Assert.Empty(missing.Actions.Calls);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=sharexScreenshot", missing.Logs);
        Assert.Contains(missing.Logs, l => l.StartsWith("SHAREX_SCREENSHOT_FAILED:", StringComparison.Ordinal));
        Assert.False(missing.Records[^1].Success);
    }

    // ----- 0.33: screenshot settings provider/ask matrix + prompt copy-to-clipboard -----

    [Fact]
    public async Task BuiltIn_AskOff_CapturesActiveMonitorImmediately_NoPrompt_DryRunStillNeverPrompts()
    {
        var promptCalls = 0;
        var rig = new Rig
        {
            ScreenshotPreferences = () => new ScreenshotPreferences(ScreenshotSettings.BuiltIn, false),
            ScreenshotScreens = PromptScreens,
            FindShareX = () => @"C:\Fake\ShareX.exe",
            ScreenshotPrompt = _ => { promptCalls++; return ScreenshotPromptChoice.Cancelled; },
        }.Build();
        await rig.RunAsync("take a screenshot");
        Assert.Equal(0, promptCalls);
        Assert.Equal(new[] { "screenshot" }, rig.Actions.Calls);
        Assert.Contains("SCREENSHOT_SAVED " + rig.Actions.ScreenshotPath, rig.Logs);
        Assert.Contains("Screenshot saved to " + rig.Actions.ScreenshotPath, rig.Notifications);
        Assert.Equal(("Screenshot saved", true, rig.Actions.ScreenshotPath), rig.Records[^1]);
        Assert.DoesNotContain("SCREENSHOT_CANCELLED", rig.Logs);

        var dry = new Rig
        {
            DryRun = true,
            ScreenshotPreferences = () => new ScreenshotPreferences(ScreenshotSettings.BuiltIn, false),
            ScreenshotScreens = PromptScreens,
            ScreenshotPrompt = _ => { promptCalls++; return ScreenshotPromptChoice.Cancelled; },
        }.Build();
        await dry.RunAsync("screenshot");
        Assert.Equal(0, promptCalls);
        Assert.Empty(dry.Actions.Calls);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=screenshot", dry.Logs);
        Assert.Contains("SCREENSHOT_DRY_RUN", dry.Logs);
        Assert.Equal(("Screenshot taken", true, (string?)null), dry.Records[^1]);
    }

    [Fact]
    public async Task ProviderShareX_Immediate_LaunchesShareXForEveryImmediatePhrase_NoPromptNoBuiltInFile()
    {
        var promptCalls = 0;
        var rig = new Rig
        {
            ScreenshotPreferences = () => new ScreenshotPreferences(ScreenshotSettings.ShareX, true),
            ScreenshotScreens = PromptScreens,
            FindShareX = () => @"C:\Fake\ShareX.exe",
            ScreenshotPrompt = _ => { promptCalls++; return ScreenshotPromptChoice.Cancelled; },
        }.Build();
        await rig.RunAsync("take a screenshot");
        await rig.RunAsync("screenshot");
        await rig.RunAsync("capture the screen");

        Assert.Equal(0, promptCalls);
        Assert.Equal(3, rig.Actions.Calls.Count(c => c == "launchShareX:C:\\Fake\\ShareX.exe"));
        Assert.DoesNotContain("screenshot", rig.Actions.Calls);
        Assert.Equal(3, rig.Logs.Count(l => l == "SHAREX_SCREENSHOT path=C:\\Fake\\ShareX.exe"));
        Assert.Contains(SystemCommandExecutor.ShareXOpenedMessage, rig.Notifications);
        Assert.Equal(("Opened ShareX", true, (string?)null), rig.Records[^1]);
        Assert.DoesNotContain(rig.Logs, l => l.StartsWith("SCREENSHOT_SAVED", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Logs, l => l.StartsWith("SYSTEM_ACTION_FAILED", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ProviderShareX_ButShareXMissing_FailsClearly_NeverFallsBackToBuiltInCapture()
    {
        var promptCalls = 0;
        var missing = new Rig
        {
            ScreenshotPreferences = () => new ScreenshotPreferences(ScreenshotSettings.ShareX, true),
            ScreenshotScreens = PromptScreens,
            FindShareX = () => null,
            ScreenshotPrompt = _ => { promptCalls++; return ScreenshotPromptChoice.Cancelled; },
        }.Build();
        await missing.RunAsync("take a screenshot");
        Assert.Equal(0, promptCalls);
        Assert.Empty(missing.Actions.Calls);
        Assert.Contains(missing.Logs, l => l.StartsWith("SHAREX_SCREENSHOT_FAILED:", StringComparison.Ordinal));
        Assert.Contains("ShareX wasn't found. Install it or use the built-in screenshot.", missing.Notifications);
        Assert.False(missing.Records[^1].Success);
        Assert.DoesNotContain(missing.Logs, l => l.StartsWith("SCREENSHOT_SAVED", StringComparison.Ordinal));
        Assert.DoesNotContain(missing.Logs, l => l.StartsWith("SYSTEM_ACTION_DRY_RUN", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ProviderShareX_DryRun_LogsShareXPlannedAction_NoPromptNoLaunchNoBuiltInDryRun()
    {
        var promptCalls = 0;
        var dry = new Rig
        {
            DryRun = true,
            ScreenshotPreferences = () => new ScreenshotPreferences(ScreenshotSettings.ShareX, true),
            ScreenshotScreens = PromptScreens,
            FindShareX = () => @"C:\Fake\ShareX.exe",
            ScreenshotPrompt = _ => { promptCalls++; return ScreenshotPromptChoice.Cancelled; },
        }.Build();
        await dry.RunAsync("take a screenshot");
        Assert.Equal(0, promptCalls);
        Assert.Empty(dry.Actions.Calls);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=sharexScreenshot", dry.Logs);
        Assert.Contains("SHAREX_SCREENSHOT path=C:\\Fake\\ShareX.exe", dry.Logs);
        Assert.Contains(SystemCommandExecutor.ShareXPlannedMessage, dry.Notifications);
        Assert.Equal(("ShareX screenshot planned", true, (string?)null), dry.Records[^1]);
        Assert.DoesNotContain("Opening ShareX", string.Join(" | ", dry.Notifications));
        Assert.DoesNotContain("SCREENSHOT_DRY_RUN", dry.Logs);
        Assert.DoesNotContain("SCREENSHOT_SAVED", dry.Logs);

        var missing = new Rig
        {
            DryRun = true,
            ScreenshotPreferences = () => new ScreenshotPreferences(ScreenshotSettings.ShareX, true),
            ScreenshotScreens = PromptScreens,
            FindShareX = () => null,
            ScreenshotPrompt = _ => { promptCalls++; return ScreenshotPromptChoice.Cancelled; },
        }.Build();
        await missing.RunAsync("screenshot");
        Assert.Equal(0, promptCalls);
        Assert.Empty(missing.Actions.Calls);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=sharexScreenshot", missing.Logs);
        Assert.Contains(missing.Logs, l => l.StartsWith("SHAREX_SCREENSHOT_FAILED:", StringComparison.Ordinal));
        Assert.False(missing.Records[^1].Success);
        Assert.DoesNotContain("SCREENSHOT_DRY_RUN", missing.Logs);
    }

    [Fact]
    public async Task ProviderShareX_DelayedScreenshot_FiresShareXAfterDelay_NoBuiltInCapture()
    {
        ScreenshotScheduler.ResetForTests();
        try
        {
            var promptCalls = 0;
            var rig = new Rig
            {
                ScreenshotPreferences = () => new ScreenshotPreferences(ScreenshotSettings.ShareX, true),
                ScreenshotScreens = PromptScreens,
                FindShareX = () => @"C:\Fake\ShareX.exe",
                ScreenshotPrompt = _ => { promptCalls++; return ScreenshotPromptChoice.Cancelled; },
            }.Build();
            await rig.RunAsync("take a screenshot in 1 second");
            Assert.Equal(0, promptCalls);
            Assert.Contains("SCREENSHOT_SCHEDULED seconds=1 provider=sharex", rig.Logs);
            Assert.Contains("Screenshot in 1 second...", rig.Notifications);
            Assert.Equal(("Screenshot in 1 second", true, (string?)null), rig.Records[^1]);
            Assert.True(ScreenshotScheduler.HasPending);
            Assert.Empty(rig.Actions.Calls);

            var deadline = DateTime.UtcNow.AddSeconds(6);
            while (!rig.Actions.Calls.Contains("launchShareX:C:\\Fake\\ShareX.exe") && DateTime.UtcNow < deadline) await Task.Delay(25);
            await Task.Delay(250);
            Assert.Contains("launchShareX:C:\\Fake\\ShareX.exe", rig.Actions.Calls);
            Assert.Contains("SCREENSHOT_TIMER_FIRED seconds=1", rig.Logs);
            Assert.Contains("SHAREX_SCREENSHOT path=C:\\Fake\\ShareX.exe", rig.Logs);
            Assert.Contains(SystemCommandExecutor.ShareXOpenedMessage, rig.Notifications);
            Assert.Equal(("Opened ShareX", true, (string?)null), rig.Records[^1]);
            Assert.DoesNotContain("screenshot", rig.Actions.Calls); // never a built-in capture
            Assert.DoesNotContain(rig.Logs, l => l.StartsWith("SCREENSHOT_SAVED", StringComparison.Ordinal));
            Assert.False(ScreenshotScheduler.HasPending);
            await Task.Delay(1100);
            Assert.Equal(1, rig.Actions.Calls.Count(c => c == "launchShareX:C:\\Fake\\ShareX.exe")); // one-shot, no double fire
        }
        finally
        {
            ScreenshotScheduler.ResetForTests();
        }
    }

    [Fact]
    public async Task ProviderShareX_DelayedMissingAndDryRun_AreHandledWithoutSchedulingBuiltIn()
    {
        ScreenshotScheduler.ResetForTests();
        try
        {
            var missing = new Rig
            {
                ScreenshotPreferences = () => new ScreenshotPreferences(ScreenshotSettings.ShareX, true),
                ScreenshotScreens = PromptScreens,
                FindShareX = () => null,
                ScreenshotPrompt = _ => ScreenshotPromptChoice.Cancelled,
            }.Build();
            await missing.RunAsync("take a screenshot in 5 seconds");
            Assert.False(ScreenshotScheduler.HasPending);
            Assert.DoesNotContain(missing.Logs, l => l.StartsWith("SCREENSHOT_SCHEDULED", StringComparison.Ordinal));
            Assert.Contains(missing.Logs, l => l.StartsWith("SHAREX_SCREENSHOT_FAILED:", StringComparison.Ordinal));
            Assert.Contains("ShareX wasn't found. Install it or use the built-in screenshot.", missing.Notifications);
            Assert.False(missing.Records[^1].Success);
            Assert.Empty(missing.Actions.Calls);

            var dry = new Rig
            {
                DryRun = true,
                ScreenshotPreferences = () => new ScreenshotPreferences(ScreenshotSettings.ShareX, true),
                ScreenshotScreens = PromptScreens,
                FindShareX = () => @"C:\Fake\ShareX.exe",
                ScreenshotPrompt = _ => ScreenshotPromptChoice.Cancelled,
            }.Build();
            await dry.RunAsync("take a screenshot in 5 seconds");
            Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=sharexScreenshotIn:5", dry.Logs);
            Assert.Contains("SCREENSHOT_SCHEDULED seconds=5 provider=sharex", dry.Logs);
            Assert.Contains("SHAREX_SCREENSHOT path=C:\\Fake\\ShareX.exe", dry.Logs);
            Assert.Contains("Screenshot in 5 seconds...", dry.Notifications);
            Assert.Equal(("Screenshot in 5 seconds", true, (string?)null), dry.Records[^1]);
            Assert.Empty(dry.Actions.Calls);
            Assert.True(ScreenshotScheduler.HasPending);
            await dry.RunAsync("cancel screenshot");
            Assert.False(ScreenshotScheduler.HasPending);
            Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=screenshotCancel", dry.Logs);
            Assert.Contains("Screenshot cancelled.", dry.Notifications);
        }
        finally
        {
            ScreenshotScheduler.ResetForTests();
        }
    }

    [Fact]
    public async Task ProviderShareX_DoesNotChangeDirectAllMonitorsOrClipboardCommands()
    {
        var promptCalls = 0;
        var rig = new Rig
        {
            ScreenshotPreferences = () => new ScreenshotPreferences(ScreenshotSettings.ShareX, true),
            ScreenshotScreens = PromptScreens,
            FindShareX = () => @"C:\Fake\ShareX.exe",
            ScreenshotPrompt = _ => { promptCalls++; return ScreenshotPromptChoice.Cancelled; },
        }.Build();
        await rig.RunAsync("take a screenshot of all monitors");
        await rig.RunAsync("copy screenshot to clipboard");
        Assert.Equal(0, promptCalls);
        Assert.Equal(new[] { "screenshotAll", "screenshotClipboard" }, rig.Actions.Calls);
        Assert.Contains("SCREENSHOT_SAVED monitors=all " + rig.Actions.AllMonitorsPath, rig.Logs);
        Assert.Contains("SCREENSHOT_CLIPBOARD", rig.Logs);
        Assert.DoesNotContain(rig.Logs, l => l.StartsWith("SHAREX_SCREENSHOT", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PromptCopyToClipboard_ScreenAndAllMonitors_UseClipboardNoFile()
    {
        var rig = new Rig
        {
            ScreenshotScreens = PromptScreens,
            FindShareX = () => null,
            ScreenshotPrompt = _ => ScreenshotPromptChoice.ForScreen(1, copyToClipboard: true),
        }.Build();
        await rig.RunAsync("take a screenshot");
        Assert.Equal(new[] { "clipboardScreen:1" }, rig.Actions.Calls);
        Assert.Contains("SCREENSHOT_CLIPBOARD screen=2", rig.Logs);
        Assert.Contains("Screenshot copied to clipboard.", rig.Notifications);
        Assert.Equal(("Screenshot copied to clipboard", true, "screen=2"), rig.Records[^1]);
        Assert.DoesNotContain(rig.Logs, l => l.StartsWith("SCREENSHOT_SAVED", StringComparison.Ordinal));

        var all = new Rig
        {
            ScreenshotScreens = PromptScreens,
            FindShareX = () => null,
            ScreenshotPrompt = _ => ScreenshotPromptChoice.AllMonitors with { CopyToClipboard = true },
        }.Build();
        await all.RunAsync("take a screenshot");
        Assert.Equal(new[] { "clipboardAll" }, all.Actions.Calls);
        Assert.Contains("SCREENSHOT_CLIPBOARD monitors=all", all.Logs);
        Assert.Contains("Screenshot copied to clipboard.", all.Notifications);
        Assert.Equal(("Screenshot copied to clipboard", true, "monitors=all"), all.Records[^1]);
        Assert.DoesNotContain(all.Logs, l => l.StartsWith("SCREENSHOT_SAVED", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PromptCopyToClipboard_FailureAndStale_AreClear_AndShareXIgnoresCheckbox()
    {
        var failed = new Rig
        {
            ScreenshotScreens = PromptScreens,
            FindShareX = () => null,
            ScreenshotPrompt = _ => ScreenshotPromptChoice.ForScreen(0, copyToClipboard: true),
        }.Build();
        failed.Actions.ClipboardOk = false;
        await failed.RunAsync("take a screenshot");
        Assert.Equal(new[] { "clipboardScreen:0" }, failed.Actions.Calls);
        Assert.Contains(failed.Logs, l => l.StartsWith("SYSTEM_ACTION_FAILED: action=screenshotClipboard;", StringComparison.Ordinal));
        Assert.Contains("I couldn't copy the screenshot to the clipboard. The clipboard may be busy.", failed.Notifications);
        Assert.DoesNotContain(failed.Logs, l => l.StartsWith("SCREENSHOT_CLIPBOARD", StringComparison.Ordinal));
        Assert.False(failed.Records[^1].Success);

        var reads = 0;
        var stale = new Rig
        {
            ScreenshotScreens = () => ++reads == 1 ? PromptScreens() : new[] { PromptScreens()[0] },
            FindShareX = () => null,
            ScreenshotPrompt = _ => ScreenshotPromptChoice.ForScreen(1, copyToClipboard: true),
        }.Build();
        await stale.RunAsync("take a screenshot");
        Assert.Empty(stale.Actions.Calls);
        Assert.Contains("That screen is no longer available. Try again.", stale.Notifications);
        Assert.False(stale.Records[^1].Success);

        var sharex = new Rig
        {
            ScreenshotScreens = PromptScreens,
            FindShareX = () => @"C:\Fake\ShareX.exe",
            ScreenshotPrompt = _ => ScreenshotPromptChoice.ShareX with { CopyToClipboard = true },
        }.Build();
        await sharex.RunAsync("take a screenshot");
        Assert.Equal(new[] { "launchShareX:C:\\Fake\\ShareX.exe" }, sharex.Actions.Calls);
        Assert.Contains("SHAREX_SCREENSHOT path=C:\\Fake\\ShareX.exe", sharex.Logs);
        Assert.DoesNotContain("SCREENSHOT_CLIPBOARD", sharex.Logs);
        Assert.DoesNotContain("SCREENSHOT_SAVED", sharex.Logs);
    }

    // ----- 0.50: brightness synonyms through the existing dry-run brightness path -----

    [Fact]
    public async Task BrightnessSynonyms_DryRun_UseExistingBrightnessKindsDryRunAndWording()
    {
        // A fresh executor per command matches the real service (each voice command builds its own executor), so
        // the simulated dry-run brightness starts at 50 for each phrase.
        var set = new Rig { DryRun = true }.Build();
        await set.RunAsync("set screen brightness to 55%");
        Assert.Contains("SET_BRIGHTNESS value=55", set.Logs);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=setBrightness:55", set.Logs);
        Assert.Contains("Brightness 55%.", set.Notifications);
        Assert.Equal(("Brightness 55%", true, (string?)null), set.Records[^1]);

        var dim = new Rig { DryRun = true }.Build();
        await dim.RunAsync("dim the screen");
        Assert.Contains("BRIGHTNESS_DOWN value=40", dim.Logs);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=brightnessDown", dim.Logs);
        Assert.Equal(("Brightness 40%", true, (string?)null), dim.Records[^1]);

        var all = new Rig { DryRun = true }.Build();
        await all.RunAsync("screen brightness up on all monitors");
        Assert.Contains("BRIGHTNESS_UP value=60 monitors=all", all.Logs);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=brightnessUpAll", all.Logs);
        Assert.Equal(("Brightness 60% on all monitors", true, (string?)null), all.Records[^1]);

        var status = new Rig { DryRun = true }.Build();
        await status.RunAsync("what's my screen brightness");
        Assert.Contains("BRIGHTNESS_STATUS value=50", status.Logs);
        Assert.Equal(("Brightness is 50%", true, (string?)null), status.Records[^1]);

        foreach (var rig in new[] { set, dim, all, status })
            Assert.DoesNotContain(rig.Logs, l => l.StartsWith("BRIGHTNESS_FAILED", StringComparison.Ordinal));
    }

    // ----- 0.50: keep awake voice commands (dry-run state/log/history; free) -----

    [Fact]
    public async Task KeepAwake_DryRun_On_Status_Off_Status_RecordsHistoryAndState()
    {
        KeepAwakeService.ResetForTests();
        try
        {
            var rig = new Rig { DryRun = true }.Build();
            Assert.False(KeepAwakeService.IsEnabled);

            await rig.RunAsync("keep awake");
            Assert.True(KeepAwakeService.IsEnabled);
            Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=keepAwakeOn", rig.Logs);
            Assert.Contains("Keep awake is on.", rig.Notifications);
            Assert.Equal(("Keep awake on", true, (string?)null), rig.Records[^1]);
            Assert.DoesNotContain(rig.Logs, l => l.StartsWith("KEEP_AWAKE_FAILED", StringComparison.Ordinal));

            await rig.RunAsync("is keep awake on");
            Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=keepAwakeStatus", rig.Logs);
            Assert.Contains("Keep awake is on.", rig.Notifications);
            Assert.Equal(("Keep awake on", true, (string?)null), rig.Records[^1]);

            await rig.RunAsync("allow sleep");
            Assert.False(KeepAwakeService.IsEnabled);
            Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=keepAwakeOff", rig.Logs);
            Assert.Contains("Keep awake is off.", rig.Notifications);
            Assert.Equal(("Keep awake off", true, (string?)null), rig.Records[^1]);

            await rig.RunAsync("keep awake status");
            Assert.Contains("Keep awake is off.", rig.Notifications);
            Assert.Equal(("Keep awake off", true, (string?)null), rig.Records[^1]);
            Assert.DoesNotContain(rig.Records, r => !r.Success);
            Assert.DoesNotContain(rig.Actions.Calls, c => c == "sleep"); // never actually sleeps
        }
        finally
        {
            KeepAwakeService.ResetForTests();
        }
    }

    [Fact]
    public async Task KeepAwake_AlreadyOnAndAlreadyOff_AreIdempotent_NoFailure()
    {
        KeepAwakeService.ResetForTests();
        try
        {
            var rig = new Rig { DryRun = true }.Build();
            await rig.RunAsync("keep awake");
            await rig.RunAsync("stay awake");
            Assert.True(KeepAwakeService.IsEnabled);
            Assert.Contains("Keep awake is already on.", rig.Notifications);
            Assert.Equal(("Keep awake on", true, (string?)null), rig.Records[^1]);

            await rig.RunAsync("allow sleep");
            await rig.RunAsync("let the pc sleep");
            Assert.False(KeepAwakeService.IsEnabled);
            Assert.Contains("Keep awake is already off.", rig.Notifications);
            Assert.Equal(("Keep awake off", true, (string?)null), rig.Records[^1]);
            Assert.DoesNotContain(rig.Records, r => !r.Success);
        }
        finally
        {
            KeepAwakeService.ResetForTests();
        }
    }

    // ----- 0.51: free read-only volume status -----

    [Fact]
    public async Task VolumeStatus_UnmutedAndMuted_ReadStateAndReportWordingLogs()
    {
        var rig = new Rig().Build();
        rig.Actions.Volume = 42;
        rig.Actions.Muted = false;

        await rig.RunAsync("what's my volume");
        Assert.Empty(rig.Actions.Calls); // read-only: no adjust/set/mute call
        Assert.Contains("Volume is 42%.", rig.Notifications);
        Assert.Equal(("Volume 42%", true, (string?)null), rig.Records[^1]);
        Assert.Contains("VOLUME_STATUS percent=42 muted=False", rig.Logs);
        Assert.DoesNotContain("VOLUME_STATUS_FAILED", rig.Logs);
        Assert.DoesNotContain("SYSTEM_ACTION_FAILED", string.Join("\n", rig.Logs));

        rig.Actions.Muted = true;
        await rig.RunAsync("is it muted");
        Assert.Empty(rig.Actions.Calls);
        Assert.Contains("Volume is muted (42%).", rig.Notifications);
        Assert.Equal(("Volume muted (42%)", true, (string?)null), rig.Records[^1]);
        Assert.Contains("VOLUME_STATUS percent=42 muted=True", rig.Logs);

        rig.Actions.Muted = false;
        rig.Actions.Volume = 0;
        await rig.RunAsync("volume status");
        Assert.Contains("Volume is 0%.", rig.Notifications);
        Assert.Equal(("Volume 0%", true, (string?)null), rig.Records[^1]);
        Assert.Contains("VOLUME_STATUS percent=0 muted=False", rig.Logs);

        rig.Actions.Muted = true;
        rig.Actions.Volume = 100;
        await rig.RunAsync("am i muted");
        Assert.Contains("Volume is muted (100%).", rig.Notifications);
        Assert.Equal(("Volume muted (100%)", true, (string?)null), rig.Records[^1]);
        Assert.Contains("VOLUME_STATUS percent=100 muted=True", rig.Logs);
        Assert.Empty(rig.Actions.Calls);
    }

    [Fact]
    public async Task VolumeStatus_ReadFailure_NotifiesAndLogsVolumeStatusFailed()
    {
        var rig = new Rig().Build();
        rig.Actions.VolumeOk = false;
        await rig.RunAsync("what's my volume");

        Assert.Empty(rig.Actions.Calls);
        Assert.Contains("I couldn't read the volume.", rig.Notifications);
        Assert.False(rig.Records[^1].Success);
        Assert.Equal("Couldn't read the volume", rig.Records[^1].Result);
        Assert.Contains("VOLUME_STATUS_FAILED", rig.Logs);
        Assert.DoesNotContain(rig.Logs, l => l.StartsWith("VOLUME_STATUS percent=", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Logs, l => l.StartsWith("SYSTEM_ACTION_FAILED", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Notifications, n => n.StartsWith("Volume is ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task VolumeStatus_DryRun_UsesSimulatedVolumeState_NoCoreAudioCall()
    {
        var rig = new Rig { DryRun = true }.Build();

        await rig.RunAsync("what's my volume");
        Assert.Empty(rig.Actions.Calls);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=volumeStatus", rig.Logs);
        Assert.Contains("VOLUME_STATUS percent=50 muted=False", rig.Logs);
        Assert.Contains("Volume is 50%.", rig.Notifications);
        Assert.Equal(("Volume 50%", true, (string?)null), rig.Records[^1]);

        // Same executor: set 30 then mute -> status reports the simulated muted state (still no real Core Audio call).
        await rig.RunAsync("set volume to 30 percent");
        await rig.RunAsync("mute");
        await rig.RunAsync("is it muted");
        Assert.Empty(rig.Actions.Calls);
        Assert.Contains("VOLUME_STATUS percent=30 muted=True", rig.Logs);
        Assert.Contains("Volume is muted (30%).", rig.Notifications);
        Assert.Equal(("Volume muted (30%)", true, (string?)null), rig.Records[^1]);
        Assert.DoesNotContain("VOLUME_STATUS_FAILED", rig.Logs);
    }
}
