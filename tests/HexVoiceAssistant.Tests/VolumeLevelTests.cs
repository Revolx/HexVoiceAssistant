using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class VolumeLevelTests
{
    [Theory]
    [InlineData(-60, -60, 0.0)]
    [InlineData(-55, -45, 0.0)]
    [InlineData(-30, -20, 0.5)]
    [InlineData(-12, -6, 0.86)]
    [InlineData(-1, 0, 1.0)]
    public void NormalizeLevel_MapsDecibelsToUnitRange(double rms, double peak, double expected)
    {
        Assert.Equal(expected, HandsFreeRunner.NormalizeLevel(rms, peak), 2);
    }

    [Theory]
    [InlineData(double.NaN, -10)]
    [InlineData(-10, double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity, -10)]
    public void NormalizeLevel_NonFiniteInputs_ReturnZero(double rms, double peak)
    {
        Assert.Equal(0d, HandsFreeRunner.NormalizeLevel(rms, peak));
    }
}
