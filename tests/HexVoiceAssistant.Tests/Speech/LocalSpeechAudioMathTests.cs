using System.Buffers.Binary;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class LocalSpeechAudioMathTests
{
    private const int Rate = SpeechAudioMath.SampleRate;

    // ---------------------------------------------------------------- PCM decoding

    [Fact]
    public void Pcm16ToFloat_DecodesLittleEndian_AndIgnoresAnOddTrailingByte()
    {
        var bytes = new byte[] { 0x00, 0x00, 0xFF, 0x7F, 0x00, 0x80, 0x7F }; 
        var samples = SpeechAudioMath.Pcm16ToFloat(bytes);

        Assert.Equal(3, samples.Length);
        Assert.Equal(0f, samples[0]);
        Assert.Equal(32767f / 32768f, samples[1], 6);
        Assert.Equal(-1f, samples[2]);
    }

    [Fact]
    public void Pcm16ToFloat_EmptyInput_IsEmpty()
    {
        Assert.Empty(SpeechAudioMath.Pcm16ToFloat(ReadOnlySpan<byte>.Empty));
        Assert.Empty(SpeechAudioMath.Pcm16ToFloat(new byte[] { 1 }));
    }

    [Fact]
    public void DecodeToMono16k_48kStereoFloat_AveragesChannelsAndResamples()
    {
        // 0.1 s at 48 kHz stereo: left 0.25, right 0.75 => mono 0.5 for all 1600 output samples.
        const int frames = 4800;
        var interleaved = new float[frames * 2];
        for (var i = 0; i < frames; i++) { interleaved[i * 2] = 0.25f; interleaved[i * 2 + 1] = 0.75f; }
        var bytes = new byte[interleaved.Length * 4];
        Buffer.BlockCopy(interleaved, 0, bytes, 0, bytes.Length);

        var mono = SpeechAudioMath.DecodeToMono16k(bytes, sourceRate: 48000, channels: 2, bitsPerSample: 32, isFloat: true);

        Assert.Equal(1600, mono.Length);
        Assert.All(mono, value => Assert.Equal(0.5f, value, 4));
    }

    [Fact]
    public void DecodeToMono16k_16kStereoPcm16_AveragesChannels()
    {
        short[] interleaved = { 16384, 16384, -16384, -16384, 8192, 24576, 0, 0 };
        var bytes = new byte[interleaved.Length * 2];
        for (var i = 0; i < interleaved.Length; i++) BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(i * 2, 2), interleaved[i]);

        var mono = SpeechAudioMath.DecodeToMono16k(bytes, 16000, 2, 16, isFloat: false);

        Assert.Equal(4, mono.Length);
        Assert.Equal(0.5f, mono[0], 5);
        Assert.Equal(-0.5f, mono[1], 5);
        Assert.Equal(0.5f, mono[2], 5);
        Assert.Equal(0f, mono[3], 5);
    }

    [Fact]
    public void DecodeToMono16k_24BitAnd32BitPcm_AreSignedAndScaled()
    {
        // 24-bit mono: +0.5, -1.0, 0
        var pcm24 = new byte[]
        {
            0x00, 0x00, 0x40, // 0x400000 = 4194304 / 8388608 = 0.5
            0x00, 0x00, 0x80, // -8388608 = -1.0
            0x00, 0x00, 0x00,
        };
        var mono24 = SpeechAudioMath.DecodeToMono16k(pcm24, 16000, 1, 24, isFloat: false);
        Assert.Equal(3, mono24.Length);
        Assert.Equal(0.5f, mono24[0], 5);
        Assert.Equal(-1f, mono24[1], 5);
        Assert.Equal(0f, mono24[2], 5);

        // 32-bit mono: +0.5, -1.0
        var pcm32 = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(pcm32.AsSpan(0, 4), 0x40000000);
        BinaryPrimitives.WriteInt32LittleEndian(pcm32.AsSpan(4, 4), int.MinValue);
        var mono32 = SpeechAudioMath.DecodeToMono16k(pcm32, 16000, 1, 32, isFloat: false);
        Assert.Equal(0.5f, mono32[0], 5);
        Assert.Equal(-1f, mono32[1], 5);
    }

    [Fact]
    public void DecodeToMono16k_RejectsUnsupportedWidth_AndFloatNon32()
    {
        Assert.Throws<NotSupportedException>(() => SpeechAudioMath.DecodeToMono16k(new byte[2], 16000, 1, 8, isFloat: false));
        Assert.Throws<NotSupportedException>(() => SpeechAudioMath.DecodeToMono16k(new byte[4], 16000, 1, 16, isFloat: true));
        Assert.Throws<ArgumentOutOfRangeException>(() => SpeechAudioMath.DecodeToMono16k(new byte[4], 0, 1, 16, isFloat: false));
    }

    [Fact]
    public void DecodeToMono16k_EmptyBuffer_IsEmpty()
    {
        Assert.Empty(SpeechAudioMath.DecodeToMono16k(ReadOnlySpan<byte>.Empty, 48000, 2, 32, isFloat: true));
    }

    [Fact]
    public void DownmixToMono_AveragesFrames_AndIgnoresTrailingPartialFrame()
    {
        var mono = SpeechAudioMath.DownmixToMono(new[] { 1f, 0f, 0f, 1f, 0.5f }, 2);
        Assert.Equal(2, mono.Length);
        Assert.Equal(0.5f, mono[0], 5);
        Assert.Equal(0.5f, mono[1], 5);
        var monoInput = new[] { 0.25f, -0.5f };
        Assert.Equal(monoInput, SpeechAudioMath.DownmixToMono(monoInput, 1));
    }

    // ---------------------------------------------------------------- resampling

    [Fact]
    public void ResampleLinear_48kTo16k_ProducesExpectedLengthAndPreservesConstant()
    {
        var input = Enumerable.Repeat(0.5f, 4800).ToArray();
        var output = SpeechAudioMath.ResampleLinear(input, 48000);
        Assert.Equal(1600, output.Length);
        Assert.All(output, value => Assert.Equal(0.5f, value, 5));
    }

    [Fact]
    public void ResampleLinear_InterpolatesBetweenNeighbours()
    {
        // 4 Hz -> 3 Hz sample clock: positions 0, 1.333, 2.667 in a ramp.
        var output = SpeechAudioMath.ResampleLinear(new[] { 0f, 1f, 2f, 3f }, sourceRate: 4, targetRate: 3);
        Assert.Equal(3, output.Length);
        Assert.Equal(0f, output[0], 4);
        Assert.Equal(4f / 3f, output[1], 4);
        Assert.Equal(8f / 3f, output[2], 4);
    }

    [Fact]
    public void ResampleLinear_SameRate_CopiesAndHandlesEmpty()
    {
        var input = new[] { 0.1f, -0.2f, 0.3f };
        var output = SpeechAudioMath.ResampleLinear(input, Rate);
        Assert.Equal(input, output);
        Assert.NotSame(input, output);
        Assert.Empty(SpeechAudioMath.ResampleLinear(Array.Empty<float>(), 48000));
        Assert.Throws<ArgumentOutOfRangeException>(() => SpeechAudioMath.ResampleLinear(input, 0));
    }

    [Fact]
    public void ResampleLinear_SineWave_KeepsFrequencyAndAmplitudeApproximately()
    {
        // 440 Hz sine at 48 kHz for 0.25 s, resampled to 16 kHz: RMS ~0.707*amplitude.
        var input = new float[12000];
        for (var i = 0; i < input.Length; i++) input[i] = (float)(0.5 * Math.Sin(2 * Math.PI * 440 * i / 48000.0));
        var output = SpeechAudioMath.ResampleLinear(input, 48000);
        Assert.Equal(4000, output.Length);
        var (rmsDb, peakDb) = SpeechAudioMath.Levels(output);
        Assert.InRange(rmsDb, -10.0, -8.0);
        Assert.InRange(peakDb, -6.5, -5.5);
    }

    // ---------------------------------------------------------------- levels (dBFS)

    [Fact]
    public void Levels_EmptyOrSilent_ReturnFloor()
    {
        Assert.Equal((SpeechAudioMath.SilenceFloorDb, SpeechAudioMath.SilenceFloorDb), SpeechAudioMath.Levels(ReadOnlySpan<float>.Empty));
        Assert.Equal((-96d, -96d), SpeechAudioMath.Levels(new float[800]));
    }

    [Fact]
    public void Levels_ConstantHalfScale_IsMinusSixPointZeroTwoDb()
    {
        var (rmsDb, peakDb) = SpeechAudioMath.Levels(Enumerable.Repeat(0.5f, 800).ToArray());
        Assert.Equal(-6.0206, rmsDb, 3);
        Assert.Equal(-6.0206, peakDb, 3);
    }

    [Fact]
    public void Levels_SineAmplitudeHalf_ReportsRmsAndPeak()
    {
        var samples = new float[16000];
        for (var i = 0; i < samples.Length; i++) samples[i] = (float)(0.5 * Math.Sin(2 * Math.PI * 1000 * i / 16000.0));
        var (rmsDb, peakDb) = SpeechAudioMath.Levels(samples);
        Assert.InRange(rmsDb, -9.2, -8.9);
        Assert.InRange(peakDb, -6.2, -5.9);
    }

    [Fact]
    public void Levels_FullScaleImpulse_PeakIsZeroDb_AndRmsReflectsDutyCycle()
    {
        var (rmsDb, peakDb) = SpeechAudioMath.Levels(new[] { 1f, 0f, 0f, 0f });
        Assert.Equal(0d, peakDb, 5);
        Assert.Equal(-6.0206, rmsDb, 3);
    }

    [Fact]
    public void Levels_NonFiniteSamples_AreTreatedAsSilence_NotNaN()
    {
        var (rmsDb, peakDb) = SpeechAudioMath.Levels(new[] { float.NaN, 0.5f, float.NegativeInfinity });
        Assert.True(double.IsFinite(rmsDb));
        Assert.True(double.IsFinite(peakDb));
        // One 0.5 sample out of three: sqrt(0.25/3) = 0.2887 => -10.79 dB; peak -6.02 dB.
        Assert.InRange(rmsDb, -10.9, -10.7);
        Assert.Equal(-6.0206, peakDb, 3);
    }

    [Fact]
    public void IsVoice_UsesEitherThreshold()
    {
        Assert.False(SpeechAudioMath.IsVoice(-51, -41));
        Assert.True(SpeechAudioMath.IsVoice(-50, -100));
        Assert.True(SpeechAudioMath.IsVoice(-100, -40));
        Assert.False(SpeechAudioMath.IsVoice(double.NaN, double.NaN));
        Assert.False(SpeechAudioMath.IsVoice(-96, -96));
    }

    // ---------------------------------------------------------------- speech bounds, trimming and padding

    private static float[] SineWithSilence(double seconds = 2.0, double start = 0.5, double end = 1.5, double amplitude = 0.5)
    {
        var samples = new float[(int)(Rate * seconds)];
        for (var i = 0; i < samples.Length; i++)
        {
            var t = i / (double)Rate;
            if (t >= start && t < end) samples[i] = (float)(amplitude * Math.Sin(2 * Math.PI * 440 * t));
        }
        return samples;
    }

    [Fact]
    public void TryFindSpeechBounds_Silence_ReturnsFalse()
    {
        Assert.False(SpeechAudioMath.TryFindSpeechBounds(new float[Rate], out var start, out var end));
        Assert.Equal(0, start);
        Assert.Equal(0, end);
        Assert.False(SpeechAudioMath.TryFindSpeechBounds(ReadOnlySpan<float>.Empty, out _, out _));
    }

    [Fact]
    public void TryFindSpeechBounds_ExpandsFirstAndLastVoiceFramesByPreAndPostRoll()
    {
        var samples = SineWithSilence();
        Assert.True(SpeechAudioMath.TryFindSpeechBounds(samples, out var start, out var end));
        Assert.Equal(4000, start);   // 0.5 s - 250 ms pre-roll
        Assert.Equal(28800, end);    // 1.5 s + 300 ms post-roll
        Assert.False(SpeechAudioMath.TryFindSpeechBounds(samples, out _, out _, voiceRmsDb: -5, voicePeakDb: -1));
    }

    [Fact]
    public void PrepareForWhisper_Silence_ReturnsEmpty()
    {
        Assert.Empty(SpeechAudioMath.PrepareForWhisper(new float[Rate]));
        Assert.Empty(SpeechAudioMath.PrepareForWhisper(ReadOnlySpan<float>.Empty));
    }

    [Fact]
    public void PrepareForWhisper_TrimsToSpeech_AndAddsLeadingAndTrailingZeroPadding()
    {
        var samples = SineWithSilence();
        var prepared = SpeechAudioMath.PrepareForWhisper(samples, preRollMilliseconds: 250, postRollMilliseconds: 300,
            leadingPadMilliseconds: 200, trailingPadMilliseconds: 250);

        // body 4000..28800 = 24800 samples; pads 3200 + 4000 = 7200; total 32000.
        Assert.Equal(32000, prepared.Length);
        Assert.All(prepared.AsSpan(0, 3200).ToArray(), value => Assert.Equal(0f, value));
        Assert.All(prepared.AsSpan(32000 - 4000).ToArray(), value => Assert.Equal(0f, value));
        for (var i = 0; i < 24800; i += 97) Assert.Equal(samples[4000 + i], prepared[3200 + i]);
        // Trailing silence beyond the post-roll is gone; the original 2 s recording is not carried over.
        Assert.Equal(samples[8800 - 100], prepared[3200 + (8800 - 100 - 4000)]);
    }

    [Fact]
    public void PrepareForWhisper_RespectsMaxSamples_KeepingSpeechAndPaddingWithinCap()
    {
        var samples = SineWithSilence(seconds: 3.0, start: 0.2, end: 2.8);
        // Cap at 1 s total; first detected frame is at 0.2 s (frame-aligned), pre-roll clamps to 0.
        var prepared = SpeechAudioMath.PrepareForWhisper(samples, leadingPadMilliseconds: 200, trailingPadMilliseconds: 250, maxSamples: 16000);
        Assert.Equal(16000, prepared.Length);
        // Leading pad is still zeros, then immediate speech from the clip start.
        Assert.All(prepared.AsSpan(0, 3200).ToArray(), value => Assert.Equal(0f, value));
        // start clamps to 0, so the 0.2 s of original leading silence is inside the body: speech starts at 3200 + 3200.
        Assert.Equal(0.08596f, prepared[3200 + 3200 + 1], 4);
        // The tail is padding once the 8800-sample body cap is reached (original 0.55 s onward is dropped).
        Assert.All(prepared.AsSpan(3200 + 8800).ToArray(), value => Assert.Equal(0f, value));
    }

    [Fact]
    public void PrepareForWhisper_WhenCapIsSmallerThanPadding_StillReturnsCappedWindow()
    {
        var samples = SineWithSilence();
        var prepared = SpeechAudioMath.PrepareForWhisper(samples, maxSamples: 1000);
        Assert.Equal(1000, prepared.Length);
        // The cap is below the padding, so padding is dropped; with 250 ms pre-roll the capped body starts in silence.
        Assert.All(prepared, value => Assert.Equal(0f, value));
    }

    [Fact]
    public void PadWindow_ClampsIndices_AndValidatesCap()
    {
        var source = new[] { 1f, 2f, 3f, 4f, 5f };
        var output = SpeechAudioMath.PadWindow(source, start: -10, end: 100, leadingPadMilliseconds: 0, trailingPadMilliseconds: 0, maxSamples: 100);
        Assert.Equal(new[] { 1f, 2f, 3f, 4f, 5f }, output);
        Assert.Empty(SpeechAudioMath.PadWindow(source, 3, 3, 0, 0, 100));
        // Cap below the padding alone: padding is dropped and speech starts at the end of the shortened lead.
        var capped = SpeechAudioMath.PadWindow(source, 0, 5, leadingPadMilliseconds: 200, trailingPadMilliseconds: 250, maxSamples: 100);
        Assert.Equal(100, capped.Length);
        Assert.Equal(1f, capped[99]);
        Assert.Throws<ArgumentOutOfRangeException>(() => SpeechAudioMath.PadWindow(source, 0, 5, 0, 0, 0));
    }
}
