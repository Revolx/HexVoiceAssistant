using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// Fake-time tests for the speaker playback echo guard gate. 0.49: ANY audible peak sample (0..1, at/above the
/// 0.02 threshold) opens the gate immediately - there is no attack delay, so an audio onset that coincides with a
/// wake partial suppresses it at once - and the gate stays open for the 600 ms hold after the last audible sample.
/// </summary>
public class SpeakerActivityGateTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 25, 9, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset Ms(double milliseconds) => T0.AddMilliseconds(milliseconds);

    [Fact]
    public void Constants_MatchTheDocumentedGateTuning()
    {
        Assert.Equal(0.02, SpeakerActivityGate.DefaultThreshold);
        Assert.Equal(TimeSpan.FromMilliseconds(600), SpeakerActivityGate.DefaultHold);
    }

    [Fact]
    public void BelowThreshold_NeverActivates_EvenForAVeryLongTime()
    {
        var gate = new SpeakerActivityGate();
        for (var i = 0; i < 100; i++)
            Assert.False(gate.Update(0.019, Ms(i * 100)));

        Assert.False(gate.IsActive);
    }

    [Fact]
    public void SilentOrMissingPeaks_KeepTheGateInactive()
    {
        var gate = new SpeakerActivityGate();
        Assert.False(gate.Update(null, T0));
        Assert.False(gate.Update(double.NaN, Ms(100)));
        Assert.False(gate.Update(double.PositiveInfinity, Ms(200)));
        Assert.False(gate.Update(0, Ms(300)));
    }

    [Fact]
    public void AnyAudibleSample_OpensTheGateImmediately_NoAttackDelay()
    {
        // 0.49: a single above-threshold sample (for example the first poll after speaker audio starts, coinciding
        // with a wake partial) is enough; previously the gate needed ~100 ms of sustained audio.
        var gate = new SpeakerActivityGate();
        Assert.True(gate.Update(0.4, T0));
        Assert.True(gate.IsActive);
        Assert.True(gate.Update(0.4, Ms(1)));
    }

    [Fact]
    public void A_singleAudibleSample_HoldsTheGateForTheHoldWindow_ThenReleases()
    {
        var gate = new SpeakerActivityGate();
        Assert.True(gate.Update(0.02, T0));
        Assert.True(gate.IsActive);
        // Quiet samples after the single audible one: still active until 600 ms after it.
        Assert.True(gate.Update(0.0, Ms(1)));
        Assert.True(gate.Update(0.0, Ms(599)));
        Assert.True(gate.IsActive);
        Assert.False(gate.Update(0.0, Ms(600)));
        Assert.False(gate.IsActive);
    }

    [Fact]
    public void Gate_StaysOpenForTheHoldTime_AfterTheLastAudibleSample()
    {
        var gate = new SpeakerActivityGate();
        Assert.True(gate.Update(0.4, T0));
        Assert.True(gate.Update(0.4, Ms(100)));
        // Last audible sample was at +100 ms; quiet from +200 ms.
        Assert.True(gate.Update(0.001, Ms(200)));
        Assert.True(gate.Update(0.001, Ms(699)));
        Assert.True(gate.IsActive);
        Assert.False(gate.Update(0.001, Ms(700)));
        Assert.False(gate.IsActive);
    }

    [Fact]
    public void AnotherAudibleBlipDuringTheHold_ExtendsTheHoldWindow()
    {
        var gate = new SpeakerActivityGate();
        Assert.True(gate.Update(0.4, T0));
        Assert.True(gate.Update(0.0, Ms(200)));
        Assert.True(gate.Update(0.03, Ms(500)));   // short blip above threshold while still holding
        Assert.True(gate.Update(0.0, Ms(1099)));
        Assert.False(gate.Update(0.0, Ms(1100)));
    }

    [Fact]
    public void ThresholdIsInclusive_AndExactlyAtTheBoundaryCountsAsAudible()
    {
        var gate = new SpeakerActivityGate();
        Assert.True(gate.Update(0.02, T0));
        Assert.True(gate.IsActive);
    }

    [Fact]
    public void MissingPeakDuringHold_StillReleasesAfterTheHold()
    {
        var gate = new SpeakerActivityGate();
        Assert.True(gate.Update(0.4, T0));
        Assert.True(gate.Update(null, Ms(300)));
        Assert.True(gate.Update(null, Ms(599)));
        Assert.False(gate.Update(null, Ms(600)));
    }

    [Fact]
    public void Reset_ClosesTheGateImmediately()
    {
        var gate = new SpeakerActivityGate();
        Assert.True(gate.Update(0.4, T0));
        gate.Reset();
        Assert.False(gate.IsActive);
        Assert.False(gate.Update(0.0, Ms(10)));
        Assert.True(gate.Update(0.4, Ms(20)));
    }

    [Fact]
    public void CustomThresholdAndHold_AreRespected()
    {
        var gate = new SpeakerActivityGate(threshold: 0.5, hold: TimeSpan.FromMilliseconds(1000));
        Assert.False(gate.Update(0.49, T0));
        Assert.True(gate.Update(0.5, T0));
        Assert.True(gate.Update(0.0, Ms(999)));
        Assert.False(gate.Update(0.0, Ms(1000)));
        Assert.Equal(0.5, gate.Threshold);
        Assert.Equal(TimeSpan.FromMilliseconds(1000), gate.Hold);
    }

    [Fact]
    public void InvalidTuning_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpeakerActivityGate(threshold: -0.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpeakerActivityGate(threshold: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpeakerActivityGate(hold: TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpeakerActivityGate(hold: TimeSpan.FromMilliseconds(-1)));
    }
}
