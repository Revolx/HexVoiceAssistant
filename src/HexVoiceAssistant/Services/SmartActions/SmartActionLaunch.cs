namespace HexVoiceAssistant;

/// <summary>
/// Launch-first helper for the 0.44 "open APP and ..." phrasing. When the user literally asked to open a supported
/// app and it is not running, the UI may open it with the same normal app-launch path as the "open OP Auto Clicker"
/// command, wait briefly for its window to become readable, and only then read/confirm/apply the setting. Opening an
/// app is never clicking: nothing is pressed, typed, or started clicking. Only OP Auto Clicker can be opened this way;
/// Hex Voice Assistant is already running when it handles the request.
/// Pure orchestration with injected delegates so the wait/open behaviour is unit-testable.
/// </summary>
public static class SmartActionLaunch
{
    public const string OpAutoClickerStartMenuName = "OP Auto Clicker";
    public const int DefaultWaitMilliseconds = 5000;
    public const int DefaultPollMilliseconds = 250;

    /// <summary>Failure shown when the app the user asked to open still isn't available; nothing was changed.</summary>
    public const string CouldNotOpenMessage = "Couldn't open OP Auto Clicker. Check that it's installed and try again — nothing was changed.";

    /// <summary>The existing refusal when the app is closed and the instruction did not ask to open it.</summary>
    public const string OpNotOpenMessage = "OP Auto Clicker isn't open. Open OP Auto Clicker and try again — app actions never click anything or start clicking.";

    // Harness-only seams: the in-memory OP fake can be seeded as closed and marked open by a fake launch, so the
    // launch-first flow is exercised end to end without touching the real OP Auto Clicker or the real Start Menu.
    public const string FakeClosedVariable = "HEXVOICE_E2E_SMART_OP_CLOSED";
    public const string FakeLaunchVariable = "HEXVOICE_E2E_SMART_OP_LAUNCH";

    /// <summary>
    /// True only for a parsed "open APP and ..." request that targets OP Auto Clicker while it is not running.
    /// Bare open commands, in-app phrases and NotSmart results never reach this path.
    /// </summary>
    public static bool ShouldOpen(SmartParseResult? parsed, bool appIsRunning) =>
        !appIsRunning &&
        parsed is { OpensApp: true, Status: SmartParseStatus.Parsed } &&
        string.Equals(parsed.AppId, SmartActionCatalog.OpAutoClickerAppId, StringComparison.Ordinal);

    /// <summary>Polls <paramref name="isReady"/> until it is true or the timeout expires. Never throws except on cancellation.</summary>
    public static async Task<bool> WaitForAsync(
        Func<bool> isReady,
        int timeoutMilliseconds = DefaultWaitMilliseconds,
        int pollMilliseconds = DefaultPollMilliseconds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(isReady);
        if (isReady()) return true;
        var deadline = Environment.TickCount64 + Math.Max(0, timeoutMilliseconds);
        do
        {
            await Task.Delay(Math.Max(1, pollMilliseconds), cancellationToken).ConfigureAwait(false);
            if (isReady()) return true;
        } while (Environment.TickCount64 < deadline);
        return isReady();
    }
}
