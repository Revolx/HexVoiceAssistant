using System.Text.Json;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

[Collection(SettingsStoreCollection.Name)]
public class CommandMappingTests
{
    private static string WithDataRoot(Action<string> body)
    {
        var previous = Environment.GetEnvironmentVariable("HEXVOICE_DATA_ROOT");
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-commands-test-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", root);
        try
        {
            Directory.CreateDirectory(root);
            body(root);
            return root;
        }
        finally
        {
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", previous);
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void CreateDraft_StripsActionWordsNormalizesListsAndDeduplicates()
    {
        var draft = CommandMappings.CreateDraft("  open   up  Brave Browser ", "open google chrome, my browser, brave, my browser", "  C:\\Apps\\Brave.exe  ", "Brave.exe, brave, C:\\Apps\\brave.exe");
        Assert.Equal("Brave Browser", draft.Name);
        Assert.Equal("C:\\Apps\\Brave.exe", draft.Target);
        Assert.Equal(new[] { "google chrome", "my browser", "brave" }, draft.Aliases);
        Assert.Equal(new[] { "Brave" }, draft.ProcessNames);
        Assert.Equal("Spotify", CommandMappings.CreateDraft("close Spotify", null, "spotify", "Spotify.exe").Name);
        Assert.Equal("Brave", CommandMappings.CreateDraft("open up Brave", null, "brave", null).Name);
    }

    [Theory]
    [InlineData("", "brave", "phrase")]
    [InlineData("open", "brave", "action word")]
    [InlineData("open up", "brave", "action word")]
    [InlineData("Brave", "", "should open")]
    [InlineData("Brave", "C:\\tools\\run.ps1", "script")]
    [InlineData("Brave", "C:\\tools\\run.bat", "script")]
    public void CreateDraft_RejectsUnsafeOrEmptyDrafts(string phrase, string target, string expectedFragment)
    {
        var ex = Assert.Throws<InvalidDataException>(() => CommandMappings.CreateDraft(phrase, null, target, null));
        Assert.Contains(expectedFragment, ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AddUpdateDelete_RoundTripsThroughValidatedJsonAndPreservesOtherCommands()
    {
        WithDataRoot(root =>
        {
            var defaults = CommandMappings.List();
            Assert.Equal(9, defaults.Count);
            var draft = CommandMappings.CreateDraft("open brave browser", "my browser, brave", "C:\\Apps\\Brave\\brave.exe", "brave");
            var saved = CommandMappings.Add(draft);
            Assert.Equal("brave browser", saved.Name);
            Assert.Equal(10, CommandMappings.List().Count);

            var catalog = ConfigStore.LoadCatalog();
            Assert.Equal("C:\\Apps\\Brave\\brave.exe", catalog.Resolve("my browser")?.Target);
            Assert.Equal(new[] { "brave" }, catalog.Resolve("brave browser")?.ProcessNames ?? Array.Empty<string>());

            // Renaming moves aliases and close processes to the new key and keeps the rest in order.
            var updated = CommandMappings.Update("brave browser", CommandMappings.CreateDraft("Brave", "brave browser, my browser", "C:\\Apps\\Brave\\brave.exe", "brave, brave.exe"));
            Assert.Equal("Brave", updated.Name);
            Assert.Equal(10, CommandMappings.List().Count);
            Assert.Equal("Brave", CommandMappings.List()[^1].Name);
            var text = File.ReadAllText(Path.Combine(root, "applications.json"));
            using var doc = JsonDocument.Parse(text);
            var applications = doc.RootElement.GetProperty("applications");
            Assert.False(applications.TryGetProperty("brave browser", out _));
            Assert.True(applications.TryGetProperty("Brave", out _));
            Assert.Equal("brave", ConfigStore.LoadCatalog().Resolve("Brave")?.ProcessNames[0]);

            CommandMappings.Delete("Brave");
            Assert.Equal(9, CommandMappings.List().Count);
            Assert.DoesNotContain(CommandMappings.List(), mapping => mapping.Name == "Brave");
            Assert.Empty(Directory.GetFiles(root, "applications.json.tmp-*"));
        });
    }

    [Fact]
    public void AddAndUpdate_RejectPhrasesAlreadyUsedByAnotherCommand()
    {
        WithDataRoot(_ =>
        {
            var nameConflict = Assert.Throws<InvalidDataException>(() => CommandMappings.Add(CommandMappings.CreateDraft("chrome", null, "C:\\Apps\\Chrome.exe", null)));
            Assert.Contains("already used", nameConflict.Message, StringComparison.OrdinalIgnoreCase);
            var aliasConflict = Assert.Throws<InvalidDataException>(() => CommandMappings.Add(CommandMappings.CreateDraft("My Browser", "google chrome", "C:\\Apps\\Browser.exe", null)));
            Assert.Contains("Chrome", aliasConflict.Message);

            // Editing the same command may keep its own aliases; renaming onto another command is rejected.
            var chrome = CommandMappings.List().First(mapping => mapping.Name == "Chrome");
            var kept = CommandMappings.Update("Chrome", CommandMappings.CreateDraft("Chrome", "google chrome, chrome browser, my chrome", "C:\\Apps\\Chrome.exe", "chrome"));
            Assert.Contains("my chrome", kept.Aliases);
            Assert.Throws<InvalidDataException>(() => CommandMappings.Update("Chrome", CommandMappings.CreateDraft("Steam", null, "C:\\Apps\\Chrome.exe", null)));
        });
    }

    [Fact]
    public void Delete_KeepsAtLeastOneCommand()
    {
        WithDataRoot(_ =>
        {
            CommandMappings.ResetToDefaults();
            foreach (var mapping in CommandMappings.List().Skip(1).ToArray()) CommandMappings.Delete(mapping.Name);
            Assert.Single(CommandMappings.List());
            var ex = Assert.Throws<InvalidDataException>(() => CommandMappings.Delete(CommandMappings.List()[0].Name));
            Assert.Contains("at least one", ex.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Single(CommandMappings.List());
        });
    }

    [Fact]
    public void InvalidFile_CanBeRecoveredWithRestoreDefaults()
    {
        WithDataRoot(root =>
        {
            var path = Path.Combine(root, "applications.json");
            File.WriteAllText(path, "{ this is not valid json");
            Assert.Throws<InvalidDataException>(() => CommandMappings.List());
            Assert.Throws<InvalidDataException>(() => CommandMappings.Add(CommandMappings.CreateDraft("Brave", null, "brave", null)));

            CommandMappings.ResetToDefaults();
            Assert.Equal(9, CommandMappings.List().Count);
            Assert.Equal("Chrome", ConfigStore.LoadCatalog().Resolve("google chrome")?.Name);
        });
    }

    [Fact]
    public void SaveConfig_RefusesInvalidCandidateWithoutTouchingExistingFile()
    {
        WithDataRoot(root =>
        {
            var defaults = CommandMappings.List();
            var path = Path.Combine(root, "applications.json");
            var before = File.ReadAllText(path);
            var invalid = new AppConfig();
            invalid.Applications["Bad"] = "C:\\run.ps1";
            Assert.Throws<InvalidDataException>(() => ConfigStore.SaveConfig(invalid));
            Assert.Equal(before, File.ReadAllText(path));
            Assert.Equal(9, defaults.Count);
            Assert.Empty(Directory.GetFiles(root, "applications.json.tmp-*"));
        });
    }

    [Fact]
    public void Filter_MatchesNameTargetAliasesAndProcessesAcrossTokens()
    {
        var mappings = new[]
        {
            new CommandMapping("Brave", @"C:\\Apps\\Brave\\brave.exe", new[] { "my browser" }, new[] { "brave" }),
            new CommandMapping("Chrome", "chrome", new[] { "google chrome", "chrome browser" }, new[] { "chrome" }),
            new CommandMapping("Notepad", "notepad", Array.Empty<string>(), new[] { "notepad" }),
        };
        Assert.Equal(3, CommandMappings.Filter(mappings, "").Count);
        Assert.Equal(new[] { "Chrome" }, CommandMappings.Filter(mappings, "chrome").Select(mapping => mapping.Name));
        Assert.Equal(new[] { "Chrome" }, CommandMappings.Filter(mappings, "google").Select(mapping => mapping.Name));
        Assert.Equal(new[] { "Brave" }, CommandMappings.Filter(mappings, "my browser").Select(mapping => mapping.Name));
        Assert.Equal(new[] { "Brave" }, CommandMappings.Filter(mappings, "brave.exe").Select(mapping => mapping.Name));
        Assert.Equal(new[] { "Chrome" }, CommandMappings.Filter(mappings, "google chrome").Select(mapping => mapping.Name));
        Assert.Empty(CommandMappings.Filter(mappings, "notepad chrome"));
        Assert.Equal(new[] { "Notepad" }, CommandMappings.Filter(mappings, "notepad").Select(mapping => mapping.Name));
        Assert.Empty(CommandMappings.Filter(mappings, "zzz-no-match"));
        Assert.Empty(CommandMappings.Filter(mappings, "my notepad"));
    }

    [Fact]
    public void ConfigChangeTracker_SeesInAppSave()
    {
        WithDataRoot(_ =>
        {
            var tracker = new ConfigFileChangeTracker(AppPaths.ConfigPath);
            Assert.False(tracker.HasChanged());
            CommandMappings.Add(CommandMappings.CreateDraft("Brave", null, "brave", null));
            Assert.True(tracker.HasChanged());
            Assert.False(tracker.HasChanged());
        });
    }
}
