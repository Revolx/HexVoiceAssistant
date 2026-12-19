using System.Text.Json;

namespace HexVoiceAssistant;

public sealed class AppSettings
{
    public string Theme { get; set; } = "System";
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
    public int SilenceGraceSeconds { get; set; } = 5;
    public string? HandsFreeConsentVersion { get; set; }
    public DateTimeOffset? HandsFreeConsentAcceptedAtUtc { get; set; }
    public bool CompactVolumeBubble { get; set; } = false;
    public string FloatingBubblePosition { get; set; } = OverlayPosition.Default;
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
        File.WriteAllText(temp, json);
        File.Move(temp, AppPaths.SettingsPath, overwrite: true);
    }

    private static void Normalize(AppSettings settings)
    {
        settings.Theme = ThemeCatalog.NormalizeName(settings.Theme);
        settings.ActivationMode = HandsFreeSettings.NormalizeMode(settings.ActivationMode);
        settings.WakePhrase = HandsFreeSettings.NormalizeWakePhrase(settings.WakePhrase);
        settings.StopPhrase = HandsFreeSettings.NormalizeStopPhrase(settings.StopPhrase);
        settings.SilenceGraceSeconds = HandsFreeSettings.NormalizeSilenceGrace(settings.SilenceGraceSeconds);
        settings.FloatingBubblePosition = OverlayPosition.Normalize(settings.FloatingBubblePosition);
    }

}
