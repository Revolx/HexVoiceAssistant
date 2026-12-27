namespace HexVoiceAssistant;

/// <summary>
/// 0.55: pure timing / verification rules for restoring the main window from the tray flyout. Kept separate from
/// MainForm so the settle delay, retry limits and the "is the window really back?" decision can be unit tested
/// without a live window. The live path (MainForm.Actions.cs) only reads these constants and decisions.
/// </summary>
internal static class TrayRestorePolicy
{
    /// <summary>Delay after a flyout action was requested before touching the main window. The flyout has hidden by
    /// then; the extra time lets the activation change caused by hiding it settle so it cannot undo our Activate().</summary>
    public const int FlyoutSettleDelayMs = 160;

    /// <summary>Delay before re-checking the window after a failed verification / another activation attempt.</summary>
    public const int VerifyRetryDelayMs = 90;

    /// <summary>Total show/activate attempts (first try + retries) before giving up and logging.</summary>
    public const int MaxVerifyAttempts = 3;

    /// <summary>Maximum extra settle intervals to wait while the flyout is still visible before showing anyway.</summary>
    public const int MaxFlyoutWaitTicks = 6;

    public enum TrayRestoreDecision
    {
        /// <summary>Visible, restored, on the taskbar and (outside quiet tests) foreground: nothing left to do.</summary>
        Satisfied,
        /// <summary>Window is shown and in the right state, but another window still owns the foreground: re-activate.</summary>
        RetryForeground,
        /// <summary>Not visible / still minimized / wrong state: show and restore again.</summary>
        RetryShow,
        /// <summary>Attempt limit reached: log the verification result and stop retrying (the window is still usable).</summary>
        GiveUp,
    }

    /// <summary>What the UI thread observed after one show/activate attempt. <paramref name="Attempt"/> is 1-based.</summary>
    public readonly record struct TrayRestoreSnapshot(
        bool Visible,
        bool Minimized,
        bool WindowVisible,
        bool Foreground,
        bool DesiredState,
        bool TaskbarButton,
        bool Quiet,
        int Attempt);

    public static bool IsSatisfied(in TrayRestoreSnapshot snapshot) =>
        snapshot.Visible && !snapshot.Minimized && snapshot.WindowVisible && snapshot.DesiredState
        && (snapshot.Quiet || (snapshot.Foreground && snapshot.TaskbarButton));

    public static TrayRestoreDecision Evaluate(in TrayRestoreSnapshot snapshot)
    {
        if (IsSatisfied(snapshot)) return TrayRestoreDecision.Satisfied;
        if (snapshot.Attempt >= MaxVerifyAttempts) return TrayRestoreDecision.GiveUp;
        // Shown and in the right state, only the foreground/taskbar bit is off: another activation pass can fix that
        // without showing or restoring the window again. Anything else means the show/restore itself did not take.
        if (snapshot.Visible && !snapshot.Minimized && snapshot.WindowVisible && snapshot.DesiredState)
            return TrayRestoreDecision.RetryForeground;
        return TrayRestoreDecision.RetryShow;
    }

    /// <summary>True while the still-visible flyout blocks the restore and we have settle waits left.</summary>
    public static bool WaitForFlyoutHidden(bool flyoutVisible, int waitsSoFar) =>
        flyoutVisible && waitsSoFar < MaxFlyoutWaitTicks;

    /// <summary>Stable one-line verification fields for the SHOW_FROM_TRAY_VERIFY / SHOW_FROM_TRAY_RETRY logs.</summary>
    public static string Describe(in TrayRestoreSnapshot snapshot) =>
        "visible=" + snapshot.Visible
        + "; minimized=" + snapshot.Minimized
        + "; windowVisible=" + snapshot.WindowVisible
        + "; foreground=" + snapshot.Foreground
        + "; desiredState=" + snapshot.DesiredState
        + "; taskbar=" + snapshot.TaskbarButton
        + "; quiet=" + snapshot.Quiet
        + "; attempt=" + snapshot.Attempt;
}
