using System.Drawing;
using Xunit;

namespace HexVoiceAssistant.Tests.Ui;

public sealed class CommandRowIconTests
{
    private static ThemePalette Dark => ThemeCatalog.Resolve("Dark", true);

    private sealed class FakeSource : IAppIconSource
    {
        public int Calls { get; private set; }

        public string? FindApplicationIconKey(CommandMapping mapping)
        {
            Calls++;
            if (mapping.Name == "Chrome") return @"C:\Fake\chrome.exe";
            if (mapping.Name == "Task Manager") return "C:\\Windows\\System32\\Taskmgr.exe";
            return null;
        }
    }

    [Fact]
    public void BuiltInRowUsesASemanticGlyphWithoutAProvider()
    {
        var mapping = new CommandMapping("Show desktop", "explorer.exe", Array.Empty<string>(), Array.Empty<string>());
        using var row = new CommandRowPanel(mapping, Dark, _ => { }, _ => { });

        Assert.Equal(CommandIconKind.Glyph, row.IconVisual.Kind);
        Assert.Equal(CommandGlyph.ShowDesktop, row.IconVisual.Glyph);
        Assert.Equal("Command Show desktop", row.NameLabel.AccessibleName);
    }

    [Fact]
    public void UnknownRowUsesTheExistingInitialTileFallback()
    {
        var mapping = new CommandMapping("Qwerty", @"C:\Fake\qwerty.exe", Array.Empty<string>(), Array.Empty<string>());
        using var row = new CommandRowPanel(mapping, Dark, _ => { }, _ => { });

        Assert.Equal(CommandIconKind.Initial, row.IconVisual.Kind);
        Assert.Equal("Q", row.IconVisual.Initial);
        Assert.Null(row.IconVisual.Image);
    }

    [Fact]
    public void RowResolvesItsIconFromTheInjectedProviderLazilyAndOnlyOnce()
    {
        var source = new FakeSource();
        using var cache = new AppIconCache(source, (_, _) => new Bitmap(8, 8));
        var mapping = new CommandMapping("Chrome", "chrome", Array.Empty<string>(), Array.Empty<string>());
        using var row = new CommandRowPanel(mapping, Dark, _ => { }, _ => { }, cache);

        Assert.Equal(0, source.Calls); // constructing the hidden row must not scan installed apps
        var visual = row.IconVisual;
        var again = row.IconVisual;

        Assert.Equal(CommandIconKind.Application, visual.Kind);
        Assert.Equal(@"C:\Fake\chrome.exe", visual.SourceKey);
        Assert.NotNull(visual.Image);
        Assert.Same(visual, again);
        Assert.Equal(1, source.Calls);
        Assert.Equal("Command Chrome", row.NameLabel.AccessibleName);
        Assert.Equal("Edit command Chrome", row.EditButton.AccessibleName);
    }

    [Fact]
    public void UnloadableIconFallsBackToTheGlyphForAKnownAction()
    {
        var source = new FakeSource();
        using var cache = new AppIconCache(source, (_, _) => null);
        var mapping = new CommandMapping("Task Manager", "taskmgr", Array.Empty<string>(), Array.Empty<string>());
        using var row = new CommandRowPanel(mapping, Dark, _ => { }, _ => { }, cache);

        Assert.Equal(CommandIconKind.Glyph, row.IconVisual.Kind);
        Assert.Equal(CommandGlyph.TaskManager, row.IconVisual.Glyph);
    }
}
