using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using NAudio;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace HexVoiceAssistant;

/// <summary>
/// One render audio session as seen through Windows Core Audio (WASAPI). <see cref="Key"/> is an opaque session
/// identifier used only to apply a change and read the same session back; it is never logged, shown or recorded.
/// </summary>
internal sealed record AppAudioSession(
    string Key,
    int ProcessId,
    string ProcessName,
    string DisplayName,
    IReadOnlyList<string> CandidateNames,
    int Percent,
    bool Muted);

/// <summary>
/// 0.53 injectable seam for per-app volume/mute. The real implementation reads Windows Core Audio audio sessions
/// through NAudio (already a dependency); unit tests and the dry-run seam substitute an in-memory fake so no real
/// audio device is touched.
/// </summary>
internal interface IAppAudioSessions
{
    /// <summary>All non-expired render sessions on active render endpoints. False when Core Audio cannot be read.</summary>
    bool TryReadSessions(out IReadOnlyList<AppAudioSession> sessions);

    /// <summary>Sets one session volume (0-100). False when the session has gone or the change failed.</summary>
    bool TrySetVolume(string sessionKey, int percent);

    /// <summary>Sets one session mute state. False when the session has gone or the change failed.</summary>
    bool TrySetMute(string sessionKey, bool muted);
}

/// <summary>Exception shapes the Core Audio / session APIs and process metadata can reasonably throw on a Windows box.</summary>
internal static class AppAudioExceptions
{
    public static bool IsRecoverable(Exception ex) =>
        ex is COMException or InvalidCastException or InvalidOperationException or UnauthorizedAccessException or
            IOException or Win32Exception or NotSupportedException or PlatformNotSupportedException or
            DllNotFoundException or EntryPointNotFoundException or ArgumentException or MmException;
}

/// <summary>
/// Real Windows Core Audio audio-session reader/controller (WASAPI via NAudio.CoreAudioApi). Enumerates the
/// non-expired sessions of every active render endpoint (so an app is found even when its stream is momentarily
/// Inactive, matching the Windows Volume Mixer) and reads/writes each session's SimpleAudioVolume. Never logs.
/// </summary>
internal sealed class CoreAudioAppSessions : IAppAudioSessions
{
    public bool TryReadSessions(out IReadOnlyList<AppAudioSession> sessions)
    {
        var list = new List<AppAudioSession>();
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            for (var deviceIndex = 0; deviceIndex < devices.Count; deviceIndex++)
            {
                MMDevice? device = null;
                AudioSessionManager? manager = null;
                try
                {
                    device = devices[deviceIndex];
                    var deviceId = SafeDeviceId(device);
                    manager = device.AudioSessionManager;
                    var controls = manager.Sessions;
                    for (var sessionIndex = 0; sessionIndex < controls.Count; sessionIndex++)
                    {
                        AudioSessionControl? control = null;
                        try
                        {
                            control = controls[sessionIndex];
                            if (control is null) continue;
                            if (control.State == AudioSessionState.AudioSessionStateExpired) continue;
                            var described = Describe(control, deviceId, sessionIndex);
                            if (described is not null) list.Add(described);
                        }
                        catch (Exception ex) when (AppAudioExceptions.IsRecoverable(ex)) { }
                        finally
                        {
                            control?.Dispose();
                        }
                    }
                }
                catch (Exception ex) when (AppAudioExceptions.IsRecoverable(ex)) { }
                finally
                {
                    manager?.Dispose();
                    device?.Dispose();
                }
            }
        }
        catch (Exception ex) when (AppAudioExceptions.IsRecoverable(ex))
        {
            sessions = Array.Empty<AppAudioSession>();
            return false;
        }
        sessions = list;
        return true;
    }

    public bool TrySetVolume(string sessionKey, int percent)
    {
        if (string.IsNullOrEmpty(sessionKey)) return false;
        var level = Math.Clamp(percent, 0, 100) / 100f;
        return TryWithSession(sessionKey, control =>
        {
            var volume = control.SimpleAudioVolume;
            if (volume is null) return false;
            volume.Volume = level;
            return true;
        });
    }

    public bool TrySetMute(string sessionKey, bool muted)
    {
        if (string.IsNullOrEmpty(sessionKey)) return false;
        return TryWithSession(sessionKey, control =>
        {
            var volume = control.SimpleAudioVolume;
            if (volume is null) return false;
            volume.Mute = muted;
            return true;
        });
    }

    private static bool TryWithSession(string sessionKey, Func<AudioSessionControl, bool> body)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            for (var deviceIndex = 0; deviceIndex < devices.Count; deviceIndex++)
            {
                MMDevice? device = null;
                AudioSessionManager? manager = null;
                try
                {
                    device = devices[deviceIndex];
                    var deviceId = SafeDeviceId(device);
                    manager = device.AudioSessionManager;
                    var controls = manager.Sessions;
                    for (var sessionIndex = 0; sessionIndex < controls.Count; sessionIndex++)
                    {
                        AudioSessionControl? control = null;
                        try
                        {
                            control = controls[sessionIndex];
                            if (control is null) continue;
                            if (!string.Equals(BuildKey(control, deviceId, sessionIndex), sessionKey, StringComparison.Ordinal)) continue;
                            return body(control);
                        }
                        catch (Exception ex) when (AppAudioExceptions.IsRecoverable(ex)) { }
                        finally
                        {
                            control?.Dispose();
                        }
                    }
                }
                catch (Exception ex) when (AppAudioExceptions.IsRecoverable(ex)) { }
                finally
                {
                    manager?.Dispose();
                    device?.Dispose();
                }
            }
        }
        catch (Exception ex) when (AppAudioExceptions.IsRecoverable(ex)) { }
        return false;
    }

    private static string SafeDeviceId(MMDevice device)
    {
        try { return device.ID ?? string.Empty; }
        catch (Exception ex) when (AppAudioExceptions.IsRecoverable(ex)) { return string.Empty; }
    }

    private static string BuildKey(AudioSessionControl control, string deviceId, int index)
    {
        var rawPid = control.GetProcessID;
        var systemSounds = false;
        try { systemSounds = control.IsSystemSoundsSession; }
        catch (Exception ex) when (AppAudioExceptions.IsRecoverable(ex)) { }
        string? instanceId = null;
        try { instanceId = control.GetSessionInstanceIdentifier; }
        catch (Exception ex) when (AppAudioExceptions.IsRecoverable(ex)) { }
        return ComposeKey(rawPid, systemSounds, instanceId, deviceId, index);
    }

    private static string ComposeKey(uint rawPid, bool systemSounds, string? instanceId, string deviceId, int index)
    {
        var prefix = systemSounds || rawPid == 0 ? "system" : rawPid.ToString(CultureInfo.InvariantCulture);
        var instance = string.IsNullOrWhiteSpace(instanceId)
            ? deviceId + "|" + index.ToString(CultureInfo.InvariantCulture)
            : instanceId;
        return prefix + "|" + instance;
    }

    private static AppAudioSession? Describe(AudioSessionControl control, string deviceId, int index)
    {
        uint rawPid;
        try { rawPid = control.GetProcessID; }
        catch (Exception ex) when (AppAudioExceptions.IsRecoverable(ex)) { return null; }

        float scalar;
        bool muted;
        try
        {
            var volume = control.SimpleAudioVolume;
            if (volume is null) return null;
            scalar = volume.Volume;
            muted = volume.Mute;
        }
        catch (Exception ex) when (AppAudioExceptions.IsRecoverable(ex)) { return null; }

        var percent = PercentFromScalar(scalar);

        var systemSounds = rawPid == 0;
        try { systemSounds = control.IsSystemSoundsSession; }
        catch (Exception ex) when (AppAudioExceptions.IsRecoverable(ex)) { }

        string? instanceId = null;
        try { instanceId = control.GetSessionInstanceIdentifier; }
        catch (Exception ex) when (AppAudioExceptions.IsRecoverable(ex)) { }
        var key = ComposeKey(rawPid, systemSounds, instanceId, deviceId, index);

        string? sessionDisplay = null;
        try { sessionDisplay = CleanLabel(control.DisplayName); }
        catch (Exception ex) when (AppAudioExceptions.IsRecoverable(ex)) { }

        if (systemSounds)
        {
            return new AppAudioSession(key, 0, "system sounds", "System Sounds", new[] { "system sounds", "system sound" }, percent, muted);
        }

        var pid = rawPid > int.MaxValue ? int.MaxValue : (int)rawPid;
        string? processName = null;
        string? exeStem = null;
        string? fileDescription = null;
        string? productName = null;
        try
        {
            using var process = Process.GetProcessById(pid);
            try { processName = CleanLabel(process.ProcessName); }
            catch (Exception ex) when (AppAudioExceptions.IsRecoverable(ex)) { }
            try
            {
                var module = process.MainModule;
                if (module is not null)
                {
                    var file = module.FileName;
                    if (!string.IsNullOrWhiteSpace(file)) exeStem = CleanLabel(Path.GetFileNameWithoutExtension(file));
                    var info = module.FileVersionInfo;
                    if (info is not null)
                    {
                        fileDescription = CleanLabel(info.FileDescription);
                        productName = CleanLabel(info.ProductName);
                    }
                }
            }
            catch (Exception ex) when (AppAudioExceptions.IsRecoverable(ex)) { }
        }
        catch (Exception ex) when (AppAudioExceptions.IsRecoverable(ex)) { }

        if (exeStem is null && instanceId is not null) exeStem = StemFromSessionIdentifier(instanceId);
        if (processName is null) processName = exeStem ?? StemFromExeLabel(sessionDisplay);

        var candidates = new List<string>();
        AddCandidate(candidates, processName);
        AddCandidate(candidates, exeStem);
        AddCandidate(candidates, fileDescription);
        AddCandidate(candidates, productName);
        AddCandidate(candidates, sessionDisplay);
        var displayStem = StemFromExeLabel(sessionDisplay);
        if (displayStem is not null) AddCandidate(candidates, displayStem);

        var display = FirstNonEmpty(fileDescription, productName, sessionDisplay, Humanize(processName), "App " + pid.ToString(CultureInfo.InvariantCulture));
        return new AppAudioSession(key, pid, processName ?? string.Empty, display, candidates, percent, muted);
    }

    private static int PercentFromScalar(float scalar) => Math.Clamp((int)Math.Round(scalar * 100f), 0, 100);

    /// <summary>Friendly app label: no paths, no control characters, whitespace collapsed, bounded length.</summary>
    private static string? CleanLabel(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var collapsed = string.Join(" ", value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim();
        if (collapsed.Length == 0 || collapsed.Length > 80) return null;
        if (collapsed.IndexOfAny(new[] { '\\', '/', '\0', '\r', '\n' }) >= 0) return null;
        return collapsed;
    }

    private static void AddCandidate(List<string> candidates, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        if (value.IndexOfAny(new[] { '\\', '/', '\0', '\r', '\n' }) >= 0) return;
        candidates.Add(value.Trim());
    }

    /// <summary>Extracts the executable stem from a Core Audio session identifier (never logged or displayed).</summary>
    private static string? StemFromSessionIdentifier(string? identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier)) return null;
        var bar = identifier.LastIndexOf('|');
        var path = bar >= 0 ? identifier[(bar + 1)..] : identifier;
        var percent = path.IndexOf('%');
        if (percent > 0) path = path[..percent];
        return StemFromExeLabel(path);
    }

    private static string? StemFromExeLabel(string? label)
    {
        if (string.IsNullOrWhiteSpace(label)) return null;
        if (!label.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        var stem = Path.GetFileNameWithoutExtension(label);
        if (string.IsNullOrWhiteSpace(stem)) return null;
        var cleaned = CleanLabel(stem);
        return string.IsNullOrEmpty(cleaned) ? null : cleaned;
    }

    private static string FirstNonEmpty(params string?[] values)
    {
        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value)) return value.Trim();
        }
        return string.Empty;
    }

    private static string Humanize(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return string.Empty;
        var name = processName.Trim();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        if (name.Length == 0) return string.Empty;
        return char.ToUpperInvariant(name[0]) + name[1..];
    }
}
