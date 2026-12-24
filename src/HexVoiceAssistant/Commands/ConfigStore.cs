using System.Text;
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
            ?? throw new InvalidDataException("The built-in default commands are missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static AppConfig ParseConfig(string json)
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
        return config;
    }

    public static AppCatalog ParseCatalog(string json) => new(ParseConfig(json));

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
            throw new InvalidDataException($"Could not create the default commands: {ex.Message}", ex);
        }
    }

    /// <summary>Loads and structurally parses applications.json without validating it against the app catalog.</summary>
    public static AppConfig LoadConfig()
    {
        EnsureDefaultConfig();
        string json;
        try
        {
            json = File.ReadAllText(AppPaths.ConfigPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException($"Could not read your saved commands: {ex.Message}", ex);
        }

        try
        {
            return ParseConfig(json);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException($"Your saved commands could not be loaded: {ex.Message}", ex);
        }
    }

    /// <summary>Loads the catalog for the current entitlement (free: first 20 configured applications only).</summary>
    public static AppCatalog LoadCatalog() => LoadCatalog(ProEntitlement.IsPro);

    /// <summary>
    /// Loads the catalog the tier may use. Free exposes only the first 20 configured applications in file order
    /// (0.44: editing applications.json to add more entries no longer makes them usable or visible); Pro sees all.
    /// Every saved entry is still validated so a damaged file is reported consistently.
    /// </summary>
    public static AppCatalog LoadCatalog(bool isPro) =>
        new(LoadConfig(), isPro ? null : FreeTierPolicy.FreeApplicationLimit);

    /// <summary>
    /// Validates and atomically replaces applications.json. The candidate must parse and load as a catalog
    /// before anything is written, and the write goes to a temp file in the same folder first so an
    /// interrupted save cannot leave a half-written or corrupt command file.
    /// </summary>
    public static void SaveConfig(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Applications ??= new Dictionary<string, string>();
        config.Aliases ??= new Dictionary<string, List<string>>();
        config.Processes ??= new Dictionary<string, List<string>>();

        // Refuse to write anything that the app itself could not load on the next start.
        _ = new AppCatalog(config);

        var options = new JsonSerializerOptions { WriteIndented = true };
        var json = JsonSerializer.Serialize(config, options) + Environment.NewLine;
        _ = ParseCatalog(json);

        var path = AppPaths.ConfigPath;
        var directory = Path.GetDirectoryName(path);
        var temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.WriteAllText(temp, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            throw new InvalidDataException($"Could not save your commands: {ex.Message}", ex);
        }
    }
}
