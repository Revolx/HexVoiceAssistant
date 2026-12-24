using System.Buffers.Binary;

namespace HexVoiceAssistant;

/// <summary>
/// Pure audio maths for the 0.41 local speech stack: 16 kHz mono float samples in, Whisper samples out.
/// No I/O, no NAudio, no platform state; everything here is unit-testable without a microphone.
/// </summary>
public static class SpeechAudioMath
{
    public const int SampleRate = 16000;
    public const int BitsPerSample = 16;
    public const int BytesPerSample = BitsPerSample / 8;
    public const int FrameMilliseconds = 20;
    public const double DefaultVoiceRmsDb = -50d;
    public const double DefaultVoicePeakDb = -40d;
    public const double SilenceFloorDb = -96d;

    /// <summary>Converts little-endian 16-bit PCM to samples in [-1, 1). An odd trailing byte is ignored.</summary>
    public static float[] Pcm16ToFloat(ReadOnlySpan<byte> pcm)
    {
        var frames = pcm.Length / BytesPerSample;
        var samples = new float[frames];
        for (var i = 0; i < frames; i++)
            samples[i] = BinaryPrimitives.ReadInt16LittleEndian(pcm.Slice(i * BytesPerSample, BytesPerSample)) / 32768f;
        return samples;
    }

    /// <summary>
    /// Decodes one raw capture buffer (16/24/32-bit PCM or 32-bit float, any channel count and sample rate)
    /// into the 16 kHz mono float pipeline. Interleaved channels are averaged and then linearly resampled.
    /// </summary>
    public static float[] DecodeToMono16k(ReadOnlySpan<byte> buffer, int sourceRate, int channels, int bitsPerSample, bool isFloat)
    {
        if (sourceRate <= 0) throw new ArgumentOutOfRangeException(nameof(sourceRate));
        if (channels <= 0) throw new ArgumentOutOfRangeException(nameof(channels));
        if (bitsPerSample is not (16 or 24 or 32))
            throw new NotSupportedException("Unsupported capture sample width: " + bitsPerSample + " bits.");
        if (isFloat && bitsPerSample != 32)
            throw new NotSupportedException("Floating-point capture must be 32-bit.");

        var bytesPerSample = bitsPerSample / 8;
        var frameBytes = bytesPerSample * channels;
        var frames = buffer.Length / frameBytes;
        if (frames == 0) return Array.Empty<float>();

        var mono = new float[frames];
        for (var frame = 0; frame < frames; frame++)
        {
            double sum = 0;
            for (var channel = 0; channel < channels; channel++)
            {
                var offset = ((frame * channels) + channel) * bytesPerSample;
                float value;
                if (isFloat)
                {
                    value = BinaryPrimitives.ReadSingleLittleEndian(buffer.Slice(offset, 4));
                }
                else if (bitsPerSample == 16)
                {
                    value = BinaryPrimitives.ReadInt16LittleEndian(buffer.Slice(offset, 2)) / 32768f;
                }
                else if (bitsPerSample == 24)
                {
                    var raw = buffer[offset] | (buffer[offset + 1] << 8) | ((sbyte)buffer[offset + 2] << 16);
                    value = raw / 8388608f;
                }
                else
                {
                    value = BinaryPrimitives.ReadInt32LittleEndian(buffer.Slice(offset, 4)) / 2147483648f;
                }
                if (float.IsFinite(value)) sum += value;
            }
            mono[frame] = (float)(sum / channels);
        }
        return ResampleLinear(mono, sourceRate, SampleRate);
    }

    /// <summary>Averages interleaved channels to mono. Trailing partial frames are ignored.</summary>
    public static float[] DownmixToMono(ReadOnlySpan<float> interleaved, int channels)
    {
        if (channels <= 0) throw new ArgumentOutOfRangeException(nameof(channels));
        if (channels == 1) return interleaved.ToArray();
        var frames = interleaved.Length / channels;
        if (frames == 0) return Array.Empty<float>();
        var mono = new float[frames];
        for (var frame = 0; frame < frames; frame++)
        {
            double sum = 0;
            for (var channel = 0; channel < channels; channel++)
            {
                var value = interleaved[(frame * channels) + channel];
                if (float.IsFinite(value)) sum += value;
            }
            mono[frame] = (float)(sum / channels);
        }
        return mono;
    }

    /// <summary>
    /// Linear-interpolation resampler for speech. Sufficient for 44.1/48 kHz microphone formats down to 16 kHz;
    /// no anti-alias filter is applied because the high band carries no information the recogniser needs.
    /// </summary>
    public static float[] ResampleLinear(ReadOnlySpan<float> mono, int sourceRate, int targetRate = SampleRate)
    {
        if (sourceRate <= 0) throw new ArgumentOutOfRangeException(nameof(sourceRate));
        if (targetRate <= 0) throw new ArgumentOutOfRangeException(nameof(targetRate));
        if (mono.Length == 0) return Array.Empty<float>();
        if (sourceRate == targetRate) return mono.ToArray();

        var outputLength = (int)Math.Round(mono.Length * (double)targetRate / sourceRate, MidpointRounding.AwayFromZero);
        if (outputLength <= 0) outputLength = 1;
        var result = new float[outputLength];
        var step = (double)sourceRate / targetRate;
        for (var i = 0; i < outputLength; i++)
        {
            var position = i * step;
            var index = (int)position;
            if (index >= mono.Length - 1)
            {
                result[i] = mono[mono.Length - 1];
                continue;
            }
            var fraction = (float)(position - index);
            result[i] = mono[index] + ((mono[index + 1] - mono[index]) * fraction);
        }
        return result;
    }

    /// <summary>
    /// RMS and peak level of a window in dBFS. Silent or empty windows report <see cref="SilenceFloorDb"/>.
    /// Non-finite samples count as silence.
    /// </summary>
    public static (double RmsDb, double PeakDb) Levels(ReadOnlySpan<float> samples)
    {
        if (samples.Length == 0) return (SilenceFloorDb, SilenceFloorDb);
        double sum = 0;
        double peak = 0;
        for (var i = 0; i < samples.Length; i++)
        {
            var value = samples[i];
            if (!float.IsFinite(value)) continue;
            sum += (double)value * value;
            var magnitude = Math.Abs(value);
            if (magnitude > peak) peak = magnitude;
        }
        var rms = Math.Sqrt(sum / samples.Length);
        return (ToDb(rms), ToDb(peak));
    }

    private static double ToDb(double amplitude) =>
        amplitude <= 0 ? SilenceFloorDb : Math.Clamp(20d * Math.Log10(amplitude), SilenceFloorDb, 0d);

    /// <summary>Voice activity rule shared with <see cref="HandsFreeOptions"/>: either level at/above its threshold.</summary>
    public static bool IsVoice(double rmsDb, double peakDb, double voiceRmsDb = DefaultVoiceRmsDb, double voicePeakDb = DefaultVoicePeakDb) =>
        rmsDb >= voiceRmsDb || peakDb >= voicePeakDb;

    /// <summary>
    /// Finds the first and last 20 ms frame that crosses the voice thresholds and expands the range by the
    /// pre/post-roll. Returns false for silence. The range is a sample index range [start, end).
    /// </summary>
    public static bool TryFindSpeechBounds(
        ReadOnlySpan<float> samples,
        out int startSample,
        out int endSample,
        double voiceRmsDb = DefaultVoiceRmsDb,
        double voicePeakDb = DefaultVoicePeakDb,
        int frameMilliseconds = FrameMilliseconds,
        int preRollMilliseconds = 250,
        int postRollMilliseconds = 300)
    {
        startSample = 0;
        endSample = 0;
        if (samples.Length == 0) return false;
        if (frameMilliseconds <= 0) throw new ArgumentOutOfRangeException(nameof(frameMilliseconds));
        var frame = Math.Max(1, SampleRate * frameMilliseconds / 1000);
        var first = -1;
        var last = -1;
        for (var offset = 0; offset < samples.Length; offset += frame)
        {
            var count = Math.Min(frame, samples.Length - offset);
            var (rms, peak) = Levels(samples.Slice(offset, count));
            if (!IsVoice(rms, peak, voiceRmsDb, voicePeakDb)) continue;
            if (first < 0) first = offset;
            last = offset + count;
        }
        if (first < 0) return false;
        startSample = Math.Max(0, first - (SampleRate * Math.Max(0, preRollMilliseconds) / 1000));
        endSample = Math.Min(samples.Length, last + (SampleRate * Math.Max(0, postRollMilliseconds) / 1000));
        return true;
    }

    /// <summary>
    /// Turns a recorded utterance into Whisper input: detects speech (empty for silence), keeps at most
    /// pre/post-roll around it, then adds symmetric zero padding and enforces a total length cap.
    /// </summary>
    public static float[] PrepareForWhisper(
        ReadOnlySpan<float> samples,
        double voiceRmsDb = DefaultVoiceRmsDb,
        double voicePeakDb = DefaultVoicePeakDb,
        int preRollMilliseconds = 250,
        int postRollMilliseconds = 300,
        int leadingPadMilliseconds = 200,
        int trailingPadMilliseconds = 250,
        int maxSamples = SampleRate * 60)
    {
        if (!TryFindSpeechBounds(samples, out var start, out var end, voiceRmsDb, voicePeakDb, FrameMilliseconds, preRollMilliseconds, postRollMilliseconds))
            return Array.Empty<float>();
        return PadWindow(samples, start, end, leadingPadMilliseconds, trailingPadMilliseconds, maxSamples);
    }

    /// <summary>
    /// Copies <paramref name="source"/>[start, end) with leading/trailing zero padding, capped at
    /// <paramref name="maxSamples"/> total samples. The speech body takes priority over padding.
    /// </summary>
    public static float[] PadWindow(
        ReadOnlySpan<float> source,
        int start,
        int end,
        int leadingPadMilliseconds,
        int trailingPadMilliseconds,
        int maxSamples)
    {
        if (maxSamples <= 0) throw new ArgumentOutOfRangeException(nameof(maxSamples));
        start = Math.Clamp(start, 0, source.Length);
        end = Math.Clamp(end, start, source.Length);
        var bodyLength = end - start;
        if (bodyLength == 0) return Array.Empty<float>();
        var leading = Math.Max(0, SampleRate * leadingPadMilliseconds / 1000);
        var trailing = Math.Max(0, SampleRate * trailingPadMilliseconds / 1000);
        var allowedBody = Math.Max(0, maxSamples - leading - trailing);
        if (bodyLength > allowedBody)
        {
            bodyLength = allowedBody;
            if (bodyLength == 0)
            {
                // The cap is smaller than the padding alone: keep the speech start and drop the padding.
                leading = Math.Min(leading, Math.Max(0, maxSamples - 1));
                trailing = 0;
                bodyLength = Math.Min(end - start, maxSamples - leading);
                if (bodyLength <= 0) return Array.Empty<float>();
            }
        }
        var result = new float[leading + bodyLength + trailing];
        source.Slice(start, bodyLength).CopyTo(result.AsSpan(leading, bodyLength));
        return result;
    }
}
