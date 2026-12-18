using System.Drawing;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class ThemeCatalogTests
{
    [Fact]
    public void Themes_IncludeSystemAndTheNamedPalettes()
    {
        Assert.Equal(
            new[] { "System", "Light", "Dark", "Midnight", "Ocean", "Forest", "Blossom" },
            ThemeCatalog.Themes.Select(theme => theme.Name).ToArray());
        Assert.Equal(7, ThemeCatalog.Themes.Count);
        Assert.Single(ThemeCatalog.Themes, theme => theme.IsSystem);
    }

    [Theory]
    [InlineData("Ocean", "Ocean")]
    [InlineData("ocean", "Ocean")]
    [InlineData("  MIDNIGHT  ", "Midnight")]
    [InlineData("Dark", "Dark")]
    [InlineData("System", "System")]
    [InlineData("not-a-theme", "System")]
    [InlineData(null, "System")]
    public void NormalizeName_AcceptsKnownThemesAndFallsBackSafely(string? input, string expected)
    {
        Assert.Equal(expected, ThemeCatalog.NormalizeName(input));
    }

    [Fact]
    public void Resolve_SystemThemeFollowsWindowsPreference()
    {
        var light = ThemeCatalog.Resolve("System", systemPrefersDark: false);
        var dark = ThemeCatalog.Resolve("System", systemPrefersDark: true);

        Assert.Equal("Light", light.Name);
        Assert.False(light.IsDark);
        Assert.Equal("Dark", dark.Name);
        Assert.True(dark.IsDark);
    }

    [Fact]
    public void Resolve_NamedThemesIgnoreTheWindowsPreference()
    {
        foreach (var name in new[] { "Light", "Dark", "Midnight", "Ocean", "Forest", "Blossom" })
        {
            var lightPreference = ThemeCatalog.Resolve(name, systemPrefersDark: false);
            var darkPreference = ThemeCatalog.Resolve(name, systemPrefersDark: true);
            Assert.Equal(name, lightPreference.Name);
            Assert.Same(lightPreference, darkPreference);
        }
    }

    [Fact]
    public void EveryPalette_HasDistinctCoreColors()
    {
        foreach (var theme in ThemeCatalog.Themes.Where(theme => !theme.IsSystem))
        {
            var palette = ThemeCatalog.Resolve(theme.Name, systemPrefersDark: false);
            Assert.NotEqual(palette.WindowBackground, palette.CardBackground);
            Assert.NotEqual(palette.TextPrimary, palette.TextSecondary);
            Assert.NotEqual(palette.Accent, palette.AccentHover);
            Assert.NotEqual(Color.Transparent, palette.WindowBackground);
        }
    }

    [Theory]
    [InlineData("Light", false)]
    [InlineData("Dark", true)]
    [InlineData("Midnight", true)]
    [InlineData("Ocean", true)]
    [InlineData("Forest", true)]
    [InlineData("Blossom", true)]
    public void NamedThemes_ReportExpectedDarkness(string name, bool expectedDark)
    {
        Assert.Equal(expectedDark, ThemeCatalog.Resolve(name, systemPrefersDark: false).IsDark);
    }
}
