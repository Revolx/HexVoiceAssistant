namespace HexVoiceAssistant;

/// <summary>Which speech backend the app should use for capture and transcription.</summary>
public enum SpeechEngineMode
{
    /// <summary>Bundled, fully local Whisper.net + NAudio stack (the default; no Hex, no network).</summary>
    Local,

    /// <summary>Legacy Hex CLI / Hex local API path, kept for existing harnesses and the optional "Hex (installed)" setting.</summary>
    Hex,
}

/// <summary>
/// Chooses between the bundled local speech stack and the legacy Hex integration.
/// <para>
/// 0.46 adds a persisted Settings preference (<see cref="AppSettings.SpeechEngine"/>, "local" default or "hex").
/// Rules, in order: <c>HEXVOICE_E2E_SPEECH_ENGINE=hex|local</c> (test override) wins; a non-empty
/// <c>HEXVOICE_HEX_PATH</c> selects Hex (existing fake-Hex harnesses set it); otherwise the saved preference
/// selects Hex only when Hex is actually installed (<see cref="HexCli.Locate"/> found it), falling back to
/// Local when it is not. In every other case the default is Local. The saved preference is read once per app
/// run (<see cref="StartupPreference"/>) so UI and engine never disagree: changing it in Settings applies
/// after restarting the app. Environment overrides are evaluated live, as before.
/// </para>
/// </summary>
public static class SpeechEnginePolicy
{
    public const string HexPathEnvironmentVariable = "HEXVOICE_HEX_PATH";
    public const string EngineOverrideEnvironmentVariable = "HEXVOICE_E2E_SPEECH_ENGINE";
    /// <summary>Test-only seam: set to "0" to simulate "Hex is not installed" without touching the real install.</summary>
    public const string HexInstalledOverrideEnvironmentVariable = "HEXVOICE_E2E_HEX_INSTALLED";
    public const string LocalValue = "local";
    public const string HexValue = "hex";

    /// <summary>Default persisted preference: the bundled local Whisper models.</summary>
    public const string DefaultPreferenceValue = LocalValue;

    private static readonly object PreferenceGate = new();
    private static bool _startupPreferenceRead;
    private static string _startupPreference = DefaultPreferenceValue;

    /// <summary>
    /// Normalizes the persisted SpeechEngine preference: "hex" (case-insensitive, trimmed) or "local" for
    /// every other value (missing, empty, unknown). Keeps old settings files on the local default.
    /// </summary>
    public static string NormalizePreference(string? value) =>
        string.Equals((value ?? string.Empty).Trim(), HexValue, StringComparison.OrdinalIgnoreCase) ? HexValue : LocalValue;

    /// <summary>Reads and normalizes the saved preference from app-settings.json (no environment override applied).</summary>
    public static string LoadPreference() => NormalizePreference(SettingsStore.Load().SpeechEngine);

    /// <summary>
    /// The saved preference for THIS app run, read once from settings at first use. Changing the Settings choice
    /// takes effect after the app restarts; env/test overrides are checked live in <see cref="Resolve()"/> and win.
    /// </summary>
    public static string StartupPreference
    {
        get
        {
            lock (PreferenceGate)
            {
                if (!_startupPreferenceRead)
                {
                    _startupPreference = LoadPreference();
                    _startupPreferenceRead = true;
                }

                return _startupPreference;
            }
        }
    }

    /// <summary>Test-only: forget the cached startup preference so the next Resolve re-reads settings.</summary>
    internal static void ResetStartupPreferenceForTests()
    {
        lock (PreferenceGate)
        {
            _startupPreferenceRead = false;
            _startupPreference = DefaultPreferenceValue;
        }
    }

    /// <summary>
    /// 0.55: updates the cached startup preference for THIS run (marking it as read) so the Settings UI and any
    /// later <see cref="Resolve()"/> call agree with the engine the service switched to after an automatic
    /// no-live-text fallback. Does not write app-settings.json; see <see cref="PersistFallbackPreference"/>.
    /// </summary>
    public static void SetStartupPreference(string? preference)
    {
        lock (PreferenceGate)
        {
            _startupPreference = NormalizePreference(preference);
            _startupPreferenceRead = true;
        }
    }

    /// <summary>
    /// 0.55: persists SpeechEngine="local" after the automatic Hex -> built-in hands-free fallback so the next
    /// launch starts on the bundled engine instead of repeating the no-partials error. Keeps every other saved
    /// setting. Returns true when the saved preference was updated and false when the settings file could not be
    /// written; never throws. An environment/test override still wins over the saved preference at Resolve time.
    /// </summary>
    public static bool PersistFallbackPreference()
    {
        try
        {
            var settings = SettingsStore.Load();
            settings.SpeechEngine = LocalValue;
            SettingsStore.Save(settings);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>True when the Hex CLI exists on this PC (HEXVOICE_HEX_PATH, %APPDATA%\hex\bin, or PATH).</summary>
    public static bool HexInstalled()
    {
        // Test-only seam so a quiet harness can exercise the graceful fallback on a PC that has a real Hex install.
        if (string.Equals(Environment.GetEnvironmentVariable(HexInstalledOverrideEnvironmentVariable)?.Trim(), "0", StringComparison.Ordinal))
            return false;
        return HexCli.Locate() is not null;
    }

    /// <summary>True when an environment/test variable is currently overriding the saved preference.</summary>
    public static bool HasEnvironmentOverride()
    {
        var overrideValue = Environment.GetEnvironmentVariable(EngineOverrideEnvironmentVariable)?.Trim();
        if (string.Equals(overrideValue, HexValue, StringComparison.OrdinalIgnoreCase)
            || string.Equals(overrideValue, LocalValue, StringComparison.OrdinalIgnoreCase))
            return true;
        return !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(HexPathEnvironmentVariable));
    }

    /// <summary>Resolves the engine from the process environment and the saved preference.</summary>
    public static SpeechEngineMode Resolve() => Resolve(
        Environment.GetEnvironmentVariable(HexPathEnvironmentVariable),
        Environment.GetEnvironmentVariable(EngineOverrideEnvironmentVariable),
        StartupPreference,
        HexInstalled());

    /// <summary>
    /// Pure resolution from already-read values; unit-testable without touching the environment or files.
    /// Test override wins, then HEXVOICE_HEX_PATH (existing fake-Hex harnesses), then the saved preference
    /// when Hex is actually installed; everything else is the bundled local default.
    /// </summary>
    public static SpeechEngineMode Resolve(string? hexPath, string? engineOverride, string? enginePreference, bool hexInstalled)
    {
        var overrideValue = engineOverride?.Trim();
        if (string.Equals(overrideValue, HexValue, StringComparison.OrdinalIgnoreCase)) return SpeechEngineMode.Hex;
        if (string.Equals(overrideValue, LocalValue, StringComparison.OrdinalIgnoreCase)) return SpeechEngineMode.Local;
        if (!string.IsNullOrWhiteSpace(hexPath)) return SpeechEngineMode.Hex;
        if (hexInstalled && string.Equals(NormalizePreference(enginePreference), HexValue, StringComparison.OrdinalIgnoreCase))
            return SpeechEngineMode.Hex;
        return SpeechEngineMode.Local;
    }

    /// <summary>Legacy two-value overload (environment-only: HEXVOICE_HEX_PATH selects Hex, as before 0.46).</summary>
    public static SpeechEngineMode Resolve(string? hexPath, string? engineOverride) =>
        Resolve(hexPath, engineOverride, null, hexInstalled: false);

    /// <summary>True when the legacy Hex path has been selected for this run; false by default.</summary>
    public static bool UsesLegacyHex => Resolve() == SpeechEngineMode.Hex;

    /// <summary>Metadata-only description suitable for a log line.</summary>
    public static string Describe(SpeechEngineMode mode) =>
        mode == SpeechEngineMode.Hex ? "engine=hex (legacy)" : "engine=local (bundled whisper.cpp)";
}
