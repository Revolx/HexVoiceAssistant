using System.Text.Json;

namespace HexVoiceAssistant;

/// <summary>0.34 System page views: "Detailed" (default, full dashboard) or "Basic" (essentials only).</summary>
public static class SystemViewSettings
{
    public const string Detailed = "Detailed";
    public const string Basic = "Basic";

    /// <summary>Unknown/missing values fall back to Detailed (backward compatible with pre-0.34 settings files).</summary>
    public static string Normalize(string? value) =>
        string.Equals((value ?? string.Empty).Trim(), Basic, StringComparison.OrdinalIgnoreCase) ? Basic : Detailed;

    public static bool IsBasic(string? value) => Normalize(value) == Basic;
}

public sealed class AppSettings
{
    public string Theme { get; set; } = "System";
    // 0.34 System page view preference ("Detailed" default or "Basic"); persisted in app-settings.json.
    public string SystemViewMode { get; set; } = SystemViewSettings.Detailed;
    // 0.40 Free-tier System Detailed view previews used (0..2, in total for a free profile). Persisted so the limit
    // survives a restart: a missing key in old settings loads as 0, and values above 2 clamp to exhausted.
    public int SystemDetailedPreviewUses { get; set; } = 0;
    // 0.45 Pro activity history: "20" (default: the 20 most recent commands) or "Unlimited" (every command until the app
    // exits; in memory only). Free always keeps the 2-entry preview. Missing/unknown values load as "20".
    public string ProHistoryMode { get; set; } = FreeTierPolicy.ProHistoryRecentMode;
    // Custom accent theme: canonical #RRGGBB strings, a gradient flag and the base palette ("Dark" or "Light").
    public string CustomAccentColor { get; set; } = ThemeColor.DefaultAccentHex;
    public string CustomAccentGradientColor { get; set; } = ThemeColor.DefaultGradientEndHex;
    public bool CustomAccentGradient { get; set; } = false;
    public string CustomThemeBase { get; set; } = ThemeCatalog.DefaultCustomBase;
    public bool MinimizeToTray { get; set; } = true;
    public bool StartAssistantOnLaunch { get; set; } = false;
    public bool CheckForUpdatesOnLaunch { get; set; } = true;
    public bool StartWithWindows { get; set; } = false;
    public string? AcceptedLicenseVersion { get; set; }
    public string? AcceptedLicenseFingerprint { get; set; }
    public DateTimeOffset? LicenseAcceptedAtUtc { get; set; }
    public string ActivationMode { get; set; } = HandsFreeSettings.PushToTalk;
    public string WakePhrase { get; set; } = HandsFreeSettings.DefaultWakePhrase;
    public string StopPhrase { get; set; } = HandsFreeSettings.DefaultStopPhrase;
    // 0.48 wake matching: "strict" (default for existing and new profiles: exact normalized phrase only),
    // "balanced" (old fuzzy near-homophone tolerance, no prefix family) or "broad" (old fuzzy + prefix family).
    // Persisted as "WakeSensitivity"; missing/unknown values normalize to Strict. Read when hands-free starts.
    public string WakeSensitivity { get; set; } = HandsFreeSettings.DefaultWakeSensitivity;
    // 0.48 speaker playback echo guard: when true (default), wake detection pauses while audio is audible on the
    // default render endpoint (Core Audio peak meter), so music/videos on this PC cannot trigger the wake phrase.
    // Commands from a session that is already awake keep working. Persisted as "IgnoreSpeakerAudio"; default true.
    public bool IgnoreSpeakerAudio { get; set; } = true;
    // Auto-endpoint after speech stops (ms). The old "SilenceGraceSeconds" key is ignored on load on purpose:
    // existing 3-10 s presets do not carry over. New installs default to 1250 ms since 0.47.0 (500 ms in
    // 0.25.0-0.46.x, 750 ms in 0.24.x); SettingsStore one-time migrations move the old defaults to the new one
    // when LastRunVersion predates the change (0.24.x 750 -> 500 before 0.25.0; 500 -> 1250 before 0.47.0).
    public int SilenceGraceMilliseconds { get; set; } = HandsFreeSettings.DefaultSilenceGraceMilliseconds;
    public string? HandsFreeConsentVersion { get; set; }
    public DateTimeOffset? HandsFreeConsentAcceptedAtUtc { get; set; }
    public bool CompactVolumeBubble { get; set; } = false;
    // 0.42 Smart local actions (beta): opt-in on-device intent parser for allowlisted app-setting voice changes.
    // Default OFF so the normal voice command path is completely unchanged until the user turns it on in Settings.
    public bool SmartActionsEnabled { get; set; } = false;
    public string FloatingBubblePosition { get; set; } = OverlayPosition.Default;
    // 0.33 Screenshots settings: "Built-in" (default) or "ShareX" for immediate/delayed built-in screenshot commands;
    // the ask-what-to-capture prompt applies to the Built-in tool only (default on).
    public string ScreenshotTool { get; set; } = ScreenshotSettings.BuiltIn;
    public bool ScreenshotAskWhatToCapture { get; set; } = true;
    // Push-to-talk chord in canonical form (for example "ctrl+alt" or "ctrl+shift+space"). Hex's own
    // dictation_hotkey is deliberately NOT stored or synced here: it is managed separately in Settings and
    // must never be set to the same chord as push-to-talk. (0.23.0's SyncHexDictationShortcut is gone; old
    // JSON that still contains it is simply ignored on load.)
    public string PushToTalkShortcut { get; set; } = HotkeyChord.DefaultCanonical;
    // 0.46 Speech engine preference: "local" (default: bundled local Whisper models) or "hex" (installed Hex app's
    // local dictation / local API). Read once per app run through SpeechEnginePolicy (env/test overrides still win);
    // the choice applies after the app restarts. "SpeechEngine" is the persisted JSON key.
    public string SpeechEngine { get; set; } = SpeechEnginePolicy.DefaultPreferenceValue;
    // 0.41 local speech: stable WASAPI endpoint id of the chosen microphone, or null for the system default.
    // Stored by id (not display name) so renamed/duplicated devices keep the same selection; applies to
    // push-to-talk and hands-free. Read through SpeechMicrophones.LoadSelectedDeviceId().
    public string? SpeechMicrophoneDevice { get; set; }
    // 0.44 Sounds & notifications: app cues and timer notification (on by default, Windows system sounds for
    // "Default"; Soft/Chime are generated in memory; Custom plays a validated .wav path and falls back to Default).
    // ShowTrayNotifications gates the system tray balloon popups (Windows supplies those popups' own sound).
    public bool SoundsEnabled { get; set; } = true;
    public string SoundStyle { get; set; } = SoundStyles.Default;
    public string? CustomSoundPath { get; set; }
    public bool ShowTrayNotifications { get; set; } = true;
    public string? LastRunVersion { get; set; }
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(AppPaths.SettingsPath)) return new AppSettings();
            var json = File.ReadAllText(AppPaths.SettingsPath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            Normalize(settings);
            if (MigrateSilenceGraceDefault(settings))
                AppLog.Info("SETTINGS_MIGRATED: silenceGrace=" + settings.SilenceGraceMilliseconds + " from=" + settings.LastRunVersion);
            return settings;
        }
        catch (Exception ex)
        {
            AppLog.Error("SETTINGS_LOAD_FAILED: " + ex.Message);
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings)
    {
        Normalize(settings);
        Directory.CreateDirectory(AppPaths.DataRoot);
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        var temp = AppPaths.SettingsPath + ".tmp";
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                File.WriteAllText(temp, json);
                File.Move(temp, AppPaths.SettingsPath, overwrite: true);
                return;
            }
            catch (Exception ex) when (attempt < 5 && ex is IOException or UnauthorizedAccessException)
            {
                // A reader (antivirus, a test polling the file) can briefly hold the destination open and make the
                // atomic replace fail. Retry a few times with a short backoff so a transient lock does not lose the save.
                Thread.Sleep(30 * (attempt + 1));
            }
        }
    }

    /// <summary>The first version whose new-install default for silence grace was 500 ms (0.24.x shipped 750 ms).</summary>
    internal static readonly Version SilenceGraceDefaultMigrationVersion = new(0, 25, 0, 0);

    /// <summary>The first version whose new-install default for silence grace is 1250 ms (0.25-0.46 shipped 500 ms).</summary>
    internal static readonly Version SilenceGraceDefault1250MigrationVersion = new(0, 47, 0, 0);

    /// <summary>
    /// One-time migrations for the silence-grace default, chained oldest first:
    /// 0.24.x built-in default 750 ms -> 500 ms for profiles older than 0.25.0, then the 0.25.0-0.46.x built-in
    /// default 500 ms -> the 0.47.0 default 1250 ms for profiles older than 0.47.0. Only the old built-in
    /// defaults move; any other configured value (for example 250, 750 on a 0.25+ profile, 1000 or 7000 ms) is
    /// preserved. A user who deliberately picked an old default (750 ms before 0.25.0, or 500 ms before 0.47.0)
    /// cannot be told apart from that default and moves too. A recorded LastRunVersion is required, so fresh
    /// installs (already 1250 ms), fixtures without a version and already-migrated profiles are untouched. A 0.24
    /// profile with the old 750 ms default chains through 500 ms to 1250 ms in one load.
    /// </summary>
    internal static bool MigrateSilenceGraceDefault(AppSettings settings)
    {
        if (!VersionUtil.TryParseTag(settings.LastRunVersion, out var lastSeen)) return false;
        var version = VersionUtil.Normalize(lastSeen);
        var changed = false;

        if (version < SilenceGraceDefaultMigrationVersion
            && settings.SilenceGraceMilliseconds == HandsFreeSettings.LegacyDefaultSilenceGraceMilliseconds)
        {
            settings.SilenceGraceMilliseconds = HandsFreeSettings.PreviousDefaultSilenceGraceMilliseconds;
            changed = true;
        }

        if (version < SilenceGraceDefault1250MigrationVersion
            && settings.SilenceGraceMilliseconds == HandsFreeSettings.PreviousDefaultSilenceGraceMilliseconds)
        {
            settings.SilenceGraceMilliseconds = HandsFreeSettings.DefaultSilenceGraceMilliseconds;
            changed = true;
        }

        return changed;
    }

    private static void Normalize(AppSettings settings)
    {
        settings.Theme = ThemeCatalog.NormalizeName(settings.Theme);
        settings.SystemViewMode = SystemViewSettings.Normalize(settings.SystemViewMode);
        settings.SystemDetailedPreviewUses = FreeTierPolicy.NormalizeDetailedPreviewUses(settings.SystemDetailedPreviewUses);
        settings.ProHistoryMode = FreeTierPolicy.NormalizeProHistoryMode(settings.ProHistoryMode);
        settings.CustomAccentColor = ThemeColor.NormalizeHex(settings.CustomAccentColor, ThemeColor.DefaultAccentHex);
        settings.CustomAccentGradientColor = ThemeColor.NormalizeHex(settings.CustomAccentGradientColor, ThemeColor.DefaultGradientEndHex);
        settings.CustomThemeBase = ThemeCatalog.NormalizeCustomBase(settings.CustomThemeBase);
        settings.ActivationMode = HandsFreeSettings.NormalizeMode(settings.ActivationMode);
        settings.WakePhrase = HandsFreeSettings.NormalizeWakePhrase(settings.WakePhrase);
        settings.StopPhrase = HandsFreeSettings.NormalizeStopPhrase(settings.StopPhrase);
        settings.WakeSensitivity = HandsFreeSettings.NormalizeWakeSensitivity(settings.WakeSensitivity);
        settings.SilenceGraceMilliseconds = HandsFreeSettings.NormalizeSilenceGrace(settings.SilenceGraceMilliseconds);
        settings.FloatingBubblePosition = OverlayPosition.Normalize(settings.FloatingBubblePosition);
        settings.ScreenshotTool = ScreenshotSettings.NormalizeTool(settings.ScreenshotTool);
        settings.PushToTalkShortcut = HotkeyChord.Normalize(settings.PushToTalkShortcut);
        settings.SpeechEngine = SpeechEnginePolicy.NormalizePreference(settings.SpeechEngine);
        settings.SpeechMicrophoneDevice = SpeechMicrophones.NormalizeDeviceId(settings.SpeechMicrophoneDevice);
        settings.SoundStyle = SoundStyles.Normalize(settings.SoundStyle);
        settings.CustomSoundPath = string.IsNullOrWhiteSpace(settings.CustomSoundPath) ? null : settings.CustomSoundPath.Trim();
    }

}
