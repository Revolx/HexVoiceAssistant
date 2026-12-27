using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SnippetNoteValidatorTests
{
    [Fact]
    public void ValidateName_TrimsAndAcceptsUpToTheCap()
    {
        Assert.True(SnippetNoteValidator.TryValidateName("  my email  ", out var name, out var error));
        Assert.Equal("my email", name);
        Assert.Equal(string.Empty, error);
        var atCap = new string('a', SnippetNoteLimits.MaxSnippetNameLength);
        Assert.True(SnippetNoteValidator.TryValidateName(atCap, out var trimmed, out _));
        Assert.Equal(atCap, trimmed);
        Assert.False(SnippetNoteValidator.TryValidateName(new string('a', SnippetNoteLimits.MaxSnippetNameLength + 1), out _, out error));
        Assert.Contains(SnippetNoteLimits.MaxSnippetNameLength.ToString(), error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!!")]
    [InlineData("line\nbreak")]
    [InlineData("tab\tname")]
    public void ValidateName_RejectsEmptyPunctuationOnlyAndControlCharacters(string raw)
    {
        Assert.False(SnippetNoteValidator.TryValidateName(raw, out _, out var error));
        Assert.NotEqual(string.Empty, error);
    }

    [Fact]
    public void NormalizeContent_NormalizesLineEndingsAndTrimsOuterWhitespace()
    {
        Assert.Equal("line 1\nline 2\nline 3", SnippetNoteValidator.NormalizeContent("  line 1\r\nline 2\rline 3  "));
        Assert.Equal("tabs\tstay\ninside", SnippetNoteValidator.NormalizeContent("tabs\tstay\ninside"));
    }

    [Fact]
    public void ValidateContent_EnforcesCapsAndControlCharacters()
    {
        var maxSnippet = new string('x', SnippetNoteLimits.MaxSnippetContentLength);
        Assert.True(SnippetNoteValidator.TryValidateSnippetContent(maxSnippet, out var clean, out _));
        Assert.Equal(maxSnippet, clean);
        Assert.False(SnippetNoteValidator.TryValidateSnippetContent(maxSnippet + "x", out _, out var snippetError));
        Assert.Contains(SnippetNoteLimits.MaxSnippetContentLength.ToString(), snippetError);
        var maxNote = new string('y', SnippetNoteLimits.MaxNoteLength);
        Assert.True(SnippetNoteValidator.TryValidateNoteContent(maxNote, out _, out _));
        Assert.False(SnippetNoteValidator.TryValidateNoteContent(maxNote + "y", out _, out var noteError));
        Assert.Contains(SnippetNoteLimits.MaxNoteLength.ToString(), noteError);
        Assert.False(SnippetNoteValidator.TryValidateNoteContent("bad\0note", out _, out var controlError));
        Assert.Contains("control", controlError);
        Assert.False(SnippetNoteValidator.TryValidateNoteContent("   ", out _, out _));
    }

    [Fact]
    public void AddSnippet_TrimsAppendsAndUsesTheInjectedStableId()
    {
        var library = SnippetNoteLibrary.Empty;
        Assert.True(SnippetNoteValidator.TryAddSnippet(library, "  My Email  ", "  hello  ", out var entry, out var updated, out var error, () => "id-1"));
        Assert.Equal(string.Empty, error);
        Assert.NotNull(entry);
        Assert.NotNull(updated);
        Assert.Equal(new SnippetEntry("id-1", "My Email", "hello"), entry);
        Assert.Empty(library.Snippets); // the input library is not mutated
        Assert.Single(updated!.Snippets);
        Assert.Equal("id-1", updated.Snippets[0].Id);
    }

    [Fact]
    public void AddSnippet_RejectsDuplicateNamesIgnoringCaseAndPunctuation()
    {
        var library = new SnippetNoteLibrary(new[] { new SnippetEntry("s1", "My Email", "a@b.c") });
        Assert.False(SnippetNoteValidator.TryAddSnippet(library, "my email!", "other", out _, out var updated, out var error, () => "s2"));
        Assert.Null(updated);
        Assert.Contains("already have a snippet", error);
        Assert.Single(library.Snippets);
    }

    [Fact]
    public void AddSnippet_EnforcesTheCountCap()
    {
        var entries = Enumerable.Range(1, SnippetNoteLimits.MaxSnippets)
            .Select(i => new SnippetEntry("s" + i, "name " + i, "text " + i)).ToArray();
        var library = new SnippetNoteLibrary(entries);
        Assert.False(SnippetNoteValidator.TryAddSnippet(library, "one more", "text", out _, out var updated, out var error, () => "new-id"));
        Assert.Null(updated);
        Assert.Contains(SnippetNoteLimits.MaxSnippets.ToString(), error);
    }

    [Fact]
    public void AddSnippet_RejectsMissingOrDuplicateIds()
    {
        var library = new SnippetNoteLibrary(new[] { new SnippetEntry("s1", "first", "a") });
        Assert.False(SnippetNoteValidator.TryAddSnippet(library, "second", "b", out _, out _, out var duplicateError, () => "s1"));
        Assert.Contains("id", duplicateError);
        Assert.False(SnippetNoteValidator.TryAddSnippet(library, "second", "b", out _, out _, out var invalidError, () => "bad id!"));
        Assert.Contains("id", invalidError);
    }

    [Fact]
    public void UpdateSnippet_KeepsTheIdAndPositionAndAllowsItsOwnName()
    {
        var library = new SnippetNoteLibrary(new[]
        {
            new SnippetEntry("s1", "first", "a"),
            new SnippetEntry("s2", "second", "b"),
            new SnippetEntry("s3", "third", "c"),
        });
        Assert.True(SnippetNoteValidator.TryUpdateSnippet(library, "s2", "second", "updated", out var entry, out var updated, out var error));
        Assert.Equal(string.Empty, error);
        Assert.Equal(new SnippetEntry("s2", "second", "updated"), entry);
        Assert.Equal(new[] { "s1", "s2", "s3" }, updated!.Snippets.Select(s => s.Id).ToArray());
        Assert.Equal("updated", updated.Snippets[1].Content);
        Assert.Equal("first", updated.Snippets[0].Name);
        Assert.Equal("third", updated.Snippets[2].Name);
        Assert.Equal("b", library.Snippets[1].Content); // input unchanged
    }

    [Fact]
    public void UpdateSnippet_RejectsAnotherSnippetsNameAndMissingIds()
    {
        var library = new SnippetNoteLibrary(new[] { new SnippetEntry("s1", "first", "a"), new SnippetEntry("s2", "second", "b") });
        Assert.False(SnippetNoteValidator.TryUpdateSnippet(library, "s2", "FIRST!", "x", out _, out var updated, out var error));
        Assert.Null(updated);
        Assert.Contains("another snippet", error);
        Assert.False(SnippetNoteValidator.TryUpdateSnippet(library, "missing", "x", "y", out _, out _, out var missingError));
        Assert.Contains("no longer exists", missingError);
    }

    [Fact]
    public void DeleteSnippet_RemovesTheRightItemAndReportsMissingIds()
    {
        var library = SnippetNoteFixtures.Library();
        Assert.True(SnippetNoteValidator.TryDeleteSnippet(library, "s1", out var removed, out var updated, out _));
        Assert.Equal("s1", removed!.Id);
        Assert.Equal(new[] { "s2" }, updated!.Snippets.Select(s => s.Id).ToArray());
        Assert.Equal(2, library.Snippets.Count);
        Assert.False(SnippetNoteValidator.TryDeleteSnippet(library, "missing", out _, out _, out var error));
        Assert.Contains("no longer exists", error);
    }

    [Fact]
    public void Notes_AddUpdateDeleteAndCaps()
    {
        var library = SnippetNoteLibrary.Empty;
        Assert.True(SnippetNoteValidator.TryAddNote(library, "  first note  ", out var first, out var one, out _, () => "n1"));
        Assert.Equal(new NoteEntry("n1", "first note"), first);
        Assert.True(SnippetNoteValidator.TryAddNote(one!, "first note", out var duplicateContent, out var two, out _, () => "n2"));
        Assert.Equal("n2", duplicateContent!.Id); // note content may repeat
        Assert.Equal(2, two!.Notes.Count);
        Assert.True(SnippetNoteValidator.TryUpdateNote(two, "n1", "changed", out var changed, out var three, out _));
        Assert.Equal(new NoteEntry("n1", "changed"), changed);
        Assert.Equal("first note", three!.Notes[1].Content);
        Assert.True(SnippetNoteValidator.TryDeleteNote(three, "n2", out var removed, out var four, out _));
        Assert.Equal("n2", removed!.Id);
        Assert.Single(four!.Notes);
        Assert.Equal("changed", four.Notes[0].Content);
        Assert.False(SnippetNoteValidator.TryDeleteNote(four, "missing", out _, out _, out var missing));
        Assert.Contains("no longer exists", missing);
    }

    [Fact]
    public void AddNote_EnforcesTheCountCapAndContentRules()
    {
        var entries = Enumerable.Range(1, SnippetNoteLimits.MaxNotes)
            .Select(i => new NoteEntry("n" + i, "note " + i)).ToArray();
        var library = new SnippetNoteLibrary(notes: entries);
        Assert.False(SnippetNoteValidator.TryAddNote(library, "one more", out _, out var updated, out var error, () => "new-note"));
        Assert.Null(updated);
        Assert.Contains(SnippetNoteLimits.MaxNotes.ToString(), error);
        Assert.False(SnippetNoteValidator.TryAddNote(SnippetNoteLibrary.Empty, "   ", out _, out _, out var emptyError, () => "n1"));
        Assert.Contains("required", emptyError);
        Assert.False(SnippetNoteValidator.TryAddNote(SnippetNoteLibrary.Empty, new string('x', SnippetNoteLimits.MaxNoteLength + 1), out _, out _, out var longError, () => "n1"));
        Assert.Contains(SnippetNoteLimits.MaxNoteLength.ToString(), longError);
    }

    [Fact]
    public void ValidateLibrary_RejectsDuplicateIdsNamesAndOverflow()
    {
        Assert.True(SnippetNoteValidator.TryValidateLibrary(SnippetNoteFixtures.Library(), out var okError));
        Assert.Equal(string.Empty, okError);

        var duplicateIds = new SnippetNoteLibrary(new[] { new SnippetEntry("s1", "one", "a"), new SnippetEntry("s1", "two", "b") });
        Assert.False(SnippetNoteValidator.TryValidateLibrary(duplicateIds, out var idError));
        Assert.Contains("duplicate id", idError);

        var duplicateNames = new SnippetNoteLibrary(new[] { new SnippetEntry("s1", "My Email", "a"), new SnippetEntry("s2", "my email!", "b") });
        Assert.False(SnippetNoteValidator.TryValidateLibrary(duplicateNames, out var nameError));
        Assert.Contains("same name", nameError);

        var nullSnippet = new SnippetNoteLibrary(new SnippetEntry[] { null! });
        Assert.False(SnippetNoteValidator.TryValidateLibrary(nullSnippet, out var nullError));
        Assert.Contains("empty", nullError);

        var tooMany = new SnippetNoteLibrary(Enumerable.Range(0, SnippetNoteLimits.MaxSnippets + 1).Select(i => new SnippetEntry("s" + i, "n" + i, "c" + i)));
        Assert.False(SnippetNoteValidator.TryValidateLibrary(tooMany, out var countError));
        Assert.Contains(SnippetNoteLimits.MaxSnippets.ToString(), countError);

        var invalidNote = new SnippetNoteLibrary(notes: new[] { new NoteEntry("bad id", "note") });
        Assert.False(SnippetNoteValidator.TryValidateLibrary(invalidNote, out var noteError));
        Assert.Contains("invalid id", noteError);
    }

    [Fact]
    public void SnapshotFixtures_AreValid()
    {
        Assert.True(SnippetNoteValidator.TryValidateLibrary(SnippetNoteFixtures.Library(), out _));
        Assert.True(SnippetNoteValidator.TryValidateLibrary(SnippetNoteLibrary.Empty, out _));
    }
}

public class SnippetNoteMatcherTests
{
    private static SnippetNoteLibrary WithSnippets(params (string Id, string Name)[] snippets) =>
        new(snippets.Select(s => new SnippetEntry(s.Id, s.Name, "text for " + s.Name)));

    [Fact]
    public void FindSnippetIndex_MatchesExactNameIgnoringCaseAndPunctuation()
    {
        var library = WithSnippets(("s1", "my email"), ("s2", "home address"));
        Assert.Equal(0, SnippetNoteMatcher.FindSnippetIndex(library, "My Email!"));
        Assert.Equal(1, SnippetNoteMatcher.FindSnippetIndex(library, "  home   address "));
    }

    [Fact]
    public void FindSnippetIndex_AllowsAddingOrOmittingALeadingArticleWhenThereIsNoExactMatch()
    {
        var library = WithSnippets(("s1", "my email"));
        Assert.Equal(0, SnippetNoteMatcher.FindSnippetIndex(library, "email"));
        Assert.Equal(0, SnippetNoteMatcher.FindSnippetIndex(library, "the email"));
        Assert.Equal(0, SnippetNoteMatcher.FindSnippetIndex(library, "my email"));
        Assert.Equal(-1, SnippetNoteMatcher.FindSnippetIndex(library, "my address"));
        Assert.Equal(-1, SnippetNoteMatcher.FindSnippetIndex(library, ""));
        Assert.Equal(-1, SnippetNoteMatcher.FindSnippetIndex(library, "!!!"));
    }

    [Fact]
    public void FindSnippetIndex_PrefersAnExactNameOverAFillerMatch()
    {
        var library = WithSnippets(("s1", "my email"), ("s2", "email"));
        Assert.Equal(1, SnippetNoteMatcher.FindSnippetIndex(library, "email"));
        Assert.Equal(0, SnippetNoteMatcher.FindSnippetIndex(library, "my email"));
    }

    [Fact]
    public void FindSnippetIndex_ReturnsMinusOneWhenFillerMatchingWouldBeAmbiguous()
    {
        var library = WithSnippets(("s1", "my email"), ("s2", "the email"));
        Assert.Equal(-1, SnippetNoteMatcher.FindSnippetIndex(library, "email"));
        Assert.Equal(0, SnippetNoteMatcher.FindSnippetIndex(library, "my email"));
        Assert.Equal(1, SnippetNoteMatcher.FindSnippetIndex(library, "the email"));
    }

    [Fact]
    public void FindNoteIndexes_MatchesExactContentFirstThenSubstringsOfTwoOrMoreCharacters()
    {
        var library = new SnippetNoteLibrary(notes: new[]
        {
            new NoteEntry("n1", "the parcel is at the door"),
            new NoteEntry("n2", "buy milk"),
            new NoteEntry("n3", "parcel"),
        });
        Assert.Equal(new[] { 2 }, SnippetNoteMatcher.FindNoteIndexes(library, "PARCEL!").ToArray());
        Assert.Equal(new[] { 0 }, SnippetNoteMatcher.FindNoteIndexes(library, "the parcel is at the door").ToArray());
        Assert.Equal(new[] { 0 }, SnippetNoteMatcher.FindNoteIndexes(library, "door").ToArray());
        Assert.Equal(new[] { 1 }, SnippetNoteMatcher.FindNoteIndexes(library, "milk").ToArray());
        Assert.Empty(SnippetNoteMatcher.FindNoteIndexes(library, "a")); // 1-char partial matches are not guessed
        Assert.Empty(SnippetNoteMatcher.FindNoteIndexes(library, "present"));
        Assert.Empty(SnippetNoteMatcher.FindNoteIndexes(library, ""));
    }

    [Fact]
    public void FindNoteIndexes_StripsALeadingArticleAndReturnsEveryAmbiguousMatch()
    {
        var library = new SnippetNoteLibrary(notes: new[]
        {
            new NoteEntry("n1", "the parcel is at the door"),
            new NoteEntry("n2", "the parcel was picked up"),
            new NoteEntry("n3", "buy milk"),
        });
        Assert.Equal(new[] { 0, 1 }, SnippetNoteMatcher.FindNoteIndexes(library, "the parcel").ToArray());
        Assert.Equal(new[] { 0, 1 }, SnippetNoteMatcher.FindNoteIndexes(library, "parcel").ToArray());
        Assert.Equal(new[] { 0 }, SnippetNoteMatcher.FindNoteIndexes(library, "at the door").ToArray());
        Assert.Equal(new[] { 2 }, SnippetNoteMatcher.FindNoteIndexes(library, "the milk").ToArray());
    }

    [Fact]
    public void FindNoteIndexes_LongerExactContentWinsOverPartialMatches()
    {
        var library = new SnippetNoteLibrary(notes: new[]
        {
            new NoteEntry("n1", "the parcel is at the door"),
            new NoteEntry("n2", "parcel"),
        });
        Assert.Equal(new[] { 1 }, SnippetNoteMatcher.FindNoteIndexes(library, "parcel").ToArray());
    }
}
