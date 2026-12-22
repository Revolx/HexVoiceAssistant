using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>Pure layout / heat / arc / accessibility-text helpers for the System dashboard visuals library.</summary>
public class SystemLiveVisualsTests
{
    private static CoreUsage[] Cores(params double[] percents) =>
        percents.Select((p, i) => new CoreUsage(i + 1, "CPU " + (i + 1), p)).ToArray();

    [Theory]
    [InlineData(1200, 16, 8)]
    [InlineData(900, 16, 8)]
    [InlineData(730, 16, 8)]   // 1080 window: grid width 730 -> 8 x 2 (0.36 lowered from 900)
    [InlineData(700, 16, 8)]
    [InlineData(699, 16, 4)]
    [InlineData(630, 16, 4)]   // 980 window: grid width 630 -> 4 x 4
    [InlineData(400, 16, 4)]
    [InlineData(399, 16, 2)]
    [InlineData(220, 16, 2)]
    public void CoreGrid_ColumnsFollowWidthBreakpoints(int width, int count, int expected) =>
        Assert.Equal(expected, SystemCoreGrid.ColumnsForWidth(width, count));

    [Fact]
    public void CoreGrid_NeverHasMoreColumnsThanCores()
    {
        Assert.Equal(3, SystemCoreGrid.ColumnsForWidth(1200, 3));
        Assert.Equal(2, SystemCoreGrid.ColumnsForWidth(500, 2));
        Assert.Equal(1, SystemCoreGrid.ColumnsForWidth(1200, 1));
        Assert.Equal(0, SystemCoreGrid.ColumnsForWidth(1200, 0));
    }

    [Theory]
    [InlineData(16, 8, 2)]
    [InlineData(16, 4, 4)]
    [InlineData(16, 2, 8)]
    [InlineData(17, 8, 3)]
    [InlineData(1, 8, 1)]
    [InlineData(0, 8, 0)]
    public void CoreGrid_RowsCoverEveryCore(int count, int columns, int expected) =>
        Assert.Equal(expected, SystemCoreGrid.RowsFor(count, columns));

    [Theory]
    [InlineData(-10, CoreHeatLevel.Calm)]
    [InlineData(0, CoreHeatLevel.Calm)]
    [InlineData(64.9, CoreHeatLevel.Calm)]
    [InlineData(65, CoreHeatLevel.Warm)]
    [InlineData(84.9, CoreHeatLevel.Warm)]
    [InlineData(85, CoreHeatLevel.Hot)]
    [InlineData(100, CoreHeatLevel.Hot)]
    [InlineData(150, CoreHeatLevel.Hot)]
    public void CoreGrid_HeatThresholdsAre65And85(double percent, CoreHeatLevel expected) =>
        Assert.Equal(expected, SystemCoreGrid.HeatFor(percent));

    [Fact]
    public void CoreGrid_NaNPercentIsCalm() => Assert.Equal(CoreHeatLevel.Calm, SystemCoreGrid.HeatFor(double.NaN));

    [Theory]
    [InlineData(16, 1000, 136)]
    [InlineData(16, 730, 136)]  // 1080 window -> 8 cols x 2 rows
    [InlineData(16, 700, 136)]
    [InlineData(16, 699, 280)]
    [InlineData(16, 630, 280)]  // 980 window -> 4 cols x 4 rows
    [InlineData(16, 500, 280)]
    [InlineData(16, 200, 568)]
    [InlineData(8, 1000, 64)]
    [InlineData(0, 1000, 76)]
    public void CoreGrid_HeightForWidthAddsGaps(int count, int width, int expected) =>
        Assert.Equal(expected, SystemCoreGrid.HeightForWidth(width, count));

    [Fact]
    public void CoreGrid_HeightFor16CoresMatchesAutoHeightDefault()
    {
        Assert.Equal(136, SystemCoreGrid.HeightForWidth(1000, 16));
        Assert.Equal(280, SystemCoreGrid.HeightForWidth(500, 16));
        Assert.Equal(568, SystemCoreGrid.HeightForWidth(200, 16));
    }

    [Fact]
    public void CoreGrid_SummaryReportsCountAverageAndHighestCore()
    {
        var text = SystemCoreGrid.SummaryText(Cores(10, 20, 42, 5));
        Assert.Equal("CPU cores: 4 logical processors, average 19%, highest CPU 3 at 42%.", text);
    }

    [Fact]
    public void CoreGrid_SummaryHandlesSingleCoreAndEmpty()
    {
        Assert.Equal("CPU cores: 1 logical processor, average 7%, highest CPU 1 at 7%.", SystemCoreGrid.SummaryText(Cores(7)));
        Assert.Equal("CPU cores: waiting for samples.", SystemCoreGrid.SummaryText(Array.Empty<CoreUsage>()));
    }

    [Fact]
    public void CoreGrid_SummaryRoundsHalfAwayFromZeroAndClamps()
    {
        // (0 + 100 + 100 + 1) / 4 = 50.25 -> 50; highest is CPU 2 at 100.
        var text = SystemCoreGrid.SummaryText(Cores(0, 100, 100, 1));
        Assert.Equal("CPU cores: 4 logical processors, average 50%, highest CPU 2 at 100%.", text);
        Assert.Contains("average 68%", SystemCoreGrid.SummaryText(Cores(65, 70))); // 67.5 rounds away from zero
    }

    [Fact]
    public void CoreGrid_SummaryUsesIndexLabelWhenLabelMissing()
    {
        var cores = new[] { new CoreUsage(3, "", 12) };
        Assert.Equal("CPU cores: 1 logical processor, average 12%, highest CPU 4 at 12%.", SystemCoreGrid.SummaryText(cores));
    }

    // ----- 0.36: the clipping regression — every tile rect must sit inside the grid's height at the card width -----
    [Theory]
    [InlineData(1570)] // 1920 CPU card inner width
    [InlineData(1680)] // 2560 CPU card inner width
    [InlineData(1250)] // 1600
    [InlineData(730)]  // 1080 window (8 x 2 now)
    [InlineData(630)]  // 980 window (4 x 4)
    public void CoreGrid_TileRects_CoverAll16InsideTheGridHeight(int width)
    {
        var needHeight = SystemCoreGrid.HeightForWidth(width, 16);
        var cols = SystemCoreGrid.ColumnsForWidth(width, 16);
        var rows = SystemCoreGrid.RowsFor(16, cols);
        Assert.Equal(rows, (int)Math.Ceiling(16.0 / cols));
        var lefts = new HashSet<int>();
        var tops = new HashSet<int>();
        for (var i = 0; i < 16; i++)
        {
            var r = SystemCoreGrid.TileRectAt(width, 16, i);
            Assert.InRange(r.Left, 0f, width);
            Assert.InRange(r.Right, 0f, width + 0.01f);
            Assert.InRange(r.Top, 0f, needHeight);
            Assert.InRange(r.Bottom, 0f, needHeight + 0.01f);
            Assert.Equal(SystemCoreGrid.TileHeight, r.Height);
            lefts.Add((int)Math.Round(r.Left));
            tops.Add((int)Math.Round(r.Top));
        }
        Assert.Equal(cols, lefts.Count);
        Assert.Equal(rows, tops.Count);
        // Every tile has real width (no 0-px / crushed columns).
        var minW = Enumerable.Range(0, 16).Min(i => SystemCoreGrid.TileRectAt(width, 16, i).Width);
        Assert.True(minW >= 80f, "tile width " + minW);
    }

    [Fact]
    public void CoreGrid_TileRects_LastRowEndsExactlyAtTheGridHeight()
    {
        // 8 x 2 at 1080/1920/2560: the second row (CPU 9..16) ends at 2*64 + 8 = 136 - the height the card must give.
        Assert.Equal(136, SystemCoreGrid.HeightForWidth(730, 16));
        Assert.Equal(72f, SystemCoreGrid.TileRectAt(730, 16, 8).Top);
        Assert.Equal(136f, SystemCoreGrid.TileRectAt(730, 16, 15).Bottom);
        // 4 x 4 at 980: CPU 16 ends at 4*64 + 3*8 = 280.
        Assert.Equal(280, SystemCoreGrid.HeightForWidth(630, 16));
        Assert.Equal(216f, SystemCoreGrid.TileRectAt(630, 16, 12).Top);
        Assert.Equal(280f, SystemCoreGrid.TileRectAt(630, 16, 15).Bottom);
    }

    [Fact]
    public void CoreGrid_TileRects_AreInOrderLeftToRightThenTopToBottom_NoOverlap()
    {
        const int width = 1680;
        var rects = Enumerable.Range(0, 16).Select(i => SystemCoreGrid.TileRectAt(width, 16, i)).ToArray();
        for (var i = 0; i < 7; i++) Assert.True(rects[i].Left < rects[i + 1].Left, "row 0 order at " + i);
        for (var i = 8; i < 15; i++) Assert.True(rects[i].Left < rects[i + 1].Left, "row 1 order at " + i);
        for (var i = 0; i < 8; i++) Assert.True(rects[i].Top < rects[i + 8].Top, "row 1 below at " + i);
        for (var i = 0; i < 16; i++)
            for (var j = i + 1; j < 16; j++)
                Assert.False(rects[i].IntersectsWith(rects[j]), "overlap " + i + "/" + j);
        // CPU 1 is top-left, CPU 16 is bottom-right.
        Assert.Equal(0f, rects[0].Left);
        Assert.Equal(0f, rects[0].Top);
        Assert.Equal(width, rects[15].Right, 2);
        Assert.Equal(SystemCoreGrid.HeightForWidth(width, 16), rects[15].Bottom, 2);
    }

    [Theory]
    [InlineData(null, 0f)]
    [InlineData(-5, 0f)]
    [InlineData(0, 0f)]
    [InlineData(67, 241.2f)]
    [InlineData(100, 359.9f)]
    [InlineData(150, 359.9f)]
    public void RingGauge_SweepDegreesClampsPercentTo359Point9(int? percent, float expected) =>
        Assert.Equal(expected, SystemRingGauge.SweepDegrees(percent), 2);

    [Theory]
    [InlineData(null, null)]
    [InlineData(-1, 0)]
    [InlineData(67, 67)]
    [InlineData(100, 100)]
    [InlineData(250, 100)]
    public void RingGauge_ClampPercentKeepsNullDistinct(int? input, int? expected) =>
        Assert.Equal(expected, SystemRingGauge.ClampPercent(input));

    [Theory]
    [InlineData(KpiTone.Normal, "Normal")]
    [InlineData(KpiTone.Accent, "Live")]
    [InlineData(KpiTone.Warning, "Warm")]
    [InlineData(KpiTone.Danger, "High")]
    [InlineData(KpiTone.Muted, "Idle")]
    public void KpiTile_ToneLabel(KpiTone tone, string expected) => Assert.Equal(expected, SystemKpiTile.ToneLabel(tone));

    [Fact]
    public void KpiTile_AccessibleNameListsCaptionValueToneAndDetail()
    {
        Assert.Equal("CPU 16%, Normal, 8 logical processors", SystemKpiTile.BuildAccessibleName("CPU", "16%", "8 logical processors", KpiTone.Normal));
        Assert.Equal("Memory 67%, High, 10.7 of 16 GB", SystemKpiTile.BuildAccessibleName("Memory", "67%", "10.7 of 16 GB", KpiTone.Danger));
        Assert.Equal("GPU --, Idle", SystemKpiTile.BuildAccessibleName("GPU", "--", "", KpiTone.Muted));
    }

    [Fact]
    public void CoreUsage_HistoryDefaultsToNull()
    {
        var c = new CoreUsage(1, "CPU 1", 12.5);
        Assert.Null(c.History);
        Assert.Equal(1, c.Index);
        Assert.Equal("CPU 1", c.Label);
        Assert.Equal(12.5, c.Percent);
    }
}
