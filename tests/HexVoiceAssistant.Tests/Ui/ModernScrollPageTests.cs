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
}
