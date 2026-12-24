using System.Globalization;
using System.Text.Json;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests.Pro;

/// <summary>
/// 0.44 runtime enforcement of the free 20-application cap. Editing applications.json to add more than 20 entries
/// must not make them usable or visible on free: the catalog (voice matching) and the Commands list expose only the
/// first 20 configured entries, while the saved file keeps every entry for Pro.
/// </summary>
[Collection(SettingsStoreCollection.Name)]
public class FreeTierEnforcementTests
{
    private static string AppsJson(int count)
    {
        var apps = new Dictionary<string, string>();
        for (var i = 1; i <= count; i++)
            apps["App " + i.ToString("D2", CultureInfo.InvariantCulture)] = @"C:\Windows\notepad.exe";
        return JsonSerializer.Serialize(new
        {
            applications = apps,
            aliases = new Dictionary<string, string[]>(),
            processes = new Dictionary<string, string[]>(),
        });
    }

    [Fact]
    public void LoadCatalog_Free_ExposesOnlyTheFirstTwenty_AndTheTwentyFirstIsNotVoiceMatchable()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", AppsJson(25));
        var before = root.Read("applications.json");

        var free = ConfigStore.LoadCatalog(isPro: false);

        Assert.Equal(20, free.Entries.Count);
        Assert.Equal("App 01", free.Entries[0].Name);
        Assert.Equal("App 20", free.Entries[19].Name);
        Assert.NotNull(free.Resolve("App 20"));
        Assert.Null(free.Resolve("App 21"));
        Assert.Null(free.Resolve("App 25"));
        // Loading never truncates the file: the extra saved entries stay untouched for Pro.
        Assert.Equal(before, root.Read("applications.json"));

        // The voice parser uses that catalog: "open App 21" cannot resolve to the hidden mapping, while the 20th can.
        var freeAction = VoiceCommandParser.Parse("open App 21", free);
        Assert.Equal(VoiceActionKind.Unmatched, freeAction.Kind);
        Assert.Null(freeAction.App);
        var twentieth = VoiceCommandParser.Parse("open App 20", free);
        Assert.Equal(VoiceActionKind.OpenApplication, twentieth.Kind);
        Assert.Equal("App 20", twentieth.App?.Name);

        var pro = ConfigStore.LoadCatalog(isPro: true);
        Assert.Equal(25, pro.Entries.Count);
        Assert.NotNull(pro.Resolve("App 21"));
        Assert.Equal("App 25", pro.Resolve("App 25")?.Name);
        var proAction = VoiceCommandParser.Parse("open App 21", pro);
        Assert.Equal(VoiceActionKind.OpenApplication, proAction.Kind);
        Assert.Equal("App 21", proAction.App?.Name);
    }

    [Fact]
    public void LoadCatalog_Free_AtOrBelowTheCap_KeepsEveryEntry()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", AppsJson(20));
        var free = ConfigStore.LoadCatalog(isPro: false);
        Assert.Equal(20, free.Entries.Count);
        Assert.NotNull(free.Resolve("App 20"));
    }

    [Fact]
    public void CommandMappings_ListForTier_Free_ListsTwenty_ProListsEverySavedEntry()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", AppsJson(25));

        var free = CommandMappings.ListForTier(isPro: false);
        Assert.Equal(20, free.Count);
        Assert.Equal("App 01", free[0].Name);
        Assert.Equal("App 20", free[19].Name);
        Assert.DoesNotContain(free, mapping => mapping.Name == "App 21");

        var pro = CommandMappings.ListForTier(isPro: true);
        Assert.Equal(25, pro.Count);
        Assert.Equal("App 25", pro[24].Name);

        // The full list is still available for backups/profiles, which are Pro features.
        Assert.Equal(25, CommandMappings.List().Count);
    }

    [Fact]
    public void CommandMappings_Add_OnFreeAtTheEffectiveCap_Throws_AndLeavesEverySavedEntryUntouched()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", AppsJson(25));
        var before = root.Read("applications.json");
        ProEntitlement.TestOverride = null;
        ProEntitlement.ResetForTests();
        try
        {
            var ex = Assert.Throws<InvalidDataException>(() =>
                CommandMappings.Add(CommandMappings.CreateDraft("Added App", null, @"C:\Windows\notepad.exe", null)));
            Assert.Contains("up to 20 applications", ex.Message);
            Assert.Contains("5 saved entries are available with Pro", ex.Message);
            Assert.Equal(before, root.Read("applications.json"));
        }
        finally
        {
            ProEntitlement.TestOverride = null;
            ProEntitlement.ResetForTests();
        }
    }

    [Fact]
    public void CommandMappings_Add_OnFreeBelowTheCap_StillWorks()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", AppsJson(19));
        ProEntitlement.TestOverride = null;
        ProEntitlement.ResetForTests();
        try
        {
            CommandMappings.Add(CommandMappings.CreateDraft("Twentieth", null, @"C:\Windows\notepad.exe", null));
            Assert.Equal(20, CommandMappings.List().Count);
            Assert.Equal(20, CommandMappings.ListForTier(isPro: false).Count);
            Assert.Contains(CommandMappings.ListForTier(isPro: false), mapping => mapping.Name == "Twentieth");
        }
        finally
        {
            ProEntitlement.TestOverride = null;
            ProEntitlement.ResetForTests();
        }
    }

    [Fact]
    public void CommandMappings_Update_OnFree_PreservesHiddenSavedEntries()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", AppsJson(25));

        CommandMappings.Update("App 01", CommandMappings.CreateDraft("App One", null, @"C:\Windows\notepad.exe", null));

        var full = CommandMappings.List();
        Assert.Equal(25, full.Count);
        Assert.Equal("App One", full[0].Name);
        Assert.Equal("App 25", full[24].Name);
        var free = CommandMappings.ListForTier(isPro: false);
        Assert.Equal(20, free.Count);
        Assert.Equal("App One", free[0].Name);
        Assert.DoesNotContain(free, mapping => mapping.Name == "App 21");
    }

    [Fact]
    public void CommandMappings_Delete_OnFree_PreservesHiddenSavedEntries_AndMakesTheNextEntryAvailable()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", AppsJson(25));

        CommandMappings.Delete("App 01");

        var full = CommandMappings.List();
        Assert.Equal(24, full.Count);
        Assert.DoesNotContain(full, mapping => mapping.Name == "App 01");
        var free = CommandMappings.ListForTier(isPro: false);
        Assert.Equal(20, free.Count);
        Assert.Equal("App 02", free[0].Name);
        Assert.Equal("App 21", free[19].Name);
        Assert.DoesNotContain(free, mapping => mapping.Name == "App 22");
    }
}
