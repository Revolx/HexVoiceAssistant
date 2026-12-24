using System.Collections.ObjectModel;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HexVoiceAssistant;

/// <summary>
/// An immutable named snapshot of the command mapping configuration: the applications, aliases, and
/// close-process lists stored in applications.json at the moment the profile was saved.
/// </summary>
public sealed class CommandProfile
{
    internal CommandProfile(
        string name,
        DateTimeOffset savedAtUtc,
        Dictionary<string, string> applications,
        Dictionary<string, List<string>> aliases,
        Dictionary<string, List<string>> processes)
    {
        Name = name;
        SavedAtUtc = savedAtUtc.ToUniversalTime();
        Applications = new ReadOnlyDictionary<string, string>(
            applications.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal));
        Aliases = new ReadOnlyDictionary<string, IReadOnlyList<string>>(
            aliases.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<string>)pair.Value.ToArray(), StringComparer.Ordinal));
        Processes = new ReadOnlyDictionary<string, IReadOnlyList<string>>(
            processes.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<string>)pair.Value.ToArray(), StringComparer.Ordinal));
    }

    public string Name { get; }

    /// <summary>When the snapshot was taken, normalised to UTC.</summary>
    public DateTimeOffset SavedAtUtc { get; }

    /// <summary>Application name to launch target, exactly as stored in applications.json.</summary>
    public IReadOnlyDictionary<string, string> Applications { get; }

    /// <summary>Extra spoken phrases per application name.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Aliases { get; }

    /// <summary>Close-process names per application name.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Processes { get; }

    /// <summary>Number of commands (application mappings) in this snapshot.</summary>
    public int CommandCount => Applications.Count;

    public int ApplicationCount => Applications.Count;

    /// <summary>Total number of alias phrases across every command in the snapshot.</summary>
    public int AliasCount => Aliases.Values.Sum(list => list.Count);

    /// <summary>Total number of close-process names across every command in the snapshot.</summary>
    public int ProcessCount => Processes.Values.Sum(list => list.Count);

    internal CommandProfile WithName(string name) => new(
        name,
        SavedAtUtc,
        Applications.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal),
        Aliases.ToDictionary(pair => pair.Key, pair => pair.Value.ToList(), StringComparer.Ordinal),
        Processes.ToDictionary(pair => pair.Key, pair => pair.Value.ToList(), StringComparer.Ordinal));
}

/// <summary>Counts for the profile that was just applied to applications.json.</summary>
public sealed record CommandProfileApplyResult(
    string Name,
    DateTimeOffset SavedAtUtc,
    int ApplicationCount,
    int AliasCount,
    int ProcessCount)
{
    public int CommandCount => ApplicationCount;
}

/// <summary>
/// Builds and validates the AppConfig behind a command snapshot. Shared by the profile store and the
/// backup service so a snapshot that can be saved is also a snapshot the app can load again.
/// </summary>
internal static class CommandConfigSnapshot
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    /// <summary>Copies an AppConfig, dropping blank alias/process values. Throws InvalidDataException for null sections/lists.</summary>
    public static AppConfig Clone(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (config.Applications is null) throw new InvalidDataException("The applications section is missing.");
        var applications = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in config.Applications) applications[pair.Key] = pair.Value ?? string.Empty;
        return new AppConfig
        {
            Applications = applications,
            Aliases = CloneLists(config.Aliases, "aliases"),
            Processes = CloneLists(config.Processes, "processes"),
        };
    }

    /// <summary>Builds a fresh, mutable AppConfig from a saved snapshot.</summary>
    public static AppConfig FromProfile(CommandProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return Clone(new AppConfig
        {
            Applications = profile.Applications.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal),
            Aliases = profile.Aliases.ToDictionary(pair => pair.Key, pair => pair.Value.ToList(), StringComparer.Ordinal),
            Processes = profile.Processes.ToDictionary(pair => pair.Key, pair => pair.Value.ToList(), StringComparer.Ordinal),
        });
    }

    /// <summary>
    /// Validates a candidate configuration with the same rules ConfigStore.SaveConfig uses: it must load
    /// as an AppCatalog and survive serialisation + re-parsing. Throws InvalidDataException on any problem.
    /// </summary>
    public static void Validate(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        try
        {
            _ = new AppCatalog(config);
            var json = JsonSerializer.Serialize(config, WriteOptions);
            _ = ConfigStore.ParseCatalog(json);
        }
        catch (InvalidDataException)
        {
            throw;
        }
        catch (Exception ex) when (ex is NullReferenceException or ArgumentException or JsonException or NotSupportedException or InvalidOperationException)
        {
            throw new InvalidDataException(ex.Message, ex);
        }
    }

    private static Dictionary<string, List<string>> CloneLists(Dictionary<string, List<string>>? source, string section)
    {
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (source is null) return result;
        foreach (var pair in source)
        {
            if (pair.Value is null) throw new InvalidDataException($"The {section} entry for '{pair.Key}' is null; expected a list of names.");
            result[pair.Key] = pair.Value
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value.Trim())
                .ToList();
        }
        return result;
    }
}

/// <summary>
/// Stores named snapshots of the command mappings in %LOCALAPPDATA%\HexVoiceAssistant\command-profiles.json
/// (AppPaths.DataRoot). Saving validates the live applications.json and the snapshot before writing; every
/// write goes to a temp file in the same folder and is then moved into place so a profile file is never
/// left half written. A missing file means there are no saved profiles; a damaged file throws a friendly
/// InvalidDataException instead of being silently replaced.
/// </summary>
public static class CommandProfileStore
{
    public const int SchemaVersion = 1;
    public const int MaxProfiles = 20;
    public const int MaxNameLength = 40;

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    /// <summary>The profile store in the current data root (honours HEXVOICE_DATA_ROOT).</summary>
    public static string StorePath => Path.Combine(AppPaths.DataRoot, "command-profiles.json");

    /// <summary>Returns all saved profiles in file order. Missing file yields an empty list.</summary>
    public static IReadOnlyList<CommandProfile> List() => ReadFile(validateSnapshots: false);

    /// <summary>Finds a saved profile by name (trimmed, case-insensitive), or null.</summary>
    public static CommandProfile? Find(string name)
    {
        if (!TryNormalizeName(name, out var normalized, out _)) return null;
        return List().FirstOrDefault(profile => string.Equals(profile.Name, normalized, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Trims and checks a profile name: 1-40 characters after trimming. The dialog uses this to show the
    /// same messages inline before calling SaveCurrentAs.
    /// </summary>
    public static bool TryNormalizeName(string? name, out string normalized, out string error)
    {
        normalized = (name ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            error = "Enter a profile name.";
            return false;
        }
        if (normalized.Length > MaxNameLength)
        {
            error = $"Profile names can be at most {MaxNameLength} characters.";
            return false;
        }
        error = string.Empty;
        return true;
    }

    /// <summary>
    /// Snapshots the current applications.json as a new named profile. Fails cleanly (without touching the
    /// store) when the current configuration is invalid, the name is empty/too long, the name already exists
    /// and overwrite is false, or 20 profiles are already saved. Pass overwrite: true only after asking the
    /// user to confirm replacing the duplicate.
    /// </summary>
    public static CommandProfile SaveCurrentAs(string name, bool overwrite = false)
    {
        if (!TryNormalizeName(name, out var normalized, out var nameError))
            throw new ArgumentException(nameError, nameof(name));

        AppConfig snapshotConfig;
        try
        {
            snapshotConfig = CommandConfigSnapshot.Clone(ConfigStore.LoadConfig());
            CommandConfigSnapshot.Validate(snapshotConfig);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException("Your current commands cannot be saved: " + ex.Message, ex);
        }

        var profiles = ReadFile(validateSnapshots: false);
        var index = IndexOf(profiles, normalized);
        if (index >= 0 && !overwrite)
            throw new InvalidOperationException($"A command profile named '{profiles[index].Name}' already exists. Choose a different name or confirm replacing it.");
        if (index < 0 && profiles.Count >= MaxProfiles)
            throw new InvalidOperationException($"You can keep at most {MaxProfiles} saved command profiles. Delete one before saving another.");

        // Replacing an existing name keeps that profile's spelling (e.g. "Work" stays "Work" even when the
        // user typed "work"); use Rename for an intentional case change.
        var canonicalName = index >= 0 ? profiles[index].Name : normalized;
        var snapshot = new CommandProfile(
            canonicalName,
            DateTimeOffset.UtcNow,
            snapshotConfig.Applications,
            snapshotConfig.Aliases,
            snapshotConfig.Processes);

        var updated = profiles.ToList();
        if (index >= 0) updated[index] = snapshot;
        else updated.Add(snapshot);
        Write(updated);
        return snapshot;
    }

    /// <summary>
    /// Validates a saved snapshot and atomically replaces applications.json through ConfigStore.SaveConfig.
    /// Nothing is written if the profile is missing or its snapshot would not load as a catalog.
    /// </summary>
    public static CommandProfileApplyResult Apply(string name)
    {
        if (!TryNormalizeName(name, out var normalized, out var nameError))
            throw new ArgumentException(nameError, nameof(name));

        var profiles = ReadFile(validateSnapshots: false);
        var index = IndexOf(profiles, normalized);
        if (index < 0) throw new KeyNotFoundException($"No command profile named '{normalized}' was found.");

        var profile = profiles[index];
        var config = BuildValidatedConfig(profile);
        try
        {
            ConfigStore.SaveConfig(config);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException($"Could not apply command profile '{profile.Name}': {ex.Message}", ex);
        }

        return new CommandProfileApplyResult(profile.Name, profile.SavedAtUtc, profile.ApplicationCount, profile.AliasCount, profile.ProcessCount);
    }

    /// <summary>Deletes a saved profile (names are case-insensitive). Returns false when no such profile exists.</summary>
    public static bool Delete(string name)
    {
        if (!TryNormalizeName(name, out var normalized, out _)) return false;
        var profiles = ReadFile(validateSnapshots: false);
        var index = IndexOf(profiles, normalized);
        if (index < 0) return false;
        var updated = profiles.ToList();
        updated.RemoveAt(index);
        Write(updated);
        return true;
    }

    /// <summary>
    /// Renames a saved profile while keeping its snapshot and saved time. Throws KeyNotFoundException when the
    /// old name is missing and InvalidOperationException when another profile already uses the new name
    /// (case-insensitive). A case-only change of the same profile is allowed.
    /// </summary>
    public static bool Rename(string oldName, string newName)
    {
        if (!TryNormalizeName(oldName, out var oldNormalized, out _))
            throw new ArgumentException("Enter the name of the profile to rename.", nameof(oldName));
        if (!TryNormalizeName(newName, out var newNormalized, out var nameError))
            throw new ArgumentException(nameError, nameof(newName));

        var profiles = ReadFile(validateSnapshots: false).ToList();
        var index = IndexOf(profiles, oldNormalized);
        if (index < 0) throw new KeyNotFoundException($"No command profile named '{oldNormalized}' was found.");
        var other = IndexOf(profiles, newNormalized);
        if (other >= 0 && other != index)
            throw new InvalidOperationException($"A command profile named '{profiles[other].Name}' already exists. Choose a different name.");
        if (string.Equals(profiles[index].Name, newNormalized, StringComparison.Ordinal)) return true;
        profiles[index] = profiles[index].WithName(newNormalized);
        Write(profiles);
        return true;
    }

    /// <summary>
    /// Parses and validates a command-profiles.json document (used by backup export/import and tests).
    /// Checks schemaVersion, name limits, duplicate names, the 20-profile limit and timestamps; with
    /// validateSnapshots true every snapshot must also load as an AppCatalog. Does not touch disk and does
    /// not mention a file path in error messages.
    /// </summary>
    public static IReadOnlyList<CommandProfile> ParseProfilesJson(string json, bool validateSnapshots = true)
    {
        if (string.IsNullOrWhiteSpace(json)) throw new InvalidDataException("The saved command profiles are empty.");
        ProfilesFileDto? file;
        try
        {
            file = JsonSerializer.Deserialize<ProfilesFileDto>(json, ReadOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Invalid JSON: " + ex.Message, ex);
        }
        if (file is null) throw new InvalidDataException("The saved command profiles are empty.");
        if (file.SchemaVersion is null)
            throw new InvalidDataException($"The saved command profiles are missing 'schemaVersion' (expected {SchemaVersion}).");
        if (file.SchemaVersion.Value != SchemaVersion)
            throw new InvalidDataException($"Unsupported command profiles schema version {file.SchemaVersion.Value}; expected {SchemaVersion}.");
        if (file.Profiles is null) throw new InvalidDataException("The saved command profiles are missing the 'profiles' list.");
        if (file.Profiles.Count > MaxProfiles)
            throw new InvalidDataException($"The saved command profiles contain {file.Profiles.Count} profiles; at most {MaxProfiles} are allowed.");

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var profiles = new List<CommandProfile>(file.Profiles.Count);
        for (var i = 0; i < file.Profiles.Count; i++)
        {
            var dto = file.Profiles[i];
            if (dto is null) throw new InvalidDataException($"Profile #{i + 1} is empty.");
            if (!TryNormalizeName(dto.Name, out var name, out var nameError))
                throw new InvalidDataException($"Profile #{i + 1} has an invalid name: {nameError}");
            if (dto.SavedAtUtc is null || dto.SavedAtUtc.Value == default)
                throw new InvalidDataException($"Profile '{name}' is missing a valid 'savedAtUtc' timestamp.");
            if (!seen.Add(name))
                throw new InvalidDataException($"The saved command profiles contain more than one profile named '{name}' (names are not case-sensitive).");
            if (dto.Applications is null) throw new InvalidDataException($"Profile '{name}' is missing its 'applications' mapping.");

            var applications = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in dto.Applications) applications[pair.Key] = pair.Value ?? string.Empty;
            var aliases = NormalizeLists(dto.Aliases, name, "aliases");
            var processes = NormalizeLists(dto.Processes, name, "processes");
            profiles.Add(new CommandProfile(name, dto.SavedAtUtc.Value, applications, aliases, processes));
        }

        if (validateSnapshots)
            foreach (var profile in profiles) _ = BuildValidatedConfig(profile);
        return profiles.ToArray();
    }

    private static IReadOnlyList<CommandProfile> ReadFile(bool validateSnapshots)
    {
        var path = StorePath;
        if (!File.Exists(path)) return Array.Empty<CommandProfile>();
        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new InvalidDataException($"Could not read the saved command profiles: {ex.Message}", ex);
        }
        try
        {
            return ParseProfilesJson(json, validateSnapshots);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException($"The saved command profiles could not be loaded: {ex.Message}", ex);
        }
    }

    private static AppConfig BuildValidatedConfig(CommandProfile profile)
    {
        var config = CommandConfigSnapshot.FromProfile(profile);
        try
        {
            CommandConfigSnapshot.Validate(config);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException($"Command profile '{profile.Name}' is not valid: {ex.Message}", ex);
        }
        return config;
    }

    private static Dictionary<string, List<string>> NormalizeLists(Dictionary<string, List<string?>?>? source, string profileName, string section)
    {
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (source is null) return result;
        foreach (var pair in source)
        {
            if (pair.Value is null)
                throw new InvalidDataException($"Profile '{profileName}' has no '{section}' list for '{pair.Key}'.");
            result[pair.Key] = pair.Value
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value!.Trim())
                .ToList();
        }
        return result;
    }

    private static int IndexOf(IReadOnlyList<CommandProfile> profiles, string name)
    {
        for (var i = 0; i < profiles.Count; i++)
            if (string.Equals(profiles[i].Name, name, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    private static string SerializeProfiles(IReadOnlyList<CommandProfile> profiles)
    {
        var file = new ProfilesFileDto
        {
            SchemaVersion = SchemaVersion,
            Profiles = profiles.Select(profile => (ProfileDto?)new ProfileDto
            {
                Name = profile.Name,
                SavedAtUtc = profile.SavedAtUtc,
                Applications = ToDtoApplications(profile.Applications),
                Aliases = ToDtoLists(profile.Aliases),
                Processes = ToDtoLists(profile.Processes),
            }).ToList(),
        };
        return JsonSerializer.Serialize(file, WriteOptions) + Environment.NewLine;
    }

    private static Dictionary<string, string?> ToDtoApplications(IReadOnlyDictionary<string, string> source)
    {
        var result = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var pair in source) result[pair.Key] = pair.Value;
        return result;
    }

    private static Dictionary<string, List<string?>?> ToDtoLists(IReadOnlyDictionary<string, IReadOnlyList<string>> source)
    {
        var result = new Dictionary<string, List<string?>?>(StringComparer.Ordinal);
        foreach (var pair in source) result[pair.Key] = pair.Value.Select(value => (string?)value).ToList();
        return result;
    }

    private static void Write(IReadOnlyList<CommandProfile> profiles)
    {
        var path = StorePath;
        var json = SerializeProfiles(profiles);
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
            throw new InvalidDataException($"Could not save command profiles: {ex.Message}", ex);
        }
    }

    private sealed class ProfilesFileDto
    {
        [JsonPropertyName("schemaVersion")] public int? SchemaVersion { get; set; }
        [JsonPropertyName("profiles")] public List<ProfileDto?>? Profiles { get; set; }
    }

    private sealed class ProfileDto
    {
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("savedAtUtc")] public DateTimeOffset? SavedAtUtc { get; set; }
        [JsonPropertyName("applications")] public Dictionary<string, string?>? Applications { get; set; }
        [JsonPropertyName("aliases")] public Dictionary<string, List<string?>?>? Aliases { get; set; }
        [JsonPropertyName("processes")] public Dictionary<string, List<string?>?>? Processes { get; set; }
    }
}
