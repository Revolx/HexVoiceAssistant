using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HexVoiceAssistant;

/// <summary>
/// 0.53 local snippets + voice notes store. One versioned JSON document in the app data root
/// (<c>%LOCALAPPDATA%\HexVoiceAssistant\snippets-notes.json</c>, or <c>HEXVOICE_DATA_ROOT\snippets-notes.json</c>
/// when overridden), written with a same-folder temp file + atomic replace and validated before every write.
/// The file contains user text, so nothing in this class writes snippet text or note content to the activity log.
/// On-disk schema (schemaVersion 1):
/// { "schemaVersion": 1, "snippets": [ { "id": "...", "name": "...", "content": "..." } ],
///   "notes": [ { "id": "...", "content": "..." } ] }.
/// </summary>
public static class SnippetNoteStore
{
    public const int SchemaVersion = 1;
    public const string FileName = "snippets-notes.json";
    private const int SaveAttempts = 5;
    private static readonly object Gate = new();
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Shared lock for atomic voice/UI load-modify-save sequences (re-entrant; Load/Save take it too).</summary>
    internal static object SyncRoot => Gate;

    /// <summary>Full path of the library document: <c>%LOCALAPPDATA%\HexVoiceAssistant\snippets-notes.json</c> by default.</summary>
    public static string FilePath => Path.Combine(AppPaths.DataRoot, FileName);

    /// <summary>
    /// Loads the library. A missing file is an empty library. Corrupt JSON, an unsupported schemaVersion, too many
    /// entries or invalid/oversized content throws <see cref="InvalidDataException"/> with a friendly message that
    /// never includes the library path or any snippet/note text.
    /// </summary>
    public static SnippetNoteLibrary Load()
    {
        lock (Gate)
        {
            var path = FilePath;
            if (!File.Exists(path)) return SnippetNoteLibrary.Empty;

            var length = new FileInfo(path).Length;
            if (length > SnippetNoteLimits.MaxFileBytes)
                throw Corrupt("the saved snippets and notes file is too large.");

            var json = File.ReadAllText(path, Utf8NoBom);
            if (json.Trim().Length == 0) throw Corrupt("the saved snippets and notes are empty.");

            SnippetNoteFile? document;
            try
            {
                document = JsonSerializer.Deserialize<SnippetNoteFile>(json, JsonOptions);
            }
            catch (JsonException)
            {
                throw Corrupt("the saved snippets and notes are not valid JSON.");
            }
            catch (NotSupportedException)
            {
                throw Corrupt("the saved snippets and notes are not valid JSON.");
            }

            if (document is null) throw Corrupt("the saved snippets and notes do not contain a library document.");
            if (document.SchemaVersion != SchemaVersion)
                throw Corrupt("unsupported schemaVersion " + document.SchemaVersion + "; expected " + SchemaVersion + ".");

            var snippetDtos = document.Snippets ?? new List<SnippetDto>();
            var noteDtos = document.Notes ?? new List<NoteDto>();
            if (snippetDtos.Count > SnippetNoteLimits.MaxSnippets)
                throw Corrupt("there are more than " + SnippetNoteLimits.MaxSnippets + " saved snippets.");
            if (noteDtos.Count > SnippetNoteLimits.MaxNotes)
                throw Corrupt("there are more than " + SnippetNoteLimits.MaxNotes + " saved notes.");

            var snippets = new List<SnippetEntry>(snippetDtos.Count);
            for (var i = 0; i < snippetDtos.Count; i++)
            {
                var dto = snippetDtos[i];
                if (dto is null) throw Corrupt("snippet " + (i + 1) + " is empty.");
                snippets.Add(new SnippetEntry(
                    (dto.Id ?? string.Empty).Trim(),
                    SnippetNoteValidator.NormalizeName(dto.Name),
                    SnippetNoteValidator.NormalizeContent(dto.Content)));
            }
            var notes = new List<NoteEntry>(noteDtos.Count);
            for (var i = 0; i < noteDtos.Count; i++)
            {
                var dto = noteDtos[i];
                if (dto is null) throw Corrupt("note " + (i + 1) + " is empty.");
                notes.Add(new NoteEntry((dto.Id ?? string.Empty).Trim(), SnippetNoteValidator.NormalizeContent(dto.Content)));
            }

            var library = new SnippetNoteLibrary(snippets, notes);
            if (!SnippetNoteValidator.TryValidateLibrary(library, out var validationError))
                throw Corrupt(validationError);
            return library;
        }
    }

    /// <summary>
    /// Normalizes, validates and persists the complete library (replacing the whole document atomically). Throws
    /// <see cref="ArgumentException"/> for invalid content without touching disk; IO failures propagate after the
    /// temp file is cleaned up and the previous document is kept.
    /// </summary>
    public static void Save(SnippetNoteLibrary library)
    {
        ArgumentNullException.ThrowIfNull(library);

        var snippets = new List<SnippetEntry>(library.Snippets.Count);
        foreach (var snippet in library.Snippets)
        {
            if (snippet is null) throw new ArgumentException("A snippet cannot be null.", nameof(library));
            snippets.Add(new SnippetEntry(
                (snippet.Id ?? string.Empty).Trim(),
                SnippetNoteValidator.NormalizeName(snippet.Name),
                SnippetNoteValidator.NormalizeContent(snippet.Content)));
        }
        var notes = new List<NoteEntry>(library.Notes.Count);
        foreach (var note in library.Notes)
        {
            if (note is null) throw new ArgumentException("A note cannot be null.", nameof(library));
            notes.Add(new NoteEntry((note.Id ?? string.Empty).Trim(), SnippetNoteValidator.NormalizeContent(note.Content)));
        }

        var normalized = new SnippetNoteLibrary(snippets, notes);
        if (!SnippetNoteValidator.TryValidateLibrary(normalized, out var validationError))
            throw new ArgumentException(validationError, nameof(library));

        var document = new SnippetNoteFile
        {
            SchemaVersion = SchemaVersion,
            Snippets = snippets.Select(snippet => new SnippetDto { Id = snippet.Id, Name = snippet.Name, Content = snippet.Content }).ToList(),
            Notes = notes.Select(note => new NoteDto { Id = note.Id, Content = note.Content }).ToList(),
        };
        var json = JsonSerializer.Serialize(document, JsonOptions);
        var path = FilePath;
        var directory = Path.GetDirectoryName(path) ?? throw new InvalidOperationException("The snippets and notes file path has no directory.");
        Directory.CreateDirectory(directory);

        lock (Gate)
        {
            for (var attempt = 0; ; attempt++)
            {
                var temp = Path.Combine(directory, FileName + "." + Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    File.WriteAllText(temp, json, Utf8NoBom);
                    File.Move(temp, path, overwrite: true);
                    return;
                }
                catch (Exception ex) when (attempt < SaveAttempts - 1 && ex is IOException or UnauthorizedAccessException)
                {
                    TryDelete(temp);
                    Thread.Sleep(30 * (attempt + 1));
                }
                catch
                {
                    TryDelete(temp);
                    throw;
                }
            }
        }
    }

    private static InvalidDataException Corrupt(string reason) =>
        new("Snippets & notes could not be loaded: " + reason + " Reset the saved snippets and notes and try again.");

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort cleanup of the sibling temp file; the target document was never modified.
        }
    }

    private sealed class SnippetNoteFile
    {
        public int SchemaVersion { get; set; }
        public List<SnippetDto>? Snippets { get; set; }
        public List<NoteDto>? Notes { get; set; }
    }

    private sealed class SnippetDto
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string? Content { get; set; }
    }

    private sealed class NoteDto
    {
        public string? Id { get; set; }
        public string? Content { get; set; }
    }
}
