using System.Drawing;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class ThemeColorTests
{
    [Theory]
    [InlineData("#7c5cff", "#7C5CFF")]
    [InlineData("7C5CFF", "#7C5CFF")]
    [InlineData("  #12ab34  ", "#12AB34")]
    [InlineData("#abc", "#AABBCC")]
    [InlineData("f00", "#FF0000")]
    [InlineData("0x00ff7f", "#00FF7F")]
    public void NormalizeHex_AcceptsCommonFormsAndCanonicalises(string input, string expected)
    {
        Assert.Equal(expected, ThemeColor.NormalizeHex(input));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("#12")]
    [InlineData("12345")]
    [InlineData("#1234567")]
    [InlineData("#GGGGGG")]
    [InlineData("red")]
    [InlineData("#12 34 56")]
    [InlineData("0x12345")]
    public void NormalizeHex_InvalidInput_FallsBackToTheSafeDefault(string? input)
    {
        Assert.Equal(ThemeColor.DefaultAccentHex, ThemeColor.NormalizeHex(input, ThemeColor.DefaultAccentHex));
    }

    [Fact]
    public void NormalizeHex_InvalidInput_UsesTheSuppliedFallback()
    {
        Assert.Equal("#FF6FB5", ThemeColor.NormalizeHex("nope", "#ff6fb5"));
    }

    [Fact]
    public void TryParseHex_ReadsExactRgbAndRejectsInvalidText()
    {
        Assert.True(ThemeColor.TryParseHex("#33cc99", out var color));
        Assert.Equal(0xFF33CC99u, (uint)color.ToArgb());
        Assert.Equal("#33CC99", ThemeColor.ToHex(color));

        Assert.False(ThemeColor.TryParseHex("#12345G", out var invalid));
        Assert.Equal(Color.Empty.ToArgb(), invalid.ToArgb());
    }

    [Fact]
    public void ParseHex_UsesTheFallbackWhenInvalid()
    {
        Assert.Equal("#FF6FB5", ThemeColor.ToHex(ThemeColor.ParseHex("oops", ThemeColor.DefaultGradientEndHex)));
        Assert.Equal("#33CC99", ThemeColor.ToHex(ThemeColor.ParseHex(" 33cc99 ")));
    }

    [Theory]
    [InlineData(0d, 1d, 1d, "#FF0000")]
    [InlineData(60d, 1d, 1d, "#FFFF00")]
    [InlineData(120d, 1d, 1d, "#00FF00")]
    [InlineData(180d, 1d, 1d, "#00FFFF")]
    [InlineData(240d, 1d, 1d, "#0000FF")]
    [InlineData(300d, 1d, 1d, "#FF00FF")]
    [InlineData(360d, 1d, 1d, "#FF0000")]
    [InlineData(-120d, 1d, 1d, "#0000FF")]
    [InlineData(0d, 0d, 1d, "#FFFFFF")]
    [InlineData(0d, 0d, 0d, "#000000")]
    [InlineData(0d, 1d, 0.5d, "#800000")]
    [InlineData(120d, 1d, 0.5d, "#008000")]
    [InlineData(0d, 0.5d, 1d, "#FF8080")]
    public void HsvToRgb_ConvertsKnownHues(double hue, double saturation, double value, string expectedHex)
    {
        Assert.Equal(expectedHex, ThemeColor.ToHex(ThemeColor.HsvToRgb(hue, saturation, value)));
    }

    [Theory]
    [InlineData("#FF0000")]
    [InlineData("#00FF00")]
    [InlineData("#0000FF")]
    [InlineData("#FFFF00")]
    [InlineData("#00FFFF")]
    [InlineData("#FF00FF")]
    [InlineData("#123456")]
    [InlineData("#ABCDEF")]
    [InlineData("#808080")]
    [InlineData("#000000")]
    [InlineData("#FFFFFF")]
    [InlineData("#7C5CFF")]
    [InlineData("#FF6FB5")]
    [InlineData("#33CC99")]
    public void RgbToHsv_ThenHsvToRgb_RoundTripsExactly(string hex)
    {
        var expected = ThemeColor.ParseHex(hex);
        ThemeColor.RgbToHsv(expected, out var hue, out var saturation, out var value);

        Assert.InRange(hue, 0d, 360d);
        Assert.InRange(saturation, 0d, 1d);
        Assert.InRange(value, 0d, 1d);
        Assert.Equal(hex, ThemeColor.ToHex(ThemeColor.HsvToRgb(hue, saturation, value)));
    }

    [Fact]
    public void ContrastRatio_MatchesWcagBounds()
    {
        Assert.Equal(0d, ThemeColor.Luminance(Color.Black), 6);
        Assert.Equal(1d, ThemeColor.Luminance(Color.White), 6);
        Assert.Equal(21d, ThemeColor.ContrastRatio(Color.Black, Color.White), 3);
        Assert.Equal(1d, ThemeColor.ContrastRatio(ThemeColor.ParseHex("#33CC99"), ThemeColor.ParseHex("#33CC99")), 6);
        Assert.Equal(ThemeColor.ContrastRatio(Color.White, Color.Black), ThemeColor.ContrastRatio(Color.Black, Color.White), 6);
    }

    [Fact]
    public void ChooseInk_PicksTheInkWithTheHigherContrast()
    {
        Assert.Equal(Color.White.ToArgb(), ThemeColor.ChooseInk(Color.Black).ToArgb());
        Assert.Equal(ThemeColor.DarkInk.ToArgb(), ThemeColor.ChooseInk(Color.White).ToArgb());
        Assert.Equal(ThemeColor.DarkInk.ToArgb(), ThemeColor.ChooseInk(Color.FromArgb(255, 255, 224, 0)).ToArgb());
        Assert.Equal(Color.White.ToArgb(), ThemeColor.ChooseInk(Color.FromArgb(255, 11, 20, 60)).ToArgb());
        // Across a whole gradient the ink must read on both ends, not just one.
        var pink = Color.FromArgb(255, 255, 93, 143);
        var orange = Color.FromArgb(255, 255, 184, 108);
        var ink = ThemeColor.ChooseInk(pink, orange);
        Assert.Equal(ThemeColor.DarkInk.ToArgb(), ink.ToArgb());
        Assert.True(ThemeColor.ContrastRatio(ink, pink) >= 4.5);
        Assert.True(ThemeColor.ContrastRatio(ink, orange) >= 4.5);
    }

    [Fact]
    public void EnsureContrast_LeavesReadableColoursUntouched_AndMovesUnreadableOnes()
    {
        var darkSurface = ThemeColor.ParseHex("#18191D");
        var readable = ThemeColor.ParseHex("#7FAEFF");
        Assert.Equal(readable.ToArgb(), ThemeColor.EnsureContrast(readable, darkSurface, 4.5).ToArgb());

        var tooDark = ThemeColor.ParseHex("#101010");
        var lifted = ThemeColor.EnsureContrast(tooDark, darkSurface, 4.5);
        Assert.NotEqual(tooDark.ToArgb(), lifted.ToArgb());
        Assert.True(ThemeColor.ContrastRatio(lifted, darkSurface) >= 4.5);

        var tooLight = ThemeColor.ParseHex("#FFFDE7");
        var dropped = ThemeColor.EnsureContrast(tooLight, Color.White, 4.5);
        Assert.NotEqual(tooLight.ToArgb(), dropped.ToArgb());
        Assert.True(ThemeColor.ContrastRatio(dropped, Color.White) >= 4.5);
    }

    [Fact]
    public void MaxSafeBlendAmount_CapsTintsBeforeTextLosesContrast()
    {
        var from = ThemeColor.ParseHex("#151A24");
        var text = ThemeColor.ParseHex("#A4A8B2");
        var amount = ThemeColor.MaxSafeBlendAmount(from, Color.White, 0.5, text, 4.5);
        Assert.InRange(amount, 0d, 0.5);
        Assert.True(amount < 0.5);
        Assert.True(ThemeColor.ContrastRatio(ThemeColor.Blend(from, Color.White, amount), text) >= 4.5);

        var safe = ThemeColor.MaxSafeBlendAmount(from, ThemeColor.ParseHex("#7C5CFF"), 0.12, text, 4.5);
        Assert.Equal(0.12, safe, 6);
    }
}

public class CustomThemePaletteTests
{
    public static IEnumerable<object[]> AccentSamples()
    {
        foreach (var accent in new[] { "#7C5CFF", "#33CC99", "#FF5D8F", "#FFD400", "#101010", "#FFFFFF", "#00E5FF", "#123456" })
        foreach (var lightBase in new[] { false, true })
            yield return new object[] { accent, lightBase };
    }

    private static void AssertContrast(Color foreground, Color background, double minimum, string what)
    {
        var ratio = ThemeColor.ContrastRatio(foreground, background);
        Assert.True(ratio >= minimum - 0.005, what + ": contrast " + ratio.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " < " + minimum.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void ExistingNamedThemes_KeepTheirColoursAndHaveNoGradient()
    {
        var dark = ThemeCatalog.Resolve("Dark", false);
        Assert.Equal("#7FAEFF", ThemeColor.ToHex(dark.Accent));
        Assert.Equal("#94BCFF", ThemeColor.ToHex(dark.AccentHover));
        Assert.Equal("#6B9CF5", ThemeColor.ToHex(dark.AccentPressed));
        Assert.Equal("#0B1424", ThemeColor.ToHex(dark.AccentText));

        var light = ThemeCatalog.Resolve("Light", false);
        Assert.Equal("#2F66E0", ThemeColor.ToHex(light.Accent));
        Assert.Equal("#295CD0", ThemeColor.ToHex(light.AccentHover));
        Assert.Equal("#234EB8", ThemeColor.ToHex(light.AccentPressed));
        Assert.Equal("#FFFFFF", ThemeColor.ToHex(light.AccentText));

        Assert.Equal("#74B6FF", ThemeColor.ToHex(ThemeCatalog.Resolve("Midnight", false).Accent));
        Assert.Equal("#4ED7CB", ThemeColor.ToHex(ThemeCatalog.Resolve("Ocean", false).Accent));
        Assert.Equal("#86D07B", ThemeColor.ToHex(ThemeCatalog.Resolve("Forest", false).Accent));
        Assert.Equal("#F58BBC", ThemeColor.ToHex(ThemeCatalog.Resolve("Blossom", false).Accent));

        foreach (var name in new[] { "Light", "Dark", "Midnight", "Ocean", "Forest", "Blossom" })
        {
            var palette = ThemeCatalog.Resolve(name, systemPrefersDark: false);
            Assert.Equal(name, palette.Name);
            Assert.False(palette.HasAccentGradient);
        }
    }

    [Fact]
    public void DefaultCustomPalette_IsTheDarkBaseWithAPurpleAccent()
    {
        var palette = ThemeCatalog.Resolve("Custom", systemPrefersDark: false);
        Assert.Equal("Custom", palette.Name);
        Assert.True(palette.IsDark);
        Assert.Equal("#0E0F12", ThemeColor.ToHex(palette.WindowBackground));
        Assert.Equal("#18191D", ThemeColor.ToHex(palette.CardBackground));
        Assert.Equal("#F3F4F6", ThemeColor.ToHex(palette.TextPrimary));
        Assert.False(palette.HasAccentGradient);

        ThemeColor.RgbToHsv(palette.Accent, out var hue, out var saturation, out var value);
        Assert.InRange(hue, 240d, 270d);
        Assert.True(saturation > 0.5);
        Assert.True(value > 0.5);
        AssertContrast(palette.Accent, palette.CardBackground, 4.5, "default accent on card");
        AssertContrast(palette.Accent, palette.WindowBackground, 4.5, "default accent on window");
    }

    [Fact]
    public void CustomBase_SelectionSwitchesTheUnderlyingSurfaces()
    {
        var dark = ThemeCatalog.BuildCustomPalette("#33CC99", "#FF7A59", useGradient: false, lightBase: false);
        var light = ThemeCatalog.BuildCustomPalette("#33CC99", "#FF7A59", useGradient: false, lightBase: true);

        Assert.True(dark.IsDark);
        Assert.False(light.IsDark);
        Assert.Equal("#0E0F12", ThemeColor.ToHex(dark.WindowBackground));
        Assert.Equal("#F4F5F7", ThemeColor.ToHex(light.WindowBackground));
        Assert.Equal("#F3F4F6", ThemeColor.ToHex(dark.TextPrimary));
        Assert.Equal("#17181B", ThemeColor.ToHex(light.TextPrimary));
        Assert.Equal("#5CD69E", ThemeColor.ToHex(dark.Success));
        Assert.Equal("#157F55", ThemeColor.ToHex(light.Success));
        Assert.Equal(dark.Accent.ToArgb(), dark.AccentGradient.ToArgb());
        Assert.Equal("Custom", dark.Name);
        Assert.Equal("Custom", light.Name);
    }

    [Theory]
    [MemberData(nameof(AccentSamples))]
    public void DerivedPalette_KeepsAccentAndTextReadable(string accentHex, bool lightBase)
    {
        var palette = ThemeCatalog.BuildCustomPalette(accentHex, "#FF7A59", useGradient: false, lightBase: lightBase);
        var expectedDark = !lightBase;
        Assert.Equal(expectedDark, palette.IsDark);
        Assert.Equal(lightBase ? "#17181B" : "#F3F4F6", ThemeColor.ToHex(palette.TextPrimary));

        AssertContrast(palette.Accent, palette.CardBackground, 4.5, "accent on card");
        AssertContrast(palette.Accent, palette.WindowBackground, 4.5, "accent on window");
        // The hero copy is bold; the accent-tagged hint is held to the AA-large 3:1 floor on the tinted hero.
        AssertContrast(palette.Accent, palette.HeroBackground, 3.0, "accent on hero");
        Assert.True(palette.AccentText.ToArgb() == Color.White.ToArgb() || palette.AccentText.ToArgb() == ThemeColor.DarkInk.ToArgb());
        AssertContrast(palette.AccentText, palette.Accent, 4.5, "button ink on accent");
        AssertContrast(palette.AccentHover, palette.CardBackground, 4.5, "hover accent on card");
        AssertContrast(palette.AccentPressed, palette.CardBackground, 4.5, "pressed accent on card");
        AssertContrast(palette.AccentHover, palette.AccentText, 4.5, "button ink on hover accent");
        AssertContrast(palette.AccentPressed, palette.AccentText, 4.5, "button ink on pressed accent");

        AssertContrast(palette.TextPrimary, palette.CardBackground, 4.5, "primary text on card");
        AssertContrast(palette.TextSecondary, palette.CardBackground, 4.5, "secondary text on card");
        AssertContrast(palette.TextPrimary, palette.HoverBackground, 4.5, "primary text on hover");
        AssertContrast(palette.TextSecondary, palette.HoverBackground, 4.5, "secondary text on hover");
        AssertContrast(palette.TextPrimary, palette.SelectedBackground, 4.5, "primary text on selected");
        AssertContrast(palette.TextSecondary, palette.SelectedBackground, 4.5, "secondary text on selected");
        AssertContrast(palette.TextSecondary, palette.HeroBackground, 4.5, "secondary text on hero");
        AssertContrast(palette.TextSecondary, palette.SidebarBackground, 4.5, "secondary text on sidebar");
        AssertContrast(palette.SecondaryButtonText, palette.SecondaryButtonBackground, 4.5, "secondary button text");
        AssertContrast(palette.SecondaryButtonText, palette.SecondaryButtonHover, 4.5, "secondary button hover text");
        AssertContrast(palette.TextPrimary, palette.HeroBackground, 4.5, "primary text on hero");
    }

    [Fact]
    public void SingleColourMode_IsSolid_AndGradientMode_UsesTheSecondColour()
    {
        var solid = ThemeCatalog.BuildCustomPalette("#33CC99", "#FF7A59", useGradient: false, lightBase: false);
        Assert.False(solid.HasAccentGradient);
        Assert.Equal("#33CC99", ThemeColor.ToHex(solid.Accent));
        Assert.Equal(solid.Accent.ToArgb(), solid.AccentGradient.ToArgb());
        Assert.Equal(solid.AccentHover.ToArgb(), solid.AccentGradientHover.ToArgb());
        Assert.Equal(solid.AccentPressed.ToArgb(), solid.AccentGradientPressed.ToArgb());

        var gradient = ThemeCatalog.BuildCustomPalette("#33CC99", "#FF7A59", useGradient: true, lightBase: false);
        Assert.True(gradient.HasAccentGradient);
        Assert.Equal("#33CC99", ThemeColor.ToHex(gradient.Accent));
        Assert.Equal("#FF7A59", ThemeColor.ToHex(gradient.AccentGradient));
        Assert.NotEqual(gradient.Accent.ToArgb(), gradient.AccentGradient.ToArgb());
        Assert.NotEqual(gradient.AccentGradient.ToArgb(), gradient.AccentGradientHover.ToArgb());
        Assert.NotEqual(gradient.AccentGradient.ToArgb(), gradient.AccentGradientPressed.ToArgb());
        AssertContrast(gradient.AccentText, gradient.Accent, 4.5, "button ink on gradient start");
        AssertContrast(gradient.AccentText, gradient.AccentGradient, 4.5, "button ink on gradient end");
        AssertContrast(gradient.AccentText, gradient.AccentGradientHover, 4.5, "button ink on gradient hover");
        AssertContrast(gradient.AccentText, gradient.AccentGradientPressed, 4.5, "button ink on gradient pressed");
        // The derived border/hero tints take the blended accent, so gradient mode reaches beyond the button fill.
        Assert.NotEqual(solid.HeroBorder.ToArgb(), gradient.HeroBorder.ToArgb());
        Assert.NotEqual(solid.CardBorder.ToArgb(), gradient.CardBorder.ToArgb());
    }

    [Fact]
    public void DarkBase_WithAVeryDarkAccent_LightensItForReadability()
    {
        var palette = ThemeCatalog.BuildCustomPalette("#101010", "#FF7A59", useGradient: false, lightBase: false);
        Assert.NotEqual("#101010", ThemeColor.ToHex(palette.Accent));
        AssertContrast(palette.Accent, palette.CardBackground, 4.5, "lifted accent on card");
        AssertContrast(palette.Accent, palette.WindowBackground, 4.5, "lifted accent on window");
        AssertContrast(palette.AccentText, palette.Accent, 4.5, "button ink on lifted accent");
    }

    [Fact]
    public void LightBase_WithAVeryLightAccent_DarkensItForReadability()
    {
        var palette = ThemeCatalog.BuildCustomPalette("#FFFDE7", "#FFB300", useGradient: false, lightBase: true);
        Assert.NotEqual("#FFFDE7", ThemeColor.ToHex(palette.Accent));
        AssertContrast(palette.Accent, palette.CardBackground, 4.5, "darkened accent on card");
        AssertContrast(palette.Accent, palette.WindowBackground, 4.5, "darkened accent on window");
        AssertContrast(palette.AccentText, palette.Accent, 4.5, "button ink on darkened accent");
    }

    [Fact]
    public void GradientMode_AdjustsAnEndColourThatWouldBreakButtonText()
    {
        var palette = ThemeCatalog.BuildCustomPalette("#7C5CFF", "#222222", useGradient: true, lightBase: false);
        Assert.True(palette.HasAccentGradient);
        Assert.NotEqual("#222222", ThemeColor.ToHex(palette.AccentGradient));
        Assert.NotEqual(palette.Accent.ToArgb(), palette.AccentGradient.ToArgb());
        AssertContrast(palette.AccentText, palette.Accent, 4.5, "button ink on accent");
        AssertContrast(palette.AccentText, palette.AccentGradient, 4.5, "button ink on adjusted gradient end");
    }

    [Theory]
    [InlineData("Light", "Light")]
    [InlineData("light", "Light")]
    [InlineData("  LIGHT  ", "Light")]
    [InlineData("Dark", "Dark")]
    [InlineData("system", "Dark")]
    [InlineData("", "Dark")]
    [InlineData(null, "Dark")]
    public void NormalizeCustomBase_AcceptsLightOrFallsBackToDark(string? input, string expected)
    {
        Assert.Equal(expected, ThemeCatalog.NormalizeCustomBase(input));
    }

    [Fact]
    public void ResolveSettings_UsesStoredCustomAccentGradientAndBase()
    {
        var darkSettings = new AppSettings
        {
            Theme = "Custom",
            CustomAccentColor = "#33CC99",
            CustomAccentGradientColor = "#FF7A59",
            CustomAccentGradient = true,
            CustomThemeBase = "Dark",
        };
        var dark = ThemeCatalog.Resolve(darkSettings);
        Assert.Equal("Custom", dark.Name);
        Assert.True(dark.IsDark);
        Assert.True(dark.HasAccentGradient);
        Assert.Equal("#33CC99", ThemeColor.ToHex(dark.Accent));
        Assert.Equal("#FF7A59", ThemeColor.ToHex(dark.AccentGradient));

        var lightSettings = new AppSettings
        {
            Theme = "Custom",
            CustomAccentColor = "#0F7B5C",
            CustomAccentGradientColor = "#8A2BE2",
            CustomAccentGradient = true,
            CustomThemeBase = "Light",
        };
        var light = ThemeCatalog.Resolve(lightSettings);
        Assert.Equal("Custom", light.Name);
        Assert.False(light.IsDark);
        Assert.True(light.HasAccentGradient);
        Assert.Equal("#0F7B5C", ThemeColor.ToHex(light.Accent));
        Assert.Equal("#8A2BE2", ThemeColor.ToHex(light.AccentGradient));
        Assert.Equal("#FFFFFF", ThemeColor.ToHex(light.AccentText));
    }

    [Fact]
    public void ResolveSettings_NonCustomTheme_KeepsTheNamedPalette()
    {
        var settings = new AppSettings
        {
            Theme = "Ocean",
            CustomAccentColor = "#33CC99",
            CustomAccentGradient = true,
            CustomThemeBase = "Light",
        };
        var palette = ThemeCatalog.Resolve(settings);
        Assert.Equal("Ocean", palette.Name);
        Assert.Equal("#4ED7CB", ThemeColor.ToHex(palette.Accent));
        Assert.True(palette.IsDark);
    }
}
