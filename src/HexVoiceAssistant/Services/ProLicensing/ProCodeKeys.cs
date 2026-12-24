using System.Security.Cryptography;

namespace HexVoiceAssistant;

/// <summary>
/// 0.43 embedded Pro code verification key. Only the PUBLIC key lives here; the owner private key is kept outside
/// the repository (default %USERPROFILE%\.hexvoice-owner\pro-signing-key.pem) and is never shipped or committed.
/// A code can only be created by someone holding that private key. Replace these constants (and bump the code
/// version if the format changes) to rotate the key; see tools/ProCodeGen/README.md.
/// </summary>
internal static class ProCodeKeys
{
    public const string Algorithm = "ECDSA P-256 / SHA-256";

    // Base64 of the SubjectPublicKeyInfo DER for the owner's P-256 public key.
    public const string PublicKeySpkiBase64 =
        "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEnlSEmrymWdzNZzjGDG7tdFkOS6DSC98vI8c01xm7Ybqxvz/GWtLqvSvywS0iW2g9u2p9aH5OzG2SXVvatOSijA==";

    // SHA-256 of the SPKI DER, lowercase hex. Printed by: ProCodeGen init
    public const string PublicKeyFingerprintHex =
        "5fcd84ae1d8c5236e749af182da4be1afe8ca71316ea3735eb8f0e3d43b16051";

    /// <summary>Short fingerprint prefix used in metadata logs (never a secret).</summary>
    public static string FingerprintShort => PublicKeyFingerprintHex.Substring(0, 8);

    /// <summary>Creates a fresh ECDsa instance for the embedded public key. Caller owns/disposes it.</summary>
    public static ECDsa CreatePublicKey()
    {
        var key = ECDsa.Create();
        try
        {
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(PublicKeySpkiBase64), out _);
            return key;
        }
        catch
        {
            key.Dispose();
            throw;
        }
    }
}
