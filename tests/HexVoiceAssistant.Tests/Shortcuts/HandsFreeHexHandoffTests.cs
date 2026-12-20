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
        public readonly TaskCompletionSource StartEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<HexRunResult> StartAsync(CancellationToken cancellationToken)
        {
            StartCalls++;
            Calls.Add("start");
            StartEntered.TrySetResult();
            return Task.FromResult(StartResult);
        }

        public Task<HexRunResult> StopAsync(CancellationToken cancellationToken)
        {
            StopCalls++;
            Calls.Add("stop");
            return Task.FromResult(StopResult);
        }

        public Task<HexRunResult> CancelAsync(CancellationToken cancellationToken)
        {
            CancelCalls++;
            Calls.Add("cancel");
            return Task.FromResult(new HexRunResult(0, string.Empty, string.Empty, false));
        }

        public Task<bool> WaitUntilIdleAsync(TimeSpan timeout, CancellationToken cancellationToken)
        {
            IdleCalls++;
            Calls.Add("wait");
            return Task.FromResult(IdleResult);
        }
    }

    private sealed class Harness : IDisposable
    {
        public readonly FakeActions Actions = new();
        public readonly HandsFreeHexShortcutListener Listener;
        public readonly List<string> Logs = new();
        public readonly List<string> Notifications = new();
        public readonly List<AssistantStatus> Statuses = new();
        public int ShowHudCalls;
        public int HideHudCalls;
        public readonly HandsFreeHexHandoff Handoff;

        public Harness(string binding, HexShortcutMode mode)
        {
            var parsed = Binding(binding);
            Listener = new HandsFreeHexShortcutListener(parsed, mode, installHook: false);
            Handoff = new HandsFreeHexHandoff(
                Actions,
                Listener,
                parsed.Display,
                _ => { ShowHudCalls++; return Task.CompletedTask; },
                _ => { HideHudCalls++; return Task.CompletedTask; },
                (state, message) => Statuses.Add(new AssistantStatus(state, message)),
                Notifications.Add,
                Logs.Add,
                Logs.Add);
        }

        public void Dispose() => Listener.Dispose();
    }

    private static async Task ArmAndConsumeStartAsync(Harness h, CancellationToken token)
    {
        var decision = h.Listener.ProcessKey(LAlt, true);
        Assert.Equal(HexShortcutTrigger.Start, decision.Trigger);
        Assert.Equal(HexShortcutTrigger.Start, await h.Listener.WaitForTriggerAsync(token));
    }

    [Fact]
    public async Task Hold_Handoff_ShowsHud_StartsHex_WaitsForRelease_Stops_WaitsIdle_HidesHud_AndResumes()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmAndConsumeStartAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(run.IsCompleted); // waiting for the physical release

        Assert.Equal(HexShortcutTrigger.Stop, h.Listener.ProcessKey(LAlt, false).Trigger);
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(5)));
        h.Listener.CompleteHandoff();

        Assert.Equal(1, h.Actions.StartCalls);
        Assert.Equal(1, h.Actions.StopCalls);
        Assert.Equal(0, h.Actions.CancelCalls);
        Assert.Equal(new[] { "wait", "start", "stop", "wait" }, h.Actions.Calls.ToArray());
        Assert.Equal(1, h.ShowHudCalls); // Hex's own HUD is restored before Hex records
        Assert.Equal(1, h.HideHudCalls); // ... and hidden again before hands-free resumes
        Assert.Empty(h.Notifications);
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_STARTED: mode=hold; binding=Left Alt");
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_STOPPED: mode=hold; reason=hold-release");
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_RESUMED: mode=hold");
        Assert.DoesNotContain(h.Logs, line => line.Contains("HEX_SHORTCUT_HANDOFF_FAILED", StringComparison.Ordinal));
        // The app's own speech bubble stays hidden: every handoff status is Listening, never Recording/Processing.
        Assert.NotEmpty(h.Statuses);
        Assert.All(h.Statuses, status => Assert.Equal(AssistantState.Listening, status.State));
    }

    [Fact]
    public async Task Toggle_Handoff_StopsOnTheNextPress_NotOnRelease()
    {
        using var h = new Harness("left-option", HexShortcutMode.Toggle);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmAndConsumeStartAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        h.Listener.ProcessKey(LAlt, false); // release: nothing happens in toggle mode
        await Task.Delay(120);
        Assert.False(run.IsCompleted);

        Assert.Equal(HexShortcutTrigger.Stop, h.Listener.ProcessKey(LAlt, true).Trigger);
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(5)));
        h.Listener.ProcessKey(LAlt, false);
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

        Assert.False(h.Listener.ProcessKey(LCtrl, true).Swallow);
        Assert.False(h.Listener.ProcessKey(LShift, true).Swallow);
        Assert.Equal(HexShortcutTrigger.Start, h.Listener.ProcessKey(Space, true).Trigger);
        Assert.Equal(HexShortcutTrigger.Start, await h.Listener.WaitForTriggerAsync(cts.Token));

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(h.Listener.ProcessKey(Space, false).Swallow);
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(h.Listener.ProcessKey(LShift, false).Swallow);
        Assert.False(h.Listener.ProcessKey(LCtrl, false).Swallow);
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
        using var h = new Harness("left-option", HexShortcutMode.Hold);
        h.Actions.StartResult = new HexRunResult(1, "busy", "Hex is busy", false);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmAndConsumeStartAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(10)));
        h.Listener.ProcessKey(LAlt, false); // release after the failed start
        h.Listener.CompleteHandoff();

        Assert.Equal(3, h.Actions.StartCalls); // retried the busy start
        Assert.Equal(0, h.Actions.StopCalls);
        Assert.Equal(1, h.HideHudCalls); // HUD re-hidden before hands-free resumes
        Assert.Contains(h.Logs, line => line.StartsWith("HEX_SHORTCUT_HANDOFF_FAILED: stage=start; mode=hold; detail=", StringComparison.Ordinal));
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_RESUMED: mode=hold");
        Assert.Contains(h.Notifications, message => message.Contains("Hex dictation could not start", StringComparison.Ordinal));
        Assert.All(h.Statuses, status => Assert.Equal(AssistantState.Listening, status.State));

        // Re-armed: the next press starts a new handoff.
        Assert.Equal(HexShortcutTrigger.Start, h.Listener.ProcessKey(LAlt, true).Trigger);
        Assert.Equal(HexShortcutTrigger.Start, await h.Listener.WaitForTriggerAsync(cts.Token));
    }

    [Fact]
    public async Task StartFailureWithReleaseBeforeCompletion_DropsStaleStopTriggerOnReArm()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold);
        h.Actions.StartResult = new HexRunResult(1, "busy", "Hex is busy", false);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmAndConsumeStartAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        // The user already let go while the start was failing: this queues a Stop trigger nobody consumes.
        h.Listener.ProcessKey(LAlt, false);
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(10)));
        h.Listener.CompleteHandoff(); // must drop the stale Stop trigger

        h.Listener.ProcessKey(LAlt, true);
        Assert.Equal(HexShortcutTrigger.Start, await h.Listener.WaitForTriggerAsync(cts.Token));
    }

    [Fact]
    public async Task StopFailure_LogsFailed_Notifies_CancelsHex_AndStillResumes()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold);
        h.Actions.StopResult = new HexRunResult(1, string.Empty, "stop refused", false);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmAndConsumeStartAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        h.Listener.ProcessKey(LAlt, false);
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
    public async Task WaitIdleTimeout_LogsFailed_Notifies_AndStillResumes()
    {
        using var h = new Harness("left-option", HexShortcutMode.Hold);
        h.Actions.IdleResult = false;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await ArmAndConsumeStartAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        h.Listener.ProcessKey(LAlt, false);
        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(5)));
        h.Listener.CompleteHandoff();

        Assert.True(h.Actions.IdleCalls >= 2); // pre-start idle wait + post-stop wait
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
        await ArmAndConsumeStartAsync(h, cts.Token);

        var run = h.Handoff.RunAsync(cts.Token);
        await h.Actions.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cts.Cancel();

        Assert.False(await run.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(1, h.Actions.CancelCalls);
        Assert.Equal(0, h.Actions.StopCalls);
        Assert.Equal(0, h.HideHudCalls); // did not re-hide Hex's HUD for a resume
        Assert.Equal(2, h.ShowHudCalls); // initial restore + restore in the cancellation path
        Assert.Contains(h.Logs, line => line == "HEX_SHORTCUT_HANDOFF_CANCELLED: reason=assistant-stop; mode=hold");
        Assert.DoesNotContain(h.Logs, line => line.Contains("HEX_SHORTCUT_HANDOFF_RESUMED", StringComparison.Ordinal));
        Assert.Empty(h.Notifications);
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
