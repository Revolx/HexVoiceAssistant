using Xunit;

namespace HexVoiceAssistant.Tests.Ui;

public sealed class HandsFreeLayoutTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(630, 1)]
    [InlineData(1080, 1)]
    [InlineData(1499, 1)]
    [InlineData(1500, 2)]
    [InlineData(1610, 2)]
    [InlineData(2252, 2)]
    public void WideBreakpointSwitchesToTwoColumns(int width, int expected)
    {
        Assert.Equal(expected, HandsFreeLayout.ColumnsForWidth(width));
    }

    [Fact]
    public void SingleColumnUsesTheWholeContentWidth()
    {
        Assert.Equal(1080, HandsFreeLayout.ColumnWidthFor(1080));
        Assert.Equal(1499, HandsFreeLayout.ColumnWidthFor(1499));
    }

    [Fact]
    public void WideColumnsShareTheWidthMinusTheGap()
    {
        Assert.Equal(742, HandsFreeLayout.ColumnWidthFor(1500));
        Assert.Equal(797, HandsFreeLayout.ColumnWidthFor(1610));
        Assert.Equal(852, HandsFreeLayout.ColumnWidthFor(2252));
    }

    [Fact]
    public void UltrawideContentIsCappedAndCentredInsteadOfStretched()
    {
        Assert.Equal(1720, HandsFreeLayout.GridWidthFor(2252));
        Assert.Equal(1720, HandsFreeLayout.GridWidthFor(4000));
        Assert.Equal(266, HandsFreeLayout.SideMarginFor(2252));
        Assert.Equal(0, HandsFreeLayout.SideMarginFor(1610));
        // Two columns plus the gap never exceed the capped grid, so fields and text stay readable.
        Assert.True((HandsFreeLayout.ColumnWidthFor(4000) * 2) + HandsFreeLayout.CardGap <= HandsFreeLayout.MaxContentWidth);
    }
}
