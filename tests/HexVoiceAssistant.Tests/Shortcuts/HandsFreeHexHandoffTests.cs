using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class HandsFreeHexHandoffTests
{
    private const int LCtrl = 0xA2;
    private const int LShift = 0xA0;
    private const int LAlt = 0xA4;
    private const int Space = 0x20;

    private static HexShortcutBinding Binding(string text)
    {
        Assert.True(HexShortcutBinding.TryParse(text, out var binding));
        return binding!;
    }

    private sealed class FakeClock
    {
        public long Now = 10_000;
        public void Advance(int milliseconds) => Now += milliseconds;
    }

    private sealed class FakeActions : IHexDictationHandoffActions
    {
        public readonly List<string> Calls = new();
        public HexRunResult StartResult = new(0, string.Empty, string.Empty, false);
        public HexRunResult StopResult = new(0, string.Empty, string.Empty, false);
        public bool IdleResult = true;
        public int StartCalls;
        public int StopCalls;
        public int CancelCalls;
        public int IdleCalls;
        public int StatusCalls;
        public HexCaptureState CaptureState = HexCaptureState.Active;
        public Queue<HexCaptureState>? CaptureSequence;
        public TaskCompletionSource? StartGate;
        public TaskCompletionSource? StopGate;
        public readonly TaskCompletionSource StartEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource StopEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource IdleEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int IdleBlockFromCall;
        public Action<string>? LogEvent;

        public async Task<HexRunResult> StartAsync(CancellationToken cancellationToken)
        {
            StartCalls++;
            Calls.Add("start");
            LogEvent?.Invoke("start");
            StartEntered.TrySetResult();
            if (StartGate is not null) await StartGate.Task.WaitAsync(cancellationToken);
            return StartResult;
        }

        public async Task<HexRunResult> StopAsync(CancellationToken cancellationToken)
        {
            StopCalls++;
            Calls.Add("stop");
            LogEvent?.Invoke("stop");
            StopEntered.TrySetResult();
            if (StopGate is not null) await StopGate.Task.WaitAsync(cancellationToken);
            return StopResult;
        }

        public Task<HexRunResult> CancelAsync(CancellationToken cancellationToken)
        {
            CancelCalls++;
            Calls.Add("cancel");
            LogEvent?.Invoke("cancel");
            return Task.FromResult(new HexRunResult(0, string.Empty, string.Empty, false));
        }

        public async Task<bool> WaitUntilIdleAsync(TimeSpan timeout, CancellationToken cancellationToken)
        {
            IdleCalls++;
            Calls.Add("wait");
            LogEvent?.Invoke("wait");
            if (IdleBlockFromCall > 0 && IdleCalls >= IdleBlockFromCall)
            {
                IdleEntered.TrySetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            return IdleResult;
        }

        public Task<HexCaptureState> ReadCaptureStateAsync(CancellationToken cancellationToken)
        {
            StatusCalls++;
            LogEvent?.Invoke("status");
            if (CaptureSequence is { Count: > 0 }) return Task.FromResult(CaptureSequence.Dequeue());
            return Task.FromResult(CaptureState);
        }
    }

    private sealed class Harness : IDisposable
    {
        public readonly FakeActions Actions = new();
        public readonly HandsFreeHexShortcutListener Listener;
        public readonly List<string> Logs = new();
        public readonly List<string> Notifications = new();
        public readonly List<AssistantStatus> Statuses = new();
        public readonly List<string> Events = new();
        public readonly HashSet<int> Held = new();
        public readonly FakeClock Clock = new();
        public int ShowHudCalls;
        public int HideHudCalls;
        public readonly HandsFreeHexHandoff Handoff;

        public Harness(string binding, HexShortcutMode mode, HandsFreeHexHandoffSettings? settings = null, Func<string, bool>? rearm = null)
        {
            var parsed = Binding(binding);
            Listener = new HandsFreeHexShortcutListener(parsed, mode, installHook: false,
                clock: () => Clock.Now, modifierGrace: TimeSpan.FromMilliseconds(280));
            Actions.LogEvent = Events.Add;
            Handoff = new HandsFreeHexHandoff(
                Actions,
                Listener,
                parsed.Display,
                _ => { ShowHudCalls++; Events.Add("hud-show"); return Task.CompletedTask; },
                _ => { HideHudCalls++; Events.Add("hud-hide"); return Task.CompletedTask; },
                (state, message) => Statuses.Add(new AssistantStatus(state, message)),
                Notifications.Add,
                Logs.Add,
                Logs.Add,
                settings,
                rearm is null ? null : reason => { Events.Add("rearm:" + reason); return rearm(reason); },
                vk => Held.Contains(vk));
        }

        public HexShortcutKeyDecision KeyDown(int vk)
        {
            Held.Add(vk);
            return Listener.ProcessKey(vk, true);
        }

        public HexShortcutKeyDecision KeyUp(int vk)
        {
            Held.Remove(vk);
            return Listener.ProcessKey(vk, false);
        }

        public void Dispose() => Listener.Dispose();
    }

    private static async Task ArmLeftOptionAsync(Harness h, CancellationToken token)
    {
        Assert.Equal(HexShortcutTrigger.None, h.KeyDown(LAlt).Trigger);
        h.Clock.Advance(300);
        Assert.Equal(HexShortcutTrigger.Start, h.Listener.Tick());
        Assert.Equal(HexShortcutTrigger.Start, await h.Listener.WaitForTriggerAsync(token));
    }

    [Fact]
    public async Task Hold_Handoff_AfterHeldAloneGrace_ShowsHud_StartsHex_WaitsForRelease_Stops_WaitsIdle_HidesHud_AndResumes()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmLeftOptionAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(run.IsCompleted); // waiting for the physical release

        Assert.Equal(HexShortcutTrigger.Stop, h.KeyUp(LAlt).Trigger);
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(5)));
        h.Listener.CompleteHandoff();

        Assert.Equal(1, h.Actions.StartCalls);
        Assert.Equal(1, h.Actions.StopCalls);
        Assert.Equal(0, h.Actions.CancelCalls);
        Assert.Equal(1, h.ShowHudCalls);
        Assert.Equal(1, h.HideHudCalls);
        Assert.Empty(h.Notifications);
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_STARTED: mode=hold; binding=Left Alt");
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_STOPPED: mode=hold; reason=hold-release");
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_RESUMED: mode=hold");
        Assert.DoesNotContain(h.Logs, line => line.Contains("HEX_SHORTCUT_HANDOFF_FAILED", StringComparison.Ordinal));
        Assert.All(h.Statuses, status => Assert.Equal(AssistantState.Listening, status.State));
    }

    [Fact]
    public async Task Toggle_Handoff_StopsOnTheNextCommittedPress_NotOnRelease()
    {
        using var h = new Harness("left-option", HexShortcutMode.Toggle);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmLeftOptionAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        h.KeyUp(LAlt); // release: nothing happens in toggle mode
        await Task.Delay(120);
        Assert.False(run.IsCompleted);

        h.KeyDown(LAlt);
        h.Clock.Advance(300);
        Assert.Equal(HexShortcutTrigger.Stop, h.Listener.Tick());
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(5)));
        h.KeyUp(LAlt);
        h.Listener.CompleteHandoff();

        Assert.Equal(1, h.Actions.StartCalls);
        Assert.Equal(1, h.Actions.StopCalls);
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_STOPPED: mode=toggle; reason=toggle-press");
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_STARTED: mode=toggle; binding=Left Alt");
        Assert.Equal(1, h.HideHudCalls);
    }

    [Fact]
    public async Task Chord_Hold_Handoff_UsesTheFullChord_AndResumesAfterRelease()
    {
        using var h = new Harness("control+shift+space", HexShortcutMode.Hold);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        Assert.False(h.KeyDown(LCtrl).Swallow);
        Assert.False(h.KeyDown(LShift).Swallow);
        Assert.Equal(HexShortcutTrigger.Start, h.KeyDown(Space).Trigger);
        Assert.Equal(HexShortcutTrigger.Start, await h.Listener.WaitForTriggerAsync(cts.Token));

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(h.KeyUp(Space).Swallow);
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(h.KeyUp(LShift).Swallow);
        Assert.False(h.KeyUp(LCtrl).Swallow);
        h.Listener.CompleteHandoff();

        Assert.Equal(1, h.Actions.StartCalls);
        Assert.Equal(1, h.Actions.StopCalls);
        Assert.Equal(1, h.HideHudCalls);
        Assert.Contains(h.Logs, line => line.StartsWith("HEX_SHORTCUT_HANDOFF_STARTED: mode=hold; binding=Ctrl + Shift + Space", StringComparison.Ordinal));
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_STOPPED: mode=hold; reason=hold-release");
    }

    [Fact]
    public async Task StartFailure_Retries_LogsFailed_Notifies_StillHidesHudAndResumes_AndReArms()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold, new HandsFreeHexHandoffSettings { StartRetryDelay = TimeSpan.FromMilliseconds(5) });
        h.Actions.StartResult = new HexRunResult(1, "busy", "Hex is busy", false);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmLeftOptionAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(10)));
        h.KeyUp(LAlt); // release after the failed start
        h.Listener.CompleteHandoff();

        Assert.Equal(3, h.Actions.StartCalls);
        Assert.Equal(0, h.Actions.StopCalls);
        Assert.Equal(1, h.HideHudCalls);
        Assert.Contains(h.Logs, line => line.StartsWith("HEX_SHORTCUT_HANDOFF_FAILED: stage=start; mode=hold; detail=", StringComparison.Ordinal));
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_RESUMED: mode=hold");
        Assert.Contains(h.Notifications, message => message.Contains("Hex dictation could not start", StringComparison.Ordinal));
        Assert.All(h.Statuses, status => Assert.Equal(AssistantState.Listening, status.State));

        Assert.Equal(HexShortcutTrigger.None, h.KeyDown(LAlt).Trigger);
        h.Clock.Advance(300);
        Assert.Equal(HexShortcutTrigger.Start, h.Listener.Tick());
        Assert.Equal(HexShortcutTrigger.Start, await h.Listener.WaitForTriggerAsync(cts.Token));
    }

    [Fact]
    public async Task StartFailureWithReleaseBeforeCompletion_DropsStaleStopTriggerOnReArm()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold, new HandsFreeHexHandoffSettings { StartRetryDelay = TimeSpan.FromMilliseconds(5) });
        h.Actions.StartResult = new HexRunResult(1, "busy", "Hex is busy", false);
        h.Actions.StartGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmLeftOptionAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        h.KeyUp(LAlt); // queued Stop nobody consumes
        h.Actions.StartGate.SetResult();
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(10)));
        h.Listener.CompleteHandoff();

        h.KeyDown(LAlt);
        h.Clock.Advance(300);
        h.Listener.Tick();
        Assert.Equal(HexShortcutTrigger.Start, await h.Listener.WaitForTriggerAsync(cts.Token));
    }

    [Fact]
    public async Task StopFailure_WhenHexDoesNotFinishNatively_LogsFailed_Notifies_Cancels_AndResumes()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold);
        h.Actions.StopResult = new HexRunResult(1, string.Empty, "stop refused", false);
        h.Actions.IdleResult = false;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmLeftOptionAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        h.KeyUp(LAlt);
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(5)));
        h.Listener.CompleteHandoff();

        Assert.Equal(1, h.Actions.StopCalls);
        Assert.True(h.Actions.CancelCalls >= 1);
        Assert.Equal(1, h.HideHudCalls);
        Assert.Contains(h.Logs, line => line.StartsWith("HEX_SHORTCUT_HANDOFF_FAILED: stage=stop; mode=hold; detail=", StringComparison.Ordinal));
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_RESUMED: mode=hold");
        Assert.Contains(h.Notifications, message => message.Contains("could not finish cleanly", StringComparison.Ordinal));
    }

    [Fact]
    public async Task StopFailure_WhenHexFinishedNatively_AcceptsIdleAndResumesWithoutFailure()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold);
        h.Actions.StopResult = new HexRunResult(1, string.Empty, "stop refused", false);
        h.Actions.IdleResult = true; // Hex's own hook already finished the dictation and Hex is idle
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmLeftOptionAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        h.KeyUp(LAlt);
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(5)));
        h.Listener.CompleteHandoff();

        Assert.Equal(1, h.Actions.StopCalls);
        Assert.Equal(0, h.Actions.CancelCalls);
        Assert.Equal(1, h.HideHudCalls);
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_STOP_FINISHED_NATIVELY: mode=hold");
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_RESUMED: mode=hold");
        Assert.DoesNotContain(h.Logs, line => line.Contains("HEX_SHORTCUT_HANDOFF_FAILED", StringComparison.Ordinal));
        Assert.Empty(h.Notifications);
    }

    [Fact]
    public async Task WaitIdleTimeout_LogsFailed_Notifies_AndStillResumes()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold);
        h.Actions.IdleResult = false;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmLeftOptionAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        h.KeyUp(LAlt);
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(5)));
        h.Listener.CompleteHandoff();

        Assert.True(h.Actions.IdleCalls >= 2);
        Assert.Equal(1, h.HideHudCalls);
        Assert.Contains(h.Logs, line => line.StartsWith("HEX_SHORTCUT_HANDOFF_FAILED: stage=wait;", StringComparison.Ordinal));
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_RESUMED: mode=hold");
        Assert.Contains(h.Notifications, message => message.Contains("still finishing its dictation", StringComparison.Ordinal));
    }

    [Fact]
    public async Task StopAssistantDuringHandoff_CancelsHexDictation_RestoresHud_AndNeverResumes()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmLeftOptionAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cts.Cancel();

        Assert.False(await run.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(1, h.Actions.CancelCalls);
        Assert.Equal(0, h.Actions.StopCalls);
        Assert.Equal(0, h.HideHudCalls);
        Assert.Equal(2, h.ShowHudCalls);
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_CANCELLED: reason=assistant-stop; mode=hold");
        Assert.DoesNotContain(h.Logs, line => line.Contains("HEX_SHORTCUT_HANDOFF_RESUMED", StringComparison.Ordinal));
        Assert.Empty(h.Notifications);
    }

    [Fact]
    public async Task StopAssistantDuringDictationStart_CancelsAndRestoresHud()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold);
        h.Actions.StartGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmLeftOptionAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cts.Cancel();

        Assert.False(await run.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(1, h.Actions.CancelCalls);
        Assert.Equal(0, h.Actions.StopCalls);
        Assert.Equal(0, h.HideHudCalls);
        Assert.Equal(2, h.ShowHudCalls);
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_CANCELLED: reason=assistant-stop; mode=hold");
        Assert.DoesNotContain(h.Logs, line => line.Contains("HEX_SHORTCUT_HANDOFF_STOPPED", StringComparison.Ordinal));
    }

    [Fact]
    public async Task StopAssistantDuringStopCommand_CancelsAndRestoresHud()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold);
        h.Actions.StopGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmLeftOptionAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        h.KeyUp(LAlt);
        await h.Actions.StopEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cts.Cancel();

        Assert.False(await run.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(1, h.Actions.StopCalls);
        Assert.True(h.Actions.CancelCalls >= 1);
        Assert.Equal(0, h.HideHudCalls);
        Assert.Equal(2, h.ShowHudCalls);
        Assert.Contains(h.Logs, line => line.StartsWith("HEX_SHORTCUT_HANDOFF_STOPPED: mode=hold; reason=hold-release", StringComparison.Ordinal));
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_CANCELLED: reason=assistant-stop; mode=hold");
        Assert.DoesNotContain(h.Logs, line => line.Contains("HEX_SHORTCUT_HANDOFF_RESUMED", StringComparison.Ordinal));
    }

    [Fact]
    public async Task StopAssistantWhileWaitingForIdle_CancelsAndRestoresHud()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold);
        h.Actions.IdleBlockFromCall = 2; // pre-start idle wait is call 1; post-stop wait blocks
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmLeftOptionAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        h.KeyUp(LAlt);
        await h.Actions.IdleEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cts.Cancel();

        Assert.False(await run.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(1, h.Actions.StopCalls);
        Assert.Equal(1, h.Actions.CancelCalls);
        Assert.Equal(0, h.HideHudCalls);
        Assert.Equal(2, h.ShowHudCalls);
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_CANCELLED: reason=assistant-stop; mode=hold");
        Assert.DoesNotContain(h.Logs, line => line.Contains("HEX_SHORTCUT_HANDOFF_RESUMED", StringComparison.Ordinal));
    }

    [Fact]
    public async Task MissedRelease_IsRecoveredByPhysicalKeyPoll()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmLeftOptionAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        h.Held.Remove(LAlt); // hook missed the key-up; GetAsyncKeyState says it is up
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(5)));
        h.Listener.CompleteHandoff();

        Assert.Equal(1, h.Actions.StopCalls);
        Assert.Equal(1, h.HideHudCalls);
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_STOPPED: mode=hold; reason=hold-release-polled");
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_RESUMED: mode=hold");
        // The gate was told about the polled release: a later key-up cannot signal a phantom Stop.
        Assert.Equal(HexShortcutTrigger.None, h.Listener.ProcessKey(LAlt, false).Trigger);
    }

    [Fact]
    public async Task ReleaseDuringDictationStart_StopsImmediately()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold);
        h.Actions.StartGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmLeftOptionAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        h.Held.Remove(LAlt); // released while the start command was in flight; hook never saw it
        h.Actions.StartGate.SetResult();

        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(5)));
        h.Listener.CompleteHandoff();
        Assert.Equal(1, h.Actions.StartCalls);
        Assert.Equal(1, h.Actions.StopCalls);
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_STOPPED: mode=hold; reason=hold-release-during-start");
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_RESUMED: mode=hold");
    }

    [Fact]
    public async Task IdleFallback_AfterObservedActive_ConcludesHexFinishedNatively_AndSkipsStop()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold,
            new HandsFreeHexHandoffSettings { StatusInterval = TimeSpan.FromMilliseconds(10), PollInterval = TimeSpan.FromMilliseconds(10), StartSettle = TimeSpan.FromSeconds(30), WaitCap = TimeSpan.FromSeconds(5) });
        h.Actions.CaptureSequence = new Queue<HexCaptureState>(new[] { HexCaptureState.Active, HexCaptureState.Idle });
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmLeftOptionAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(h.Actions.StatusCalls >= 2);
        Assert.Equal(0, h.Actions.StopCalls);
        Assert.Equal(1, h.HideHudCalls);
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_STOPPED: mode=hold; reason=hex-idle");
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_RESUMED: mode=hold");
        Assert.DoesNotContain(h.Logs, line => line.Contains("HEX_SHORTCUT_HANDOFF_FAILED", StringComparison.Ordinal));
    }

    [Fact]
    public async Task IdleFallback_DoesNotFireBeforeStartSettle_UntilItHasSettled()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold,
            new HandsFreeHexHandoffSettings { StatusInterval = TimeSpan.FromMilliseconds(10), PollInterval = TimeSpan.FromMilliseconds(10), StartSettle = TimeSpan.FromMilliseconds(120), WaitCap = TimeSpan.FromSeconds(5) });
        h.Actions.CaptureState = HexCaptureState.Idle; // never observed active: wait for the settle period
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmLeftOptionAsync(h, cts.Token);

        var started = DateTime.UtcNow;
        var run = h.Handoff.RunAsync(cts.Token);
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(DateTime.UtcNow - started >= TimeSpan.FromMilliseconds(100));
        Assert.Equal(0, h.Actions.StopCalls);
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_STOPPED: mode=hold; reason=hex-idle");
    }

    [Fact]
    public async Task Watchdog_OnPostStartWaitTimeout_LogsFailed_Cancels_RestoresHud_Notifies_AndResumes()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold,
            new HandsFreeHexHandoffSettings { WaitCap = TimeSpan.FromMilliseconds(120), PollInterval = TimeSpan.FromMilliseconds(10), StatusInterval = TimeSpan.FromMilliseconds(20) });
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmLeftOptionAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(5))); // key still held, but the hard cap fires
        h.Listener.CompleteHandoff();

        Assert.Equal(0, h.Actions.StopCalls);
        Assert.True(h.Actions.CancelCalls >= 1);
        Assert.Equal(1, h.HideHudCalls);
        Assert.Contains(h.Logs, line => line.StartsWith("HEX_SHORTCUT_HANDOFF_FAILED: stage=wait; mode=hold; detail=watchdog timeout", StringComparison.Ordinal));
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_RESUMED: mode=hold");
        Assert.Contains(h.Notifications, message => message.Contains("still finishing its dictation", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RearmHook_IsRequestedAfterHudRestoreAndAfterHudHide_InTheRightOrder()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold, null, _ => true);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmLeftOptionAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        h.KeyUp(LAlt);
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(5)));
        h.Listener.CompleteHandoff();

        var ev = h.Events;
        int Ix(string e) => ev.IndexOf(e);
        Assert.True(Ix("hud-show") >= 0 && Ix("rearm:hud-restore") > Ix("hud-show"));
        Assert.True(Ix("start") > Ix("rearm:hud-restore"));
        Assert.True(Ix("rearm:after-start") > Ix("start"));
        Assert.True(Ix("stop") > Ix("rearm:after-start"));
        Assert.True(Ix("hud-hide") > Ix("stop"));
        Assert.True(Ix("rearm:hud-hide") > Ix("hud-hide"));
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HOOK_REINSTALLED: reason=hud-restore");
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HOOK_REINSTALLED: reason=after-start");
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HOOK_REINSTALLED: reason=hud-hide");
        // RESUMED is logged only after the final (hud-hide) rearm.
        var resumed = h.Logs.FindIndex(line => line == "HEX_SHORTCUT_HANDOFF_RESUMED: mode=hold");
        Assert.True(resumed >= 0);
    }

    [Fact]
    public async Task RearmHook_OnStartFailure_IsStillRequestedAfterRestoreAndHide()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold,
            new HandsFreeHexHandoffSettings { StartRetryDelay = TimeSpan.FromMilliseconds(5) }, _ => true);
        h.Actions.StartResult = new HexRunResult(1, "busy", "", false);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmLeftOptionAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(10)));
        h.KeyUp(LAlt);
        h.Listener.CompleteHandoff();

        var ev = h.Events;
        Assert.True(ev.IndexOf("rearm:hud-restore") > ev.IndexOf("hud-show"));
        Assert.True(ev.IndexOf("start") > ev.IndexOf("rearm:hud-restore"));
        Assert.True(ev.IndexOf("rearm:hud-hide") > ev.IndexOf("hud-hide"));
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HOOK_REINSTALLED: reason=hud-hide");
    }

    [Fact]
    public async Task RearmHook_Failure_IsLoggedWithoutBreakingTheHandoff()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold, null, _ => false);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmLeftOptionAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        h.KeyUp(LAlt);
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(5)));
        h.Listener.CompleteHandoff();

        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HOOK_REINSTALL_FAILED: reason=hud-restore");
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_RESUMED: mode=hold");
        Assert.Equal(1, h.HideHudCalls);
    }

    [Fact]
    public void CaptureStateParser_KnowsWhenHexIsIdle()
    {
        Assert.True(HexShortcuts.TryParseCaptureIdle("{\"capture\":{\"state\":\"idle\",\"recording\":null,\"pending_jobs\":0}}", out var idle));
        Assert.True(idle);
        Assert.True(HexShortcuts.TryParseCaptureIdle("{\"capture\":{\"state\":\"recording\",\"recording\":\"dictation\",\"pending_jobs\":0}}", out idle));
        Assert.False(idle);
        Assert.True(HexShortcuts.TryParseCaptureIdle("{\"capture\":{\"state\":\"transcribing\",\"pending_jobs\":0}}", out idle));
        Assert.False(idle);
        Assert.True(HexShortcuts.TryParseCaptureIdle("{\"capture\":{\"state\":\"idle\",\"pending_jobs\":1}}", out idle));
        Assert.False(idle);
        Assert.True(HexShortcuts.TryParseCaptureIdle("{\"capture\":{\"state\":\"unknown\"}}", out idle));
        Assert.False(idle);
        Assert.False(HexShortcuts.TryParseCaptureIdle("not json", out _));
        Assert.False(HexShortcuts.TryParseCaptureIdle(null, out _));
    }

    [Fact]
    public void SettingValueParser_HandlesShortcutModeJsonAndPlainText()
    {
        const string json = "{\"settings\":[{\"key\":\"shortcut_mode\",\"value\":\"toggle\",\"kind\":\"choice\"}]}";
        Assert.Equal("toggle", HexShortcuts.ParseSettingValue(json, "shortcut_mode"));
        Assert.Equal("hold", HexShortcuts.ParseSettingValue("hold", "shortcut_mode"));
        Assert.Null(HexShortcuts.ParseSettingValue("none", "shortcut_mode"));
        Assert.Null(HexShortcuts.ParseSettingValue("{\"settings\":[]}", "shortcut_mode"));
        Assert.Null(HexShortcuts.ParseSettingValue("", "shortcut_mode"));
    }
}
