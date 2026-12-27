using System.Globalization;
using System.Text.RegularExpressions;

namespace HexVoiceAssistant;

/// <summary>What one spoken snippets/notes utterance asks the service to do.</summary>
public enum SnippetNoteCommandKind
{
    None,
    /// <summary>"save this as my address" — the clipboard text becomes the snippet text.</summary>
    SaveSnippetFromClipboard,
    /// <summary>"save my email as you@example.com" / "save snippet signature: ..." — name + text spoken together.</summary>
    SaveSnippet,
    /// <summary>"insert my email" / "paste my address" — clipboard write + Ctrl+V into the focused app. ("use <name>" is reserved for audio output devices.)</summary>
    InsertSnippet,
    /// <summary>"copy my email" — write the snippet text to the clipboard without pasting.</summary>
    CopySnippet,
    /// <summary>"delete snippet my email" — explicit snippet deletion (Name empty asks which snippet).</summary>
    DeleteSnippet,
    /// <summary>"delete my email" — try a snippet name first, otherwise match a note by its words.</summary>
    DeleteNamed,
    /// <summary>"what are my snippets?" — list snippet names (never text).</summary>
    ListSnippets,
    /// <summary>"note that ..." / "remember that ..." / "add a note ..." — save a quick note.</summary>
    AddNote,
    /// <summary>"what are my notes?" / "read my notes" — read back the saved notes.</summary>
    ReadNotes,
    /// <summary>"delete note 2" / "delete the last note" / "delete the note about ..." — Name holds the words query.</summary>
    DeleteNote,
    /// <summary>"delete all notes" and similar bulk requests are refused; management stays on the page.</summary>
    RefuseBulkDelete,
}

/// <summary>
/// One parsed snippets/notes command. <see cref="HistoryTranscript"/> is the privacy-safe wording to put in the
/// recent-commands history: it never carries snippet text or note content for commands whose spoken sentence did.
/// </summary>
public sealed record SnippetNoteCommand(
    SnippetNoteCommandKind Kind,
    string Name = "",
    string Content = "",
    int NoteNumber = 0,
    bool LastNote = false,
    string HistoryTranscript = "")
{
    public static SnippetNoteCommand None { get; } = new(SnippetNoteCommandKind.None);
}

/// <summary>
/// 0.53 pure phrase reader for local snippets + quick voice notes. It works on the raw transcript so note text and
/// snippet text keep their casing and punctuation; intent words are matched case-insensitively after wake/politeness
/// lead-ins are removed. Snippet names normalize case/punctuation through <see cref="VoiceCommandText.Normalize"/>.
///
/// Snippets: "save this as NAME" (clipboard text), "save NAME as TEXT", "save snippet NAME as TEXT" /
/// "save snippet NAME: TEXT", "save snippet NAME" (clipboard), "insert/paste/type/write NAME", "copy NAME"
/// (also "... to the clipboard"), "delete/remove snippet NAME", "delete NAME", "what are my snippets?".
/// Notes: "note that TEXT", "remember that TEXT", "remember TEXT", "add/make/take/write a note TEXT|: TEXT",
/// "note down TEXT", "what are my notes?", "read my notes", "delete note 2", "delete the last note",
/// "delete the note about WORDS", "delete WORDS note", and generic "delete WORDS" (snippet name first, then note).
/// Bulk deletion is refused (never performed by voice).
/// </summary>
public static class SnippetNoteCommandParser
{
    private const RegexOptions Options = RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;

    private static readonly Regex WakeWord = new(@"^(?:hey computer|okay computer|ok computer|computer)(?:\s*[,;:]\s*|\s+)", Options);
    private static readonly Regex PoliteLeadIn = new(@"^(?:(?:please|can you|could you|would you|i want you to|i need you to)(?:\s*[,;:]\s*|\s+))+", Options);
    private static readonly Regex TrailingSoftener = new(@"(?:\s+(?:for me|please))+\s*[.!?]?\s*$", Options);
    // For dictated note content, trim only trailing "please" politeness (with optional comma). "for me" is kept.
    private static readonly Regex NoteTrailingPlease = new(@"(?:\s*,\s*please|\s+please)+\s*[.!?]?\s*$", Options);

    private static readonly Regex AddNoteRegex = new(
        @"^(?:(?:make|take|write|add|save|create)\s+(?:(?:a|me|this|a\s+quick)\s+)?note(?!\w)|note(?:\s+down)?(?!\w)|remember(?!\w))(?:\s+(?:that|about|saying|to\s+say|to\s+self))?\s*[:\-\u2013\u2014,]?\s*(?<content>.*)$",
        Options);

    private static readonly Regex SaveFromClipboardRegex = new(
        @"^(?:save|store)\s+(?:(?:this|it|that)(?:\s+(?:text|snippet|clipboard\s+text))?|what\s+i\s+copied|what(?:'s|\s+is)\s+on\s+(?:the\s+)?clipboard|(?:the\s+)?clipboard(?:\s+(?:text|contents?))?)\s+as\s+(?<name>.+)$",
        Options);

    private static readonly Regex SaveSnippetCommandRegex = new(
        @"^(?:save|store|create|add)\s+(?:(?:a\s+)?new\s+|a\s+|the\s+)?snippet\s+(?<rest>.+)$", Options);

    private static readonly Regex NameContentSplit = new(
        @"^(?<name>.+?)(?:\s+as\s+|\s+is\s+|\s+says\s+|\s*:\s*|\s*=\s*)(?<content>.+)$", Options);

    private static readonly Regex SaveNamedRegex = new(
        @"^(?:save|store)\s+(?<name>.+?)(?:\s+as\s+|\s*:\s*|\s*=\s*)(?<content>.+)$", Options);

    private static readonly Regex InsertSnippetRegex = new(
        @"^(?:insert|paste|type|write|add|put|drop)\s+(?:(?:the|a|an)\s+)?(?:snippet\s+)?(?<name>.+?)(?:\s+(?:here|there|now|in\s+here|in(?:to)?\s+(?:the\s+|my\s+|this\s+)?(?:(?:currently\s+|current\s+|focused\s+|active\s+)*)(?:app|window|field|box|text\s*box|text\s*field|document)))?$",
        Options);

    // "put/copy X on the clipboard" must be checked before the insert form (which also accepts "put X here").
    private static readonly Regex CopyToClipboardRegex = new(
        @"^(?:copy|put)\s+(?:(?:the|a|an)\s+)?(?:snippet\s+)?(?<name>.+?)\s+(?:to|on|in|onto)\s+(?:the\s+)?clipboard$",
        Options);

    private static readonly Regex CopySnippetRegex = new(
        @"^copy\s+(?:(?:the|a|an)\s+)?(?:snippet\s+)?(?<name>.+)$",
        Options);

    private static readonly Regex DeleteNoteByOrdinalRegex = new(
        @"^(?:delete|remove|forget|erase)\s+(?:(?:the|my|a)\s+)?(?:(?<ordinal>first|second|third|fourth|fifth|sixth|seventh|eighth|ninth|tenth|last)\s+)?(?:voice\s+)?note(?:\s+(?:number|no\.?|#))?(?:\s+(?<rest>.+))?$",
        Options);

    private static readonly Regex DeleteNamedNoteRegex = new(
        @"^(?:delete|remove|forget|erase)\s+(?<query>.+?)\s+(?:voice\s+)?note$", Options);

    private static readonly Regex SnippetOnlyDeleteRegex = new(
        @"^(?:delete|remove|forget|erase)\s+(?:(?:the|my|a|an)\s+)?snippet$", Options);

    private static readonly Regex DeleteSnippetRegex = new(
        @"^(?:delete|remove|forget|erase)\s+(?:(?:the|my|a|an)\s+)?snippet\s+(?<name>.+)$", Options);

    private static readonly Regex DeleteNamedSnippetRegex = new(
        @"^(?:delete|remove|forget|erase)\s+(?<name>.+?)\s+snippet$", Options);

    private static readonly Regex DeleteGenericRegex = new(
        @"^(?:delete|remove|forget|erase)\s+(?<name>.+)$", Options);

    private static readonly Regex BulkDeleteRegex = new(
        @"^(?:delete|remove|forget|erase|clear|wipe|reset)\s+(?:(?:all\s+of\s+my|all\s+of\s+the|all\s+of|all\s+my|all\s+the|all|my|the)\s+)*(?:(?:voice\s+)?(?:notes|snippets)|items|everything|all|library|data)(?:\s+and\s+(?:(?:all\s+of\s+my|all\s+of\s+the|all\s+of|all\s+my|all\s+the|all|my|the)\s+)*(?:(?:voice\s+)?(?:notes|snippets)))?$",
        Options);

    private static readonly Regex LeadingSnippetLabelRegex = new(@"^(?:(?:a|the|my)\s+)?snippet\s+(?:called|named)\s+", Options);
    private static readonly Regex LeadingCalledRegex = new(@"^(?:called|named)\s+", Options);
    private static readonly Regex TrailingSnippetWordRegex = new(@"\s+snippet$", Options);
    private static readonly Regex NoteQueryLeadRegex = new(@"^(?:about|saying|that\s+(?:says|reads)|which\s+(?:says|reads)|that|with)\s+", Options);

    private static readonly HashSet<string> ReadNotesPhrases = BuildReadNotesPhrases();
    private static readonly HashSet<string> ListSnippetsPhrases = BuildListSnippetsPhrases();

    private static readonly HashSet<string> GenericDeletePronouns = new(StringComparer.Ordinal)
    {
        "it", "that", "this", "them", "those", "these", "something", "anything", "nothing",
    };

    private static readonly HashSet<string> ArticleOnlyNames = new(StringComparer.Ordinal) { "my", "the", "a", "an" };

    private static readonly Dictionary<string, int> OrdinalNumbers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["first"] = 1, ["second"] = 2, ["third"] = 3, ["fourth"] = 4, ["fifth"] = 5,
        ["sixth"] = 6, ["seventh"] = 7, ["eighth"] = 8, ["ninth"] = 9, ["tenth"] = 10,
    };

    private static readonly Dictionary<string, int> WordNumbers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5,
        ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10,
    };

    /// <summary>Parses one transcript. Never throws for null/empty/punctuation-only input.</summary>
    public static SnippetNoteCommand Parse(string? transcript)
    {
        var text = Prepare(transcript);
        if (text.Length == 0) return SnippetNoteCommand.None;
        var normalized = VoiceCommandText.Normalize(text);
        if (normalized.Length == 0) return SnippetNoteCommand.None;

        if (ReadNotesPhrases.Contains(normalized)) return Make(SnippetNoteCommandKind.ReadNotes, transcript);
        if (ListSnippetsPhrases.Contains(normalized)) return Make(SnippetNoteCommandKind.ListSnippets, transcript);

        // ---- Notes: add (preserves the speaker's text and punctuation) ------------------------------------
        var noteMatch = AddNoteRegex.Match(text);
        if (noteMatch.Success)
        {
            var content = CleanContent(noteMatch.Groups["content"].Value);
            if (HasMeaningfulText(content)) return Make(SnippetNoteCommandKind.AddNote, transcript, content: content);
            // "note that", "remember that", "add a note" and "add a note:" ask for content: stay a note phrase and
            // never fall through to "insert/add <name>" or the unrelated-command fallback.
            return SnippetNoteCommand.None;
        }

        // ---- Snippets: save -------------------------------------------------------------------------------
        var clipboardMatch = SaveFromClipboardRegex.Match(text);
        if (clipboardMatch.Success)
            return Make(SnippetNoteCommandKind.SaveSnippetFromClipboard, transcript, name: CleanSnippetName(clipboardMatch.Groups["name"].Value));

        var snippetSaveMatch = SaveSnippetCommandRegex.Match(text);
        if (snippetSaveMatch.Success)
        {
            var rest = CleanContent(snippetSaveMatch.Groups["rest"].Value);
            if (rest.Length > 0)
            {
                if (TrySplitNameContent(rest, out var splitName, out var splitContent))
                    return Make(SnippetNoteCommandKind.SaveSnippet, transcript, splitName, splitContent);
                if (rest.StartsWith("as ", StringComparison.OrdinalIgnoreCase)) rest = rest[3..].Trim();
                return Make(SnippetNoteCommandKind.SaveSnippetFromClipboard, transcript, name: CleanSnippetName(rest));
            }
        }

        var namedSaveMatch = SaveNamedRegex.Match(text);
        if (namedSaveMatch.Success)
        {
            var name = CleanSnippetName(namedSaveMatch.Groups["name"].Value);
            var content = CleanContent(namedSaveMatch.Groups["content"].Value);
            if (HasMeaningfulText(name) && content.Length > 0)
                return Make(SnippetNoteCommandKind.SaveSnippet, transcript, name, content);
        }

        // ---- Snippets: insert / copy -----------------------------------------------------------------------
        var copyToClipboardMatch = CopyToClipboardRegex.Match(text);
        if (copyToClipboardMatch.Success)
        {
            var copyName = CleanSnippetName(copyToClipboardMatch.Groups["name"].Value);
            if (HasMeaningfulText(copyName)) return Make(SnippetNoteCommandKind.CopySnippet, transcript, name: copyName);
        }

        var insertMatch = InsertSnippetRegex.Match(text);
        if (insertMatch.Success)
        {
            var name = CleanSnippetName(insertMatch.Groups["name"].Value);
            if (HasMeaningfulText(name)) return Make(SnippetNoteCommandKind.InsertSnippet, transcript, name: name);
        }

        var copyMatch = CopySnippetRegex.Match(text);
        if (copyMatch.Success)
        {
            var name = CleanSnippetName(copyMatch.Groups["name"].Value);
            if (HasMeaningfulText(name)) return Make(SnippetNoteCommandKind.CopySnippet, transcript, name: name);
        }

        // ---- Notes: delete (must run before generic delete / explicit snippet delete) ----------------------
        var deleteNoteMatch = DeleteNoteByOrdinalRegex.Match(text);
        if (deleteNoteMatch.Success)
        {
            var ordinal = deleteNoteMatch.Groups["ordinal"].Value;
            if (string.Equals(ordinal, "last", StringComparison.OrdinalIgnoreCase))
                return Make(SnippetNoteCommandKind.DeleteNote, transcript, lastNote: true);
            if (ordinal.Length > 0 && OrdinalNumbers.TryGetValue(ordinal, out var ordinalNumber))
                return Make(SnippetNoteCommandKind.DeleteNote, transcript, noteNumber: ordinalNumber);
            var rest = CleanContent(deleteNoteMatch.Groups["rest"].Value);
            if (rest.Length == 0) return Make(SnippetNoteCommandKind.DeleteNote, transcript);
            if (TryParseNoteNumber(rest, out var directNumber))
                return Make(SnippetNoteCommandKind.DeleteNote, transcript, noteNumber: directNumber);
            var query = CleanNoteQuery(rest);
            if (VoiceCommandText.Normalize(query) is "all" or "everything")
                return Make(SnippetNoteCommandKind.RefuseBulkDelete, transcript);
            return Make(SnippetNoteCommandKind.DeleteNote, transcript, name: query);
        }

        var namedNoteMatch = DeleteNamedNoteRegex.Match(text);
        if (namedNoteMatch.Success)
        {
            var query = CleanNoteQuery(namedNoteMatch.Groups["query"].Value);
            if (VoiceCommandText.Normalize(query) is "all" or "everything")
                return Make(SnippetNoteCommandKind.RefuseBulkDelete, transcript);
            return Make(SnippetNoteCommandKind.DeleteNote, transcript, name: query);
        }

        // ---- Snippets: delete ------------------------------------------------------------------------------
        if (SnippetOnlyDeleteRegex.IsMatch(text)) return Make(SnippetNoteCommandKind.DeleteSnippet, transcript);

        var deleteSnippetMatch = DeleteSnippetRegex.Match(text);
        if (deleteSnippetMatch.Success)
        {
            var name = CleanSnippetName(deleteSnippetMatch.Groups["name"].Value);
            if (ArticleOnlyNames.Contains(NameKeyOrEmpty(name))) return Make(SnippetNoteCommandKind.DeleteSnippet, transcript);
            if (HasMeaningfulText(name)) return Make(SnippetNoteCommandKind.DeleteSnippet, transcript, name: name);
        }

        var namedSnippetMatch = DeleteNamedSnippetRegex.Match(text);
        if (namedSnippetMatch.Success)
        {
            var name = CleanSnippetName(namedSnippetMatch.Groups["name"].Value);
            if (ArticleOnlyNames.Contains(NameKeyOrEmpty(name))) return Make(SnippetNoteCommandKind.DeleteSnippet, transcript);
            if (HasMeaningfulText(name)) return Make(SnippetNoteCommandKind.DeleteSnippet, transcript, name: name);
        }

        // ---- Bulk deletion is never done by voice (and never guess between a snippet and a note) -----------
        if (BulkDeleteRegex.IsMatch(normalized)) return Make(SnippetNoteCommandKind.RefuseBulkDelete, transcript);

        // ---- Generic "delete X": snippet name first, then a unique note match (service resolves the order) --
        var genericMatch = DeleteGenericRegex.Match(text);
        if (genericMatch.Success)
        {
            var target = CleanContent(genericMatch.Groups["name"].Value);
            var targetKey = VoiceCommandText.Normalize(target);
            // "forget it" is the existing cancel command; short pronouns stay on their original paths.
            if (targetKey.Length == 0 || GenericDeletePronouns.Contains(targetKey)) return SnippetNoteCommand.None;
            if (targetKey is "everything" or "all" or "anything")
                return Make(SnippetNoteCommandKind.RefuseBulkDelete, transcript);
            return Make(SnippetNoteCommandKind.DeleteNamed, transcript, name: target);
        }

        return SnippetNoteCommand.None;
    }

    /// <summary>Strips wake words / polite lead-ins and trailing softeners while preserving the speaker's casing and punctuation.</summary>
    private static string Prepare(string? transcript)
    {
        if (string.IsNullOrWhiteSpace(transcript)) return string.Empty;
        var text = transcript.Replace('\u2019', '\'').Replace('\u2018', '\'').Trim();
        text = WakeWord.Replace(text, string.Empty);
        text = PoliteLeadIn.Replace(text, string.Empty);
        // Do not trim "for me" out of dictated note content; only trailing "please" is wrapper politeness.
        // "note that she bought a gift for me" must keep its final words.
        if (AddNoteRegex.IsMatch(text)) return NoteTrailingPlease.Replace(text, string.Empty).Trim();
        text = TrailingSoftener.Replace(text, string.Empty);
        return text.Trim();
    }

    private static SnippetNoteCommand Make(SnippetNoteCommandKind kind, string? originalTranscript, string name = "",
        string content = "", int noteNumber = 0, bool lastNote = false)
    {
        var original = (originalTranscript ?? string.Empty).Trim();
        return new SnippetNoteCommand(kind, name, content, noteNumber, lastNote, HistoryTranscript(original, kind, name));
    }

    /// <summary>
    /// History wording for one command: snippet text / note content / note search words are replaced with a marker
    /// so the in-memory recent-commands list never echoes them. Snippet names and counts are allowed (they are
    /// needed to make history readable and are what the activity log also records).
    /// </summary>
    private static string HistoryTranscript(string original, SnippetNoteCommandKind kind, string name)
    {
        switch (kind)
        {
            case SnippetNoteCommandKind.AddNote:
                return "add a note (content hidden)";
            case SnippetNoteCommandKind.SaveSnippet:
            {
                var clean = CleanSnippetName(name);
                return clean.Length == 0 ? "save snippet (text hidden)" : "save snippet \"" + clean + "\" (text hidden)";
            }
            case SnippetNoteCommandKind.DeleteNote:
                return "delete note (details hidden)";
            case SnippetNoteCommandKind.DeleteNamed:
                return "delete item (details hidden)";
            default:
                return original;
        }
    }

    private static bool TrySplitNameContent(string rest, out string name, out string content)
    {
        name = string.Empty;
        content = string.Empty;
        var match = NameContentSplit.Match(rest);
        if (!match.Success) return false;
        name = CleanSnippetName(match.Groups["name"].Value);
        content = CleanContent(match.Groups["content"].Value);
        return HasMeaningfulText(name) && content.Length > 0;
    }

    private static string CleanContent(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        while (text.Length >= 2 && AreMatchingQuotes(text[0], text[^1])) text = text[1..^1].Trim();
        return text;
    }

    private static bool AreMatchingQuotes(char first, char last) =>
        (first == '"' && last == '"') || (first == '\'' && last == '\'') ||
        ((first == '\u201C' || first == '\u2018') && (last == '\u201D' || last == '\u2019'));

    private static string CleanSnippetName(string? value)
    {
        var name = CleanContent(value);
        name = LeadingSnippetLabelRegex.Replace(name, string.Empty).Trim();
        name = LeadingCalledRegex.Replace(name, string.Empty).Trim();
        // "save this as a snippet" has no name: return empty so the service can ask for one. Check BEFORE the
        // trailing "snippet" word is stripped (otherwise "a snippet" would become the name "a").
        if (NameKeyOrEmpty(name) is "snippet" or "a snippet" or "the snippet" or "my snippet") return string.Empty;
        name = TrailingSnippetWordRegex.Replace(name, string.Empty).Trim();
        name = CleanContent(name);
        return name;
    }

    private static string CleanNoteQuery(string? value)
    {
        var query = CleanContent(value);
        query = NoteQueryLeadRegex.Replace(query, string.Empty).Trim();
        query = CleanContent(query);
        return VoiceCommandText.Normalize(query) is "it" or "that" or "this" or "the" or "a" or "an" or "one"
            ? string.Empty
            : query;
    }

    private static string NameKeyOrEmpty(string? name) => VoiceCommandText.Normalize(name);

    private static bool HasMeaningfulText(string? value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        foreach (var ch in value)
            if (char.IsLetterOrDigit(ch)) return true;
        return false;
    }

    private static bool TryParseNoteNumber(string? text, out int number)
    {
        number = 0;
        var value = (text ?? string.Empty).Trim();
        if (value.StartsWith('#')) value = value[1..].Trim();
        if (value.StartsWith("number ", StringComparison.OrdinalIgnoreCase)) value = value[7..].Trim();
        else if (value.StartsWith("no. ", StringComparison.OrdinalIgnoreCase)) value = value[4..].Trim();
        else if (value.StartsWith("no ", StringComparison.OrdinalIgnoreCase)) value = value[3..].Trim();
        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
        {
            if (parsed < 1) return false;
            number = parsed;
            return true;
        }
        return WordNumbers.TryGetValue(value, out number);
    }

    private static HashSet<string> BuildReadNotesPhrases()
    {
        var templates = new[]
        {
            "what are my notes", "what notes do i have", "what notes have i got", "what notes have i saved",
            "what have i noted", "what did i note", "what's in my notes", "whats in my notes",
            "read my notes", "read my notes out", "read my notes aloud", "read my notes out loud",
            "read out my notes", "read me my notes", "read me my notes out", "read notes", "read back my notes",
            "read my notes back", "show my notes", "show me my notes", "show notes", "list my notes",
            "list notes", "tell me my notes", "tell me what my notes are", "check my notes", "my notes",
        };
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var template in templates)
        {
            set.Add(VoiceCommandText.Normalize(template));
            if (template.Contains("notes", StringComparison.Ordinal))
                set.Add(VoiceCommandText.Normalize(template.Replace("notes", "voice notes")));
        }
        return set;
    }

    private static HashSet<string> BuildListSnippetsPhrases()
    {
        var templates = new[]
        {
            "what are my snippets", "what are my saved snippets", "what snippets do i have",
            "what snippets have i got", "what snippets have i saved", "what snippets are saved",
            "what's in my snippets", "whats in my snippets", "read my snippets", "read my snippets out",
            "read me my snippets", "read snippets", "read back my snippets", "show my snippets",
            "show me my snippets", "show snippets", "list my snippets", "list snippets",
            "list my saved snippets", "tell me my snippets", "tell me what my snippets are",
            "check my snippets", "my snippets",
        };
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var template in templates) set.Add(VoiceCommandText.Normalize(template));
        return set;
    }
}
