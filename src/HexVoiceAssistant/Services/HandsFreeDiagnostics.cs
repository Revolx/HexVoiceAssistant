using System.Globalization;

namespace HexVoiceAssistant;

/// <summary>Which transient, privacy-safe wake diagnostic is being shown.</summary>
public enum HandsFreeWakeDiagnosticKind
{
    /// <summary>
    /// A near-miss wake attempt was heard while passive (see <see cref="HandsFreeDiagnostics.LooksLikeWakeAttempt"/>)
    /// but no wake phrase matched; the attempt was discarded. Unrelated ambient speech emits no diagnostic.
    /// </summary>
    NoWake,
    /// <summary>The wake phrase matched and a command capture started.</summary>
    WakeHeard,
}

/// <summary>
/// Privacy-safe wake feedback: outcome plus the local time (and the configured wake phrase, which is a
/// setting). It never carries any pre-wake transcript text, so it is safe to show in the UI; the runner
/// never writes it to the activity log.
/// </summary>
public sealed record HandsFreeWakeDiagnostic(HandsFreeWakeDiagnosticKind Kind, string WakePhrase, DateTimeOffset AtLocal)
{
    public string Message => Kind == HandsFreeWakeDiagnosticKind.WakeHeard
        ? HandsFreeDiagnostics.FormatWakeHeard(AtLocal)
        : HandsFreeDiagnostics.FormatNoWake(WakePhrase, AtLocal);
}

/// <summary>Formatting and display timing for <see cref="HandsFreeWakeDiagnostic"/>.</summary>
public static class HandsFreeDiagnostics
{
    /// <summary>
    /// How long the "did not start with the wake phrase" notice stays on the Hands-free page unless replaced or
    /// cleared. Short on purpose: the notice is now limited to near misses and must not nag while just listening.
    /// </summary>
    public static readonly TimeSpan NoWakeDisplayDuration = TimeSpan.FromSeconds(8);

    /// <summary>How long the positive "wake phrase heard" confirmation stays on screen.</summary>
    public static readonly TimeSpan WakeHeardDisplayDuration = TimeSpan.FromSeconds(4);

    public static TimeSpan DisplayDurationFor(HandsFreeWakeDiagnosticKind kind) =>
        kind == HandsFreeWakeDiagnosticKind.WakeHeard ? WakeHeardDisplayDuration : NoWakeDisplayDuration;

    /// <summary>
    /// "Heard speech, but it did not start with the wake phrase \"test\". Say it first, then your command. (08:18:54)"
    /// Only the configured wake phrase and the local time are included - never what the user actually said.
    /// </summary>
    public static string FormatNoWake(string wakePhrase, DateTimeOffset atLocal) =>
        "Heard speech, but it did not start with the wake phrase \"" + (wakePhrase ?? string.Empty).Trim() + "\". Say it first, then your command. (" + FormatTime(atLocal) + ")";

    public static string FormatWakeHeard(DateTimeOffset atLocal) =>
        "Wake phrase heard at " + FormatTime(atLocal) + ".";

    public static string FormatTime(DateTimeOffset value) =>
        value.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>
    /// Gate for the no-wake notice: true only when a discarded passive utterance plausibly was an attempt at the
    /// wake phrase (a near miss), not when it was ordinary ambient speech. Works on normalized text only and never
    /// returns or logs the transcript. The runner calls this before emitting a NoWake diagnostic; the discard is
    /// still logged as usual either way.
    ///
    /// A near miss is: the utterance begins with the wake phrase's first word (exactly, as a prefix such as
    /// "revolution" for "rev", or within one edit for short wake words / two edits for longer ones), or the opening
    /// words are one edit away from a multi-word wake phrase (e.g. "they computer" for "hey computer").
    /// An allowed attention lead-in the wake phrase does not start with ("hey rev ...", "okay rev ...") is skipped
    /// first, so a near miss after it still counts; a lead-in on its own does not.
    /// Unrelated speech ("hello there", "what time is it", "the computer is slow") does not qualify.
    /// 0.48: <paramref name="wakeSensitivity"/> narrows the notice to match the wake matcher. Strict only treats an
    /// exact first wake word / a proper prefix of it as a near miss (so "both"/"bots"/"bottle" no longer nag for the
    /// wake "bot"); Balanced keeps the fuzzy edit-distance rules; Broad also treats words that start with the whole
    /// wake as near misses. Omitted/null keeps the legacy Broad behaviour for existing callers/tests.
    /// </summary>
    public static bool LooksLikeWakeAttempt(string? wakePhrase, string? heardText, string? wakeSensitivity = null)
    {
        var wake = VoiceCommandText.Normalize(wakePhrase);
        var heard = VoiceCommandText.Normalize(heardText);
        if (wake.Length == 0 || heard.Length == 0) return false;
        var sensitivity = HandsFreeSettings.NormalizeOptionWakeSensitivity(wakeSensitivity);
        var wakeWords = wake.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var heardWords = heard.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (wakeWords.Length == 0 || heardWords.Length == 0) return false;

        // 0.54 attention-word variants: when the wake starts with an attention word ("hey computer"), a
        // different attention word before the same core ("okay computer") is also a wake spelling. A near miss
        // after that substitute word should surface the notice just like one after the configured word.
        if (wakeWords.Length >= 2
            && HandsFreeWakeText.IsAttentionWord(wakeWords[0])
            && HandsFreeWakeText.IsAttentionWord(heardWords[0])
            && !string.Equals(heardWords[0], wakeWords[0], StringComparison.Ordinal)
            && LooksLikeCoreAttempt(wakeWords, heardWords, sensitivity))
            return true;

        // Skip attention lead-ins the wake phrase does not start with ("hey rev ..."), so a near miss after the
        // lead-in still surfaces the notice. A lead-in alone is not a wake attempt.
        var heardStart = 0;
        while (heardStart < heardWords.Length
            && HandsFreeWakeText.LeadIns.Contains(heardWords[heardStart], StringComparer.Ordinal)
            && !HandsFreeWakeText.WakeStartsWithLeadIn(wake, heardWords[heardStart]))
        {
            heardStart++;
        }
        if (heardStart >= heardWords.Length) return false;

        var wakeFirst = wakeWords[0];
        var heardFirst = heardWords[heardStart];
        var heardCount = heardWords.Length - heardStart;

        // Started with the wake word: "hey ..." / "hey" for "hey computer", "rev ..." for "rev".
        if (string.Equals(heardFirst, wakeFirst, StringComparison.Ordinal)) return true;
        // The first word is a prefix of the wake word ("comp" for "computer"): a real near miss in every mode.
        if (heardFirst.Length >= 3 && wakeFirst.StartsWith(heardFirst, StringComparison.Ordinal)) return true;
        // 0.48 Strict: no edit-distance or look-alike near misses. For wake "bot", "both"/"bots"/"bottle"/
        // "bother" stay quiet instead of showing the no-wake notice.
        if (sensitivity == HandsFreeSettings.WakeSensitivityStrict) return false;
        // Broad only: words that start with the whole wake word ("revolution" for "rev" - the wake matcher needs
        // a word boundary, and only Broad has the short-wake prefix family that wakes such words).
        if (sensitivity == HandsFreeSettings.WakeSensitivityBroad
            && wakeFirst.Length >= 3 && heardFirst.StartsWith(wakeFirst, StringComparison.Ordinal)) return true;
        // Typos in the first wake word: one edit for short words ("rev" <- "ref"/"red"), two for longer ones.
        if (LevenshteinWithin(heardFirst, wakeFirst, wakeFirst.Length <= 4 ? 1 : 2)) return true;
        // Multi-word wake phrase: allow a one-edit near miss across the opening words ("they computer" for
        // "hey computer"). Kept at one edit even for long phrases so ordinary sentences such as "the computer
        // is slow" (two edits from "hey computer") stay quiet.
        if (wakeWords.Length >= 2 && heardCount >= 2)
        {
            var words = Math.Min(wakeWords.Length, heardCount);
            var heardPrefix = string.Join(' ', heardWords.Skip(heardStart).Take(words));
            if (LevenshteinWithin(heardPrefix, wake, 1)) return true;
        }
        return false;
    }

    /// <summary>
    /// Near-miss test for the core phrase (everything after the wake's leading attention word) following a
    /// substitute attention word ("okay computor" for "hey computer"). Mirrors the main word-prefix, look-alike
    /// and edit-distance rules, using the core phrase's first word for the edit limit.
    /// </summary>
    private static bool LooksLikeCoreAttempt(string[] wakeWords, string[] heardWords, string sensitivity)
    {
        var coreWords = wakeWords.Skip(1).ToArray();
        var heardCoreWords = heardWords.Skip(1).ToArray();
        if (coreWords.Length == 0 || heardCoreWords.Length == 0) return false;

        var coreFirst = coreWords[0];
        var heardFirst = heardCoreWords[0];
        if (string.Equals(heardFirst, coreFirst, StringComparison.Ordinal)) return true;
        if (heardFirst.Length >= 3 && coreFirst.StartsWith(heardFirst, StringComparison.Ordinal)) return true;
        if (sensitivity == HandsFreeSettings.WakeSensitivityStrict) return false;
        if (sensitivity == HandsFreeSettings.WakeSensitivityBroad
            && coreFirst.Length >= 3 && heardFirst.StartsWith(coreFirst, StringComparison.Ordinal)) return true;
        if (LevenshteinWithin(heardFirst, coreFirst, coreFirst.Length <= 4 ? 1 : 2)) return true;
        if (coreWords.Length >= 2 && heardCoreWords.Length >= 2)
        {
            var words = Math.Min(coreWords.Length, heardCoreWords.Length);
            var heardPrefix = string.Join(' ', heardCoreWords.Take(words));
            var corePhrase = string.Join(' ', coreWords.Take(words));
            if (LevenshteinWithin(heardPrefix, corePhrase, 1)) return true;
        }

        return false;
    }

    private static bool LevenshteinWithin(string left, string right, int maxDistance)
    {
        if (Math.Abs(left.Length - right.Length) > maxDistance) return false;
        var previous = new int[right.Length + 1];
        var current = new int[right.Length + 1];
        for (var j = 0; j <= right.Length; j++) previous[j] = j;
        for (var i = 1; i <= left.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= right.Length; j++)
            {
                var cost = left[i - 1] == right[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }
            (previous, current) = (current, previous);
        }
        return previous[right.Length] <= maxDistance;
    }
}
