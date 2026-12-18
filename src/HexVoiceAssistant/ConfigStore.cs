using System.Text.Json;

namespace HexVoiceAssistant;

public static class ConfigStore
{
    private const string EmbeddedResourceName = "HexVoiceAssistant.config.applications.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static string GetEmbeddedJson()
    {
        using var stream = typeof(ConfigStore).Assembly.GetManifestResourceStream(EmbeddedResourceName)
            ?? throw new InvalidDataException("The embedded default applications.json is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static AppCatalog ParseCatalog(string json)
    {
        AppConfig? config;
        try
        {
            config = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Invalid JSON: " + ex.Message, ex);
        }
        if (config is null) throw new InvalidDataException("The configuration file is empty.");
        return new AppCatalog(config);
    }

    public static AppCatalog LoadEmbeddedCatalog() => ParseCatalog(GetEmbeddedJson());

    public static void EnsureDefaultConfig()
    {
        try
        {
            var directory = Path.GetDirectoryName(AppPaths.ConfigPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            if (!File.Exists(AppPaths.ConfigPath))
                File.WriteAllText(AppPaths.ConfigPath, GetEmbeddedJson());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException($"Could not create the default configuration at {AppPaths.ConfigPath}: {ex.Message}", ex);
        }
    }

    public static AppCatalog LoadCatalog()
    {
        EnsureDefaultConfig();
        string json;
        try
        {
            json = File.ReadAllText(AppPaths.ConfigPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException($"Could not read {AppPaths.ConfigPath}: {ex.Message}", ex);
        }

        try
        {
            return ParseCatalog(json);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException($"Invalid configuration in {AppPaths.ConfigPath}: {ex.Message}", ex);
        }
    }
}
