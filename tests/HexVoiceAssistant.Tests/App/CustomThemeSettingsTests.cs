using System.Text.Json;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// SettingsStore resolves its paths from HEXVOICE_DATA_ROOT, so these tests share the non-parallel
/// SettingsStore collection defined next to AppSettingsTests and restore the environment variable afterwards.
/// </summary>
[Collection(SettingsStoreCollection.Name)]
public class CustomThemeSettingsTests
{
    private const string SettingsFileName = "app-settings.json";

    [Fact]
    public void Defaults_AreASingleColourPurpleOnTheDarkBase()
    {
        var settings = new AppSettings();
        Assert.Equal("System", settings.Theme);
        Assert.Equal("#7C5CFF", settings.CustomAccentColor);
        Assert.Equal("#FF6FB5", settings.CustomAccentGradientColor);
        Assert.False(settings.CustomAccentGradient);
        Assert.Equal("Dark", settings.CustomThemeBase);
    }

    [Fact]
    public void CustomFields_RoundTripThroughJson()
    {
        var original = new AppSettings
        {
            Theme = "Custom",
            CustomAccentColor = "#33CC99",
            CustomAccentGradientColor = "#FF7A59",
            CustomAccentGradient = true,
            CustomThemeBase = "Light",
        };

        var loaded = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(original));

        Assert.NotNull(loaded);
        Assert.Equal("Custom", loaded!.Theme);
        Assert.Equal("#33CC99", loaded.CustomAccentColor);
        Assert.Equal("#FF7A59", loaded.CustomAccentGradientColor);
        Assert.True(loaded.CustomAccentGradient);
        Assert.Equal("Light", loaded.CustomThemeBase);
    }

    [Fact]
    public void LegacyJson_MissingCustomFields_LoadsSafeDefaultsAndPreservesExistingFields()
    {
        WithTempDataRoot(root =>
        {
            File.WriteAllText(Path.Combine(root, SettingsFileName), """
                {
                  "Theme": "Dark",
                  "MinimizeToTray": false,
                  "StartWithWindows": true
                }
                """);

            var loaded = SettingsStore.Load();

            Assert.Equal("Dark", loaded.Theme);
            Assert.False(loaded.MinimizeToTray);
            Assert.True(loaded.StartWithWindows);
            Assert.Equal("#7C5CFF", loaded.CustomAccentColor);
            Assert.Equal("#FF6FB5", loaded.CustomAccentGradientColor);
            Assert.False(loaded.CustomAccentGradient);
            Assert.Equal("Dark", loaded.CustomThemeBase);
        });
    }

    [Fact]
    public void Load_NormalizesCustomFields()
    {
        WithTempDataRoot(root =>
        {
            File.WriteAllText(Path.Combine(root, SettingsFileName), """
                {
                  "Theme": "  custom ",
                  "CustomAccentColor": " 33cc99 ",
                  "CustomAccentGradientColor": "#abc",
                  "CustomAccentGradient": true,
                  "CustomThemeBase": " light "
                }
                """);

            var loaded = SettingsStore.Load();

            Assert.Equal("Custom", loaded.Theme);
            Assert.Equal("#33CC99", loaded.CustomAccentColor);
            Assert.Equal("#AABBCC", loaded.CustomAccentGradientColor);
            Assert.True(loaded.CustomAccentGradient);
            Assert.Equal("Light", loaded.CustomThemeBase);
        });
    }

    [Theory]
    [InlineData("not-a-colour", null, "system")]
    [InlineData("#12345", "#GGGGGG", "")]
    [InlineData("", "  ", "Dark")]
    [InlineData("#1234567", "0x12", "Mauve")]
    public void Load_InvalidCustomValues_FallBackToSafeDefaults(string accent, string? gradientEnd, string baseName)
    {
        WithTempDataRoot(root =>
        {
            var json = "{\"Theme\":\"Custom\",\"CustomAccentColor\":" + JsonSerializer.Serialize(accent)
                + ",\"CustomAccentGradientColor\":" + JsonSerializer.Serialize(gradientEnd)
                + ",\"CustomThemeBase\":" + JsonSerializer.Serialize(baseName) + "}";
            File.WriteAllText(Path.Combine(root, SettingsFileName), json);

            var loaded = SettingsStore.Load();

            Assert.Equal("Custom", loaded.Theme);
            Assert.Equal("#7C5CFF", loaded.CustomAccentColor);
            Assert.Equal("#FF6FB5", loaded.CustomAccentGradientColor);
            Assert.False(loaded.CustomAccentGradient);
            Assert.Equal("Dark", loaded.CustomThemeBase);
        });
    }

    [Fact]
    public void Load_NullCustomStrings_UseSafeDefaults()
    {
        WithTempDataRoot(root =>
        {
            File.WriteAllText(Path.Combine(root, SettingsFileName), """
                {
                  "Theme": "Custom",
                  "CustomAccentColor": null,
                  "CustomAccentGradientColor": null,
                  "CustomThemeBase": null,
                  "CustomAccentGradient": true
                }
                """);

            var loaded = SettingsStore.Load();

            Assert.Equal("Custom", loaded.Theme);
            Assert.Equal("#7C5CFF", loaded.CustomAccentColor);
            Assert.Equal("#FF6FB5", loaded.CustomAccentGradientColor);
            Assert.Equal("Dark", loaded.CustomThemeBase);
            Assert.True(loaded.CustomAccentGradient);
        });
    }

    [Fact]
    public void Save_NormalizesAndRoundTripsTheCustomTheme()
    {
        WithTempDataRoot(root =>
        {
            var settings = new AppSettings
            {
                Theme = "custom",
                CustomAccentColor = "33cc99",
                CustomAccentGradientColor = "#abc",
                CustomAccentGradient = true,
                CustomThemeBase = "light",
                MinimizeToTray = false,
            };

            SettingsStore.Save(settings);

            var json = File.ReadAllText(Path.Combine(root, SettingsFileName));
            using var document = JsonDocument.Parse(json);
            var rootElement = document.RootElement;
            Assert.Equal("Custom", rootElement.GetProperty("Theme").GetString());
            Assert.Equal("#33CC99", rootElement.GetProperty("CustomAccentColor").GetString());
            Assert.Equal("#AABBCC", rootElement.GetProperty("CustomAccentGradientColor").GetString());
            Assert.True(rootElement.GetProperty("CustomAccentGradient").GetBoolean());
            Assert.Equal("Light", rootElement.GetProperty("CustomThemeBase").GetString());
            Assert.False(rootElement.GetProperty("MinimizeToTray").GetBoolean());

            var loaded = SettingsStore.Load();
            Assert.Equal("Custom", loaded.Theme);
            Assert.Equal("#33CC99", loaded.CustomAccentColor);
            Assert.Equal("#AABBCC", loaded.CustomAccentGradientColor);
            Assert.True(loaded.CustomAccentGradient);
            Assert.Equal("Light", loaded.CustomThemeBase);
            Assert.False(loaded.MinimizeToTray);

            var palette = ThemeCatalog.Resolve(loaded);
            Assert.Equal("Custom", palette.Name);
            Assert.True(palette.HasAccentGradient);
            Assert.False(palette.IsDark);
        });
    }

    [Fact]
    public void Save_InvalidCustomValues_AreWrittenAsSafeDefaults()
    {
        WithTempDataRoot(root =>
        {
            var settings = new AppSettings
            {
                Theme = "Custom",
                CustomAccentColor = "nope",
                CustomAccentGradientColor = "",
                CustomThemeBase = "sepia",
            };

            SettingsStore.Save(settings);

            var loaded = SettingsStore.Load();
            Assert.Equal("#7C5CFF", loaded.CustomAccentColor);
            Assert.Equal("#FF6FB5", loaded.CustomAccentGradientColor);
            Assert.Equal("Dark", loaded.CustomThemeBase);
        });
    }

    private static void WithTempDataRoot(Action<string> test)
    {
        const string variable = "HEXVOICE_DATA_ROOT";
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-custom-theme-test-" + Guid.NewGuid().ToString("N"));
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
