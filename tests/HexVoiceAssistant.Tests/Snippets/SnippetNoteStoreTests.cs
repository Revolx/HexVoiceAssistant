using System.Text;
using System.Text.Json;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

// SnippetNoteStore resolves AppPaths.DataRoot from the process-wide HEXVOICE_DATA_ROOT override, so these tests share
// the non-parallel settings-store collection with the other environment-variable tests.
[Collection(SettingsStoreCollection.Name)]
public class SnippetNoteStoreTests
{
    private static string Doc(string snippetsJson, string notesJson = "[]") =>
        "{\"schemaVersion\":1,\"snippets\":" + snippetsJson + ",\"notes\":" + notesJson + "}";

    private static void WriteRaw(SnippetNoteTempData data, string json)
    {
        Directory.CreateDirectory(data.Root);
        File.WriteAllText(data.FilePath, json);
    }

    [Fact]
    public void FilePath_IsSnippetsNotesJsonUnderTheDataRoot()
    {
        using var data = new SnippetNoteTempData();
        Assert.Equal(Path.Combine(data.Root, "snippets-notes.json"), SnippetNoteStore.FilePath);
        Assert.Equal("snippets-notes.json", SnippetNoteStore.FileName);
        Assert.Equal(1, SnippetNoteStore.SchemaVersion);
    }

    [Fact]
    public void Load_MissingFile_ReturnsEmptyListWithoutCreatingAnything()
    {
        using var data = new SnippetNoteTempData();
        var library = SnippetNoteStore.Load();
        Assert.Empty(library.Snippets);
        Assert.Empty(library.Notes);
        Assert.False(File.Exists(data.FilePath));
        Assert.False(Directory.Exists(data.Root));
    }

    [Fact]
    public void SaveThenLoad_RoundTripsStableIdsOrderContentAndUnicode()
    {
        using var data = new SnippetNoteTempData();
        var original = new SnippetNoteLibrary(
            new[]
            {
                new SnippetEntry("s1", "my email", "you@example.com"),
                new SnippetEntry("s2", "my signature", "Best regards,\nMatt\n— Grüße"),
            },
            new[]
            {
                new NoteEntry("n1", "the parcel is at the door"),
                new NoteEntry("n2", "line one\nline two"),
            });
        SnippetNoteStore.Save(original);

        var loaded = SnippetNoteStore.Load();
        Assert.Equal(new[] { "s1", "s2" }, loaded.Snippets.Select(s => s.Id).ToArray());
        Assert.Equal(new[] { "n1", "n2" }, loaded.Notes.Select(n => n.Id).ToArray());
        Assert.Equal(original.Snippets.ToArray(), loaded.Snippets.ToArray());
        Assert.Equal(original.Notes.ToArray(), loaded.Notes.ToArray());

        // A second round-trip keeps the same stable ids: they are persisted, not regenerated.
        SnippetNoteStore.Save(loaded);
        var reloaded = SnippetNoteStore.Load();
        Assert.Equal(new[] { "s1", "s2" }, reloaded.Snippets.Select(s => s.Id).ToArray());
        Assert.Equal(new[] { "n1", "n2" }, reloaded.Notes.Select(n => n.Id).ToArray());
    }

    [Fact]
    public void Save_WritesReadableVersionedCamelCaseJsonWithoutBom()
    {
        using var data = new SnippetNoteTempData();
        SnippetNoteStore.Save(SnippetNoteFixtures.Library());
        var json = File.ReadAllText(data.FilePath);
        Assert.Contains("\n", json);
        Assert.Contains("\"schemaVersion\": 1", json);
        Assert.Contains("\"snippets\": [", json);
        Assert.Contains("\"notes\": [", json);
        Assert.Contains("\"name\": \"my email\"", json);
        Assert.DoesNotContain("SchemaVersion", json);
        Assert.DoesNotContain("Snippets", json);

        using var document = JsonDocument.Parse(json);
        Assert.Equal(1, document.RootElement.GetProperty("schemaVersion").GetInt32());
        var snippets = document.RootElement.GetProperty("snippets");
        Assert.Equal(JsonValueKind.Array, snippets.ValueKind);
        Assert.Equal(2, snippets.GetArrayLength());
        Assert.Equal("s1", snippets[0].GetProperty("id").GetString());
        Assert.Equal("my email", snippets[0].GetProperty("name").GetString());
        Assert.Equal("you@example.com", snippets[0].GetProperty("content").GetString());
        var notes = document.RootElement.GetProperty("notes");
        Assert.Equal(2, notes.GetArrayLength());
        Assert.Equal("n1", notes[0].GetProperty("id").GetString());
        Assert.Equal("the parcel is at the door", notes[0].GetProperty("content").GetString());

        var bytes = File.ReadAllBytes(data.FilePath);
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "snippets-notes.json should be UTF-8 without a BOM");
    }

    [Fact]
    public void Save_TrimsNamesContentAndNormalizesLineEndings()
    {
        using var data = new SnippetNoteTempData();
        SnippetNoteStore.Save(new SnippetNoteLibrary(
            new[] { new SnippetEntry(" s1 ", "  my email  ", "  line one\r\nline two  ") },
            new[] { new NoteEntry(" n1 ", "  note\r\nbody  ") }));

        var loaded = SnippetNoteStore.Load();
        Assert.Equal("s1", loaded.Snippets[0].Id);
        Assert.Equal("my email", loaded.Snippets[0].Name);
        Assert.Equal("line one\nline two", loaded.Snippets[0].Content);
        Assert.Equal("n1", loaded.Notes[0].Id);
        Assert.Equal("note\nbody", loaded.Notes[0].Content);
    }

    [Fact]
    public void Save_ReplacesTheWholeDocumentAndAcceptsAnEmptySet()
    {
        using var data = new SnippetNoteTempData();
        SnippetNoteStore.Save(SnippetNoteFixtures.Library());
        Assert.Equal(2, SnippetNoteStore.Load().Snippets.Count);

        SnippetNoteStore.Save(SnippetNoteFixtures.OneSnippet());
        var one = SnippetNoteStore.Load();
        Assert.Single(one.Snippets);
        Assert.Empty(one.Notes);

        SnippetNoteStore.Save(SnippetNoteLibrary.Empty);
        var empty = SnippetNoteStore.Load();
        Assert.Empty(empty.Snippets);
        Assert.Empty(empty.Notes);
        using var document = JsonDocument.Parse(File.ReadAllText(data.FilePath));
        Assert.Equal(0, document.RootElement.GetProperty("snippets").GetArrayLength());
        Assert.Equal(0, document.RootElement.GetProperty("notes").GetArrayLength());
    }

    [Fact]
    public void Save_LeavesOnlyTheTargetDocumentInTheDataRoot()
    {
        using var data = new SnippetNoteTempData();
        SnippetNoteStore.Save(SnippetNoteFixtures.Library());
        Assert.Equal(new[] { data.FilePath }, Directory.GetFiles(data.Root));
        Assert.Empty(Directory.GetFiles(data.Root, "*.tmp"));
    }

    [Theory]
    [InlineData("{ this is not json")]
    [InlineData("{\"schemaVersion\":1,\"snippets\":[")]
    [InlineData("{\"schemaVersion\":1,\"snippets\":[{\"id\":\"s1\",\"name\":\"my email\",\"content\":\"SECRET-VALUE\"")]
    public void Load_CorruptJson_ThrowsFriendlyExceptionWithoutPathOrContent(string json)
    {
        using var data = new SnippetNoteTempData();
        WriteRaw(data, json);
        var error = Assert.Throws<InvalidDataException>(() => SnippetNoteStore.Load());
        Assert.Contains("Snippets & notes could not be loaded", error.Message);
        Assert.Contains("Reset the saved snippets and notes and try again", error.Message);
        Assert.DoesNotContain("SECRET-VALUE", error.Message);
        Assert.DoesNotContain("snippets-notes.json", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(data.Root, error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \r\n\t ")]
    public void Load_EmptyOrWhitespaceFile_ThrowsFriendlyException(string json)
    {
        using var data = new SnippetNoteTempData();
        WriteRaw(data, json);
        var error = Assert.Throws<InvalidDataException>(() => SnippetNoteStore.Load());
        Assert.Contains("empty", error.Message);
        Assert.DoesNotContain(data.Root, error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    public void Load_NonDocumentJson_ThrowsFriendlyException(string json)
    {
        using var data = new SnippetNoteTempData();
        WriteRaw(data, json);
        var error = Assert.Throws<InvalidDataException>(() => SnippetNoteStore.Load());
        Assert.Contains("Snippets & notes could not be loaded", error.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(-1)]
    public void Load_UnsupportedSchemaVersion_ThrowsFriendlyException(int version)
    {
        using var data = new SnippetNoteTempData();
        WriteRaw(data, "{\"schemaVersion\":" + version + ",\"snippets\":[],\"notes\":[]}");
        var error = Assert.Throws<InvalidDataException>(() => SnippetNoteStore.Load());
        Assert.Contains("unsupported schemaVersion", error.Message);
        Assert.Contains(version.ToString(), error.Message);
    }

    [Fact]
    public void Load_MissingArrays_ReturnsEmptyLibrary()
    {
        using var data = new SnippetNoteTempData();
        WriteRaw(data, "{\"schemaVersion\":1}");
        var loaded = SnippetNoteStore.Load();
        Assert.Empty(loaded.Snippets);
        Assert.Empty(loaded.Notes);
    }

    [Theory]
    [InlineData("[{\"name\":\"x\",\"content\":\"y\"}]", "invalid id")]
    [InlineData("[{\"id\":\"bad id\",\"name\":\"x\",\"content\":\"y\"}]", "invalid id")]
    [InlineData("[{\"id\":\"s1\",\"name\":\"x\",\"content\":\"y\"},{\"id\":\"s1\",\"name\":\"z\",\"content\":\"w\"}]", "duplicate id")]
    [InlineData("[{\"id\":\"s1\",\"name\":\"My Email\",\"content\":\"y\"},{\"id\":\"s2\",\"name\":\"my email!\",\"content\":\"w\"}]", "same name")]
    [InlineData("[{\"id\":\"s1\",\"name\":\"x\"}]", "required")]
    [InlineData("[null]", "empty")]
    public void Load_InvalidSnippets_ThrowFriendlyException(string snippetsJson, string expectedReason)
    {
        using var data = new SnippetNoteTempData();
        WriteRaw(data, Doc(snippetsJson));
        var error = Assert.Throws<InvalidDataException>(() => SnippetNoteStore.Load());
        Assert.Contains(expectedReason, error.Message);
        Assert.DoesNotContain(data.Root, error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Load_InvalidNotesAndOverlongContent_ThrowFriendlyException()
    {
        using var data = new SnippetNoteTempData();
        WriteRaw(data, Doc("[]", "[{\"id\":\"n1\",\"content\":\"\"}]"));
        var empty = Assert.Throws<InvalidDataException>(() => SnippetNoteStore.Load());
        Assert.Contains("Note 1", empty.Message);

        WriteRaw(data, Doc("[{\"id\":\"s1\",\"name\":\"x\",\"content\":\"" + new string('x', SnippetNoteLimits.MaxSnippetContentLength + 1) + "\"}]"));
        var tooLong = Assert.Throws<InvalidDataException>(() => SnippetNoteStore.Load());
        Assert.Contains(SnippetNoteLimits.MaxSnippetContentLength.ToString(), tooLong.Message);
        Assert.DoesNotContain(new string('x', 64), tooLong.Message);
    }

    [Fact]
    public void Load_TooManySnippetsOrNotes_ThrowsFriendlyException()
    {
        using var data = new SnippetNoteTempData();
        var tooManySnippets = JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            snippets = Enumerable.Range(0, SnippetNoteLimits.MaxSnippets + 1).Select(i => new { id = "s" + i, name = "name " + i, content = "text" }),
            notes = Array.Empty<object>(),
        });
        WriteRaw(data, tooManySnippets);
        var error = Assert.Throws<InvalidDataException>(() => SnippetNoteStore.Load());
        Assert.Contains(SnippetNoteLimits.MaxSnippets.ToString(), error.Message);

        var tooManyNotes = JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            snippets = Array.Empty<object>(),
            notes = Enumerable.Range(0, SnippetNoteLimits.MaxNotes + 1).Select(i => new { id = "n" + i, content = "note " + i }),
        });
        WriteRaw(data, tooManyNotes);
        var notesError = Assert.Throws<InvalidDataException>(() => SnippetNoteStore.Load());
        Assert.Contains(SnippetNoteLimits.MaxNotes.ToString(), notesError.Message);
    }

    [Fact]
    public void Load_OverSizeFile_IsRejectedBeforeReadingIt()
    {
        using var data = new SnippetNoteTempData();
        Directory.CreateDirectory(data.Root);
        using (var stream = File.Create(data.FilePath)) stream.SetLength(SnippetNoteLimits.MaxFileBytes + 1);
        var error = Assert.Throws<InvalidDataException>(() => SnippetNoteStore.Load());
        Assert.Contains("too large", error.Message);
        Assert.DoesNotContain(data.Root, error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Save_InvalidLibrary_ThrowsWithoutTouchingTheExistingFile()
    {
        using var data = new SnippetNoteTempData();
        SnippetNoteStore.Save(SnippetNoteFixtures.Library());
        var before = File.ReadAllText(data.FilePath);

        var duplicateNames = new SnippetNoteLibrary(new[]
        {
            new SnippetEntry("s1", "My Email", "a"),
            new SnippetEntry("s2", "my email!", "b"),
        });
        var error = Assert.Throws<ArgumentException>(() => SnippetNoteStore.Save(duplicateNames));
        Assert.Contains("same name", error.Message);
        Assert.Equal(before, File.ReadAllText(data.FilePath));
        Assert.Equal(2, SnippetNoteStore.Load().Snippets.Count);
        Assert.Empty(Directory.GetFiles(data.Root, "*.tmp"));
    }

    [Fact]
    public void Save_RejectsOverCapContentAndCountsWithoutWriting()
    {
        using var data = new SnippetNoteTempData();
        var before = "sentinel";
        Directory.CreateDirectory(data.Root);
        File.WriteAllText(data.FilePath, before);

        var overLong = new SnippetNoteLibrary(new[] { new SnippetEntry("s1", "name", new string('x', SnippetNoteLimits.MaxSnippetContentLength + 1)) });
        Assert.Throws<ArgumentException>(() => SnippetNoteStore.Save(overLong));
        Assert.Equal(before, File.ReadAllText(data.FilePath));

        var tooMany = new SnippetNoteLibrary(Enumerable.Range(0, SnippetNoteLimits.MaxSnippets + 1).Select(i => new SnippetEntry("s" + i, "name " + i, "text")));
        Assert.Throws<ArgumentException>(() => SnippetNoteStore.Save(tooMany));
        Assert.Equal(before, File.ReadAllText(data.FilePath));
    }

    [Fact]
    public void Save_NullLibrary_ThrowsArgumentNullException()
    {
        using var data = new SnippetNoteTempData();
        Assert.Throws<ArgumentNullException>(() => SnippetNoteStore.Save(null!));
        Assert.False(File.Exists(data.FilePath));
    }

    [Fact]
    public void SaveThenLoad_ContentWithJsonLikeTextRoundTripsExactly()
    {
        using var data = new SnippetNoteTempData();
        var tricky = "{\"json\": true}\n\"quoted\" \\ backslash\t<tag> & stuff";
        SnippetNoteStore.Save(new SnippetNoteLibrary(
            new[] { new SnippetEntry("s1", "tricky {name}", tricky) },
            new[] { new NoteEntry("n1", tricky) }));
        var loaded = SnippetNoteStore.Load();
        Assert.Equal("tricky {name}", loaded.Snippets[0].Name);
        Assert.Equal(tricky, loaded.Snippets[0].Content);
        Assert.Equal(tricky, loaded.Notes[0].Content);
    }
}
