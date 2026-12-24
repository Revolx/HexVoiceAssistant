using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HexVoiceAssistant;

/// <summary>Summary of a backup that was just exported.</summary>
public sealed record BackupSummary(
    string Path,
    DateTimeOffset ExportedAtUtc,
    string AppVersion,
    int ApplicationCount,
    int ProfileCount,
    bool IncludesProfiles,
    bool IncludesRoutines,
    bool IncludesAlerts,
    long BytesWritten)
{
    public int CommandCount => ApplicationCount;

    /// <summary>Category names of the customisation files stored in the backup, in envelope order.</summary>
    public IReadOnlyList<string> IncludedFiles
    {
        get
        {
            var files = new List<string> { "applications" };
            if (IncludesProfiles) files.Add("profiles");
            if (IncludesRoutines) files.Add("routines");
            if (IncludesAlerts) files.Add("alerts");
            return files;
        }
    }

    public string FilesSummary => string.Join(",", IncludedFiles);
}

/// <summary>What an imported backup contained and where the pre-import safety copy was written.</summary>
public sealed record BackupImportResult(
    string AppVersion,
    DateTimeOffset ExportedAtUtc,
    int ApplicationCount,
    int ProfileCount,
    bool ProfilesImported,
    bool RoutinesImported,
    bool AlertsImported,
    string? SafetyCopyDirectory,
    IReadOnlyList<string> ImportedFiles)
{
    public int CommandCount => ApplicationCount;

    public string FilesSummary => string.Join(",", ImportedFiles);
}

/// <summary>
/// Portable JSON backup of the user's command customisation. The envelope is:
/// <code>
/// {
///   "format": "hexvoice-backup",
///   "version": 1,
///   "exportedAtUtc": "2026-12-24T01:02:03.0000000+00:00",
///   "appVersion": "0.38.0",
///   "files": {
///     "applications": { ... },          // required: the current applications.json content
///     "profiles": { ... } | null,       // command-profiles.json, or null when absent
///     "routines": { ... } | null,       // routines.json (opaque JSON), or null when absent
///     "alerts": { ... } | null          // alerts.json (opaque JSON), or null when absent
///   }
/// }
/// </code>
/// Only those four customisation files are ever exported: app-settings.json (license acceptance,
/// settings, keys), logs, history, binaries, and other files in the data root are never included.
///
/// Import validates the whole envelope, the command mappings (ConfigStore.ParseCatalog), every profile
/// snapshot, and that routines/alerts are valid JSON before touching anything. It then makes a
/// timestamped safety copy of the existing customisation files under DataRoot\backups\pre-import-...
/// and replaces only the files the backup includes (applications is always replaced; profiles, routines,
/// and alerts are replaced only when the backup stores them as non-null, so an absent optional file never
/// deletes something that exists locally). If a write fails after an earlier file was replaced, the
/// previous contents are restored and an InvalidDataException explains what happened.
/// </summary>
public static class BackupService
{
    public const string FormatName = "hexvoice-backup";
    public const int CurrentVersion = 1;

    /// <summary>Filter used by the dialog's Save/Open file pickers.</summary>
    public const string BackupFileFilter = "Hex Voice Assistant backup (*.json)|*.json|All files (*.*)|*.*";

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static string ApplicationsPath => AppPaths.ConfigPath;
    public static string ProfilesPath => CommandProfileStore.StorePath;
    public static string RoutinesPath => Path.Combine(AppPaths.DataRoot, "routines.json");
    public static string AlertsPath => Path.Combine(AppPaths.DataRoot, "alerts.json");

    /// <summary>Safety copies made before imports live here (DataRoot\backups).</summary>
    public static string BackupsDirectory => Path.Combine(AppPaths.DataRoot, "backups");

    /// <summary>Builds the backup JSON for the current data root without writing it to disk.</summary>
    public static string CreateJson() => BuildBackup().Json;

    /// <summary>
    /// Writes a backup of the current applications.json, command-profiles.json, routines.json, and
    /// alerts.json to <paramref name="path"/> (atomically, via a temp file in the target folder).
    /// Validation errors throw InvalidDataException; the target is not created or replaced in that case.
    /// </summary>
    public static BackupSummary ExportToFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Choose a file name for the backup.", nameof(path));
        var target = Path.GetFullPath(path);
        EnsureNotCustomisationFile(target);

        var build = BuildBackup();
        var bytes = Utf8NoBom.GetBytes(build.Json);
        WriteAtomicText(target, build.Json);
        return new BackupSummary(
            target,
            build.ExportedAtUtc,
            build.AppVersion,
            build.ApplicationCount,
            build.ProfileCount,
            build.IncludesProfiles,
            build.IncludesRoutines,
            build.IncludesAlerts,
            bytes.Length);
    }

    /// <summary>
    /// Reads, validates, and imports a backup file. See the BackupService summary for the exact semantics.
    /// Missing or unreadable files and invalid backup content all throw a clear InvalidDataException.
    /// </summary>
    public static BackupImportResult ImportFromFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Choose a backup file to import.", nameof(path));
        string full;
        try { full = Path.GetFullPath(path); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        { throw new InvalidDataException("The backup file path is not valid: " + ex.Message, ex); }
        if (!File.Exists(full)) throw new InvalidDataException($"The backup file was not found: {full}");

        string json;
        try
        {
            json = File.ReadAllText(full);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new InvalidDataException($"Could not read the backup file {full}: {ex.Message}", ex);
        }

        try
        {
            return ImportJson(json);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException($"Invalid backup file {full}: {ex.Message}", ex);
        }
    }

    /// <summary>Validates and imports backup JSON (same rules as ImportFromFile; file-path errors are not wrapped).</summary>
    public static BackupImportResult ImportJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) throw new InvalidDataException("The backup file is empty.");
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, DocumentOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("The backup is not valid JSON: " + ex.Message, ex);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("The backup must be a JSON object.");

            if (!root.TryGetProperty("format", out var formatElement) || formatElement.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("This file is not a Hex Voice Assistant backup: the 'format' field is missing.");
            var format = formatElement.GetString();
            if (!string.Equals(format, FormatName, StringComparison.Ordinal))
                throw new InvalidDataException($"Unsupported backup format '{format}'. Expected '{FormatName}'.");

            if (!root.TryGetProperty("version", out var versionElement) || versionElement.ValueKind != JsonValueKind.Number || !versionElement.TryGetInt32(out var version))
                throw new InvalidDataException("The backup is missing a valid 'version' number.");
            if (version > CurrentVersion)
                throw new InvalidDataException($"This backup uses version {version}, but this version of Hex Voice Assistant only supports backup version {CurrentVersion}. Update the app before importing.");
            if (version != CurrentVersion)
                throw new InvalidDataException($"Unsupported backup version {version}. Only version {CurrentVersion} backups can be imported.");

            if (!root.TryGetProperty("exportedAtUtc", out var exportedElement) || exportedElement.ValueKind != JsonValueKind.String ||
                !DateTimeOffset.TryParse(exportedElement.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var exportedAt))
                throw new InvalidDataException("The backup is missing a valid 'exportedAtUtc' timestamp.");
            exportedAt = exportedAt.ToUniversalTime();

            var appVersion = "unknown";
            if (root.TryGetProperty("appVersion", out var appVersionElement) && appVersionElement.ValueKind != JsonValueKind.Null)
            {
                if (appVersionElement.ValueKind != JsonValueKind.String)
                    throw new InvalidDataException("The backup has an invalid 'appVersion' field.");
                var versionText = appVersionElement.GetString();
                if (!string.IsNullOrWhiteSpace(versionText)) appVersion = versionText.Trim();
            }

            if (!root.TryGetProperty("files", out var filesElement) || filesElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("The backup is missing the 'files' object.");
            if (!filesElement.TryGetProperty("applications", out var applicationsElement) || applicationsElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("The backup is missing the 'applications' command mappings.");

            // ---- Validate everything before touching any file ------------------------------------------------
            AppConfig applicationsConfig;
            try
            {
                var applicationsRaw = applicationsElement.GetRawText();
                _ = ConfigStore.ParseCatalog(applicationsRaw);
                applicationsConfig = CommandConfigSnapshot.Clone(ConfigStore.ParseConfig(applicationsRaw));
                CommandConfigSnapshot.Validate(applicationsConfig);
            }
            catch (InvalidDataException ex)
            {
                throw new InvalidDataException("The backup's command mappings are invalid: " + ex.Message, ex);
            }
            catch (Exception ex) when (ex is NullReferenceException or ArgumentException or JsonException or NotSupportedException or InvalidOperationException)
            {
                throw new InvalidDataException("The backup's command mappings are invalid: " + ex.Message, ex);
            }

            var profileCount = 0;
            string? profilesContent = null;
            if (filesElement.TryGetProperty("profiles", out var profilesElement) && profilesElement.ValueKind != JsonValueKind.Null)
            {
                if (profilesElement.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("The backup's 'profiles' entry must be a JSON object or null.");
                var profilesRaw = profilesElement.GetRawText();
                try
                {
                    profileCount = CommandProfileStore.ParseProfilesJson(profilesRaw, validateSnapshots: true).Count;
                    profilesContent = CanonicalizeJson(profilesRaw, "profiles");
                }
                catch (InvalidDataException ex)
                {
                    throw new InvalidDataException("The backup's command profiles are invalid: " + ex.Message, ex);
                }
            }

            string? routinesContent = null;
            if (filesElement.TryGetProperty("routines", out var routinesElement) && routinesElement.ValueKind != JsonValueKind.Null)
                routinesContent = CanonicalizeJson(routinesElement.GetRawText(), "routines");

            string? alertsContent = null;
            if (filesElement.TryGetProperty("alerts", out var alertsElement) && alertsElement.ValueKind != JsonValueKind.Null)
                alertsContent = CanonicalizeJson(alertsElement.GetRawText(), "alerts");

            // ---- Snapshot what exists now so it can be copied and restored ---------------------------------
            var existing = new Dictionary<string, byte[]?>(StringComparer.Ordinal)
            {
                [ApplicationsPath] = ReadExistingFile(ApplicationsPath),
                [ProfilesPath] = ReadExistingFile(ProfilesPath),
                [RoutinesPath] = ReadExistingFile(RoutinesPath),
                [AlertsPath] = ReadExistingFile(AlertsPath),
            };

            string? safetyDirectory = null;
            if (existing.Values.Any(bytes => bytes is not null)) safetyDirectory = CreateSafetyCopy(existing);

            // ---- Write atomically; restore the previous files if any later write fails ---------------------
            var written = new List<string>();
            try
            {
                ConfigStore.SaveConfig(applicationsConfig);
                written.Add(ApplicationsPath);
                if (profilesContent is not null)
                {
                    WriteAtomicText(ProfilesPath, profilesContent);
                    written.Add(ProfilesPath);
                }
                if (routinesContent is not null)
                {
                    WriteAtomicText(RoutinesPath, routinesContent);
                    written.Add(RoutinesPath);
                }
                if (alertsContent is not null)
                {
                    WriteAtomicText(AlertsPath, alertsContent);
                    written.Add(AlertsPath);
                }
            }
            catch (Exception ex)
            {
                var rollbackError = Rollback(written, existing);
                var message = "Could not import the backup: " + ex.Message;
                message += rollbackError is null
                    ? " Your previous settings were restored."
                    : " Some saved data could not be restored automatically (" + rollbackError + ")" +
                      (safetyDirectory is null ? "." : ". A safety copy of your previous files was made in the backups folder.");
                throw new InvalidDataException(message, ex);
            }

            var imported = new List<string> { "applications" };
            if (profilesContent is not null) imported.Add("profiles");
            if (routinesContent is not null) imported.Add("routines");
            if (alertsContent is not null) imported.Add("alerts");
            return new BackupImportResult(
                appVersion,
                exportedAt,
                applicationsConfig.Applications.Count,
                profileCount,
                profilesContent is not null,
                routinesContent is not null,
                alertsContent is not null,
                safetyDirectory,
                imported);
        }
    }

    private static BackupBuild BuildBackup()
    {
        var exportedAt = DateTimeOffset.UtcNow;
        var appVersion = AppInfo.VersionText;

        ConfigStore.EnsureDefaultConfig();
        var applicationsText = ReadTextFile(ApplicationsPath, "commands");
        AppConfig applicationsConfig;
        try
        {
            _ = ConfigStore.ParseCatalog(applicationsText);
            applicationsConfig = CommandConfigSnapshot.Clone(ConfigStore.ParseConfig(applicationsText));
            CommandConfigSnapshot.Validate(applicationsConfig);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException("Cannot export the backup: your saved commands are not valid: " + ex.Message, ex);
        }
        catch (Exception ex) when (ex is NullReferenceException or ArgumentException or JsonException or NotSupportedException or InvalidOperationException)
        {
            throw new InvalidDataException("Cannot export the backup: your saved commands are not valid: " + ex.Message, ex);
        }

        var applicationsNode = JsonSerializer.SerializeToNode(applicationsConfig, WriteOptions);
        if (applicationsNode is null) throw new InvalidDataException("Cannot export the backup: your saved commands are empty.");

        JsonNode? profilesNode = null;
        var profileCount = 0;
        var includesProfiles = false;
        if (File.Exists(ProfilesPath))
        {
            includesProfiles = true;
            var profilesText = ReadTextFile(ProfilesPath, "saved profiles");
            try
            {
                profileCount = CommandProfileStore.ParseProfilesJson(profilesText, validateSnapshots: true).Count;
                profilesNode = ParseJsonNode(profilesText, "saved profiles");
            }
            catch (InvalidDataException ex)
            {
                throw new InvalidDataException("Cannot export the backup: your saved profiles are not valid: " + ex.Message, ex);
            }
            if (profilesNode is null) throw new InvalidDataException("Cannot export the backup: your saved profiles are empty.");
        }

        JsonNode? routinesNode = null;
        var includesRoutines = false;
        if (File.Exists(RoutinesPath))
        {
            try { routinesNode = ReadOptionalJsonNode(RoutinesPath, "saved routines"); }
            catch (InvalidDataException ex) { throw new InvalidDataException("Cannot export the backup: " + ex.Message, ex); }
            includesRoutines = true;
        }

        JsonNode? alertsNode = null;
        var includesAlerts = false;
        if (File.Exists(AlertsPath))
        {
            try { alertsNode = ReadOptionalJsonNode(AlertsPath, "alert settings"); }
            catch (InvalidDataException ex) { throw new InvalidDataException("Cannot export the backup: " + ex.Message, ex); }
            includesAlerts = true;
        }

        var files = new JsonObject
        {
            ["applications"] = applicationsNode,
            ["profiles"] = profilesNode,
            ["routines"] = routinesNode,
            ["alerts"] = alertsNode,
        };
        var root = new JsonObject
        {
            ["format"] = FormatName,
            ["version"] = CurrentVersion,
            ["exportedAtUtc"] = exportedAt,
            ["appVersion"] = appVersion,
            ["files"] = files,
        };
        var json = root.ToJsonString(WriteOptions) + Environment.NewLine;
        return new BackupBuild(json, exportedAt, appVersion, applicationsConfig.Applications.Count, profileCount, includesProfiles, includesRoutines, includesAlerts);
    }

    private static string ReadTextFile(string path, string label)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new InvalidDataException($"Could not read your {label}: {ex.Message}", ex);
        }
    }

    private static JsonNode? ParseJsonNode(string text, string label)
    {
        try
        {
            return JsonNode.Parse(text, documentOptions: DocumentOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Your {label} are not valid JSON: {ex.Message}", ex);
        }
    }

    private static JsonNode ReadOptionalJsonNode(string path, string label)
    {
        var text = ReadTextFile(path, label);
        var node = ParseJsonNode(text, label);
        if (node is null) throw new InvalidDataException($"Your {label} are empty.");
        return node;
    }

    private static string CanonicalizeJson(string rawJson, string label)
    {
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(rawJson, documentOptions: DocumentOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"The backup's '{label}' entry is not valid JSON: {ex.Message}", ex);
        }
        if (node is null) throw new InvalidDataException($"The backup's '{label}' entry is empty.");
        return node.ToJsonString(WriteOptions) + Environment.NewLine;
    }

    private static void EnsureNotCustomisationFile(string target)
    {
        foreach (var source in new[] { ApplicationsPath, ProfilesPath, RoutinesPath, AlertsPath })
        {
            if (AppPaths.PathEquals(target, source))
                throw new InvalidDataException("Choose a different file name for the backup so your command settings are not overwritten.");
        }
    }

    private static byte[]? ReadExistingFile(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            return File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new InvalidDataException($"Could not read your existing saved data before importing, so nothing was changed: {ex.Message}", ex);
        }
    }

    private static string CreateSafetyCopy(IReadOnlyDictionary<string, byte[]?> existing)
    {
        var stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var directory = Path.Combine(BackupsDirectory, $"pre-import-{stamp}-{Guid.NewGuid().ToString("N")[..8]}");
        var created = false;
        try
        {
            Directory.CreateDirectory(directory);
            created = true;
            foreach (var pair in existing)
            {
                if (pair.Value is null) continue;
                File.WriteAllBytes(Path.Combine(directory, Path.GetFileName(pair.Key)), pair.Value);
            }
            return directory;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            try { if (created) Directory.Delete(directory, recursive: true); } catch { }
            throw new InvalidDataException($"Could not create a safety copy of your current files, so nothing was changed: {ex.Message}", ex);
        }
    }

    private static string? Rollback(IReadOnlyList<string> written, IReadOnlyDictionary<string, byte[]?> existing)
    {
        var errors = new List<string>();
        for (var i = written.Count - 1; i >= 0; i--)
        {
            var path = written[i];
            try
            {
                if (existing.TryGetValue(path, out var original) && original is not null)
                {
                    WriteAtomicBytes(path, original);
                }
                else if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidDataException)
            {
                errors.Add(DataLabel(path) + ": " + ex.Message);
            }
        }
        return errors.Count == 0 ? null : string.Join("; ", errors);
    }

    private static void WriteAtomicText(string path, string content)
    {
        var temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.WriteAllText(temp, content, Utf8NoBom);
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            throw new InvalidDataException($"Could not save {DataLabel(path)}: {ex.Message}", ex);
        }
    }

    private static void WriteAtomicBytes(string path, byte[] bytes)
    {
        var temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            throw new InvalidDataException($"Could not restore {DataLabel(path)}: {ex.Message}", ex);
        }
    }

    /// <summary>Plain user-facing name for one of the customisation files (0.44: never show local file names or paths).</summary>
    private static string DataLabel(string path)
    {
        if (AppPaths.PathEquals(path, ApplicationsPath)) return "your commands";
        if (AppPaths.PathEquals(path, ProfilesPath)) return "your saved profiles";
        if (AppPaths.PathEquals(path, RoutinesPath)) return "your saved routines";
        if (AppPaths.PathEquals(path, AlertsPath)) return "your alert settings";
        return "your saved data";
    }

    private sealed record BackupBuild(
        string Json,
        DateTimeOffset ExportedAtUtc,
        string AppVersion,
        int ApplicationCount,
        int ProfileCount,
        bool IncludesProfiles,
        bool IncludesRoutines,
        bool IncludesAlerts);
}
