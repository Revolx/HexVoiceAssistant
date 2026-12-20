using Xunit;

namespace HexVoiceAssistant.Tests.Ui;

public sealed class AppIconResolverTests
{
    private sealed class FakeAppSource : IAppIconSource
    {
        private readonly Dictionary<string, string> _keys = new(StringComparer.OrdinalIgnoreCase);

        public FakeAppSource(params (string Name, string Key)[] entries)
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

    private static CommandMapping Map(string name, string target = @"C:\Fake\app.exe", params string[] aliases) =>
        new(name, target, aliases, Array.Empty<string>());

    [Theory]
    [InlineData("Show desktop", nameof(CommandGlyph.ShowDesktop))]
    [InlineData("show me the desktop", nameof(CommandGlyph.ShowDesktop))]
    [InlineData("Lock computer", nameof(CommandGlyph.Lock))]
    [InlineData("Lock my computer", nameof(CommandGlyph.Lock))]
    [InlineData("Minimize all", nameof(CommandGlyph.Minimize))]
    [InlineData("Minimise all windows", nameof(CommandGlyph.Minimize))]
    [InlineData("Restore all", nameof(CommandGlyph.Restore))]
    [InlineData("Restore all windows", nameof(CommandGlyph.Restore))]
    [InlineData("Minimise active", nameof(CommandGlyph.Minimize))]
    [InlineData("Minimize this window", nameof(CommandGlyph.Minimize))]
    [InlineData("Open Downloads", nameof(CommandGlyph.Downloads))]
    [InlineData("Downloads folder", nameof(CommandGlyph.Downloads))]
    [InlineData("File Explorer", nameof(CommandGlyph.Folder))]
    [InlineData("Task Manager", nameof(CommandGlyph.TaskManager))]
    [InlineData("Open Settings", nameof(CommandGlyph.Settings))]
    [InlineData("close", nameof(CommandGlyph.Close))]
    [InlineData("Close an app (asks first)", nameof(CommandGlyph.Close))]
    public void BuiltInActionPhrasesMapToSemanticGlyphs(string phrase, string expectedGlyphName)
    {
        var expected = Enum.Parse<CommandGlyph>(expectedGlyphName);
        var choice = AppIconResolver.Resolve(Map(phrase), apps: null);

        Assert.Equal(CommandIconKind.Glyph, choice.Kind);
        Assert.Equal(expected, choice.Glyph);
        Assert.Null(choice.Key);
    }

    [Theory]
    [InlineData("Quick lock", "x", "lock my computer", nameof(CommandGlyph.Lock))]
    [InlineData("Top secret", "x", "lock computer", nameof(CommandGlyph.Lock))]
    [InlineData("Night night", "x", "show desktop", nameof(CommandGlyph.ShowDesktop))]
    [InlineData("Clear the screen", "x", "minimize all windows", nameof(CommandGlyph.Minimize))]
    [InlineData("System preferences", "ms-settings:", "", nameof(CommandGlyph.Settings))]
    [InlineData("Downloads place", "shell:Downloads", "", nameof(CommandGlyph.Downloads))]
    [InlineData("Saved files", @"C:\Users\Fake\Downloads", "", nameof(CommandGlyph.Downloads))]
    public void AliasAndWellKnownTargetPhrasesAlsoGetAGlyph(string name, string target, string alias, string expectedGlyphName)
    {
        var expected = Enum.Parse<CommandGlyph>(expectedGlyphName);
        var mapping = new CommandMapping(name, target, alias.Length == 0 ? Array.Empty<string>() : new[] { alias }, Array.Empty<string>());

        var glyph = AppIconResolver.FindGlyph(mapping);

        Assert.NotNull(glyph);
        Assert.Equal(expected, glyph!.Value.Glyph);
        Assert.Equal(expected, AppIconResolver.Resolve(mapping, apps: null).Glyph);
    }

    [Theory]
    [InlineData("Task Viewer")]
    [InlineData("Desktop Publishing")]
    [InlineData("Settings Manager")]
    [InlineData("Downloads manager")]
    [InlineData("Calculator")]
    [InlineData("My Music")]
    public void OrdinaryAppNamesDoNotStealSemanticGlyphs(string name)
    {
        var mapping = Map(name);

        Assert.Null(AppIconResolver.FindGlyph(mapping));
        var choice = AppIconResolver.Resolve(mapping, apps: null);
        Assert.Equal(CommandIconKind.Initial, choice.Kind);
        Assert.Equal(char.ToUpperInvariant(name[0]).ToString(), choice.Initial);
    }

    [Fact]
    public void PreferredActionGlyphsWinWithoutConsultingTheApplicationSource()
    {
        var source = new FakeAppSource(("Show desktop", @"C:\Fake\explorer.exe"), ("Open Downloads", @"C:\Fake\folder"));

        var desktop = AppIconResolver.Resolve(Map("Show desktop", "explorer.exe"), source);
        var downloads = AppIconResolver.Resolve(Map("Open Downloads", "C:\\Users\\Fake\\Downloads"), source);

        Assert.Equal(CommandGlyph.ShowDesktop, desktop.Glyph);
        Assert.Equal(CommandGlyph.Downloads, downloads.Glyph);
        Assert.Equal(0, source.Calls);
    }

    [Fact]
    public void ApplicationMappingsUseTheInjectedIconSource()
    {
        var source = new FakeAppSource(("Chrome", @"C:\Apps\chrome.exe"), ("My Music", "C:\\Apps\\music.exe"));

        var chrome = AppIconResolver.Resolve(Map("Chrome", "chrome"), source);
        var custom = AppIconResolver.Resolve(Map("My Music", @"C:\Apps\music.exe"), source);

        Assert.Equal(CommandIconKind.Application, chrome.Kind);
        Assert.Equal(@"C:\Apps\chrome.exe", chrome.Key);
        Assert.Null(chrome.Initial);
        Assert.Equal(CommandGlyph.None, chrome.Glyph);
        Assert.Equal(CommandIconKind.Application, custom.Kind);
        Assert.Equal("C:\\Apps\\music.exe", custom.Key);
        Assert.Equal(2, source.Calls);
    }

    [Fact]
    public void FallbackOrderIsApplicationThenGlyphThenInitial()
    {
        var taskManager = Map("Task Manager", "taskmgr");
        var withIcon = AppIconResolver.Resolve(taskManager, new FakeAppSource(("Task Manager", "C:\\Windows\\Taskmgr.exe")));
        var withoutIcon = AppIconResolver.Resolve(taskManager, new FakeAppSource());
        var discord = AppIconResolver.Resolve(Map("Discord", "discord"), new FakeAppSource());

        // Task Manager prefers its real app icon, then falls back to the diagnostic glyph, never to "T".
        Assert.Equal(CommandIconKind.Application, withIcon.Kind);
        Assert.Equal(CommandIconKind.Glyph, withoutIcon.Kind);
        Assert.Equal(CommandGlyph.TaskManager, withoutIcon.Glyph);
        // An ordinary app with no discoverable icon keeps the original initial tile.
        Assert.Equal(CommandIconKind.Initial, discord.Kind);
        Assert.Equal("D", discord.Initial);
    }

    [Fact]
    public void BlankNamesFallBackToQuestionMark()
    {
        var choice = AppIconResolver.Resolve(new CommandMapping("   ", "x", Array.Empty<string>(), Array.Empty<string>()), apps: null);

        Assert.Equal(CommandIconKind.Initial, choice.Kind);
        Assert.Equal("?", choice.Initial);
    }

    [Fact]
    public void CandidateNamesPutThePhraseFirstThenAliasesAndStemsWithoutPathNoise()
    {
        var chrome = new CommandMapping("Chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe", new[] { "google chrome", "chrome browser" }, new[] { "chrome" });
        Assert.Equal(new[] { "chrome", "google chrome", "chrome browser" }, AppIconResolver.CandidateNames(chrome));

        var custom = new CommandMapping("My Browser", @"C:\Fake\chrome.exe", Array.Empty<string>(), Array.Empty<string>());
        Assert.Equal(new[] { "my browser", "chrome" }, AppIconResolver.CandidateNames(custom));

        var site = new CommandMapping("Site", "https://example.com", Array.Empty<string>(), Array.Empty<string>());
        Assert.Equal(new[] { "site" }, AppIconResolver.CandidateNames(site));

        var bare = new CommandMapping("Edge", "msedge", Array.Empty<string>(), new[] { "msedge" });
        Assert.Equal(new[] { "edge", "msedge" }, AppIconResolver.CandidateNames(bare));
    }

    [Fact]
    public void EverySemanticGlyphHasADistinctMdl2CodePoint()
    {
        var glyphs = Enum.GetValues<CommandGlyph>().Where(glyph => glyph != CommandGlyph.None).ToArray();
        var codePoints = glyphs.Select(AppIconResolver.GlyphCharacter).ToArray();

        Assert.Equal(glyphs.Length, codePoints.Distinct().Count());
        Assert.All(codePoints, codePoint => Assert.InRange(codePoint, '\uE000', '\uF8FF'));
        Assert.All(glyphs, glyph => Assert.False(string.IsNullOrWhiteSpace(AppIconResolver.GlyphName(glyph))));
    }
}
