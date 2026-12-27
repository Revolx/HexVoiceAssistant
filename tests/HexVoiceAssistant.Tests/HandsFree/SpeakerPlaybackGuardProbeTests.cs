using System.Diagnostics;
using System.Globalization;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// Opt-in, read-only real host probe for the 0.54 all-active-render-endpoint speaker meter. A normal unit run
/// never touches Core Audio (the test returns immediately unless HEXVOICE_REAL_SPEAKER_PEAK_PROBE=1 on the test
/// process). It only reads IAudioMeterInformation through <see cref="SpeakerPlaybackGuard"/> - it never plays
/// audio and never changes volume, mute, or audio devices.
/// </summary>
public class SpeakerPlaybackGuardProbeTests
{
    [Fact]
    public void RealActiveRenderPeakProbe_IsOptInAndReadOnly()
    {
        if (Environment.GetEnvironmentVariable("HEXVOICE_REAL_SPEAKER_PEAK_PROBE") != "1") return;

        var lines = new List<string>
        {
            "HEXVOICE_REAL_SPEAKER_PEAK_PROBE read-only: no playback or device changes",
        };
        var readings = SpeakerPlaybackGuard.ReadActiveRenderEndpointPeaks();
        if (readings is null)
        {
            lines.Add("activeEnumeration=failed");
        }
        else
        {
            lines.Add("activeEnumeration=ok endpoints=" + readings.Count);
            lines.Add("perEndpointPeaks=" + string.Join(",", readings.Select(reading => reading is { } value
                ? value.ToString("0.0000", CultureInfo.InvariantCulture)
                : "no-meter")));
        }

        var defaultOk = SpeakerPlaybackGuard.TryReadDefaultRenderPeak(out var defaultPeak);
        var activeOk = SpeakerPlaybackGuard.TryReadActiveRenderPeak(out var activePeak);
        var available = SpeakerPlaybackGuard.IsMeterAvailable();
        lines.Add("defaultEndpoint ok=" + defaultOk + " peak=" + defaultPeak.ToString("0.0000", CultureInfo.InvariantCulture));
        lines.Add("activeEndpoints ok=" + activeOk + " peak=" + activePeak.ToString("0.0000", CultureInfo.InvariantCulture));
        lines.Add("IsMeterAvailable=" + available);

        try
        {
            File.WriteAllLines(Path.Combine(Path.GetTempPath(), "hex-speaker-peak-probe.txt"), lines);
        }
        catch
        {
            // Best-effort diagnostic only.
        }

        // The point of the 0.54 change is that real enumeration succeeds (rather than silently taking the default
        // fallback path). A machine with a readable default endpoint also has at least one active render endpoint.
        Assert.NotNull(readings);
        Assert.NotEmpty(readings);
        Assert.True(activeOk, "no active render endpoint exposed a readable IAudioMeterInformation peak");
        Assert.InRange(activePeak, 0d, 1d);

        // Warm up once, then time a short burst of polls to show enumeration fits the ~100 ms poll budget.
        _ = SpeakerPlaybackGuard.TryReadActiveRenderPeak(out _);
        var stopwatch = Stopwatch.StartNew();
        const int iterations = 25;
        var successful = 0;
        double maxMs = 0d;
        for (var i = 0; i < iterations; i++)
        {
            var started = stopwatch.Elapsed.TotalMilliseconds;
            if (SpeakerPlaybackGuard.TryReadActiveRenderPeak(out var sample))
            {
                successful++;
                Assert.InRange(sample, 0d, 1d);
            }
            maxMs = Math.Max(maxMs, stopwatch.Elapsed.TotalMilliseconds - started);
        }
        stopwatch.Stop();
        var averageMs = stopwatch.Elapsed.TotalMilliseconds / iterations;
        lines.Add("active poll: " + successful + "/" + iterations + " ok, avg=" + averageMs.ToString("0.00", CultureInfo.InvariantCulture)
            + " ms, max=" + maxMs.ToString("0.00", CultureInfo.InvariantCulture) + " ms");
        try
        {
            File.WriteAllLines(Path.Combine(Path.GetTempPath(), "hex-speaker-peak-probe.txt"), lines);
        }
        catch
        {
            // Best-effort diagnostic only.
        }

        Assert.Equal(iterations, successful);
        Assert.True(averageMs < 100d, "active peak enumeration average " + averageMs.ToString("0.00", CultureInfo.InvariantCulture) + " ms does not fit the ~100 ms poll budget");
    }
}
