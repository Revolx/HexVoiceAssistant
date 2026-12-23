using System.Globalization;
using System.Text.Json;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// Command-profile store tests. Every test writes into its own HEXVOICE_DATA_ROOT and runs in the
/// non-parallel SettingsStore collection because the data root override is process-wide.
/// </summary>
[Collection(SettingsStoreCollection.Name)]
public sealed class CommandProfileStoreTests
{
    private const string SampleStoreOneProfile = """
        {"schemaVersion":1,"profiles":[{"name":"Broken","savedAtUtc":"2026-12-20T01:02:03+00:00","applications":{"Bad":"run.ps1"},"aliases":{},"processes":{}}]}
        """;

    // ---- List / missing / corrupt -----------------------------------------------------------------------------

    [Fact]
    public void List_MissingStore_ReturnsEmpty_AndDoesNotCreateTheFile()
    {
        using var root = new TempDataRoot();

        Assert.Empty(CommandProfileStore.List());
        Assert.Null(CommandProfileStore.Find("Work"));
        Assert.Equal(Path.Combine(root.Root, "command-profiles.json"), CommandProfileStore.StorePath);
        Assert.False(File.Exists(CommandProfileStore.StorePath));
    }

    public static IEnumerable<object[]> MalformedStoreDocuments()
    {
        yield return new object[] { "{ not valid json", "Invalid JSON" };
        yield return new object[] { "", "empty" };
        yield return new object[] { "null", "empty" };
        yield return new object[] { "[]", "Invalid JSON" };
        yield return new object[] { "{\"schemaVersion\":2,\"profiles\":[]}", "schema version 2" };
        yield return new object[] { "{\"profiles\":[]}", "schemaVersion" };
        yield return new object[] { "{\"schemaVersion\":1}", "profiles" };
        yield return new object[] { "{\"schemaVersion\":1,\"profiles\":{}}", "Invalid JSON" };
        yield return new object[] { "{\"schemaVersion\":1,\"profiles\":[null]}", "empty" };
    }

    [Theory]
    [MemberData(nameof(MalformedStoreDocuments))]
    public void List_CorruptOrUnsupportedStore_ThrowsFriendlyInvalidDataException_AndCannotBeAppendedTo(string json, string expected)
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        root.Write("command-profiles.json", json);
        var before = root.Read("command-profiles.json");

        var ex = Assert.Throws<InvalidDataException>(() => CommandProfileStore.List());
        Assert.Contains(expected, ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("command profiles", ex.Message, StringComparison.OrdinalIgnoreCase);

        Assert.Throws<InvalidDataException>(() => CommandProfileStore.Find("Work"));
        Assert.Throws<InvalidDataException>(() => CommandProfileStore.SaveCurrentAs("New"));
        Assert.Equal(before, root.Read("command-profiles.json"));
    }

    public static IEnumerable<object[]> BadProfileDocuments()
    {
        yield return new object[]
        {
            """
            {"schemaVersion":1,"profiles":[{"name":"","savedAtUtc":"2026-12-20T01:02:03+00:00","applications":{"Notepad":"notepad"},"aliases":{},"processes":{}}]}
            """,
            "invalid name",
        };
        yield return new object[]
        {
            """
            {"schemaVersion":1,"profiles":[{"name":"   ","savedAtUtc":"2026-12-20T01:02:03+00:00","applications":{"Notepad":"notepad"},"aliases":{},"processes":{}}]}
            """,
            "invalid name",
        };
        yield return new object[]
        {
            ProTestData.ProfilesJsonWithOneProfile(new string('x', 41), "{\"Notepad\":\"notepad\"}"),
            "40",
        };
        yield return new object[]
        {
            """
            {"schemaVersion":1,"profiles":[{"name":"Work","savedAtUtc":"2026-12-20T01:02:03+00:00","applications":{"Notepad":"notepad"}},{"name":"work","savedAtUtc":"2026-12-20T01:02:03+00:00","applications":{"Notepad":"notepad"}}]}
            """,
            "more than one profile",
        };
        yield return new object[]
        {
            """
            {"schemaVersion":1,"profiles":[{"name":"Broken","savedAtUtc":"2026-12-20T01:02:03+00:00","applications":{"Notepad":"notepad"},"aliases":{},"processes":{}},{"name":"NoTime","applications":{"Notepad":"notepad"},"aliases":{},"processes":{}}]}
            """,
            "savedAtUtc",
        };
        yield return new object[]
        {
            """
            {"schemaVersion":1,"profiles":[{"name":"NoApps","savedAtUtc":"2026-12-20T01:02:03+00:00","aliases":{},"processes":{}}]}
            """,
            "applications",
        };
        yield return new object[]
        {
            """
            {"schemaVersion":1,"profiles":[{"name":"BadLists","savedAtUtc":"2026-12-20T01:02:03+00:00","applications":{"Notepad":"notepad"},"aliases":{"Notepad":null},"processes":{}}]}
            """,
            "'aliases' list",
        };
        yield return new object[] { ProTestData.ProfilesJsonWithCount(21), "at most 20" };
    }

    [Theory]
    [MemberData(nameof(BadProfileDocuments))]
    public void List_InvalidProfileEntries_AreRejectedWithAClearError(string json, string expected)
    {
        using var root = new TempDataRoot();
        root.Write("command-profiles.json", json);

        var ex = Assert.Throws<InvalidDataException>(() => CommandProfileStore.List());
        Assert.Contains(expected, ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    // ---- SaveCurrentAs -------------------------------------------------------------------------------------

    [Fact]
    public void SaveCurrentAs_WritesSchemaV1SnapshotWithTheExpectedShapeAndCounts()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        var before = DateTimeOffset.UtcNow.AddSeconds(-3);

        var saved = CommandProfileStore.SaveCurrentAs("Work");

        var after = DateTimeOffset.UtcNow.AddSeconds(3);
        Assert.Equal("Work", saved.Name);
        Assert.Equal(3, saved.CommandCount);
        Assert.Equal(3, saved.ApplicationCount);
        Assert.Equal(3, saved.AliasCount);
        Assert.Equal(2, saved.ProcessCount);
        Assert.InRange(saved.SavedAtUtc, before, after);
        Assert.Equal(TimeSpan.Zero, saved.SavedAtUtc.Offset);
        Assert.Equal("chrome", saved.Applications["Chrome"]);
        Assert.Equal(new[] { "google chrome", "browser" }, saved.Aliases["Chrome"]);
        Assert.Equal(new[] { "discord" }, saved.Processes["Discord"]);
        Assert.Equal("Work", Assert.Single(CommandProfileStore.List()).Name);

        var text = root.Read("command-profiles.json");
        using var document = JsonDocument.Parse(text);
        var top = document.RootElement;
        Assert.Equal(new[] { "schemaVersion", "profiles" }, top.EnumerateObject().Select(property => property.Name).ToArray());
        Assert.Equal(1, top.GetProperty("schemaVersion").GetInt32());
        var profile = Assert.Single(top.GetProperty("profiles").EnumerateArray());
        Assert.Equal(
            new[] { "name", "savedAtUtc", "applications", "aliases", "processes" },
            profile.EnumerateObject().Select(property => property.Name).ToArray());
        Assert.Equal("Work", profile.GetProperty("name").GetString());
        Assert.Equal(3, profile.GetProperty("applications").EnumerateObject().Count());
        var parsedSavedAt = DateTimeOffset.Parse(profile.GetProperty("savedAtUtc").GetString()!, CultureInfo.InvariantCulture);
        Assert.Equal(saved.SavedAtUtc, parsedSavedAt);
        Assert.EndsWith(Environment.NewLine, text);
        Assert.Empty(Directory.GetFiles(root.Root, "*.tmp-*"));
    }

    [Fact]
    public void SaveCurrentAs_MissingApplicationsFile_UsesTheDefaultConfig()
    {
        using var root = new TempDataRoot();

        var saved = CommandProfileStore.SaveCurrentAs("Default");

        Assert.Equal(ConfigStore.LoadEmbeddedCatalog().Entries.Count, saved.CommandCount);
        Assert.True(File.Exists(root.PathFor("applications.json")));
        Assert.Equal(ConfigStore.LoadEmbeddedCatalog().Entries.Count, ConfigStore.LoadCatalog().Entries.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n")]
    public void SaveCurrentAs_EmptyOrWhitespaceName_IsRejected(string name)
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);

        var ex = Assert.Throws<ArgumentException>(() => CommandProfileStore.SaveCurrentAs(name));
        Assert.Equal("name", ex.ParamName);
        Assert.Contains("profile name", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(CommandProfileStore.StorePath));
    }

    [Fact]
    public void SaveCurrentAs_NameAt40Characters_IsAccepted_And41Characters_IsRejected()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        var name40 = new string('a', 40);

        Assert.Equal(name40, CommandProfileStore.SaveCurrentAs(name40).Name);

        var ex = Assert.Throws<ArgumentException>(() => CommandProfileStore.SaveCurrentAs(new string('b', 41)));
        Assert.Equal("name", ex.ParamName);
        Assert.Contains("40", ex.Message);
        Assert.Equal(new[] { name40 }, CommandProfileStore.List().Select(profile => profile.Name));
    }

    [Fact]
    public void SaveCurrentAs_TrimsName_AndLookupIsCaseInsensitive()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);

        var saved = CommandProfileStore.SaveCurrentAs("  Work  ");

        Assert.Equal("Work", saved.Name);
        Assert.NotNull(CommandProfileStore.Find("work"));
        Assert.NotNull(CommandProfileStore.Find("WORK"));
        Assert.Null(CommandProfileStore.Find("Other"));
        Assert.Null(CommandProfileStore.Find("   "));
    }

    [Fact]
    public void SaveCurrentAs_DuplicateName_CaseInsensitive_Throws_AndDoesNotChangeTheStore()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        CommandProfileStore.SaveCurrentAs("Work");
        var before = root.Read("command-profiles.json");
        root.Write("applications.json", ProTestData.OtherApplicationsJson);

        var ex = Assert.Throws<InvalidOperationException>(() => CommandProfileStore.SaveCurrentAs("work"));

        Assert.Contains("already exists", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(before, root.Read("command-profiles.json"));
        Assert.Single(CommandProfileStore.List());
        Assert.Equal(3, CommandProfileStore.Find("Work")!.CommandCount);
    }

    [Fact]
    public void SaveCurrentAs_Overwrite_ReplacesTheSnapshotInPlace()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        CommandProfileStore.SaveCurrentAs("First");
        CommandProfileStore.SaveCurrentAs("Work");
        root.Write("applications.json", ProTestData.OtherApplicationsJson);

        var replaced = CommandProfileStore.SaveCurrentAs("work", overwrite: true);

        // Replacing keeps the existing profile's spelling, so a stray lowercase name does not rename it.
        Assert.Equal("Work", replaced.Name);
        var profiles = CommandProfileStore.List();
        Assert.Equal(new[] { "First", "Work" }, profiles.Select(profile => profile.Name).ToArray());
        Assert.Equal(3, profiles[0].CommandCount);
        Assert.Equal(2, profiles[1].CommandCount);
        Assert.Contains("Steam", profiles[1].Applications.Keys);
        Assert.DoesNotContain("Chrome", profiles[1].Applications.Keys);
    }

    [Fact]
    public void SaveCurrentAs_Allows20Profiles_RejectsThe21st_ButStillAllowsOverwriteAtTheLimit()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        for (var i = 1; i <= 20; i++) CommandProfileStore.SaveCurrentAs($"Profile {i:00}");
        Assert.Equal(20, CommandProfileStore.List().Count);

        var ex = Assert.Throws<InvalidOperationException>(() => CommandProfileStore.SaveCurrentAs("Profile 21"));

        Assert.Contains("20", ex.Message);
        Assert.Equal(20, CommandProfileStore.List().Count);
        Assert.Null(CommandProfileStore.Find("Profile 21"));
        Assert.Equal("Profile 01", CommandProfileStore.SaveCurrentAs("profile 01", overwrite: true).Name);
        Assert.Equal(20, CommandProfileStore.List().Count);
    }

    [Fact]
    public void SaveCurrentAs_MalformedCurrentConfig_ThrowsFriendly_AndLeavesTheStoreUntouched()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        CommandProfileStore.SaveCurrentAs("Work");
        var before = root.Read("command-profiles.json");
        root.Write("applications.json", "{ not valid json");

        var ex = Assert.Throws<InvalidDataException>(() => CommandProfileStore.SaveCurrentAs("Broken"));

        Assert.Contains("current commands", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(before, root.Read("command-profiles.json"));
        Assert.Equal(new[] { "Work" }, CommandProfileStore.List().Select(profile => profile.Name));
    }

    [Theory]
    [InlineData("{\"applications\": {}}")]
    [InlineData("{\"applications\": {\"Bad\": \"run.ps1\"}}")]
    [InlineData("{\"applications\": {\"Bad\": \"\"}}")]
    [InlineData("{\"applications\": null}")]
    public void SaveCurrentAs_SemanticallyInvalidCurrentConfig_FailsCleanly_AndWritesNothing(string invalidJson)
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", invalidJson);

        var ex = Assert.Throws<InvalidDataException>(() => CommandProfileStore.SaveCurrentAs("Broken"));

        Assert.Contains("current commands", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(CommandProfileStore.StorePath));
    }

    // ---- Apply ---------------------------------------------------------------------------------------------

    [Fact]
    public void Apply_ReplacesApplicationsJson_AndReturnsTheProfileSummary()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        var saved = CommandProfileStore.SaveCurrentAs("Work");
        root.Write("applications.json", ProTestData.OtherApplicationsJson);

        var result = CommandProfileStore.Apply("work");

        Assert.Equal(saved.Name, result.Name);
        Assert.Equal(saved.SavedAtUtc, result.SavedAtUtc);
        Assert.Equal(3, result.ApplicationCount);
        Assert.Equal(3, result.CommandCount);
        Assert.Equal(3, result.AliasCount);
        Assert.Equal(2, result.ProcessCount);
        var config = ConfigStore.LoadConfig();
        Assert.Equal(new[] { "Chrome", "Discord", "Notepad" }, config.Applications.Keys.OrderBy(key => key, StringComparer.Ordinal).ToArray());
        Assert.Equal("chrome", config.Applications["Chrome"]);
        Assert.Equal(new[] { "google chrome", "browser" }, config.Aliases["Chrome"]);
        Assert.Equal(new[] { "discord" }, config.Processes["Discord"]);
        Assert.DoesNotContain("Steam", config.Applications.Keys);
        Assert.Equal(3, ConfigStore.LoadCatalog().Entries.Count);
        Assert.Equal(saved.SavedAtUtc, CommandProfileStore.Find("Work")!.SavedAtUtc);
        Assert.Empty(Directory.GetFiles(root.Root, "*.tmp-*"));
    }

    [Fact]
    public void Apply_TrimsAndIgnoresCaseOfTheProfileName()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        CommandProfileStore.SaveCurrentAs("Work");
        root.Write("applications.json", ProTestData.OtherApplicationsJson);

        var result = CommandProfileStore.Apply("  wOrK ");

        Assert.Equal("Work", result.Name);
        Assert.Equal(3, ConfigStore.LoadConfig().Applications.Count);
    }

    [Fact]
    public void Apply_MissingProfile_ThrowsKeyNotFoundException_AndLeavesApplicationsUntouched()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        var before = root.Read("applications.json");

        var ex = Assert.Throws<KeyNotFoundException>(() => CommandProfileStore.Apply("Nope"));

        Assert.Contains("Nope", ex.Message);
        Assert.Equal(before, root.Read("applications.json"));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"Bad\": \"\"}")]
    [InlineData("{\"Bad\": \"run.ps1\"}")]
    public void Apply_InvalidSavedSnapshot_Throws_AndLeavesCurrentCommandsUntouched(string applicationsJson)
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        var before = root.Read("applications.json");
        root.Write("command-profiles.json", ProTestData.ProfilesJsonWithOneProfile("Broken", applicationsJson));

        // The profile is structurally valid, so it can still be listed and deleted...
        Assert.Single(CommandProfileStore.List());
        // ...but applying it validates the snapshot before SaveConfig is ever called.
        var ex = Assert.Throws<InvalidDataException>(() => CommandProfileStore.Apply("Broken"));

        Assert.Contains("Broken", ex.Message);
        Assert.Equal(before, root.Read("applications.json"));
        Assert.Empty(Directory.GetFiles(root.Root, "*.tmp-*"));
    }

    [Fact]
    public void List_ReturnsAProfileWithAnInvalidSnapshot_SoItCanStillBeDeleted()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        var before = root.Read("applications.json");
        root.Write("command-profiles.json", SampleStoreOneProfile);

        var listed = Assert.Single(CommandProfileStore.List());
        Assert.Equal("Broken", listed.Name);
        Assert.Throws<InvalidDataException>(() => CommandProfileStore.Apply("broken"));
        Assert.True(CommandProfileStore.Delete("broken"));
        Assert.Empty(CommandProfileStore.List());
        Assert.Equal(before, root.Read("applications.json"));
    }

    // ---- Delete / Rename -----------------------------------------------------------------------------------

    [Fact]
    public void Delete_RemovesTheMatchingProfileCaseInsensitively_AndLeavesOthersAndCurrentCommandsUntouched()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        CommandProfileStore.SaveCurrentAs("Work");
        CommandProfileStore.SaveCurrentAs("Gaming");
        var configBefore = root.Read("applications.json");

        Assert.True(CommandProfileStore.Delete("work"));
        Assert.Equal(new[] { "Gaming" }, CommandProfileStore.List().Select(profile => profile.Name).ToArray());
        Assert.Null(CommandProfileStore.Find("Work"));
        Assert.NotNull(CommandProfileStore.Find("Gaming"));
        Assert.False(CommandProfileStore.Delete("work"));
        Assert.Equal(configBefore, root.Read("applications.json"));
    }

    [Fact]
    public void Delete_LastProfile_WritesAnEmptyList_AndMissingStoreOrNameReturnsFalse()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);

        Assert.False(CommandProfileStore.Delete("Nope"));
        Assert.False(File.Exists(CommandProfileStore.StorePath));
        CommandProfileStore.SaveCurrentAs("Only");
        Assert.True(CommandProfileStore.Delete("only"));
        Assert.Empty(CommandProfileStore.List());
        Assert.False(CommandProfileStore.Delete(""));

        using var document = JsonDocument.Parse(root.Read("command-profiles.json"));
        Assert.Equal(1, document.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(0, document.RootElement.GetProperty("profiles").GetArrayLength());
    }

    [Fact]
    public void Rename_KeepsTheSnapshotAndSavedTime_AndUpdatesTheLookup()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        var saved = CommandProfileStore.SaveCurrentAs("Work");
        root.Write("applications.json", ProTestData.OtherApplicationsJson);

        Assert.True(CommandProfileStore.Rename("work", "Office"));

        var renamed = Assert.Single(CommandProfileStore.List());
        Assert.Equal("Office", renamed.Name);
        Assert.Equal(saved.SavedAtUtc, renamed.SavedAtUtc);
        Assert.Equal(3, renamed.CommandCount);
        Assert.Equal(saved.Applications["Chrome"], renamed.Applications["Chrome"]);
        Assert.Equal(saved.Aliases["Chrome"], renamed.Aliases["Chrome"]);
        Assert.Null(CommandProfileStore.Find("Work"));
        Assert.NotNull(CommandProfileStore.Find("OFFICE"));
        Assert.Contains("Steam", ConfigStore.LoadConfig().Applications.Keys);
    }

    [Fact]
    public void Rename_CaseOnlyChange_IsAllowed_AndConflictsOrBadInputsAreRejected()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        CommandProfileStore.SaveCurrentAs("Work");
        CommandProfileStore.SaveCurrentAs("Gaming");

        Assert.True(CommandProfileStore.Rename("work", "WORK"));
        Assert.Equal(new[] { "WORK", "Gaming" }, CommandProfileStore.List().Select(profile => profile.Name).ToArray());

        var duplicate = Assert.Throws<InvalidOperationException>(() => CommandProfileStore.Rename("WORK", "gaming"));
        Assert.Contains("already exists", duplicate.Message, StringComparison.OrdinalIgnoreCase);
        var missing = Assert.Throws<KeyNotFoundException>(() => CommandProfileStore.Rename("Nope", "Other"));
        Assert.Contains("Nope", missing.Message);
        var tooLong = Assert.Throws<ArgumentException>(() => CommandProfileStore.Rename("WORK", new string('z', 41)));
        Assert.Equal("newName", tooLong.ParamName);
        var blank = Assert.Throws<ArgumentException>(() => CommandProfileStore.Rename("WORK", "  "));
        Assert.Equal("newName", blank.ParamName);
        Assert.Equal(new[] { "WORK", "Gaming" }, CommandProfileStore.List().Select(profile => profile.Name).ToArray());
    }

    // ---- Atomicity / validation helper ---------------------------------------------------------------------

    [Fact]
    public void SaveCurrentAs_WhenTheStoreFileIsLocked_ThrowsFriendly_LeavesTheOriginalAndNoTempFile()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        CommandProfileStore.SaveCurrentAs("Original");
        var storePath = CommandProfileStore.StorePath;
        var original = File.ReadAllBytes(storePath);
        root.Write("applications.json", ProTestData.OtherApplicationsJson);

        using (var hold = new FileStream(storePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var ex = Assert.Throws<InvalidDataException>(() => CommandProfileStore.SaveCurrentAs("Second"));

            Assert.Contains("Could not save command profiles", ex.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(original, File.ReadAllBytes(storePath));
            Assert.Empty(Directory.GetFiles(root.Root, "*.tmp-*"));
        }

        Assert.Equal(new[] { "Original" }, CommandProfileStore.List().Select(profile => profile.Name).ToArray());
    }

    [Fact]
    public void ParseProfilesJson_ValidatesSnapshotsOnlyWhenRequested()
    {
        var json = ProTestData.ProfilesJsonWithOneProfile("Broken", "{\"Bad\": \"run.ps1\"}");

        var structurallyValid = CommandProfileStore.ParseProfilesJson(json, validateSnapshots: false);
        Assert.Equal("Broken", Assert.Single(structurallyValid).Name);
        var ex = Assert.Throws<InvalidDataException>(() => CommandProfileStore.ParseProfilesJson(json));
        Assert.Contains("Broken", ex.Message);
        Assert.DoesNotContain("command-profiles.json", ex.Message, StringComparison.OrdinalIgnoreCase);
    }
}
