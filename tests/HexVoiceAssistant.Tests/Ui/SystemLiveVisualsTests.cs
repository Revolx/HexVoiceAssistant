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
    [InlineData(899, 16, 4)]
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
