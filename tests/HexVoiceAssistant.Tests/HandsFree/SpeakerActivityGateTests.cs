using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>Pure fake-time tests for the 0.48 speaker playback echo guard gate (peak threshold / attack / hold).</summary>
public class SpeakerActivityGateTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 25, 9, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset Ms(double milliseconds) => T0.AddMilliseconds(milliseconds);

    [Fact]
    public void Constants_MatchTheDocumentedGateTuning()
    {
        Assert.Equal(0.02, SpeakerActivityGate.DefaultThreshold);
        Assert.Equal(TimeSpan.FromMilliseconds(100), SpeakerActivityGate.DefaultAttack);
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
    public void A_singleStrayBlip_DoesNotOpenTheGate()
    {
        var gate = new SpeakerActivityGate();
        Assert.False(gate.Update(0.5, T0));        // one 100 ms poll above threshold
        Assert.False(gate.Update(0.0, Ms(100)));   // already quiet again: never reached the attack time
        Assert.False(gate.IsActive);
    }

    [Fact]
    public void SustainedAudiblePeak_OpensAfterTheAttackTime()
    {
        var gate = new SpeakerActivityGate();
        Assert.False(gate.Update(0.4, T0));
        Assert.False(gate.Update(0.4, Ms(99)));
        Assert.True(gate.Update(0.4, Ms(100)));
        Assert.True(gate.IsActive);
        Assert.True(gate.Update(0.4, Ms(200)));
    }

    [Fact]
    public void Gate_StaysOpenForTheHoldTime_AfterTheLastAudibleSample()
    {
        var gate = new SpeakerActivityGate();
        Assert.False(gate.Update(0.4, T0));
        Assert.True(gate.Update(0.4, Ms(100)));
        // Peak drops below threshold at +200 ms; the last audible sample was +100 ms.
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
        Assert.False(gate.Update(0.4, T0));
        Assert.True(gate.Update(0.4, Ms(100)));
        Assert.True(gate.Update(0.0, Ms(200)));
        Assert.True(gate.Update(0.03, Ms(500)));   // short blip above threshold while still holding
        Assert.True(gate.Update(0.0, Ms(1099)));
        Assert.False(gate.Update(0.0, Ms(1100)));
    }

    [Fact]
    public void ThresholdIsInclusive_AndExactlyAtTheBoundaryCountsAsAudible()
    {
        var gate = new SpeakerActivityGate();
        Assert.False(gate.Update(0.02, T0));
        Assert.True(gate.Update(0.02, Ms(100)));
    }

    [Fact]
    public void MissingPeakDuringHold_StillReleasesAfterTheHold()
    {
        var gate = new SpeakerActivityGate();
        Assert.False(gate.Update(0.4, T0));
        Assert.True(gate.Update(0.4, Ms(100)));
        Assert.True(gate.Update(null, Ms(200)));
        Assert.True(gate.Update(null, Ms(699)));
        Assert.False(gate.Update(null, Ms(700)));
    }

    [Fact]
    public void Reset_ClosesTheGateAndRequiresAFullAttackAgain()
    {
        var gate = new SpeakerActivityGate();
        Assert.False(gate.Update(0.4, T0));
        Assert.True(gate.Update(0.4, Ms(100)));
        gate.Reset();
        Assert.False(gate.IsActive);
        Assert.False(gate.Update(0.4, Ms(200)));
        Assert.True(gate.Update(0.4, Ms(300)));
    }

    [Fact]
    public void CustomThresholdAttackAndHold_AreRespected()
    {
        var gate = new SpeakerActivityGate(threshold: 0.5, attack: TimeSpan.FromMilliseconds(250), hold: TimeSpan.FromMilliseconds(1000));
        Assert.False(gate.Update(0.49, T0));
        Assert.False(gate.Update(0.5, T0));
        Assert.False(gate.Update(0.5, Ms(249)));
        Assert.True(gate.Update(0.5, Ms(250)));
        Assert.True(gate.Update(0.0, Ms(1249)));
        Assert.False(gate.Update(0.0, Ms(1250)));
        Assert.Equal(0.5, gate.Threshold);
        Assert.Equal(TimeSpan.FromMilliseconds(250), gate.Attack);
        Assert.Equal(TimeSpan.FromMilliseconds(1000), gate.Hold);
    }

    [Fact]
    public void InvalidTuning_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpeakerActivityGate(threshold: -0.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpeakerActivityGate(threshold: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpeakerActivityGate(attack: TimeSpan.FromMilliseconds(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpeakerActivityGate(hold: TimeSpan.Zero));
    }
}
