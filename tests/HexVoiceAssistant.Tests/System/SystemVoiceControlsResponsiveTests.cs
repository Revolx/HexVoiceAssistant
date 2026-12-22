using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>0.35: the Voice controls reference card scales with the window (2 / 3 / 4 balanced columns, 71 phrases).</summary>
public class SystemVoiceControlsResponsiveTests
{
    [Theory]
    [InlineData(622, 2)]   // 980 window
    [InlineData(722, 2)]   // 1080 window
    [InlineData(941, 2)]   // 1299 window
    [InlineData(942, 3)]   // 1300 window
    [InlineData(1242, 3)]  // 1600 window
    [InlineData(1341, 3)]  // 1699 window
    [InlineData(1342, 4)]  // 1700 window
    [InlineData(1562, 4)]  // 1920 window
    [InlineData(2218, 4)]  // 2560 full screen
    public void ColumnsForWidth_MatchesThe2_3_4Buckets(int hostWidth, int expected)
    {
        Assert.Equal(expected, ControlsReferenceCard.ReferenceGroupsHost.ColumnsForWidth(hostWidth));
    }

    [Fact]
    public void PhraseArrays_StillHoldAll71PhrasesInEightGroups()
    {
        var groups = new[]
        {
            ControlsReferenceCard.MediaPhrases, ControlsReferenceCard.VolumePhrases, ControlsReferenceCard.PowerPhrases,
            ControlsReferenceCard.AppsPhrases, ControlsReferenceCard.WindowsPhrases, ControlsReferenceCard.SystemPhrases,
            ControlsReferenceCard.ScreenshotsPhrases, ControlsReferenceCard.UtilitiesPhrases,
        };
        Assert.Equal(8, groups.Length);
        Assert.Equal(71, groups.Sum(g => g.Length));
        Assert.Equal(71, groups.SelectMany(g => g).Distinct().Count());
        Assert.Equal(16, ControlsReferenceCard.SystemPhrases.Length);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void BalancedAssignment_UsesEveryGroupAndKeepsColumnsTight(int cols)
    {
        var weights = new[] { 6, 10, 9, 7, 8, 16, 6, 9 };
        var assignment = ControlsReferenceCard.ReferenceGroupsHost.BalancedAssignment(weights, cols);
        Assert.Equal(8, assignment.Length);
        Assert.All(assignment, c => Assert.InRange(c, 0, cols - 1));
        Assert.Equal(cols, assignment.Distinct().Count()); // no empty column
        var sums = new int[cols];
        for (var i = 0; i < weights.Length; i++) sums[assignment[i]] += weights[i];
        var tallest = sums.Max();
        // 71 phrases; the exhaustive search minimises the tallest column (then sum of squares).
        var bounds = cols == 2 ? 36 : (cols == 3 ? 24 : 19);
        Assert.Equal(bounds, tallest);
        // Balance sanity: the tallest column is within 1 phrase of the ideal ceiling for 2 columns.
        if (cols == 2) Assert.InRange(tallest, 36, 36);
        // deterministic
        Assert.Equal(assignment, ControlsReferenceCard.ReferenceGroupsHost.BalancedAssignment(weights, cols));
    }

    [Fact]
    public void BalancedAssignment_ThreeColumns_PrefersBalancedOverContiguousScrambling()
    {
        var weights = new[] { 6, 10, 9, 7, 8, 16, 6, 9 };
        var a3 = ControlsReferenceCard.ReferenceGroupsHost.BalancedAssignment(weights, 3);
        // The third column is the heaviest (System & info + ...); no column should exceed 25 phrases.
        var sums = new int[3];
        for (var i = 0; i < weights.Length; i++) sums[a3[i]] += weights[i];
        Assert.All(sums, s => Assert.InRange(s, 1, 24));
    }
}
