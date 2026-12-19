using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HexVoiceAssistant;

public sealed record WhatsNewEntry(Version Version, string VersionText, string Title, IReadOnlyList<string> Changes);

/// <summary>What an update left behind so the next launch can show what changed (fromVersion may be null when unknown).</summary>
public sealed record PendingUpdateInfo(bool Pending, Version? FromVersion);

/// <summary>
/// Embedded release-note summaries ("What's new") and the small pending-update marker written by the update helper.
/// After an update, the app shows entries newer than the version it came from, including skipped versions.
/// </summary>
public static class WhatsNew
{
    private const string ResourceName = "HexVoiceAssistant.config.whats-new.json";
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    internal static string PendingPath => Path.Combine(AppPaths.DataRoot, "whats-new-pending.json");

    public static string GetEmbeddedJson()
    {
        using var stream = typeof(WhatsNew).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidDataException("The embedded whats-new.json is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static IReadOnlyList<WhatsNewEntry> Load() => Parse(GetEmbeddedJson());

    internal static IReadOnlyList<WhatsNewEntry> Parse(string json)
    {
        var file = JsonSerializer.Deserialize<ChangelogFile>(json, JsonOptions) ?? new ChangelogFile();
        var entries = new List<WhatsNewEntry>();
        foreach (var raw in file.Versions ?? new List<VersionEntry>())
        {
            if (!VersionUtil.TryParseTag(raw.Version, out var version)) continue;
            var changes = (raw.Changes ?? new List<string>())
                .Where(change => !string.IsNullOrWhiteSpace(change))
                .Select(change => change.Trim())
                .ToArray();
            if (changes.Length == 0) continue;
            var text = (raw.Version ?? string.Empty).Trim().TrimStart('v', 'V');
            entries.Add(new WhatsNewEntry(version, text, (raw.Title ?? string.Empty).Trim(), changes));
        }
        return entries.OrderByDescending(entry => entry.Version).ToArray();
    }

    /// <summary>Entries for versions newer than <paramref name="fromVersion"/> and up to <paramref name="current"/>.</summary>
    public static IReadOnlyList<WhatsNewEntry> ForUpdate(Version current, Version? fromVersion)
    {
        var currentVersion = VersionUtil.Normalize(current);
        var previous = fromVersion is null ? null : VersionUtil.Normalize(fromVersion);
        return Load()
            .Where(entry => entry.Version <= currentVersion && (previous is null || entry.Version > previous))
            .OrderByDescending(entry => entry.Version)
            .ToArray();
    }

    /// <summary>Used by the What's new link when no update session entries are loaded: the current version, or the newest known at/below it.</summary>
    public static IReadOnlyList<WhatsNewEntry> ForCurrent(Version current)
    {
        var currentVersion = VersionUtil.Normalize(current);
        var entries = Load();
        var exact = entries.FirstOrDefault(entry => entry.Version == currentVersion);
        if (exact is not null) return new[] { exact };
        var newest = entries.Where(entry => entry.Version <= currentVersion).OrderByDescending(entry => entry.Version).FirstOrDefault();
        return newest is null ? Array.Empty<WhatsNewEntry>() : new[] { newest };
    }

    /// <summary>Called by the update helper after copying the new EXE: records which version the user came from.</summary>
    public static void WritePendingUpdate(Version? fromVersion)
    {
        var directory = Path.GetDirectoryName(PendingPath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var json = JsonSerializer.Serialize(new PendingFile { FromVersion = fromVersion is null ? null : FormatVersion(fromVersion) });
        File.WriteAllText(PendingPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    /// <summary>Reads and removes the pending marker if present. Never throws for a missing or damaged marker.</summary>
    public static PendingUpdateInfo ConsumePendingUpdate()
    {
        var path = PendingPath;
        if (!File.Exists(path)) return new PendingUpdateInfo(false, null);
        try
        {
            var file = JsonSerializer.Deserialize<PendingFile>(File.ReadAllText(path), JsonOptions);
            Version? from = null;
            if (file is not null && VersionUtil.TryParseTag(file.FromVersion, out var parsed)) from = parsed;
            try { File.Delete(path); } catch { }
            return new PendingUpdateInfo(true, from);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            AppLog.Warn("WHATS_NEW_MARKER_UNREADABLE: " + ex.Message);
            try { File.Delete(path); } catch { }
            return new PendingUpdateInfo(false, null);
        }
    }

    private static string FormatVersion(Version version)
    {
        var normalized = VersionUtil.Normalize(version);
        return normalized.Revision > 0
            ? $"{normalized.Major}.{normalized.Minor}.{normalized.Build}.{normalized.Revision}"
            : $"{normalized.Major}.{normalized.Minor}.{normalized.Build}";
    }

    private sealed class ChangelogFile
    {
        [JsonPropertyName("versions")] public List<VersionEntry>? Versions { get; set; }
    }

    private sealed class VersionEntry
    {
        [JsonPropertyName("version")] public string? Version { get; set; }
        [JsonPropertyName("title")] public string? Title { get; set; }
        [JsonPropertyName("changes")] public List<string>? Changes { get; set; }
    }

    private sealed class PendingFile
    {
        [JsonPropertyName("fromVersion")] public string? FromVersion { get; set; }
    }
}
