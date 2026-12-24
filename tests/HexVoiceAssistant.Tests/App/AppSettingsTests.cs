using System.Text.Json;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// SettingsStore resolves its paths from HEXVOICE_DATA_ROOT. Tests that write settings files run in
/// a non-parallel collection so the process-wide override cannot overlap any other test, and each
/// test restores the environment variable and removes its temp directory.
/// </summary>
[CollectionDefinition(SettingsStoreCollection.Name, DisableParallelization = true)]
public sealed class SettingsStoreCollection
{
    public const string Name = "HexVoiceAssistant.SettingsStore";
}

[Collection(SettingsStoreCollection.Name)]
public class AppSettingsTests
{
    private const string SettingsFileName = "app-settings.json";

    private const string LegacySettingsJson = """
        {
          "Theme": "Dark",
          "MinimizeToTray": false,
          "StartAssistantOnLaunch": true,
          "CheckForUpdatesOnLaunch": false,
          "StartWithWindows": true,
          "AcceptedLicenseVersion": "1.0.0",
          "AcceptedLicenseFingerprint": "legacy-fingerprint",
          "LicenseAcceptedAtUtc": "2026-01-02T03:04:05+00:00"
        }
        """;

    [Fact]
    public void Defaults_AreSafeAndEnableLaunchUpdateChecks()
    {
        var settings = new AppSettings();
        Assert.Equal("System", settings.Theme);
        Assert.True(settings.MinimizeToTray);
        Assert.False(settings.StartAssistantOnLaunch);
        Assert.True(settings.CheckForUpdatesOnLaunch);
        Assert.False(settings.StartWithWindows);
        Assert.Null(settings.AcceptedLicenseVersion);
        Assert.Null(settings.AcceptedLicenseFingerprint);
        Assert.Null(settings.LicenseAcceptedAtUtc);
        Assert.Equal("PushToTalk", settings.ActivationMode);
        Assert.Equal("hey computer", settings.WakePhrase);
        Assert.Equal("stop listening", settings.StopPhrase);
        Assert.Equal(500, settings.SilenceGraceMilliseconds);
        Assert.Null(settings.HandsFreeConsentVersion);
        Assert.Null(settings.HandsFreeConsentAcceptedAtUtc);
        // 0.46: the speech engine setting defaults to the bundled local engine.
        Assert.Equal("local", settings.SpeechEngine);
    }

    [Fact]
    public void SpeechEngine_DefaultsToLocal_AndRoundTripsHexThroughTheSpeechEngineKey()
    {
        WithTempDataRoot(root =>
        {
            var path = Path.Combine(root, SettingsFileName);

            SettingsStore.Save(new AppSettings { SpeechEngine = "hex" });
            var json = File.ReadAllText(path);
            Assert.Contains("\"SpeechEngine\": \"hex\"", json, StringComparison.Ordinal);
            Assert.Equal("hex", SettingsStore.Load().SpeechEngine);

            SettingsStore.Save(new AppSettings { SpeechEngine = "  HEX " });
            Assert.Equal("hex", SettingsStore.Load().SpeechEngine);

            SettingsStore.Save(new AppSettings { SpeechEngine = "nonsense" });
            Assert.Equal("local", SettingsStore.Load().SpeechEngine);
            Assert.Contains("\"SpeechEngine\": \"local\"", File.ReadAllText(path), StringComparison.Ordinal);

            SettingsStore.Save(new AppSettings { SpeechEngine = "local" });
            Assert.Equal("local", SettingsStore.Load().SpeechEngine);
        });
    }

    [Fact]
    public void SpeechEngine_MissingNullOrUnknownInOldSettings_LoadsAsLocal()
    {
        WithTempDataRoot(root =>
        {
            var path = Path.Combine(root, SettingsFileName);
            File.WriteAllText(path, LegacySettingsJson);
            Assert.Equal("local", SettingsStore.Load().SpeechEngine);

            File.WriteAllText(path, "{\"SpeechEngine\": null}");
            Assert.Equal("local", SettingsStore.Load().SpeechEngine);

            File.WriteAllText(path, "{\"SpeechEngine\": \"Hex\"}");
            Assert.Equal("hex", SettingsStore.Load().SpeechEngine);
        });
    }

    [Fact]
    public void LicenseAcceptance_RoundTripsThroughJson()
    {
        var original = new AppSettings
        {
            AcceptedLicenseVersion = "1.0.0",
            AcceptedLicenseFingerprint = new string('a', 64),
            LicenseAcceptedAtUtc = new DateTimeOffset(2026, 12, 18, 5, 0, 0, TimeSpan.Zero),
        };

        var json = JsonSerializer.Serialize(original);
        var loaded = JsonSerializer.Deserialize<AppSettings>(json);

        Assert.NotNull(loaded);
        Assert.Equal(original.AcceptedLicenseVersion, loaded!.AcceptedLicenseVersion);
        Assert.Equal(original.AcceptedLicenseFingerprint, loaded.AcceptedLicenseFingerprint);
        Assert.Equal(original.LicenseAcceptedAtUtc, loaded.LicenseAcceptedAtUtc);
    }

    [Fact]
    public void MissingJsonProperty_KeepsLaunchUpdateChecksEnabled()
    {
        var settings = JsonSerializer.Deserialize<AppSettings>("{}", new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(settings);
        Assert.True(settings.CheckForUpdatesOnLaunch);
    }

    [Fact]
    public void ExplicitlyDisabledLaunchUpdateChecks_ArePreserved()
    {
        var settings = JsonSerializer.Deserialize<AppSettings>("{\"CheckForUpdatesOnLaunch\":false}", new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(settings);
        Assert.False(settings.CheckForUpdatesOnLaunch);
    }

    [Fact]
    public void HandsFreeFields_RoundTripThroughJson()
    {
        var original = new AppSettings
        {
            ActivationMode = "OpenMic",
            WakePhrase = "Hey Computer",
            StopPhrase = "Stop Listening Now",
            SilenceGraceMilliseconds = 8000,
            HandsFreeConsentVersion = "1",
            HandsFreeConsentAcceptedAtUtc = new DateTimeOffset(2026, 12, 18, 5, 30, 0, TimeSpan.Zero),
        };

        var json = JsonSerializer.Serialize(original);
        var loaded = JsonSerializer.Deserialize<AppSettings>(json);

        Assert.NotNull(loaded);
        Assert.Equal(original.ActivationMode, loaded!.ActivationMode);
        Assert.Equal(original.WakePhrase, loaded.WakePhrase);
        Assert.Equal(original.StopPhrase, loaded.StopPhrase);
        Assert.Equal(original.SilenceGraceMilliseconds, loaded.SilenceGraceMilliseconds);
        Assert.Equal(original.HandsFreeConsentVersion, loaded.HandsFreeConsentVersion);
        Assert.Equal(original.HandsFreeConsentAcceptedAtUtc, loaded.HandsFreeConsentAcceptedAtUtc);
        Assert.True(HandsFreeSettings.IsConsentCurrent(loaded));
    }

    [Fact]
    public void LegacySilenceGraceSeconds_IsIgnored_AndTheAutomaticDefaultApplies()
    {
        var settings = JsonSerializer.Deserialize<AppSettings>(
            "{\"SilenceGraceSeconds\":7,\"Theme\":\"Dark\"}",
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(settings);
        Assert.Equal(500, settings!.SilenceGraceMilliseconds);
        Assert.Equal("Dark", settings.Theme);
        // The old key is never written back; only the millisecond field exists in the new format.
        var json = JsonSerializer.Serialize(settings);
        Assert.DoesNotContain("SilenceGraceSeconds", json);
        Assert.Contains("\"SilenceGraceMilliseconds\":500", json);
    }

    [Theory]
    [InlineData("0.24.0")]
    [InlineData("0.24.1")]
    [InlineData("0.23.1")]
    public void Load_MigratesTheOld750MsDefaultTo500_WhenLastRunVersionPredates025(string previousVersion)
    {
        WithTempDataRoot(root =>
        {
            File.WriteAllText(Path.Combine(root, SettingsFileName), "{\"Theme\":\"Dark\",\"LastRunVersion\":\"" + previousVersion + "\",\"SilenceGraceMilliseconds\":750}");

            var loaded = SettingsStore.Load();

            Assert.Equal(500, loaded.SilenceGraceMilliseconds);
            Assert.Equal(previousVersion, loaded.LastRunVersion);
        });
    }

    [Theory]
    [InlineData(250)]
    [InlineData(500)]
    [InlineData(1000)]
    [InlineData(7000)]
    [InlineData(10000)]
    public void Load_DoesNotOverrideNonDefaultSilenceGrace_WhenUpgradingFrom024(int configuredMs)
    {
        WithTempDataRoot(root =>
        {
            File.WriteAllText(Path.Combine(root, SettingsFileName), "{\"LastRunVersion\":\"0.24.1\",\"SilenceGraceMilliseconds\":" + configuredMs + "}");

            var loaded = SettingsStore.Load();

            Assert.Equal(configuredMs, loaded.SilenceGraceMilliseconds);
        });
    }

    [Fact]
    public void Load_DoesNotMigrate750_WhenLastRunVersionIsAlready025OrLater()
    {
        WithTempDataRoot(root =>
        {
            File.WriteAllText(Path.Combine(root, SettingsFileName), "{\"LastRunVersion\":\"0.25.0\",\"SilenceGraceMilliseconds\":750}");

            var loaded = SettingsStore.Load();

            Assert.Equal(750, loaded.SilenceGraceMilliseconds);
        });
    }

    [Fact]
    public void Load_DoesNotMigrate750_WhenNoPreviousVersionIsRecorded()
    {
        WithTempDataRoot(root =>
        {
            File.WriteAllText(Path.Combine(root, SettingsFileName), "{\"SilenceGraceMilliseconds\":750}");

            var loaded = SettingsStore.Load();

            Assert.Equal(750, loaded.SilenceGraceMilliseconds);
        });
    }

    [Fact]
    public void Save_AfterMigration_Persists500AndTheNewLastRunVersion()
    {
        WithTempDataRoot(root =>
        {
            var path = Path.Combine(root, SettingsFileName);
            File.WriteAllText(path, "{\"LastRunVersion\":\"0.24.1\",\"SilenceGraceMilliseconds\":750}");
            var loaded = SettingsStore.Load();
            loaded.LastRunVersion = "0.25.0";
            SettingsStore.Save(loaded);

            var reloaded = SettingsStore.Load();
            Assert.Equal(500, reloaded.SilenceGraceMilliseconds);
            Assert.Equal("0.25.0", reloaded.LastRunVersion);
            Assert.Equal(500, JsonDocument.Parse(File.ReadAllText(path)).RootElement.GetProperty("SilenceGraceMilliseconds").GetInt32());
        });
    }

    [Fact]
    public void MigrateSilenceGraceDefault_OnlyRewritesTheOldDefaultBefore025()
    {
        var oldDefault = new AppSettings { LastRunVersion = "0.24.1", SilenceGraceMilliseconds = 750 };
        Assert.True(SettingsStore.MigrateSilenceGraceDefault(oldDefault));
        Assert.Equal(500, oldDefault.SilenceGraceMilliseconds);
        Assert.False(SettingsStore.MigrateSilenceGraceDefault(oldDefault)); // already 500

        var custom = new AppSettings { LastRunVersion = "0.24.1", SilenceGraceMilliseconds = 7000 };
        Assert.False(SettingsStore.MigrateSilenceGraceDefault(custom));
        Assert.Equal(7000, custom.SilenceGraceMilliseconds);

        var explicit500 = new AppSettings { LastRunVersion = "0.24.1", SilenceGraceMilliseconds = 500 };
        Assert.False(SettingsStore.MigrateSilenceGraceDefault(explicit500));
        Assert.Equal(500, explicit500.SilenceGraceMilliseconds);

        var current = new AppSettings { LastRunVersion = "0.25.0", SilenceGraceMilliseconds = 750 };
        Assert.False(SettingsStore.MigrateSilenceGraceDefault(current));
        Assert.Equal(750, current.SilenceGraceMilliseconds);

        var unknown = new AppSettings { SilenceGraceMilliseconds = 750 };
        Assert.False(SettingsStore.MigrateSilenceGraceDefault(unknown));
        Assert.Equal(750, unknown.SilenceGraceMilliseconds);
    }

    [Fact]
    public void LegacyJson_MissingHandsFreeFields_LoadsDefaultsAndPreservesExistingFields()
    {
        WithTempDataRoot(root =>
        {
            File.WriteAllText(Path.Combine(root, SettingsFileName), LegacySettingsJson);

            var loaded = SettingsStore.Load();

            Assert.Equal("Dark", loaded.Theme);
            Assert.False(loaded.MinimizeToTray);
            Assert.True(loaded.StartAssistantOnLaunch);
            Assert.False(loaded.CheckForUpdatesOnLaunch);
            Assert.True(loaded.StartWithWindows);
            Assert.Equal("1.0.0", loaded.AcceptedLicenseVersion);
            Assert.Equal("legacy-fingerprint", loaded.AcceptedLicenseFingerprint);
            Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), loaded.LicenseAcceptedAtUtc);

            Assert.Equal("PushToTalk", loaded.ActivationMode);
            Assert.Equal("hey computer", loaded.WakePhrase);
            Assert.Equal("stop listening", loaded.StopPhrase);
            Assert.Equal(500, loaded.SilenceGraceMilliseconds);
            Assert.Null(loaded.HandsFreeConsentVersion);
            Assert.Null(loaded.HandsFreeConsentAcceptedAtUtc);
            Assert.False(HandsFreeSettings.IsConsentCurrent(loaded));
            Assert.False(HandsFreeSettings.IsOpenMic(loaded));
        });
    }

    [Fact]
    public void Load_MissingSettingsFile_ReturnsDefaults()
    {
        WithTempDataRoot(_ =>
        {
            var loaded = SettingsStore.Load();

            Assert.Equal("System", loaded.Theme);
            Assert.True(loaded.MinimizeToTray);
            Assert.True(loaded.CheckForUpdatesOnLaunch);
            Assert.Equal("PushToTalk", loaded.ActivationMode);
            Assert.Equal("hey computer", loaded.WakePhrase);
            Assert.Equal("stop listening", loaded.StopPhrase);
            Assert.Equal(500, loaded.SilenceGraceMilliseconds);
            Assert.Null(loaded.HandsFreeConsentVersion);
            Assert.Null(loaded.HandsFreeConsentAcceptedAtUtc);
        });
    }

    [Fact]
    public void Load_NormalizesHandsFreeValuesAndPreservesUnrelatedSettings()
    {
        WithTempDataRoot(root =>
        {
            File.WriteAllText(Path.Combine(root, SettingsFileName), """
                {
                  "Theme": "Ocean",
                  "MinimizeToTray": false,
                  "StartWithWindows": true,
                  "ActivationMode": "  openmic  ",
                  "WakePhrase": "  Hey    Computer  ",
                  "StopPhrase": "   ",
                  "SilenceGraceMilliseconds": 99,
                  "HandsFreeConsentVersion": "1",
                  "HandsFreeConsentAcceptedAtUtc": "2026-12-18T05:00:00+00:00"
                }
                """);

            var loaded = SettingsStore.Load();

            Assert.Equal("OpenMic", loaded.ActivationMode);
            Assert.Equal("Hey Computer", loaded.WakePhrase);
            Assert.Equal("", loaded.StopPhrase);
            Assert.Equal(250, loaded.SilenceGraceMilliseconds);
            Assert.Equal("1", loaded.HandsFreeConsentVersion);
            Assert.Equal(new DateTimeOffset(2026, 12, 18, 5, 0, 0, TimeSpan.Zero), loaded.HandsFreeConsentAcceptedAtUtc);
            Assert.True(HandsFreeSettings.IsConsentCurrent(loaded));
            Assert.True(HandsFreeSettings.IsOpenMic(loaded));

            Assert.Equal("Ocean", loaded.Theme);
            Assert.False(loaded.MinimizeToTray);
            Assert.True(loaded.StartWithWindows);
            Assert.True(loaded.CheckForUpdatesOnLaunch);
            Assert.Null(loaded.AcceptedLicenseVersion);
        });
    }

    [Fact]
    public void Load_UnknownActivationMode_FallsBackToPushToTalkWithoutWipingOtherSettings()
    {
        WithTempDataRoot(root =>
        {
            File.WriteAllText(Path.Combine(root, SettingsFileName), """
                {
                  "ActivationMode": "AlwaysListening",
                  "WakePhrase": "  Jarvis\t wake  ",
                  "StopPhrase": "  stop   now ",
                  "SilenceGraceMilliseconds": 1,
                  "StartWithWindows": true,
                  "MinimizeToTray": false
                }
                """);

            var loaded = SettingsStore.Load();

            Assert.Equal("PushToTalk", loaded.ActivationMode);
            Assert.False(HandsFreeSettings.IsOpenMic(loaded));
            Assert.Equal("Jarvis wake", loaded.WakePhrase);
            Assert.Equal("stop now", loaded.StopPhrase);
            Assert.Equal(250, loaded.SilenceGraceMilliseconds);
            Assert.True(loaded.StartWithWindows);
            Assert.False(loaded.MinimizeToTray);
            Assert.Equal("System", loaded.Theme);
        });
    }

    [Fact]
    public void Load_NullHandsFreeStrings_UseSafeDefaults()
    {
        WithTempDataRoot(root =>
        {
            File.WriteAllText(Path.Combine(root, SettingsFileName), """
                {
                  "ActivationMode": null,
                  "WakePhrase": null,
                  "StopPhrase": null,
                  "StartWithWindows": true
                }
                """);

            var loaded = SettingsStore.Load();

            Assert.Equal("PushToTalk", loaded.ActivationMode);
            Assert.Equal("hey computer", loaded.WakePhrase);
            Assert.Equal("", loaded.StopPhrase);
            Assert.True(loaded.StartWithWindows);
        });
    }

    [Fact]
    public void Save_NormalizesHandsFreeFieldsBeforeWritingAndPreservesUnrelatedSettings()
    {
        WithTempDataRoot(root =>
        {
            var settings = new AppSettings
            {
                Theme = "Dark",
                MinimizeToTray = false,
                StartWithWindows = true,
                AcceptedLicenseVersion = "1.0.0",
                AcceptedLicenseFingerprint = "saved-fingerprint",
                LicenseAcceptedAtUtc = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
                ActivationMode = "  openmic ",
                WakePhrase = "  Hey    Computer ",
                StopPhrase = "  stop   listening  ",
                SilenceGraceMilliseconds = 0,
                HandsFreeConsentVersion = "1",
                HandsFreeConsentAcceptedAtUtc = new DateTimeOffset(2026, 12, 18, 5, 0, 0, TimeSpan.Zero),
            };

            SettingsStore.Save(settings);

            Assert.Equal("OpenMic", settings.ActivationMode);
            Assert.Equal("Hey Computer", settings.WakePhrase);
            Assert.Equal("stop listening", settings.StopPhrase);
            Assert.Equal(250, settings.SilenceGraceMilliseconds);

            var json = File.ReadAllText(Path.Combine(root, SettingsFileName));
            using var document = JsonDocument.Parse(json);
            var rootElement = document.RootElement;
            Assert.Equal("OpenMic", rootElement.GetProperty("ActivationMode").GetString());
            Assert.Equal("Hey Computer", rootElement.GetProperty("WakePhrase").GetString());
            Assert.Equal("stop listening", rootElement.GetProperty("StopPhrase").GetString());
            Assert.Equal(250, rootElement.GetProperty("SilenceGraceMilliseconds").GetInt32());
            Assert.False(rootElement.TryGetProperty("SilenceGraceSeconds", out _));
            Assert.Equal("1", rootElement.GetProperty("HandsFreeConsentVersion").GetString());
            Assert.Equal("Dark", rootElement.GetProperty("Theme").GetString());
            Assert.True(rootElement.GetProperty("StartWithWindows").GetBoolean());
            Assert.Equal("1.0.0", rootElement.GetProperty("AcceptedLicenseVersion").GetString());

            var loaded = SettingsStore.Load();
            Assert.Equal("OpenMic", loaded.ActivationMode);
            Assert.Equal("Hey Computer", loaded.WakePhrase);
            Assert.Equal("stop listening", loaded.StopPhrase);
            Assert.Equal(250, loaded.SilenceGraceMilliseconds);
            Assert.True(HandsFreeSettings.IsConsentCurrent(loaded));
            Assert.Equal("Dark", loaded.Theme);
            Assert.False(loaded.MinimizeToTray);
            Assert.True(loaded.StartWithWindows);
            Assert.Equal("saved-fingerprint", loaded.AcceptedLicenseFingerprint);
            Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), loaded.LicenseAcceptedAtUtc);
        });
    }

    [Fact]
    public void HandsFreeConsent_RoundTripsAndClearsThroughSettingsStore()
    {
        WithTempDataRoot(_ =>
        {
            var settings = new AppSettings
            {
                ActivationMode = HandsFreeSettings.OpenMic,
                WakePhrase = "hey hex",
                StopPhrase = "",
                SilenceGraceMilliseconds = 7000,
            };
            HandsFreeSettings.AcceptConsent(settings);
            var acceptedAt = settings.HandsFreeConsentAcceptedAtUtc;

            SettingsStore.Save(settings);
            var loaded = SettingsStore.Load();

            Assert.Equal("1", loaded.HandsFreeConsentVersion);
            Assert.Equal(acceptedAt, loaded.HandsFreeConsentAcceptedAtUtc);
            Assert.True(HandsFreeSettings.IsConsentCurrent(loaded));
            Assert.True(HandsFreeSettings.IsOpenMic(loaded));
            Assert.Equal("hey hex", loaded.WakePhrase);
            Assert.Equal("", loaded.StopPhrase);
            Assert.Equal(7000, loaded.SilenceGraceMilliseconds);

            HandsFreeSettings.ClearConsent(loaded);
            SettingsStore.Save(loaded);
            var cleared = SettingsStore.Load();

            Assert.Null(cleared.HandsFreeConsentVersion);
            Assert.Null(cleared.HandsFreeConsentAcceptedAtUtc);
            Assert.False(HandsFreeSettings.IsConsentCurrent(cleared));
            Assert.Equal("OpenMic", cleared.ActivationMode);
            Assert.Equal("hey hex", cleared.WakePhrase);
            Assert.Equal("", cleared.StopPhrase);
            Assert.Equal(7000, cleared.SilenceGraceMilliseconds);
        });
    }

    [Theory]
    [InlineData("{ not valid json")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"SilenceGraceMilliseconds\":\"five\",\"Theme\":\"Dark\"}")]
    public void Load_InvalidJson_ReturnsDefaultsWithoutThrowing(string json)
    {
        WithTempDataRoot(root =>
        {
            var path = Path.Combine(root, SettingsFileName);
            File.WriteAllText(path, json);

            var loaded = SettingsStore.Load();

            Assert.Equal("System", loaded.Theme);
            Assert.True(loaded.MinimizeToTray);
            Assert.True(loaded.CheckForUpdatesOnLaunch);
            Assert.False(loaded.StartWithWindows);
            Assert.Equal("PushToTalk", loaded.ActivationMode);
            Assert.Equal("hey computer", loaded.WakePhrase);
            Assert.Equal("stop listening", loaded.StopPhrase);
            Assert.Equal(500, loaded.SilenceGraceMilliseconds);
            Assert.Null(loaded.HandsFreeConsentVersion);
            Assert.Null(loaded.HandsFreeConsentAcceptedAtUtc);

            // A failed load must not rewrite or repair the file.
            Assert.Equal(json, File.ReadAllText(path));
        });
    }

    [Fact]
    public void ScreenshotSettings_Defaults_AreBuiltInAndAskEnabled()
    {
        var settings = new AppSettings();
        Assert.Equal(ScreenshotSettings.BuiltIn, settings.ScreenshotTool);
        Assert.Equal("Built-in", settings.ScreenshotTool);
        Assert.True(settings.ScreenshotAskWhatToCapture);
        Assert.False(new ScreenshotPreferences(settings.ScreenshotTool, settings.ScreenshotAskWhatToCapture).UseShareX);
    }

    [Fact]
    public void ScreenshotSettings_RoundTrip_AndNormalize()
    {
        Assert.Equal("Built-in", ScreenshotSettings.NormalizeTool(null));
        Assert.Equal("Built-in", ScreenshotSettings.NormalizeTool(""));
        Assert.Equal("Built-in", ScreenshotSettings.NormalizeTool("nonsense"));
        Assert.Equal("ShareX", ScreenshotSettings.NormalizeTool("sharex"));
        Assert.Equal("ShareX", ScreenshotSettings.NormalizeTool(" ShareX "));
        Assert.Equal("Built-in", ScreenshotSettings.NormalizeTool("Built-in"));

        WithTempDataRoot(root =>
        {
            var path = Path.Combine(root, SettingsFileName);
            // Legacy/absent fields -> safe defaults.
            File.WriteAllText(path, "{\"Theme\":\"Dark\"}");
            var legacy = SettingsStore.Load();
            Assert.Equal("Built-in", legacy.ScreenshotTool);
            Assert.True(legacy.ScreenshotAskWhatToCapture);

            legacy.ScreenshotTool = "sharex";
            legacy.ScreenshotAskWhatToCapture = false;
            SettingsStore.Save(legacy);
            var reloaded = SettingsStore.Load();
            Assert.Equal("ShareX", reloaded.ScreenshotTool);
            Assert.False(reloaded.ScreenshotAskWhatToCapture);
            var json = JsonDocument.Parse(File.ReadAllText(path)).RootElement;
            Assert.Equal("ShareX", json.GetProperty("ScreenshotTool").GetString());
            Assert.False(json.GetProperty("ScreenshotAskWhatToCapture").GetBoolean());

            // Unknown values normalize back to Built-in on load, and ask defaults to on when absent from old JSON.
            File.WriteAllText(path, "{\"ScreenshotTool\":\"bogus\"}");
            var normalized = SettingsStore.Load();
            Assert.Equal("Built-in", normalized.ScreenshotTool);
            Assert.True(normalized.ScreenshotAskWhatToCapture);
        });
    }

    private static void WithTempDataRoot(Action<string> test)
    {
        const string variable = "HEXVOICE_DATA_ROOT";
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-settings-test-" + Guid.NewGuid().ToString("N"));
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
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch
            {
                // Cleanup is best effort; the test result is more important than a stale temp folder.
            }
        }
    }
}
