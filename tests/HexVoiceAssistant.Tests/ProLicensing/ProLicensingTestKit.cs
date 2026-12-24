using System.Security.Cryptography;
using System.Text.Json;
using HexVoiceAssistant;

namespace HexVoiceAssistant.Tests.ProLicensing;

/// <summary>Ephemeral-key helpers for the Pro redeem-code tests. No production private key is ever used or stored.</summary>
internal static class ProTestCodes
{
    // Fixed, syntactically valid device ids; no real PC's device id appears in the repository.
    public const string DeviceA = "ABCD-EFGH-JKMN-PQRS";
    public const string DeviceB = "1234-5678-9ABC-DEFG";
    public static readonly DateTime IssuedUtc = new(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc);

    public static ECDsa NewKey() => ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public static byte[] DeviceBinding(string deviceId)
    {
        if (!ProCodeCodec.TryDecodeDeviceId(deviceId, out var binding)) throw new ArgumentException("Bad test device id: " + deviceId);
        return binding;
    }

    /// <summary>Builds and signs a code with the supplied key. Optional mutatePayload lets tests sign odd payloads.</summary>
    public static string Issue(
        ECDsa key,
        string deviceId = DeviceA,
        byte[]? codeId = null,
        DateTime? issuedUtc = null,
        Action<byte[]>? mutatePayload = null)
    {
        var id = codeId ?? RandomNumberGenerator.GetBytes(ProCodeCodec.CodeIdBytes);
        var payload = ProCodeCodec.BuildPayload(id, DeviceBinding(deviceId), issuedUtc ?? IssuedUtc);
        mutatePayload?.Invoke(payload);
        var signature = ProCodeCodec.SignPayload(key, payload);
        return ProCodeCodec.EncodeSigned(payload, signature);
    }

    public static string IssueWithCodeId(ECDsa key, byte[] codeId, string deviceId = DeviceA, DateTime? issuedUtc = null) =>
        Issue(key, deviceId, codeId, issuedUtc);

    public static byte[] DecodeRaw(string code)
    {
        var status = ProCodeCodec.TryDecodeRaw(code, out var raw, out _);
        if (status != ProCodeStatus.Valid) throw new InvalidOperationException("Test code did not decode: " + status);
        return raw;
    }

    /// <summary>Re-encodes raw bytes (payload + signature) exactly as a code, bypassing signing.</summary>
    public static string EncodeRaw(byte[] raw) =>
        ProCodeCodec.EncodeSigned(raw.AsSpan(0, ProCodeCodec.PayloadBytes), raw.AsSpan(ProCodeCodec.PayloadBytes, ProCodeCodec.SignatureBytes));

    /// <summary>Flips the low bit of one raw byte (payload or signature) and re-encodes the code.</summary>
    public static string FlipRawByte(string code, int rawIndex)
    {
        var raw = DecodeRaw(code);
        raw[rawIndex] ^= 0x01;
        return EncodeRaw(raw);
    }

    public static string LicenseJson(string code, string format = ProLicenseStore.FileFormat, int version = ProLicenseStore.FileVersion) =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["format"] = format,
            ["version"] = version,
            ["code"] = code,
            ["codeId"] = "000000000000",
            ["deviceId"] = DeviceA,
            ["redeemedAtUtc"] = "2026-12-24T00:00:00.0000000Z",
        });
}

/// <summary>
/// Isolates ProEntitlement's process-wide state and environment variables. 0.44: unit tests use the in-process
/// <see cref="ProEntitlement.TestOverride"/> seam (the HEXVOICE_E2E_PRO environment override is compiled only into
/// the UI harness build); the environment variable is cleared for the lifetime of the scope so a stray harness
/// variable can never change a unit-test result.
/// </summary>
internal sealed class ProEntitlementScope : IDisposable
{
    private readonly string? _override;
    private readonly string? _storeMode;

    public ProEntitlementScope(string? proOverride = null, string? storeMode = null)
    {
        _override = Environment.GetEnvironmentVariable(ProEntitlement.EnvOverride);
        _storeMode = Environment.GetEnvironmentVariable("HEXVOICE_E2E_STORE_MODE");
        Environment.SetEnvironmentVariable(ProEntitlement.EnvOverride, null);
        Environment.SetEnvironmentVariable("HEXVOICE_E2E_STORE_MODE", storeMode);
        StoreMode.ResetForTests();
        ProEntitlement.TestOverride = proOverride is null ? null : ProEntitlement.ResolveOverride(proOverride);
        ProEntitlement.ResetForTests();
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(ProEntitlement.EnvOverride, _override);
        Environment.SetEnvironmentVariable("HEXVOICE_E2E_STORE_MODE", _storeMode);
        StoreMode.ResetForTests();
        ProEntitlement.TestOverride = null;
        ProEntitlement.ResetForTests();
    }
}
