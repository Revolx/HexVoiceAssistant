using System.Text.RegularExpressions;

namespace HexVoiceAssistant;

public static class VoiceCommandText
{
    private static readonly Regex NonAlphanumeric = new(@"[^a-z0-9\s]", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex WakeWord = new(@"^(?:hey computer|okay computer|ok computer|computer)\s+", RegexOptions.Compiled);
    private static readonly Regex PoliteLeadIn = new(@"^(?:(?:please|can you|could you|would you|i want you to|i need you to)\s+)+", RegexOptions.Compiled);
    private static readonly Regex TrailingPlease = new(@"(?:\s+please)+$", RegexOptions.Compiled);
    private static readonly Regex TrailingRequestSoftener = new(@"(?:\s+(?:for me|please))+$", RegexOptions.Compiled);
    // 0.47: a trailing possessive ("opens spotify's") is dropped before normalisation. Apostrophes inside the
    // utterance keep the existing behaviour ("what's the time" -> "what s the time", which the phrase maps accept).
    private static readonly Regex TrailingPossessive = new(@"(?<=[a-z])['\u2019]s$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // 0.47 leading-verb tolerance: only the FIRST word of an already-normalised command is canonicalised from a
    // common inflection to its base verb ("opens" -> "open", "closes" -> "close", "paused" -> "pause", ...).
    // App names, targets and media queries after that first word are never touched.
    private static readonly Dictionary<string, string> LeadingVerbForms = BuildLeadingVerbForms();
    private static readonly string[] CanonicalVerbs = LeadingVerbForms.Values.Distinct(StringComparer.Ordinal)
        .OrderByDescending(verb => verb.Length).ThenBy(verb => verb, StringComparer.Ordinal).ToArray();
    // Typo targets: every inflection form and every base verb, longest first, so a one-edit leading word can be
    // mapped to the canonical verb ("opnes" -> "opens" -> "open", "clsoe" -> "close").
    private static readonly (string Form, string Canonical)[] TypoForms = BuildTypoForms();
    // Common words that are one edit away from a verb but must never be "corrected" (e.g. "smart" is not
    // "start", "clean" is not "clear", "power" is not "lower", "cause" is not "pause").
    private static readonly HashSet<string> TypoExclusions = new(StringComparer.Ordinal)
    {
        "smart", "clean", "cause", "power", "parse", "enter", "about", "chose", "clone",
        "flower", "lover", "tower", "being", "lunch", "stitch", "words", "settings",
    };

    public static string Normalize(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var lowered = value.ToLowerInvariant().Replace("&", " and ");
        var stripped = NonAlphanumeric.Replace(lowered, " ");
        return Whitespace.Replace(stripped, " ").Trim();
    }

    public static string PrepareCommandText(string? transcript)
    {
        if (string.IsNullOrEmpty(transcript)) return string.Empty;
        var text = Normalize(TrailingPossessive.Replace(transcript, string.Empty));
        text = WakeWord.Replace(text, string.Empty);
        text = PoliteLeadIn.Replace(text, string.Empty);
        text = TrailingPlease.Replace(text, string.Empty);
        return CanonicalizeLeadingVerb(text.Trim());
    }

    /// <summary>
    /// 0.47: canonicalises ONLY the first word of a command when it is a common inflection of a command verb
    /// ("opens" -> "open", "closes" -> "close", "playing" -> "play", ...), so "opens spotify" and
    /// "plays spotify" parse exactly like "open spotify"/"play spotify". Everything after the first word (app
    /// names, targets, media queries) is left untouched: "open openai" stays "open openai", "spotify open" stays
    /// as spoken and "red dead redemption" is never edited. A conservative one-edit typo tolerance applies to the
    /// leading word only: 5+ letters allow one substitution/transposition/insertion/deletion (common non-command
    /// words excluded), e.g. "clsoe"/"opnes" -> "close"/"open"; 4-letter words only accept an adjacent transposition
    /// ("paly" -> "play", "opne" -> "open"). There is no fuzzy matching of app names or targets.
    /// </summary>
    public static string CanonicalizeLeadingVerb(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var trimmed = text.Trim();
        if (trimmed.Length == 0) return string.Empty;
        var space = trimmed.IndexOf(' ');
        var token = (space < 0 ? trimmed : trimmed[..space]).ToLowerInvariant();
        var rest = space < 0 ? string.Empty : trimmed[space..];
        string? canonical = null;
        if (LeadingVerbForms.TryGetValue(token, out var mapped))
        {
            canonical = mapped;
        }
        else if (token.Length >= 4 && !TypoExclusions.Contains(token))
        {
            foreach (var candidate in TypoForms)
            {
                if (token.Length == 4)
                {
                    // Short words only accept a single adjacent transposition ("paly" -> "play", "opne" -> "open").
                    // No substitutions at 4 letters, so a real app name such as "plan"/"oven" is never rewritten.
                    if (candidate.Form.Length == 4 && IsAdjacentTransposition(token, candidate.Form)) { canonical = candidate.Canonical; break; }
                }
                else if (IsOneEditApart(token, candidate.Form))
                {
                    canonical = candidate.Canonical;
                    break;
                }
            }
        }
        return canonical is null ? trimmed : canonical + rest;
    }

    public static string CleanRequestedTarget(string value)
    {
        var target = TrailingRequestSoftener.Replace(value, string.Empty);
        return target.Trim();
    }

    private static Dictionary<string, string> BuildLeadingVerbForms()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        void Add(string verb, params string[] forms)
        {
            foreach (var form in forms) map[form] = verb;
        }
        Add("open", "opens", "opened", "opening");
        Add("close", "closes", "closed", "closing");
        Add("minimize", "minimizes", "minimized", "minimizing", "minimises", "minimised", "minimising");
        Add("maximize", "maximizes", "maximized", "maximizing", "maximises", "maximised", "maximising");
        Add("play", "plays", "played", "playing");
        Add("pause", "pauses", "paused", "pausing");
        Add("resume", "resumes", "resumed", "resuming");
        Add("switch", "switches", "switched", "switching");
        Add("focus", "focuses", "focused", "focusing", "focussed", "focussing");
        Add("launch", "launches", "launched", "launching");
        Add("start", "starts", "started", "starting");
        Add("go", "goes", "going", "went");
        Add("hide", "hides", "hid", "hidden", "hiding");
        Add("lock", "locks", "locked", "locking");
        Add("restart", "restarts", "restarted", "restarting");
        Add("set", "sets", "setting");
        Add("turn", "turns", "turned", "turning");
        Add("clear", "clears", "cleared", "clearing");
        Add("take", "takes", "took", "taken", "taking");
        Add("mute", "mutes", "muted", "muting");
        Add("unmute", "unmutes", "unmuted", "unmuting");
        Add("show", "shows", "showed", "shown", "showing");
        Add("bring", "brings", "brought", "bringing");
        Add("fire", "fires", "fired", "firing");
        Add("load", "loads", "loaded", "loading");
        Add("run", "runs", "ran", "running");
        Add("move", "moves", "moved", "moving");
        Add("restore", "restores", "restored", "restoring");
        Add("snap", "snaps", "snapped", "snapping");
        Add("center", "centers", "centered", "centering", "centres", "centred", "centring");
        Add("pin", "pins", "pinned", "pinning");
        Add("unpin", "unpins", "unpinned", "unpinning");
        Add("skip", "skips", "skipped", "skipping");
        Add("stop", "stops", "stopped", "stopping");
        Add("cancel", "cancels", "cancelled", "canceled", "cancelling", "canceling");
        Add("abort", "aborts", "aborted", "aborting");
        Add("search", "searches", "searched", "searching");
        Add("google", "googles", "googled", "googling");
        Add("calculate", "calculates", "calculated", "calculating");
        Add("compute", "computes", "computed", "computing");
        Add("work", "works", "worked", "working");
        Add("change", "changes", "changed", "changing");
        Add("increase", "increases", "increased", "increasing");
        Add("decrease", "decreases", "decreased", "decreasing");
        Add("raise", "raises", "raised", "raising");
        Add("lower", "lowers", "lowered", "lowering");
        Add("empty", "empties", "emptied", "emptying");
        Add("hibernate", "hibernates", "hibernated", "hibernating");
        Add("reboot", "reboots", "rebooted", "rebooting");
        Add("shut", "shuts");
        Add("sign", "signs", "signed", "signing");
        Add("log", "logs", "logged", "logging");
        Add("create", "creates", "created", "creating");
        Add("begin", "begins", "began", "begun", "beginning");
        Add("remove", "removes", "removed", "removing");
        Add("delete", "deletes", "deleted", "deleting");
        Add("check", "checks", "checked", "checking");
        Add("capture", "captures", "captured", "capturing");
        return map;
    }

    private static (string Form, string Canonical)[] BuildTypoForms()
    {
        var list = new List<(string, string)>();
        foreach (var pair in LeadingVerbForms) list.Add((pair.Key, pair.Value));
        foreach (var verb in CanonicalVerbs) list.Add((verb, verb));
        return list.OrderByDescending(item => item.Item1.Length).ThenBy(item => item.Item1, StringComparer.Ordinal).ToArray();
    }

    private static bool IsAdjacentTransposition(string a, string b)
    {
        if (a.Length != b.Length || a.Length < 2) return false;
        for (var i = 0; i < a.Length - 1; i++)
        {
            if (a[i] == b[i]) continue;
            if (a[i] != b[i + 1] || a[i + 1] != b[i]) return false;
            for (var j = i + 2; j < a.Length; j++)
            {
                if (a[j] != b[j]) return false;
            }
            return true;
        }
        return false;
    }

    /// <summary>Damerau-Levenshtein distance of exactly one: one substitution, one adjacent transposition, or one insertion/deletion.</summary>
    private static bool IsOneEditApart(string a, string b)
    {
        if (string.Equals(a, b, StringComparison.Ordinal)) return false;
        if (a.Length == b.Length)
        {
            var first = -1;
            var second = -1;
            for (var i = 0; i < a.Length; i++)
            {
                if (a[i] == b[i]) continue;
                if (first < 0) first = i;
                else if (second < 0) second = i;
                else return false;
            }
            if (first < 0) return false;
            if (second < 0) return true; // one substitution
            return second == first + 1 && a[first] == b[second] && a[second] == b[first]; // one adjacent transposition
        }
        if (Math.Abs(a.Length - b.Length) != 1) return false;
        var shorter = a.Length < b.Length ? a : b;
        var longer = a.Length < b.Length ? b : a;
        var shortIndex = 0;
        var longIndex = 0;
        var skipped = false;
        while (shortIndex < shorter.Length && longIndex < longer.Length)
        {
            if (shorter[shortIndex] == longer[longIndex]) { shortIndex++; longIndex++; continue; }
            if (skipped) return false;
            skipped = true;
            longIndex++;
        }
        return true;
    }
}
