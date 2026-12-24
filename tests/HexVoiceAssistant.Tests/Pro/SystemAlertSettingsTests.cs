using System.Text;
using System.Text.Json;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests.Pro;

/// <summary>Defaults, range validation, alerts.json shape, atomic save, and friendly corruption handling.</summary>
[Collection(SettingsStoreCollection.Name)]
public sealed class SystemAlertSettingsTests
{
    [Fact]
    public void Defaults_AreDisabled_WithExpectedThresholds()
    {
        var settings = new SystemAlertSettings();

        Assert.False(settings.Enabled);
        Assert.Equal(90, settings.CpuPercent);
        Assert.Equal(90, settings.MemoryPercent);
        Assert.Equal(10, settings.DiskFreePercent);
        Assert.Equal(15, settings.CooldownMinutes);
        Assert.Empty(settings.Validate());

        // Overriding only Enabled keeps every other default intact.
        var enabled = settings with { Enabled = true };
        Assert.True(enabled.Enabled);
        Assert.Equal(90, enabled.CpuPercent);
        Assert.Equal(15, enabled.CooldownMinutes);
    }

    [Fact]
    public void Validate_AcceptsEveryBoundaryValue()
    {
        var low = new SystemAlertSettings { CpuPercent = 1, MemoryPercent = 1, DiskFreePercent = 1, CooldownMinutes = 1 };
        var high = new SystemAlertSettings { CpuPercent = 100, MemoryPercent = 100, DiskFreePercent = 100, CooldownMinutes = 1440 };

        Assert.Empty(low.Validate());
        Assert.Empty(high.Validate());
        Assert.Null(SystemAlertSettings.CpuPercentError(1));
        Assert.Null(SystemAlertSettings.CpuPercentError(100));
        Assert.Null(SystemAlertSettings.MemoryPercentError(1));
        Assert.Null(SystemAlertSettings.MemoryPercentError(100));
        Assert.Null(SystemAlertSettings.DiskFreePercentError(1));
        Assert.Null(SystemAlertSettings.DiskFreePercentError(100));
        Assert.Null(SystemAlertSettings.CooldownMinutesError(1));
        Assert.Null(SystemAlertSettings.CooldownMinutesError(1440));
    }

    [Fact]
    public void Validate_RejectsEachOutOfRangeField_WithAFriendlyMessage()
    {
        Assert.NotNull(SystemAlertSettings.CpuPercentError(0));
        Assert.NotNull(SystemAlertSettings.CpuPercentError(101));
        Assert.NotNull(SystemAlertSettings.MemoryPercentError(0));
        Assert.NotNull(SystemAlertSettings.MemoryPercentError(101));
        Assert.NotNull(SystemAlertSettings.DiskFreePercentError(0));
        Assert.NotNull(SystemAlertSettings.DiskFreePercentError(101));
        Assert.NotNull(SystemAlertSettings.CooldownMinutesError(0));
        Assert.NotNull(SystemAlertSettings.CooldownMinutesError(1441));
        Assert.Contains("between 1 and 1440", SystemAlertSettings.CooldownMinutesError(0)!);

        var all = new SystemAlertSettings { CpuPercent = 0, MemoryPercent = 101, DiskFreePercent = 0, CooldownMinutes = 1441 }.Validate();
        Assert.Equal(4, all.Count);
        Assert.Contains(all, message => message.Contains("CPU", StringComparison.Ordinal));
        Assert.Contains(all, message => message.Contains("Memory", StringComparison.Ordinal));
        Assert.Contains(all, message => message.Contains("disk", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(all, message => message.Contains("cooldown", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void SaveThenLoad_RoundTripsEveryValue_WithSchemaVersionOneAndCamelCaseFields()
    {
        using var temp = new TempDirectory();
        var path = temp.File("alerts.json");
        var store = new AlertSettingsStore(path);
        var saved = new SystemAlertSettings { Enabled = true, CpuPercent = 77, MemoryPercent = 66, DiskFreePercent = 22, CooldownMinutes = 42 };

        store.Save(saved);

        Assert.Equal(saved, store.Load());
        var json = File.ReadAllText(path);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.True(root.GetProperty("enabled").GetBoolean());
        Assert.Equal(77, root.GetProperty("cpuPercent").GetInt32());
        Assert.Equal(66, root.GetProperty("memoryPercent").GetInt32());
        Assert.Equal(22, root.GetProperty("diskFreePercent").GetInt32());
        Assert.Equal(42, root.GetProperty("cooldownMinutes").GetInt32());
        Assert.Equal(6, root.EnumerateObject().Count());
    }

    [Fact]
    public void Load_MissingFile_ReturnsDefaults_WithoutCreatingAnything()
    {
        using var temp = new TempDirectory();
        var path = temp.File("alerts.json");
        var store = new AlertSettingsStore(path);

        var loaded = store.Load();

        Assert.Equal(new SystemAlertSettings(), loaded);
        Assert.False(loaded.Enabled);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void DefaultFilePath_IsExactlyAlertsJsonUnderTheCurrentDataRoot()
    {
        using var root = new DataRootScope();
        var store = new AlertSettingsStore();

        Assert.Equal(Path.Combine(root.Root, "alerts.json"), store.FilePath);
        Assert.Equal(Path.Combine(root.Root, "alerts.json"), AlertSettingsStore.DefaultFilePath);
        Assert.Equal("alerts.json", Path.GetFileName(store.FilePath));
    }

    [Fact]
    public void Save_CreatesTheFolder_OverwritesAtomically_AndLeavesNoTempFiles()
    {
        using var temp = new TempDirectory();
        var path = temp.File(Path.Combine("nested", "deeper", "alerts.json"));
        var store = new AlertSettingsStore(path);

        store.Save(new SystemAlertSettings { CpuPercent = 80 });
        Assert.Equal(new SystemAlertSettings { CpuPercent = 80 }, store.Load());

        store.Save(new SystemAlertSettings { Enabled = true, CpuPercent = 70, CooldownMinutes = 30 });
        Assert.Equal(new SystemAlertSettings { Enabled = true, CpuPercent = 70, CooldownMinutes = 30 }, store.Load());

        var directory = Path.GetDirectoryName(path)!;
        Assert.Equal(new[] { "alerts.json" }, Directory.GetFiles(directory).Select(Path.GetFileName).ToArray());
    }

    [Fact]
    public void Save_InvalidSettings_ThrowsAndLeavesTheExistingFileUntouched()
    {
        using var temp = new TempDirectory();
        var path = temp.File("alerts.json");
        var store = new AlertSettingsStore(path);
        var good = new SystemAlertSettings { CpuPercent = 80 };
        store.Save(good);

        var error = Assert.Throws<ArgumentException>(() => store.Save(new SystemAlertSettings { CpuPercent = 0, CooldownMinutes = 0 }));

        Assert.Contains("CPU", error.Message);
        Assert.Equal(good, store.Load());
        Assert.Equal(new[] { "alerts.json" }, Directory.GetFiles(temp.Path).Select(Path.GetFileName).ToArray());
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"enabled\":true}")]
    [InlineData("{\"schemaVersion\":2,\"enabled\":true}")]
    [InlineData("{\"schemaVersion\":1,\"cpuPercent\":0}")]
    [InlineData("{\"schemaVersion\":1,\"cpuPercent\":\"high\"}")]
    public void Load_DamagedFile_ThrowsFriendlyInvalidDataException(string json)
    {
        using var temp = new TempDirectory();
        var path = temp.File("alerts.json");
        File.WriteAllText(path, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var error = Assert.Throws<InvalidDataException>(() => new AlertSettingsStore(path).Load());

        Assert.Contains("saved alert settings", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("alerts.json", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Delete alerts.json", error.Message);
        Assert.Contains("Reset the alert settings to the defaults", error.Message);
        Assert.DoesNotContain("   at ", error.Message);
    }

    [Fact]
    public void Load_PartialFile_UsesDefaultsForOmittedFields()
    {
        using var temp = new TempDirectory();
        var path = temp.File("alerts.json");
        File.WriteAllText(path, "{\"schemaVersion\":1,\"enabled\":true}");

        var loaded = new AlertSettingsStore(path).Load();

        Assert.True(loaded.Enabled);
        Assert.Equal(SystemAlertSettings.DefaultCpuPercent, loaded.CpuPercent);
        Assert.Equal(SystemAlertSettings.DefaultMemoryPercent, loaded.MemoryPercent);
        Assert.Equal(SystemAlertSettings.DefaultDiskFreePercent, loaded.DiskFreePercent);
        Assert.Equal(SystemAlertSettings.DefaultCooldownMinutes, loaded.CooldownMinutes);
    }

    [Fact]
    public void Load_AcceptsCaseInsensitiveNames_UnknownFields_Comments_AndTrailingCommas()
    {
        using var temp = new TempDirectory();
        var path = temp.File("alerts.json");
        File.WriteAllText(path, "{\n  // written by a person or a future version\n  \"SchemaVersion\": 1,\n  \"ENABLED\": true,\n  \"cpuPercent\": 55,\n  \"futureSetting\": { \"x\": 1 },\n}");

        var loaded = new AlertSettingsStore(path).Load();

        Assert.True(loaded.Enabled);
        Assert.Equal(55, loaded.CpuPercent);
        Assert.Equal(SystemAlertSettings.DefaultMemoryPercent, loaded.MemoryPercent);
        Assert.Equal(SystemAlertSettings.DefaultDiskFreePercent, loaded.DiskFreePercent);
        Assert.Equal(SystemAlertSettings.DefaultCooldownMinutes, loaded.CooldownMinutes);
    }
}
