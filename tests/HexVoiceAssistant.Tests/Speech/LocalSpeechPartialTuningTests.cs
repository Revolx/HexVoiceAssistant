using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.45 near-instant live transcription tuning: the LocalSpeechOptions partial defaults and the pure partial
/// scheduling decision (first-partial voiced minimum, 200 ms interval, 600 ms voice tail, 3 s window).
/// </summary>
public class LocalSpeechPartialTuningTests
{
    private const int PreRoll = 4800; // 300 ms at 16 kHz

    [Fact]
    public void LocalSpeechOptions_Defaults_AreTunedForNearInstantPartials()
    {
        var options = LocalSpeechOptions.Default;

        Assert.Equal(200, options.PartialIntervalMilliseconds);
        Assert.Equal(3, options.PartialWindowSeconds);
        Assert.Equal(250, options.PartialMinimumMilliseconds);
        Assert.Equal(600, options.PartialTailMilliseconds);
        Assert.Equal(200, options.PartialTrailingPadMilliseconds);
    }

    [Fact]
    public void ShouldRequestPartial_NeedsVoicedAudioBeyondPreRoll_ForTheFirstPartial()
    {
        // 249 ms of voiced audio on top of the 300 ms pre-roll: not yet (the old first-partial fired on the
        // first voice tick, mostly pre-roll, and produced a junk fragment that used to latch a mismatch).
        Assert.False(LocalDictationSession.ShouldRequestPartial(
            everVoice: true, utteranceSamples: PreRoll + 3983, preRollSamples: PreRoll, hasLastVoice: true,
            partialStarted: false, sinceVoiceMs: 10, sinceLastPartialStartMs: 0,
            minimumVoicedSamples: 4000, intervalMs: 200, tailMs: 600));

        Assert.True(LocalDictationSession.ShouldRequestPartial(
            everVoice: true, utteranceSamples: PreRoll + 4000, preRollSamples: PreRoll, hasLastVoice: true,
            partialStarted: false, sinceVoiceMs: 10, sinceLastPartialStartMs: 0,
            minimumVoicedSamples: 4000, intervalMs: 200, tailMs: 600));
    }

    [Fact]
    public void ShouldRequestPartial_AfterTheFirstPartial_UsesTheIntervalNotTheMinimum()
    {
        // First partial done: a tiny bit of new audio is enough once the interval has elapsed.
        Assert.False(LocalDictationSession.ShouldRequestPartial(
            everVoice: true, utteranceSamples: PreRoll + 100, preRollSamples: PreRoll, hasLastVoice: true,
            partialStarted: true, sinceVoiceMs: 20, sinceLastPartialStartMs: 199,
            minimumVoicedSamples: 4000, intervalMs: 200, tailMs: 600));

        Assert.True(LocalDictationSession.ShouldRequestPartial(
            everVoice: true, utteranceSamples: PreRoll + 100, preRollSamples: PreRoll, hasLastVoice: true,
            partialStarted: true, sinceVoiceMs: 20, sinceLastPartialStartMs: 200,
            minimumVoicedSamples: 4000, intervalMs: 200, tailMs: 600));

        // Slow inference (500 ms) is already past the interval: the next snapshot starts immediately.
        Assert.True(LocalDictationSession.ShouldRequestPartial(
            everVoice: true, utteranceSamples: PreRoll + 8000, preRollSamples: PreRoll, hasLastVoice: true,
            partialStarted: true, sinceVoiceMs: 20, sinceLastPartialStartMs: 500,
            minimumVoicedSamples: 4000, intervalMs: 200, tailMs: 600));
    }

    [Theory]
    [InlineData(600, true)]
    [InlineData(601, false)]
    [InlineData(1500, false)]
    public void ShouldRequestPartial_StopsRefreshingAfterTheVoiceTail(double sinceVoiceMs, bool expected)
    {
        Assert.Equal(expected, LocalDictationSession.ShouldRequestPartial(
            everVoice: true, utteranceSamples: PreRoll + 8000, preRollSamples: PreRoll, hasLastVoice: true,
            partialStarted: true, sinceVoiceMs: sinceVoiceMs, sinceLastPartialStartMs: 500,
            minimumVoicedSamples: 4000, intervalMs: 200, tailMs: 600));
    }

    [Fact]
    public void ShouldRequestPartial_NoVoiceOrNoAudio_IsNeverScheduled()
    {
        Assert.False(LocalDictationSession.ShouldRequestPartial(
            everVoice: false, utteranceSamples: PreRoll + 8000, preRollSamples: PreRoll, hasLastVoice: true,
            partialStarted: false, sinceVoiceMs: 0, sinceLastPartialStartMs: 0,
            minimumVoicedSamples: 4000, intervalMs: 200, tailMs: 600));
        Assert.False(LocalDictationSession.ShouldRequestPartial(
            everVoice: true, utteranceSamples: 0, preRollSamples: PreRoll, hasLastVoice: true,
            partialStarted: false, sinceVoiceMs: 0, sinceLastPartialStartMs: 0,
            minimumVoicedSamples: 4000, intervalMs: 200, tailMs: 600));
        Assert.False(LocalDictationSession.ShouldRequestPartial(
            everVoice: true, utteranceSamples: PreRoll + 8000, preRollSamples: PreRoll, hasLastVoice: false,
            partialStarted: false, sinceVoiceMs: 0, sinceLastPartialStartMs: 0,
            minimumVoicedSamples: 4000, intervalMs: 200, tailMs: 600));
    }
}
