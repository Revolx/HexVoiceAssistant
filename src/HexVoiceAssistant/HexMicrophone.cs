using System.Text;
using System.Text.Json;

namespace HexVoiceAssistant;

/// <summary>Hex's configured input device (null = system default) and the devices Hex currently sees.</summary>
public sealed record HexMicrophoneInfo(string? ConfiguredDevice, IReadOnlyList<string> Devices);

/// <summary>
/// Reads and changes Hex's own "microphone" setting. Hex owns microphone capture for both push-to-talk and
/// hands-free, so choosing a source here applies to both modes. Uses the Hex CLI only; no direct audio access.
/// </summary>
public static class HexMicrophone
{
    public const string DefaultLabel = "System default";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public static bool IsDefault(string? value) =>
        string.IsNullOrWhiteSpace(value) ||
        string.Equals(value.Trim(), "none", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(value.Trim(), "system default", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(value.Trim(), "system-default", StringComparison.OrdinalIgnoreCase);

    public static string DisplayName(string? value) => IsDefault(value) ? DefaultLabel : value!.Trim();

    public static async Task<HexMicrophoneInfo> ReadAsync(CancellationToken cancellationToken = default)
    {
        var hex = HexCli.Locate() ?? throw new InvalidOperationException("Hex CLI was not found. Install Hex or check PATH, then try Refresh.");
        var settings = await hex.RunAsync(new[] { "settings", "get", "microphone", "--json" }, Timeout, cancellationToken).ConfigureAwait(false);
        if (settings.TimedOut) throw new InvalidOperationException("Hex did not answer while reading its microphone setting.");
        if (settings.ExitCode != 0)
            throw new InvalidOperationException("Could not read Hex's microphone setting. " + Describe(settings));
        var configured = ParseConfigured(settings.StandardOutput);

        var devices = await hex.RunAsync(new[] { "devices" }, Timeout, cancellationToken).ConfigureAwait(false);
        if (devices.TimedOut) throw new InvalidOperationException("Hex did not answer while listing microphones.");
        if (devices.ExitCode != 0)
            throw new InvalidOperationException("Could not list microphones from Hex. " + Describe(devices));
        return new HexMicrophoneInfo(configured, ParseDevices(devices.StandardOutput));
    }

    /// <summary>Sets Hex's microphone by device name, or system default when null/"none".</summary>
    public static async Task SetAsync(string? device, CancellationToken cancellationToken = default)
    {
        var hex = HexCli.Locate() ?? throw new InvalidOperationException("Hex CLI was not found. Install Hex or check PATH, then try again.");
        var value = IsDefault(device) ? null : device!.Trim();
        var temporary = Path.Combine(Path.GetTempPath(), "HexVoiceAssistant-mic-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var json = JsonSerializer.Serialize(new Dictionary<string, string?> { ["microphone"] = value });
            File.WriteAllText(temporary, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            var result = await hex.RunAsync(new[] { "settings", "apply", temporary, "--json" }, Timeout, cancellationToken).ConfigureAwait(false);
            if (result.TimedOut) throw new InvalidOperationException("Hex did not answer while changing the microphone.");
            if (result.ExitCode != 0)
                throw new InvalidOperationException("Hex could not change the microphone. " + Describe(result));
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); } catch { }
        }
    }

    /// <summary>Parses "hex settings get microphone --json" (or plain output) into a device name, or null for default.</summary>
    internal static string? ParseConfigured(string? output)
    {
        var text = (output ?? string.Empty).Trim();
        if (text.Length == 0) return null;
        if (text.StartsWith("{", StringComparison.Ordinal))
        {
            try
            {
                using var document = JsonDocument.Parse(text);
                if (document.RootElement.TryGetProperty("settings", out var settings) && settings.ValueKind == JsonValueKind.Array)
                {
                    foreach (var entry in settings.EnumerateArray())
                    {
                        if (!entry.TryGetProperty("key", out var key) || !string.Equals(key.GetString(), "microphone", StringComparison.OrdinalIgnoreCase)) continue;
                        if (entry.TryGetProperty("value", out var value))
                        {
                            if (value.ValueKind == JsonValueKind.Null) return null;
                            if (value.ValueKind == JsonValueKind.String)
                            {
                                var name = value.GetString();
                                return IsDefault(name) ? null : name!.Trim();
                            }
                        }
                        return null;
                    }
                }
            }
            catch (JsonException)
            {
                // Fall through to plain-text handling below.
            }
        }
        return IsDefault(text) ? null : text;
    }

    /// <summary>Parses one device name per line from "hex devices".</summary>
    internal static IReadOnlyList<string> ParseDevices(string? output)
    {
        var devices = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in (output ?? string.Empty).Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries))
        {
            var name = raw.Trim();
            if (name.Length == 0) continue;
            // Defensive: ignore error/status chatter if a Hex build ever mixes it into stdout.
            if (name.StartsWith("error:", StringComparison.OrdinalIgnoreCase) || name.StartsWith("warning:", StringComparison.OrdinalIgnoreCase)) continue;
            if (seen.Add(name)) devices.Add(name);
        }
        return devices;
    }

    private static string Describe(HexRunResult result)
    {
        var text = result.CombinedOutput.Replace("\r", " ").Replace("\n", " ").Trim();
        if (text.Length == 0) return "Hex exited with code " + result.ExitCode + ".";
        return text.Length <= 200 ? text : text[..197] + "...";
    }
}
