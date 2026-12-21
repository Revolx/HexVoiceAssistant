using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// Pure tests for the disabled gradient-swatch grey: the colour must lose all hue while keeping its luminance and
/// alpha, so the second swatch is unmistakably 'off' rather than a dimmed version of its colour.
/// </summary>
public class ColorSwatchButtonTests
{
    [Theory]
    [InlineData(255, 111, 181)]
    [InlineData(255, 122, 89)]
    [InlineData(124, 92, 255)]
    [InlineData(51, 204, 153)]
    public void NeutralGrey_RemovesHueAndKeepsLuminance(int r, int g, int b)
    {
        var grey = ColorSwatchButton.NeutralGrey(Color.FromArgb(255, r, g, b));

        Assert.Equal(grey.R, grey.G);
        Assert.Equal(grey.G, grey.B);
        Assert.Equal(255, grey.A);
        var expected = (int)Math.Round((0.299 * r) + (0.587 * g) + (0.114 * b));
        Assert.InRange(grey.R, expected - 1, expected + 1);
    }

    [Fact]
    public void NeutralGrey_DistinguishesGreyedSwatchFromTheEnabledColour()
    {
        var enabled = Color.FromArgb(255, 255, 111, 181);
        var grey = ColorSwatchButton.NeutralGrey(enabled);

        // Enabled swatch has a 144-point red/blue hue spread; the disabled one has none at all.
        Assert.True(Math.Abs(enabled.R - enabled.B) > 60);
        Assert.Equal(0, Math.Abs(grey.R - grey.B));
        Assert.NotEqual(enabled, grey);
    }

    [Fact]
    public void GradientOffDescription_TellsTheUserHowToEnableTheSecondColour()
    {
        Assert.Contains("Gradient is off", ColorSwatchButton.GradientOffDescription);
        Assert.Contains("Gradient (two colours)", ColorSwatchButton.GradientOffDescription);
        Assert.Contains("second colour", ColorSwatchButton.GradientOffDescription);
    }

    [Fact]
    public void NeutralGrey_KeepsAlphaAndHandlesExtremes()
    {
        var translucent = ColorSwatchButton.NeutralGrey(Color.FromArgb(128, 10, 200, 30));
        Assert.Equal(128, translucent.A);
        Assert.Equal(translucent.R, translucent.G);
        Assert.Equal(translucent.G, translucent.B);
        Assert.Equal(0, ColorSwatchButton.NeutralGrey(Color.Black).R);
        Assert.Equal(255, ColorSwatchButton.NeutralGrey(Color.White).R);
    }
}
