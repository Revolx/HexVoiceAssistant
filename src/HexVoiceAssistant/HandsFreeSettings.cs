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
    public const int MinSilenceGraceSeconds = 3;
    public const int MaxSilenceGraceSeconds = 10;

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

    public static int NormalizeSilenceGrace(int seconds) =>
        Math.Clamp(seconds, MinSilenceGraceSeconds, MaxSilenceGraceSeconds);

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
