using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// Pure tests for the mic-reactive speech-bubble dot scope: level-history interpolation order, silence vs loud
/// opening/lit-dot counts, monotonic response, clamping, and the history-independent Transcribing/Processing
/// shimmer sweep.
/// </summary>
public class SpeechBubbleWaveTests
{
    private const int Samples = 15;
    private const int Centre = SpeechBubbleWave.Columns / 2;
    private static readonly double MidRow = (SpeechBubbleWave.Rows - 1) / 2d;

    private static double[] Silence(int samples = Samples) => new double[samples];

    private static double[] Steady(double level, int samples = Samples) => Enumerable.Repeat(level, samples).ToArray();

    /// <summary>Newest 1.0 at index 0, linearly fading to 0.0 at the oldest sample.</summary>
    private static readonly double[] Ramp = Enumerable.Range(0, Samples).Select(i => 1d - (i / (double)(Samples - 1))).ToArray();

    private static readonly double[] Loud = Steady(0.9);

    // ----- geometry helpers -----

    [Fact]
    public void NormalizedPosition_SpansMinusOneToOneSymmetrically()
    {
        Assert.Equal(-1d, SpeechBubbleWave.NormalizedPosition(0));
        Assert.Equal(0d, SpeechBubbleWave.NormalizedPosition(Centre));
        Assert.Equal(1d, SpeechBubbleWave.NormalizedPosition(SpeechBubbleWave.Columns - 1));
        Assert.Equal(2d / 3d, SpeechBubbleWave.NormalizedPosition(25), 10);
        Assert.Equal(-1d, SpeechBubbleWave.NormalizedPosition(-10));
        Assert.Equal(1d, SpeechBubbleWave.NormalizedPosition(99));
        for (var c = 0; c < SpeechBubbleWave.Columns; c++)
        {
            Assert.Equal(SpeechBubbleWave.NormalizedPosition(c), -SpeechBubbleWave.NormalizedPosition(SpeechBubbleWave.Columns - 1 - c), 12);
        }
    }

    [Fact]
    public void Envelope_IsOneAtTheCentreAndTapersSymmetrically()
    {
        Assert.Equal(1d, SpeechBubbleWave.Envelope(0d), 10);
        Assert.Equal(SpeechBubbleWave.Envelope(0.6), SpeechBubbleWave.Envelope(-0.6));
        Assert.True(SpeechBubbleWave.Envelope(0d) > SpeechBubbleWave.Envelope(0.5));
        Assert.True(SpeechBubbleWave.Envelope(0.5) > SpeechBubbleWave.Envelope(1d));
        Assert.Equal(0.28d + (0.72d * Math.Exp(-1.15d)), SpeechBubbleWave.Envelope(1d), 10);
        Assert.True(SpeechBubbleWave.Envelope(1d) > 0.4d);
    }

    // ----- history order / interpolation / clamping -----

    [Fact]
    public void LevelAtColumn_NewestSampleIsAtTheCentre_AndOlderSamplesRippleOutward()
    {
        // Only the newest sample is hot: the centre column sees it, the edges see the oldest (silent) sample.
        var newestOnly = Silence();
        newestOnly[0] = 1d;
        Assert.Equal(1d, SpeechBubbleWave.LevelAtColumn(newestOnly, Centre), 10);
        Assert.Equal(0d, SpeechBubbleWave.LevelAtColumn(newestOnly, 0), 10);
        Assert.Equal(0d, SpeechBubbleWave.LevelAtColumn(newestOnly, SpeechBubbleWave.Columns - 1), 10);
        // Symmetric around the centre column: both sides read the same history sample.
        Assert.Equal(SpeechBubbleWave.LevelAtColumn(newestOnly, 11), SpeechBubbleWave.LevelAtColumn(newestOnly, 19), 10);
        Assert.True(SpeechBubbleWave.LevelAtColumn(newestOnly, Centre) > SpeechBubbleWave.LevelAtColumn(newestOnly, 11));

        // Only the oldest sample is hot: the edges light up, the centre stays silent.
        var oldestOnly = Silence();
        oldestOnly[Samples - 1] = 1d;
        Assert.Equal(1d, SpeechBubbleWave.LevelAtColumn(oldestOnly, 0), 10);
        Assert.Equal(1d, SpeechBubbleWave.LevelAtColumn(oldestOnly, SpeechBubbleWave.Columns - 1), 10);
        Assert.Equal(0d, SpeechBubbleWave.LevelAtColumn(oldestOnly, Centre), 10);
        Assert.True(SpeechBubbleWave.LevelAtColumn(oldestOnly, 0) > SpeechBubbleWave.LevelAtColumn(oldestOnly, Centre));
    }

    [Fact]
    public void LevelAtColumn_InterpolatesLinearlyBetweenNeighbouringSamples()
    {
        // A linear history ramp (1.0 newest -> 0.0 oldest) must interpolate to 1 - |u| exactly at every column.
        for (var c = 0; c < SpeechBubbleWave.Columns; c++)
        {
            var expected = 1d - Math.Abs(SpeechBubbleWave.NormalizedPosition(c));
            Assert.Equal(expected, SpeechBubbleWave.LevelAtColumn(Ramp, c), 9);
        }

        // Hand-check a fractional position: column 7 sits at |u| * 14 = 7.4667 samples between 1 (index 7) and 0 (index 8).
        var singleSample = Silence();
        singleSample[7] = 1d;
        Assert.Equal(0.5333333333d, SpeechBubbleWave.LevelAtColumn(singleSample, 7), 6);
        Assert.Equal(0.5333333333d, SpeechBubbleWave.LevelAtColumn(singleSample, 8), 6);
        Assert.Equal(0.5333333333d, SpeechBubbleWave.LevelAtColumn(singleSample, 22), 6);
        Assert.Equal(0.5333333333d, SpeechBubbleWave.LevelAtColumn(singleSample, 23), 6);
        // The centre column reads the newest sample (0 here), not the hot older one.
        Assert.Equal(0d, SpeechBubbleWave.LevelAtColumn(singleSample, Centre), 10);
        // Outside the hot sample's band the interpolation falls back to the zero neighbours.
        Assert.Equal(0d, SpeechBubbleWave.LevelAtColumn(singleSample, 0), 10);
    }

    [Fact]
    public void LevelAtColumn_IsSymmetricAroundTheCentre_ForArbitraryHistory()
    {
        var pattern = new[] { 0.9, 0.1, 0.5, 0d, 0.75, 0.33, 1d, 0.2, 0.6, 0.05, 0.8, 0.4, 0.25, 0.7, 0.15 };
        for (var c = 0; c < SpeechBubbleWave.Columns; c++)
        {
            Assert.Equal(SpeechBubbleWave.LevelAtColumn(pattern, c), SpeechBubbleWave.LevelAtColumn(pattern, SpeechBubbleWave.Columns - 1 - c), 12);
        }
    }

    [Fact]
    public void LevelAtColumn_ClampsOutOfRangeValuesColumnsAndEmptyHistory()
    {
        for (var c = 0; c < SpeechBubbleWave.Columns; c++)
        {
            Assert.Equal(1d, SpeechBubbleWave.LevelAtColumn(Steady(5d), c), 10);
            Assert.Equal(0d, SpeechBubbleWave.LevelAtColumn(Steady(-3d), c), 10);
        }

        var weird = new[] { -5d, 2d, double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0.5d, 0.25d, 3d, -1d, 0.6d, 0.1d, 0.9d, 0.4d, 0.2d, 0.7d };
        for (var c = 0; c < SpeechBubbleWave.Columns; c++)
        {
            var level = SpeechBubbleWave.LevelAtColumn(weird, c);
            Assert.InRange(level, 0d, 1d);
            Assert.False(double.IsNaN(level));
        }

        // Out-of-range columns clamp to the plate's edges instead of throwing.
        Assert.Equal(SpeechBubbleWave.LevelAtColumn(Ramp, 0), SpeechBubbleWave.LevelAtColumn(Ramp, -7), 12);
        Assert.Equal(SpeechBubbleWave.LevelAtColumn(Ramp, SpeechBubbleWave.Columns - 1), SpeechBubbleWave.LevelAtColumn(Ramp, 99), 12);

        // Empty history is silence; a single sample fills the plate at its clamped level.
        for (var c = 0; c < SpeechBubbleWave.Columns; c++)
        {
            Assert.Equal(0d, SpeechBubbleWave.LevelAtColumn(Array.Empty<double>(), c), 12);
            Assert.Equal(0.7d, SpeechBubbleWave.LevelAtColumn(new[] { 0.7d }, c), 12);
            Assert.Equal(1d, SpeechBubbleWave.LevelAtColumn(new[] { 3d }, c), 12);
        }
    }

    [Fact]
    public void MapLevels_ReturnsOneInterpolatedLevelPerColumn()
    {
        var levels = SpeechBubbleWave.MapLevels(Ramp);

        Assert.Equal(SpeechBubbleWave.Columns, levels.Length);
        for (var c = 0; c < SpeechBubbleWave.Columns; c++)
        {
            Assert.Equal(SpeechBubbleWave.LevelAtColumn(Ramp, c), levels[c], 12);
        }
        Assert.Equal(1d, levels[Centre], 10);
        Assert.Equal(0d, levels[0], 10);
        Assert.Equal(0d, levels[SpeechBubbleWave.Columns - 1], 10);
    }

    // ----- recording: silence vs loud -----

    [Fact]
    public void MapColumn_SilenceIsCalmAndLoudSpeechOpensTheTraces()
    {
        foreach (var time in new[] { 0d, 0.17d, 0.53d, 1.1d, 2.7d })
        {
            var quiet = SpeechBubbleWave.MapColumn(Silence(), Centre, time, recording: true);
            var loud = SpeechBubbleWave.MapColumn(Loud, Centre, time, recording: true);

            Assert.Equal(0d, quiet.Level, 12);
            Assert.Equal(0d, quiet.Energy, 12);
            Assert.Equal(SpeechBubbleWave.ResidualOpen, quiet.Opening, 12);

            Assert.Equal(0.9d, loud.Level, 12);
            Assert.Equal(0.9d, loud.Energy, 12);
            Assert.Equal(SpeechBubbleWave.ResidualOpen + (SpeechBubbleWave.OpenPerLevel * 0.9d), loud.Opening, 10);
            Assert.True(loud.Opening > (quiet.Opening * 5d));

            // Both traces swing much further from the centre row when the mic is loud.
            Assert.True(Math.Abs(loud.TraceA - MidRow) > Math.Abs(quiet.TraceA - MidRow) + 0.5d);
            Assert.True(Math.Abs(loud.TraceB - MidRow) > Math.Abs(quiet.TraceB - MidRow) + 0.5d);
            // Silence keeps both traces hugging the centre; loud speech separates them across more than a row.
            Assert.True(Math.Abs(quiet.TraceA - MidRow) < 0.35d);
            Assert.True(Math.Abs(quiet.TraceB - MidRow) < 0.35d);
            Assert.True((loud.TraceB - loud.TraceA) > 1.0d);
        }
    }

    [Fact]
    public void MapColumn_IsMonotonicInTheLocalMicLevel()
    {
        const double time = 0.42d;
        var openings = new List<double>();
        var energies = new List<double>();
        var separations = new List<double>();
        foreach (var level in new[] { 0d, 0.25d, 0.5d, 0.75d, 1d })
        {
            var column = SpeechBubbleWave.MapColumn(Steady(level), Centre, time, recording: true);
            Assert.Equal(level, column.Level, 12);
            openings.Add(column.Opening);
            energies.Add(column.Energy);
            separations.Add(column.TraceB - column.TraceA);
        }

        for (var i = 1; i < openings.Count; i++)
        {
            Assert.True(openings[i] > openings[i - 1], "opening at level index " + i);
            Assert.True(energies[i] > energies[i - 1], "energy at level index " + i);
            Assert.True(separations[i] > separations[i - 1], "trace separation at level index " + i);
        }
        Assert.Equal(SpeechBubbleWave.ResidualOpen + SpeechBubbleWave.OpenPerLevel, openings[^1], 10);
    }

    [Fact]
    public void LoudSpeech_LightsMoreDotsThanSilence_AcrossTheWholeRecordingWindow()
    {
        foreach (var time in new[] { 0d, 0.11d, 0.37d, 0.74d, 1.29d, 2.4d })
        {
            var quietCount = SpeechBubbleWave.LitCount(Silence(), time, recording: true);
            var loudCount = SpeechBubbleWave.LitCount(Loud, time, recording: true);
            var rampCount = SpeechBubbleWave.LitCount(Ramp, time, recording: true);

            // Silence leaves about one dot row lit (the centre); loud speech opens rows at both traces.
            Assert.InRange(quietCount, 20, 45);
            Assert.True(loudCount >= 75, "loud lit count " + loudCount + " at t=" + time);
            Assert.True(loudCount > (quietCount * 2), "loud=" + loudCount + " quiet=" + quietCount + " at t=" + time);
            Assert.True(rampCount > quietCount, "ramp=" + rampCount + " quiet=" + quietCount + " at t=" + time);
        }
    }

    [Fact]
    public void QuietHistory_LeavesOnlyASmallResidualWobble()
    {
        var minA = double.MaxValue;
        var maxA = double.MinValue;
        var minB = double.MaxValue;
        var maxB = double.MinValue;
        for (var step = 0; step < 80; step++)
        {
            var time = step * 0.04d;
            var column = SpeechBubbleWave.MapColumn(Silence(), Centre, time, recording: true);
            Assert.Equal(SpeechBubbleWave.ResidualOpen, column.Opening, 12);
            minA = Math.Min(minA, column.TraceA);
            maxA = Math.Max(maxA, column.TraceA);
            minB = Math.Min(minB, column.TraceB);
            maxB = Math.Max(maxB, column.TraceB);
            Assert.InRange(Math.Abs(column.TraceA - MidRow), 0d, SpeechBubbleWave.ResidualOpen * (1d + SpeechBubbleWave.BraidSwing));
            Assert.InRange(Math.Abs(column.TraceB - MidRow), 0d, SpeechBubbleWave.ResidualOpen * (1d + SpeechBubbleWave.BraidSwing));
        }
        // It still moves a little (organic wobble), but only within a fraction of a row around the centre.
        Assert.True(maxA - minA > 0.05d);
        Assert.True(maxB - minB > 0.05d);
        Assert.True(maxA - minA < 0.3d);
        Assert.True(maxB - minB < 0.3d);
    }

    [Fact]
    public void LitWeight_QuietCentreRowIsBright_AndLoudDotsReachOuterRows()
    {
        var quiet = SpeechBubbleWave.MapColumn(Silence(), Centre, 0.3d, recording: true);
        Assert.True(SpeechBubbleWave.LitWeight(quiet, 2, 0d) > 0.85d);
        Assert.True(SpeechBubbleWave.LitWeight(quiet, 0, 0d) < 0.2d);
        Assert.True(SpeechBubbleWave.LitWeight(quiet, 4, 0d) < 0.2d);

        var loud = SpeechBubbleWave.MapColumn(Loud, Centre, 0.3d, recording: true);
        var topRow = (int)Math.Round(loud.TraceA);
        var bottomRow = (int)Math.Round(loud.TraceB);
        Assert.InRange(topRow, 0, 1);
        Assert.InRange(bottomRow, 3, 4);
        Assert.True(SpeechBubbleWave.LitWeight(loud, topRow, 0d) > 0.6d);
        Assert.True(SpeechBubbleWave.LitWeight(loud, bottomRow, 0d) > 0.6d);
    }

    [Fact]
    public void LitWeight_IsAlwaysClampedToZeroOne_AndShimmerOnlyAddsLight()
    {
        var column = SpeechBubbleWave.MapColumn(Loud, Centre, 0.3d, recording: true);
        foreach (var row in Enumerable.Range(-2, SpeechBubbleWave.Rows + 4))
        {
            Assert.InRange(SpeechBubbleWave.LitWeight(column, row, 0d), 0d, 1d);
            Assert.InRange(SpeechBubbleWave.LitWeight(column, row, 0.5d), 0d, 1d);
            Assert.True(SpeechBubbleWave.LitWeight(column, row, 0.5d) >= SpeechBubbleWave.LitWeight(column, row, 0d));
        }
        Assert.Equal(1d, SpeechBubbleWave.LitWeight(column, 2, 5d), 10);
        Assert.InRange(SpeechBubbleWave.LitWeight(column, 2, -3d), 0d, 1d);
    }

    // ----- Transcribing / Processing: calm + history-independent shimmer -----

    [Fact]
    public void NonRecordingColumns_IgnoreTheMicHistory_AndStayCalm()
    {
        foreach (var time in new[] { 0d, 0.31d, 0.9d, 2.2d })
        {
            for (var c = 0; c < SpeechBubbleWave.Columns; c++)
            {
                var quiet = SpeechBubbleWave.MapColumn(Silence(), c, time, recording: false);
                var loud = SpeechBubbleWave.MapColumn(Loud, c, time, recording: false);
                var ramp = SpeechBubbleWave.MapColumn(Ramp, c, time, recording: false);

                // No mic energy leaks into Transcribing/Processing: the columns are identical for any history.
                Assert.Equal(quiet, loud);
                Assert.Equal(quiet, ramp);
                Assert.Equal(0d, quiet.Level, 12);
                Assert.Equal(SpeechBubbleWave.CalmEnergy, quiet.Energy, 12);
                Assert.Equal(SpeechBubbleWave.ResidualOpen + (SpeechBubbleWave.OpenPerLevel * SpeechBubbleWave.CalmEnergy), quiet.Opening, 10);
            }
        }

        // The calm braid is much tighter than a loud recording centre column.
        var calm = SpeechBubbleWave.MapColumn(Loud, Centre, 0.3d, recording: false);
        var loudRecording = SpeechBubbleWave.MapColumn(Loud, Centre, 0.3d, recording: true);
        Assert.True(calm.Opening < (loudRecording.Opening * 0.4d));
        Assert.Equal(0d, SpeechBubbleWave.MapColumn(Loud, Centre, 0.3d, recording: false).Level, 12);
    }

    [Fact]
    public void ShimmerCenter_SweepsLeftToRightAndWrapsInsideItsBand()
    {
        Assert.Equal(-0.7d, SpeechBubbleWave.ShimmerCenter(0d), 10);
        Assert.True(SpeechBubbleWave.ShimmerCenter(0.1d) > SpeechBubbleWave.ShimmerCenter(0d));
        Assert.True(SpeechBubbleWave.ShimmerCenter(0.6d) > SpeechBubbleWave.ShimmerCenter(0.1d));

        var sawWrap = false;
        var previous = SpeechBubbleWave.ShimmerCenter(0d);
        for (var i = 1; i < 400; i++)
        {
            var center = SpeechBubbleWave.ShimmerCenter(i * 0.01d);
            Assert.InRange(center, -0.7d, 0.7d);
            if (center < previous) sawWrap = true;
            previous = center;
        }
        Assert.True(sawWrap, "the sweep should wrap around and start again from the left");
    }

    [Fact]
    public void ShimmerWeight_PeaksWhereTheSweepCrosses_AndFadesAway()
    {
        // The sweep position is in u*0.82 space, so centre 0 peaks over the middle column (u = 0).
        Assert.Equal(1d, SpeechBubbleWave.ShimmerWeight(0d, 0d), 10);
        Assert.Equal(1d, SpeechBubbleWave.ShimmerWeight(0.5d, 0.5d * 0.82d), 10);
        // Symmetric around the column the sweep currently crosses (u*0.82 == centre).
        var symmetricCentre = 0.82d * 0.4d;
        Assert.Equal(SpeechBubbleWave.ShimmerWeight(0.5d, symmetricCentre), SpeechBubbleWave.ShimmerWeight(0.3d, symmetricCentre), 12);
        Assert.True(SpeechBubbleWave.ShimmerWeight(0d, 0d) > SpeechBubbleWave.ShimmerWeight(0.6d, 0d));
        Assert.InRange(SpeechBubbleWave.ShimmerWeight(1d, -0.7d), 0d, 1d);
        Assert.True(SpeechBubbleWave.ShimmerWeight(-1d, 0.7d) < 0.01d);
        for (var i = -20; i <= 20; i++)
        {
            var u = i / 20d;
            Assert.InRange(SpeechBubbleWave.ShimmerWeight(u, 0.2d), 0d, 1d);
        }
    }

    [Fact]
    public void Shimmer_IsIndependentOfMicHistory_AndBrightensTheCalmBraid()
    {
        // The shimmer does not read history at all: the same calm columns get the same sweep whether the last
        // microphone samples were loud or silent (the non-recording columns are already history-independent).
        var calmFromLoud = SpeechBubbleWave.MapColumn(Loud, Centre, 0.5d, recording: false);
        var calmFromSilence = SpeechBubbleWave.MapColumn(Silence(), Centre, 0.5d, recording: false);
        Assert.Equal(calmFromLoud, calmFromSilence);

        // Where the sweep crosses, a normally dim outer row of the calm braid lights up; away from it, not so.
        var calmCentre = SpeechBubbleWave.MapColumn(Loud, Centre, 0.5d, recording: false);
        var atSweep = SpeechBubbleWave.LitWeight(calmCentre, 0, SpeechBubbleWave.ShimmerWeight(0d, 0d));
        var awayFromSweep = SpeechBubbleWave.LitWeight(calmCentre, 0, SpeechBubbleWave.ShimmerWeight(0d, 0.7d));
        Assert.True(atSweep > 0.6d);
        Assert.True(awayFromSweep < 0.25d);
        Assert.True(atSweep > awayFromSweep + 0.4d);

        // The recording path never receives a shimmer bump: its bright rows come only from the mic-driven traces.
        var recordingColumn = SpeechBubbleWave.MapColumn(Silence(), Centre, 0.5d, recording: true);
        Assert.True(SpeechBubbleWave.LitWeight(recordingColumn, 2, 0d) > 0.85d);
        Assert.True(SpeechBubbleWave.LitWeight(recordingColumn, 0, 0d) < 0.2d);
    }

    // ----- determinism / time -----

    [Fact]
    public void Mapping_IsDeterministic_AndTimeMovesTheBraids()
    {
        var first = SpeechBubbleWave.MapColumn(Loud, 9, 0.42d, recording: true);
        var second = SpeechBubbleWave.MapColumn(Loud, 9, 0.42d, recording: true);
        Assert.Equal(first, second);
        Assert.Equal(SpeechBubbleWave.MapLevels(Loud), SpeechBubbleWave.MapLevels(Loud));

        var later = SpeechBubbleWave.MapColumn(Loud, 9, 0.59d, recording: true);
        Assert.NotEqual(first.TraceA, later.TraceA);
        Assert.NotEqual(first.TraceB, later.TraceB);
        // The mic-driven opening does not depend on time, only the organic braid wobble does.
        Assert.Equal(first.Opening, later.Opening, 12);
    }

    [Fact]
    public void MapColumn_ExtremeOrEmptyHistory_NeverProducesNaNs()
    {
        var weird = new[] { 50d, -20d, double.NaN, double.PositiveInfinity, double.NegativeInfinity };
        foreach (var history in new[] { Array.Empty<double>(), weird, Steady(0d), Steady(1d) })
        {
            for (var c = -3; c < SpeechBubbleWave.Columns + 3; c++)
            {
                foreach (var recording in new[] { true, false })
                {
                    var column = SpeechBubbleWave.MapColumn(history, c, 0.33d, recording);
                    foreach (var value in new[] { column.Level, column.Energy, column.Envelope, column.Opening, column.TraceA, column.TraceB })
                    {
                        Assert.False(double.IsNaN(value));
                        Assert.False(double.IsInfinity(value));
                    }
                }
            }
        }
    }
}
