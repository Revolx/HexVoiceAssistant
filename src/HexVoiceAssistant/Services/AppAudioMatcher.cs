namespace HexVoiceAssistant;

/// <summary>
/// 0.53 target vocabulary for per-app volume control: recognises explicit "all audio" / "everything" style
/// fallback targets and normalises spoken app names (apostrophe possessives become " s" after the shared text
/// normalisation, and leading "the"/"my" or a trailing ".exe" are common).
/// </summary>
internal static class AppAudioTargets
{
    private static readonly HashSet<string> AllTargets = new(StringComparer.Ordinal)
    {
        "all", "everything", "all audio", "all sound", "all sounds",
        "all app audio", "all apps audio", "all applications audio", "all application audio",
        "all audio sessions", "all app audio sessions", "all apps", "all applications",
        "every app", "every application", "every audio", "every sound", "everything audio",
        "all volume", "all volumes", "all of them", "all of it", "all of audio",
        "all audio output", "all app sounds", "all app sound",
    };

    private static readonly string[] AudioSuffixes = { " audio", " sound", " sounds", " volume" };

    /// <summary>Normalised app name/target: lower case, punctuation collapsed, possessive " s" and leading articles removed.</summary>
    public static string Clean(string? value)
    {
        var text = VoiceCommandText.CleanRequestedTarget(VoiceCommandText.Normalize(value));
        while (true)
        {
            if (text.StartsWith("the ", StringComparison.Ordinal)) text = text[4..].TrimStart();
            else if (text.StartsWith("my ", StringComparison.Ordinal)) text = text[3..].TrimStart();
            else break;
        }
        while (text.EndsWith(" s", StringComparison.Ordinal)) text = text[..^2].TrimEnd();
        return text;
    }

    /// <summary>True for the explicit fallback targets ("all audio", "everything", "all apps", ...). Never matches a plain app name.</summary>
    public static bool IsAll(string? value)
    {
        var text = Clean(value);
        if (text.Length == 0) return false;
        return Matches(text) || Matches(text.Replace(" the ", " ")) || Matches(text.Replace(" of ", " ")) ||
               Matches(text.Replace(" the ", " ").Replace(" of ", " "));
    }

    private static bool Matches(string text)
    {
        if (AllTargets.Contains(text)) return true;
        var baseText = text;
        foreach (var suffix in AudioSuffixes)
        {
            if (baseText.EndsWith(suffix, StringComparison.Ordinal))
            {
                baseText = baseText[..^suffix.Length].TrimEnd();
                break;
            }
        }
        if (baseText.Length == 0 || baseText == text) return false;
        return AllTargets.Contains(baseText) || AllTargets.Contains(baseText.Replace(" the ", " ")) || AllTargets.Contains(baseText.Replace(" of ", " "));
    }
}

internal enum AppAudioMatchKind
{
    None,
    Match,
    Ambiguous,
}

/// <summary>Result of resolving one spoken target against the current Core Audio render sessions.</summary>
internal sealed record AppAudioMatch(
    AppAudioMatchKind Kind,
    string DisplayName = "",
    IReadOnlyList<AppAudioSession>? Sessions = null,
    IReadOnlyList<string>? Candidates = null)
{
    public static readonly AppAudioMatch None = new(AppAudioMatchKind.None);

    public static AppAudioMatch ForAll(IReadOnlyList<AppAudioSession> sessions) =>
        new(AppAudioMatchKind.Match, AppAudioText.AllAudioDisplay, sessions.ToArray());
}

/// <summary>
/// Pure 0.53 app resolver over Core Audio sessions. Exact process/display names beat an optional configured
/// AppCatalog entry ("Spotify", an alias or a configured process name), which beats whole-word containment.
/// Every session of the winning app (same process name - e.g. Chrome's tab streams, or several instances) is
/// returned together so a multi-session app is changed and reported as one app. Ties between distinct apps are
/// reported as Ambiguous and change nothing.
/// </summary>
internal static class AppAudioMatcher
{
    private const int Threshold = 80;

    private static readonly HashSet<string> NoiseWords = new(StringComparer.Ordinal)
    {
        "the", "a", "an", "app", "apps", "application", "applications", "program", "programs", "please",
        "browser", "client", "launcher", "window", "audio", "sound", "sounds", "volume", "output", "level",
    };

    public static AppAudioMatch Find(IReadOnlyList<AppAudioSession> sessions, string? target, AppEntry? mapped = null)
    {
        if (sessions.Count == 0) return AppAudioMatch.None;
        var wanted = AppAudioTargets.Clean(target);
        if (wanted.Length == 0) return AppAudioMatch.None;
        var wantedWords = Words(wanted);

        var mappedNames = new HashSet<string>(StringComparer.Ordinal);
        if (mapped is not null)
        {
            foreach (var name in new[] { mapped.Name }.Concat(mapped.Aliases).Concat(mapped.ProcessNames))
            {
                var cleaned = AppAudioTargets.Clean(name);
                if (cleaned.Length > 0) mappedNames.Add(cleaned);
                var process = NormalizeProcessName(name);
                if (process.Length > 0) mappedNames.Add(process);
            }
        }
        var requestedIsMapped = mappedNames.Contains(wanted);

        var scores = new int[sessions.Count];
        var top = 0;
        for (var index = 0; index < sessions.Count; index++)
        {
            var names = SessionNames(sessions[index]);
            var score = 0;
            if (names.Contains(wanted, StringComparer.Ordinal)) score = 100;
            else if (requestedIsMapped && names.Any(mappedNames.Contains)) score = 98;

            if (score < 88 && wantedWords.Count > 0)
            {
                foreach (var name in names)
                {
                    var words = Words(name);
                    if (words.Count > 0 && wantedWords.All(words.Contains))
                    {
                        score = Math.Max(score, 88);
                        break;
                    }
                }
            }

            if (score < 80 && wantedWords.Count > 0)
            {
                foreach (var name in names)
                {
                    var words = Words(name);
                    if (words.Count > 0 && words.Count <= wantedWords.Count && words.All(wantedWords.Contains))
                    {
                        score = Math.Max(score, 80);
                        break;
                    }
                }
            }

            scores[index] = score;
            if (score > top) top = score;
        }

        if (top < Threshold) return AppAudioMatch.None;

        var leaderIndexes = new List<int>();
        for (var index = 0; index < sessions.Count; index++)
        {
            if (scores[index] == top) leaderIndexes.Add(index);
        }

        var identities = new List<string>();
        foreach (var index in leaderIndexes)
        {
            var identity = IdentityKey(sessions[index]);
            if (!identities.Contains(identity)) identities.Add(identity);
        }

        if (identities.Count > 1)
        {
            var candidates = leaderIndexes
                .Select(index => DisplayFor(sessions[index], mapped))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(6)
                .ToArray();
            return new AppAudioMatch(AppAudioMatchKind.Ambiguous, Candidates: candidates);
        }

        var winner = identities[0];
        var matched = sessions.Where(session => IdentityKey(session) == winner).ToArray();
        var display = DisplayFor(sessions[leaderIndexes[0]], mapped);
        return new AppAudioMatch(AppAudioMatchKind.Match, display, matched);
    }

    /// <summary>Groups the sessions of one app: process name first, then display name, then the session key (never logged).</summary>
    public static string IdentityKey(AppAudioSession session)
    {
        var process = NormalizeProcessName(session.ProcessName);
        if (process.Length > 0) return "p:" + process;
        var display = AppAudioTargets.Clean(session.DisplayName);
        if (display.Length > 0) return "d:" + display;
        return "k:" + session.Key;
    }

    /// <summary>Human app label used in notifications, history and metadata logs (never a path or session id).</summary>
    public static string DisplayFor(AppAudioSession session, AppEntry? mapped = null)
    {
        var display = AppAudioText.SanitizeName(session.DisplayName);
        if (display.Length == 0) display = AppAudioText.SanitizeName(mapped?.Name);
        if (display.Length == 0) display = AppAudioText.SanitizeName(session.ProcessName);
        return display.Length == 0 ? "App" : display;
    }

    private static List<string> SessionNames(AppAudioSession session)
    {
        var names = new List<string>();
        foreach (var raw in new[] { session.ProcessName, session.DisplayName }.Concat(session.CandidateNames ?? Array.Empty<string>()))
        {
            var cleaned = AppAudioTargets.Clean(raw);
            if (cleaned.Length > 0 && !names.Contains(cleaned, StringComparer.Ordinal)) names.Add(cleaned);
            var process = NormalizeProcessName(raw);
            if (process.Length > 0 && !names.Contains(process, StringComparer.Ordinal)) names.Add(process);
        }
        return names;
    }

    private static string NormalizeProcessName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var raw = value.Trim();
        if (raw.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) raw = raw[..^4];
        var normalized = VoiceCommandText.Normalize(raw);
        return normalized == "exe" ? string.Empty : normalized;
    }

    private static List<string> Words(string normalized)
    {
        var words = new List<string>();
        foreach (var word in normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (NoiseWords.Contains(word) || words.Contains(word, StringComparer.Ordinal)) continue;
            words.Add(word);
        }
        return words;
    }
}
