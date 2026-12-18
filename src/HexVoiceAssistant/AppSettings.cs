using System.Text.Json;

namespace HexVoiceAssistant;

public sealed class AppSettings
{
    public string Theme { get; set; } = "System";
    public bool MinimizeToTray { get; set; } = true;
    public bool StartAssistantOnLaunch { get; set; } = false;
    public bool CheckForUpdatesOnLaunch { get; set; } = true;
    public bool StartWithWindows { get; set; } = false;
}

public static class SettingsStore
{
    private static readonly string[] Themes = { "System", "Light", "Dark" };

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
            settings.Theme = NormalizeTheme(settings.Theme);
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
        settings.Theme = NormalizeTheme(settings.Theme);
        Directory.CreateDirectory(AppPaths.DataRoot);
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        var temp = AppPaths.SettingsPath + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, AppPaths.SettingsPath, overwrite: true);
    }

    private static string NormalizeTheme(string? theme)
    {
        var match = Themes.FirstOrDefault(t => string.Equals(t, theme?.Trim(), StringComparison.OrdinalIgnoreCase));
        return match ?? "System";
    }
}
