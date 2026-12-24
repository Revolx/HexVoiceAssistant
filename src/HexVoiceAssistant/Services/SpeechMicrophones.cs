using System.Text;
using NAudio.CoreAudioApi;

namespace HexVoiceAssistant;

/// <summary>
/// One microphone choice for the local speech stack. <see cref="Id"/> is the stable WASAPI endpoint id
/// (or empty for the synthetic "System default" choice).
/// </summary>
public sealed record SpeechMicrophone(string Id, string Name, bool IsDefault = false)
{
    /// <summary>Text for a picker: "System default" for the synthetic entry, otherwise the friendly name.</summary>
    public string Label => IsDefault ? SpeechMicrophones.DefaultLabel : Name;
}

/// <summary>
/// Own microphone catalog for the 0.41 local speech stack (no Hex CLI or Hex settings). Active WASAPI capture
/// endpoints are listed with their stable endpoint id and a cleaned friendly name. The persisted choice is
/// <see cref="AppSettings.SpeechMicrophoneDevice"/> (null = system default) and applies to push-to-talk and
/// hands-free alike. Enumeration never throws: an audio-service failure yields an empty list.
/// </summary>
public static class SpeechMicrophones
{
    public const string DefaultLabel = "System default";
    public const string UnavailableLabel = "Unavailable microphone";
    public const string FallbackName = "Microphone";

    /// <summary>
    /// Test-only: "id1|Name One;id2|Name Two" replaces hardware enumeration with a deterministic fake list so the
    /// settings microphone picker and selection persistence can be driven without audio hardware. Inert when unset.
    /// </summary>
    public const string FakeDevicesEnvironmentVariable = "HEXVOICE_E2E_LOCAL_SPEECH_MIC_DEVICES";

    /// <summary>"System default" plus every active capture device, in Windows enumeration order.</summary>
    public static IReadOnlyList<SpeechMicrophone> ListChoices() => WithDefault(List());

    /// <summary>Active WASAPI capture endpoints (stable id + formatted name). Never throws; may be empty.</summary>
    public static IReadOnlyList<SpeechMicrophone> List()
    {
        var fake = Environment.GetEnvironmentVariable(FakeDevicesEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(fake)) return ParseFakeDevices(fake);
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            var collection = enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
            var raw = new List<(string Id, string Name)>();
            foreach (var device in collection)
            {
                try
                {
                    var id = device.ID;
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    var name = string.Empty;
                    try { name = device.FriendlyName ?? string.Empty; } catch (Exception) { }
                    raw.Add((id, name));
                }
                finally
                {
                    try { device.Dispose(); } catch { }
                }
            }
            return CreateCatalog(raw);
        }
        catch (Exception ex)
        {
            // Audio service missing, endpoint removed mid-enumeration, or a locked-down session: callers show an empty list.
            AppLog.Warn("SPEECH_MIC_ENUM_FAILED: " + ex.GetType().Name + ": " + ex.Message);
            return Array.Empty<SpeechMicrophone>();
        }
    }

    /// <summary>Parses the test-only "id|Name;id|Name" catalog. An entry without '|' gets a synthetic id.</summary>
    internal static IReadOnlyList<SpeechMicrophone> ParseFakeDevices(string? spec)
    {
        var raw = new List<(string Id, string Name)>();
        var index = 0;
        foreach (var entry in (spec ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var text = entry.Trim();
            if (text.Length == 0) continue;
            index++;
            var separator = text.IndexOf('|');
            var id = separator >= 0 ? text[..separator].Trim() : "fake-" + index;
            var name = separator >= 0 ? text[(separator + 1)..].Trim() : text;
            if (id.Length == 0) id = "fake-" + index;
            raw.Add((id, name));
        }
        return CreateCatalog(raw);
    }

    /// <summary>Adds the synthetic "System default" entry in front of a device list (pure; for UI and tests).</summary>
    public static IReadOnlyList<SpeechMicrophone> WithDefault(IReadOnlyList<SpeechMicrophone> devices)
    {
        ArgumentNullException.ThrowIfNull(devices);
        var list = new List<SpeechMicrophone>(devices.Count + 1)
        {
            new(string.Empty, DefaultLabel, IsDefault: true),
        };
        foreach (var device in devices)
        {
            if (device.IsDefault) continue;
            list.Add(device);
        }
        return list;
    }

    /// <summary>Builds the friendlier catalog from raw (id, friendly name) pairs, de-duplicating ids and names.</summary>
    internal static IReadOnlyList<SpeechMicrophone> CreateCatalog(IEnumerable<(string Id, string Name)> devices)
    {
        var result = new List<SpeechMicrophone>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (rawId, rawName) in devices)
        {
            var id = (rawId ?? string.Empty).Trim();
            if (id.Length == 0 || !seenIds.Add(id)) continue;
            var baseName = FriendlyName(rawName);
            var name = baseName;
            for (var suffix = 2; !usedNames.Add(name); suffix++) name = baseName + " (" + suffix + ")";
            result.Add(new SpeechMicrophone(id, name));
        }
        return result;
    }

    /// <summary>
    /// Normalises the persisted setting: whitespace, null, "none", "default" and "system default" all mean
    /// "use the system default microphone" (null). Any other value is the stable endpoint id, trimmed.
    /// </summary>
    public static string? NormalizeDeviceId(string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return null;
        if (trimmed.Equals("none", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("default", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("system-default", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals(DefaultLabel, StringComparison.OrdinalIgnoreCase)) return null;
        return trimmed;
    }

    /// <summary>
    /// Cleans a Windows endpoint friendly name for UI: strips control characters, collapses whitespace,
    /// trims quotes and caps very long names. Empty names become "Microphone".
    /// </summary>
    public static string FriendlyName(string? rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName)) return FallbackName;
        var builder = new StringBuilder(Math.Min(rawName.Length, 128));
        var pendingSpace = false;
        foreach (var ch in rawName)
        {
            if (char.IsControl(ch)) continue;
            if (char.IsWhiteSpace(ch))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }
            if (pendingSpace)
            {
                builder.Append(" ");
                pendingSpace = false;
            }
            builder.Append(ch);
        }
        var name = builder.ToString().Trim().Trim('"');
        if (name.Length == 0) return FallbackName;
        const int maxLength = 96;
        if (name.Length > maxLength) name = name[..(maxLength - 1)].TrimEnd() + "\u2026";
        return name;
    }

    /// <summary>
    /// Finds the catalog entry for a persisted value: by stable id first, then by exact friendly name
    /// (so older/name-based values still resolve). Returns null for the system default or an unknown value.
    /// </summary>
    public static SpeechMicrophone? Find(string? deviceId, IReadOnlyList<SpeechMicrophone>? devices = null)
    {
        var normalized = NormalizeDeviceId(deviceId);
        if (normalized is null) return null;
        var list = devices ?? List();
        foreach (var device in list)
        {
            if (device.IsDefault) continue;
            if (string.Equals(device.Id, normalized, StringComparison.OrdinalIgnoreCase)) return device;
        }
        foreach (var device in list)
        {
            if (device.IsDefault) continue;
            if (string.Equals(device.Name, normalized, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(device.Name, FriendlyName(normalized), StringComparison.OrdinalIgnoreCase)) return device;
        }
        return null;
    }

    /// <summary>
    /// Label for a persisted value: "System default", the device's friendly name, or "Unavailable microphone"
    /// when the saved endpoint is no longer present (capture then falls back to the system default).
    /// Pass <paramref name="devices"/> to avoid re-enumerating hardware.
    /// </summary>
    public static string DisplayName(string? deviceId, IReadOnlyList<SpeechMicrophone>? devices = null)
    {
        var normalized = NormalizeDeviceId(deviceId);
        if (normalized is null) return DefaultLabel;
        var match = Find(normalized, devices);
        return match?.Name ?? UnavailableLabel;
    }

    /// <summary>The currently selected microphone id from settings (null = system default).</summary>
    public static string? LoadSelectedDeviceId() => NormalizeDeviceId(SettingsStore.Load().SpeechMicrophoneDevice);

    /// <summary>Persists the selected microphone id (null/"" = system default) to app-settings.json.</summary>
    public static void SaveSelectedDeviceId(string? deviceId)
    {
        var settings = SettingsStore.Load();
        settings.SpeechMicrophoneDevice = NormalizeDeviceId(deviceId);
        SettingsStore.Save(settings);
    }
}
