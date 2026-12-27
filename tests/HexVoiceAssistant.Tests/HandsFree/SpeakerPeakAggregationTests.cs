using System.Runtime.InteropServices;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.54 pure tests for the speaker guard's active-render-endpoint aggregation and default-endpoint fallback
/// (<see cref="SpeakerPeakAggregation"/>). Every reading is faked; no test here touches real audio.
/// </summary>
public class SpeakerPeakAggregationTests
{
    private static bool TryRead(double?[]? activePeaks, Func<double?> readDefault, out double peak) =>
        SpeakerPeakAggregation.TryReadPeak(activePeaks, readDefault, out peak);

    [Fact]
    public void MaxReadablePeak_TakesTheLoudestEndpoint_NotTheDefaultOrTheAverage()
    {
        Assert.Equal(0.40, SpeakerPeakAggregation.MaxReadablePeak(new double?[] { 0.05, 0.40, 0.12 }));
    }

    [Fact]
    public void MaxReadablePeak_IgnoresMissingAndNonFiniteReadings()
    {
        Assert.Equal(0.30, SpeakerPeakAggregation.MaxReadablePeak(new double?[] { null, double.NaN, 0.30, double.PositiveInfinity, double.NegativeInfinity, 0.10 }));
        Assert.Equal(0.0, SpeakerPeakAggregation.MaxReadablePeak(new double?[] { 0.0, null }));
        Assert.Null(SpeakerPeakAggregation.MaxReadablePeak(new double?[] { null, double.NaN, double.PositiveInfinity, double.NegativeInfinity }));
        Assert.Null(SpeakerPeakAggregation.MaxReadablePeak(Array.Empty<double?>()));
    }

    [Fact]
    public void ActiveEndpoints_MaxWins_EvenWhenTheDefaultEndpointIsSilent()
    {
        var fallbackCalls = 0;
        var ok = TryRead(
            new double?[] { 0.0, 0.45, 0.08 },
            () => { fallbackCalls++; return 0.99; },
            out var peak);

        Assert.True(ok);
        Assert.Equal(0.45, peak);
        Assert.Equal(0, fallbackCalls);
    }

    [Fact]
    public void AllActiveEndpointsSilent_IsStillASuccessfulRead_AndDoesNotUseFallback()
    {
        var fallbackCalls = 0;
        var ok = TryRead(
            new double?[] { 0.0, 0.0 },
            () => { fallbackCalls++; return 0.9; },
            out var peak);

        Assert.True(ok);
        Assert.Equal(0.0, peak);
        Assert.Equal(0, fallbackCalls);
    }

    [Fact]
    public void EndpointWithoutAMeter_IsIgnored_WhileOtherEndpointsStillCount()
    {
        var fallbackCalls = 0;
        var ok = TryRead(
            new double?[] { null, 0.03, 0.21 },
            () => { fallbackCalls++; return 0.99; },
            out var peak);

        Assert.True(ok);
        Assert.Equal(0.21, peak);
        Assert.Equal(0, fallbackCalls);
    }

    [Fact]
    public void EndpointReaderThatThrows_CountsAsNoMeter_AndOtherEndpointsStillCount()
    {
        var readings = SpeakerPeakAggregation.ReadEndpointPeaks(
            endpointCount: 3,
            readEndpointPeak: index => index switch
            {
                0 => throw new COMException("endpoint activation failed"),
                1 => 0.07,
                _ => throw new InvalidOperationException("no meter on this endpoint"),
            });
        Assert.Equal(new double?[] { null, 0.07, null }, readings);

        var fallbackCalls = 0;
        var ok = SpeakerPeakAggregation.TryReadPeak(
            readings,
            () => { fallbackCalls++; return 0.99; },
            out var peak);

        Assert.True(ok);
        Assert.Equal(0.07, peak);
        Assert.Equal(0, fallbackCalls);
    }

    [Fact]
    public void ReadEndpointPeaks_CollectsEveryReading_AndStoresNullForAThrowingReader()
    {
        var seen = new List<int>();
        var readings = SpeakerPeakAggregation.ReadEndpointPeaks(
            endpointCount: 4,
            readEndpointPeak: index =>
            {
                seen.Add(index);
                return index switch
                {
                    0 => throw new COMException("no meter"),
                    1 => null,
                    2 => 0.0,
                    _ => 0.31,
                };
            });

        Assert.Equal(new double?[] { null, null, 0.0, 0.31 }, readings);
        Assert.Equal(new[] { 0, 1, 2, 3 }, seen);
        Assert.Empty(SpeakerPeakAggregation.ReadEndpointPeaks(endpointCount: 0, readEndpointPeak: _ => throw new InvalidOperationException("must not be called")));
        Assert.Empty(SpeakerPeakAggregation.ReadEndpointPeaks(endpointCount: -2, readEndpointPeak: _ => 0.5));
    }

    [Fact]
    public void EveryActiveEndpointUnreadable_FallsBackToTheDefaultEndpoint()
    {
        var fallbackCalls = 0;
        var ok = TryRead(
            new double?[] { null, null, null },
            () => { fallbackCalls++; return 0.12; },
            out var peak);

        Assert.True(ok);
        Assert.Equal(0.12, peak);
        Assert.Equal(1, fallbackCalls);
    }

    [Fact]
    public void EnumerationFailure_FallsBackToTheDefaultEndpoint()
    {
        var fallbackCalls = 0;
        var ok = TryRead(
            activePeaks: null,
            () => { fallbackCalls++; return 0.08; },
            out var peak);

        Assert.True(ok);
        Assert.Equal(0.08, peak);
        Assert.Equal(1, fallbackCalls);
    }

    [Fact]
    public void NonFiniteActiveReadings_AreIgnored_AndFallBackOnlyWhenNothingIsReadable()
    {
        var fallbackCalls = 0;
        Assert.True(TryRead(
            new double?[] { double.NaN, 0.07, double.PositiveInfinity },
            () => { fallbackCalls++; return 0.99; },
            out var withOneReadable));
        Assert.Equal(0.07, withOneReadable);
        Assert.Equal(0, fallbackCalls);

        Assert.True(TryRead(
            new double?[] { double.NaN, double.NegativeInfinity },
            () => { fallbackCalls++; return 0.05; },
            out var fallback));
        Assert.Equal(0.05, fallback);
        Assert.Equal(1, fallbackCalls);
    }

    [Fact]
    public void NoActiveEndpoints_FallsBackToTheDefaultEndpoint()
    {
        var fallbackCalls = 0;
        var ok = TryRead(
            Array.Empty<double?>(),
            () => { fallbackCalls++; return 0.11; },
            out var peak);

        Assert.True(ok);
        Assert.Equal(0.11, peak);
        Assert.Equal(1, fallbackCalls);
    }

    [Fact]
    public void NoReadableMeterAnywhere_ReturnsFalse_AndZero()
    {
        Assert.False(TryRead(new double?[] { null, null }, () => null, out var peak1));
        Assert.Equal(0.0, peak1);

        Assert.False(TryRead(new double?[] { null, null }, () => throw new COMException("default failed"), out var peak2));
        Assert.Equal(0.0, peak2);

        Assert.False(TryRead(activePeaks: null, () => throw new COMException("default failed"), out var peak3));
        Assert.Equal(0.0, peak3);
    }

    [Fact]
    public void NonFiniteDefaultFallback_IsNotAReading()
    {
        Assert.False(TryRead(activePeaks: null, () => double.NaN, out _));
        Assert.False(TryRead(activePeaks: null, () => double.PositiveInfinity, out _));
        Assert.False(TryRead(new double?[] { double.NaN }, () => double.NegativeInfinity, out _));
    }

    [Fact]
    public void AggregatedPeak_IsClampedToZeroAndOne()
    {
        Assert.True(TryRead(new double?[] { 0.5, 1.4 }, () => 0.0, out var highActive));
        Assert.Equal(1.0, highActive);

        Assert.True(TryRead(new double?[] { 1.7 }, () => 0.0, out var clampedFromActive));
        Assert.Equal(1.0, clampedFromActive);

        Assert.True(TryRead(activePeaks: null, () => 1.7, out var highFallback));
        Assert.Equal(1.0, highFallback);

        Assert.True(TryRead(activePeaks: null, () => -0.2, out var lowFallback));
        Assert.Equal(0.0, lowFallback);
    }
}
