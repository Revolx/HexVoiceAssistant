using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class RoutineMatcherTests
{
    [Fact]
    public void TryMatch_ExactPhrase_ReturnsTheRoutine()
    {
        var focus = RoutineFixtures.Focus();
        Assert.True(RoutineMatcher.TryMatch(new[] { focus }, "focus mode", out var routine));
        Assert.Same(focus, routine);
    }

    [Fact]
    public void TryMatch_NormalizesCasePunctuationWhitespaceAndAmpersand()
    {
        var focus = new VoiceRoutine("Focus mode", new[] { "Focus, mode!", "open & close" }, new[] { "lock" });
        foreach (var transcript in new[] { "focus mode", "FOCUS MODE", "  Focus   Mode  ", "focus, mode!!!", "\"focus mode\"" })
        {
            Assert.True(RoutineMatcher.TryMatch(new[] { focus }, transcript, out var routine), transcript);
            Assert.Same(focus, routine);
        }

        // VoiceCommandText.Normalize turns & into "and" on both the phrase and the transcript.
        Assert.True(RoutineMatcher.TryMatch(new[] { focus }, "open and close", out var ampersandMatch), "ampersand phrase should match 'and'");
        Assert.Same(focus, ampersandMatch);

        var andPhrase = new VoiceRoutine("Open and close", new[] { "open and close" }, new[] { "lock" });
        Assert.True(RoutineMatcher.TryMatch(new[] { andPhrase }, "open & close", out var andMatch), "'and' phrase should match ampersand transcript");
        Assert.Same(andPhrase, andMatch);
    }

    [Fact]
    public void TryMatch_AnyPhraseOfTheRoutine_Matches()
    {
        var focus = RoutineFixtures.Focus();
        foreach (var transcript in new[] { "focus mode", "deep work", "DEEP WORK!" })
        {
            Assert.True(RoutineMatcher.TryMatch(new[] { focus }, transcript, out var routine), transcript);
            Assert.Same(focus, routine);
        }
    }

    [Fact]
    public void TryMatch_RequiresTheFullNormalizedPhrase_NoPrefixSuffixFuzzyOrPolitenessStripping()
    {
        var focus = RoutineFixtures.Focus();
        foreach (var transcript in new[]
        {
            "focus", "mode", "focus mode now", "deep work today", "please focus mode", "focus mode please",
            "hey computer focus mode", "fokus mode", "focus moods", "focusmode", "focused mode", "wind down",
        })
        {
            Assert.False(RoutineMatcher.TryMatch(new[] { focus }, transcript, out var routine), transcript);
            Assert.Null(routine);
        }
    }

    [Fact]
    public void TryMatch_EmptyOrPunctuationOnlyTranscript_NeverMatches()
    {
        var focus = RoutineFixtures.Focus();
        var punctuationOnly = new VoiceRoutine("Punctuation", new[] { "!!!" }, new[] { "lock" });
        foreach (var transcript in new string?[] { null, "", "   ", "\t\r\n", "!!!", "... , ;" })
        {
            Assert.False(RoutineMatcher.TryMatch(new[] { focus, punctuationOnly }, transcript!, out var routine), transcript ?? "<null>");
            Assert.Null(routine);
        }

        // A malformed phrase that normalizes to nothing is skipped rather than acting as a wildcard.
        Assert.False(RoutineMatcher.TryMatch(new[] { punctuationOnly }, "!!!", out var none));
        Assert.Null(none);
    }

    [Fact]
    public void TryMatch_FirstMatchingRoutineInListOrderWins()
    {
        var first = new VoiceRoutine("First", new[] { "alpha", "go" }, new[] { "lock" });
        var second = new VoiceRoutine("Second", new[] { "go", "focus mode" }, new[] { "open notepad" });

        Assert.True(RoutineMatcher.TryMatch(new[] { first, second }, "go", out var routine));
        Assert.Same(first, routine);

        // Reversing the list flips the winner even though both routines contain "go".
        Assert.True(RoutineMatcher.TryMatch(new[] { second, first }, "go", out var reversedRoutine));
        Assert.Same(second, reversedRoutine);
    }

    [Fact]
    public void TryMatch_SkipsRoutinesThatDoNotMatch()
    {
        var focus = RoutineFixtures.Focus();
        var windDown = RoutineFixtures.WindDown();
        Assert.True(RoutineMatcher.TryMatch(new[] { windDown, focus }, "deep work", out var routine));
        Assert.Same(focus, routine);
    }

    [Fact]
    public void TryMatch_NoMatch_ReturnsFalseWithNullOut()
    {
        Assert.False(RoutineMatcher.TryMatch(RoutineFixtures.Sample(), "wind down the house", out var routine));
        Assert.Null(routine);
    }

    [Fact]
    public void TryMatch_EmptyRoutineList_ReturnsFalse()
    {
        Assert.False(RoutineMatcher.TryMatch(Array.Empty<VoiceRoutine>(), "focus mode", out var routine));
        Assert.Null(routine);
    }

    [Fact]
    public void TryMatch_NullRoutines_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => RoutineMatcher.TryMatch(null!, "focus mode", out _));
    }

    [Fact]
    public void TryMatch_ToleratesARoutineWithMissingPhrases()
    {
        var broken = new VoiceRoutine("Broken", null!, null!);
        var focus = RoutineFixtures.Focus();
        Assert.True(RoutineMatcher.TryMatch(new[] { broken, focus }, "focus mode", out var routine));
        Assert.Same(focus, routine);
    }
}
