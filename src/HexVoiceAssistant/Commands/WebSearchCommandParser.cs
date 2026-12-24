using System.Text.RegularExpressions;

namespace HexVoiceAssistant;

public enum WebSearchProvider
{
    Google,
    YouTube,
}

/// <summary>One web-search request: the provider and the user's query text (original casing/punctuation, trimmed, whitespace collapsed).</summary>
public sealed record WebSearchCommand(WebSearchProvider Provider, string Query)
{
    public string ProviderKey => Provider == WebSearchProvider.YouTube ? "youtube" : "google";
    public string ProviderName => Provider == WebSearchProvider.YouTube ? "YouTube" : "Google";
}

/// <summary>
/// Pure phrase reader for web-search utility commands. Supported shapes:
/// Google: "google &lt;q&gt;", "google for &lt;q&gt;", "google search [for] &lt;q&gt;", "search google [for] &lt;q&gt;".
/// YouTube: "youtube &lt;q&gt;", "youtube for &lt;q&gt;", "youtube search [for] &lt;q&gt;", "search youtube [for] &lt;q&gt;".
/// Web (Google): "search the web for &lt;q&gt;", "search web for &lt;q&gt;", "web search [for] &lt;q&gt;".
/// Bare "search for &lt;q&gt;" is deliberately not matched, and "open YouTube"/"open Google" never match (they keep
/// the normal app-launch path). The query must be non-empty, at most 300 characters; it is never logged.
/// </summary>
public static class WebSearchCommandParser
{
    public const int MaxQueryLength = 300;

    private static readonly Regex GooglePattern = new(
        @"^(?:(?:search\s+)?google(?:\s+search)?|search\s+(?:the\s+)?web|web\s+search)\s+(?:for\s+)?(?<q>.+)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex YouTubePattern = new(
        @"^(?:(?:search\s+)?youtube(?:\s+search)?|search\s+youtube)\s+(?:for\s+)?(?<q>.+)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex TrailingPlease = new(@"\s+please\s*$", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly string[] LeadIns =
    {
        "hey computer", "okay computer", "ok computer", "computer", "please", "can you", "could you", "would you",
    };

    public static bool TryParse(string? transcript, out WebSearchCommand? command)
    {
        command = null;
        if (string.IsNullOrWhiteSpace(transcript)) return false;
        var text = StripLeadIns(transcript.Trim());
        text = TrailingPlease.Replace(text, string.Empty).Trim();
        // 0.47: "searches google for x" / "googles x" -> "search google for x" / "google x" (leading verb only; the
        // query text after it keeps its original casing and is never rewritten).
        text = VoiceCommandText.CanonicalizeLeadingVerb(text);
        if (text.Length == 0) return false;

        WebSearchProvider provider;
        Match match;
        if ((match = GooglePattern.Match(text)).Success) provider = WebSearchProvider.Google;
        else if ((match = YouTubePattern.Match(text)).Success) provider = WebSearchProvider.YouTube;
        else return false;

        var query = Whitespace.Replace(match.Groups["q"].Value, " ").Trim();
        if (query.Length == 0) return false;
        // "google for" / "search youtube for" leave the optional "for" as the whole query: not a real search.
        if (query.Equals("for", StringComparison.OrdinalIgnoreCase)) return false;
        if (query.Length > MaxQueryLength) return false;
        command = new WebSearchCommand(provider, query);
        return true;
    }

    private static string StripLeadIns(string input)
    {
        var text = input;
        var changed = true;
        while (changed)
        {
            changed = false;
            var trimmed = text.TrimStart();
            foreach (var lead in LeadIns)
            {
                if (trimmed.Length <= lead.Length) continue;
                if (!trimmed.StartsWith(lead, StringComparison.OrdinalIgnoreCase)) continue;
                var next = trimmed[lead.Length];
                if (char.IsLetterOrDigit(next)) continue; // e.g. "computer science" is not the wake word
                text = trimmed[lead.Length..].TrimStart(' ', ',', ':', '-', '\u2014', '\u2013');
                changed = true;
                break;
            }
        }
        return text.Trim();
    }
}
