namespace HexVoiceAssistant;

/// <summary>Which speech backend the app should use for capture and transcription.</summary>
public enum SpeechEngineMode
{
    /// <summary>Bundled, fully local Whisper.net + NAudio stack (the default; no Hex, no network).</summary>
    Local,

    /// <summary>Legacy Hex CLI / Hex local API path, kept only for existing harnesses and explicit opt-in.</summary>
    Hex,
}

/// <summary>
/// Chooses between the bundled local speech stack and the legacy Hex integration.
/// <para>
/// Rules, in order: <c>HEXVOICE_E2E_SPEECH_ENGINE=hex</c> selects Hex; <c>HEXVOICE_E2E_SPEECH_ENGINE=local</c>
/// selects Local even when a Hex path is configured; otherwise a non-empty <c>HEXVOICE_HEX_PATH</c> selects
/// Hex (existing fake-Hex harnesses set it); in every other case the default is Local.
/// </para>
/// </summary>
public static class SpeechEnginePolicy
{
    public const string HexPathEnvironmentVariable = "HEXVOICE_HEX_PATH";
    public const string EngineOverrideEnvironmentVariable = "HEXVOICE_E2E_SPEECH_ENGINE";
    public const string LocalValue = "local";
    public const string HexValue = "hex";

    /// <summary>Resolves the engine from the process environment.</summary>
    public static SpeechEngineMode Resolve() => Resolve(
        Environment.GetEnvironmentVariable(HexPathEnvironmentVariable),
        Environment.GetEnvironmentVariable(EngineOverrideEnvironmentVariable));

    /// <summary>Pure resolution from already-read values; unit-testable without touching the environment.</summary>
    public static SpeechEngineMode Resolve(string? hexPath, string? engineOverride)
    {
        var overrideValue = engineOverride?.Trim();
        if (string.Equals(overrideValue, HexValue, StringComparison.OrdinalIgnoreCase)) return SpeechEngineMode.Hex;
        if (string.Equals(overrideValue, LocalValue, StringComparison.OrdinalIgnoreCase)) return SpeechEngineMode.Local;
        return string.IsNullOrWhiteSpace(hexPath) ? SpeechEngineMode.Local : SpeechEngineMode.Hex;
    }

    /// <summary>True when the legacy Hex path has been explicitly selected; false by default.</summary>
    public static bool UsesLegacyHex => Resolve() == SpeechEngineMode.Hex;

    /// <summary>Metadata-only description suitable for a log line.</summary>
    public static string Describe(SpeechEngineMode mode) =>
        mode == SpeechEngineMode.Hex ? "engine=hex (legacy)" : "engine=local (bundled whisper.cpp)";
}
