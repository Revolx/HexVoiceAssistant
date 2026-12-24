using System.Text.Json;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.40 free-tier persistence: the Detailed System preview counter lives in app-settings.json, defaults to 0 for
/// new and pre-0.40 settings files, clamps to the 0..2 range and survives Save/Load so a restart cannot bypass it.
/// Runs in the settings collection because it writes through HEXVOICE_DATA_ROOT.
/// </summary>
[Collection(SettingsStoreCollection.Name)]
public class FreeTierSettingsTests
{
    private const string FileName = "app-settings.json";

    [Fact]
    public void NewSettings_StartWithZeroPreviewsUsed()
    {
        var settings = new AppSettings();
        Assert.Equal(0, settings.SystemDetailedPreviewUses);
        // The existing view default stays Detailed; the policy counts the first free visit when System is opened.
        Assert.Equal(SystemViewSettings.Detailed, settings.SystemViewMode);
    }

    [Fact]
    public void LegacySettings_WithoutTheCounter_LoadAsZero()
    {
        WithTempDataRoot(root =>
        {
            // A pre-0.40 file: no SystemDetailedPreviewUses property at all.
            File.WriteAllText(Path.Combine(root, FileName), "{\"Theme\":\"Dark\",\"SystemViewMode\":\"Detailed\"}");
            var settings = SettingsStore.Load();
            Assert.Equal(0, settings.SystemDetailedPreviewUses);
            Assert.Equal(SystemViewSettings.Detailed, settings.SystemViewMode);
        });
    }

    [Fact]
    public void MissingSettingsFile_LoadsZeroCounter()
    {
        WithTempDataRoot(_ =>
        {
            var settings = SettingsStore.Load();
            Assert.Equal(0, settings.SystemDetailedPreviewUses);
        });
    }

    [Fact]
    public void PreviewCounter_RoundTripsAndIsWrittenToJson()
    {
        WithTempDataRoot(root =>
        {
            var path = Path.Combine(root, FileName);
            var settings = new AppSettings { SystemDetailedPreviewUses = 1, SystemViewMode = SystemViewSettings.Basic };
            SettingsStore.Save(settings);
            Assert.Equal(1, SettingsStore.Load().SystemDetailedPreviewUses);
            var json = JsonDocument.Parse(File.ReadAllText(path)).RootElement;
            Assert.Equal(1, json.GetProperty("SystemDetailedPreviewUses").GetInt32());
            Assert.Equal("Basic", json.GetProperty("SystemViewMode").GetString());

            settings.SystemDetailedPreviewUses = 2;
            SettingsStore.Save(settings);
            Assert.Equal(2, SettingsStore.Load().SystemDetailedPreviewUses);
            Assert.Equal(2, JsonDocument.Parse(File.ReadAllText(path)).RootElement.GetProperty("SystemDetailedPreviewUses").GetInt32());
        });
    }

    [Fact]
    public void PreviewCounter_ClampsNegativeAndOverLimitValues_OnLoadAndSave()
    {
        WithTempDataRoot(root =>
        {
            var path = Path.Combine(root, FileName);
            File.WriteAllText(path, "{\"SystemDetailedPreviewUses\":-7}");
            Assert.Equal(0, SettingsStore.Load().SystemDetailedPreviewUses);

            File.WriteAllText(path, "{\"SystemDetailedPreviewUses\":5}");
            var exhausted = SettingsStore.Load();
            Assert.Equal(2, exhausted.SystemDetailedPreviewUses);

            // Saving an out-of-range value writes the clamped counter, so a corrupt/hand-edited file cannot reset it.
            var dirty = new AppSettings { SystemDetailedPreviewUses = 42 };
            SettingsStore.Save(dirty);
            Assert.Equal(2, JsonDocument.Parse(File.ReadAllText(path)).RootElement.GetProperty("SystemDetailedPreviewUses").GetInt32());
            Assert.Equal(2, SettingsStore.Load().SystemDetailedPreviewUses);

            dirty.SystemDetailedPreviewUses = -3;
            SettingsStore.Save(dirty);
            Assert.Equal(0, JsonDocument.Parse(File.ReadAllText(path)).RootElement.GetProperty("SystemDetailedPreviewUses").GetInt32());
        });
    }

    [Fact]
    public void ExhaustedCounter_WithPersistedBasicView_ReloadsBoth_SoRestartCannotBypass()
    {
        WithTempDataRoot(root =>
        {
            // What ConsumeDetailedPreview writes when the second free preview is spent.
            SettingsStore.Save(new AppSettings { SystemViewMode = SystemViewSettings.Basic, SystemDetailedPreviewUses = 2 });
            var reloaded = SettingsStore.Load();
            Assert.Equal(SystemViewSettings.Basic, reloaded.SystemViewMode);
            Assert.Equal(2, reloaded.SystemDetailedPreviewUses);
            Assert.True(FreeTierPolicy.IsDetailedPreviewExhausted(reloaded.SystemDetailedPreviewUses, isPro: false));
            Assert.False(FreeTierPolicy.CanViewDetailed(reloaded.SystemDetailedPreviewUses, isPro: false));
        });
    }

    // ----- 0.45 Pro activity-history mode setting -----

    [Fact]
    public void NewSettings_ProHistoryMode_DefaultsToTwentyRecent()
    {
        var settings = new AppSettings();
        Assert.Equal("20", settings.ProHistoryMode);
        Assert.Equal(FreeTierPolicy.ProHistoryRecentMode, settings.ProHistoryMode);
    }

    [Fact]
    public void LegacySettings_WithoutProHistoryMode_LoadAsTwentyRecent()
    {
        WithTempDataRoot(root =>
        {
            File.WriteAllText(Path.Combine(root, FileName), "{\"Theme\":\"Dark\"}");
            Assert.Equal("20", SettingsStore.Load().ProHistoryMode);
        });
    }

    [Theory]
    [InlineData("Unlimited", "Unlimited")]
    [InlineData("unlimited", "Unlimited")]
    [InlineData(" UNLIMITED ", "Unlimited")]
    [InlineData("20", "20")]
    [InlineData("5", "20")]
    [InlineData("", "20")]
    [InlineData(null, "20")]
    [InlineData("true", "20")]
    public void ProHistoryMode_NormalizesOnLoadAndSave(string? stored, string expected)
    {
        WithTempDataRoot(root =>
        {
            var path = Path.Combine(root, FileName);
            File.WriteAllText(path, "{\"ProHistoryMode\":" + JsonSerializer.Serialize(stored) + "}");
            var loaded = SettingsStore.Load();
            Assert.Equal(expected, loaded.ProHistoryMode);
            SettingsStore.Save(loaded);
            Assert.Equal(expected, JsonDocument.Parse(File.ReadAllText(path)).RootElement.GetProperty("ProHistoryMode").GetString());
            Assert.Equal(expected, SettingsStore.Load().ProHistoryMode);
        });
    }

    [Fact]
    public void ProHistoryMode_RoundTripsUnlimitedAndTwenty()
    {
        WithTempDataRoot(root =>
        {
            var path = Path.Combine(root, FileName);
            var settings = new AppSettings { ProHistoryMode = FreeTierPolicy.ProHistoryUnlimitedMode };
            SettingsStore.Save(settings);
            Assert.Equal("Unlimited", SettingsStore.Load().ProHistoryMode);
            Assert.Equal("Unlimited", JsonDocument.Parse(File.ReadAllText(path)).RootElement.GetProperty("ProHistoryMode").GetString());

            settings.ProHistoryMode = FreeTierPolicy.ProHistoryRecentMode;
            SettingsStore.Save(settings);
            Assert.Equal("20", SettingsStore.Load().ProHistoryMode);
            Assert.Equal("20", JsonDocument.Parse(File.ReadAllText(path)).RootElement.GetProperty("ProHistoryMode").GetString());
        });
    }

    [Fact]
    public void ProHistoryMode_SurvivesAnUnrelatedSettingsSave_AndNoHistoryEntriesAreStored()
    {
        WithTempDataRoot(root =>
        {
            SettingsStore.Save(new AppSettings { ProHistoryMode = FreeTierPolicy.ProHistoryUnlimitedMode });
            var s = SettingsStore.Load();
            s.Theme = "Dark";
            SettingsStore.Save(s);
            Assert.Equal("Unlimited", SettingsStore.Load().ProHistoryMode);
            Assert.DoesNotContain("seeded command", File.ReadAllText(Path.Combine(root, FileName)));
        });
    }

    private static void WithTempDataRoot(Action<string> test)
    {
        const string variable = "HEXVOICE_DATA_ROOT";
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-freetier-settings-" + Guid.NewGuid().ToString("N"));
        var previous = Environment.GetEnvironmentVariable(variable);
        Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable(variable, root);
        try
        {
            test(root);
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, previous);
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }
}
