using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// Voice-command behaviour through the injectable seams only: fake clipboard, fake paste input, in-memory library
/// (no disk), deterministic ids and captured notify/record/log callbacks. The real clipboard/keyboard and real
/// data root are never touched here.
/// </summary>
public class SnippetNoteServiceTests
{
    private sealed class Harness
    {
        private readonly SnippetNoteService _service;
        private int _nextId;

        public Harness(SnippetNoteLibrary? library = null)
        {
            Library = library ?? SnippetNoteLibrary.Empty;
            Paster.ClipboardTextAtPaste = () => Clipboard.Text;
            _service = new SnippetNoteService(
                message => Notifications.Add(message),
                (result, success, detail) => Records.Add((result, success, detail)),
                Clipboard,
                Paster,
                Load,
                Save,
                () => "test-id-" + (++_nextId),
                Infos.Add,
                Warns.Add);
        }

        public SnippetNoteLibrary Library { get; private set; }
        public FakeSnippetClipboard Clipboard { get; } = new();
        public FakeSnippetPasteInput Paster { get; } = new();
        public List<string> Notifications { get; } = new();
        public List<(string Result, bool Success, string? Detail)> Records { get; } = new();
        public List<string> Infos { get; } = new();
        public List<string> Warns { get; } = new();
        public IEnumerable<string> AllLogs => Infos.Concat(Warns);
        public int SaveCalls { get; private set; }
        public Exception? LoadException { get; set; }
        public Exception? SaveException { get; set; }
        public string LastNotification => Notifications[^1];
        public (string Result, bool Success, string? Detail) LastRecord => Records[^1];

        public void Run(string transcript) => _service.Execute(SnippetNoteCommandParser.Parse(transcript));
        public void Run(SnippetNoteCommand command) => _service.Execute(command);

        private SnippetNoteLibrary Load()
        {
            if (LoadException is not null) throw LoadException;
            return Library;
        }

        private void Save(SnippetNoteLibrary library)
        {
            SaveCalls++;
            if (SaveException is not null) throw SaveException;
            Library = library;
        }
    }

    private static void AssertNoSecret(Harness h, string secret, bool allowInNotifications = false)
    {
        var comparison = StringComparison.OrdinalIgnoreCase;
        if (!allowInNotifications) Assert.DoesNotContain(h.Notifications, message => message.Contains(secret, comparison));
        Assert.DoesNotContain(h.Records, record => record.Result.Contains(secret, comparison) || (record.Detail ?? string.Empty).Contains(secret, comparison));
        Assert.DoesNotContain(h.AllLogs, line => line.Contains(secret, comparison));
    }

    // ----- save snippet -------------------------------------------------------------------------------------

    [Fact]
    public void SaveSnippetFromClipboard_UsesClipboardTextAndStoresANamedSnippet()
    {
        var h = new Harness();
        h.Clipboard.Text = "  123 Main St\r\nSpringfield  ";
        h.Run("save this as my address");

        Assert.Equal(1, h.SaveCalls);
        var snippet = Assert.Single(h.Library.Snippets);
        Assert.Equal("test-id-1", snippet.Id);
        Assert.Equal("my address", snippet.Name);
        Assert.Equal("123 Main St\nSpringfield", snippet.Content);
        Assert.Equal(1, h.Clipboard.Reads);
        Assert.Equal(0, h.Clipboard.Writes);
        Assert.Equal("Saved snippet \"my address\" from the clipboard.", h.LastNotification);
        Assert.True(h.LastRecord.Success);
        Assert.Equal("Saved snippet \"my address\"", h.LastRecord.Result);
        Assert.Contains(h.Infos, line => line == "SNIPPET_SAVED name=my address source=clipboard");
        AssertNoSecret(h, "123 Main St");
    }

    [Fact]
    public void SaveSnippetFromClipboard_EmptyClipboard_AsksTheUserToCopyTextFirst()
    {
        var h = new Harness();
        h.Clipboard.Text = "   \r\n  ";
        h.Run("save this as my address");

        Assert.Equal(0, h.SaveCalls);
        Assert.Empty(h.Library.Snippets);
        Assert.Contains("clipboard has no text", h.LastNotification);
        Assert.False(h.LastRecord.Success);
        Assert.Contains(h.Infos, line => line == "SNIPPET_SAVE_CLIPBOARD_EMPTY name=my address");
    }

    [Fact]
    public void SaveSnippetFromClipboard_UnavailableClipboard_ReportsFriendlyFailure()
    {
        var h = new Harness();
        h.Clipboard.ReadAvailable = false;
        h.Run("save this as my address");

        Assert.Equal(0, h.SaveCalls);
        Assert.Contains("couldn't read the clipboard", h.LastNotification);
        Assert.False(h.LastRecord.Success);
        Assert.Contains(h.Warns, line => line == "SNIPPET_SAVE_CLIPBOARD_UNAVAILABLE name=my address");
    }

    [Fact]
    public void SaveSnippetFromClipboard_ClipboardReadThrows_IsHandledAsUnavailable()
    {
        var h = new Harness();
        h.Clipboard.ThrowOnRead = true;
        h.Run("save this as my address");

        Assert.Equal(0, h.SaveCalls);
        Assert.Contains("couldn't read the clipboard", h.LastNotification);
        Assert.False(h.LastRecord.Success);
    }

    [Fact]
    public void SaveSnippetFromClipboard_WithoutAName_AsksForANameWithoutReadingTheClipboard()
    {
        var h = new Harness();
        h.Clipboard.Text = "secret clipboard text";
        h.Run("save this as a snippet");

        Assert.Equal(0, h.Clipboard.Reads);
        Assert.Equal(0, h.SaveCalls);
        Assert.Contains("What should I call this snippet", h.LastNotification);
        Assert.False(h.LastRecord.Success);
        Assert.Contains(h.Infos, line => line == "SNIPPET_SAVE_CLIPBOARD_NAME_MISSING");
        AssertNoSecret(h, "secret clipboard text");
    }

    [Fact]
    public void SaveSnippetFromClipboard_DuplicateName_IsRejectedWithoutOverwriting()
    {
        var h = new Harness(SnippetNoteFixtures.OneSnippet());
        h.Clipboard.Text = "new@example.com";
        h.Run("save this as my email");

        Assert.Equal(0, h.SaveCalls);
        Assert.Equal("you@example.com", Assert.Single(h.Library.Snippets).Content);
        Assert.Contains("already have a snippet", h.LastNotification);
        Assert.False(h.LastRecord.Success);
        Assert.Contains(h.Warns, line => line == "SNIPPET_SAVE_REJECTED operation=save-clipboard name=my email");
        AssertNoSecret(h, "new@example.com");
    }

    [Fact]
    public void SaveSnippetFromClipboard_OverlongText_IsRejectedWithTheCapMessage()
    {
        var h = new Harness();
        h.Clipboard.Text = new string('q', SnippetNoteLimits.MaxSnippetContentLength + 1);
        h.Run("save this as my address");

        Assert.Equal(0, h.SaveCalls);
        Assert.Contains(SnippetNoteLimits.MaxSnippetContentLength.ToString(), h.LastNotification);
        Assert.False(h.LastRecord.Success);
        Assert.DoesNotContain(h.AllLogs, line => line.Contains("qqqq", StringComparison.Ordinal));
    }

    [Fact]
    public void SaveSnippet_SpokenNameAndContent_StoresWithoutReadingOrWritingTheClipboard()
    {
        var h = new Harness();
        h.Run("save my email as hello@example.com");

        Assert.Equal(1, h.SaveCalls);
        var snippet = Assert.Single(h.Library.Snippets);
        Assert.Equal("my email", snippet.Name);
        Assert.Equal("hello@example.com", snippet.Content);
        Assert.Equal(0, h.Clipboard.Reads);
        Assert.Equal(0, h.Clipboard.Writes);
        Assert.Equal(0, h.Paster.Calls);
        Assert.Equal("Saved snippet \"my email\".", h.LastNotification);
        Assert.Equal("Saved snippet \"my email\"", h.LastRecord.Result);
        Assert.True(h.LastRecord.Success);
        Assert.Contains(h.Infos, line => line == "SNIPPET_SAVED name=my email source=spoken");
        AssertNoSecret(h, "hello@example.com");
    }

    // ----- insert / copy ------------------------------------------------------------------------------------

    [Fact]
    public void InsertSnippet_WritesTheClipboardThenSendsPasteAndNeverExposesTheText()
    {
        var h = new Harness(SnippetNoteFixtures.OneSnippet());
        h.Run("insert my email");

        Assert.Equal(1, h.Clipboard.Writes);
        Assert.Equal("you@example.com", Assert.Single(h.Clipboard.WrittenValues));
        Assert.Equal(1, h.Paster.Calls);
        Assert.Equal("you@example.com", h.Paster.SeenClipboardText);
        Assert.Equal(0, h.SaveCalls);
        Assert.Equal("Inserted \"my email\".", h.LastNotification);
        Assert.Equal("Inserted snippet \"my email\"", h.LastRecord.Result);
        Assert.True(h.LastRecord.Success);
        Assert.Contains(h.Infos, line => line == "SNIPPET_INSERTED name=my email");
        AssertNoSecret(h, "you@example.com");
    }

    [Fact]
    public void InsertSnippet_OmittingTheLeadingArticleStillFindsTheSnippet()
    {
        var h = new Harness(SnippetNoteFixtures.OneSnippet());
        h.Run("insert email");

        Assert.Equal(1, h.Clipboard.Writes);
        Assert.Equal(1, h.Paster.Calls);
        Assert.True(h.LastRecord.Success);
    }

    [Fact]
    public void InsertSnippet_MissingSnippet_DoesNotTouchClipboardOrSendInput()
    {
        var h = new Harness();
        h.Run("insert my email");

        Assert.Equal(0, h.Clipboard.Reads);
        Assert.Equal(0, h.Clipboard.Writes);
        Assert.Equal(0, h.Paster.Calls);
        Assert.Equal(0, h.SaveCalls);
        Assert.Contains("don't have a snippet named \"my email\"", h.LastNotification);
        Assert.Contains("Snippets & notes", h.LastNotification);
        Assert.Equal("Snippet not found: my email", h.LastRecord.Result);
        Assert.False(h.LastRecord.Success);
        Assert.Contains(h.Warns, line => line == "SNIPPET_MISSING action=insert name=my email");
    }

    [Fact]
    public void InsertSnippet_ClipboardWriteFails_DoesNotTryToPaste()
    {
        var h = new Harness(SnippetNoteFixtures.OneSnippet());
        h.Clipboard.WriteAvailable = false;
        h.Run("insert my email");

        Assert.Equal(1, h.Clipboard.Writes);
        Assert.Equal(0, h.Paster.Calls);
        Assert.Contains("couldn't put \"my email\" on the clipboard", h.LastNotification);
        Assert.Equal("Couldn't insert snippet \"my email\"", h.LastRecord.Result);
        Assert.False(h.LastRecord.Success);
        Assert.Contains(h.Warns, line => line == "SNIPPET_INSERT_FAILED name=my email reason=clipboard");
        AssertNoSecret(h, "you@example.com");
    }

    [Fact]
    public void InsertSnippet_ClipboardWriteThrows_IsHandledWithoutPasting()
    {
        var h = new Harness(SnippetNoteFixtures.OneSnippet());
        h.Clipboard.ThrowOnWrite = true;
        h.Run("insert my email");

        Assert.Equal(0, h.Paster.Calls);
        Assert.False(h.LastRecord.Success);
        Assert.Contains("couldn't put", h.LastNotification);
    }

    [Fact]
    public void InsertSnippet_PasteFails_LeavesTextOnTheClipboardAndSuggestsCtrlV()
    {
        var h = new Harness(SnippetNoteFixtures.OneSnippet());
        h.Paster.Succeeds = false;
        h.Run("insert my email");

        Assert.Equal("you@example.com", h.Clipboard.Text);
        Assert.Equal(1, h.Paster.Calls);
        Assert.Contains("Ctrl+V", h.LastNotification);
        Assert.Contains("left on the clipboard", h.LastRecord.Result);
        Assert.False(h.LastRecord.Success);
        Assert.Contains(h.Warns, line => line == "SNIPPET_INSERT_FAILED name=my email reason=paste");
        AssertNoSecret(h, "you@example.com");
    }

    [Fact]
    public void InsertSnippet_PasteThrows_IsHandledAsAFailedPasteWithTheCtrlVHint()
    {
        var h = new Harness(SnippetNoteFixtures.OneSnippet());
        h.Paster.Throws = true;
        h.Run("insert my email");

        Assert.Contains("Ctrl+V", h.LastNotification);
        Assert.False(h.LastRecord.Success);
        Assert.Equal("you@example.com", h.Clipboard.Text);
        AssertNoSecret(h, "you@example.com");
    }

    [Fact]
    public void CopySnippet_WritesTheClipboardWithoutPasting()
    {
        var h = new Harness(SnippetNoteFixtures.OneSnippet());
        h.Run("copy my email");

        Assert.Equal(1, h.Clipboard.Writes);
        Assert.Equal("you@example.com", h.Clipboard.Text);
        Assert.Equal(0, h.Paster.Calls);
        Assert.Equal(0, h.SaveCalls);
        Assert.Equal("Copied \"my email\" to the clipboard.", h.LastNotification);
        Assert.Equal("Copied snippet \"my email\"", h.LastRecord.Result);
        Assert.True(h.LastRecord.Success);
        Assert.Contains(h.Infos, line => line == "SNIPPET_COPIED name=my email");
        AssertNoSecret(h, "you@example.com");
    }

    [Fact]
    public void CopySnippet_Missing_DoesNotWriteClipboardAndReportsMissing()
    {
        var h = new Harness();
        h.Run("copy my email");

        Assert.Equal(0, h.Clipboard.Writes);
        Assert.Contains("don't have a snippet named \"my email\"", h.LastNotification);
        Assert.False(h.LastRecord.Success);
        Assert.Contains(h.Warns, line => line == "SNIPPET_MISSING action=copy name=my email");
    }

    [Fact]
    public void CopySnippet_ClipboardWriteFails_ReportsFailure()
    {
        var h = new Harness(SnippetNoteFixtures.OneSnippet());
        h.Clipboard.WriteAvailable = false;
        h.Run("copy my email");

        Assert.Contains("couldn't copy \"my email\" to the clipboard", h.LastNotification);
        Assert.False(h.LastRecord.Success);
        Assert.Contains(h.Warns, line => line == "SNIPPET_COPY_FAILED name=my email reason=clipboard");
        AssertNoSecret(h, "you@example.com");
    }

    // ----- notes: add / read ---------------------------------------------------------------------------------

    [Fact]
    public void AddNote_StoresContentAndConfirmsCountOnly()
    {
        var h = new Harness();
        h.Run("note that the parcel is at the door");

        Assert.Equal(1, h.SaveCalls);
        var note = Assert.Single(h.Library.Notes);
        Assert.Equal("the parcel is at the door", note.Content);
        Assert.Equal("test-id-1", note.Id);
        Assert.Equal("Saved note 1.", h.LastNotification);
        Assert.Equal("Added a note", h.LastRecord.Result);
        Assert.True(h.LastRecord.Success);
        Assert.Contains(h.Infos, line => line == "NOTE_ADDED count=1");
        AssertNoSecret(h, "parcel");
    }

    [Fact]
    public void AddNote_Overlong_IsRejectedWithoutSavingOrLoggingTheContent()
    {
        var h = new Harness();
        var secret = new string('z', SnippetNoteLimits.MaxNoteLength + 1);
        h.Run("note that " + secret);

        Assert.Equal(0, h.SaveCalls);
        Assert.Empty(h.Library.Notes);
        Assert.Contains(SnippetNoteLimits.MaxNoteLength.ToString(), h.LastNotification);
        Assert.False(h.LastRecord.Success);
        Assert.Contains(h.Warns, line => line == "NOTE_ADD_REJECTED");
        Assert.DoesNotContain(h.AllLogs, line => line.Contains("zzzz", StringComparison.Ordinal));
        Assert.DoesNotContain(h.Records, record => record.Result.Contains("zzzz", StringComparison.Ordinal));
    }

    [Fact]
    public void AddNote_AtTheNoteCap_IsRejected()
    {
        var notes = Enumerable.Range(1, SnippetNoteLimits.MaxNotes)
            .Select(i => new NoteEntry("n" + i, "note " + i)).ToArray();
        var h = new Harness(new SnippetNoteLibrary(notes: notes));
        h.Run("note that overflow");

        Assert.Equal(0, h.SaveCalls);
        Assert.Equal(SnippetNoteLimits.MaxNotes, h.Library.Notes.Count);
        Assert.Contains(SnippetNoteLimits.MaxNotes.ToString(), h.LastNotification);
        Assert.False(h.LastRecord.Success);
    }

    [Fact]
    public void ReadNotes_PutsTheListInTheNotificationButNotInHistoryOrLogs()
    {
        var h = new Harness(SnippetNoteFixtures.Library());
        h.Run("what are my notes?");

        var message = h.LastNotification;
        Assert.Contains("You have 2 notes:", message);
        Assert.Contains("1. the parcel is at the door", message);
        Assert.Contains("2. buy milk", message);
        Assert.Equal("Read 2 notes", h.LastRecord.Result);
        Assert.True(h.LastRecord.Success);
        Assert.Contains(h.Infos, line => line == "NOTES_READ count=2 shown=2");
        AssertNoSecret(h, "parcel", allowInNotifications: true);
        AssertNoSecret(h, "buy milk", allowInNotifications: true);
        Assert.Equal(0, h.SaveCalls);
    }

    [Fact]
    public void ReadNotes_WithNoNotes_SaysSo()
    {
        var h = new Harness();
        h.Run("read my notes");

        Assert.Contains("don't have any notes yet", h.LastNotification);
        Assert.Equal("No notes to read", h.LastRecord.Result);
        Assert.True(h.LastRecord.Success);
        Assert.Contains(h.Infos, line => line == "NOTES_READ count=0");
    }

    [Fact]
    public void ReadNotes_CapsTheReadbackAtFiveAndSaysHowManyMore()
    {
        var notes = Enumerable.Range(1, 7).Select(i => new NoteEntry("n" + i, "note number " + i + " secret word")).ToArray();
        var h = new Harness(new SnippetNoteLibrary(notes: notes));
        h.Run("read my notes");

        var message = h.LastNotification;
        Assert.Contains("You have 7 notes:", message);
        Assert.Contains("1. note number 1 secret word", message);
        Assert.Contains("5. note number 5 secret word", message);
        Assert.Contains("and 2 more", message);
        Assert.DoesNotContain("note number 6", message);
        Assert.Contains(h.Infos, line => line == "NOTES_READ count=7 shown=5");
        Assert.Equal("Read 7 notes", h.LastRecord.Result);
        AssertNoSecret(h, "secret word", allowInNotifications: true);
    }

    [Fact]
    public void ReadNotes_TruncatesAVeryLongNoteInTheReadback()
    {
        var longNote = new string('a', 300) + " tail marker";
        var h = new Harness(new SnippetNoteLibrary(notes: new[] { new NoteEntry("n1", longNote) }));
        h.Run("read my notes");

        var message = h.LastNotification;
        Assert.Contains("\u2026", message);
        Assert.DoesNotContain("tail marker", message);
        Assert.True(message.Length < 260);
        AssertNoSecret(h, "tail marker", allowInNotifications: true);
    }

    // ----- snippets: list -----------------------------------------------------------------------------------

    [Fact]
    public void ListSnippets_ListsNamesOnlyAndNeverContent()
    {
        var h = new Harness(SnippetNoteFixtures.Library());
        h.Run("what are my snippets?");

        var message = h.LastNotification;
        Assert.Contains("You have 2 snippets", message);
        Assert.Contains("my email", message);
        Assert.Contains("my address", message);
        Assert.DoesNotContain("you@example.com", message);
        Assert.DoesNotContain("123 Main St", message);
        Assert.Equal("Listed 2 snippets", h.LastRecord.Result);
        Assert.True(h.LastRecord.Success);
        Assert.Contains(h.Infos, line => line == "SNIPPETS_LISTED count=2");
        AssertNoSecret(h, "you@example.com");
        AssertNoSecret(h, "123 Main St");
    }

    [Fact]
    public void ListSnippets_WithNoSnippets_SaysSo()
    {
        var h = new Harness();
        h.Run("list my snippets");
        Assert.Contains("don't have any snippets yet", h.LastNotification);
        Assert.Equal("No snippets to list", h.LastRecord.Result);
        Assert.True(h.LastRecord.Success);
    }

    [Fact]
    public void ListSnippets_CapsTheNamesItReadsOut()
    {
        var names = new[] { "snippet-a", "snippet-b", "snippet-c", "snippet-d", "snippet-e", "snippet-f", "snippet-g", "snippet-h", "snippet-i", "snippet-j" };
        var library = new SnippetNoteLibrary(names.Select((name, i) => new SnippetEntry("s" + i, name, "content " + i)));
        var h = new Harness(library);
        h.Run("list my snippets");

        var message = h.LastNotification;
        Assert.Contains("snippet-f", message);
        Assert.DoesNotContain("snippet-g", message);
        Assert.Contains("and 4 more", message);
        Assert.DoesNotContain("content 0", message);
        AssertNoSecret(h, "content 0");
    }

    // ----- delete snippet / generic delete ------------------------------------------------------------------

    [Fact]
    public void DeleteSnippet_RemovesOnlyTheNamedSnippet()
    {
        var h = new Harness(SnippetNoteFixtures.Library());
        h.Run("delete snippet my email");

        var remaining = Assert.Single(h.Library.Snippets);
        Assert.Equal("my address", remaining.Name);
        Assert.Equal(2, h.Library.Notes.Count);
        Assert.Equal("Deleted snippet \"my email\".", h.LastNotification);
        Assert.Equal("Deleted snippet \"my email\"", h.LastRecord.Result);
        Assert.True(h.LastRecord.Success);
        Assert.Contains(h.Infos, line => line == "SNIPPET_DELETED name=my email");
        AssertNoSecret(h, "you@example.com");
    }

    [Fact]
    public void DeleteSnippet_MissingOrNameless_DoesNotDeleteAnything()
    {
        var h = new Harness(SnippetNoteFixtures.Library());
        h.Run("delete snippet my email");
        Assert.Single(h.Library.Snippets);
        var saves = h.SaveCalls;
        h.Run("delete snippet my email");
        Assert.Equal(saves, h.SaveCalls);
        Assert.Contains("don't have a snippet named \"my email\"", h.LastNotification);
        Assert.False(h.LastRecord.Success);
        h.Run("delete snippet");
        Assert.Equal(saves, h.SaveCalls);
        Assert.Contains("Which snippet should I delete?", h.LastNotification);
        Assert.Contains(h.Warns, line => line == "SNIPPET_DELETE_NO_TARGET");
    }

    [Fact]
    public void DeleteNamed_PrefersASnippetNameOverANoteMatch()
    {
        var library = new SnippetNoteLibrary(
            new[] { new SnippetEntry("s1", "parcel", "snippet secret") },
            new[] { new NoteEntry("n1", "parcel is at the door") });
        var h = new Harness(library);
        h.Run("delete parcel");

        Assert.Empty(h.Library.Snippets);
        Assert.Single(h.Library.Notes);
        Assert.Equal("Deleted snippet \"parcel\".", h.LastNotification);
        Assert.Contains(h.Infos, line => line == "SNIPPET_DELETED name=parcel source=named");
        AssertNoSecret(h, "snippet secret");
        AssertNoSecret(h, "at the door");
    }

    [Fact]
    public void DeleteNamed_DeletesAUniqueNoteMatchAndOnlySaysCount()
    {
        var h = new Harness(SnippetNoteFixtures.OneNote());
        h.Run("delete the parcel");

        Assert.Empty(h.Library.Notes);
        Assert.Empty(h.Library.Snippets);
        Assert.Equal("Deleted a note.", h.LastNotification);
        Assert.Equal("Deleted a note", h.LastRecord.Result);
        Assert.True(h.LastRecord.Success);
        Assert.Contains(h.Infos, line => line.StartsWith("NOTE_DELETED operation=named index=1", StringComparison.Ordinal));
        AssertNoSecret(h, "parcel");
    }

    [Fact]
    public void DeleteNamed_AmbiguousNoteMatch_DoesNotDeleteAndListsNumbers()
    {
        var notes = new[] { new NoteEntry("n1", "the parcel is at the door"), new NoteEntry("n2", "the parcel was picked up") };
        var h = new Harness(new SnippetNoteLibrary(notes: notes));
        h.Run("delete the parcel");

        Assert.Equal(0, h.SaveCalls);
        Assert.Equal(2, h.Library.Notes.Count);
        Assert.Contains("I found 2 notes matching that", h.LastNotification);
        Assert.Contains("notes 1, 2", h.LastNotification);
        Assert.Contains("delete note 1", h.LastNotification);
        Assert.Equal("Note not deleted: more than one match", h.LastRecord.Result);
        Assert.False(h.LastRecord.Success);
        Assert.Contains(h.Warns, line => line == "NOTE_DELETE_AMBIGUOUS matches=2");
        AssertNoSecret(h, "parcel");
    }

    [Fact]
    public void DeleteNamed_NoSnippetOrNoteMatch_ReportsNothingDeleted()
    {
        var h = new Harness();
        h.Run("delete my email");

        Assert.Equal(0, h.SaveCalls);
        Assert.Contains("couldn't find a snippet named \"my email\" or a matching note", h.LastNotification);
        Assert.Equal("Nothing deleted: no matching snippet or note", h.LastRecord.Result);
        Assert.False(h.LastRecord.Success);
        Assert.Contains(h.Warns, line => line == "SNIPPET_NOTE_DELETE_MISSING");
    }

    // ----- delete note --------------------------------------------------------------------------------------

    [Fact]
    public void DeleteNote_ByNumber_RemovesThatNoteAndSaysItsNumber()
    {
        var notes = new[] { new NoteEntry("n1", "first note"), new NoteEntry("n2", "second secret note"), new NoteEntry("n3", "third note") };
        var h = new Harness(new SnippetNoteLibrary(notes: notes));
        h.Run("delete note 2");

        Assert.Equal(new[] { "n1", "n3" }, h.Library.Notes.Select(n => n.Id).ToArray());
        Assert.Equal("Deleted note 2.", h.LastNotification);
        Assert.Equal("Deleted note 2", h.LastRecord.Result);
        Assert.True(h.LastRecord.Success);
        Assert.Contains(h.Infos, line => line == "NOTE_DELETED operation=number index=2 remaining=2");
        AssertNoSecret(h, "second secret note");
    }

    [Fact]
    public void DeleteNote_ByLast_RemovesTheMostRecentNote()
    {
        var notes = new[] { new NoteEntry("n1", "first note"), new NoteEntry("n2", "last secret note") };
        var h = new Harness(new SnippetNoteLibrary(notes: notes));
        h.Run("delete the last note");

        Assert.Equal(new[] { "n1" }, h.Library.Notes.Select(n => n.Id).ToArray());
        Assert.Equal("Deleted the last note.", h.LastNotification);
        Assert.Equal("Deleted the last note", h.LastRecord.Result);
        Assert.True(h.LastRecord.Success);
        Assert.Contains(h.Infos, line => line == "NOTE_DELETED operation=last index=2 remaining=1");
        AssertNoSecret(h, "last secret note");
    }

    [Fact]
    public void DeleteNote_OutOfRange_DoesNotDeleteAndExplainsTheCount()
    {
        var h = new Harness(new SnippetNoteLibrary(notes: new[] { new NoteEntry("n1", "one"), new NoteEntry("n2", "two") }));
        h.Run("delete note 5");

        Assert.Equal(0, h.SaveCalls);
        Assert.Equal(2, h.Library.Notes.Count);
        Assert.Contains("I only have 2 notes", h.LastNotification);
        Assert.Equal("Note not deleted: no note 5", h.LastRecord.Result);
        Assert.False(h.LastRecord.Success);
        Assert.Contains(h.Warns, line => line == "NOTE_DELETE_OUT_OF_RANGE number=5 count=2");

        var empty = new Harness();
        empty.Run("delete note 1");
        Assert.Contains("don't have any notes yet", empty.LastNotification);
        Assert.False(empty.LastRecord.Success);
    }

    [Fact]
    public void DeleteNote_LastWithNoNotes_DoesNotDeleteAndSaysSo()
    {
        var h = new Harness();
        h.Run("delete the last note");
        Assert.Equal(0, h.SaveCalls);
        Assert.Contains("don't have any notes to delete", h.LastNotification);
        Assert.Equal("No notes to delete", h.LastRecord.Result);
        Assert.False(h.LastRecord.Success);
        Assert.Contains(h.Warns, line => line == "NOTE_DELETE_NO_TARGET last=true");
    }

    [Fact]
    public void DeleteNote_ByQuery_UniqueMatchDeletesAndSaysMatchingNote()
    {
        var h = new Harness(SnippetNoteFixtures.Library());
        h.Run("delete the note about the parcel");

        var remaining = Assert.Single(h.Library.Notes);
        Assert.Equal("buy milk", remaining.Content);
        Assert.Equal("Deleted the matching note.", h.LastNotification);
        Assert.Equal("Deleted a note", h.LastRecord.Result);
        Assert.True(h.LastRecord.Success);
        Assert.Contains(h.Infos, line => line == "NOTE_DELETED operation=query index=1 remaining=1");
        AssertNoSecret(h, "parcel");
        AssertNoSecret(h, "buy milk");
    }

    [Fact]
    public void DeleteNote_ByQuery_AmbiguousAsksForANumberInsteadOfGuessing()
    {
        var h = new Harness(new SnippetNoteLibrary(notes: new[] { new NoteEntry("n1", "the parcel is at the door"), new NoteEntry("n2", "the parcel was picked up"), new NoteEntry("n3", "buy milk") }));
        h.Run("delete the note about the parcel");

        Assert.Equal(0, h.SaveCalls);
        Assert.Equal(3, h.Library.Notes.Count);
        Assert.Contains("I found 2 notes matching that", h.LastNotification);
        Assert.False(h.LastRecord.Success);
        AssertNoSecret(h, "parcel");
    }

    [Fact]
    public void DeleteNote_NoTargetOrNoMatch_AsksWithoutDeleting()
    {
        var h = new Harness(SnippetNoteFixtures.OneNote());
        h.Run("delete note");
        Assert.Equal(0, h.SaveCalls);
        Assert.Contains("Which note should I delete?", h.LastNotification);
        Assert.Equal("Note not deleted: no note specified", h.LastRecord.Result);
        Assert.Contains(h.Warns, line => line == "NOTE_DELETE_NO_TARGET");

        h.Run("delete the note about the elephant");
        Assert.Equal(0, h.SaveCalls);
        Assert.Single(h.Library.Notes);
        Assert.Contains("couldn't find a note with those words", h.LastNotification);
        Assert.Equal("Note not deleted: no match", h.LastRecord.Result);
        Assert.Contains(h.Warns, line => line == "NOTE_DELETE_NO_MATCH");
        AssertNoSecret(h, "elephant");
    }

    [Fact]
    public void BulkDelete_IsRefusedWithoutTouchingTheLibrary()
    {
        var h = new Harness(SnippetNoteFixtures.Library());
        h.Run("delete all notes");

        Assert.Equal(0, h.SaveCalls);
        Assert.Equal(2, h.Library.Snippets.Count);
        Assert.Equal(2, h.Library.Notes.Count);
        Assert.Contains("won't delete all snippets or notes by voice", h.LastNotification);
        Assert.Equal("Bulk delete refused", h.LastRecord.Result);
        Assert.False(h.LastRecord.Success);
        Assert.Contains(h.Infos, line => line == "SNIPPET_NOTE_BULK_DELETE_REFUSED");
    }

    // ----- failure paths / privacy ---------------------------------------------------------------------------

    [Fact]
    public void LoadFailure_IsReportedFriendlyWithoutAnyContentOrLeak()
    {
        var h = new Harness { LoadException = new InvalidDataException("Snippets & notes could not be loaded: bad JSON.") };
        h.Run("what are my notes?");

        Assert.Equal(0, h.SaveCalls);
        Assert.Contains("couldn't be loaded", h.LastNotification);
        Assert.Equal("Snippets & notes couldn't be loaded", h.LastRecord.Result);
        Assert.False(h.LastRecord.Success);
        Assert.Contains(h.Warns, line => line == "SNIPPET_NOTE_LOAD_FAILED operation=read-notes reason=invalid-data");
        Assert.DoesNotContain(h.AllLogs, line => line.Contains("bad JSON", StringComparison.Ordinal));
    }

    [Fact]
    public void SaveFailure_IsReportedFriendlyAndLeavesTheInMemoryLibraryUntouched()
    {
        var h = new Harness(SnippetNoteFixtures.OneNote()) { SaveException = new IOException("disk full at C:\\private\\path") };
        h.Run("note that the secret value is 42");

        Assert.Equal(1, h.SaveCalls);
        Assert.Equal("the parcel is at the door", Assert.Single(h.Library.Notes).Content);
        Assert.Contains("couldn't update your snippets and notes", h.LastNotification);
        Assert.Equal("Note not added", h.LastRecord.Result);
        Assert.False(h.LastRecord.Success);
        Assert.Contains(h.Warns, line => line == "NOTE_ADD_FAILED reason=io");
        Assert.DoesNotContain(h.AllLogs, line => line.Contains("disk full", StringComparison.Ordinal));
        Assert.DoesNotContain(h.AllLogs, line => line.Contains("secret value", StringComparison.Ordinal));
    }

    [Fact]
    public void SnippetSaveFailure_IsReportedFriendlyWithoutLosingTheLibrary()
    {
        var h = new Harness() { SaveException = new UnauthorizedAccessException("denied") };
        h.Run("save my email as secret@example.com");

        Assert.Equal(1, h.SaveCalls);
        Assert.Empty(h.Library.Snippets);
        Assert.Contains("couldn't update your snippets and notes", h.LastNotification);
        Assert.Equal("Snippet not saved", h.LastRecord.Result);
        Assert.False(h.LastRecord.Success);
        Assert.Contains(h.Warns, line => line == "SNIPPET_SAVE_FAILED reason=access");
        AssertNoSecret(h, "secret@example.com");
    }

    [Fact]
    public void DeleteNote_SaveFailure_LeavesTheNoteAndReportsIt()
    {
        var h = new Harness(SnippetNoteFixtures.OneNote()) { SaveException = new IOException("disk") };
        h.Run("delete note 1");

        Assert.Equal(1, h.SaveCalls);
        Assert.Single(h.Library.Notes);
        Assert.Equal("Note not deleted", h.LastRecord.Result);
        Assert.False(h.LastRecord.Success);
        Assert.Contains(h.Warns, line => line == "NOTE_DELETE_FAILED reason=io");
        AssertNoSecret(h, "parcel");
    }

    [Fact]
    public void Execute_None_DoesNothing()
    {
        var h = new Harness(SnippetNoteFixtures.Library());
        h.Run(SnippetNoteCommand.None);
        Assert.Empty(h.Notifications);
        Assert.Empty(h.Records);
        Assert.Empty(h.AllLogs);
        Assert.Equal(0, h.SaveCalls);
        Assert.Equal(0, h.Clipboard.Reads);
        Assert.Equal(0, h.Clipboard.Writes);
        Assert.Equal(0, h.Paster.Calls);
    }

    [Fact]
    public void Privacy_LogsAndHistoryNeverCarrySnippetTextNoteContentOrNoteQueryWords()
    {
        const string secret = "SUPERSECRET-42-TOKEN";
        const string noteText = "the parcel is at the door " + secret;

        // Insert: secret is the snippet content.
        var insert = new Harness(new SnippetNoteLibrary(new[] { new SnippetEntry("s1", "my email", secret) }));
        insert.Run("insert my email");
        Assert.Contains(secret, insert.Clipboard.Text);
        AssertNoSecret(insert, secret);

        // Copy: secret is the snippet content.
        var copy = new Harness(new SnippetNoteLibrary(new[] { new SnippetEntry("s1", "my email", secret) }));
        copy.Run("copy my email");
        AssertNoSecret(copy, secret);

        // Save from clipboard: secret is the clipboard text.
        var clip = new Harness();
        clip.Clipboard.Text = secret;
        clip.Run("save this as my address");
        AssertNoSecret(clip, secret);

        // Spoken save: secret is the spoken content.
        var save = new Harness();
        save.Run("save my email as " + secret);
        AssertNoSecret(save, secret);

        // Add note: secret is the note body (the notify also only confirms the count).
        var add = new Harness();
        add.Run("note that " + noteText);
        AssertNoSecret(add, secret);
        Assert.Contains(secret, Assert.Single(add.Library.Notes).Content);

        // Read notes: content appears only in the user-facing notification, never in history or logs.
        var read = new Harness(new SnippetNoteLibrary(notes: new[] { new NoteEntry("n1", noteText) }));
        read.Run("read my notes");
        Assert.Contains(secret, read.LastNotification);
        AssertNoSecret(read, secret, allowInNotifications: true);

        // Delete note by query: secret is inside the query words and the note body.
        var delQuery = new Harness(new SnippetNoteLibrary(notes: new[] { new NoteEntry("n1", noteText) }));
        delQuery.Run("delete the note about " + secret);
        Assert.Empty(delQuery.Library.Notes);
        AssertNoSecret(delQuery, secret);

        // Generic delete falls back to a note query: secret must not be logged either.
        var delNamed = new Harness(new SnippetNoteLibrary(notes: new[] { new NoteEntry("n1", noteText) }));
        delNamed.Run("delete " + secret);
        Assert.Empty(delNamed.Library.Notes);
        AssertNoSecret(delNamed, secret);

        // Ambiguous note delete: even the ambiguity message lists only numbers.
        var ambiguous = new Harness(new SnippetNoteLibrary(notes: new[]
        {
            new NoteEntry("n1", noteText),
            new NoteEntry("n2", secret + " second copy"),
        }));
        ambiguous.Run("delete " + secret);
        Assert.Equal(2, ambiguous.Library.Notes.Count);
        AssertNoSecret(ambiguous, secret);

        // List snippets: content is never read out.
        var list = new Harness(new SnippetNoteLibrary(new[] { new SnippetEntry("s1", "my email", secret) }));
        list.Run("what are my snippets?");
        Assert.DoesNotContain(secret, list.LastNotification);
        AssertNoSecret(list, secret);
    }
}
