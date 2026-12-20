namespace HexVoiceAssistant;

/// <summary>One dot-scope column produced by <see cref="SpeechBubbleWave"/>.</summary>
/// <param name="Level">Interpolated (clamped) mic level for the column, 0..1; 0 outside Recording.</param>
/// <param name="Energy">Level after the outer envelope; 0 at silence, 1 at a full-level centre column.</param>
/// <param name="Envelope">Taper applied at the edges of the plate (1 at the centre, ~0.5 at both ends).</param>
/// <param name="Opening">Unswung row distance of each trace from the centre row.</param>
/// <param name="TraceA">Upper braid's vertical position in dot-row units (0..Rows-1, may overshoot).</param>
/// <param name="TraceB">Lower braid's vertical position in dot-row units.</param>
internal readonly record struct SpeechBubbleWaveColumn(double Level, double Energy, double Envelope, double Opening, double TraceA, double TraceB);

/// <summary>
/// Pure, deterministic mapping from the hands-free speech bubble's recent mic-level history to its 31 x 5 dot
/// scope. The newest sample sits at the centre column and older samples ripple outward to both edges (mirroring
/// the compact volume wave). Each column's trace separation, braid swing and dot weight grow with the local mic
/// level: a loud utterance visibly opens the two traces and lights more dots, while silence collapses them to a
/// calm middle line with only a small organic wobble. During Transcribing/Processing the history is ignored:
/// the traces rest in a calm braid and a separate shimmer sweep crosses the plate independently of mic energy.
/// </summary>
internal static class SpeechBubbleWave
{
    public const int Columns = 31;
    public const int Rows = 5;

    /// <summary>Row distance between the two traces that remains at complete silence.</summary>
    public const double ResidualOpen = 0.16d;

    /// <summary>Extra row distance at a full-level centre column (before the edge envelope).</summary>
    public const double OpenPerLevel = 1.75d;

    /// <summary>Fraction of the current opening that the organic braid can swing each trace by.</summary>
    public const double BraidSwing = 0.45d;

    /// <summary>Fixed mic-energy equivalent used for the calm Transcribing/Processing braid (never from history).</summary>
    public const double CalmEnergy = 0.18d;

    /// <summary>How much local sustained energy brightens the dots around the traces.</summary>
    public const double EnergyGlow = 0.22d;

    private const double TraceSigmaSquared = 0.72d;
    private const double ShimmerSigmaSquared = 0.018d;
    private const double ShimmerSweepAmplitude = 0.7d;
    private const double ShimmerSweepSpeed = 0.62d;
    private const double ShimmerPhaseSpan = 1.4d;
    private const double BraidSpeedA = 5.6d;
    private const double BraidSpeedB = -4.2d;
    private const double BraidPhaseSpan = 3.4d;
    private const double BraidPhaseOffsetB = 1.75d;

    /// <summary>Normalised column position in [-1, 1] (-1 = left edge, 0 = centre, 1 = right edge).</summary>
    public static double NormalizedPosition(int column)
    {
        var clamped = Math.Clamp(column, 0, Columns - 1);
        return ((clamped / (double)(Columns - 1)) * 2d) - 1d;
    }

    /// <summary>Taper applied at the ends of the plate: 1 at the centre, ~0.5 at either edge.</summary>
    public static double Envelope(double u) => 0.28d + (0.72d * Math.Exp(-(u * u) * 1.15d));

    /// <summary>Clamps a level to 0..1; NaN is treated as silence and infinities clamp normally.</summary>
    public static double Clamp01(double value)
    {
        if (double.IsNaN(value)) return 0d;
        return Math.Clamp(value, 0d, 1d);
    }

    /// <summary>
    /// Interpolates the level history for one column. The newest sample (index 0) is at the centre column and
    /// older samples spread symmetrically towards both edges; values outside 0..1 are clamped and out-of-range
    /// columns are clamped to the plate. An empty history is silence.
    /// </summary>
    public static double LevelAtColumn(ReadOnlySpan<double> history, int column)
    {
        if (history.Length == 0) return 0d;
        var clamped = Math.Clamp(column, 0, Columns - 1);
        var u = NormalizedPosition(clamped);
        var position = Math.Abs(u) * (history.Length - 1);
        var lower = (int)Math.Floor(position);
        var upper = Math.Min(lower + 1, history.Length - 1);
        var fraction = position - lower;
        var a = Clamp01(history[lower]);
        var b = Clamp01(history[upper]);
        return a + ((b - a) * fraction);
    }

    /// <summary>The interpolated level of every column of the plate (handy for tests and diagnostics).</summary>
    public static double[] MapLevels(ReadOnlySpan<double> history)
    {
        var levels = new double[Columns];
        for (var c = 0; c < Columns; c++) levels[c] = LevelAtColumn(history, c);
        return levels;
    }

    /// <summary>
    /// Maps one column for the given time and phase. During Recording the trace positions follow the level
    /// history; otherwise they rest in a calm braid (history is ignored) ready for the shimmer sweep.
    /// </summary>
    public static SpeechBubbleWaveColumn MapColumn(ReadOnlySpan<double> history, int column, double timeSeconds, bool recording)
    {
        var clamped = Math.Clamp(column, 0, Columns - 1);
        var u = NormalizedPosition(clamped);
        var envelope = Envelope(u);
        var level = recording ? LevelAtColumn(history, clamped) : 0d;
        var energy = recording ? level * envelope : CalmEnergy;
        var opening = ResidualOpen + (OpenPerLevel * energy);
        var mid = (Rows - 1) / 2d;
        var braidA = Math.Sin((timeSeconds * BraidSpeedA) + (u * BraidPhaseSpan));
        var braidB = Math.Sin((timeSeconds * BraidSpeedB) + (u * BraidPhaseSpan) + BraidPhaseOffsetB);
        var traceA = mid - opening + (opening * BraidSwing * braidA);
        var traceB = mid + opening + (opening * BraidSwing * braidB);
        return new SpeechBubbleWaveColumn(level, energy, envelope, opening, traceA, traceB);
    }

    /// <summary>Phase of the non-recording shimmer sweep: -0.7..0.7, cycling left to right.</summary>
    public static double ShimmerCenter(double timeSeconds) =>
        ((timeSeconds * ShimmerSweepSpeed) % ShimmerPhaseSpan) - ShimmerSweepAmplitude;

    /// <summary>Soft brightness bump (0..1) the shimmer sweep contributes at normalised column position <paramref name="u"/>.</summary>
    public static double ShimmerWeight(double u, double center)
    {
        var d = (u * 0.82d) - center;
        return Math.Exp(-(d * d) / ShimmerSigmaSquared);
    }

    /// <summary>
    /// The 0..1 "lit" weight for one dot: proximity to either trace (the mic-driven shape), plus the column's
    /// sustained energy glow, plus any Transcribing/Processing shimmer sweep. The bubble turns this into alpha.
    /// </summary>
    public static double LitWeight(SpeechBubbleWaveColumn column, int row, double shimmer)
    {
        var dyA = row - column.TraceA;
        var dyB = row - column.TraceB;
        var proximity = Math.Max(Math.Exp(-(dyA * dyA) / TraceSigmaSquared), Math.Exp(-(dyB * dyB) / TraceSigmaSquared));
        var lit = (proximity * (0.72d + (0.38d * column.Envelope)))
            + (column.Energy * EnergyGlow)
            + (Clamp01(shimmer) * 0.85d);
        return Clamp01(lit);
    }

    /// <summary>
    /// Number of dots above <paramref name="threshold"/> for a recording frame at <paramref name="timeSeconds"/>
    /// (no shimmer). Fine for tests and tuning; the bubble itself paints each dot from <see cref="LitWeight"/>.
    /// </summary>
    public static int LitCount(ReadOnlySpan<double> history, double timeSeconds, bool recording, double threshold = 0.5d)
    {
        var count = 0;
        for (var c = 0; c < Columns; c++)
        {
            var column = MapColumn(history, c, timeSeconds, recording);
            for (var r = 0; r < Rows; r++)
            {
                if (LitWeight(column, r, 0d) >= threshold) count++;
            }
        }
        return count;
    }
}
