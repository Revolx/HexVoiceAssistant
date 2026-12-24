using System.Drawing;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests.Ui;

public sealed class CompactButtonTests
{
    [Theory]
    [InlineData(26, 2)]
    [InlineData(34, 2)]
    [InlineData(43, 2)]
    [InlineData(44, 10)]
    [InlineData(70, 10)]
    [InlineData(164, 10)]
    public void TextInsetForWidth_LeavesIconButtonsRoomAndKeepsNormalPadding(int width, int expected)
    {
        Assert.Equal(expected, ModernButton.TextInsetForWidth(width));
    }

    [Fact]
    public void SpecsRowCopyButton_FitsTheGlyphWithoutClipping()
    {
        // ModernButton paints its text inside [inset .. width-inset]; the copy glyph needs a usable text area.
        var textArea = SystemSpecsDialog.RowCopyButtonWidth - (ModernButton.TextInsetForWidth(SystemSpecsDialog.RowCopyButtonWidth) * 2);
        Assert.True(textArea >= 24, "copy glyph text area was only " + textArea + "px");
        Assert.True(SystemSpecsDialog.RowCopyColumnWidth >= SystemSpecsDialog.RowCopyButtonWidth + 2, "copy button column is narrower than the button");
    }

    [Fact]
    public void SpecsRowCopyButton_IsNotTheOldClippedSize()
    {
        Assert.True(SystemSpecsDialog.RowCopyButtonWidth >= 32);
        Assert.True(SystemSpecsDialog.RowCopyButtonHeight >= 26);
    }
}
