using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SnippetNoteParserTests
{
    [Theory]
    [InlineData("what are my notes?")]
    [InlineData("What are my notes")]
    [InlineData("read my notes")]
    [InlineData("read my notes out")]
    [InlineData("read my notes aloud")]
    [InlineData("read my voice notes")]
    [InlineData("read back my notes")]
    [InlineData("show my notes")]
    [InlineData("show me my notes")]
    [InlineData("list my notes")]
    [InlineData("what notes do I have?")]
    [InlineData("what have I noted")]
    [InlineData("my notes")]
    [InlineData("please read my notes")]
    [InlineData("hey computer, read my notes aloud please")]
    public void ReadNotes_Phrases_ParseAsReadNotes(string transcript)
    {
        var command = SnippetNoteCommandParser.Parse(transcript);
        Assert.Equal(SnippetNoteCommandKind.ReadNotes, command.Kind);
    }

    [Theory]
    [InlineData("what are my snippets?")]
    [InlineData("what snippets do I have")]
    [InlineData("what snippets have I saved")]
    [InlineData("list my snippets")]
    [InlineData("list snippets")]
    [InlineData("show me my snippets")]
    [InlineData("read my snippets")]
    [InlineData("my snippets")]
    [InlineData("Could you list my snippets, please?")]
    public void ListSnippets_Phrases_ParseAsListSnippets(string transcript)
    {
        var command = SnippetNoteCommandParser.Parse(transcript);
        Assert.Equal(SnippetNoteCommandKind.ListSnippets, command.Kind);
    }

    [Theory]
    [InlineData("note that the parcel is at the door", "the parcel is at the door")]
    [InlineData("note that the parcel is at the door.", "the parcel is at the door.")]
    [InlineData("remember that the parcel is at the door", "the parcel is at the door")]
    [InlineData("remember the milk", "the milk")]
    [InlineData("add a note buy milk", "buy milk")]
    [InlineData("add a note: call the plumber", "call the plumber")]
    [InlineData("make a note that the oven is on", "the oven is on")]
    [InlineData("take a note about the leak", "the leak")]
    [InlineData("note down: buy milk", "buy milk")]
    [InlineData("write a note to self: stretch", "stretch")]
    [InlineData("Please note that the oven is on", "the oven is on")]
    [InlineData("note that the parcel is at the door please", "the parcel is at the door")]
    [InlineData("add a note \"remember the milk\"", "remember the milk")]
    [InlineData("note that Dr. Smith arrives at 5 PM", "Dr. Smith arrives at 5 PM")]
    [InlineData("note that the parcel's at the door!", "the parcel's at the door!")]
    [InlineData("note that 2 + 2 = 4", "2 + 2 = 4")]
    public void AddNote_Phrases_PreserveContentAndPunctuation(string transcript, string expectedContent)
    {
        var command = SnippetNoteCommandParser.Parse(transcript);
        Assert.Equal(SnippetNoteCommandKind.AddNote, command.Kind);
        Assert.Equal(expectedContent, command.Content);
        Assert.Equal(string.Empty, command.Name);
    }

    [Theory]
    [InlineData("note that")]
    [InlineData("note that...")]
    [InlineData("remember that")]
    [InlineData("add a note")]
    [InlineData("add a note:  ")]
    public void AddNote_WithoutContent_IsNotParsed(string transcript)
    {
        Assert.Equal(SnippetNoteCommandKind.None, SnippetNoteCommandParser.Parse(transcript).Kind);
    }

    [Theory]
    [InlineData("save this as my address", "my address")]
    [InlineData("save it as my signature", "my signature")]
    [InlineData("save what's on the clipboard as my email", "my email")]
    [InlineData("save what is on the clipboard as my email", "my email")]
    [InlineData("save the clipboard text as my email", "my email")]
    [InlineData("save clipboard as home address", "home address")]
    [InlineData("save this as a snippet called my email", "my email")]
    [InlineData("save this as my email snippet", "my email")]
    [InlineData("save this as \"my address\"", "my address")]
    [InlineData("save this as my address please", "my address")]
    [InlineData("save snippet my email", "my email")]
    [InlineData("save snippet called my email", "my email")]
    [InlineData("save snippet as my email", "my email")]
    public void SaveFromClipboard_Phrases_ParseName(string transcript, string expectedName)
    {
        var command = SnippetNoteCommandParser.Parse(transcript);
        Assert.Equal(SnippetNoteCommandKind.SaveSnippetFromClipboard, command.Kind);
        Assert.Equal(expectedName, command.Name);
    }

    [Theory]
    [InlineData("save this as a snippet", "")]
    [InlineData("save snippet as a snippet", "")]
    public void SaveFromClipboard_WithoutAName_LeavesNameEmptyForTheServiceToAsk(string transcript, string expectedName)
    {
        var command = SnippetNoteCommandParser.Parse(transcript);
        Assert.Equal(SnippetNoteCommandKind.SaveSnippetFromClipboard, command.Kind);
        Assert.Equal(expectedName, command.Name);
    }

    [Theory]
    [InlineData("save my email as hello@example.com", "my email", "hello@example.com")]
    [InlineData("save my email as hello@example.com please", "my email", "hello@example.com")]
    [InlineData("save my signature as Best regards, Matt", "my signature", "Best regards, Matt")]
    [InlineData("save my email: hello@example.com", "my email", "hello@example.com")]
    [InlineData("save my email = hello@example.com", "my email", "hello@example.com")]
    [InlineData("save snippet my email as hello@example.com", "my email", "hello@example.com")]
    [InlineData("save snippet my email: hello@example.com", "my email", "hello@example.com")]
    [InlineData("save snippet called my email as hello@example.com", "my email", "hello@example.com")]
    [InlineData("save a snippet called signature as Best regards, Matt", "signature", "Best regards, Matt")]
    [InlineData("save snippet signature is Best regards", "signature", "Best regards")]
    [InlineData("save snippet signature says Best regards", "signature", "Best regards")]
    [InlineData("save a snippet my email as \"hello@example.com\"", "my email", "hello@example.com")]
    [InlineData("Please save my email as hello@example.com", "my email", "hello@example.com")]
    public void SaveSnippet_SpokenNameAndContent_Parse(string transcript, string expectedName, string expectedContent)
    {
        var command = SnippetNoteCommandParser.Parse(transcript);
        Assert.Equal(SnippetNoteCommandKind.SaveSnippet, command.Kind);
        Assert.Equal(expectedName, command.Name);
        Assert.Equal(expectedContent, command.Content);
    }

    [Theory]
    [InlineData("insert my email", "my email")]
    [InlineData("insert my email here", "my email")]
    [InlineData("insert my email in the focused app", "my email")]
    [InlineData("paste my address", "my address")]
    [InlineData("insert my signature", "my signature")]
    [InlineData("type my email", "my email")]
    [InlineData("write my signature", "my signature")]
    [InlineData("insert the snippet called my email", "my email")]
    [InlineData("insert my email into the active window", "my email")]
    [InlineData("insert my email in my text box", "my email")]
    [InlineData("put my address into the currently focused field", "my address")]
    [InlineData("insert my email snippet", "my email")]
    public void InsertSnippet_Phrases_ParseName(string transcript, string expectedName)
    {
        var command = SnippetNoteCommandParser.Parse(transcript);
        Assert.Equal(SnippetNoteCommandKind.InsertSnippet, command.Kind);
        Assert.Equal(expectedName, command.Name);
    }

    [Theory]
    [InlineData("copy my email", "my email")]
    [InlineData("copy my email to the clipboard", "my email")]
    [InlineData("copy my email to clipboard", "my email")]
    [InlineData("put my email on the clipboard", "my email")]
    [InlineData("copy the snippet my email", "my email")]
    [InlineData("copy my address in the clipboard", "my address")]
    [InlineData("copy my email snippet", "my email")]
    public void CopySnippet_Phrases_ParseName(string transcript, string expectedName)
    {
        var command = SnippetNoteCommandParser.Parse(transcript);
        Assert.Equal(SnippetNoteCommandKind.CopySnippet, command.Kind);
        Assert.Equal(expectedName, command.Name);
    }

    [Theory]
    [InlineData("delete snippet my email", "my email")]
    [InlineData("remove the snippet called my email", "my email")]
    [InlineData("delete my email snippet", "my email")]
    [InlineData("erase my email snippet", "my email")]
    [InlineData("forget snippet my email", "my email")]
    public void DeleteSnippet_Phrases_ParseName(string transcript, string expectedName)
    {
        var command = SnippetNoteCommandParser.Parse(transcript);
        Assert.Equal(SnippetNoteCommandKind.DeleteSnippet, command.Kind);
        Assert.Equal(expectedName, command.Name);
    }

    [Theory]
    [InlineData("delete snippet")]
    [InlineData("delete the snippet")]
    [InlineData("delete my snippet")]
    public void DeleteSnippet_WithoutAName_AsksInsteadOfDeleting(string transcript)
    {
        var command = SnippetNoteCommandParser.Parse(transcript);
        Assert.Equal(SnippetNoteCommandKind.DeleteSnippet, command.Kind);
        Assert.Equal(string.Empty, command.Name);
    }

    [Theory]
    [InlineData("delete my email", "my email")]
    [InlineData("remove my email", "my email")]
    [InlineData("forget my address", "my address")]
    [InlineData("delete the parcel is at the door", "the parcel is at the door")]
    public void DeleteNamed_GenericPhrases_FallBackToSnippetThenNote(string transcript, string expectedTarget)
    {
        var command = SnippetNoteCommandParser.Parse(transcript);
        Assert.Equal(SnippetNoteCommandKind.DeleteNamed, command.Kind);
        Assert.Equal(expectedTarget, command.Name);
    }

    [Theory]
    [InlineData("delete note 2", 2, false)]
    [InlineData("delete note #2", 2, false)]
    [InlineData("delete note number 2", 2, false)]
    [InlineData("delete note two", 2, false)]
    [InlineData("delete the second note", 2, false)]
    [InlineData("remove note 7", 7, false)]
    [InlineData("forget the tenth note", 10, false)]
    [InlineData("delete the last note", 0, true)]
    [InlineData("delete last note", 0, true)]
    [InlineData("remove my last note", 0, true)]
    public void DeleteNote_ByNumberOrLast_Parses(string transcript, int expectedNumber, bool expectedLast)
    {
        var command = SnippetNoteCommandParser.Parse(transcript);
        Assert.Equal(SnippetNoteCommandKind.DeleteNote, command.Kind);
        Assert.Equal(expectedNumber, command.NoteNumber);
        Assert.Equal(expectedLast, command.LastNote);
        Assert.Equal(string.Empty, command.Name);
    }

    [Theory]
    [InlineData("delete the note about the parcel", "the parcel")]
    [InlineData("delete note about the parcel", "the parcel")]
    [InlineData("delete note that says the parcel is at the door", "the parcel is at the door")]
    [InlineData("delete the parcel note", "the parcel")]
    [InlineData("delete the parcel is at the door note", "the parcel is at the door")]
    [InlineData("delete note \"the parcel\"", "the parcel")]
    [InlineData("delete a note saying buy milk", "buy milk")]
    [InlineData("remove the voice note about the parcel", "the parcel")]
    public void DeleteNote_ByWords_ParsesQuery(string transcript, string expectedQuery)
    {
        var command = SnippetNoteCommandParser.Parse(transcript);
        Assert.Equal(SnippetNoteCommandKind.DeleteNote, command.Kind);
        Assert.Equal(expectedQuery, command.Name);
        Assert.Equal(0, command.NoteNumber);
        Assert.False(command.LastNote);
    }

    [Theory]
    [InlineData("delete note")]
    [InlineData("delete the note")]
    [InlineData("delete that note")]
    [InlineData("delete this note")]
    [InlineData("delete note about it")]
    public void DeleteNote_WithoutAUsableTarget_AsksInsteadOfGuessing(string transcript)
    {
        var command = SnippetNoteCommandParser.Parse(transcript);
        Assert.Equal(SnippetNoteCommandKind.DeleteNote, command.Kind);
        Assert.Equal(string.Empty, command.Name);
        Assert.Equal(0, command.NoteNumber);
        Assert.False(command.LastNote);
    }

    [Theory]
    [InlineData("delete all notes")]
    [InlineData("delete all my notes")]
    [InlineData("remove all notes")]
    [InlineData("delete notes")]
    [InlineData("delete all snippets")]
    [InlineData("delete my snippets")]
    [InlineData("clear all notes")]
    [InlineData("clear notes")]
    [InlineData("reset my notes")]
    [InlineData("wipe everything")]
    [InlineData("delete everything")]
    [InlineData("forget everything")]
    [InlineData("delete all notes and snippets")]
    [InlineData("delete note all")]
    [InlineData("clear all snippets and notes")]
    public void BulkDelete_Requests_AreRefusedNotExecuted(string transcript)
    {
        var command = SnippetNoteCommandParser.Parse(transcript);
        Assert.Equal(SnippetNoteCommandKind.RefuseBulkDelete, command.Kind);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("never mind")]
    [InlineData("forget it")]
    [InlineData("delete it")]
    [InlineData("delete that")]
    [InlineData("remove them")]
    [InlineData("open notepad")]
    [InlineData("close spotify")]
    [InlineData("what time is it")]
    [InlineData("what is 2 plus 2")]
    [InlineData("take a screenshot")]
    [InlineData("set a timer for 5 minutes")]
    [InlineData("play some music")]
    [InlineData("google 7zip")]
    [InlineData("save the file")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("?!")]
    public void UnrelatedOrExistingPhrases_StayNone(string transcript)
    {
        Assert.Equal(SnippetNoteCommandKind.None, SnippetNoteCommandParser.Parse(transcript).Kind);
    }

    [Theory]
    [InlineData("note that the parcel is at the door", "parcel")]
    [InlineData("remember that the spare key is under the mat", "spare key")]
    [InlineData("add a note: the parcel is at the door", "parcel")]
    [InlineData("save my email as secret@example.com", "secret@example.com")]
    [InlineData("save snippet signature: Super Secret Text", "Super Secret Text")]
    [InlineData("delete the note about the parcel", "parcel")]
    [InlineData("delete the parcel note", "parcel")]
    [InlineData("delete parcel", "parcel")]
    [InlineData("delete the parcel is at the door", "parcel")]
    public void HistoryTranscript_NeverEchoesNoteContentOrSnippetText(string transcript, string secret)
    {
        var command = SnippetNoteCommandParser.Parse(transcript);
        Assert.NotEqual(SnippetNoteCommandKind.None, command.Kind);
        Assert.NotEqual(string.Empty, command.HistoryTranscript);
        Assert.DoesNotContain(secret, command.HistoryTranscript, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void HistoryTranscript_ForSaveSnippet_KeepsOnlyTheName()
    {
        var command = SnippetNoteCommandParser.Parse("save my email as secret@example.com");
        Assert.Contains("my email", command.HistoryTranscript);
        Assert.Contains("text hidden", command.HistoryTranscript);
        Assert.DoesNotContain("secret", command.HistoryTranscript);
    }

    [Theory]
    [InlineData("insert my email")]
    [InlineData("copy my email")]
    [InlineData("save this as my email")]
    [InlineData("what are my notes?")]
    public void HistoryTranscript_ForNonContentPhrases_KeepsTheTrimmedTranscript(string transcript)
    {
        var command = SnippetNoteCommandParser.Parse(transcript);
        Assert.Equal(transcript.Trim(), command.HistoryTranscript);
    }

    [Fact]
    public void SaveFromClipboard_DoesNotInventContent()
    {
        var command = SnippetNoteCommandParser.Parse("save this as my address");
        Assert.Equal(SnippetNoteCommandKind.SaveSnippetFromClipboard, command.Kind);
        Assert.Equal(string.Empty, command.Content);
    }

    [Fact]
    public void DeleteNote_NumberIsNotConfusedWithQueryText()
    {
        var numeric = SnippetNoteCommandParser.Parse("delete note 12");
        Assert.Equal(12, numeric.NoteNumber);
        Assert.Equal(string.Empty, numeric.Name);
        var words = SnippetNoteCommandParser.Parse("delete note 12 about the parcel");
        Assert.Equal(0, words.NoteNumber);
        Assert.Equal("12 about the parcel", words.Name);
    }

    [Theory]
    [InlineData("notepad")]
    [InlineData("notes")]
    [InlineData("take notes")]
    [InlineData("notebook")]
    [InlineData("remembering to call mom")]
    public void NoteCommands_DoNotMatchWordPrefixes(string transcript)
    {
        Assert.Equal(SnippetNoteCommandKind.None, SnippetNoteCommandParser.Parse(transcript).Kind);
    }

    [Theory]
    [InlineData("note that she bought a gift for me", "she bought a gift for me")]
    [InlineData("remember that the parcel is at the door, please", "the parcel is at the door")]
    [InlineData("note she left a key for me", "she left a key for me")]
    public void NoteContent_PreservesTrailingSoftenerWords(string transcript, string expectedContent)
    {
        var command = SnippetNoteCommandParser.Parse(transcript);
        Assert.Equal(SnippetNoteCommandKind.AddNote, command.Kind);
        Assert.Equal(expectedContent, command.Content);
    }
}
