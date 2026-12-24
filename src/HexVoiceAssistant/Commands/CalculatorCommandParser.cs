using System.Text;
using System.Text.RegularExpressions;

namespace HexVoiceAssistant;

/// <summary>One calculator request: a normalized ASCII math expression (for example "12 * 8" or "20% of 80"). AllowBare is set when the user said "calculate/compute/work out", which permits a plain number.</summary>
public sealed record CalculatorCommand(string Expression, bool AllowBare = false);

/// <summary>
/// Pure phrase reader for the built-in offline calculator. Unlike VoiceCommandText.PrepareCommandText it keeps
/// math symbols (+, -, *, /, parentheses, decimal points, percent). It accepts optional wake/politeness lead-ins
/// and "what is / what's / how much is / calculate / calculate the value of / compute / work out", maps word
/// operators (times, multiplied by, plus, minus, divided by, over, x, percent, of) to symbols, and rejects plain
/// information questions such as "what is my IP", "what is the date" or "what time is it" so the existing
/// system readouts keep handling them. Expressions without an operator or percent-of are only accepted with an
/// explicit "calculate" style verb.
/// </summary>
public static class CalculatorCommandParser
{
    public const int MaxExpressionLength = 80;

    private static readonly Regex Thousands = new(@"(?<=\d),(?=\d)", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex TrailingPlease = new(@"\s+please\s*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex WordOperators = new(
        @"\b(?:multiplied\s+by|multiply\s+by|divided\s+by|divide\s+by|per\s+cent|percent|times|plus|minus|over)\b|\bx\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly (string Prefix, bool ExplicitCalculation)[] Prefixes =
    {
        ("what is the value of ", false),
        ("whats the value of ", false),
        ("how much is ", false),
        ("what is ", false),
        ("whats ", false),
        ("calculate the value of ", true),
        ("calculate ", true),
        ("compute ", true),
        ("work out ", true),
    };

    private static readonly string[] LeadIns =
    {
        "hey computer ", "okay computer ", "ok computer ", "computer ",
        "please ", "can you ", "could you ", "would you ",
    };

    public static bool TryParse(string? transcript, out CalculatorCommand? command)
    {
        command = null;
        if (string.IsNullOrWhiteSpace(transcript)) return false;
        var text = Clean(transcript);
        if (text.Length == 0) return false;
        text = StripLeadIns(text);
        text = TrailingPlease.Replace(text, string.Empty).Trim();
        if (text.Length == 0) return false;
        // 0.47: "calculates 1 plus 2" / "works out 12 times 8" -> "calculate ..." / "work out ...".
        text = VoiceCommandText.CanonicalizeLeadingVerb(text);

        var explicitCalculation = false;
        var remainder = text;
        foreach (var (prefix, explicitVerb) in Prefixes)
        {
            if (!text.StartsWith(prefix, StringComparison.Ordinal)) continue;
            explicitCalculation = explicitVerb;
            remainder = text[prefix.Length..].Trim();
            break;
        }

        if (remainder.Length == 0) return false;
        var expression = Whitespace.Replace(ReplaceWordOperators(remainder), " ").Trim();
        if (expression.Length == 0) return false;

        if (!explicitCalculation)
        {
            // Plain info questions ("what is my IP", "what is the date", "how much disk space is left") have no
            // math start or no binary operator, so they keep their existing handlers. "what is 5" is also left
            // alone: only "calculate 5" may produce a bare number.
            var first = expression[0];
            if (!(char.IsDigit(first) || first == '.' || first == '(' || first == '-' || first == '+')) return false;
            if (!HasBinaryOperator(expression)) return false;
        }

        command = new CalculatorCommand(expression, explicitCalculation);
        return true;
    }

    private static string Clean(string transcript)
    {
        var s = transcript.Trim().ToLowerInvariant();
        s = s.Replace('\u00D7', '*').Replace('\u2715', '*').Replace('\u2716', '*').Replace('\u2217', '*')
             .Replace('\u00F7', '/').Replace('\u2212', '-').Replace('\u2013', '-').Replace('\u2014', '-')
             .Replace('\uFF0B', '+').Replace('\uFF0D', '-').Replace('\uFF0A', '*').Replace('\uFF0F', '/')
             .Replace('\uFF05', '%').Replace('\uFF08', '(').Replace('\uFF09', ')').Replace('\uFF0E', '.');
        s = s.Replace("'", string.Empty).Replace("\u2019", string.Empty).Replace("\u2018", string.Empty);
        s = Thousands.Replace(s, string.Empty); // 1,000 -> 1000 (other commas become spaces below)
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            else if (ch is '+' or '-' or '*' or '/' or '(' or ')' or '.' or '%') sb.Append(ch);
            else sb.Append(' ');
        }
        return Whitespace.Replace(sb.ToString(), " ").Trim();
    }

    private static string StripLeadIns(string text)
    {
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var lead in LeadIns)
            {
                if (text.StartsWith(lead, StringComparison.Ordinal))
                {
                    text = text[lead.Length..].TrimStart();
                    changed = true;
                    break;
                }
            }
        }
        return text;
    }

    private static string ReplaceWordOperators(string text)
    {
        return WordOperators.Replace(text, match => match.Value switch
        {
            "multiplied by" or "multiply by" or "times" or "x" => " * ",
            "plus" => " + ",
            "minus" => " - ",
            "divided by" or "divide by" or "over" => " / ",
            "percent" or "per cent" => " % ",
            _ => match.Value,
        });
    }

    /// <summary>True when the expression contains a binary operator (including "of"), ignoring unary signs and a postfix percent.</summary>
    private static bool HasBinaryOperator(string expression)
    {
        var expectingOperand = true;
        for (var i = 0; i < expression.Length; i++)
        {
            var ch = expression[i];
            if (char.IsWhiteSpace(ch)) continue;
            if (ch == '(') { expectingOperand = true; continue; }
            if (ch == ')') { expectingOperand = false; continue; }
            if (ch == '+' || ch == '-')
            {
                if (!expectingOperand) return true; // binary; otherwise unary sign
                continue;
            }
            if (ch == '*' || ch == '/') return true;
            if (ch == '%') { expectingOperand = false; continue; } // postfix percent, not a binary operator
            if (char.IsDigit(ch) || ch == '.') { expectingOperand = false; continue; }
            if (char.IsLetter(ch))
            {
                var end = i;
                while (end < expression.Length && char.IsLetter(expression[end])) end++;
                if (expression[i..end] == "of" && !expectingOperand) return true;
                i = end - 1;
            }
        }
        return false;
    }
}
