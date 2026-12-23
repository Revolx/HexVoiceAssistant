using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class RoutineValidatorTests
{
    [Fact]
    public void TryValidate_ValidRoutine_Passes()
    {
        var routine = RoutineFixtures.Focus();
        Assert.True(RoutineValidator.TryValidate(routine, out var error), error);
        Assert.Equal(string.Empty, error);
    }

    [Fact]
    public void TryValidate_NullRoutine_Fails()
    {
        Assert.False(RoutineValidator.TryValidate(null, out var error));
        Assert.Equal("A routine is required.", error);
    }

    [Fact]
    public void TryValidate_NameRules_AreEnforced()
    {
        foreach (var blank in new[] { "", "   ", "\t" })
        {
            Assert.False(RoutineValidator.TryValidate(RoutineFixtures.Valid(name: blank), out var blankError), blank);
            Assert.Equal("Enter a routine name.", blankError);
        }

        Assert.True(RoutineValidator.TryValidate(RoutineFixtures.Valid(name: new string('n', 60)), out var ok), ok);
        Assert.False(RoutineValidator.TryValidate(RoutineFixtures.Valid(name: new string('n', 61)), out var longError));
        Assert.Contains("60", longError);
        Assert.Contains("Routine name", longError);

        // Surrounding spaces are trimmed by Normalize/TryCreateDraft, so they do not count toward the 60 chars.
        Assert.True(RoutineValidator.TryValidate(RoutineFixtures.Valid(name: "  " + new string('n', 60) + "  "), out var paddedError), paddedError);

        Assert.False(RoutineValidator.TryValidate(RoutineFixtures.Valid(name: "Focus\nmode"), out var lineError));
        Assert.Contains("single line", lineError);
    }

    [Fact]
    public void TryValidate_PhraseCount_IsOneToTen()
    {
        for (var count = 0; count <= 12; count++)
        {
            var routine = RoutineFixtures.Valid(phrases: RoutineFixtures.Phrases(count));
            var expected = count is >= 1 and <= 10;
            Assert.Equal(expected, RoutineValidator.TryValidate(routine, out var error));
            if (expected) Assert.Equal(string.Empty, error);
            else Assert.Contains("trigger phrase", error);
        }
    }

    [Fact]
    public void TryValidate_StepCount_IsOneToFifteen()
    {
        for (var count = 0; count <= 17; count++)
        {
            var routine = RoutineFixtures.Valid(steps: RoutineFixtures.Steps(count));
            var expected = count is >= 1 and <= 15;
            Assert.Equal(expected, RoutineValidator.TryValidate(routine, out var error));
            if (expected) Assert.Equal(string.Empty, error);
            else Assert.Contains("step", error);
        }
    }

    [Fact]
    public void TryValidate_BlankPhraseOrStep_Fails()
    {
        Assert.False(RoutineValidator.TryValidate(RoutineFixtures.Valid(phrases: new[] { "focus mode", "   " }), out var phraseError));
        Assert.Equal("Trigger phrase 2 is empty.", phraseError);

        Assert.False(RoutineValidator.TryValidate(RoutineFixtures.Valid(steps: new[] { "lock", "\t" }), out var stepError));
        Assert.Equal("Step 2 is empty.", stepError);
    }

    [Fact]
    public void TryValidate_PhraseAndStepLengths_AreCappedAt120()
    {
        Assert.True(RoutineValidator.TryValidate(RoutineFixtures.Valid(phrases: new[] { new string('p', 120) }), out var phraseOk), phraseOk);
        Assert.False(RoutineValidator.TryValidate(RoutineFixtures.Valid(phrases: new[] { new string('p', 121) }), out var phraseError));
        Assert.Contains("Trigger phrase 1", phraseError);
        Assert.Contains("120", phraseError);

        Assert.True(RoutineValidator.TryValidate(RoutineFixtures.Valid(steps: new[] { new string('s', 120) }), out var stepOk), stepOk);
        Assert.False(RoutineValidator.TryValidate(RoutineFixtures.Valid(steps: new[] { new string('s', 121) }), out var stepError));
        Assert.Contains("Step 1", stepError);
        Assert.Contains("120", stepError);
    }

    [Fact]
    public void TryValidate_PunctuationOnlyPhraseOrStep_Fails()
    {
        // A trigger that normalizes to nothing could never match, so it is rejected instead of silently stored.
        Assert.False(RoutineValidator.TryValidate(RoutineFixtures.Valid(phrases: new[] { "..." }), out var phraseError));
        Assert.Contains("at least one letter or number", phraseError);

        Assert.False(RoutineValidator.TryValidate(RoutineFixtures.Valid(steps: new[] { "!!!" }), out var stepError));
        Assert.Contains("at least one letter or number", stepError);
    }

    [Theory]
    [InlineData("focus mode", "focus mode")]
    [InlineData("focus mode", "Focus Mode")]
    [InlineData("focus mode", "focus mode!")]
    [InlineData("deep work", "deep   work")]
    [InlineData("open & close", "open and close")]
    public void TryValidate_DuplicatePhrasesWithinRoutine_AreRejected(string first, string second)
    {
        var routine = RoutineFixtures.Valid(phrases: new[] { first, second });
        Assert.False(RoutineValidator.TryValidate(routine, out var error));
        Assert.Contains("repeats another trigger phrase", error);
    }

    [Fact]
    public void TryValidate_DuplicatePhraseAcrossRoutines_Fails()
    {
        var first = RoutineFixtures.Valid("Focus mode", new[] { "focus mode" });
        var second = RoutineFixtures.Valid("Wind down", new[] { "Focus, Mode!" });

        Assert.False(RoutineValidator.TryValidate(second, new[] { first }, out var error));
        Assert.Contains("already used by routine", error);
        Assert.Contains("Focus mode", error);
        Assert.Contains("Focus, Mode!", error);
    }

    [Fact]
    public void TryValidate_EditingSelf_CanKeepItsOwnPhrases()
    {
        var routines = new[]
        {
            RoutineFixtures.Valid("Focus mode", new[] { "focus mode" }),
            RoutineFixtures.Valid("Wind down", new[] { "wind down" }),
        };
        var editFocus = RoutineFixtures.Valid("Focus mode", new[] { "focus mode", "deep work" });

        Assert.True(RoutineValidator.TryValidate(editFocus, routines, out var ok, ignoreIndex: 0), ok);
        // Without ignoring the old row, the routine collides with its own previous trigger.
        Assert.False(RoutineValidator.TryValidate(editFocus, routines, out var selfError));
        Assert.Contains("Focus mode", selfError);

        var editWindDown = RoutineFixtures.Valid("Wind down", new[] { "focus mode" });
        Assert.False(RoutineValidator.TryValidate(editWindDown, routines, out var otherError, ignoreIndex: 1));
        Assert.Contains("already used by routine", otherError);
    }

    [Fact]
    public void TryValidate_RepeatedSteps_AreAllowed()
    {
        Assert.True(RoutineValidator.TryValidate(RoutineFixtures.Valid(steps: new[] { "volume up", "volume up", "lock" }), out var error), error);
    }

    [Fact]
    public void TryValidateAll_ChecksCrossRoutineDuplicatesAndNullInput()
    {
        Assert.True(RoutineValidator.TryValidateAll(RoutineFixtures.Sample(), out var ok), ok);

        var duplicate = new[]
        {
            RoutineFixtures.Valid("One", new[] { "go" }),
            RoutineFixtures.Valid("Two", new[] { "go!" }),
        };
        Assert.False(RoutineValidator.TryValidateAll(duplicate, out var duplicateError));
        Assert.Contains("already used by routine \"One\"", duplicateError);

        Assert.False(RoutineValidator.TryValidateAll(null, out var nullError));
        Assert.Equal("No routines were provided.", nullError);

        Assert.False(RoutineValidator.TryValidateAll(new VoiceRoutine[] { null! }, out var emptyError));
        Assert.Equal("A routine is required.", emptyError);
    }

    [Fact]
    public void TryParsePhrases_SplitsCommasSemicolonsAndNewLines()
    {
        var ok = RoutineValidator.TryParsePhrases("  focus mode , deep work; be quiet\nlock the room\r\n\r\n read later, ", out var phrases, out var error);
        Assert.True(ok, error);
        Assert.Equal(new[] { "focus mode", "deep work", "be quiet", "lock the room", "read later" }, phrases.ToArray());

        var spacing = RoutineValidator.TryParsePhrases("  Focus   Mode , Deep Work ", out var preserved, out var spacingError);
        Assert.True(spacing, spacingError);
        Assert.Equal(new[] { "Focus   Mode", "Deep Work" }, preserved.ToArray());
    }

    [Fact]
    public void TryParsePhrases_EmptyInput_Fails()
    {
        foreach (var text in new string?[] { null, "", "  \r\n\t", " , ; \n " })
        {
            Assert.False(RoutineValidator.TryParsePhrases(text, out var phrases, out var error), text ?? "<null>");
            Assert.Empty(phrases);
            Assert.Contains("at least one trigger phrase", error);
        }
    }

    [Fact]
    public void TryParsePhrases_TooMany_Fails()
    {
        var text = string.Join(", ", Enumerable.Range(1, 11).Select(i => "phrase " + i));
        Assert.False(RoutineValidator.TryParsePhrases(text, out _, out var error));
        Assert.Contains("at most 10 trigger phrases", error);
    }

    [Fact]
    public void TryParsePhrases_DuplicateAfterNormalization_Fails()
    {
        Assert.False(RoutineValidator.TryParsePhrases("focus mode, FOCUS MODE!", out _, out var error));
        Assert.Contains("repeats another trigger phrase", error);
    }

    [Fact]
    public void TryParsePhrases_Over120Characters_Fails()
    {
        Assert.False(RoutineValidator.TryParsePhrases(new string('p', 121), out _, out var error));
        Assert.Contains("120", error);
        Assert.Contains("Trigger phrase 1", error);
    }

    [Fact]
    public void TryParseSteps_OnePerLine_KeepsCommasAndIgnoresBlankLines()
    {
        var ok = RoutineValidator.TryParseSteps("\n  open notepad  \r\n\r\n set volume to 30, please ; then wait \n lock \n", out var steps, out var error);
        Assert.True(ok, error);
        Assert.Equal(new[] { "open notepad", "set volume to 30, please ; then wait", "lock" }, steps.ToArray());
    }

    [Fact]
    public void TryParseSteps_LimitsAreEnforced()
    {
        foreach (var text in new string?[] { null, "", "  \n \r\n" })
        {
            Assert.False(RoutineValidator.TryParseSteps(text, out var steps, out var emptyError), text ?? "<null>");
            Assert.Empty(steps);
            Assert.Contains("at least one step", emptyError);
        }

        var tooMany = string.Join("\n", Enumerable.Range(1, 16).Select(i => "lock"));
        Assert.False(RoutineValidator.TryParseSteps(tooMany, out _, out var manyError));
        Assert.Contains("at most 15 steps", manyError);

        Assert.False(RoutineValidator.TryParseSteps(new string('s', 121), out _, out var longError));
        Assert.Contains("120", longError);
    }

    [Fact]
    public void TryCreateDraft_ValidInput_TrimsEveryField()
    {
        var ok = RoutineValidator.TryCreateDraft("  Focus mode  ", " focus mode, Deep Work! ", " open notepad \n\n lock ", out var draft, out var error);
        Assert.True(ok, error);
        Assert.NotNull(draft);
        Assert.Equal("Focus mode", draft!.Name);
        Assert.Equal(new[] { "focus mode", "Deep Work!" }, draft.Phrases.ToArray());
        Assert.Equal(new[] { "open notepad", "lock" }, draft.Steps.ToArray());
    }

    [Fact]
    public void TryCreateDraft_RejectsEachInvalidFieldWithoutProducingADraft()
    {
        Assert.False(RoutineValidator.TryCreateDraft("   ", "focus mode", "lock", out var noName, out var nameError));
        Assert.Null(noName);
        Assert.Equal("Enter a routine name.", nameError);

        Assert.False(RoutineValidator.TryCreateDraft("Focus", " , ; ", "lock", out var noPhrase, out var phraseError));
        Assert.Null(noPhrase);
        Assert.Contains("at least one trigger phrase", phraseError);

        Assert.False(RoutineValidator.TryCreateDraft("Focus", "focus mode", " \n ", out var noStep, out var stepError));
        Assert.Null(noStep);
        Assert.Contains("at least one step", stepError);

        Assert.False(RoutineValidator.TryCreateDraft(new string('n', 61), "focus mode", "lock", out var longName, out var longError));
        Assert.Null(longName);
        Assert.Contains("60", longError);

        Assert.False(RoutineValidator.TryCreateDraft("Focus", "focus mode, focus mode", "lock", out var duplicate, out var duplicateError));
        Assert.Null(duplicate);
        Assert.Contains("repeats another trigger phrase", duplicateError);
    }

    [Fact]
    public void Normalize_TrimsNamePhrasesAndSteps()
    {
        var raw = new VoiceRoutine("  Focus mode  ", new[] { " focus mode ", " deep work " }, new[] { " lock ", " open notepad " });
        var normalized = RoutineValidator.Normalize(raw);
        Assert.Equal("Focus mode", normalized.Name);
        Assert.Equal(new[] { "focus mode", "deep work" }, normalized.Phrases.ToArray());
        Assert.Equal(new[] { "lock", "open notepad" }, normalized.Steps.ToArray());

        var empty = RoutineValidator.Normalize(null);
        Assert.Equal(string.Empty, empty.Name);
        Assert.Empty(empty.Phrases);
        Assert.Empty(empty.Steps);
    }
}
