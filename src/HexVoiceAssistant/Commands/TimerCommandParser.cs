using System.Globalization;
using System.Text.RegularExpressions;

namespace HexVoiceAssistant;

public enum TimerCommandKind
{
    Start,
    Status,
    Cancel,
}

/// <summary>One built-in one-shot timer command. Duration is always clamped to <see cref="TimerCommandParser.MaxDuration"/>; Capped notes that the spoken request was longer.</summary>
public sealed record TimerCommand(TimerCommandKind Kind, TimeSpan Duration = default, bool Capped = false);

/// <summary>
/// Pure phrase parser for built-in one-shot voice timers. Deterministic and offline: no LLM, no network.
/// Accepts 'set/start a timer for 5 minutes', 'timer for 2 minutes', 'set a 5 minute timer', compound
/// hours/minutes/seconds, common number words (one..twenty, thirty..ninety, 'a'/'an', 'half an hour') and
/// 'and' separators. Status and cancel phrases are matched exactly (with normal wake/politeness cleanup by
/// <see cref="VoiceCommandText.PrepareCommandText"/>). Invalid lengths (zero, negative, missing unit or
/// 'set a timer' alone) return false so the normal fallbacks keep working. Longer-than-24h requests are
/// clamped to 24 hours and flagged via Capped so the caller can say so.
/// </summary>
public static class TimerCommandParser
{
    public static readonly TimeSpan MaxDuration = TimeSpan.FromHours(24);

    private static readonly Regex CancelPhrase = new(
        @"^(?:cancel|stop|clear|remove|delete|abort)\s+(?:(?:the|my|all|current)\s+)*timers?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex StatusPhrase = new(
        @"^(?:" +
        @"timer\s+status" +
        @"|(?:check|show)\s+(?:me\s+)?(?:the\s+|my\s+)?timer(?:\s+status)?" +
        @"|what\s+(?:is|s)\s+(?:the\s+|my\s+)?timer\s+status" +
        @"|how\s+(?:much\s+time|long)\s+(?:(?:is|s)\s+)?(?:left|remaining)(?:\s+on\s+(?:the\s+|my\s+)?timer)?" +
        @"|how\s+(?:much\s+time|long)\s+remains(?:\s+on\s+(?:the\s+|my\s+)?timer)?" +
        @"|(?:time|timer)\s+(?:left|remaining)(?:\s+on\s+(?:the\s+|my\s+)?timer)?" +
        @")$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex TimerFor = new(
        @"^(?:(?:set|start|begin|create|run)\s+)?(?:(?:a|an|the|my)\s+)?timer\s+(?:for\s+)?(?<dur>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex TimerAfter = new(
        @"^(?:(?:set|start|begin|create|run)\s+)?(?:(?:a|an|the|my)\s+)?(?<dur>.+?)\s+timer$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex NegativeNumber = new(@"-\s*\d", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Dictionary<string, long> WordNumbers = new(StringComparer.Ordinal)
    {
        ["zero"] = 0, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5,
        ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10,
        ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15,
        ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19, ["twenty"] = 20,
        ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50, ["sixty"] = 60,
        ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90,
        ["a"] = 1, ["an"] = 1,
    };

    public static bool TryParse(string? transcript, out TimerCommand? command)
    {
        command = null;
        if (string.IsNullOrWhiteSpace(transcript)) return false;
        // VoiceCommandText.Normalize strips punctuation, so catch spoken/written negatives before it does.
        if (NegativeNumber.IsMatch(transcript)) return false;
        var text = VoiceCommandText.PrepareCommandText(transcript);
        if (text.Length == 0) return false;

        if (CancelPhrase.IsMatch(text)) { command = new TimerCommand(TimerCommandKind.Cancel); return true; }
        if (StatusPhrase.IsMatch(text)) { command = new TimerCommand(TimerCommandKind.Status); return true; }

        Match match = TimerFor.Match(text);
        if (!match.Success) match = TimerAfter.Match(text);
        if (!match.Success) return false;

        if (!TryParseDuration(match.Groups["dur"].Value, out var duration, out var capped)) return false;
        command = new TimerCommand(TimerCommandKind.Start, duration, capped);
        return true;
    }

    /// <summary>"5 minutes", "1 minute 30 seconds", "1 hour 30 minutes", "1 second"; zero parts are omitted.</summary>
    public static string FormatDuration(TimeSpan duration)
    {
        var totalSeconds = (long)Math.Max(0, Math.Round(duration.TotalSeconds, MidpointRounding.AwayFromZero));
        if (totalSeconds <= 0) return "0 seconds";
        var hours = totalSeconds / 3600;
        var minutes = (totalSeconds % 3600) / 60;
        var seconds = totalSeconds % 60;
        var parts = new List<string>(3);
        if (hours > 0) parts.Add(hours + (hours == 1 ? " hour" : " hours"));
        if (minutes > 0) parts.Add(minutes + (minutes == 1 ? " minute" : " minutes"));
        if (seconds > 0) parts.Add(seconds + (seconds == 1 ? " second" : " seconds"));
        return string.Join(" ", parts);
    }

    /// <summary>Countdown rounded up to whole seconds; zero or overdue shows "less than a second".</summary>
    public static string FormatCountdown(TimeSpan remaining)
    {
        if (remaining <= TimeSpan.Zero) return "less than a second";
        var totalSeconds = (long)Math.Ceiling(remaining.TotalSeconds);
        if (totalSeconds <= 0) return "less than a second";
        return FormatDuration(TimeSpan.FromSeconds(totalSeconds));
    }

    private static bool TryParseDuration(string text, out TimeSpan duration, out bool capped)
    {
        duration = default;
        capped = false;
        var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return false;
        var maxSeconds = (long)MaxDuration.TotalSeconds;
        long total = 0;
        var any = false;
        var i = 0;
        while (i < tokens.Length)
        {
            if (tokens[i] == "and") { i++; continue; }
            if (tokens[i] == "half")
            {
                var j = i + 1;
                if (j < tokens.Length && (tokens[j] == "a" || tokens[j] == "an")) j++;
                if (j >= tokens.Length || !TryUnit(tokens[j], out var halfUnit)) return false;
                // Only hour/minute halves are exact whole seconds; "half a second" is not a useful timer.
                if (halfUnit < 60) return false;
                any = true;
                total = Math.Min(maxSeconds + 1, total + halfUnit / 2);
                i = j + 1;
                continue;
            }

            if (!TryReadNumber(tokens, ref i, out var number)) return false;
            if (i >= tokens.Length || !TryUnit(tokens[i], out var unitSeconds)) return false;
            i++;
            any = true;
            var add = number > maxSeconds ? maxSeconds + 1 : number * unitSeconds;
            if (add > maxSeconds || total + add > maxSeconds) capped = true;
            total = Math.Min(maxSeconds + 1, total + Math.Min(add, maxSeconds + 1));
        }

        if (!any || total <= 0) return false;
        if (total > maxSeconds) capped = true;
        duration = TimeSpan.FromSeconds(capped ? maxSeconds : total);
        return true;
    }

    private static bool TryReadNumber(string[] tokens, ref int index, out long value)
    {
        value = 0;
        if (index >= tokens.Length) return false;
        var token = tokens[index];
        if (long.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var numeric))
        {
            index++;
            value = numeric;
            return true;
        }
        if (!WordNumbers.TryGetValue(token, out var wordValue)) return false;
        index++;
        // Compound tens: "twenty five" -> 25 (up to ninety nine).
        if (wordValue >= 20 && wordValue <= 90 && wordValue % 10 == 0 && index < tokens.Length &&
            WordNumbers.TryGetValue(tokens[index], out var next) && next >= 1 && next <= 9)
        {
            wordValue += next;
            index++;
        }
        value = wordValue;
        return true;
    }

    private static bool TryUnit(string token, out long seconds)
    {
        switch (token)
        {
            case "hour": case "hours": case "hr": case "hrs":
                seconds = 3600; return true;
            case "minute": case "minutes": case "min": case "mins":
                seconds = 60; return true;
            case "second": case "seconds": case "sec": case "secs":
                seconds = 1; return true;
            default:
                seconds = 0; return false;
        }
    }
}
