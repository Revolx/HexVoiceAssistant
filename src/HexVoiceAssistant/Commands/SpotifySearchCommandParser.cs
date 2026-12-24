using System.Text.RegularExpressions;

namespace HexVoiceAssistant;

/// <summary>
/// One Spotify text-search request. Query is the search text after normalisation; it is empty for a plain
/// "play on Spotify" request (on Spotify play / play on Spotify / generic "play music on Spotify"), which the
/// service handles as an ordinary media play/pause instead of a search.
/// </summary>
public sealed record SpotifySearchCommand(string Query)
{
    public bool IsPlainMediaPlay => Query.Length == 0;
}

/// <summary>
/// Pure phrase reader for Spotify text search (0.47). Shapes, after wake/politeness normalisation and leading-verb
/// canonicalisation (so "plays christmas jingles on spotify" is read like "play ..."):
///   on Spotify play &lt;q&gt;            on Spotify play            (empty/generic = normal media play)
///   Spotify play &lt;q&gt;                 Spotify play
///   play &lt;q&gt; on Spotify              play &lt;q&gt; by &lt;artist&gt; on Spotify     play on Spotify
///   on Spotify search for &lt;q&gt;        Spotify search &lt;q&gt;
///   search Spotify for &lt;q&gt;           search &lt;q&gt; on Spotify
/// "play Spotify" / "open Spotify" are NOT matched - they keep the existing app/media-focus behaviour. Search is
/// text-only: Spotify's desktop URI opens its search results; it cannot select or auto-play an arbitrary result. The
/// query is never logged.
/// </summary>
public static class SpotifySearchCommandParser
{
    public const int MaxQueryLength = 300;

    private static readonly Regex OnSpotifyPlay = new(
        @"^on\s+(?:the\s+)?spotify(?:\s+app)?\s+(?:play|plays|playing|resume|resumes|resuming)(?:\s+(?<q>.+))?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex SpotifyPlay = new(
        @"^spotify(?:\s+app)?\s+(?:play|plays|playing|resume|resumes|resuming)(?:\s+(?<q>.+))?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex PlayOnSpotify = new(
        @"^(?:play|plays|playing|resume|resumes|resuming)\s+(?<q>.+?)\s+(?:on|in|using|with|via)\s+(?:the\s+)?spotify(?:\s+app)?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex PlayOnSpotifyEmpty = new(
        @"^(?:play|plays|playing|resume|resumes|resuming)\s+(?:on|in|using|with|via)\s+(?:the\s+)?spotify(?:\s+app)?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex OnSpotifySearch = new(
        @"^on\s+(?:the\s+)?spotify(?:\s+app)?\s+(?:search(?:\s+for)?|look\s+up)\s+(?<q>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex SpotifySearch = new(
        @"^spotify(?:\s+app)?\s+(?:search(?:\s+for)?|look\s+up)\s+(?<q>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex SearchSpotify = new(
        @"^(?:search|look\s+up)\s+(?:the\s+)?spotify(?:\s+app)?\s+(?:for\s+)?(?<q>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex SearchOnSpotify = new(
        @"^(?:search|look\s+up)(?:\s+for)?\s+(?<q>.+?)\s+(?:on|in|using|with|via)\s+(?:the\s+)?spotify(?:\s+app)?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);

    /// <summary>Parses one transcript. Never throws for null/empty/punctuation-only input.</summary>
    public static bool TryParse(string? transcript, out SpotifySearchCommand? command)
    {
        command = null;
        var text = VoiceCommandText.PrepareCommandText(transcript);
        if (text.Length == 0) return false;

        Match match;
        var playShape = false;
        if ((match = OnSpotifyPlay.Match(text)).Success) playShape = true;
        else if ((match = SpotifyPlay.Match(text)).Success) playShape = true;
        else if ((match = PlayOnSpotify.Match(text)).Success) playShape = true;
        else if (PlayOnSpotifyEmpty.IsMatch(text))
        {
            command = new SpotifySearchCommand(string.Empty);
            return true;
        }
        else if ((match = OnSpotifySearch.Match(text)).Success) playShape = false;
        else if ((match = SpotifySearch.Match(text)).Success) playShape = false;
        else if ((match = SearchSpotify.Match(text)).Success) playShape = false;
        else if ((match = SearchOnSpotify.Match(text)).Success) playShape = false;
        else return false;

        var query = CleanQuery(match.Groups["q"].Value);
        if (query.Equals("for", StringComparison.Ordinal)) return false;
        if (playShape && (query.Length == 0 || SystemCommandParser.IsGenericMediaTarget(query)))
        {
            // "on Spotify play" / "play music on Spotify": no song was named, so use ordinary media play/pause.
            command = new SpotifySearchCommand(string.Empty);
            return true;
        }
        if (query.Length == 0 || query.Length > MaxQueryLength) return false;
        command = new SpotifySearchCommand(query);
        return true;
    }

    private static string CleanQuery(string raw)
    {
        var query = Whitespace.Replace(raw, " ").Trim();
        return query.Trim(' ', ',', '.', ';', ':', '-');
    }
}
