namespace HexVoiceAssistant;

/// <summary>
/// Tunables for the local speech stack and the test-only scripted speech seam. Defaults match the
/// hands-free policy thresholds (-50/-40 dBFS) and keep partials timely.
/// </summary>
public sealed record LocalSpeechOptions
{
    /// <summary>Test-only: pushes this fixed text for every push-to-talk press. Inert when unset; empty means silence.</summary>
    public const string PttTextEnvironmentVariable = "HEXVOICE_E2E_LOCAL_SPEECH_PTT_TEXT";

    /// <summary>Test-only: path to a JSON script (or inline JSON) for scripted hands-free sessions. Inert when unset.</summary>
    public const string HandsFreeScriptEnvironmentVariable = "HEXVOICE_E2E_LOCAL_SPEECH_HANDSFREE_SCRIPT";

    public static LocalSpeechOptions Default { get; } = new();

    /// <summary>Whisper CPU threads; 0 chooses half the logical processors, clamped to 2..8.</summary>
    public int Threads { get; init; }

    /// <summary>
    /// Minimum time between starts of tiny-model partial transcriptions. 0.45: 650 -> 200 ms so a new
    /// partial snapshot is always ready as soon as the previous tiny inference finishes (inference is
    /// serialized; a slow inference simply becomes the cadence).
    /// </summary>
    public int PartialIntervalMilliseconds { get; init; } = 200;

    /// <summary>
    /// Maximum tail of the utterance sent to the tiny model for one partial. 0.45: 12 s -> 3 s: keeps the
    /// window near the live speech edge, lets old words (including an earlier non-wake start) slide out
    /// quickly, and avoids re-decoding a long clip for every partial.
    /// </summary>
    public int PartialWindowSeconds { get; init; } = 3;

    /// <summary>Wait for at least this much utterance audio (including pre-roll) before the first partial. 0.45: 450 -> 250 ms.</summary>
    public int PartialMinimumMilliseconds { get; init; } = 250;

    /// <summary>Zero padding appended to a partial so Whisper finishes the last word.</summary>
    public int PartialTrailingPadMilliseconds { get; init; } = 200;

    /// <summary>
    /// Keep refreshing partials for this long after the last voice frame (covers short pauses). 0.45:
    /// 1500 -> 600 ms so a finished utterance reaches its base-final check sooner and late partials do not
    /// compete with the final transcription.
    /// </summary>
    public int PartialTailMilliseconds { get; init; } = 600;

    /// <summary>Maximum hands-free utterance audio kept for coding and the final base.en transcript.</summary>
    public int MaxUtteranceSeconds { get; init; } = 30;

    /// <summary>Maximum push-to-talk recording length; audio beyond this is ignored.</summary>
    public int PushToTalkMaxSeconds { get; init; } = 60;

    /// <summary>Silence kept before the first voice frame of an utterance (also the lead kept while waiting for speech).</summary>
    public int VoicePreRollMilliseconds { get; init; } = 300;

    /// <summary>Silence kept after the last voice frame before Whisper padding is added.</summary>
    public int VoicePostRollMilliseconds { get; init; } = 300;

    /// <summary>Zero padding added before the trimmed utterance for Whisper.</summary>
    public int LeadingSilencePadMilliseconds { get; init; } = 200;

    /// <summary>Zero padding added after the trimmed utterance for Whisper.</summary>
    public int TrailingSilencePadMilliseconds { get; init; } = 250;

    /// <summary>HandsFreePolicy-compatible voice RMS threshold (dBFS).</summary>
    public double VoiceRmsDb { get; init; } = SpeechAudioMath.DefaultVoiceRmsDb;

    /// <summary>HandsFreePolicy-compatible voice peak threshold (dBFS).</summary>
    public double VoicePeakDb { get; init; } = SpeechAudioMath.DefaultVoicePeakDb;

    /// <summary>How long after the last voice frame the utterance is still considered voiced.</summary>
    public int VoiceHangoverMilliseconds { get; init; } = 700;

    /// <summary>Test-only push-to-talk text; null means use the real microphone and Whisper.</summary>
    public string? ScriptedPushToTalkText { get; init; }

    /// <summary>Test-only hands-free script (inline JSON or a file path); null means use the real microphone and Whisper.</summary>
    public string? ScriptedHandsFreeScript { get; init; }

    /// <summary>Reads the test-only environment variables. With none set, returns <see cref="Default"/> (real speech).</summary>
    public static LocalSpeechOptions FromEnvironment()
    {
        var ptt = Environment.GetEnvironmentVariable(PttTextEnvironmentVariable);
        var script = Environment.GetEnvironmentVariable(HandsFreeScriptEnvironmentVariable);
        if (ptt is null && string.IsNullOrWhiteSpace(script)) return Default;
        return Default with
        {
            ScriptedPushToTalkText = ptt,
            ScriptedHandsFreeScript = string.IsNullOrWhiteSpace(script) ? null : script.Trim(),
        };
    }
}
