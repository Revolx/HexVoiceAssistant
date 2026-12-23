using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HexVoiceAssistant;

/// <summary>
/// Reads and atomically writes the Pro system-alert settings at <c>%LOCALAPPDATA%\HexVoiceAssistant\alerts.json</c>
/// (or under <c>HEXVOICE_DATA_ROOT</c> when that override is set). A missing file means defaults (disabled).
/// A damaged, empty, unsupported-version, or out-of-range file throws <see cref="InvalidDataException"/> with a
/// friendly message that the caller can show without exposing a stack trace.
/// </summary>
public sealed class AlertSettingsStore
{
    public const int SchemaVersion = 1;
    public const string FileName = "alerts.json";

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    /// <summary>The default store path for the current data root (resolved on each access so test overrides work).</summary>
    public static string DefaultFilePath => Path.Combine(AppPaths.DataRoot, FileName);

    private readonly string _filePath;

    /// <param name="filePath">Explicit file (tests); null or whitespace uses <see cref="DefaultFilePath"/>.</param>
    public AlertSettingsStore(string? filePath = null)
    {
        _filePath = string.IsNullOrWhiteSpace(filePath) ? DefaultFilePath : Path.GetFullPath(filePath);
    }

    /// <summary>The full path this store reads and writes.</summary>
    public string FilePath => _filePath;

    /// <summary>
    /// Loads the settings. A missing file returns a default (disabled) <see cref="SystemAlertSettings"/> without
    /// creating anything. Missing individual fields fall back to their defaults; a file with no schemaVersion or
    /// a version other than 1 is rejected.
    /// </summary>
    /// <exception cref="InvalidDataException">The file is unreadable, malformed, an unsupported version, or has out-of-range values.</exception>
    public SystemAlertSettings Load()
    {
        try
        {
            if (!File.Exists(_filePath)) return new SystemAlertSettings();
            var json = File.ReadAllText(_filePath, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(json)) throw Damaged("is empty.");

            var file = JsonSerializer.Deserialize<AlertsFile>(json, ReadOptions) ?? throw Damaged("is empty.");
            if (file.SchemaVersion is null) throw Damaged("is missing its schemaVersion.");
            if (file.SchemaVersion != SchemaVersion)
                throw Damaged("uses schemaVersion " + file.SchemaVersion.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + ", but this version of " + AppInfo.Name + " only reads schemaVersion " + SchemaVersion + ".");

            var settings = new SystemAlertSettings
            {
                Enabled = file.Enabled ?? false,
                CpuPercent = file.CpuPercent ?? SystemAlertSettings.DefaultCpuPercent,
                MemoryPercent = file.MemoryPercent ?? SystemAlertSettings.DefaultMemoryPercent,
                DiskFreePercent = file.DiskFreePercent ?? SystemAlertSettings.DefaultDiskFreePercent,
                CooldownMinutes = file.CooldownMinutes ?? SystemAlertSettings.DefaultCooldownMinutes,
            };
            var errors = settings.Validate();
            if (errors.Count > 0) throw Damaged("contains invalid values: " + string.Join(" ", errors));
            return settings;
        }
        catch (InvalidDataException)
        {
            throw;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            throw Damaged("is damaged and could not be read. (" + ex.Message + ").", ex);
        }
    }

    /// <summary>
    /// Validates and writes the settings atomically: a uniquely named temp file in the same folder is written
    /// first and then moved over alerts.json, so a crash or full disk cannot leave a half-written file. The
    /// folder is created when needed.
    /// </summary>
    /// <exception cref="ArgumentException">The supplied settings are out of range.</exception>
    /// <exception cref="InvalidDataException">The file could not be written.</exception>
    public void Save(SystemAlertSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var errors = settings.Validate();
        if (errors.Count > 0)
            throw new ArgumentException("Cannot save invalid alert settings: " + string.Join(" ", errors), nameof(settings));

        var file = new AlertsFile
        {
            SchemaVersion = SchemaVersion,
            Enabled = settings.Enabled,
            CpuPercent = settings.CpuPercent,
            MemoryPercent = settings.MemoryPercent,
            DiskFreePercent = settings.DiskFreePercent,
            CooldownMinutes = settings.CooldownMinutes,
        };
        var json = JsonSerializer.Serialize(file, WriteOptions) + Environment.NewLine;

        var directory = Path.GetDirectoryName(_filePath);
        var temp = _filePath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.WriteAllText(temp, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temp, _filePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            throw new InvalidDataException("Could not save alert settings to " + _filePath + ": " + ex.Message, ex);
        }
    }

    private InvalidDataException Damaged(string detail, Exception? inner = null)
    {
        var message = "The alerts settings file at " + _filePath + " " + detail + " Delete alerts.json to restore the defaults.";
        return inner is null ? new InvalidDataException(message) : new InvalidDataException(message, inner);
    }

    /// <summary>On-disk shape. Nullable members let Load tell an omitted field (default) from an explicit value.</summary>
    private sealed class AlertsFile
    {
        public int? SchemaVersion { get; set; }
        public bool? Enabled { get; set; }
        public int? CpuPercent { get; set; }
        public int? MemoryPercent { get; set; }
        public int? DiskFreePercent { get; set; }
        public int? CooldownMinutes { get; set; }
    }
}
