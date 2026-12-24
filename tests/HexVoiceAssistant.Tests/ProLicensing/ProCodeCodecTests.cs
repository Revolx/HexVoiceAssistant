using System.Security.Cryptography;
using System.Text.RegularExpressions;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests.ProLicensing;

public class ProCodeCodecTests
{
    private const string DevicePattern = "^[0-9A-HJKMNP-TV-Z]{4}(-[0-9A-HJKMNP-TV-Z]{4}){3}$";

    [Fact]
    public void IssueAndVerify_RoundTrips_WithAnEphemeralKey()
    {
        using var key = ProTestCodes.NewKey();
        var codeId = new byte[] { 0x01, 0x23, 0x45, 0x67, 0x89, 0xAB };
        var code = ProTestCodes.Issue(key, ProTestCodes.DeviceA, codeId, ProTestCodes.IssuedUtc);

        var validation = ProCodeCodec.Verify(code, ProTestCodes.DeviceA, key);

        Assert.True(validation.IsValid);
        Assert.Equal(ProCodeStatus.Valid, validation.Status);
        Assert.Equal("0123456789AB", validation.CodeId);
        Assert.Equal("ABCD-EFGH", validation.DeviceShort);
        Assert.Equal(new DateOnly(2026, 12, 24), validation.IssuedOn);
        Assert.Equal("valid", validation.Reason);
        Assert.Contains("unlocked on this PC", validation.Message);
    }

    [Fact]
    public void Encode_UsesCompactCanonicalText_AndAGroupedDisplayForm()
    {
        using var key = ProTestCodes.NewKey();
        var code = ProTestCodes.Issue(key);

        Assert.StartsWith("HVA1-", code, StringComparison.Ordinal);
        Assert.Equal(140, code.Length);
        Assert.Equal(135, ProCodeCodec.EncodedChars);
        var body = code.Substring(5);
        Assert.Matches("^[0-9A-HJKMNP-TV-Z]{135}$", body);
        // Crockford's ambiguous letters are never emitted.
        Assert.DoesNotContain('I', body);
        Assert.DoesNotContain('L', body);
        Assert.DoesNotContain('O', body);
        Assert.DoesNotContain('U', body);

        var display = ProCodeCodec.FormatForDisplay(code);
        Assert.StartsWith("HVA1-", display, StringComparison.Ordinal);
        Assert.Equal(166, display.Length);
        Assert.Equal(27, display.Substring(5).Split('-').Length);
        Assert.All(display.Substring(5).Split('-'), group => Assert.Equal(5, group.Length));
        Assert.Equal(body, ProCodeCodec.NormalizeCode(display));
        Assert.Equal(body, ProCodeCodec.NormalizeCode(code));
        Assert.Equal(code, ProCodeCodec.Canonicalize(display));
        Assert.Equal(code, ProCodeCodec.Canonicalize(code));
    }

    [Fact]
    public void Normalize_ToleratesCaseWhitespaceHyphensAndMissingPrefix()
    {
        using var key = ProTestCodes.NewKey();
        var code = ProTestCodes.Issue(key);
        var body = code.Substring(5);

        var lowerSpaced = "  hva1 " + string.Join(" \r\n ", body.ToLowerInvariant().Chunk(7).Select(c => new string(c))) + "  ";
        Assert.True(ProCodeCodec.Verify(lowerSpaced, ProTestCodes.DeviceA, key).IsValid);

        var noPrefix = string.Join("-", body.Chunk(4).Select(c => new string(c)));
        Assert.True(ProCodeCodec.Verify(noPrefix, ProTestCodes.DeviceA, key).IsValid);

        var prefixNoHyphen = "HVA1" + body;
        Assert.True(ProCodeCodec.Verify(prefixNoHyphen, ProTestCodes.DeviceA, key).IsValid);

        // A raw 135-char body that happens to start with the prefix characters is NOT treated as prefixed.
        Assert.Equal(body, ProCodeCodec.NormalizeCode(body));
    }

    [Fact]
    public void Normalize_AcceptsCrockfordI_L_And_O_Ambiguities()
    {
        using var key = ProTestCodes.NewKey();
        string? code = null;
        string? body = null;
        for (var attempt = 0; attempt < 200; attempt++)
        {
            var candidate = ProTestCodes.Issue(key);
            var candidateBody = candidate.Substring(5);
            if (candidateBody.Contains('0') && candidateBody.Contains('1')) { code = candidate; body = candidateBody; break; }
        }
        Assert.NotNull(code);
        Assert.NotNull(body);

        var confusedI = "hva1-" + body!.Replace('0', 'O').Replace('1', 'I').ToLowerInvariant();
        Assert.True(ProCodeCodec.Verify(confusedI, ProTestCodes.DeviceA, key).IsValid, "O->0 and I->1 should normalise");
        var confusedL = body.Replace('0', 'o').Replace('1', 'l');
        Assert.True(ProCodeCodec.Verify(confusedL, ProTestCodes.DeviceA, key).IsValid, "O->0 and L->1 should normalise");
        Assert.Equal(code, ProCodeCodec.Canonicalize(confusedI));
        Assert.Equal(body, ProCodeCodec.NormalizeCode(confusedI));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \r\n\t ")]
    public void Verify_MissingCode_IsRefusedWithTheEnterACodeMessage(string? code)
    {
        using var key = ProTestCodes.NewKey();
        var validation = ProCodeCodec.Verify(code, ProTestCodes.DeviceA, key);
        Assert.Equal(ProCodeStatus.Missing, validation.Status);
        Assert.False(validation.IsValid);
        Assert.Equal("missing", validation.Reason);
        Assert.Equal("Enter a Pro redeem code.", validation.Message);
        Assert.Equal(string.Empty, validation.CodeId);
    }

    [Theory]
    [InlineData("hello")]
    [InlineData("HVA1-")]
    [InlineData("HVA1-00000")]
    [InlineData("not a pro code at all")]
    public void Verify_MalformedCode_IsRefused(string code)
    {
        using var key = ProTestCodes.NewKey();
        var validation = ProCodeCodec.Verify(code, ProTestCodes.DeviceA, key);
        Assert.Equal(ProCodeStatus.Malformed, validation.Status);
        Assert.False(validation.IsValid);
        Assert.Equal("malformed", validation.Reason);
        Assert.Contains("doesn't look like", validation.Message);
    }

    [Fact]
    public void Verify_TooLongOrTooShortBody_IsMalformed()
    {
        using var key = ProTestCodes.NewKey();
        var code = ProTestCodes.Issue(key);
        Assert.Equal(ProCodeStatus.Malformed, ProCodeCodec.Verify(code + "0", ProTestCodes.DeviceA, key).Status);
        Assert.Equal(ProCodeStatus.Malformed, ProCodeCodec.Verify(code.Substring(0, code.Length - 1), ProTestCodes.DeviceA, key).Status);
        Assert.Equal(ProCodeStatus.Malformed, ProCodeCodec.Verify("HVA1-" + new string('0', 136), ProTestCodes.DeviceA, key).Status);
    }

    [Fact]
    public void Verify_CrockfordU_AndOtherInvalidCharacters_AreMalformed()
    {
        using var key = ProTestCodes.NewKey();
        var code = ProTestCodes.Issue(key);
        var withU = code.Substring(0, 20) + 'U' + code.Substring(21);
        Assert.Equal(ProCodeStatus.Malformed, ProCodeCodec.Verify(withU, ProTestCodes.DeviceA, key).Status);
        var withSymbol = code.Substring(0, 20) + '!' + code.Substring(21);
        Assert.Equal(ProCodeStatus.Malformed, ProCodeCodec.Verify(withSymbol, ProTestCodes.DeviceA, key).Status);
    }

    [Fact]
    public void Verify_NonCanonicalSpareBitsInTheLastCharacter_AreRejected()
    {
        using var key = ProTestCodes.NewKey();
        var code = ProTestCodes.Issue(key);
        var body = code.Substring(5);
        var last = body[^1];
        var index = ProCodeCodec.CrockfordAlphabet.IndexOf(last);
        Assert.True(index >= 0);
        // The final symbol carries 2 data bits and 3 spare bits; toggling a spare bit must not be accepted.
        var alt = ProCodeCodec.CrockfordAlphabet[index ^ 1];
        var mangled = code.Substring(0, code.Length - 1) + alt;
        Assert.NotEqual(code, mangled);
        var validation = ProCodeCodec.Verify(mangled, ProTestCodes.DeviceA, key);
        Assert.Equal(ProCodeStatus.Malformed, validation.Status);
    }

    [Fact]
    public void Verify_TamperingAnyPayloadByte_IsRejected()
    {
        using var key = ProTestCodes.NewKey();
        var code = ProTestCodes.Issue(key);
        for (var i = 0; i < ProCodeCodec.PayloadBytes; i++)
        {
            var tampered = ProTestCodes.FlipRawByte(code, i);
            var validation = ProCodeCodec.Verify(tampered, ProTestCodes.DeviceA, key);
            Assert.False(validation.IsValid, "payload byte " + i + " must not validate");
            if (i == 0) Assert.Equal(ProCodeStatus.UnsupportedVersion, validation.Status);
            else Assert.Equal(ProCodeStatus.BadSignature, validation.Status);
        }
    }

    [Fact]
    public void Verify_TamperingAnySignatureByte_IsRejected()
    {
        using var key = ProTestCodes.NewKey();
        var code = ProTestCodes.Issue(key);
        for (var i = 0; i < ProCodeCodec.SignatureBytes; i++)
        {
            var tampered = ProTestCodes.FlipRawByte(code, ProCodeCodec.PayloadBytes + i);
            var validation = ProCodeCodec.Verify(tampered, ProTestCodes.DeviceA, key);
            Assert.Equal(ProCodeStatus.BadSignature, validation.Status);
            Assert.Equal("bad_signature", validation.Reason);
            Assert.Contains("isn't valid", validation.Message);
        }
    }

    [Fact]
    public void Verify_EachFieldChange_ChangesTheSignedPayload()
    {
        using var key = ProTestCodes.NewKey();
        var code = ProTestCodes.Issue(key, ProTestCodes.DeviceA, new byte[] { 1, 2, 3, 4, 5, 6 });
        var raw = ProTestCodes.DecodeRaw(code);
        // version, kind, issue-day (2), code id (6), device binding (10) = 20 signed bytes.
        Assert.Equal(ProCodeCodec.PayloadBytes, raw.Length - ProCodeCodec.SignatureBytes);
        Assert.Equal(6, raw.AsSpan(4, 6).ToArray().Count(b => b is >= 1 and <= 6));
        Assert.Equal(ProTestCodes.DeviceBinding(ProTestCodes.DeviceA), raw.AsSpan(10, 10).ToArray());
        Assert.Equal((int)(ProTestCodes.IssuedUtc - ProCodeCodec.IssueEpochUtc).TotalDays, (raw[2] << 8) | raw[3]);
    }

    [Fact]
    public void Verify_CodeSignedByADifferentKey_IsBadSignature()
    {
        using var issuer = ProTestCodes.NewKey();
        using var verifier = ProTestCodes.NewKey();
        var code = ProTestCodes.Issue(issuer, ProTestCodes.DeviceA);
        var validation = ProCodeCodec.Verify(code, ProTestCodes.DeviceA, verifier);
        Assert.Equal(ProCodeStatus.BadSignature, validation.Status);
        Assert.False(validation.IsValid);
    }

    [Fact]
    public void Verify_CorrectCodeOnAnotherDevice_IsRefusedAsWrongDevice()
    {
        using var key = ProTestCodes.NewKey();
        var code = ProTestCodes.Issue(key, ProTestCodes.DeviceA);

        var wrongDevice = ProCodeCodec.Verify(code, ProTestCodes.DeviceB, key);
        Assert.Equal(ProCodeStatus.WrongDevice, wrongDevice.Status);
        Assert.False(wrongDevice.IsValid);
        Assert.Equal("wrong_device", wrongDevice.Reason);
        Assert.Contains("different PC", wrongDevice.Message);
        Assert.Contains("device-bound", wrongDevice.Message);
        Assert.Equal("ABCD-EFGH", wrongDevice.DeviceShort);

        // A missing or nonsense device id cannot match either.
        Assert.Equal(ProCodeStatus.WrongDevice, ProCodeCodec.Verify(code, null, key).Status);
        Assert.Equal(ProCodeStatus.WrongDevice, ProCodeCodec.Verify(code, "not-a-device", key).Status);
    }

    [Fact]
    public void Verify_DeviceIdCaseAndHyphens_DoNotChangeTheMatch()
    {
        using var key = ProTestCodes.NewKey();
        var code = ProTestCodes.Issue(key, ProTestCodes.DeviceA);
        Assert.True(ProCodeCodec.Verify(code, "abcd efgh jkmn pqrs", key).IsValid);
        Assert.True(ProCodeCodec.Verify(code, "ABCDEFGHJKMNPQRS", key).IsValid);
    }

    [Fact]
    public void Verify_SignedUnsupportedVersion_IsRefusedWithAnUpdateMessage()
    {
        using var key = ProTestCodes.NewKey();
        var code = ProTestCodes.Issue(key, mutatePayload: p => p[0] = 2);
        var validation = ProCodeCodec.Verify(code, ProTestCodes.DeviceA, key);
        Assert.Equal(ProCodeStatus.UnsupportedVersion, validation.Status);
        Assert.Equal("unsupported_version", validation.Reason);
        Assert.Contains("newer version", validation.Message);
    }

    [Fact]
    public void Verify_SignedUnsupportedKind_IsRefused()
    {
        using var key = ProTestCodes.NewKey();
        var code = ProTestCodes.Issue(key, mutatePayload: p => p[1] = 2);
        var validation = ProCodeCodec.Verify(code, ProTestCodes.DeviceA, key);
        Assert.Equal(ProCodeStatus.UnsupportedKind, validation.Status);
        Assert.Equal("unsupported_kind", validation.Reason);
        Assert.Contains("not a Pro unlock code", validation.Message);
    }

    [Fact]
    public void Verify_IssueDate_RoundTripsAndIsInformational()
    {
        using var key = ProTestCodes.NewKey();
        var first = ProTestCodes.Issue(key, issuedUtc: new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var last = ProTestCodes.Issue(key, issuedUtc: ProCodeCodec.IssueEpochUtc.AddDays(ushort.MaxValue));
        Assert.Equal(new DateOnly(2024, 1, 1), ProCodeCodec.Verify(first, ProTestCodes.DeviceA, key).IssuedOn);
        Assert.Equal(DateOnly.FromDateTime(ProCodeCodec.IssueEpochUtc.AddDays(ushort.MaxValue)), ProCodeCodec.Verify(last, ProTestCodes.DeviceA, key).IssuedOn);
        // A code issued long ago still verifies: every code is a lifetime unlock, there is no expiry field.
        Assert.True(ProCodeCodec.Verify(first, ProTestCodes.DeviceA, key).IsValid);
    }

    [Fact]
    public void BuildPayload_RejectsWrongSizesAndOutOfRangeDates()
    {
        var codeId = new byte[6];
        var binding = new byte[10];
        Assert.Throws<ArgumentException>(() => ProCodeCodec.BuildPayload(new byte[5], binding, ProTestCodes.IssuedUtc));
        Assert.Throws<ArgumentException>(() => ProCodeCodec.BuildPayload(codeId, new byte[9], ProTestCodes.IssuedUtc));
        Assert.Throws<ArgumentOutOfRangeException>(() => ProCodeCodec.BuildPayload(codeId, binding, new DateTime(2023, 12, 31, 0, 0, 0, DateTimeKind.Utc)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ProCodeCodec.BuildPayload(codeId, binding, ProCodeCodec.IssueEpochUtc.AddDays(ushort.MaxValue + 1)));
        Assert.Throws<ArgumentException>(() => ProCodeCodec.EncodeSigned(new byte[19], new byte[64]));
        Assert.Throws<ArgumentException>(() => ProCodeCodec.EncodeSigned(new byte[20], new byte[63]));
    }

    [Fact]
    public void SignPayload_RejectsANonP256Key()
    {
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        var payload = ProCodeCodec.BuildPayload(new byte[6], new byte[10], ProTestCodes.IssuedUtc);
        Assert.Throws<CryptographicException>(() => ProCodeCodec.SignPayload(p384, payload));
    }

    [Fact]
    public void Verify_RejectsANonP256VerificationKey()
    {
        using var issuer = ProTestCodes.NewKey();
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        var code = ProTestCodes.Issue(issuer);
        var validation = ProCodeCodec.Verify(code, ProTestCodes.DeviceA, p384);
        Assert.False(validation.IsValid);
        Assert.Equal(ProCodeStatus.BadSignature, validation.Status);
    }

    [Fact]
    public void DeviceId_RoundTrips_BetweenTenBytesAndSixteenCrockfordCharacters()
    {
        var bytes = Enumerable.Range(0, 10).Select(i => (byte)(i * 23 + 7)).ToArray();
        var id = ProCodeCodec.EncodeDeviceId(bytes);
        Assert.Equal(19, id.Length);
        Assert.Matches(DevicePattern, id);
        Assert.True(ProCodeCodec.TryDecodeDeviceId(id, out var decoded));
        Assert.Equal(bytes, decoded);
        Assert.True(ProCodeCodec.TryDecodeDeviceId(id.ToLowerInvariant(), out var lower));
        Assert.Equal(bytes, lower);
        Assert.True(ProCodeCodec.TryDecodeDeviceId(id.Replace("-", " "), out var spaced));
        Assert.Equal(bytes, spaced);

        Assert.False(ProCodeCodec.TryDecodeDeviceId(null, out _));
        Assert.False(ProCodeCodec.TryDecodeDeviceId("ABCD-EFGH", out _));
        Assert.False(ProCodeCodec.TryDecodeDeviceId("UUUU-UUUU-UUUU-UUUU", out _));
        Assert.Throws<ArgumentException>(() => ProCodeCodec.EncodeDeviceId(new byte[9]));
    }

    [Fact]
    public void DeviceShort_IsOnlyTheFirstTwoGroups()
    {
        var id = ProCodeCodec.EncodeDeviceId(ProTestCodes.DeviceBinding(ProTestCodes.DeviceA));
        Assert.Equal(ProTestCodes.DeviceA, id);
        Assert.Equal("ABCD-EFGH", ProCodeCodec.DeviceShortFromId(id));
        Assert.Equal("ABCD-EFGH", ProCodeCodec.DeviceShortFromBinding(ProTestCodes.DeviceBinding(id)));
        Assert.Equal(string.Empty, ProCodeCodec.DeviceShortFromId("nope"));
    }

    [Fact]
    public void Base32_RoundTrips_AndRejectsNonCanonicalSpareBits()
    {
        var data = RandomNumberGenerator.GetBytes(84);
        var text = ProCodeCodec.Base32Encode(data);
        Assert.Equal(135, text.Length);
        Assert.True(ProCodeCodec.TryBase32Decode(text, 84, out var decoded));
        Assert.Equal(data, decoded);
        Assert.False(ProCodeCodec.TryBase32Decode(text.Substring(0, 134), 84, out _));
        Assert.False(ProCodeCodec.TryBase32Decode(text.Substring(0, 134) + 'U', 84, out _));
        // Replace the final character with a value that has the same data bits plus a set spare bit.
        var index = ProCodeCodec.CrockfordAlphabet.IndexOf(text[^1]);
        var alt = ProCodeCodec.CrockfordAlphabet[index ^ 1];
        Assert.False(ProCodeCodec.TryBase32Decode(text.Substring(0, 134) + alt, 84, out _));
    }

    [Fact]
    public void EmbeddedPublicKey_MatchesItsFingerprint_AndIsP256()
    {
        using var key = ProCodeKeys.CreatePublicKey();
        var spki = key.ExportSubjectPublicKeyInfo();
        Assert.Equal(256, key.KeySize);
        Assert.Equal(ProCodeKeys.PublicKeySpkiBase64, Convert.ToBase64String(spki));
        Assert.Equal(ProCodeKeys.PublicKeyFingerprintHex, ProCodeCodec.ComputeKeyFingerprint(spki));
        Assert.Matches("^[0-9a-f]{64}$", ProCodeKeys.PublicKeyFingerprintHex);
        Assert.Equal(8, ProCodeKeys.FingerprintShort.Length);
        Assert.StartsWith(ProCodeKeys.FingerprintShort, ProCodeKeys.PublicKeyFingerprintHex, StringComparison.Ordinal);
        Assert.Equal("ECDSA P-256 / SHA-256", ProCodeKeys.Algorithm);
        Assert.DoesNotContain("PRIVATE", ProCodeKeys.PublicKeySpkiBase64, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EmbeddedKey_CannotVerifyACodeSignedByAnEphemeralKey_NoTestPrivateKeyShips()
    {
        using var ephemeral = ProTestCodes.NewKey();
        using var embedded = ProCodeKeys.CreatePublicKey();
        var code = ProTestCodes.Issue(ephemeral, ProTestCodes.DeviceA);
        var validation = ProCodeCodec.Verify(code, ProTestCodes.DeviceA, embedded);
        Assert.Equal(ProCodeStatus.BadSignature, validation.Status);
        Assert.False(validation.IsValid);
    }
}
