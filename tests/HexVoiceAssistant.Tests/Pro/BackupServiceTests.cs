using System.Globalization;
using System.Text;
using System.Text.Json;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// BackupService export/import tests. Every test owns a temporary HEXVOICE_DATA_ROOT and runs in the
/// non-parallel SettingsStore collection. No UI or file dialogs are involved.
/// </summary>
[Collection(SettingsStoreCollection.Name)]
public sealed class BackupServiceTests
{
    private const string LocalProfilesJson = """
        {"schemaVersion":1,"profiles":[{"name":"Local","savedAtUtc":"2026-12-20T01:02:03+00:00","applications":{"Steam":"steam"},"aliases":{},"processes":{}}]}
        """;

    private const string RoutinesJson = """
        {"schemaVersion":1,"routines":[{"name":"Morning","phrases":["good morning"]}]}
        """;

    private const string AlertsJson = """
        {"schemaVersion":1,"enabled":true,"thresholds":{"cpu":90}}
        """;

    // ---- Export -----------------------------------------------------------------------------------------------

    [Fact]
    public void ExportToFile_WritesTheEnvelopeWithEveryCurrentFile_AndReturnsTheSummary()
    {
        using var root = NewRootWithAllFiles();
        var target = Path.Combine(root.Root, "exports", "backup.json");
        var before = DateTimeOffset.UtcNow.AddSeconds(-3);

        var summary = BackupService.ExportToFile(target);

        var after = DateTimeOffset.UtcNow.AddSeconds(3);
        Assert.True(File.Exists(target));
        Assert.Equal(Path.GetFullPath(target), summary.Path);
        Assert.InRange(summary.ExportedAtUtc, before, after);
        Assert.Equal(TimeSpan.Zero, summary.ExportedAtUtc.Offset);
        Assert.Equal(AppInfo.VersionText, summary.AppVersion);
        Assert.Equal(3, summary.ApplicationCount);
        Assert.Equal(3, summary.CommandCount);
        Assert.Equal(1, summary.ProfileCount);
        Assert.True(summary.IncludesProfiles);
        Assert.True(summary.IncludesRoutines);
        Assert.True(summary.IncludesAlerts);
        Assert.Equal(new[] { "applications", "profiles", "routines", "alerts" }, summary.IncludedFiles.ToArray());
        Assert.Equal("applications,profiles,routines,alerts", summary.FilesSummary);
        Assert.Equal(new FileInfo(target).Length, summary.BytesWritten);

        using var document = JsonDocument.Parse(File.ReadAllText(target));
        var top = document.RootElement;
        Assert.Equal(new[] { "format", "version", "exportedAtUtc", "appVersion", "files" }, top.EnumerateObject().Select(property => property.Name).ToArray());
        Assert.Equal("hexvoice-backup", top.GetProperty("format").GetString());
        Assert.Equal(1, top.GetProperty("version").GetInt32());
        Assert.Equal(summary.ExportedAtUtc, DateTimeOffset.Parse(top.GetProperty("exportedAtUtc").GetString()!, CultureInfo.InvariantCulture));
        Assert.Equal(AppInfo.VersionText, top.GetProperty("appVersion").GetString());
        var files = top.GetProperty("files");
        Assert.Equal(new[] { "applications", "profiles", "routines", "alerts" }, files.EnumerateObject().Select(property => property.Name).ToArray());
        Assert.Equal(3, files.GetProperty("applications").GetProperty("applications").EnumerateObject().Count());
        Assert.Equal("Work", files.GetProperty("profiles").GetProperty("profiles")[0].GetProperty("name").GetString());
        Assert.Equal(1, files.GetProperty("routines").GetProperty("schemaVersion").GetInt32());
        Assert.True(files.GetProperty("alerts").GetProperty("enabled").GetBoolean());
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(target)!, "*.tmp-*"));
    }

    [Fact]
    public void Export_MissingOptionalFiles_MarksThemAbsent_AndStillRoundTrips()
    {
        using var source = new TempDataRoot();
        source.Write("applications.json", ProTestData.SampleApplicationsJson);
        var backupPath = source.PathFor("backup.json");

        var summary = BackupService.ExportToFile(backupPath);
        var backupJson = File.ReadAllText(backupPath);

        Assert.False(summary.IncludesProfiles);
        Assert.False(summary.IncludesRoutines);
        Assert.False(summary.IncludesAlerts);
        Assert.Equal(0, summary.ProfileCount);
        Assert.Equal(new[] { "applications" }, summary.IncludedFiles.ToArray());
        using (var document = JsonDocument.Parse(backupJson))
        {
            var files = document.RootElement.GetProperty("files");
            Assert.Equal(JsonValueKind.Null, files.GetProperty("profiles").ValueKind);
            Assert.Equal(JsonValueKind.Null, files.GetProperty("routines").ValueKind);
            Assert.Equal(JsonValueKind.Null, files.GetProperty("alerts").ValueKind);
        }

        using var target = new TempDataRoot();
        File.WriteAllText(target.PathFor("backup.json"), backupJson);
        var result = BackupService.ImportFromFile(target.PathFor("backup.json"));

        Assert.Equal(3, result.ApplicationCount);
        Assert.False(result.ProfilesImported);
        Assert.False(result.RoutinesImported);
        Assert.False(result.AlertsImported);
        Assert.Equal(new[] { "applications" }, result.ImportedFiles.ToArray());
        Assert.Null(result.SafetyCopyDirectory);
        Assert.Equal(3, ConfigStore.LoadConfig().Applications.Count);
        Assert.False(File.Exists(target.PathFor("command-profiles.json")));
        Assert.False(File.Exists(target.PathFor("routines.json")));
        Assert.False(File.Exists(target.PathFor("alerts.json")));
        Assert.False(Directory.Exists(BackupService.BackupsDirectory));
    }

    [Fact]
    public void Export_MissingApplicationsFile_UsesAndCreatesTheDefaultConfig()
    {
        using var root = new TempDataRoot();

        var summary = BackupService.ExportToFile(root.PathFor("backup.json"));

        var expected = ConfigStore.LoadEmbeddedCatalog().Entries.Count;
        Assert.Equal(expected, summary.ApplicationCount);
        Assert.True(File.Exists(root.PathFor("applications.json")));
        using var document = JsonDocument.Parse(root.Read("backup.json"));
        Assert.Equal(expected, document.RootElement.GetProperty("files").GetProperty("applications").GetProperty("applications").EnumerateObject().Count());
    }

    [Fact]
    public void Export_NeverIncludesAppSettingsLogsHistoryBinariesOrSecrets()
    {
        using var root = NewRootWithAllFiles();
        const string secret = "TOP-SECRET-LICENSE-TOKEN-93F19";
        root.Write("app-settings.json", "{\"Theme\":\"Dark\",\"AcceptedLicenseFingerprint\":\"" + secret + "\"}");
        Directory.CreateDirectory(Path.Combine(root.Root, "logs"));
        root.Write("logs\\activity.log", "log " + secret);
        root.Write("history.json", "{\"history\":[\"" + secret + "\"]}");
        root.Write("extraction-cache.json", secret);
        root.Write("random.bin", secret);
        root.Write("notes.txt", secret);
        Directory.CreateDirectory(Path.Combine(root.Root, "nested"));
        root.Write("nested\\secret.json", "{\"secret\":\"" + secret + "\"}");
        var target = root.PathFor("backup.json");

        BackupService.ExportToFile(target);

        var text = File.ReadAllText(target);
        Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(text);
        Assert.Equal(new[] { "format", "version", "exportedAtUtc", "appVersion", "files" }, document.RootElement.EnumerateObject().Select(property => property.Name).ToArray());
        Assert.Equal(new[] { "applications", "profiles", "routines", "alerts" }, document.RootElement.GetProperty("files").EnumerateObject().Select(property => property.Name).ToArray());
        Assert.Contains(secret, root.Read("app-settings.json"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("{\"applications\": {}}")]
    [InlineData("{\"applications\": {\"Bad\": \"run.ps1\"}}")]
    public void Export_InvalidApplications_ThrowsInvalidDataException_AndDoesNotCreateTheTarget(string applicationsJson)
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", applicationsJson);
        var target = root.PathFor("backup.json");

        var ex = Assert.Throws<InvalidDataException>(() => BackupService.ExportToFile(target));

        Assert.Contains("your saved commands", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("applications.json", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(target));
        Assert.Empty(Directory.GetFiles(root.Root, "*.tmp-*"));
    }

    public static IEnumerable<object[]> InvalidExportProfilesStores()
    {
        yield return new object[] { "{ broken", "saved profiles" };
        yield return new object[] { ProTestData.ProfilesJsonWithOneProfile("Broken", "{\"Bad\": \"run.ps1\"}"), "Broken" };
    }

    [Theory]
    [MemberData(nameof(InvalidExportProfilesStores))]
    public void Export_InvalidProfilesStore_Throws_AndDoesNotCreateTheTarget(string storeJson, string expected)
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        root.Write("command-profiles.json", storeJson);
        var target = root.PathFor("backup.json");

        var ex = Assert.Throws<InvalidDataException>(() => BackupService.ExportToFile(target));

        Assert.Contains(expected, ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(target));
    }

    [Theory]
    [InlineData("routines.json", "saved routines")]
    [InlineData("alerts.json", "alert settings")]
    public void Export_InvalidOpaqueJsonFile_Throws_AndDoesNotCreateTheTarget(string fileName, string expectedLabel)
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        root.Write(fileName, "{ not valid json");
        var target = root.PathFor("backup.json");

        var ex = Assert.Throws<InvalidDataException>(() => BackupService.ExportToFile(target));

        Assert.Contains(expectedLabel, ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(fileName, ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(target));
    }

    [Fact]
    public void Export_RefusesToOverwriteAnyCustomisationFile()
    {
        using var root = NewRootWithAllFiles();
        var paths = new[] { AppPaths.ConfigPath, CommandProfileStore.StorePath, BackupService.RoutinesPath, BackupService.AlertsPath };
        foreach (var path in paths)
        {
            var before = File.ReadAllBytes(path);
            var ex = Assert.Throws<InvalidDataException>(() => BackupService.ExportToFile(path));
            Assert.Contains("different file name", ex.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(before, File.ReadAllBytes(path));
        }
    }

    [Fact]
    public void Export_CreatesParentFolders_AndAtomicallyReplacesAnExistingTarget()
    {
        using var root = NewRootWithAllFiles();
        var target = Path.Combine(root.Root, "deep", "nested", "backup.json");

        var first = BackupService.ExportToFile(target);
        Assert.True(File.Exists(target));
        Assert.Equal(first.BytesWritten, new FileInfo(target).Length);

        File.WriteAllText(target, "old contents");
        var second = BackupService.ExportToFile(target);
        Assert.Equal("hexvoice-backup", JsonDocument.Parse(File.ReadAllText(target)).RootElement.GetProperty("format").GetString());
        Assert.Equal(second.BytesWritten, new FileInfo(target).Length);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(target)!, "*.tmp-*"));
    }

    // ---- Import ---------------------------------------------------------------------------------------------

    [Fact]
    public void ImportFromFile_RoundTripsAllFiles_AndMakesATimestampedSafetyCopy()
    {
        string backupJson;
        DateTimeOffset exportedAt;
        string exportAppVersion;
        using (var source = NewRootWithAllFiles())
        {
            var exportPath = source.PathFor("backup.json");
            var summary = BackupService.ExportToFile(exportPath);
            backupJson = File.ReadAllText(exportPath);
            exportedAt = summary.ExportedAtUtc;
            exportAppVersion = summary.AppVersion;
        }

        using var target = new TempDataRoot();
        target.Write("applications.json", ProTestData.OtherApplicationsJson);
        target.Write("command-profiles.json", LocalProfilesJson);
        target.Write("routines.json", "{\"schemaVersion\":1,\"routines\":[{\"name\":\"Local routine\"}]}");
        target.Write("alerts.json", "{\"schemaVersion\":1,\"enabled\":false}");
        target.Write("app-settings.json", "{\"Theme\":\"Dark\",\"KeepMe\":true}");
        var oldApps = target.Read("applications.json");
        var oldProfiles = target.Read("command-profiles.json");
        var oldRoutines = target.Read("routines.json");
        var oldAlerts = target.Read("alerts.json");
        File.WriteAllText(target.PathFor("in.json"), backupJson);

        var result = BackupService.ImportFromFile(target.PathFor("in.json"));

        Assert.Equal(exportAppVersion, result.AppVersion);
        Assert.Equal(exportedAt, result.ExportedAtUtc);
        Assert.Equal(3, result.ApplicationCount);
        Assert.Equal(1, result.ProfileCount);
        Assert.True(result.ProfilesImported);
        Assert.True(result.RoutinesImported);
        Assert.True(result.AlertsImported);
        Assert.Equal(new[] { "applications", "profiles", "routines", "alerts" }, result.ImportedFiles.ToArray());

        var config = ConfigStore.LoadConfig();
        Assert.Equal(3, config.Applications.Count);
        Assert.Equal("chrome", config.Applications["Chrome"]);
        Assert.Equal(new[] { "google chrome", "browser" }, config.Aliases["Chrome"]);
        Assert.Equal(new[] { "discord" }, config.Processes["Discord"]);
        Assert.DoesNotContain("Steam", config.Applications.Keys);
        Assert.Equal("Work", Assert.Single(CommandProfileStore.List()).Name);
        Assert.Contains("Morning", target.Read("routines.json"));
        Assert.True(JsonDocument.Parse(target.Read("alerts.json")).RootElement.GetProperty("enabled").GetBoolean());
        Assert.Equal("{\"Theme\":\"Dark\",\"KeepMe\":true}", target.Read("app-settings.json"));

        Assert.NotNull(result.SafetyCopyDirectory);
        Assert.StartsWith(BackupService.BackupsDirectory, result.SafetyCopyDirectory);
        Assert.StartsWith("pre-import-", Path.GetFileName(result.SafetyCopyDirectory));
        Assert.True(Directory.Exists(result.SafetyCopyDirectory));
        Assert.Equal(oldApps, File.ReadAllText(Path.Combine(result.SafetyCopyDirectory, "applications.json")));
        Assert.Equal(oldProfiles, File.ReadAllText(Path.Combine(result.SafetyCopyDirectory, "command-profiles.json")));
        Assert.Equal(oldRoutines, File.ReadAllText(Path.Combine(result.SafetyCopyDirectory, "routines.json")));
        Assert.Equal(oldAlerts, File.ReadAllText(Path.Combine(result.SafetyCopyDirectory, "alerts.json")));
        Assert.False(File.Exists(Path.Combine(result.SafetyCopyDirectory, "app-settings.json")));
        Assert.Equal(new[] { "alerts.json", "applications.json", "command-profiles.json", "routines.json" },
            Directory.GetFiles(result.SafetyCopyDirectory).Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal).ToArray());
        Assert.Empty(Directory.GetFiles(target.Root, "*.tmp-*", SearchOption.AllDirectories));
    }

    [Fact]
    public void Import_AbsentOptionalFiles_LeaveExistingLocalFilesUntouched_ButAreStillSafetyCopied()
    {
        string backupJson;
        using (var source = new TempDataRoot())
        {
            source.Write("applications.json", ProTestData.SampleApplicationsJson);
            var exportPath = source.PathFor("backup.json");
            BackupService.ExportToFile(exportPath);
            backupJson = File.ReadAllText(exportPath);
        }

        using var target = new TempDataRoot();
        target.Write("applications.json", ProTestData.OtherApplicationsJson);
        target.Write("command-profiles.json", LocalProfilesJson);
        target.Write("routines.json", RoutinesJson);
        target.Write("alerts.json", AlertsJson);
        var oldApps = target.Read("applications.json");
        File.WriteAllText(target.PathFor("in.json"), backupJson);

        var result = BackupService.ImportFromFile(target.PathFor("in.json"));

        Assert.Equal(new[] { "applications" }, result.ImportedFiles.ToArray());
        Assert.False(result.ProfilesImported);
        Assert.False(result.RoutinesImported);
        Assert.False(result.AlertsImported);
        Assert.Contains("Chrome", ConfigStore.LoadConfig().Applications.Keys);
        Assert.Equal(LocalProfilesJson, target.Read("command-profiles.json"));
        Assert.Equal(RoutinesJson, target.Read("routines.json"));
        Assert.Equal(AlertsJson, target.Read("alerts.json"));
        Assert.NotNull(result.SafetyCopyDirectory);
        Assert.Equal(oldApps, File.ReadAllText(Path.Combine(result.SafetyCopyDirectory, "applications.json")));
        Assert.Equal(LocalProfilesJson, File.ReadAllText(Path.Combine(result.SafetyCopyDirectory, "command-profiles.json")));
        Assert.Equal(RoutinesJson, File.ReadAllText(Path.Combine(result.SafetyCopyDirectory, "routines.json")));
        Assert.Equal(AlertsJson, File.ReadAllText(Path.Combine(result.SafetyCopyDirectory, "alerts.json")));
    }

    [Fact]
    public void Import_BackupWithAnEmptyProfilesList_ClearsExistingProfiles()
    {
        using var target = new TempDataRoot();
        target.Write("applications.json", ProTestData.OtherApplicationsJson);
        target.Write("command-profiles.json", LocalProfilesJson);
        File.WriteAllText(target.PathFor("in.json"), ProTestData.Envelope(profiles: "{\"schemaVersion\":1,\"profiles\":[]}"));

        var result = BackupService.ImportFromFile(target.PathFor("in.json"));

        Assert.True(result.ProfilesImported);
        Assert.Equal(0, result.ProfileCount);
        Assert.Empty(CommandProfileStore.List());
        Assert.Equal("notepad", ConfigStore.LoadConfig().Applications["Notepad"]);
        Assert.NotNull(result.SafetyCopyDirectory);
        Assert.Equal(LocalProfilesJson, File.ReadAllText(Path.Combine(result.SafetyCopyDirectory, "command-profiles.json")));
    }

    public static IEnumerable<object[]> BadEnvelopeDocuments()
    {
        yield return new object[] { "", "empty" };
        yield return new object[] { "{ not json", "not valid JSON" };
        yield return new object[] { "[]", "JSON object" };
        yield return new object[] { "{}", "'format'" };
        yield return new object[] { """{"format":"something-else","version":1,"exportedAtUtc":"2026-12-20T01:02:03+00:00","files":{"applications":{"applications":{"Notepad":"notepad"}}}}""", "Unsupported backup format" };
        yield return new object[] { """{"format":"hexvoice-backup","exportedAtUtc":"2026-12-20T01:02:03+00:00","files":{"applications":{"applications":{"Notepad":"notepad"}}}}""", "'version'" };
        yield return new object[] { """{"format":"hexvoice-backup","version":"1","exportedAtUtc":"2026-12-20T01:02:03+00:00","files":{"applications":{"applications":{"Notepad":"notepad"}}}}""", "'version'" };
        yield return new object[] { """{"format":"hexvoice-backup","version":2,"exportedAtUtc":"2026-12-20T01:02:03+00:00","files":{"applications":{"applications":{"Notepad":"notepad"}}}}""", "version 2" };
        yield return new object[] { """{"format":"hexvoice-backup","version":0,"exportedAtUtc":"2026-12-20T01:02:03+00:00","files":{"applications":{"applications":{"Notepad":"notepad"}}}}""", "version 0" };
        yield return new object[] { """{"format":"hexvoice-backup","version":1,"appVersion":42,"exportedAtUtc":"2026-12-20T01:02:03+00:00","files":{"applications":{"applications":{"Notepad":"notepad"}}}}""", "appVersion" };
        yield return new object[] { """{"format":"hexvoice-backup","version":1,"exportedAtUtc":"not a date","files":{"applications":{"applications":{"Notepad":"notepad"}}}}""", "exportedAtUtc" };
        yield return new object[] { """{"format":"hexvoice-backup","version":1,"exportedAtUtc":"2026-12-20T01:02:03+00:00"}""", "'files'" };
        yield return new object[] { """{"format":"hexvoice-backup","version":1,"exportedAtUtc":"2026-12-20T01:02:03+00:00","files":[]}""", "'files'" };
        yield return new object[] { """{"format":"hexvoice-backup","version":1,"exportedAtUtc":"2026-12-20T01:02:03+00:00","files":{}}""", "applications" };
        yield return new object[] { """{"format":"hexvoice-backup","version":1,"exportedAtUtc":"2026-12-20T01:02:03+00:00","files":{"applications":null}}""", "applications" };
        yield return new object[] { """{"format":"hexvoice-backup","version":1,"exportedAtUtc":"2026-12-20T01:02:03+00:00","files":{"applications":{"applications":{"Notepad":"notepad"}},"profiles":[]}}""", "profiles" };
    }

    [Theory]
    [MemberData(nameof(BadEnvelopeDocuments))]
    public void Import_RejectsBadEnvelopes_BeforeTouchingAnyFileOrMakingASafetyCopy(string json, string expected)
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        var before = root.Read("applications.json");

        var ex = Assert.Throws<InvalidDataException>(() => BackupService.ImportJson(json));

        Assert.Contains(expected, ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(before, root.Read("applications.json"));
        Assert.False(Directory.Exists(BackupService.BackupsDirectory));
    }

    [Theory]
    [InlineData("{\"applications\":{}}")]
    [InlineData("{\"applications\":{\"Bad\":\"run.ps1\"}}")]
    [InlineData("{\"applications\":null}")]
    public void Import_InvalidApplications_Throws_AndLeavesEveryFileUntouched(string applicationsJson)
    {
        using var root = NewRootWithAllFiles();
        var before = SnapshotTrackedFiles();
        File.WriteAllText(root.PathFor("in.json"), ProTestData.Envelope(applications: applicationsJson));

        var ex = Assert.Throws<InvalidDataException>(() => BackupService.ImportFromFile(root.PathFor("in.json")));

        Assert.Contains("command mappings", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(before, SnapshotTrackedFiles());
        Assert.False(Directory.Exists(BackupService.BackupsDirectory));
    }

    public static IEnumerable<object[]> BadProfileBackups()
    {
        yield return new object[] { ProTestData.ProfilesJsonWithOneProfile("Broken", "{\"Bad\": \"run.ps1\"}"), "Broken" };
        yield return new object[] { "{\"schemaVersion\":2,\"profiles\":[]}", "schema version 2" };
        yield return new object[]
        {
            """
            {"schemaVersion":1,"profiles":[{"name":"Work","savedAtUtc":"2026-12-20T01:02:03+00:00","applications":{"Notepad":"notepad"}},{"name":"work","savedAtUtc":"2026-12-20T01:02:03+00:00","applications":{"Notepad":"notepad"}}]}
            """,
            "more than one",
        };
    }

    [Theory]
    [MemberData(nameof(BadProfileBackups))]
    public void Import_InvalidProfiles_Throws_AndLeavesEveryFileUntouched(string profilesJson, string expected)
    {
        using var root = NewRootWithAllFiles();
        var before = SnapshotTrackedFiles();
        File.WriteAllText(root.PathFor("in.json"), ProTestData.Envelope(applications: ProTestData.SampleApplicationsJson, profiles: profilesJson));

        var ex = Assert.Throws<InvalidDataException>(() => BackupService.ImportFromFile(root.PathFor("in.json")));

        Assert.Contains(expected, ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("profiles", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(before, SnapshotTrackedFiles());
        Assert.False(Directory.Exists(BackupService.BackupsDirectory));
    }

    [Fact]
    public void Import_AcceptsOpaqueRoutinesAndAlerts_WithoutDependingOnTheirSchemas()
    {
        using var root = new TempDataRoot();
        const string routines = """{"schemaVersion":99,"whatever":[1,2,3],"enabled":true}""";
        const string alerts = """[{"id":"cpu","threshold":95}]""";
        File.WriteAllText(root.PathFor("in.json"), ProTestData.Envelope(routines: routines, alerts: alerts));

        var result = BackupService.ImportFromFile(root.PathFor("in.json"));

        Assert.True(result.RoutinesImported);
        Assert.True(result.AlertsImported);
        Assert.False(result.ProfilesImported);
        Assert.Equal(1, result.ApplicationCount);
        using var routinesDocument = JsonDocument.Parse(root.Read("routines.json"));
        Assert.Equal(99, routinesDocument.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(JsonValueKind.Array, JsonDocument.Parse(root.Read("alerts.json")).RootElement.ValueKind);
    }

    [Fact]
    public void Import_IgnoresUnknownEnvelopeAndFileFields()
    {
        using var root = new TempDataRoot();
        const string json = """
            {"format":"hexvoice-backup","version":1,"exportedAtUtc":"2026-12-20T01:02:03+00:00","appVersion":"1.2.3","futureField":{"x":1},"files":{"applications":{"applications":{"Notepad":"notepad"},"unknownSection":{"a":1}},"profiles":null,"routines":{"schemaVersion":1,"routines":[],"future":true},"alerts":null,"otherFile":{"x":1}}}
            """;
        File.WriteAllText(root.PathFor("in.json"), json);

        var result = BackupService.ImportFromFile(root.PathFor("in.json"));

        Assert.Equal(1, result.ApplicationCount);
        Assert.Equal("1.2.3", result.AppVersion);
        Assert.Equal(DateTimeOffset.Parse("2026-12-20T01:02:03+00:00", CultureInfo.InvariantCulture), result.ExportedAtUtc);
        Assert.Contains("Notepad", ConfigStore.LoadConfig().Applications.Keys);
        Assert.True(File.Exists(BackupService.RoutinesPath));
        Assert.False(File.Exists(BackupService.ProfilesPath));
        Assert.False(File.Exists(BackupService.AlertsPath));
    }

    [Fact]
    public void ImportFromFile_MissingFile_ThrowsFriendlyInvalidDataException()
    {
        using var root = new TempDataRoot();
        var missing = root.PathFor("nope.json");

        var ex = Assert.Throws<InvalidDataException>(() => BackupService.ImportFromFile(missing));

        Assert.Contains("not found", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(Directory.Exists(BackupService.BackupsDirectory));
    }

    [Fact]
    public void ImportFromFile_InvalidContent_MentionsThePath_AndWritesNothing()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        var before = root.Read("applications.json");
        var bad = root.PathFor("bad.json");
        File.WriteAllText(bad, "{}");

        var ex = Assert.Throws<InvalidDataException>(() => BackupService.ImportFromFile(bad));

        Assert.Contains(bad, ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("format", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(before, root.Read("applications.json"));
        Assert.False(Directory.Exists(BackupService.BackupsDirectory));
    }

    [Fact]
    public void Import_WhenALaterWriteFails_RollsBackEarlierFiles_AndKeepsTheSafetyCopy()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.OtherApplicationsJson);
        root.Write("command-profiles.json", LocalProfilesJson);
        root.Write("alerts.json", AlertsJson);
        var originalApps = root.Read("applications.json");
        var originalProfiles = root.Read("command-profiles.json");
        var originalAlerts = root.Read("alerts.json");
        // A directory named routines.json makes the atomic move for routines.json fail after applications.json
        // and command-profiles.json were already replaced.
        Directory.CreateDirectory(root.PathFor("routines.json"));
        var backupIn = root.PathFor("in.json");
        File.WriteAllText(backupIn, ProTestData.Envelope(
            applications: ProTestData.SampleApplicationsJson,
            profiles: ProTestData.ProfilesJsonWithOneProfile("Imported", "{\"Chrome\":\"chrome\"}"),
            routines: "{\"schemaVersion\":1,\"routines\":[]}",
            alerts: "{\"schemaVersion\":1,\"enabled\":true}"));

        var ex = Assert.Throws<InvalidDataException>(() => BackupService.ImportFromFile(backupIn));

        Assert.Contains("Could not import the backup", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("restored", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(ex.InnerException);
        Assert.Equal(originalApps, root.Read("applications.json"));
        Assert.Equal(originalProfiles, root.Read("command-profiles.json"));
        Assert.Equal(originalAlerts, root.Read("alerts.json"));
        Assert.True(Directory.Exists(root.PathFor("routines.json")));
        Assert.Equal(new[] { "Local" }, CommandProfileStore.List().Select(profile => profile.Name).ToArray());
        Assert.Empty(Directory.GetFiles(root.Root, "*.tmp-*", SearchOption.AllDirectories));

        var safetyDirectories = Directory.GetDirectories(BackupService.BackupsDirectory, "pre-import-*");
        var safety = Assert.Single(safetyDirectories);
        Assert.Equal(originalApps, File.ReadAllText(Path.Combine(safety, "applications.json")));
        Assert.Equal(originalProfiles, File.ReadAllText(Path.Combine(safety, "command-profiles.json")));
        Assert.Equal(originalAlerts, File.ReadAllText(Path.Combine(safety, "alerts.json")));
        Assert.False(File.Exists(Path.Combine(safety, "routines.json")));
    }

    // ---- Helpers --------------------------------------------------------------------------------------------

    private static TempDataRoot NewRootWithAllFiles()
    {
        var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        root.Write("command-profiles.json", ProTestData.ProfilesJsonWithOneProfile("Work", "{\"Notepad\":\"notepad\"}"));
        root.Write("routines.json", RoutinesJson);
        root.Write("alerts.json", AlertsJson);
        return root;
    }

    private static string SnapshotTrackedFiles()
    {
        var paths = new[] { AppPaths.ConfigPath, CommandProfileStore.StorePath, BackupService.RoutinesPath, BackupService.AlertsPath };
        var builder = new StringBuilder();
        foreach (var path in paths)
        {
            builder.Append(Path.GetFileName(path)).Append('=');
            builder.Append(File.Exists(path) ? File.ReadAllText(path) : "<missing>").Append('\n');
        }
        return builder.ToString();
    }
}
