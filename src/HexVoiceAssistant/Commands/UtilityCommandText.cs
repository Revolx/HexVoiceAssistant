namespace HexVoiceAssistant;

/// <summary>
/// Hands-free policy hands the command executor normalized text (punctuation stripped), which loses calculator
/// symbols (%, /, parentheses, decimal points) and the raw casing/punctuation of a web-search query. For
/// calculator and web-search utterances only, recover the verbatim post-wake command from the raw final
/// transcript. Every other command keeps the existing normalized text unchanged.
/// </summary>
public static class UtilityCommandText
{
    public static string PreserveVerbatim(string? rawTranscript, string normalizedCommand)
    {
        if (string.IsNullOrEmpty(rawTranscript) || string.IsNullOrEmpty(normalizedCommand)) return normalizedCommand;

        // Normalized text is alphanumerics + spaces. Match those characters in order against the raw text; the
        // latest start that still matches the whole command is the post-wake command (so wake words that happen to
        // share a letter with the command are skipped). Forward matching stops at the command's last character, so a
        // trailing stop phrase is never included.
        var needle = new char[normalizedCommand.Length];
        var count = 0;
        foreach (var ch in normalizedCommand)
        {
            if (char.IsLetterOrDigit(ch)) needle[count++] = char.ToLowerInvariant(ch);
        }
        if (count == 0) return normalizedCommand;

        var bestStart = -1;
        var bestEnd = -1;
        for (var start = 0; start < rawTranscript.Length; start++)
        {
            if (!SameAlphanumeric(rawTranscript[start], needle[0])) continue;
            var matched = 1;
            var pos = start + 1;
            var end = start + 1;
            while (matched < count && pos < rawTranscript.Length)
            {
                if (SameAlphanumeric(rawTranscript[pos], needle[matched]))
                {
                    matched++;
                    end = pos + 1;
                }
                pos++;
            }
            if (matched != count) continue;
            bestStart = start;
            bestEnd = end;
        }
        if (bestStart < 0) return normalizedCommand;

        // Keep a decimal point directly before a leading digit (e.g. ".5 + .5").
        while (bestStart > 0 && rawTranscript[bestStart - 1] == '.') bestStart--;
        var verbatim = rawTranscript.Substring(bestStart, bestEnd - bestStart).Trim();
        if (verbatim.Length == 0) return normalizedCommand;

        // Only calculator / web-search utterances switch to verbatim text; all other commands keep the existing
        // normalized text so their parsers, history and tests are unaffected.
        if (CalculatorCommandParser.TryParse(verbatim, out _) || WebSearchCommandParser.TryParse(verbatim, out _))
            return verbatim;
        return normalizedCommand;
    }

    private static bool SameAlphanumeric(char raw, char expectedLower)
        => char.IsLetterOrDigit(raw) && char.ToLowerInvariant(raw) == expectedLower;
}
