namespace HexVoiceAssistant;

/// <summary>
/// Pure gating policy for App actions (0.44 user-facing name; internal SmartAction* names kept for compatibility).
/// The persisted <see cref="AppSettings.SmartActionsEnabled"/> flag (default off) decides whether a smart-looking
/// phrase is intercepted at all; the Pro entitlement is checked separately by the service (and the Settings card)
/// so the flag set during an earlier Pro period can stay saved while a free user gets the Pro upsell instead of a
/// change. Keeping the decision here lets unit tests pin the default-off and "only smart-looking phrases are
/// intercepted" behaviour without the UI.
/// </summary>
public static class SmartActionPolicy
{
    public const string FeatureName = "App actions (beta)";
    public const string ProCopy = "Pro feature — on-device intent parser; no cloud.";

    /// <summary>True only when the user has turned App actions on. Default is false.</summary>
    public static bool IsEnabled(AppSettings? settings) => settings is { SmartActionsEnabled: true };

    /// <summary>
    /// True when an already-parsed phrase must be handled by the smart-action path. Normal phrases
    /// (NotSmart) always continue down the existing voice-command pipeline, even when the toggle is on.
    /// </summary>
    public static bool ShouldHandle(AppSettings? settings, SmartParseResult? parsed) =>
        IsEnabled(settings) && parsed is not null && parsed.Status != SmartParseStatus.NotSmart;
}
