using System.Drawing;
using System.Windows.Forms;
using Xunit;

namespace HexVoiceAssistant.Tests.Ui;

public sealed class CommandListTests
{
    private static ThemePalette Dark => ThemeCatalog.Resolve("Dark", true);

    [Fact]
    public void RowKeepsTheAccessibilityContractAndUsesPillActions()
    {
        var mapping = new CommandMapping("Chrome", @"C:\Fake\chrome.exe", new[] { "google chrome" }, new[] { "chrome" });
        using var row = new CommandRowPanel(mapping, Dark, _ => { }, _ => { });

        Assert.Equal(72, row.Height);
        Assert.Equal(DockStyle.Fill, row.Dock);
        Assert.Equal("Command Chrome", row.NameLabel.AccessibleName);
        Assert.Equal("Chrome", row.NameLabel.Text);
        Assert.Equal("Command details Chrome", row.DetailLabel.AccessibleName);
        Assert.Equal("Edit command Chrome", row.EditButton.AccessibleName);
        Assert.Equal("Remove command Chrome", row.RemoveButton.AccessibleName);
        Assert.Equal(ButtonKind.Secondary, row.EditButton.Kind);
        Assert.Equal(ButtonKind.DangerSubtle, row.RemoveButton.Kind);
        Assert.Equal("Edit", row.EditButton.Text);
        Assert.Equal("Remove", row.RemoveButton.Text);
        Assert.True(row.EditButton.TabStop);
        Assert.True(row.RemoveButton.TabStop);
    }

    [Fact]
    public void DetailLineSplitsOpensAlsoAndCloseWithQuietSeparators()
    {
        var full = new CommandMapping("Chrome", @"C:\Fake\chrome.exe", new[] { "google chrome", "browser" }, new[] { "chrome" });
        var text = CommandRowPanel.Describe(full);

        Assert.StartsWith("Opens  C:\\Fake\\chrome.exe", text);
        Assert.Contains("   ·   Also  google chrome, browser", text);
        Assert.Contains("   ·   Close  chrome", text);
        Assert.DoesNotContain("Opens:", text);
        Assert.DoesNotContain(" • ", text);

        var minimal = new CommandMapping("Calculator", "calc.exe", Array.Empty<string>(), Array.Empty<string>());
        var minimalText = CommandRowPanel.Describe(minimal);
        Assert.Equal("Opens  calc.exe", minimalText);
        Assert.DoesNotContain("Also", minimalText, StringComparison.Ordinal);
        Assert.DoesNotContain("Close", minimalText, StringComparison.Ordinal);
    }

    [Fact]
    public void RowBoundsFitInsideItsOwnSurfaceAndButtonsDoNotOverlapTheText()
    {
        var mapping = new CommandMapping("Discord", "discord", Array.Empty<string>(), Array.Empty<string>());
        using var row = new CommandRowPanel(mapping, Dark, _ => { }, _ => { });
        row.Size = new Size(720, CommandRowPanel.RowHeight);
        row.PerformLayout();

        Assert.True(row.Width > 400);
        Assert.InRange(row.NameLabel.Right, 100, row.EditButton.Left - 8);
        Assert.InRange(row.DetailLabel.Right, 100, row.EditButton.Left - 8);
        Assert.Equal(row.NameLabel.Left, row.DetailLabel.Left);
        Assert.True(row.EditButton.Right + 8 <= row.RemoveButton.Left);
        Assert.True(row.RemoveButton.Right <= row.Width);
        Assert.True(row.NameLabel.Top >= 0 && row.DetailLabel.Bottom <= row.Height);
        Assert.True(row.EditButton.Top >= 0 && row.EditButton.Bottom <= row.Height);
    }

    [Fact]
    public void SeparatorIsOnlyDrawnWhenRequested()
    {
        var mapping = new CommandMapping("Steam", "steam", Array.Empty<string>(), Array.Empty<string>());
        using var row = new CommandRowPanel(mapping, Dark, _ => { }, _ => { });

        Assert.True(row.ShowSeparator);
        row.ShowSeparator = false;
        Assert.False(row.ShowSeparator);
        row.ShowSeparator = true;
        Assert.True(row.ShowSeparator);
    }
}
