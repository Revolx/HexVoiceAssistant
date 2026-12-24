namespace HexVoiceAssistant;

/// <summary>
/// Pure gating policy for Smart local actions (0.42 beta). The only switch is the persisted
/// <see cref="AppSettings.SmartActionsEnabled"/> flag (default off); it is FREE for now and deliberately has no
/// Pro entitlement check (the Store add-on is not purchasable yet). Keeping the decision here lets unit tests
/// pin the default-off and "only smart-looking phrases are intercepted" behaviour without the UI.
/// </summary>
public static class SmartActionPolicy
{
    public const string FeatureName = "Smart local actions (beta)";
    public const string BetaCopy = "Beta — free for now. On-device intent parser; no cloud.";

    /// <summary>True only when the user has turned Smart local actions on. Default is false.</summary>
    public static bool IsEnabled(AppSettings? settings) => settings is { SmartActionsEnabled: true };

    /// <summary>
    /// True when an already-parsed phrase must be handled by the smart-action path. Normal phrases
    /// (NotSmart) always continue down the existing voice-command pipeline, even when the toggle is on.
    /// </summary>
    public static bool ShouldHandle(AppSettings? settings, SmartParseResult? parsed) =>
        IsEnabled(settings) && parsed is not null && parsed.Status != SmartParseStatus.NotSmart;
}
