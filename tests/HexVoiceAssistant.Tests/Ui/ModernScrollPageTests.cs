using System.Drawing;
using System.Windows.Forms;
using Xunit;

namespace HexVoiceAssistant.Tests.Ui;

public sealed class ModernScrollPageTests
{
    [Fact]
    public void ScrollPageNeverEnablesNativeAutoScroll()
    {
        using var page = new ModernScrollPage();
        Assert.False(page.AutoScroll);
    }

    [Fact]
    public void ScrollOffsetMovesCardsAndClampsToTheContentHeight()
    {
        using var page = new ModernScrollPage { Size = new Size(400, 200), Padding = new Padding(0) };
        var first = new Panel { Size = new Size(380, 100), Margin = new Padding(0, 0, 0, 10) };
        var second = new Panel { Size = new Size(380, 100), Margin = new Padding(0, 0, 0, 10) };
        page.Controls.Add(first);
        page.Controls.Add(second);
        page.ContentHeight = 320;
        page.PerformLayout();

        var firstTop = first.Top;
        var secondTop = second.Top;
        Assert.True(secondTop > firstTop);

        page.SetScrollOffset(60);
        Assert.Equal(60, page.ScrollOffset);
        Assert.Equal(firstTop - 60, first.Top);
        Assert.Equal(secondTop - 60, second.Top);

        page.SetScrollOffset(9999);
        Assert.Equal(120, page.ScrollOffset); // content height 320 - viewport 200
        page.SetScrollOffset(-5);
        Assert.Equal(0, page.ScrollOffset);
    }

    [Fact]
    public void ScrolledEventFiresOnlyWhenTheOffsetChanges()
    {
        using var page = new ModernScrollPage { Size = new Size(400, 200) };
        page.ContentHeight = 500;
        page.PerformLayout();
        var count = 0;
        page.Scrolled += (_, _) => count++;

        page.ScrollBy(40);
        page.ScrollBy(0);
        page.SetScrollOffset(40);
        page.SetScrollOffset(300);

        Assert.Equal(2, count);
        Assert.Equal(300, page.ScrollOffset);
    }

    [Theory]
    [InlineData(120, 3, 60)]
    [InlineData(-120, 3, 60)]
    [InlineData(240, 3, 120)]
    [InlineData(0, 3, 0)]
    [InlineData(120, 0, 60)]
    [InlineData(120, 1, 24)]
    [InlineData(120, 5, 100)]
    public void WheelStepForScalesNotchesAndRespectsTheSystemLineCount(int delta, int lines, int expected)
    {
        Assert.Equal(expected, ModernScrollPage.WheelStepFor(delta, lines));
    }

    [Fact]
    public void WheelMessageScrollsAwayFromTheWheelDirection()
    {
        // Wheel up (positive delta) moves content up the page; negative delta moves it back down.
        Assert.Equal(-60, -Math.Sign(120) * ModernScrollPage.WheelStepFor(120, 3));
        Assert.Equal(60, -Math.Sign(-120) * ModernScrollPage.WheelStepFor(-120, 3));
    }

    [Fact]
    public void EaseOutCubicStartsFastAndSettlesAtBothEnds()
    {
        Assert.Equal(0.0, UiMotion.EaseOutCubic(0.0), 6);
        Assert.Equal(1.0, UiMotion.EaseOutCubic(1.0), 6);
        Assert.Equal(0.875, UiMotion.EaseOutCubic(0.5), 6);
        var previous = 0.0;
        for (var i = 1; i <= 20; i++)
        {
            var value = UiMotion.EaseOutCubic(i / 20.0);
            Assert.True(value > previous);
            previous = value;
        }
        // Ease-out covers most of the distance early: half the time is not half the distance.
        Assert.True(UiMotion.EaseOutCubic(0.25) > 0.5);
    }

    [Fact]
    public void SmoothWheelNotchesAccumulateAndEaseToTheTarget()
    {
        using var page = new ModernScrollPage { Size = new Size(400, 200), Padding = new Padding(0) };
        var first = new Panel { Size = new Size(380, 100), Margin = new Padding(0, 0, 0, 10) };
        var second = new Panel { Size = new Size(380, 100), Margin = new Padding(0, 0, 0, 10) };
        page.Controls.Add(first);
        page.Controls.Add(second);
        page.ContentHeight = 1000;
        page.PerformLayout();
        page.AnimateForTests = true;
        var firstTop = first.Top;

        page.ScrollBySmooth(60);
        page.ScrollBySmooth(60);
        Assert.Equal(120, page.ScrollTarget);
        Assert.True(page.IsScrollAnimating);
        Assert.Equal(0, page.ScrollOffset);

        page.AdvanceScrollAnimationForTest(0);
        Assert.Equal(0, page.ScrollOffset);
        page.AdvanceScrollAnimationForTest(60);
        var midway = page.ScrollOffset;
        Assert.InRange(midway, 1, 119);
        Assert.Equal(firstTop - midway, first.Top); // cards move with the animated offset
        Assert.True(page.IsScrollAnimating);

        page.AdvanceScrollAnimationForTest(190);
        Assert.Equal(120, page.ScrollOffset);
        Assert.False(page.IsScrollAnimating);
        Assert.Equal(firstTop - 120, first.Top);
    }

    [Fact]
    public void AnimationRetargetsFromTheCurrentOffsetAndClampsToTheRange()
    {
        using var page = new ModernScrollPage { Size = new Size(400, 200) };
        page.ContentHeight = 1000;
        page.PerformLayout();
        page.AnimateForTests = true;

        page.AnimateScrollTo(300);
        page.AdvanceScrollAnimationForTest(60);
        var midway = page.ScrollOffset;
        Assert.True(midway > 0 && midway < 300);
        page.ScrollBySmooth(60);
        Assert.Equal(360, page.ScrollTarget);
        page.AdvanceScrollAnimationForTest(190);
        Assert.Equal(360, page.ScrollOffset);

        page.AnimateScrollTo(99999);
        Assert.Equal(800, page.ScrollTarget); // 1000 content - 200 viewport
        page.AdvanceScrollAnimationForTest(190);
        Assert.Equal(800, page.ScrollOffset);
    }

    [Fact]
    public void DirectSetCancelsARunningAnimationAndKeepsTheClamp()
    {
        using var page = new ModernScrollPage { Size = new Size(400, 200) };
        page.ContentHeight = 1000;
        page.PerformLayout();
        page.AnimateForTests = true;

        page.AnimateScrollTo(400);
        page.AdvanceScrollAnimationForTest(60);
        page.SetScrollOffset(25);
        Assert.False(page.IsScrollAnimating);
        Assert.Equal(25, page.ScrollOffset);
        page.SetScrollOffset(-50);
        Assert.Equal(0, page.ScrollOffset);
    }
}
