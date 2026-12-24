using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace HexVoiceAssistant;

/// <summary>
/// 0.43 stable, privacy-preserving device identity for Pro redeem codes. The public device id is 16 Crockford
/// characters (the 10-byte binding embedded in a code) derived from SHA-256 over the Windows machine GUID, the
/// current Windows user SID and an app salt. Raw hardware / account identifiers are never displayed, logged, or
/// put in a code. If the machine GUID or the SID cannot be read, a salted hash of the machine/user names is used;
/// as a last resort a random seed is persisted under LocalAppData so the id stays stable across restarts.
/// The generator shares this source file so "device" prints the same id the app shows.
/// </summary>
internal static class ProDeviceIdentity
{
    internal const string AppSalt = "HexVoiceAssistant.ProDevice.v1";
    private const string FallbackSalt = "HexVoiceAssistant.ProDevice.fallback.v1";
    private const string PersistedSalt = "HexVoiceAssistant.ProDevice.persisted.v1";
    private const string MachineGuidKeyPath = @"SOFTWARE\Microsoft\Cryptography";
    private const string FallbackFileName = "pro-device-fallback.txt";

    private static readonly object Gate = new();
    private static string? _persistedSeed;

    /// <summary>The device id shown to the user as "Device ID" and embedded in every code issued for this PC.</summary>
    public static string GetDeviceId()
    {
        var machineGuid = TryGetMachineGuid();
        var sid = TryGetUserSid();
        if (!string.IsNullOrWhiteSpace(machineGuid) && !string.IsNullOrWhiteSpace(sid))
            return ComputeDeviceId(machineGuid!, sid!);

        var seed = BuildFallbackSeed();
        if (seed.Length > 0) return ComputeFallbackDeviceId(seed);

        var persisted = TryGetPersistedSeed();
        return persisted is null ? ComputeFallbackDeviceId("unavailable") : ComputePersistedDeviceId(persisted);
    }

    /// <summary>Primary derivation: SHA-256(app salt | machine GUID | user SID), first 10 bytes, shown as XXXX-XXXX-XXXX-XXXX.</summary>
    internal static string ComputeDeviceId(string machineGuid, string userSid)
    {
        var material = AppSalt + "|" + machineGuid.Trim().ToUpperInvariant() + "|" + userSid.Trim().ToUpperInvariant();
        return HashToDeviceId(material);
    }

    /// <summary>Fallback derivation when the machine GUID or SID is unavailable: SHA-256(salt | machine | user | domain).</summary>
    internal static string ComputeFallbackDeviceId(string seed)
    {
        return HashToDeviceId(FallbackSalt + "|" + (seed ?? string.Empty).Trim().ToUpperInvariant());
    }

    private static string ComputePersistedDeviceId(string seed) =>
        HashToDeviceId(PersistedSalt + "|" + seed.Trim());

    private static string HashToDeviceId(string material)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(material));
        return ProCodeCodec.EncodeDeviceId(hash.AsSpan(0, ProCodeCodec.DeviceBindingBytes));
    }

    private static string? TryGetMachineGuid()
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(MachineGuidKeyPath) ?? Registry.LocalMachine.OpenSubKey(MachineGuidKeyPath);
            var value = key?.GetValue("MachineGuid") as string;
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }
        catch
        {
            // A locked-down or unusual registry must never stop the app from starting; fall through to the next source.
            return null;
        }
    }

    private static string? TryGetUserSid()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var value = identity.User?.Value;
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }
        catch
        {
            return null;
        }
    }

    private static string BuildFallbackSeed()
    {
        try
        {
            var parts = new[] { Environment.MachineName, Environment.UserName, Environment.UserDomainName };
            var joined = string.Join("|", parts);
            return string.IsNullOrWhiteSpace(joined.Replace("|", string.Empty)) ? string.Empty : joined;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string? TryGetPersistedSeed()
    {
        lock (Gate)
        {
            if (_persistedSeed is not null) return _persistedSeed;
            try
            {
                var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HexVoiceAssistant", FallbackFileName);
                if (File.Exists(path))
                {
                    var existing = File.ReadAllText(path, Encoding.UTF8).Trim();
                    if (existing.Length is >= 8 and <= 128) { _persistedSeed = existing; return existing; }
                }
                var seed = Guid.NewGuid().ToString("N");
                var directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.WriteAllText(path, seed, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                _persistedSeed = seed;
                return seed;
            }
            catch
            {
                return null;
            }
        }
    }
}
