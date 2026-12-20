using System.Text.Json;

namespace HexVoiceAssistant;

public sealed class AppSettings
{
    public string Theme { get; set; } = "System";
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
    // Auto-endpoint after speech stops (ms). The old "SilenceGraceSeconds" key is ignored on load on purpose:
    // existing 3-10 s presets do not carry over, so the 750 ms automatic default applies after upgrading.
    public int SilenceGraceMilliseconds { get; set; } = HandsFreeSettings.DefaultSilenceGraceMilliseconds;
    public string? HandsFreeConsentVersion { get; set; }
    public DateTimeOffset? HandsFreeConsentAcceptedAtUtc { get; set; }
    public bool CompactVolumeBubble { get; set; } = false;
    public string FloatingBubblePosition { get; set; } = OverlayPosition.Default;
    // Push-to-talk chord in canonical form (for example "ctrl+alt" or "ctrl+shift+space"). Hex's own
    // dictation_hotkey is deliberately NOT stored or synced here: it is managed separately in Settings and
    // must never be set to the same chord as push-to-talk. (0.23.0's SyncHexDictationShortcut is gone; old
    // JSON that still contains it is simply ignored on load.)
    public string PushToTalkShortcut { get; set; } = HotkeyChord.DefaultCanonical;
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

    private static void Normalize(AppSettings settings)
    {
        settings.Theme = ThemeCatalog.NormalizeName(settings.Theme);
        settings.CustomAccentColor = ThemeColor.NormalizeHex(settings.CustomAccentColor, ThemeColor.DefaultAccentHex);
        settings.CustomAccentGradientColor = ThemeColor.NormalizeHex(settings.CustomAccentGradientColor, ThemeColor.DefaultGradientEndHex);
        settings.CustomThemeBase = ThemeCatalog.NormalizeCustomBase(settings.CustomThemeBase);
        settings.ActivationMode = HandsFreeSettings.NormalizeMode(settings.ActivationMode);
        settings.WakePhrase = HandsFreeSettings.NormalizeWakePhrase(settings.WakePhrase);
        settings.StopPhrase = HandsFreeSettings.NormalizeStopPhrase(settings.StopPhrase);
        settings.SilenceGraceMilliseconds = HandsFreeSettings.NormalizeSilenceGrace(settings.SilenceGraceMilliseconds);
        settings.FloatingBubblePosition = OverlayPosition.Normalize(settings.FloatingBubblePosition);
        settings.PushToTalkShortcut = HotkeyChord.Normalize(settings.PushToTalkShortcut);
    }

}
