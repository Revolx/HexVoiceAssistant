namespace HexVoiceAssistant;

/// <summary>
/// 0.43 Pro-gated built-in voice features. Pure (no UI, no entitlement lookup) so the gated set can be
/// unit-tested exhaustively. The service checks <see cref="ProEntitlement.IsPro"/> and blocks a gated
/// command before it is executed or confirmed; everything not listed here keeps its 0.42 free behaviour.
///   - screenshots by voice: Take a screenshot / Screenshot in N seconds / cancel / all monitors / clipboard / ShareX
///   - window control by voice: maximize, restore, snap, move to monitor, center, pin/unpin on top
///   - brightness control by voice: brightness up/down/set/status
///   - screen reading (OCR): read this screen / what's on my screen / copy text from this screen
/// App actions (user-facing name since 0.44; internal SmartAction* names kept) are handled separately by the
/// service (they are a Pro feature too, but not a <see cref="SystemCommandKind"/>).
/// </summary>
internal static class ProFeaturePolicy
{
    public const string ScreenshotsFeatureLabel = "screenshots by voice";
    public const string WindowControlFeatureLabel = "window control by voice";
    public const string BrightnessFeatureLabel = "brightness control by voice";
    public const string ScreenReadFeatureLabel = "screen reading (OCR)";
    public const string SmartActionsFeatureLabel = "app actions";
    public const string CustomThemeFeatureLabel = "custom colour themes";

    /// <summary>Where a blocked user goes to unlock Pro (purchase or redeem a code).</summary>
    public const string ProPageHint = "Unlock Pro on the Pro page, or redeem a Pro code there.";

    /// <summary>Settings-card note shown while App actions is locked for a free user.</summary>
    public const string SmartActionsCardNote = "App actions is a Pro feature. Unlock Pro or redeem a Pro code on the Pro page.";

    /// <summary>Appearance-card note shown while the Custom theme/colour editor is locked for a free user.</summary>
    public const string CustomThemeCardNote = "Custom colours are a Pro feature. Unlock Pro or redeem a Pro code on the Pro page.";

    /// <summary>Short Activity/log marker for a blocked Custom-theme attempt (never the word PRO_GATE, which is voice gates).</summary>
    public const string CustomThemeGateLog = "THEME_GATE: custom colour themes require Pro";

    /// <summary>
    /// True when the built-in system command is Pro-only, with the plain-language feature label used in
    /// the upsell. Every other <see cref="SystemCommandKind"/> is free (media, volume, power, lock, apps,
    /// system readouts, timers, calculator and web search).
    /// </summary>
    public static bool TryGetProOnlyFeature(SystemCommandKind kind, out string featureLabel)
    {
        switch (kind)
        {
            case SystemCommandKind.Screenshot:
            case SystemCommandKind.ScreenshotScheduled:
            case SystemCommandKind.ScreenshotCancel:
            case SystemCommandKind.ScreenshotAllMonitors:
            case SystemCommandKind.ScreenshotClipboard:
            case SystemCommandKind.ScreenshotShareX:
                featureLabel = ScreenshotsFeatureLabel;
                return true;
            case SystemCommandKind.WindowMaximize:
            case SystemCommandKind.WindowRestore:
            case SystemCommandKind.WindowSnapLeft:
            case SystemCommandKind.WindowSnapRight:
            case SystemCommandKind.WindowMoveNextMonitor:
            case SystemCommandKind.WindowMovePreviousMonitor:
            case SystemCommandKind.WindowMoveMonitor:
            case SystemCommandKind.WindowCenter:
            case SystemCommandKind.WindowTopmostOn:
            case SystemCommandKind.WindowTopmostOff:
                featureLabel = WindowControlFeatureLabel;
                return true;
            case SystemCommandKind.BrightnessUp:
            case SystemCommandKind.BrightnessDown:
            case SystemCommandKind.BrightnessSet:
            case SystemCommandKind.BrightnessStatus:
                featureLabel = BrightnessFeatureLabel;
                return true;
            case SystemCommandKind.ScreenRead:
            case SystemCommandKind.ScreenReadCopy:
                featureLabel = ScreenReadFeatureLabel;
                return true;
            default:
                featureLabel = string.Empty;
                return false;
        }
    }

    /// <summary>Convenience predicate for callers that only need to know whether the kind is gated.</summary>
    public static bool IsProOnly(SystemCommandKind kind) => TryGetProOnlyFeature(kind, out _);

    /// <summary>The single upsell sentence the service notifies when a Pro feature is blocked.</summary>
    public static string GateMessage(string featureLabel) =>
        "That's a Pro feature: " + featureLabel + ". " + ProPageHint;

    /// <summary>Short Activity-history result shown for a blocked Pro feature (the detail carries the hint).</summary>
    public static string GateResult(string featureLabel) => "Pro feature: " + featureLabel;

    /// <summary>Upsell for App actions when it is still enabled from an earlier Pro period but Pro has lapsed.</summary>
    public static string SmartActionsGateMessage => GateMessage(SmartActionsFeatureLabel);

    /// <summary>Upsell used when a free user tries to select Custom or edit its colours.</summary>
    public static string CustomThemeGateMessage => GateMessage(CustomThemeFeatureLabel);
}
