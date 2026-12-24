namespace HexVoiceAssistant;

/// <summary>
/// Constants and normalization helpers for hands-free (open mic, wake phrase, silence) settings.
/// Kept independent of the voice policy so settings can be loaded, normalized, and tested on their own.
/// </summary>
public static class HandsFreeSettings
{
    public const string PushToTalk = "PushToTalk";
    public const string OpenMic = "OpenMic";
    public const string ConsentVersion = "1";
    public const string DefaultWakePhrase = "hey computer";
    public const string DefaultStopPhrase = "stop listening";

    // Auto-endpoint: how long hands-free waits after speech stops before finishing the current command. The
    // default is 1250 ms since 0.47.0 (500 ms in 0.25.0-0.46.x; 750 ms in 0.24.x); the slider lets people who
    // get cut off raise it up to 10 s. SettingsStore migrates the old defaults for profiles that predate each
    // change: 750 ms -> 500 ms for profiles older than 0.25.0, then the 500 ms default -> 1250 ms for profiles
    // older than 0.47.0 (a 0.24 profile with 750 ms chains through 500 ms to 1250 ms in one load).
    public const int MinSilenceGraceMilliseconds = 250;
    public const int MaxSilenceGraceMilliseconds = 10000;
    public const int DefaultSilenceGraceMilliseconds = 1250;
    public const int SilenceGraceStepMilliseconds = 250;
    /// <summary>The 0.25.0-0.46.x default (500 ms); migrated to 1250 ms for profiles older than 0.47.0.</summary>
    public const int PreviousDefaultSilenceGraceMilliseconds = 500;
    /// <summary>The 0.24.x default (750 ms); migrated to 500 ms for profiles older than 0.25.0.</summary>
    public const int LegacyDefaultSilenceGraceMilliseconds = 750;

    public static string NormalizeMode(string? mode) =>
        string.Equals(mode?.Trim(), OpenMic, StringComparison.OrdinalIgnoreCase) ? OpenMic : PushToTalk;

    public static string NormalizeWakePhrase(string? phrase)
    {
        var collapsed = CollapseWhitespace(phrase);
        // A phrase with no letters or digits cannot be matched after normalization
        // (for example "..."), so fall back to the default instead of throwing later.
        return VoiceCommandText.Normalize(collapsed).Length == 0 ? DefaultWakePhrase : collapsed;
    }

    public static string NormalizeStopPhrase(string? phrase)
    {
        var collapsed = CollapseWhitespace(phrase);
        return VoiceCommandText.Normalize(collapsed).Length == 0 ? string.Empty : collapsed;
    }

    /// <summary>Clamps to 250-10000 ms and snaps to the 250 ms slider step (min + n * step).</summary>
    public static int NormalizeSilenceGrace(int milliseconds)
    {
        var clamped = Math.Clamp(milliseconds, MinSilenceGraceMilliseconds, MaxSilenceGraceMilliseconds);
        var steps = (int)Math.Round((clamped - MinSilenceGraceMilliseconds) / (double)SilenceGraceStepMilliseconds, MidpointRounding.AwayFromZero);
        return Math.Clamp(MinSilenceGraceMilliseconds + (steps * SilenceGraceStepMilliseconds), MinSilenceGraceMilliseconds, MaxSilenceGraceMilliseconds);
    }

    /// <summary>Formats a silence-grace value for UI copy, for example "0.75 s", "1.5 s" or "7 s".</summary>
    public static string FormatSilenceGrace(int milliseconds)
    {
        var normalized = NormalizeSilenceGrace(milliseconds);
        return (normalized / 1000.0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " s";
    }

    /// <summary>
    /// Returns true when a wake phrase is a single short word (for example "test" or "hey"). Such phrases are
    /// easily matched by ordinary speech; a distinctive two-word phrase is safer. Purely advisory: saving is
    /// never blocked.
    /// </summary>
    public static bool IsRiskyWakePhrase(string? phrase)
    {
        var normalized = VoiceCommandText.Normalize(phrase);
        if (normalized.Length == 0) return false;
        var words = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length == 1 && normalized.Length <= 8;
    }

    /// <summary>The themed tip shown under the wake-phrase field for a risky phrase, or null when the phrase is fine.</summary>
    public static string? WakePhraseTip(string? phrase)
    {
        if (!IsRiskyWakePhrase(phrase)) return null;
        var display = CollapseWhitespace(phrase).Trim();
        return "Tip: a short one-word wake phrase like \"" + display + "\" can be matched by ordinary speech; a distinctive two-word phrase works best.";
    }

    public static bool IsConsentCurrent(AppSettings settings) =>
        string.Equals(settings.HandsFreeConsentVersion, ConsentVersion, StringComparison.Ordinal);

    public static bool IsOpenMic(AppSettings settings) =>
        NormalizeMode(settings.ActivationMode) == OpenMic;

    public static void AcceptConsent(AppSettings settings)
    {
        settings.HandsFreeConsentVersion = ConsentVersion;
        settings.HandsFreeConsentAcceptedAtUtc = DateTimeOffset.UtcNow;
    }

    public static void ClearConsent(AppSettings settings)
    {
        settings.HandsFreeConsentVersion = null;
        settings.HandsFreeConsentAcceptedAtUtc = null;
    }

    private static string CollapseWhitespace(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        return string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
