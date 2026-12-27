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

    // 0.48 wake sensitivity. "strict" (default for settings/new installs) = exact phrase only (case/punctuation/
    // spacing-insensitive, whole-word, optional attention lead-ins). 0.54 adds natural attention-word variants:
    // when the wake starts with an attention word ("hey computer"), another attention word before the same core
    // phrase ("okay computer") also wakes, with the core still exact in strict. "balanced" = the old fuzzy near-homophone
    // tolerance (1 edit for 3-5 letters, 2 edits for 6+, doubled-letter squeeze) but no short-wake prefix family.
    // "broad" = old fuzzy tolerance plus the 0.45 prefix family (words that start with a short wake, up to 5 added
    // letters). Direct HandsFreeOptions callers keep the legacy Broad default; the persisted setting defaults to Strict.
    public const string WakeSensitivityStrict = "strict";
    public const string WakeSensitivityBalanced = "balanced";
    public const string WakeSensitivityBroad = "broad";
    public const string DefaultWakeSensitivity = WakeSensitivityStrict;
    public const string LegacyWakeSensitivity = WakeSensitivityBroad;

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

    /// <summary>
    /// Normalizes the persisted 0.48 wake-sensitivity setting: "balanced" and "broad" (case/space insensitive)
    /// are kept; missing, empty or unknown values fall back to the safe default <see cref="WakeSensitivityStrict"/>.
    /// </summary>
    public static string NormalizeWakeSensitivity(string? value)
    {
        var trimmed = value?.Trim();
        if (string.Equals(trimmed, WakeSensitivityBalanced, StringComparison.OrdinalIgnoreCase)) return WakeSensitivityBalanced;
        if (string.Equals(trimmed, WakeSensitivityBroad, StringComparison.OrdinalIgnoreCase)) return WakeSensitivityBroad;
        return WakeSensitivityStrict;
    }

    /// <summary>
    /// Normalizes a <see cref="HandsFreeOptions.WakeSensitivity"/> value for direct policy/runner callers: an omitted,
    /// empty or unknown value keeps the legacy Broad default so existing low-level code/tests keep their behaviour;
    /// only explicit "strict"/"balanced" narrows matching. Settings go through <see cref="NormalizeWakeSensitivity"/>.
    /// </summary>
    public static string NormalizeOptionWakeSensitivity(string? value)
    {
        var trimmed = value?.Trim();
        if (string.Equals(trimmed, WakeSensitivityStrict, StringComparison.OrdinalIgnoreCase)) return WakeSensitivityStrict;
        if (string.Equals(trimmed, WakeSensitivityBalanced, StringComparison.OrdinalIgnoreCase)) return WakeSensitivityBalanced;
        return WakeSensitivityBroad;
    }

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

    /// <summary>Display label for one "Wake matching" combo option (0.48).</summary>
    public static string WakeSensitivityOptionLabel(string? sensitivity) => NormalizeWakeSensitivity(sensitivity) switch
    {
        WakeSensitivityBalanced => "Balanced — allow close spellings",
        WakeSensitivityBroad => "Broad — allow look-alike words",
        _ => "Strict — exact phrase only (recommended)",
    };

    /// <summary>Short name for status/log copy: "Strict", "Balanced" or "Broad".</summary>
    public static string WakeSensitivityName(string? sensitivity) => NormalizeWakeSensitivity(sensitivity) switch
    {
        WakeSensitivityBalanced => "Balanced",
        WakeSensitivityBroad => "Broad",
        _ => "Strict",
    };

    /// <summary>
    /// Helper line under the "Wake matching" combo. Examples are built from the current wake phrase so the
    /// difference between Strict, Balanced and Broad is clear for whatever phrase is configured.
    /// </summary>
    public static string WakeSensitivityHint(string? wakePhrase, string? sensitivity)
    {
        var wake = CollapseWhitespace(wakePhrase).Trim();
        if (wake.Length == 0) wake = DefaultWakePhrase;
        var normalized = VoiceCommandText.Normalize(wake);
        var single = normalized.Length > 0 && normalized.IndexOf(' ') < 0;
        var leadIn = single ? " (or with a lead-in such as \"hey " + wake + "\")" : string.Empty;
        // 0.54: a wake phrase beginning with an attention word also accepts another attention word before the
        // same core phrase ("okay computer" for "hey computer"), so show that beside the configured phrase.
        var attentionVariant = AttentionVariantExample(normalized);
        var variants = attentionVariant is null ? string.Empty : " (or an attention-word variant such as \"" + attentionVariant + "\")";
        return NormalizeWakeSensitivity(sensitivity) switch
        {
            WakeSensitivityBalanced =>
                "Balanced: \"" + wake + "\"" + leadIn + variants + " wakes, plus close spellings with 1-2 letters different. Look-alike words that only start with it do not.",
            WakeSensitivityBroad =>
                "Broad: \"" + wake + "\"" + leadIn + variants + " wakes, plus close spellings and look-alike words that start with it.",
            _ => "Strict: only the exact phrase \"" + wake + "\"" + leadIn + variants + " wakes. Close spellings and look-alike words are ignored.",
        };
    }

    /// <summary>
    /// Example of a natural attention-word variant for an attention-leading wake ("okay computer" for
    /// "hey computer"), or null when the wake does not begin with an attention word plus a core phrase.
    /// </summary>
    private static string? AttentionVariantExample(string normalizedWake)
    {
        var words = normalizedWake.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2 || !HandsFreeWakeText.IsAttentionWord(words[0])) return null;
        var replacement = string.Equals(words[0], "hey", StringComparison.Ordinal) ? "okay" : "hey";
        return replacement + " " + string.Join(" ", words, 1, words.Length - 1);
    }

    /// <summary>
    /// The themed tip shown under the wake-phrase field for a risky phrase, or null when the phrase is fine.
    /// Since 0.48 the tip also reflects the wake-matching mode: Strict is on by default, while Balanced/Broad
    /// deliberately allow close spellings and are called out as easier to confuse for short one-word wakes.
    /// </summary>
    public static string? WakePhraseTip(string? phrase, string? wakeSensitivity = null)
    {
        if (!IsRiskyWakePhrase(phrase)) return null;
        var display = CollapseWhitespace(phrase).Trim();
        var mode = NormalizeWakeSensitivity(wakeSensitivity);
        return mode == WakeSensitivityStrict
            ? "Short wake phrases like \"" + display + "\" are easy to confuse; Strict is on — consider a two-word phrase like \"hey " + display + "\"."
            : "Short wake phrases like \"" + display + "\" are easy to confuse in " + WakeSensitivityName(mode) + " mode; Strict is recommended — consider a two-word phrase like \"hey " + display + "\".";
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
