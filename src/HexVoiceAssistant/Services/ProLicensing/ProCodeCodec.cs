using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace HexVoiceAssistant;

internal enum ProCodeStatus
{
    Valid,
    Missing,
    Malformed,
    UnsupportedVersion,
    UnsupportedKind,
    BadSignature,
    WrongDevice,
}

/// <summary>Result of checking one redeem code against a device id and a public key. Never carries the raw code.</summary>
internal sealed class ProCodeValidation
{
    public ProCodeStatus Status { get; init; }

    /// <summary>User-facing message. Safe to show inline in the redeem dialog.</summary>
    public string Message { get; init; } = string.Empty;

    /// <summary>Short machine-readable reason for logs (missing, malformed, bad_signature, wrong_device, ...).</summary>
    public string Reason { get; init; } = string.Empty;

    /// <summary>6-byte random code id as 12 uppercase hex characters (empty when the payload could not be read).</summary>
    public string CodeId { get; init; } = string.Empty;

    /// <summary>First two groups of the device binding, for metadata-only logs (for example ABCD-EFGH).</summary>
    public string DeviceShort { get; init; } = string.Empty;

    /// <summary>Issue date carried (and signed) in the code. Informational: every code is a lifetime unlock.</summary>
    public DateOnly? IssuedOn { get; init; }

    public bool IsValid => Status == ProCodeStatus.Valid;
}

/// <summary>
/// 0.43 offline Pro redeem-code format and crypto. Pure, deterministic, no file system or UI dependencies, so the
/// owner generator and the unit tests share it directly.
///
/// A code is Crockford Base32 over 84 bytes:
///   payload   = version(1) | kind(1) | issueDay(2, big-endian days since 2024-01-01 UTC) | codeId(6) | deviceBinding(10)
///   signature = ECDSA P-256 / SHA-256 over the 20-byte payload, IEEE P1363 r||s (64 bytes)
/// Canonical text is "HVA1-" + 135 characters (140 chars). FormatForDisplay groups the body in fives for reading,
/// and NormalizeCode tolerates spaces, newlines, hyphens, lower case and Crockford's I/L/O ambiguity.
/// </summary>
internal static class ProCodeCodec
{
    public const string Prefix = "HVA1";
    public const byte CurrentVersion = 1;
    public const byte KindProLifetime = 1;
    public const int CodeIdBytes = 6;
    public const int DeviceBindingBytes = 10;
    public const int PayloadBytes = 20;
    public const int SignatureBytes = 64;
    public const int RawBytes = PayloadBytes + SignatureBytes;
    public const int EncodedChars = 135; // ceil(84 * 8 / 5)
    public const int DeviceIdChars = 16; // 10 bytes of binding

    public static readonly DateTime IssueEpochUtc = new(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public const string CrockfordAlphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    private const string MissingMessage = "Enter a Pro redeem code.";
    private const string MalformedMessage = "That doesn't look like a Hex Voice Assistant Pro code. Check that the whole code was copied, then try again.";
    private const string VersionMessage = "This Pro code was made for a newer version of Hex Voice Assistant. Update the app and try again.";
    private const string KindMessage = "This is not a Pro unlock code.";
    private const string SignatureMessage = "This Pro code isn't valid. Check that it was copied correctly, or ask the owner for a new code.";
    private const string DeviceMessage = "This Pro code was issued for a different PC. Pro codes are device-bound and can only be redeemed on the PC they were made for.";

    /// <summary>Builds the signed 20-byte payload for a lifetime Pro code bound to one device.</summary>
    public static byte[] BuildPayload(ReadOnlySpan<byte> codeId, ReadOnlySpan<byte> deviceBinding, DateTime issuedUtc)
    {
        if (codeId.Length != CodeIdBytes) throw new ArgumentException("A code id is exactly 6 bytes.", nameof(codeId));
        if (deviceBinding.Length != DeviceBindingBytes) throw new ArgumentException("A device binding is exactly 10 bytes.", nameof(deviceBinding));
        var days = (issuedUtc.ToUniversalTime().Date - IssueEpochUtc).Days;
        if (days < 0 || days > ushort.MaxValue) throw new ArgumentOutOfRangeException(nameof(issuedUtc), "The issue date is outside the code format's range.");
        var payload = new byte[PayloadBytes];
        payload[0] = CurrentVersion;
        payload[1] = KindProLifetime;
        BinaryPrimitives.WriteUInt16BigEndian(payload.AsSpan(2, 2), (ushort)days);
        codeId.CopyTo(payload.AsSpan(4, CodeIdBytes));
        deviceBinding.CopyTo(payload.AsSpan(10, DeviceBindingBytes));
        return payload;
    }

    /// <summary>Signs a 20-byte payload with an ECDSA P-256 key; returns the fixed 64-byte r||s signature.</summary>
    public static byte[] SignPayload(ECDsa signingKey, ReadOnlySpan<byte> payload)
    {
        ArgumentNullException.ThrowIfNull(signingKey);
        if (payload.Length != PayloadBytes) throw new ArgumentException("A Pro code payload is exactly 20 bytes.", nameof(payload));
        var signature = signingKey.SignData(payload.ToArray(), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        if (signature.Length != SignatureBytes) throw new CryptographicException("The signing key is not a P-256 ECDSA key.");
        return signature;
    }

    /// <summary>Encodes a signed payload as the canonical code text: "HVA1-" plus 135 Crockford characters.</summary>
    public static string EncodeSigned(ReadOnlySpan<byte> payload, ReadOnlySpan<byte> signature)
    {
        if (payload.Length != PayloadBytes) throw new ArgumentException("A Pro code payload is exactly 20 bytes.", nameof(payload));
        if (signature.Length != SignatureBytes) throw new ArgumentException("A Pro code signature is exactly 64 bytes.", nameof(signature));
        Span<byte> raw = stackalloc byte[RawBytes];
        payload.CopyTo(raw);
        signature.CopyTo(raw[PayloadBytes..]);
        return Prefix + "-" + Base32Encode(raw);
    }

    /// <summary>Renders a code for reading: prefix plus the body in hyphen-separated groups of five (166 chars).</summary>
    public static string FormatForDisplay(string? code)
    {
        var normalized = NormalizeCode(code);
        if (normalized.Length != EncodedChars) return code ?? string.Empty;
        var sb = new StringBuilder(Prefix.Length + 1 + EncodedChars + (EncodedChars / 5));
        sb.Append(Prefix).Append('-');
        for (var i = 0; i < normalized.Length; i++)
        {
            if (i > 0 && i % 5 == 0) sb.Append('-');
            sb.Append(normalized[i]);
        }
        return sb.ToString();
    }

    /// <summary>Returns the canonical 140-character form of a valid-looking code (no validation of signature or device).</summary>
    public static string Canonicalize(string? code)
    {
        var status = TryDecodeRaw(code, out var raw, out _);
        return status == ProCodeStatus.Valid ? Prefix + "-" + Base32Encode(raw) : string.Empty;
    }

    /// <summary>
    /// Normalises user input: removes whitespace and hyphens, upper-cases, maps Crockford's I/L to 1 and O to 0, and
    /// strips the HVA1 prefix when present. Returns the 135-character body (or the cleaned text when it is not a code).
    /// </summary>
    public static string NormalizeCode(string? input)
    {
        var cleaned = CleanInput(input);
        if (cleaned.Length == Prefix.Length + EncodedChars && cleaned.StartsWith(Prefix, StringComparison.Ordinal))
            return cleaned.Substring(Prefix.Length);
        return cleaned;
    }

    private static string CleanInput(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        var sb = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            if (char.IsWhiteSpace(ch) || ch == '-' || ch == '\u2010' || ch == '\u2011' || ch == '\u2012' || ch == '\u2013' || ch == '\u2014' || ch == '\u2015' || ch == '_') continue;
            var upper = char.ToUpperInvariant(ch);
            sb.Append(upper switch { 'I' => '1', 'L' => '1', 'O' => '0', _ => upper });
        }
        return sb.ToString();
    }

    internal static ProCodeStatus TryDecodeRaw(string? code, out byte[] raw, out string reason)
    {
        raw = Array.Empty<byte>();
        if (string.IsNullOrWhiteSpace(code)) { reason = "missing"; return ProCodeStatus.Missing; }
        var body = NormalizeCode(code);
        if (body.Length != EncodedChars || !TryBase32Decode(body, RawBytes, out raw))
        {
            raw = Array.Empty<byte>();
            reason = "malformed";
            return ProCodeStatus.Malformed;
        }
        reason = string.Empty;
        return ProCodeStatus.Valid;
    }

    /// <summary>
    /// Verifies a redeem code: format, version, ECDSA P-256 signature over all 20 payload bytes, kind, and finally
    /// the device binding. The device is only compared after the signature is trusted, so a forged code cannot be
    /// used to probe which PC the code was issued for.
    /// </summary>
    public static ProCodeValidation Verify(string? code, string? deviceId, ECDsa publicKey)
    {
        ArgumentNullException.ThrowIfNull(publicKey);
        var decoded = TryDecodeRaw(code, out var raw, out var reason);
        if (decoded != ProCodeStatus.Valid)
            return Invalid(decoded, decoded == ProCodeStatus.Missing ? MissingMessage : MalformedMessage, reason);

        var payload = raw.AsSpan(0, PayloadBytes);
        var signature = raw.AsSpan(PayloadBytes, SignatureBytes);
        if (payload[0] != CurrentVersion)
            return Invalid(ProCodeStatus.UnsupportedVersion, VersionMessage, "unsupported_version");

        bool signatureOk;
        try
        {
            signatureOk = publicKey.VerifyData(payload, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (CryptographicException)
        {
            signatureOk = false;
        }

        var codeId = Convert.ToHexString(payload.Slice(4, CodeIdBytes));
        var binding = payload.Slice(10, DeviceBindingBytes);
        var deviceShort = DeviceShortFromBinding(binding);
        var issuedOn = DateOnly.FromDateTime(IssueEpochUtc.AddDays(BinaryPrimitives.ReadUInt16BigEndian(payload.Slice(2, 2))));
        if (!signatureOk)
            return Invalid(ProCodeStatus.BadSignature, SignatureMessage, "bad_signature", codeId, deviceShort, issuedOn);

        if (payload[1] != KindProLifetime)
            return Invalid(ProCodeStatus.UnsupportedKind, KindMessage, "unsupported_kind", codeId, deviceShort, issuedOn);

        if (!TryDecodeDeviceId(deviceId, out var current) || !CryptographicOperations.FixedTimeEquals(current, binding))
            return Invalid(ProCodeStatus.WrongDevice, DeviceMessage, "wrong_device", codeId, deviceShort, issuedOn);

        return new ProCodeValidation
        {
            Status = ProCodeStatus.Valid,
            Message = "Pro is unlocked on this PC by a redeemed code.",
            Reason = "valid",
            CodeId = codeId,
            DeviceShort = deviceShort,
            IssuedOn = issuedOn,
        };
    }

    private static ProCodeValidation Invalid(ProCodeStatus status, string message, string reason, string codeId = "", string deviceShort = "", DateOnly? issuedOn = null) =>
        new() { Status = status, Message = message, Reason = reason, CodeId = codeId, DeviceShort = deviceShort, IssuedOn = issuedOn };

    // --- Device id (16 Crockford characters = the 10-byte binding) ------------------------------------------------

    /// <summary>Formats 10 binding bytes as the user-facing device id: XXXX-XXXX-XXXX-XXXX.</summary>
    public static string EncodeDeviceId(ReadOnlySpan<byte> binding)
    {
        if (binding.Length != DeviceBindingBytes) throw new ArgumentException("A device binding is exactly 10 bytes.", nameof(binding));
        var text = Base32Encode(binding);
        return text.Substring(0, 4) + "-" + text.Substring(4, 4) + "-" + text.Substring(8, 4) + "-" + text.Substring(12, 4);
    }

    /// <summary>Parses a device id (hyphens/spaces optional, lower case and I/L/O accepted) into its 10 binding bytes.</summary>
    public static bool TryDecodeDeviceId(string? deviceId, out byte[] binding)
    {
        binding = Array.Empty<byte>();
        if (string.IsNullOrWhiteSpace(deviceId)) return false;
        var cleaned = CleanInput(deviceId);
        if (cleaned.Length != DeviceIdChars) return false;
        if (!TryBase32Decode(cleaned, DeviceBindingBytes, out binding)) { binding = Array.Empty<byte>(); return false; }
        return true;
    }

    /// <summary>First two groups of a binding (for metadata logs only, never the full device id).</summary>
    public static string DeviceShortFromBinding(ReadOnlySpan<byte> binding)
    {
        if (binding.Length != DeviceBindingBytes) return string.Empty;
        return EncodeDeviceId(binding).Substring(0, 9);
    }

    /// <summary>First two groups of a device id string (for metadata logs only).</summary>
    public static string DeviceShortFromId(string? deviceId)
    {
        if (!TryDecodeDeviceId(deviceId, out var binding)) return string.Empty;
        return DeviceShortFromBinding(binding);
    }

    /// <summary>SHA-256 fingerprint of an SPKI public key, 64 lowercase hex characters.</summary>
    public static string ComputeKeyFingerprint(ReadOnlySpan<byte> subjectPublicKeyInfoDer) =>
        Convert.ToHexString(SHA256.HashData(subjectPublicKeyInfoDer)).ToLowerInvariant();

    // --- Crockford Base32 ---------------------------------------------------------------------------------------

    internal static string Base32Encode(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0) return string.Empty;
        var sb = new StringBuilder((data.Length * 8 + 4) / 5);
        var buffer = 0;
        var bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                sb.Append(CrockfordAlphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }
        if (bits > 0) sb.Append(CrockfordAlphabet[(buffer << (5 - bits)) & 31]);
        return sb.ToString();
    }

    internal static bool TryBase32Decode(string text, int expectedBytes, out byte[] data)
    {
        data = Array.Empty<byte>();
        if (text is null || expectedBytes <= 0 || text.Length != (expectedBytes * 8 + 4) / 5) return false;
        var result = new byte[expectedBytes];
        var buffer = 0;
        var bits = 0;
        var index = 0;
        foreach (var ch in text)
        {
            var value = CrockfordAlphabet.IndexOf(ch);
            if (value < 0) return false;
            buffer = (buffer << 5) | value;
            bits += 5;
            if (bits >= 8)
            {
                result[index++] = (byte)((buffer >> (bits - 8)) & 0xFF);
                bits -= 8;
            }
        }
        // The unused low bits of the final character must be zero: one code has exactly one canonical spelling.
        if (bits > 0 && (buffer & ((1 << bits) - 1)) != 0) return false;
        if (index != expectedBytes) return false;
        data = result;
        return true;
    }
}
