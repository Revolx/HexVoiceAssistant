using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace HexVoiceAssistant;

/// <summary>One active WASAPI render endpoint: stable endpoint id + Windows friendly name.</summary>
internal sealed record AudioOutputDevice(string Id, string Name);

/// <summary>Result of enumerating the active render endpoints plus the current default (console role) device id.</summary>
internal sealed record AudioOutputSnapshot(bool Success, IReadOnlyList<AudioOutputDevice> Devices, string? DefaultDeviceId, string? Detail = null)
{
    public static AudioOutputSnapshot ReadFailed(string? detail = null) => new(false, Array.Empty<AudioOutputDevice>(), null, detail);

    /// <summary>The default device object when the default id is still present in the active device list; otherwise null.</summary>
    public AudioOutputDevice? DefaultDevice => DefaultDeviceId is null
        ? null
        : Devices.FirstOrDefault(device => string.Equals(device.Id, DefaultDeviceId, StringComparison.OrdinalIgnoreCase));

    public int DefaultIndex => DefaultDevice is { } match ? IndexOf(match) : -1;

    public int IndexOf(AudioOutputDevice device)
    {
        for (var index = 0; index < Devices.Count; index++)
        {
            if (ReferenceEquals(Devices[index], device) || string.Equals(Devices[index].Id, device.Id, StringComparison.OrdinalIgnoreCase)) return index;
        }
        return -1;
    }
}

internal enum AudioOutputSwitchOutcome
{
    Switched,
    ReadBackMismatch,
    Unsupported,
    Failed,
}

internal sealed record AudioOutputSwitchResult(AudioOutputSwitchOutcome Outcome, string? Detail = null);

/// <summary>
/// 0.53 injectable seam for the default audio output device. Read() enumerates active render endpoints + the
/// current default; SetDefault(id) changes the default for the console/multimedia/communications roles and reads
/// the default back. Tests and dry runs never reach the real implementation.
/// </summary>
internal interface IAudioOutputActions
{
    AudioOutputSnapshot Read();
    AudioOutputSwitchResult SetDefault(string deviceId);
}

internal enum AudioOutputMatchKind
{
    None,
    Unique,
    Ambiguous,
}

internal sealed record AudioOutputMatch(AudioOutputMatchKind Kind, AudioOutputDevice? Device, IReadOnlyList<AudioOutputDevice> Candidates)
{
    public static AudioOutputMatch None { get; } = new(AudioOutputMatchKind.None, null, Array.Empty<AudioOutputDevice>());
}

/// <summary>
/// Pure friendly-name matcher for "switch audio to …" queries. Device names come from Windows, e.g.
/// "Speakers (Realtek(R) Audio)" or "Headphones (Realtek(R) Audio)". Matching is case/punctuation-insensitive
/// and tiered: exact full name, exact core label (before the first parenthesis), contiguous phrase in the name,
/// then all words present in any order. Common spoken synonyms (headset/headphones, speaker/speakers, bt/bluetooth)
/// are tried when the spoken word does not literally appear. A query that fits more than one device is reported as
/// Ambiguous with the candidates so the caller can ask for the full name; never guesses.
/// </summary>
internal static class AudioOutputMatcher
{
    private static readonly Dictionary<string, string[]> Synonyms = new(StringComparer.Ordinal)
    {
        ["headphone"] = new[] { "headphones", "headset" },
        ["headphones"] = new[] { "headphone", "headset" },
        ["headset"] = new[] { "headphones", "headphone", "earphones" },
        ["earphone"] = new[] { "earphones", "headphones", "headset" },
        ["earphones"] = new[] { "earphone", "headphones", "headset" },
        ["earbud"] = new[] { "earbuds", "headphones", "earphones" },
        ["earbuds"] = new[] { "earbud", "headphones", "earphones" },
        ["speaker"] = new[] { "speakers" },
        ["speakers"] = new[] { "speaker" },
        ["bt"] = new[] { "bluetooth" },
        ["bluetooth"] = new[] { "bt" },
        ["tv"] = new[] { "hdmi" },
        ["hdmi"] = new[] { "tv" },
    };

    private static readonly HashSet<string> LeadingFillers = new(StringComparer.Ordinal) { "the", "my", "our", "a", "an" };

    public static AudioOutputMatch Match(string? query, IReadOnlyList<AudioOutputDevice>? devices)
    {
        if (devices is null || devices.Count == 0) return AudioOutputMatch.None;
        var normalized = NormalizeQuery(query);
        if (normalized.Length == 0) return AudioOutputMatch.None;

        foreach (var variant in BuildVariants(normalized))
        {
            var hits = MatchInTier(variant, devices, exactName: true);
            if (hits.Count == 0) hits = MatchInTier(variant, devices, exactName: false);
            if (hits.Count > 0) return FromHits(hits);
        }
        return AudioOutputMatch.None;
    }

    private static AudioOutputMatch FromHits(List<AudioOutputDevice> hits) =>
        hits.Count == 1
            ? new AudioOutputMatch(AudioOutputMatchKind.Unique, hits[0], hits)
            : new AudioOutputMatch(AudioOutputMatchKind.Ambiguous, null, hits);

    private static List<AudioOutputDevice> MatchInTier(string variant, IReadOnlyList<AudioOutputDevice> devices, bool exactName)
    {
        var queries = Tokens(variant);
        var result = new List<AudioOutputDevice>();
        foreach (var device in devices)
        {
            var full = VoiceCommandText.Normalize(device.Name);
            bool hit;
            if (exactName)
            {
                hit = string.Equals(full, variant, StringComparison.Ordinal) ||
                      string.Equals(CoreLabel(device.Name), variant, StringComparison.Ordinal);
            }
            else
            {
                var nameTokens = Tokens(full);
                hit = ContainsSequence(nameTokens, queries) || queries.All(token => nameTokens.Contains(token));
            }
            if (hit) result.Add(device);
        }
        return result;
    }

    /// <summary>The query plus single-word synonym substitutions (e.g. "headset" -> "headphones").</summary>
    private static IEnumerable<string> BuildVariants(string normalized)
    {
        yield return normalized;
        var tokens = Tokens(normalized);
        for (var index = 0; index < tokens.Length; index++)
        {
            if (!Synonyms.TryGetValue(tokens[index], out var replacements)) continue;
            foreach (var replacement in replacements)
            {
                var copy = (string[])tokens.Clone();
                copy[index] = replacement;
                var variant = string.Join(' ', copy);
                if (!string.Equals(variant, normalized, StringComparison.Ordinal)) yield return variant;
            }
        }
    }

    private static string NormalizeQuery(string? query)
    {
        var tokens = Tokens(VoiceCommandText.Normalize(query)).ToList();
        while (tokens.Count > 0 && LeadingFillers.Contains(tokens[0])) tokens.RemoveAt(0);
        while (tokens.Count > 0 && tokens[^1] == "please") tokens.RemoveAt(tokens.Count - 1);
        return string.Join(' ', tokens);
    }

    private static string CoreLabel(string name)
    {
        // Normalize() strips parentheses, so take the core label (before the first "(") from the raw name first.
        var parenthesis = name.IndexOf('(');
        var core = parenthesis > 0 ? name[..parenthesis] : name;
        var normalized = VoiceCommandText.Normalize(core);
        return normalized.Length > 0 ? normalized : VoiceCommandText.Normalize(name);
    }

    private static string[] Tokens(string normalized) => normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static bool ContainsSequence(string[] haystack, string[] needle)
    {
        if (needle.Length == 0 || needle.Length > haystack.Length) return false;
        for (var start = 0; start <= haystack.Length - needle.Length; start++)
        {
            var match = true;
            for (var offset = 0; offset < needle.Length; offset++)
            {
                if (!string.Equals(haystack[start + offset], needle[offset], StringComparison.Ordinal)) { match = false; break; }
            }
            if (match) return true;
        }
        return false;
    }
}

/// <summary>
/// Real Windows backend: NAudio (already a dependency) enumerates the active WASAPI render endpoints and the
/// default console-role endpoint. Switching uses the standard undocumented IPolicyConfig COM interface
/// (CLSID 870af99c-171d-4f9e-af0d-e63df40c2bc9, IID f8679f50-850a-41cf-9c72-430f290290c8) SetDefaultEndpoint for
/// console, multimedia and communications, then reads the default back from a fresh enumerator. Local only; no new
/// package. Never throws (returns a Failed/Unsupported result instead).
/// </summary>
internal sealed class WindowsAudioOutputActions : IAudioOutputActions
{
    private const string PolicyConfigClientClsid = "870af99c-171d-4f9e-af0d-e63df40c2bc9";

    public AudioOutputSnapshot Read()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            string? defaultId = null;
            try
            {
                if (enumerator.HasDefaultAudioEndpoint(DataFlow.Render, Role.Console))
                {
                    using var current = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Console);
                    defaultId = current.ID;
                }
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException or UnauthorizedAccessException)
            {
                defaultId = null;
            }

            var devices = new List<AudioOutputDevice>();
            var collection = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            foreach (var device in collection)
            {
                try
                {
                    var id = device.ID;
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    var name = string.Empty;
                    try { name = (device.FriendlyName ?? string.Empty).Trim(); }
                    catch (Exception ex) when (ex is COMException or InvalidOperationException or UnauthorizedAccessException) { }
                    if (name.Length == 0) name = "Audio output " + (devices.Count + 1);
                    devices.Add(new AudioOutputDevice(id, name));
                }
                finally
                {
                    try { device.Dispose(); } catch { }
                }
            }
            return new AudioOutputSnapshot(true, devices, defaultId);
        }
        catch (Exception ex)
        {
            return AudioOutputSnapshot.ReadFailed(ex.Message);
        }
    }

    public AudioOutputSwitchResult SetDefault(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return new AudioOutputSwitchResult(AudioOutputSwitchOutcome.Failed, "The audio output device id was empty.");

        object? policy = null;
        try
        {
            var type = Type.GetTypeFromCLSID(new Guid(PolicyConfigClientClsid));
            if (type is null) return new AudioOutputSwitchResult(AudioOutputSwitchOutcome.Unsupported, "The Windows audio policy COM class is not available.");
            policy = Activator.CreateInstance(type);
            if (policy is not IPolicyConfig config)
                return new AudioOutputSwitchResult(AudioOutputSwitchOutcome.Unsupported, "The Windows audio policy COM interface is not available.");

            var accepted = 0;
            // eConsole, eMultimedia, eCommunications: the Settings app switches all three roles together.
            foreach (var role in new[] { 0, 1, 2 })
            {
                try
                {
                    if (config.SetDefaultEndpoint(deviceId, role) >= 0) accepted++;
                }
                catch (COMException) { }
            }
            if (accepted == 0) return new AudioOutputSwitchResult(AudioOutputSwitchOutcome.Unsupported, "Windows rejected the default audio output change.");
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or InvalidOperationException or UnauthorizedAccessException or
                                       NotSupportedException or PlatformNotSupportedException or DllNotFoundException or
                                       EntryPointNotFoundException or TypeInitializationException)
        {
            var unsupported = ex is COMException com && com.HResult == unchecked((int)0x80040154);
            return new AudioOutputSwitchResult(unsupported ? AudioOutputSwitchOutcome.Unsupported : AudioOutputSwitchOutcome.Failed, ex.Message);
        }
        catch (Exception ex)
        {
            return new AudioOutputSwitchResult(AudioOutputSwitchOutcome.Failed, ex.Message);
        }
        finally
        {
            ReleaseComObject(policy);
        }

        try
        {
            // Read the default back from a fresh enumerator: only a matching endpoint counts as Switched.
            using var enumerator = new MMDeviceEnumerator();
            if (!enumerator.HasDefaultAudioEndpoint(DataFlow.Render, Role.Console))
                return new AudioOutputSwitchResult(AudioOutputSwitchOutcome.ReadBackMismatch, "Windows reports no default audio output after the change.");
            using var current = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Console);
            if (!string.Equals(current.ID, deviceId, StringComparison.OrdinalIgnoreCase))
                return new AudioOutputSwitchResult(AudioOutputSwitchOutcome.ReadBackMismatch, "The default audio output still belongs to a different device.");
            return new AudioOutputSwitchResult(AudioOutputSwitchOutcome.Switched);
        }
        catch (Exception ex)
        {
            return new AudioOutputSwitchResult(AudioOutputSwitchOutcome.Failed, ex.Message);
        }
    }

    private static void ReleaseComObject(object? value)
    {
        if (value is null || !Marshal.IsComObject(value)) return;
        try { Marshal.ReleaseComObject(value); }
        catch (Exception) { }
    }

    // IPolicyConfig vtable (Win7+): the first ten entries must keep their order so SetDefaultEndpoint is slot 10.
    [ComImport]
    [Guid("f8679f50-850a-41cf-9c72-430f290290c8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, out IntPtr ppFormat);
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, [MarshalAs(UnmanagedType.Bool)] bool bDefault, out IntPtr ppFormat);
        [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pEndpointFormat, IntPtr pMixFormat);
        [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, [MarshalAs(UnmanagedType.Bool)] bool bDefault, out long pmftDefaultPeriod, out long pmftMinimumPeriod);
        [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, ref long pmftPeriod);
        [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, out IntPtr pMode);
        [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pMode);
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr key, IntPtr pv);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr key, IntPtr pv);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int role);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, [MarshalAs(UnmanagedType.Bool)] bool bVisible);
    }
}
