using Xunit;

namespace HexVoiceAssistant.Tests.Ui;

/// <summary>
/// 0.55: pure rules behind the tray-flyout settle delay and the ShowFromTray verification/retry loop. The live window
/// path is covered by tests/ui/harnesses/tray_flyout_run.ps1; these tests pin the decisions without a live window.
/// </summary>
public sealed class TrayRestorePolicyTests
{
    private static TrayRestorePolicy.TrayRestoreSnapshot Snapshot(
        bool visible = true,
        bool minimized = false,
        bool windowVisible = true,
        bool foreground = true,
        bool desiredState = true,
        bool taskbar = true,
        bool quiet = false,
        int attempt = 1) =>
        new(visible, minimized, windowVisible, foreground, desiredState, taskbar, quiet, attempt);

    [Fact]
    public void Satisfied_RequiresVisibleRestoredWindowWithTaskbarAndForeground()
    {
        Assert.True(TrayRestorePolicy.IsSatisfied(Snapshot()));
        Assert.Equal(TrayRestorePolicy.TrayRestoreDecision.Satisfied, TrayRestorePolicy.Evaluate(Snapshot()));

        // Each missing piece of evidence must prevent "satisfied" so the retry loop can act on it.
        Assert.False(TrayRestorePolicy.IsSatisfied(Snapshot(visible: false)));
        Assert.False(TrayRestorePolicy.IsSatisfied(Snapshot(minimized: true)));
        Assert.False(TrayRestorePolicy.IsSatisfied(Snapshot(windowVisible: false)));
        Assert.False(TrayRestorePolicy.IsSatisfied(Snapshot(foreground: false)));
        Assert.False(TrayRestorePolicy.IsSatisfied(Snapshot(desiredState: false)));
        Assert.False(TrayRestorePolicy.IsSatisfied(Snapshot(taskbar: false)));
    }

    [Fact]
    public void QuietRestore_NeverRequiresForegroundOrTaskbar_ButStillRequiresTheWindowToBeShown()
    {
        // Quiet harness windows stay off-screen and cannot become foreground; their restore is verified on visibility,
        // restored state and window state only.
        var quiet = Snapshot(foreground: false, taskbar: false, quiet: true);
        Assert.True(TrayRestorePolicy.IsSatisfied(quiet));
        Assert.Equal(TrayRestorePolicy.TrayRestoreDecision.Satisfied, TrayRestorePolicy.Evaluate(quiet));

        Assert.Equal(TrayRestorePolicy.TrayRestoreDecision.RetryShow, TrayRestorePolicy.Evaluate(Snapshot(visible: false, foreground: false, taskbar: false, quiet: true)));
        Assert.Equal(TrayRestorePolicy.TrayRestoreDecision.RetryShow, TrayRestorePolicy.Evaluate(Snapshot(minimized: true, foreground: false, taskbar: false, quiet: true)));
        Assert.Equal(TrayRestorePolicy.TrayRestoreDecision.RetryShow, TrayRestorePolicy.Evaluate(Snapshot(desiredState: false, foreground: false, taskbar: false, quiet: true)));
    }

    [Fact]
    public void ShownButNotForegroundOrTaskbar_RetriesActivationWithoutReShowing()
    {
        Assert.Equal(TrayRestorePolicy.TrayRestoreDecision.RetryForeground, TrayRestorePolicy.Evaluate(Snapshot(foreground: false)));
        Assert.Equal(TrayRestorePolicy.TrayRestoreDecision.RetryForeground, TrayRestorePolicy.Evaluate(Snapshot(taskbar: false)));
        Assert.Equal(TrayRestorePolicy.TrayRestoreDecision.RetryForeground, TrayRestorePolicy.Evaluate(Snapshot(foreground: false, attempt: 2)));
    }

    [Fact]
    public void HiddenMinimizedOrWrongState_RetriesTheFullShow()
    {
        Assert.Equal(TrayRestorePolicy.TrayRestoreDecision.RetryShow, TrayRestorePolicy.Evaluate(Snapshot(visible: false)));
        Assert.Equal(TrayRestorePolicy.TrayRestoreDecision.RetryShow, TrayRestorePolicy.Evaluate(Snapshot(minimized: true)));
        Assert.Equal(TrayRestorePolicy.TrayRestoreDecision.RetryShow, TrayRestorePolicy.Evaluate(Snapshot(windowVisible: false)));
        Assert.Equal(TrayRestorePolicy.TrayRestoreDecision.RetryShow, TrayRestorePolicy.Evaluate(Snapshot(desiredState: false)));
    }

    [Fact]
    public void AttemptLimit_StopsAfterMaxAttempts_ButSatisfiedAlwaysWins()
    {
        Assert.Equal(TrayRestorePolicy.TrayRestoreDecision.RetryShow, TrayRestorePolicy.Evaluate(Snapshot(visible: false, attempt: 1)));
        Assert.Equal(TrayRestorePolicy.TrayRestoreDecision.RetryShow, TrayRestorePolicy.Evaluate(Snapshot(visible: false, attempt: TrayRestorePolicy.MaxVerifyAttempts - 1)));
        Assert.Equal(TrayRestorePolicy.TrayRestoreDecision.GiveUp, TrayRestorePolicy.Evaluate(Snapshot(visible: false, attempt: TrayRestorePolicy.MaxVerifyAttempts)));
        Assert.Equal(TrayRestorePolicy.TrayRestoreDecision.GiveUp, TrayRestorePolicy.Evaluate(Snapshot(foreground: false, attempt: TrayRestorePolicy.MaxVerifyAttempts)));
        Assert.Equal(TrayRestorePolicy.TrayRestoreDecision.GiveUp, TrayRestorePolicy.Evaluate(Snapshot(minimized: true, attempt: TrayRestorePolicy.MaxVerifyAttempts + 5)));
        Assert.Equal(TrayRestorePolicy.TrayRestoreDecision.Satisfied, TrayRestorePolicy.Evaluate(Snapshot(attempt: TrayRestorePolicy.MaxVerifyAttempts)));
    }

    [Fact]
    public void TimingConstants_KeepTheSettleDelayInTheShortWindowAndLeaveRoomForRetries()
    {
        // 0.55: wait a short moment (120-200 ms) for the closing flyout's activation change to settle before restoring.
        Assert.InRange(TrayRestorePolicy.FlyoutSettleDelayMs, 120, 200);
        Assert.InRange(TrayRestorePolicy.VerifyRetryDelayMs, 40, 200);
        Assert.InRange(TrayRestorePolicy.MaxVerifyAttempts, 2, 5);
        Assert.InRange(TrayRestorePolicy.MaxFlyoutWaitTicks, 2, 10);
        // The retry loop plus settle wait must fit well inside the tray harness' 10 s log waits.
        Assert.True(TrayRestorePolicy.FlyoutSettleDelayMs + (TrayRestorePolicy.MaxVerifyAttempts - 1) * TrayRestorePolicy.VerifyRetryDelayMs < 2000);
    }

    [Fact]
    public void WaitForFlyoutHidden_WaitsWhileVisibleUpToTheLimit_ThenProceeds()
    {
        Assert.True(TrayRestorePolicy.WaitForFlyoutHidden(flyoutVisible: true, waitsSoFar: 0));
        Assert.True(TrayRestorePolicy.WaitForFlyoutHidden(flyoutVisible: true, waitsSoFar: TrayRestorePolicy.MaxFlyoutWaitTicks - 1));
        Assert.False(TrayRestorePolicy.WaitForFlyoutHidden(flyoutVisible: true, waitsSoFar: TrayRestorePolicy.MaxFlyoutWaitTicks));
        Assert.False(TrayRestorePolicy.WaitForFlyoutHidden(flyoutVisible: true, waitsSoFar: TrayRestorePolicy.MaxFlyoutWaitTicks + 3));
        Assert.False(TrayRestorePolicy.WaitForFlyoutHidden(flyoutVisible: false, waitsSoFar: 0));
    }

    [Fact]
    public void Describe_IsAStableSingleLineOfVerificationFields()
    {
        var text = TrayRestorePolicy.Describe(Snapshot(foreground: false, taskbar: false, quiet: false, attempt: 2, minimized: true, desiredState: false));
        Assert.DoesNotContain("\n", text);
        Assert.Contains("visible=True", text);
        Assert.Contains("minimized=True", text);
        Assert.Contains("windowVisible=True", text);
        Assert.Contains("foreground=False", text);
        Assert.Contains("desiredState=False", text);
        Assert.Contains("taskbar=False", text);
        Assert.Contains("quiet=False", text);
        Assert.Contains("attempt=2", text);
    }
}
