using System.Drawing;
using Xunit;

namespace HexVoiceAssistant.Tests.Ui;

public sealed class AppIconCacheTests
{
    private sealed class FakeSource : IAppIconSource
    {
        private readonly Dictionary<string, string> _keys = new(StringComparer.OrdinalIgnoreCase);

        public FakeSource(params (string Name, string Key)[] entries)
        {
            foreach (var (name, key) in entries) _keys[name] = key;
        }

        public int Calls { get; private set; }

        public string? FindApplicationIconKey(CommandMapping mapping)
        {
            Calls++;
            return _keys.TryGetValue(mapping.Name, out var key) ? key : null;
        }
    }

    private static CommandMapping Map(string name, string target = "x") =>
        new(name, target, Array.Empty<string>(), Array.Empty<string>());

    [Fact]
    public void EachIconIsLoadedOnceAndReusedAcrossCommands()
    {
        var source = new FakeSource(("Chrome", @"C:\Fake\chrome.exe"), ("Chrome Dev", @"C:\Fake\chrome.exe"));
        var loads = 0;
        using var cache = new AppIconCache(source, (key, size) =>
        {
            loads++;
            Assert.Equal(@"C:\Fake\chrome.exe", key);
            Assert.Equal(AppIconCache.IconPixelSize, size);
            return new Bitmap(8, 8);
        });
        var chrome = Map("Chrome", "chrome");

        var first = cache.Resolve(chrome);
        var second = cache.Resolve(chrome);
        var dev = cache.Resolve(Map("Chrome Dev", "chrome"));

        Assert.Equal(CommandIconKind.Application, first.Kind);
        Assert.Equal(@"C:\Fake\chrome.exe", first.SourceKey);
        Assert.NotNull(first.Image);
        Assert.Same(first, second);
        Assert.Same(first.Image, dev.Image);
        Assert.Equal(1, loads);
        Assert.Equal(2, source.Calls); // same mapping resolves once; the second command shares the key's bitmap
    }

    [Fact]
    public void FailedIconLoadsFallBackToGlyphOrInitialAndAreCached()
    {
        var source = new FakeSource(("Task Manager", "taskmgr.exe"), ("Discord", "discord.exe"));
        var loads = 0;
        using var cache = new AppIconCache(source, (_, _) =>
        {
            loads++;
            return null;
        });
        var taskManager = Map("Task Manager", "taskmgr");

        var tm = cache.Resolve(taskManager);
        var tmAgain = cache.Resolve(taskManager);
        var discord = cache.Resolve(Map("Discord", "discord"));

        Assert.Equal(CommandIconKind.Glyph, tm.Kind);
        Assert.Equal(CommandGlyph.TaskManager, tm.Glyph);
        Assert.Null(tm.Image);
        Assert.Same(tm, tmAgain);
        Assert.Equal(CommandIconKind.Initial, discord.Kind);
        Assert.Equal("D", discord.Initial);
        Assert.Equal(2, loads); // a missing icon is remembered instead of retried on every repaint/rebuild
    }

    [Fact]
    public void PreferredGlyphsAndInitialsNeverCallTheLoader()
    {
        var source = new FakeSource(("Show desktop", @"C:\Fake\explorer.exe"));
        var loads = 0;
        using var cache = new AppIconCache(source, (_, _) =>
        {
            loads++;
            return new Bitmap(8, 8);
        });

        var desktop = cache.Resolve(Map("Show desktop", "explorer.exe"));
        var unknown = cache.Resolve(Map("Unknown", @"C:\Fake\unknown.exe"));

        Assert.Equal(CommandGlyph.ShowDesktop, desktop.Glyph);
        Assert.Equal(CommandIconKind.Initial, unknown.Kind);
        Assert.Equal("U", unknown.Initial);
        Assert.Equal(0, loads);
        Assert.Equal(1, source.Calls); // only the non-glyph command asked the source
    }

    [Fact]
    public void DisposeReleasesOwnedBitmapsAndLaterResolvesFallBackWithoutReloading()
    {
        var source = new FakeSource(("Chrome", @"C:\Fake\chrome.exe"));
        var loads = 0;
        var cache = new AppIconCache(source, (_, _) =>
        {
            loads++;
            return new Bitmap(8, 8);
        });
        var chrome = Map("Chrome", "chrome");
        var resolved = cache.Resolve(chrome);
        var image = resolved.Image;
        Assert.NotNull(image);
        Assert.Equal(1, loads);

        cache.Dispose();
        cache.Dispose(); // idempotent

        // The cache owns the bitmap: disposal must release it (using it afterwards is invalid).
        Assert.Throws<ArgumentException>(() => _ = image!.Width);
        var after = cache.Resolve(chrome);
        Assert.Equal(CommandIconKind.Initial, after.Kind);
        Assert.Equal("C", after.Initial);
        Assert.Null(after.Image);
        Assert.Equal(1, loads);
    }

    [Fact]
    public void IconLoaderExceptionIsTreatedAsAMissingIcon()
    {
        var source = new FakeSource(("Chrome", @"C:\Fake\chrome.exe"));
        using var cache = new AppIconCache(source, (_, _) => throw new IOException("shell exploded"));

        var visual = cache.Resolve(Map("Chrome", "chrome"));

        Assert.Equal(CommandIconKind.Initial, visual.Kind);
        Assert.Equal("C", visual.Initial);
    }

    [Fact]
    public void OptionalTraceRecordsTheFinalDecisionForEachRow()
    {
        var path = Path.Combine(Path.GetTempPath(), "hex-icon-trace-" + Guid.NewGuid().ToString("N") + ".tsv");
        try
        {
            var source = new FakeSource(("Chrome", @"C:\Fake\chrome.exe"));
            using (var cache = new AppIconCache(source, (_, _) => new Bitmap(8, 8), path))
            {
                cache.Resolve(Map("Chrome", "chrome"));
                cache.Resolve(Map("Show desktop", "x"));
                cache.Resolve(Map("Mystery", "x"));
            }

            var lines = File.ReadAllLines(path);
            Assert.Equal(3, lines.Length);
            Assert.Equal("Chrome\tApplication\tC:\\Fake\\chrome.exe", lines[0]);
            Assert.Equal("Show desktop\tGlyph\tU+E7F4 Show desktop", lines[1]);
            Assert.Equal("Mystery\tInitial\tM", lines[2]);
        }
        finally
        {
            try { File.Delete(path); } catch (IOException) { }
        }
    }

    [Fact]
    public void InstalledAppChoiceForTheEditorUsesTheSameCacheAndIconKey()
    {
        const string target = @"shell:AppsFolder\SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify";
        var source = new FakeSource(("Spotify", target));
        var loads = 0;
        using var cache = new AppIconCache(source, (key, _) =>
        {
            loads++;
            Assert.Equal(target, key);
            return new Bitmap(8, 8);
        });
        var choice = new InstalledAppChoice("Spotify", target, "Store app", Array.Empty<string>(), null);

        var visual = cache.ResolveInstalledApp(choice);

        Assert.Equal(CommandIconKind.Application, visual.Kind);
        Assert.Equal(target, visual.SourceKey);
        Assert.NotNull(visual.Image);
        Assert.Equal(1, loads);
    }
}
