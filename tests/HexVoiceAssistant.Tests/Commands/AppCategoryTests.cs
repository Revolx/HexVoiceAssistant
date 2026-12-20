using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class AppCategoryTests
{
    private static InstalledAppChoice App(string name, string? target = null, params string[] aliases) =>
        new(name, target ?? ("C:\\Fake\\" + name + ".lnk"), "Start Menu", aliases, null);

    [Theory]
    [InlineData("Google Chrome", AppCategory.Browsers)]
    [InlineData("Microsoft Edge", AppCategory.Browsers)]
    [InlineData("Brave", AppCategory.Browsers)]
    [InlineData("Mozilla Firefox", AppCategory.Browsers)]
    [InlineData("Fake Brave", AppCategory.Browsers)]
    [InlineData("Discord", AppCategory.Communication)]
    [InlineData("Microsoft Teams", AppCategory.Communication)]
    [InlineData("Zoom Workplace", AppCategory.Communication)]
    [InlineData("Outlook (new)", AppCategory.Communication)]
    [InlineData("Steam", AppCategory.Games)]
    [InlineData("Epic Games Launcher", AppCategory.Games)]
    [InlineData("Xbox", AppCategory.Games)]
    [InlineData("Solitaire & Casual Games", AppCategory.Games)]
    [InlineData("Spotify", AppCategory.Media)]
    [InlineData("Fake Music", AppCategory.Media)]
    [InlineData("VLC media player", AppCategory.Media)]
    [InlineData("Photos", AppCategory.Media)]
    [InlineData("OBS Studio", AppCategory.Media)]
    [InlineData("Visual Studio Code", AppCategory.Productivity)]
    [InlineData("Notepad", AppCategory.Productivity)]
    [InlineData("Fake Notepad", AppCategory.Productivity)]
    [InlineData("Microsoft Word", AppCategory.Productivity)]
    [InlineData("Microsoft 365 (Office)", AppCategory.Productivity)]
    [InlineData("Notion", AppCategory.Productivity)]
    [InlineData("Calculator", AppCategory.Utilities)]
    [InlineData("Settings", AppCategory.Utilities)]
    [InlineData("Task Manager", AppCategory.Utilities)]
    [InlineData("File Explorer", AppCategory.Utilities)]
    [InlineData("7-Zip File Manager", AppCategory.Utilities)]
    [InlineData("OP Auto Clicker", AppCategory.Utilities)]
    [InlineData("NVIDIA Control Panel", AppCategory.Utilities)]
    [InlineData("Windows Security", AppCategory.Utilities)]
    [InlineData("Zzz Fake App 01", AppCategory.Other)]
    [InlineData("About Java", AppCategory.Other)]
    [InlineData("Microsoft Store", AppCategory.Other)]
    [InlineData("Random Widget", AppCategory.Other)]
    public void Classify_MapsCommonAppsToExpectedCategory(string name, AppCategory expected)
    {
        Assert.Equal(expected, AppCategories.Classify(App(name)));
    }

    [Theory]
    [InlineData("Arcane Widget")]
    [InlineData("Search Helper")]
    [InlineData("Wordle")]
    [InlineData("Teambuilder")]
    [InlineData("SignalR Demo")]
    [InlineData("GameOn")]
    public void Classify_DoesNotMatchFragmentsInsideUnrelatedWords(string name)
    {
        Assert.Equal(AppCategory.Other, AppCategories.Classify(App(name)));
    }

    [Fact]
    public void Classify_UsesAliasesAndTheTargetExecutableName()
    {
        var viaAlias = new InstalledAppChoice("Fake Thing", "C:\\Fake\\thing.lnk", "Start Menu", new[] { "spotify" }, null);
        var viaTarget = new InstalledAppChoice("Fake Thing", "C:\\Apps\\chrome.exe", "Start Menu", Array.Empty<string>(), null);
        var viaStoreTarget = new InstalledAppChoice("Fake Player", "shell:AppsFolder\\SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Store app", Array.Empty<string>(), null);

        Assert.Equal(AppCategory.Media, AppCategories.Classify(viaAlias));
        Assert.Equal(AppCategory.Browsers, AppCategories.Classify(viaTarget));
        Assert.Equal(AppCategory.Media, AppCategories.Classify(viaStoreTarget));
    }

    [Fact]
    public void Classify_PrefersSpecificOverLooseWords()
    {
        // "Internet Explorer" is a browser even though it contains "explorer"; "File Explorer" is a utility.
        Assert.Equal(AppCategory.Browsers, AppCategories.Classify(App("Internet Explorer")));
        Assert.Equal(AppCategory.Utilities, AppCategories.Classify(App("File Explorer")));
        // "Steam Support Center" is still a Steam (games) entry, and Xbox Game Bar is a game tool rather than media.
        Assert.Equal(AppCategory.Games, AppCategories.Classify(App("Steam Support Center")));
        Assert.Equal(AppCategory.Games, AppCategories.Classify(App("Xbox Game Bar")));
        // Microsoft Teams is communication, not productivity, even though Microsoft 365 is productivity.
        Assert.Equal(AppCategory.Communication, AppCategories.Classify(App("Microsoft Teams")));
    }

    [Fact]
    public void DisplayOrder_ContainsEveryCategoryOnceWithAllFirstLabel()
    {
        Assert.Equal("All", AppCategories.AllLabel);
        Assert.Equal("All", AppCategories.FilterLabel(null));
        Assert.Equal(Enum.GetValues<AppCategory>().Length, AppCategories.DisplayOrder.Count);
        Assert.Equal(AppCategories.DisplayOrder.Count, AppCategories.DisplayOrder.Distinct().Count());
        Assert.Equal(AppCategory.Other, AppCategories.DisplayOrder[^1]);
        Assert.All(AppCategories.DisplayOrder, category => Assert.False(string.IsNullOrWhiteSpace(AppCategories.Label(category))));
        Assert.Equal("Browsers", AppCategories.FilterLabel(AppCategory.Browsers));
    }

    [Fact]
    public void Filter_AppliesTheCategoryBeforeTheExistingSearchRanking()
    {
        var apps = new[]
        {
            App("Fake Brave"),
            App("Fake Music"),
            App("Fake Notepad"),
            App("Spotify"),
            App("Zzz Fake App 01"),
        };

        Assert.Equal(5, AppCategories.Count(apps, null));
        Assert.Equal(1, AppCategories.Count(apps, AppCategory.Browsers));
        Assert.Equal(2, AppCategories.Count(apps, AppCategory.Media));
        Assert.Equal(0, AppCategories.Count(apps, AppCategory.Communication));

        // All = unchanged search behavior, including the empty-query full list.
        Assert.Equal(new[] { "Fake Brave", "Fake Music", "Fake Notepad", "Spotify", "Zzz Fake App 01" },
            AppCategories.Filter(apps, null, "").Select(app => app.Name));
        Assert.Equal(new[] { "Fake Brave" }, AppCategories.Filter(apps, null, "brave").Select(app => app.Name));

        // A category only searches inside that category.
        Assert.Equal(new[] { "Fake Music", "Spotify" }, AppCategories.Filter(apps, AppCategory.Media, "").Select(app => app.Name));
        Assert.Equal(new[] { "Spotify" }, AppCategories.Filter(apps, AppCategory.Media, "spot").Select(app => app.Name));
        Assert.Empty(AppCategories.Filter(apps, AppCategory.Media, "brave"));
        Assert.Equal(new[] { "Fake Brave" }, AppCategories.Filter(apps, AppCategory.Browsers, "brave").Select(app => app.Name));
        Assert.Equal(new[] { "Zzz Fake App 01" }, AppCategories.Filter(apps, AppCategory.Other, "").Select(app => app.Name));
        Assert.Empty(AppCategories.Filter(apps, AppCategory.Communication, ""));
    }

    [Fact]
    public void EmptyQueryReturnsAllAppsInACategoryAndNonEmptyQueryHonoursTheLimit()
    {
        var apps = Enumerable.Range(1, 65)
            .Select(index => App("Zzz Fake App " + index.ToString("00")))
            .Concat(new[] { App("Fake Brave"), App("Spotify") })
            .ToArray();

        Assert.Equal(65, AppCategories.Filter(apps, AppCategory.Other, "").Count);
        Assert.Equal(67, AppCategories.Filter(apps, null, "").Count);
        Assert.Equal(5, AppCategories.Filter(apps, AppCategory.Other, "zzz", 5).Count);
        Assert.Equal(3, AppCategories.Filter(apps, null, "fake", 3).Count);
    }

    [Fact]
    public void Group_BuildsOrderedSectionsAndOmitsEmptyCategories()
    {
        var apps = new[] { App("Zzz Fake App 01"), App("Fake Music"), App("Fake Brave"), App("Spotify"), App("Fake Notepad") };

        var groups = AppCategories.Group(apps);

        Assert.Equal(new[] { AppCategory.Browsers, AppCategory.Media, AppCategory.Productivity, AppCategory.Other }, groups.Select(group => group.Category));
        Assert.Equal(new[] { "Fake Brave" }, groups[0].Apps.Select(app => app.Name));
        Assert.Equal(new[] { "Fake Music", "Spotify" }, groups[1].Apps.Select(app => app.Name));
        Assert.Equal(new[] { "Fake Notepad" }, groups[2].Apps.Select(app => app.Name));
        Assert.Equal(new[] { "Zzz Fake App 01" }, groups[3].Apps.Select(app => app.Name));
        Assert.Empty(AppCategories.Group(Array.Empty<InstalledAppChoice>()));
        // Section order is fixed; input order inside each section (and the input list itself) is untouched.
        Assert.Equal(new[] { "Zzz Fake App 01", "Fake Music", "Fake Brave", "Spotify", "Fake Notepad" }, apps.Select(app => app.Name));
    }

    [Fact]
    public void Group_OfAFilteredCategoryResultsMatchesTheFilter()
    {
        var apps = new[] { App("Fake Brave"), App("Fake Music"), App("Spotify"), App("Fake Notepad"), App("Zzz Fake App 01") };

        var media = AppCategories.Filter(apps, AppCategory.Media, "");
        var groups = AppCategories.Group(media);

        Assert.Single(groups);
        Assert.Equal(AppCategory.Media, groups[0].Category);
        Assert.Equal(new[] { "Fake Music", "Spotify" }, groups[0].Apps.Select(app => app.Name));
    }

    [Fact]
    public void Filter_DoesNotMutateTheInputList()
    {
        var apps = new[] { App("Fake Brave"), App("Spotify") };
        var snapshot = apps.ToArray();

        _ = AppCategories.Filter(apps, AppCategory.Media, "");

        Assert.Equal(snapshot, apps);
        Assert.Equal(2, apps.Length);
    }
}
