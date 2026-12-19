using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

[Collection(SettingsStoreCollection.Name)]
public class InstalledAppSearchTests
{
    private static void WithStartMenu(Action body)
    {
        var previous = Environment.GetEnvironmentVariable("HEXVOICE_START_MENU_SEARCH_DIRS");
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-app-search-" + Guid.NewGuid().ToString("N"));
        try
        {
            AddShortcut(root, @"User\Brave.lnk");
            AddShortcut(root, @"User\Discord.lnk");
            AddShortcut(root, @"Common\Google Chrome.lnk");
            AddShortcut(root, @"Common\Visual Studio Code.lnk");
            AddShortcut(root, @"Common\Notepad.lnk");
            AddShortcut(root, @"Common\Ignored.txt");
            Environment.SetEnvironmentVariable("HEXVOICE_START_MENU_SEARCH_DIRS", root);
            body();
        }
        finally
        {
            Environment.SetEnvironmentVariable("HEXVOICE_START_MENU_SEARCH_DIRS", previous);
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }

    private static void AddShortcut(string root, string relativePath)
    {
        var path = Path.Combine(root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "stub");
    }

    [Fact]
    public void Discover_ListsStartMenuShortcutsAndAttachesDefaultAliases()
    {
        WithStartMenu(() =>
        {
            var apps = InstalledAppSearch.Discover();
            var names = apps.Select(app => app.Name).ToArray();
            Assert.Contains("Brave", names);
            Assert.Contains("Discord", names);
            Assert.Contains("Google Chrome", names);
            Assert.Contains("Visual Studio Code", names);
            Assert.Contains("Notepad", names);
            Assert.DoesNotContain("Ignored", names);
            Assert.All(apps, app => Assert.True(File.Exists(app.Target)));

            var vsCode = apps.Single(app => app.Name == "Visual Studio Code");
            Assert.Contains("vscode", vsCode.Aliases);
            Assert.Contains("VS Code", vsCode.Aliases);
            var chrome = apps.Single(app => app.Name == "Google Chrome");
            Assert.Contains("Chrome", chrome.Aliases);
            Assert.Contains("chrome browser", chrome.Aliases);
        });
    }

    [Fact]
    public void Search_RanksNamesAndAliasesForTheCommandEditor()
    {
        WithStartMenu(() =>
        {
            Assert.Equal("Brave", InstalledAppSearch.Search("brave").First().Name);
            Assert.Equal("Google Chrome", InstalledAppSearch.Search("google chrome").First().Name);
            Assert.Equal("Google Chrome", InstalledAppSearch.Search("chrome").First().Name);
            Assert.Equal("Visual Studio Code", InstalledAppSearch.Search("vscode").First().Name);
            Assert.Equal("Visual Studio Code", InstalledAppSearch.Search("studio code").First().Name);
            Assert.Equal("Brave", InstalledAppSearch.Search("BRAVE").First().Name);
            Assert.Empty(InstalledAppSearch.Search("zzz-no-such-app"));
            Assert.True(InstalledAppSearch.Search("", 2).Count <= 2);
            Assert.Single(InstalledAppSearch.Search("", 1));
        });
    }

    [Fact]
    public void Search_WithCachedList_DoesNotRequireStartMenu()
    {
        var cached = new[]
        {
            new InstalledAppChoice("Fake Brave", @"C:\Fake\Brave.lnk", "Start Menu", new[] { "browser" }, @"C:\Fake\Brave.lnk"),
            new InstalledAppChoice("Fake Music", @"C:\Fake\Music.lnk", "Start Menu", Array.Empty<string>(), @"C:\Fake\Music.lnk"),
        };
        var results = InstalledAppSearch.Search(cached, "fake");
        Assert.Equal(new[] { "Fake Brave", "Fake Music" }, results.Select(app => app.Name));
        Assert.Equal("Fake Brave", InstalledAppSearch.Search(cached, "browser").Single().Name);
        Assert.Empty(InstalledAppSearch.Search(cached, "spotify"));
    }

    [Fact]
    public void SuggestProcessNameForTarget_DerivesOnlySafeExecutableNames()
    {
        Assert.Equal("Brave", InstalledAppSearch.SuggestProcessNameForTarget(@"C:\Program Files\Brave\Brave.exe"));
        Assert.Equal("brave", InstalledAppSearch.SuggestProcessNameForTarget("brave.exe"));
        Assert.Equal("chrome", InstalledAppSearch.SuggestProcessNameForTarget("chrome"));
        Assert.Null(InstalledAppSearch.SuggestProcessNameForTarget("https://example.com/brave"));
        Assert.Null(InstalledAppSearch.SuggestProcessNameForTarget("shell:AppsFolder\\Brave"));
        Assert.Null(InstalledAppSearch.SuggestProcessNameForTarget(@"C:\Users\Me\Desktop\Brave.lnk"));
        Assert.Null(InstalledAppSearch.SuggestProcessNameForTarget("explorer.exe"));
        Assert.Null(InstalledAppSearch.SuggestProcessNameForTarget(""));
        Assert.Null(InstalledAppSearch.SuggestProcessNameForTarget(Path.GetTempPath()));
        var choice = new InstalledAppChoice("Brave", @"C:\Apps\brave.exe", "Start Menu", Array.Empty<string>(), null);
        Assert.Equal("brave", InstalledAppSearch.SuggestProcessName(choice));
    }
}
