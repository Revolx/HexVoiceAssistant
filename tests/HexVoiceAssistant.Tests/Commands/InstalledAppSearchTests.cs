using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

[Collection(SettingsStoreCollection.Name)]
public class InstalledAppSearchTests
{
    private const string StartMenuDirsVariable = "HEXVOICE_START_MENU_SEARCH_DIRS";
    private const string AppsFolderEntriesVariable = "HEXVOICE_APPS_FOLDER_ENTRIES";
    private const string NoAppsFolderEntries = "-";
    private const string SpotifyAumid = "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify";

    private static void WithStartMenu(Action body, string? appsFolderEntries = null) => WithStartMenu(_ => body(), appsFolderEntries);

    private static void WithStartMenu(Action<string> body, string? appsFolderEntries = null)
    {
        var previousStartMenu = Environment.GetEnvironmentVariable(StartMenuDirsVariable);
        var previousAppsFolder = Environment.GetEnvironmentVariable(AppsFolderEntriesVariable);
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-app-search-" + Guid.NewGuid().ToString("N"));
        try
        {
            AddShortcut(root, @"User\Brave.lnk");
            AddShortcut(root, @"User\Discord.lnk");
            AddShortcut(root, @"Common\Google Chrome.lnk");
            AddShortcut(root, @"Common\Visual Studio Code.lnk");
            AddShortcut(root, @"Common\Notepad.lnk");
            AddShortcut(root, @"Common\Ignored.txt");
            Environment.SetEnvironmentVariable(StartMenuDirsVariable, root);
            // Always override the real shell AppsFolder (even when there are no Store apps) so tests never depend
            // on the machine's installed Store apps.
            Environment.SetEnvironmentVariable(AppsFolderEntriesVariable, appsFolderEntries ?? NoAppsFolderEntries);
            body(root);
        }
        finally
        {
            Environment.SetEnvironmentVariable(StartMenuDirsVariable, previousStartMenu);
            Environment.SetEnvironmentVariable(AppsFolderEntriesVariable, previousAppsFolder);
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
    public void Discover_WithTestSeamDoesNotEnumerateTheRealAppsFolder()
    {
        WithStartMenu(() =>
        {
            var apps = InstalledAppSearch.Discover();
            // The real machine has Store apps (Spotify, Calculator, Notepad, ...). With the seam set to "-" none
            // of them may appear: the real shell AppsFolder is not enumerated during tests.
            Assert.DoesNotContain(apps, app => app.Source == "Store app");
            Assert.DoesNotContain("Spotify", apps.Select(app => app.Name));
            Assert.Empty(InstalledAppSearch.Search("spotify"));
        });
    }

    [Fact]
    public void Discover_MergesStoreAppsAndPrefersStartMenuShortcutForDuplicates()
    {
        var entries = string.Join(";",
            "Spotify=" + SpotifyAumid,
            "Calculator=Microsoft.WindowsCalculator_8wekyb3d8bbwe!App",
            "Notepad=Microsoft.WindowsNotepad_8wekyb3d8bbwe!App",
            "Win32 App=MSEdge",
            "Exe App=C:\\Apps\\tool.exe",
            "Broken=not an aumid",
            "Missing=",
            "NoBang=ShouldNotCount");
        WithStartMenu(() =>
        {
            var apps = InstalledAppSearch.Discover();
            var names = apps.Select(app => app.Name).ToArray();

            var spotify = apps.Single(app => app.Name == "Spotify");
            Assert.Equal("Store app", spotify.Source);
            Assert.Equal($@"shell:AppsFolder\{SpotifyAumid}", spotify.Target);
            Assert.Null(spotify.ShortcutPath);
            Assert.Empty(spotify.Aliases);

            var calculator = apps.Single(app => app.Name == "Calculator");
            Assert.Equal("Store app", calculator.Source);
            Assert.Equal(@"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", calculator.Target);
            Assert.Null(calculator.ShortcutPath);

            // "Notepad" exists both as a Start Menu shortcut and as a Store app: the shortcut stays the target.
            var notepad = apps.Single(app => app.Name == "Notepad");
            Assert.Equal("Start Menu", notepad.Source);
            Assert.EndsWith("Notepad.lnk", notepad.Target, StringComparison.OrdinalIgnoreCase);
            Assert.NotNull(notepad.ShortcutPath);

            // Non-package AppsFolder entries (Win32 ids, exe paths) and malformed seam entries are ignored.
            Assert.DoesNotContain("Win32 App", names);
            Assert.DoesNotContain("Exe App", names);
            Assert.DoesNotContain("Broken", names);
            Assert.DoesNotContain("Missing", names);
            Assert.DoesNotContain("NoBang", names);

            // 5 Start Menu shortcuts + 2 Store apps (Spotify, Calculator); Notepad is deduplicated.
            Assert.Equal(7, apps.Count);
            Assert.Equal(apps.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Equal(names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase), names);
        }, entries);
    }

    [Fact]
    public void Search_FindsSpotifyStoreAppAndRanksItFirst()
    {
        WithStartMenu(() =>
        {
            var spotify = InstalledAppSearch.Search("spotify");
            Assert.Equal("Spotify", spotify.First().Name);
            Assert.Equal("Store app", spotify.First().Source);
            Assert.Equal($@"shell:AppsFolder\{SpotifyAumid}", spotify.First().Target);
            Assert.Equal("Spotify", InstalledAppSearch.Search("SPOTIFY").First().Name);
            Assert.Equal("Spotify", InstalledAppSearch.Search("spot").First().Name);
            Assert.Empty(InstalledAppSearch.Search("zzz-no-such-app"));
        }, "Spotify=" + SpotifyAumid + ";Microsoft To Do=Microsoft.Todos_8wekyb3d8bbwe!App");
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
            var all = InstalledAppSearch.Discover();
            Assert.Equal(all.Count, InstalledAppSearch.Search("").Count);
            // An empty query shows every app regardless of the search limit; the picker list scrolls.
            Assert.Equal(all.Count, InstalledAppSearch.Search("", 2).Count);
            Assert.Equal(all.Count, InstalledAppSearch.Search("   ").Count);
        });
    }

    [Fact]
    public void Search_EmptyQueryReturnsEveryAppRegardlessOfLimit()
    {
        var cached = Enumerable.Range(1, 75)
            .Select(i => new InstalledAppChoice("Bulk App " + i.ToString("00"), @"C:\Fake\Bulk" + i + ".lnk", "Start Menu", Array.Empty<string>(), @"C:\Fake\Bulk" + i + ".lnk"))
            .ToArray();
        Assert.Equal(75, InstalledAppSearch.Search(cached, "").Count);
        Assert.Equal(75, InstalledAppSearch.Search(cached, "   ", 2).Count);
        // A non-empty query is still ranked and capped by the limit.
        Assert.Equal(60, InstalledAppSearch.Search(cached, "bulk").Count);
        Assert.Single(InstalledAppSearch.Search(cached, "bulk", 1));
    }

    [Fact]
    public void Discover_ReturnsEveryStartMenuAndStoreAppBeyondSixty()
    {
        WithStartMenu(root =>
        {
            for (var i = 1; i <= 70; i++) AddShortcut(root, @"Bulk\Zzz Bulk App " + i.ToString("00") + ".lnk");
            var apps = InstalledAppSearch.Discover();
            Assert.Equal(77, apps.Count); // 5 Start Menu + 70 bulk shortcuts + 2 Store apps
            Assert.Contains(apps, app => app.Name == "Zzz Bulk App 01");
            Assert.Contains(apps, app => app.Name == "Zzz Bulk App 70");
            var emptyQuery = InstalledAppSearch.Search("");
            Assert.Equal(apps.Count, emptyQuery.Count);
            Assert.Contains(emptyQuery, app => app.Name == "Zzz Bulk App 70");
            Assert.Equal(apps.Count, InstalledAppSearch.Search("", 60).Count);
            Assert.Equal("Spotify", InstalledAppSearch.Search("spotify").First().Name);
        }, "Spotify=" + SpotifyAumid + ";Microsoft To Do=Microsoft.Todos_8wekyb3d8bbwe!App");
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

    [Fact]
    public void SuggestProcessName_ForStoreAppLeavesProcessNamesEmptyInsteadOfGuessing()
    {
        var storeTarget = $@"shell:AppsFolder\{SpotifyAumid}";
        Assert.Null(InstalledAppSearch.SuggestProcessNameForTarget(storeTarget));
        var spotify = new InstalledAppChoice("Spotify", storeTarget, "Store app", Array.Empty<string>(), null);
        // There is no shortcut/EXE to inspect for a Store app; never suggest the AUMID or "shell:AppsFolder".
        Assert.Null(InstalledAppSearch.SuggestProcessName(spotify));
    }
}
