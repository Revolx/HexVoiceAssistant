using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.46: Custom colour appearance is a Pro feature. These tests pin the pure tier rules used by ApplyTheme/UI: free
/// keeps every built-in theme, a saved Custom choice falls back to its built-in base without mutating any saved value,
/// and the exact Custom palette returns as soon as Pro is unlocked (and again if Pro lapses).
/// </summary>
public class CustomThemeProGateTests
{
    private const string SavedAccent = "#33CC99";
    private const string SavedGradientEnd = "#FF7A59";

    private static AppSettings SavedCustom(string baseName = "Dark", bool gradient = true) => new()
    {
        Theme = "Custom",
        CustomAccentColor = SavedAccent,
        CustomAccentGradientColor = SavedGradientEnd,
        CustomAccentGradient = gradient,
        CustomThemeBase = baseName,
    };

    private static readonly string[] BuiltIns = { "System", "Light", "Dark", "Midnight", "Ocean", "Forest", "Blossom" };

    [Fact]
    public void AllSevenBuiltInThemes_StayAvailableOnFreeAndPro_OnlyCustomIsPro()
    {
        foreach (var name in BuiltIns)
        {
            Assert.True(ThemeCatalog.IsThemeAvailable(name, isPro: false), name + " must stay free");
            Assert.True(ThemeCatalog.IsThemeAvailable(name, isPro: true), name);
        }
        Assert.False(ThemeCatalog.IsThemeAvailable("Custom", isPro: false));
        Assert.False(ThemeCatalog.IsThemeAvailable("  custom ", isPro: false));
        Assert.True(ThemeCatalog.IsThemeAvailable("Custom", isPro: true));
        Assert.True(ThemeCatalog.IsThemeAvailable("  custom ", isPro: true));
    }

    [Fact]
    public void EveryBuiltIn_ResolvesIdenticallyForFreeAndPro()
    {
        foreach (var name in BuiltIns)
        {
            var settings = new AppSettings { Theme = name };
            var free = ThemeCatalog.ResolveForTier(settings, isPro: false);
            var pro = ThemeCatalog.ResolveForTier(settings, isPro: true);
            var raw = ThemeCatalog.Resolve(settings);
            Assert.Equal(raw.Name, free.Name);
            Assert.Equal(raw.Name, pro.Name);
            Assert.Equal(raw.WindowBackground.ToArgb(), free.WindowBackground.ToArgb());
            Assert.Equal(raw.Accent.ToArgb(), pro.Accent.ToArgb());
            Assert.Equal(name, settings.Theme);
        }
    }

    [Theory]
    [InlineData("Dark", "Dark", true)]
    [InlineData("Light", "Light", false)]
    public void SavedCustomOnFree_ShowsTheBuiltInBaseFallback_NotTheCustomPalette(string savedBase, string expectedFallback, bool expectedDark)
    {
        var settings = SavedCustom(savedBase);
        var fallback = ThemeCatalog.ResolveForTier(settings, isPro: false);
        var rawCustom = ThemeCatalog.Resolve(settings);
        Assert.Equal(expectedFallback, fallback.Name);
        Assert.Equal(expectedDark, fallback.IsDark);
        Assert.False(fallback.HasAccentGradient);
        // The fallback is a real built-in palette, not the saved custom accent.
        Assert.Equal(ThemeCatalog.Resolve(expectedFallback, systemPrefersDark: false).Accent.ToArgb(), fallback.Accent.ToArgb());
        Assert.NotEqual(rawCustom.Accent.ToArgb(), fallback.Accent.ToArgb());
    }

    [Fact]
    public void SavedCustomOnFree_DoesNotMutateSavedValues_AndRestoresExactlyOnPro()
    {
        var settings = SavedCustom("Dark");
        var before = (settings.Theme, settings.CustomAccentColor, settings.CustomAccentGradientColor, settings.CustomAccentGradient, settings.CustomThemeBase);
        var requested = ThemeCatalog.Resolve(settings);

        // Free: fallback to Dark, repeated calls stay stable and never rewrite settings.
        for (var i = 0; i < 3; i++)
        {
            var fallback = ThemeCatalog.ResolveForTier(settings, isPro: false);
            Assert.Equal("Dark", fallback.Name);
            Assert.Equal("Custom", settings.Theme);
            Assert.Equal(before, (settings.Theme, settings.CustomAccentColor, settings.CustomAccentGradientColor, settings.CustomAccentGradient, settings.CustomThemeBase));
        }

        // Pro returns: the exact saved Custom palette is back (same accent, gradient, surfaces, name).
        var restored = ThemeCatalog.ResolveForTier(settings, isPro: true);
        Assert.Equal("Custom", restored.Name);
        Assert.True(restored.HasAccentGradient);
        Assert.Equal(requested.Accent.ToArgb(), restored.Accent.ToArgb());
        Assert.Equal(requested.AccentGradient.ToArgb(), restored.AccentGradient.ToArgb());
        Assert.Equal(requested.WindowBackground.ToArgb(), restored.WindowBackground.ToArgb());
        Assert.Equal(SavedAccent, settings.CustomAccentColor);
        Assert.Equal(SavedGradientEnd, settings.CustomAccentGradientColor);
        Assert.True(settings.CustomAccentGradient);
        Assert.Equal("Dark", settings.CustomThemeBase);

        // Pro lapses again: back to the same built-in fallback, still without touching the saved values.
        Assert.Equal("Dark", ThemeCatalog.ResolveForTier(settings, isPro: false).Name);
        Assert.Equal("Custom", settings.Theme);
        Assert.Equal(SavedAccent, settings.CustomAccentColor);
    }

    [Fact]
    public void SavedLightBaseCustomOnFree_FallsBackToLight_AndRestoresLightCustomOnPro()
    {
        var settings = SavedCustom("Light", gradient: false);
        var fallback = ThemeCatalog.ResolveForTier(settings, isPro: false);
        Assert.Equal("Light", fallback.Name);
        Assert.False(fallback.IsDark);
        var restored = ThemeCatalog.ResolveForTier(settings, isPro: true);
        Assert.Equal("Custom", restored.Name);
        Assert.False(restored.IsDark);
        Assert.False(restored.HasAccentGradient);
    }

    [Fact]
    public void EffectiveThemeName_AndFallback_AreTheSingleSourceOfTruthForApplyThemeAndUi()
    {
        Assert.Equal("Dark", ThemeCatalog.FallbackThemeName(SavedCustom("Dark")));
        Assert.Equal("Light", ThemeCatalog.FallbackThemeName(SavedCustom("Light")));
        Assert.Equal("Dark", ThemeCatalog.FallbackThemeName(null));
        Assert.Equal("Dark", ThemeCatalog.FallbackThemeName(new AppSettings { CustomThemeBase = "nonsense" }));

        var custom = SavedCustom("Light");
        Assert.Equal("Light", ThemeCatalog.EffectiveThemeName(custom, isPro: false));
        Assert.Equal("Custom", ThemeCatalog.EffectiveThemeName(custom, isPro: true));
        var dark = new AppSettings { Theme = "Dark", CustomThemeBase = "Light" };
        Assert.Equal("Dark", ThemeCatalog.EffectiveThemeName(dark, isPro: false));
        Assert.Equal("Dark", ThemeCatalog.EffectiveThemeName(dark, isPro: true));
        Assert.Equal("System", ThemeCatalog.EffectiveThemeName(new AppSettings { Theme = "System" }, isPro: false));
    }

    [Fact]
    public void BuiltInThemeWithSavedCustomColours_StillResolvesBuiltInForFreeAndPro()
    {
        var settings = SavedCustom();
        settings.Theme = "Ocean";
        Assert.Equal("Ocean", ThemeCatalog.ResolveForTier(settings, isPro: false).Name);
        Assert.Equal("Ocean", ThemeCatalog.ResolveForTier(settings, isPro: true).Name);
        // The saved colour fields are still there for whenever the user picks Custom with Pro.
        Assert.Equal(SavedAccent, settings.CustomAccentColor);
        Assert.Equal(SavedGradientEnd, settings.CustomAccentGradientColor);
    }

    [Fact]
    public void ProPolicyCopy_NamesCustomColoursAsPro_AndPointsToTheProPage()
    {
        Assert.Equal("custom colour themes", ProFeaturePolicy.CustomThemeFeatureLabel);
        Assert.Equal("Custom colours are a Pro feature. Unlock Pro or redeem a Pro code on the Pro page.", ProFeaturePolicy.CustomThemeCardNote);
        Assert.Equal("That's a Pro feature: custom colour themes. Unlock Pro on the Pro page, or redeem a Pro code there.", ProFeaturePolicy.CustomThemeGateMessage);
        Assert.Contains("require Pro", ProFeaturePolicy.CustomThemeGateLog);
        Assert.DoesNotContain("PRO_GATE", ProFeaturePolicy.CustomThemeGateLog);
    }

    [Fact]
    public void ThemeCatalog_StillAdvertisesAllEightThemes_CustomRemainsTheOnlyCustomTile()
    {
        Assert.Equal(8, ThemeCatalog.Themes.Count);
        Assert.Single(ThemeCatalog.Themes, theme => theme.IsCustom);
        Assert.Equal("Custom", ThemeCatalog.Themes.Single(theme => theme.IsCustom).Name);
        Assert.Equal(7, ThemeCatalog.Themes.Count(theme => !theme.IsCustom));
    }
}
