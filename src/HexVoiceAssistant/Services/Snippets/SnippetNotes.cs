namespace HexVoiceAssistant;

/// <summary>One saved snippet: the spoken name plus the text that is inserted or copied.</summary>
public sealed record SnippetEntry(string Id, string Name, string Content);

/// <summary>One quick voice note (free text, no title).</summary>
public sealed record NoteEntry(string Id, string Content);

/// <summary>
/// 0.53 local snippet library + quick voice notes. The whole library is one small JSON document under the app
/// data root (see <see cref="SnippetNoteStore"/>); it never leaves this PC.
/// </summary>
public sealed class SnippetNoteLibrary
{
    public SnippetNoteLibrary(IEnumerable<SnippetEntry>? snippets = null, IEnumerable<NoteEntry>? notes = null)
    {
        Snippets = (snippets ?? Array.Empty<SnippetEntry>()).ToArray();
        Notes = (notes ?? Array.Empty<NoteEntry>()).ToArray();
    }

    public IReadOnlyList<SnippetEntry> Snippets { get; }
    public IReadOnlyList<NoteEntry> Notes { get; }

    public static SnippetNoteLibrary Empty { get; } = new();

    public SnippetNoteLibrary WithSnippets(IEnumerable<SnippetEntry> snippets) => new(snippets, Notes);
    public SnippetNoteLibrary WithNotes(IEnumerable<NoteEntry> notes) => new(Snippets, notes);
}

/// <summary>Size/count caps enforced for the local snippets + notes file. Kept conservative so the JSON file stays small.</summary>
public static class SnippetNoteLimits
{
    public const int MaxSnippets = 200;
    public const int MaxNotes = 500;
    public const int MaxSnippetNameLength = 60;
    public const int MaxSnippetContentLength = 4000;
    public const int MaxNoteLength = 2000;
    public const int MaxIdLength = 64;
    /// <summary>Refuse to read a library file larger than this (roughly twice the maximum valid payload).</summary>
    public const long MaxFileBytes = 8_000_000;
}

/// <summary>
/// Pure validation and list-editing rules for snippets and notes. Nothing here touches disk or the UI; the store
/// and the management page use the same helpers so the file and the UI can never disagree about what is valid.
/// </summary>
public static class SnippetNoteValidator
{
    /// <summary>Display-name trim only (internal spacing and punctuation are preserved; matching uses a normalized key).</summary>
    public static string NormalizeName(string? name) => (name ?? string.Empty).Trim();

    /// <summary>Normalizes line endings to \n and trims outer whitespace; inner text and punctuation are preserved.</summary>
    public static string NormalizeContent(string? content)
    {
        if (string.IsNullOrEmpty(content)) return string.Empty;
        return content.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
    }

    public static string NewId() => Guid.NewGuid().ToString("N");

    public static bool IsValidId(string? id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > SnippetNoteLimits.MaxIdLength) return false;
        foreach (var ch in id)
        {
            if (!(char.IsLetterOrDigit(ch) || ch == '-' || ch == '_')) return false;
        }
        return true;
    }

    public static bool TryValidateName(string? rawName, out string name, out string error)
    {
        name = NormalizeName(rawName);
        if (name.Length == 0)
        {
            error = "A snippet name is required.";
            return false;
        }
        if (name.Length > SnippetNoteLimits.MaxSnippetNameLength)
        {
            error = "Snippet names can be at most " + SnippetNoteLimits.MaxSnippetNameLength + " characters.";
            return false;
        }
        var meaningful = false;
        foreach (var ch in name)
        {
            if (char.IsControl(ch))
            {
                error = "Snippet names can't contain line breaks or control characters.";
                return false;
            }
            if (char.IsLetterOrDigit(ch)) meaningful = true;
        }
        if (!meaningful)
        {
            error = "Snippet names need at least one letter or number.";
            return false;
        }
        error = string.Empty;
        return true;
    }

    public static bool TryValidateSnippetContent(string? rawContent, out string content, out string error) =>
        ValidateContent(rawContent, SnippetNoteLimits.MaxSnippetContentLength, "Snippet text", out content, out error);

    public static bool TryValidateNoteContent(string? rawContent, out string content, out string error) =>
        ValidateContent(rawContent, SnippetNoteLimits.MaxNoteLength, "Note text", out content, out error);

    private static bool ValidateContent(string? rawContent, int maxLength, string label, out string content, out string error)
    {
        content = NormalizeContent(rawContent);
        if (content.Length == 0)
        {
            error = label + " is required.";
            return false;
        }
        if (content.Length > maxLength)
        {
            error = label + " can be at most " + maxLength + " characters.";
            return false;
        }
        foreach (var ch in content)
        {
            if (char.IsControl(ch) && ch != '\n' && ch != '\t')
            {
                error = label + " can't contain control characters.";
                return false;
            }
        }
        error = string.Empty;
        return true;
    }

    /// <summary>Validates a complete library: caps, stable unique ids, valid content and unique snippet names.</summary>
    public static bool TryValidateLibrary(SnippetNoteLibrary? library, out string error)
    {
        if (library is null)
        {
            error = "The snippet library is missing.";
            return false;
        }
        if (library.Snippets is null || library.Notes is null)
        {
            error = "The snippet library is incomplete.";
            return false;
        }
        if (library.Snippets.Count > SnippetNoteLimits.MaxSnippets)
        {
            error = "You can save up to " + SnippetNoteLimits.MaxSnippets + " snippets.";
            return false;
        }
        if (library.Notes.Count > SnippetNoteLimits.MaxNotes)
        {
            error = "You can keep up to " + SnippetNoteLimits.MaxNotes + " notes.";
            return false;
        }

        var snippetIds = new HashSet<string>(StringComparer.Ordinal);
        var snippetNames = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < library.Snippets.Count; i++)
        {
            var snippet = library.Snippets[i];
            if (snippet is null)
            {
                error = "Snippet " + (i + 1) + " is empty.";
                return false;
            }
            if (!IsValidId(snippet.Id))
            {
                error = "Snippet " + (i + 1) + " has an invalid id.";
                return false;
            }
            if (!snippetIds.Add(snippet.Id))
            {
                error = "Snippet " + (i + 1) + " has a duplicate id.";
                return false;
            }
            if (!TryValidateName(snippet.Name, out var name, out var nameError))
            {
                error = "Snippet " + (i + 1) + ": " + nameError;
                return false;
            }
            var nameKey = SnippetNoteMatcher.NameKey(name);
            if (nameKey.Length == 0)
            {
                error = "Snippet " + (i + 1) + ": the name needs at least one letter or number.";
                return false;
            }
            if (!snippetNames.Add(nameKey))
            {
                error = "Snippet " + (i + 1) + " has the same name as another snippet.";
                return false;
            }
            if (!TryValidateSnippetContent(snippet.Content, out _, out var contentError))
            {
                error = "Snippet " + (i + 1) + ": " + contentError;
                return false;
            }
        }

        var noteIds = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < library.Notes.Count; i++)
        {
            var note = library.Notes[i];
            if (note is null)
            {
                error = "Note " + (i + 1) + " is empty.";
                return false;
            }
            if (!IsValidId(note.Id))
            {
                error = "Note " + (i + 1) + " has an invalid id.";
                return false;
            }
            if (!noteIds.Add(note.Id))
            {
                error = "Note " + (i + 1) + " has a duplicate id.";
                return false;
            }
            if (!TryValidateNoteContent(note.Content, out _, out var contentError))
            {
                error = "Note " + (i + 1) + ": " + contentError;
                return false;
            }
        }

        error = string.Empty;
        return true;
    }

    /// <summary>Appends a validated snippet with a stable id. Fails without changing the library for duplicates/caps.</summary>
    public static bool TryAddSnippet(SnippetNoteLibrary library, string? name, string? content, out SnippetEntry? entry,
        out SnippetNoteLibrary? updated, out string error, Func<string>? newId = null)
    {
        entry = null;
        updated = null;
        if (library is null)
        {
            error = "The snippet library is missing.";
            return false;
        }
        if (library.Snippets.Count >= SnippetNoteLimits.MaxSnippets)
        {
            error = "You can save up to " + SnippetNoteLimits.MaxSnippets + " snippets. Delete one before adding another.";
            return false;
        }
        if (!TryValidateName(name, out var cleanName, out error)) return false;
        if (!TryValidateSnippetContent(content, out var cleanContent, out error)) return false;
        var nameKey = SnippetNoteMatcher.NameKey(cleanName);
        for (var i = 0; i < library.Snippets.Count; i++)
        {
            var existing = library.Snippets[i];
            if (existing is not null && string.Equals(SnippetNoteMatcher.NameKey(existing.Name), nameKey, StringComparison.Ordinal))
            {
                error = "You already have a snippet named \"" + cleanName + "\". Delete or rename it first.";
                return false;
            }
        }
        var id = (newId ?? NewId)();
        if (!IsValidId(id) || library.Snippets.Any(item => item is not null && string.Equals(item.Id, id, StringComparison.Ordinal)))
        {
            error = "A unique snippet id could not be created.";
            return false;
        }
        entry = new SnippetEntry(id, cleanName, cleanContent);
        updated = library.WithSnippets(library.Snippets.Append(entry).ToArray());
        error = string.Empty;
        return true;
    }

    /// <summary>Updates an existing snippet in place, keeping its id and list position.</summary>
    public static bool TryUpdateSnippet(SnippetNoteLibrary library, string? id, string? name, string? content,
        out SnippetEntry? entry, out SnippetNoteLibrary? updated, out string error)
    {
        entry = null;
        updated = null;
        if (library is null)
        {
            error = "The snippet library is missing.";
            return false;
        }
        var index = FindSnippetIndexById(library, id);
        if (index < 0)
        {
            error = "That snippet no longer exists.";
            return false;
        }
        if (!TryValidateName(name, out var cleanName, out error)) return false;
        if (!TryValidateSnippetContent(content, out var cleanContent, out error)) return false;
        var nameKey = SnippetNoteMatcher.NameKey(cleanName);
        for (var i = 0; i < library.Snippets.Count; i++)
        {
            if (i == index) continue;
            var other = library.Snippets[i];
            if (other is not null && string.Equals(SnippetNoteMatcher.NameKey(other.Name), nameKey, StringComparison.Ordinal))
            {
                error = "You already have another snippet named \"" + cleanName + "\".";
                return false;
            }
        }
        entry = new SnippetEntry(library.Snippets[index].Id, cleanName, cleanContent);
        var list = library.Snippets.ToArray();
        list[index] = entry;
        updated = library.WithSnippets(list);
        error = string.Empty;
        return true;
    }

    public static bool TryDeleteSnippet(SnippetNoteLibrary library, string? id, out SnippetEntry? removed,
        out SnippetNoteLibrary? updated, out string error)
    {
        removed = null;
        updated = null;
        if (library is null)
        {
            error = "The snippet library is missing.";
            return false;
        }
        var index = FindSnippetIndexById(library, id);
        if (index < 0)
        {
            error = "That snippet no longer exists.";
            return false;
        }
        removed = library.Snippets[index];
        updated = library.WithSnippets(library.Snippets.Where((_, i) => i != index).ToArray());
        error = string.Empty;
        return true;
    }

    public static bool TryAddNote(SnippetNoteLibrary library, string? content, out NoteEntry? entry,
        out SnippetNoteLibrary? updated, out string error, Func<string>? newId = null)
    {
        entry = null;
        updated = null;
        if (library is null)
        {
            error = "The snippet library is missing.";
            return false;
        }
        if (library.Notes.Count >= SnippetNoteLimits.MaxNotes)
        {
            error = "You can keep up to " + SnippetNoteLimits.MaxNotes + " notes. Delete one before adding another.";
            return false;
        }
        if (!TryValidateNoteContent(content, out var cleanContent, out error)) return false;
        var id = (newId ?? NewId)();
        if (!IsValidId(id) || library.Notes.Any(item => item is not null && string.Equals(item.Id, id, StringComparison.Ordinal)))
        {
            error = "A unique note id could not be created.";
            return false;
        }
        entry = new NoteEntry(id, cleanContent);
        updated = library.WithNotes(library.Notes.Append(entry).ToArray());
        error = string.Empty;
        return true;
    }

    public static bool TryUpdateNote(SnippetNoteLibrary library, string? id, string? content,
        out NoteEntry? entry, out SnippetNoteLibrary? updated, out string error)
    {
        entry = null;
        updated = null;
        if (library is null)
        {
            error = "The snippet library is missing.";
            return false;
        }
        var index = FindNoteIndexById(library, id);
        if (index < 0)
        {
            error = "That note no longer exists.";
            return false;
        }
        if (!TryValidateNoteContent(content, out var cleanContent, out error)) return false;
        entry = new NoteEntry(library.Notes[index].Id, cleanContent);
        var list = library.Notes.ToArray();
        list[index] = entry;
        updated = library.WithNotes(list);
        error = string.Empty;
        return true;
    }

    public static bool TryDeleteNote(SnippetNoteLibrary library, string? id, out NoteEntry? removed,
        out SnippetNoteLibrary? updated, out string error)
    {
        removed = null;
        updated = null;
        if (library is null)
        {
            error = "The snippet library is missing.";
            return false;
        }
        var index = FindNoteIndexById(library, id);
        if (index < 0)
        {
            error = "That note no longer exists.";
            return false;
        }
        removed = library.Notes[index];
        updated = library.WithNotes(library.Notes.Where((_, i) => i != index).ToArray());
        error = string.Empty;
        return true;
    }

    private static int FindSnippetIndexById(SnippetNoteLibrary library, string? id)
    {
        if (string.IsNullOrEmpty(id)) return -1;
        for (var i = 0; i < library.Snippets.Count; i++)
        {
            var item = library.Snippets[i];
            if (item is not null && string.Equals(item.Id, id, StringComparison.Ordinal)) return i;
        }
        return -1;
    }

    private static int FindNoteIndexById(SnippetNoteLibrary library, string? id)
    {
        if (string.IsNullOrEmpty(id)) return -1;
        for (var i = 0; i < library.Notes.Count; i++)
        {
            var item = library.Notes[i];
            if (item is not null && string.Equals(item.Id, id, StringComparison.Ordinal)) return i;
        }
        return -1;
    }
}

/// <summary>
/// Spoken-name and note-query matching shared by voice commands and the page. Snippet names are exact after
/// case/punctuation normalization; a leading article ("my", "the", "a", "an") may be added or omitted when
/// no exact name exists ("insert email" finds "my email"). Notes match on normalized content: exact matches win,
/// otherwise every word/phrase of two or more characters may match anywhere in the note.
/// </summary>
public static class SnippetNoteMatcher
{
    private static readonly string[] LeadingFillers = { "my ", "the ", "a ", "an " };

    public static string NameKey(string? name) => VoiceCommandText.Normalize(name);

    public static string StripLeadingFillers(string? normalizedKey)
    {
        var key = normalizedKey ?? string.Empty;
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var filler in LeadingFillers)
            {
                if (!key.StartsWith(filler, StringComparison.Ordinal)) continue;
                key = key[filler.Length..].TrimStart();
                changed = true;
                break;
            }
        }
        return key.Trim();
    }

    /// <summary>Returns the snippet index for a spoken name, or -1 when missing/ambiguous.</summary>
    public static int FindSnippetIndex(SnippetNoteLibrary library, string? spokenName)
    {
        ArgumentNullException.ThrowIfNull(library);
        var key = NameKey(spokenName);
        if (key.Length == 0) return -1;
        for (var i = 0; i < library.Snippets.Count; i++)
        {
            var snippet = library.Snippets[i];
            if (snippet is not null && string.Equals(NameKey(snippet.Name), key, StringComparison.Ordinal)) return i;
        }
        var stripped = StripLeadingFillers(key);
        if (stripped.Length == 0) return -1;
        var match = -1;
        for (var i = 0; i < library.Snippets.Count; i++)
        {
            var snippet = library.Snippets[i];
            if (snippet is null) continue;
            if (!string.Equals(StripLeadingFillers(NameKey(snippet.Name)), stripped, StringComparison.Ordinal)) continue;
            if (match >= 0) return -1; // ambiguous after filler stripping: never guess
            match = i;
        }
        return match;
    }

    /// <summary>Returns zero-based note indexes matching a spoken query: exact normalized content first, else substring matches (2+ chars).</summary>
    public static IReadOnlyList<int> FindNoteIndexes(SnippetNoteLibrary library, string? query)
    {
        ArgumentNullException.ThrowIfNull(library);
        var key = VoiceCommandText.Normalize(query);
        if (key.Length == 0) return Array.Empty<int>();
        var stripped = StripLeadingFillers(key);
        var exact = new List<int>();
        var partial = new List<int>();
        for (var i = 0; i < library.Notes.Count; i++)
        {
            var note = library.Notes[i];
            if (note is null) continue;
            var contentKey = VoiceCommandText.Normalize(note.Content);
            if (!Matches(contentKey, key) && !(stripped.Length > 0 && Matches(contentKey, stripped))) continue;
            if (contentKey == key || (stripped.Length > 0 && contentKey == stripped)) exact.Add(i);
            else partial.Add(i);
        }
        return exact.Count > 0 ? exact : partial;
    }

    private static bool Matches(string contentKey, string query) =>
        contentKey == query || (query.Length >= 2 && contentKey.Contains(query, StringComparison.Ordinal));
}
