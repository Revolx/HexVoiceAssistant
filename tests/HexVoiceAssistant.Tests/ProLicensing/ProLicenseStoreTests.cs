using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HexVoiceAssistant;
using HexVoiceAssistant.Tests.Pro;
using Xunit;

namespace HexVoiceAssistant.Tests.ProLicensing;

[Collection(SettingsStoreCollection.Name)]
public class ProLicenseStoreTests
{
    private static readonly DateTime FixedNow = new(2026, 12, 24, 9, 30, 0, DateTimeKind.Utc);

    private static string ReadLog(string dataRoot)
    {
        var path = Path.Combine(dataRoot, "logs", "activity.log");
        return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : string.Empty;
    }

    [Fact]
    public void LoadValidated_WhenNoLicenceExists_IsMissing_AndNeverGrants()
    {
        using var temp = new TempDirectory();
        using var key = ProTestCodes.NewKey();
        var store = new ProLicenseStore(temp.File("pro-license.json"), ProTestCodes.DeviceA, key);

        var check = store.LoadValidated();

        Assert.Equal(ProLicenseState.Missing, check.State);
        Assert.False(check.IsValid);
        Assert.Equal("missing", check.Reason);
        Assert.Equal(string.Empty, check.CodeId);
        Assert.False(File.Exists(store.FilePath));
    }

    [Fact]
    public void Redeem_ValidCode_SavesTheLicence_AndLoadValidatedReVerifiesIt()
    {
        using var dataRoot = new TempDataRoot();
        using var temp = new TempDirectory();
        using var key = ProTestCodes.NewKey();
        var path = temp.File("pro-license.json");
        var store = new ProLicenseStore(path, ProTestCodes.DeviceA, key, () => FixedNow);
        var codeId = new byte[] { 0xDE, 0xAD, 0xBE, 0xEF, 0x01, 0x02 };
        var code = ProTestCodes.Issue(key, ProTestCodes.DeviceA, codeId, ProTestCodes.IssuedUtc);

        var result = store.Redeem(code);

        Assert.Equal(ProRedeemOutcome.Redeemed, result.Outcome);
        Assert.True(result.Success);
        Assert.Equal("DEADBEEF0102", result.CodeId);
        Assert.True(File.Exists(path));
        var json = File.ReadAllText(path);
        Assert.Contains("\"format\": \"hexvoice-pro-license\"", json);
        Assert.Contains("\"version\": 1", json);
        Assert.Contains(code, json);
        // 0.44: the file stores only the verified fields - no editable metadata, timestamp or "pro" surface.
        Assert.DoesNotContain("\"codeId\"", json);
        Assert.DoesNotContain("\"deviceId\"", json);
        Assert.DoesNotContain("\"keyFingerprint\"", json);
        Assert.DoesNotContain("\"issuedOn\"", json);
        Assert.DoesNotContain("\"redeemedAtUtc\"", json);
        Assert.DoesNotContain("\"note\"", json);
        Assert.DoesNotContain("\"pro\"", json);
        Assert.DoesNotContain("2026-12-24T09:30:00.0000000Z", json);

        var check = store.LoadValidated();
        Assert.Equal(ProLicenseState.Valid, check.State);
        Assert.True(check.IsValid);
        Assert.Equal("DEADBEEF0102", check.CodeId);
        Assert.Equal("ABCD-EFGH", check.DeviceShort);
        Assert.Equal(new DateOnly(2026, 12, 24), check.IssuedOn);

        var log = ReadLog(dataRoot.Root);
        Assert.Contains("PRO_REDEEM_ACCEPTED codeId=DEADBEEF0102 device=ABCD-EFGH", log);
        Assert.DoesNotContain(code, log);
        Assert.DoesNotContain(code.Substring(5), log);
        Assert.DoesNotContain("PRIVATE KEY", log, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Redeem_NormalisedCode_IsAccepted_AndStoredCanonical()
    {
        using var dataRoot = new TempDataRoot();
        using var temp = new TempDirectory();
        using var key = ProTestCodes.NewKey();
        var path = temp.File("pro-license.json");
        var store = new ProLicenseStore(path, ProTestCodes.DeviceA, key);
        var code = ProTestCodes.Issue(key);
        var body = code.Substring(5);
        var messy = "  hva1 " + string.Join(" \r\n", body.ToLowerInvariant().Chunk(6).Select(c => new string(c))) + "  ";

        var result = store.Redeem(messy);

        Assert.True(result.Success);
        var json = File.ReadAllText(path);
        Assert.Contains("\"code\": \"" + code + "\"", json);
        Assert.True(store.LoadValidated().IsValid);
        var log = ReadLog(dataRoot.Root);
        Assert.DoesNotContain(body, log);
        Assert.DoesNotContain(code, log);
    }

    [Fact]
    public void Redeem_ValidCodeTwice_IsIdempotent_AndKeepsOnlyTheSignedCode()
    {
        using var dataRoot = new TempDataRoot();
        using var temp = new TempDirectory();
        using var key = ProTestCodes.NewKey();
        var path = temp.File("pro-license.json");
        var ticks = new DateTime(2026, 12, 24, 1, 0, 0, DateTimeKind.Utc);
        var store = new ProLicenseStore(path, ProTestCodes.DeviceA, key, () => ticks);
        var code = ProTestCodes.Issue(key);
        Assert.True(store.Redeem(code).Success);
        var firstJson = File.ReadAllText(path);
        ticks = ticks.AddHours(2);
        Assert.True(store.Redeem(code).Success);
        var secondJson = File.ReadAllText(path);
        // 0.44: no metadata or timestamp is stored, so re-redeeming the same code is byte-identical.
        Assert.Equal(firstJson, secondJson);
        Assert.Contains("\"code\": \"" + code + "\"", secondJson);
        Assert.DoesNotContain("2026-12-24T03:00:00.0000000Z", secondJson);
        Assert.True(store.LoadValidated().IsValid);
    }

    [Fact]
    public void Redeem_CodeForAnotherPc_IsRefused_WithClearMessage_AndWritesNothing()
    {
        using var dataRoot = new TempDataRoot();
        using var temp = new TempDirectory();
        using var key = ProTestCodes.NewKey();
        var path = temp.File("pro-license.json");
        var store = new ProLicenseStore(path, ProTestCodes.DeviceA, key);
        var otherPcCode = ProTestCodes.Issue(key, ProTestCodes.DeviceB);

        var result = store.Redeem(otherPcCode);

        Assert.Equal(ProRedeemOutcome.Rejected, result.Outcome);
        Assert.False(result.Success);
        Assert.Equal(ProCodeStatus.WrongDevice, result.Validation.Status);
        Assert.Contains("different PC", result.Message);
        Assert.Contains("device-bound", result.Message);
        Assert.False(File.Exists(path));
        Assert.Equal(ProLicenseState.Missing, store.LoadValidated().State);

        var log = ReadLog(dataRoot.Root);
        Assert.Contains("PRO_REDEEM_REJECTED reason=wrong_device", log);
        Assert.Contains("codeId=" + result.CodeId, log);
        Assert.Contains("device=1234-5678", log);
        Assert.DoesNotContain(otherPcCode, log);
        Assert.DoesNotContain(otherPcCode.Substring(5), log);
    }

    [Fact]
    public void Redeem_CodeSignedByAnotherKey_IsRefused_AndWritesNothing()
    {
        using var dataRoot = new TempDataRoot();
        using var temp = new TempDirectory();
        using var ownerKey = ProTestCodes.NewKey();
        using var attackerKey = ProTestCodes.NewKey();
        var path = temp.File("pro-license.json");
        var store = new ProLicenseStore(path, ProTestCodes.DeviceA, ownerKey);
        var forged = ProTestCodes.Issue(attackerKey, ProTestCodes.DeviceA);

        var result = store.Redeem(forged);

        Assert.Equal(ProRedeemOutcome.Rejected, result.Outcome);
        Assert.Equal(ProCodeStatus.BadSignature, result.Validation.Status);
        Assert.Contains("isn't valid", result.Message);
        Assert.False(File.Exists(path));
        var log = ReadLog(dataRoot.Root);
        Assert.Contains("PRO_REDEEM_REJECTED reason=bad_signature", log);
        Assert.DoesNotContain(forged, log);
        Assert.DoesNotContain(forged.Substring(5), log);
    }

    [Fact]
    public void Redeem_EmptyOrGarbageInput_IsRefused_WithFriendlyMessages()
    {
        using var dataRoot = new TempDataRoot();
        using var temp = new TempDirectory();
        using var key = ProTestCodes.NewKey();
        var path = temp.File("pro-license.json");
        var store = new ProLicenseStore(path, ProTestCodes.DeviceA, key);

        var empty = store.Redeem("   ");
        Assert.Equal(ProRedeemOutcome.Rejected, empty.Outcome);
        Assert.Equal(ProCodeStatus.Missing, empty.Validation.Status);
        Assert.Equal("Enter a Pro redeem code.", empty.Message);

        var garbage = store.Redeem("totally not a code");
        Assert.Equal(ProRedeemOutcome.Rejected, garbage.Outcome);
        Assert.Equal(ProCodeStatus.Malformed, garbage.Validation.Status);
        Assert.Contains("doesn't look like", garbage.Message);

        Assert.False(File.Exists(path));
        var log = ReadLog(dataRoot.Root);
        Assert.Contains("PRO_REDEEM_REJECTED reason=missing", log);
        Assert.Contains("PRO_REDEEM_REJECTED reason=malformed", log);
        Assert.DoesNotContain("totally not a code", log);
    }

    [Fact]
    public void Redeem_InvalidCode_DoesNotOverwriteAnExistingValidLicence()
    {
        using var temp = new TempDirectory();
        using var key = ProTestCodes.NewKey();
        var path = temp.File("pro-license.json");
        var store = new ProLicenseStore(path, ProTestCodes.DeviceA, key);
        var good = ProTestCodes.Issue(key, ProTestCodes.DeviceA);
        Assert.True(store.Redeem(good).Success);
        var before = File.ReadAllText(path);

        Assert.Equal(ProRedeemOutcome.Rejected, store.Redeem(ProTestCodes.Issue(key, ProTestCodes.DeviceB)).Outcome);
        Assert.Equal(ProRedeemOutcome.Rejected, store.Redeem("HVA1-nonsense").Outcome);

        Assert.Equal(before, File.ReadAllText(path));
        Assert.True(store.LoadValidated().IsValid);
    }

    [Fact]
    public void Redeem_WhenTheLicenceCannotBeWritten_ReturnsSaveFailed_WithAFriendlyMessage()
    {
        using var dataRoot = new TempDataRoot();
        using var temp = new TempDirectory();
        using var key = ProTestCodes.NewKey();
        var path = temp.File("pro-license.json");
        Directory.CreateDirectory(path); // a directory at the licence path makes the atomic move fail
        var store = new ProLicenseStore(path, ProTestCodes.DeviceA, key);
        var code = ProTestCodes.Issue(key);

        var result = store.Redeem(code);

        Assert.Equal(ProRedeemOutcome.SaveFailed, result.Outcome);
        Assert.False(result.Success);
        Assert.Contains("Could not save the Pro licence", result.Message);
        Assert.True(Directory.Exists(path));
        Assert.Equal(ProLicenseState.Missing, store.LoadValidated().State);
        var log = ReadLog(dataRoot.Root);
        Assert.Contains("PRO_REDEEM_SAVE_FAILED", log);
        Assert.DoesNotContain(code, log);
        Assert.DoesNotContain(code.Substring(5), log);
    }

    [Fact]
    public void LoadValidated_DamagedOrWrongShapeFiles_AreInvalid_AndNeverThrow()
    {
        using var temp = new TempDirectory();
        using var key = ProTestCodes.NewKey();
        var path = temp.File("pro-license.json");
        var store = new ProLicenseStore(path, ProTestCodes.DeviceA, key);
        var validCode = ProTestCodes.Issue(key, ProTestCodes.DeviceA);
        var otherPcCode = ProTestCodes.Issue(key, ProTestCodes.DeviceB);

        var cases = new (string Label, string Json)[]
        {
            ("empty", ""),
            ("not json", "{ definitely not json"),
            ("array", "[]"),
            ("null", "null"),
            ("empty object", "{}"),
            ("wrong format", ProTestCodes.LicenseJson(validCode, format: "something-else")),
            ("future version", ProTestCodes.LicenseJson(validCode, version: 2)),
            ("string version", "{\"format\":\"hexvoice-pro-license\",\"version\":\"1\",\"code\":\"" + validCode + "\"}"),
            ("missing code", "{\"format\":\"hexvoice-pro-license\",\"version\":1}"),
            ("numeric code", "{\"format\":\"hexvoice-pro-license\",\"version\":1,\"code\":123}"),
            ("garbage code", ProTestCodes.LicenseJson("HVA1-nonsense")),
            ("code for another PC", ProTestCodes.LicenseJson(otherPcCode)),
            ("trailing text", ProTestCodes.LicenseJson(validCode) + " garbage"),
        };

        foreach (var (label, json) in cases)
        {
            File.WriteAllText(path, json);
            var check = store.LoadValidated();
            Assert.False(check.IsValid, label + " must not grant Pro");
            Assert.Equal(ProLicenseState.Invalid, check.State);
            Assert.NotEqual("valid", check.Reason);
            Assert.False(string.IsNullOrWhiteSpace(check.Message), label + " should explain itself");
        }

        File.WriteAllText(path, ProTestCodes.LicenseJson(otherPcCode));
        var wrongPc = store.LoadValidated();
        Assert.Equal("wrong_device", wrongPc.Reason);
        Assert.Contains("different PC", wrongPc.Message);
    }

    [Fact]
    public void LoadValidated_TamperedCodeInTheFile_IsInvalid()
    {
        using var temp = new TempDirectory();
        using var key = ProTestCodes.NewKey();
        var path = temp.File("pro-license.json");
        var store = new ProLicenseStore(path, ProTestCodes.DeviceA, key);
        var code = ProTestCodes.Issue(key);
        Assert.True(store.Redeem(code).Success);

        // Flip a signature byte and write that code back into the file.
        var tampered = ProTestCodes.FlipRawByte(code, ProCodeCodec.PayloadBytes + 5);
        File.WriteAllText(path, ProTestCodes.LicenseJson(tampered));
        var check = store.LoadValidated();
        Assert.False(check.IsValid);
        Assert.Equal(ProLicenseState.Invalid, check.State);
        Assert.Equal("bad_signature", check.Reason);

        // A copied code for another PC placed in this PC's licence file is refused too.
        File.WriteAllText(path, ProTestCodes.LicenseJson(ProTestCodes.Issue(key, ProTestCodes.DeviceB)));
        Assert.Equal("wrong_device", store.LoadValidated().Reason);
    }

    [Fact]
    public void LoadValidated_TrustsOnlyTheSignedCode_NotTheEditableMetadata()
    {
        using var temp = new TempDirectory();
        using var key = ProTestCodes.NewKey();
        var path = temp.File("pro-license.json");
        var store = new ProLicenseStore(path, ProTestCodes.DeviceA, key);
        var codeId = new byte[] { 0x11, 0x22, 0x33, 0x44, 0x55, 0x66 };
        var code = ProTestCodes.Issue(key, ProTestCodes.DeviceA, codeId);
        Assert.True(store.Redeem(code).Success);
        var redeemedJson = File.ReadAllText(path);
        Assert.DoesNotContain("codeId", redeemedJson);

        // Hand-added decorative metadata and a "pro" flag are ignored: the code id, device and issue date come from
        // the signed payload, not from anything a user could edit in the saved file.
        File.WriteAllText(path, JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["format"] = ProLicenseStore.FileFormat,
            ["version"] = ProLicenseStore.FileVersion,
            ["code"] = code,
            ["codeId"] = "999999999999",
            ["deviceId"] = "ZZZZ-ZZZZ-ZZZZ-ZZZZ",
            ["keyFingerprint"] = "deadbeefdeadbeef",
            ["issuedOn"] = "1999-01-01",
            ["note"] = "Pro unlocked for life",
            ["pro"] = true,
            ["licenseType"] = "pro",
        }));

        var check = store.LoadValidated();

        // The signed payload still says 112233445566, this PC and its real issue date.
        Assert.True(check.IsValid);
        Assert.Equal("112233445566", check.CodeId);
        Assert.Equal("ABCD-EFGH", check.DeviceShort);
        Assert.Equal(new DateOnly(2026, 12, 24), check.IssuedOn);
    }

    [Fact]
    public void LoadValidated_ProFlagAndEditableMetadataWithoutASignedCode_NeverGrantPro()
    {
        using var temp = new TempDirectory();
        using var key = ProTestCodes.NewKey();
        var path = temp.File("pro-license.json");
        var store = new ProLicenseStore(path, ProTestCodes.DeviceA, key);

        var cases = new[]
        {
            "{\"format\":\"hexvoice-pro-license\",\"version\":1,\"pro\":true,\"note\":\"Pro unlocked\"}",
            "{\"format\":\"hexvoice-pro-license\",\"version\":1,\"pro\":true,\"code\":\"\",\"codeId\":\"112233445566\",\"deviceId\":\"ABCD-EFGH-JKMN-PQRS\"}",
            "{\"pro\":true}",
            "{\"format\":\"hexvoice-pro-license\",\"version\":1,\"code\":\"not-a-code\",\"pro\":true}",
        };
        foreach (var json in cases)
        {
            File.WriteAllText(path, json);
            var check = store.LoadValidated();
            Assert.False(check.IsValid, "a hand-added pro flag or metadata must never unlock: " + json);
            Assert.Equal(ProLicenseState.Invalid, check.State);
        }

        // A "pro" flag next to a code signed for another PC is still wrong-device, never Pro.
        File.WriteAllText(path, JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["format"] = ProLicenseStore.FileFormat,
            ["version"] = ProLicenseStore.FileVersion,
            ["code"] = ProTestCodes.Issue(key, ProTestCodes.DeviceB),
            ["pro"] = true,
        }));
        var wrongPc = store.LoadValidated();
        Assert.False(wrongPc.IsValid);
        Assert.Equal("wrong_device", wrongPc.Reason);
    }

    [Fact]
    public void LoadValidated_LeavesNoCodeInTheActivityLog_WhenAnInvalidFileIsPresent()
    {
        using var dataRoot = new TempDataRoot();
        using var temp = new TempDirectory();
        using var key = ProTestCodes.NewKey();
        var path = temp.File("pro-license.json");
        var store = new ProLicenseStore(path, ProTestCodes.DeviceA, key);
        using var otherKey = ProTestCodes.NewKey();
        var wrongKeyCode = ProTestCodes.Issue(otherKey, ProTestCodes.DeviceA);
        File.WriteAllText(path, ProTestCodes.LicenseJson(wrongKeyCode));

        var check = store.LoadValidated();

        Assert.False(check.IsValid);
        Assert.Equal("bad_signature", check.Reason);
        Assert.NotEqual(string.Empty, check.CodeId);
        // Loading never logs; ProEntitlement logs metadata only (covered in ProEntitlementRedeemTests).
        Assert.Equal(string.Empty, ReadLog(dataRoot.Root));
    }

    [Fact]
    public void DefaultFilePath_RespectsTheDataRoot_AndTheDefaultStoreUsesThisPcsDeviceId()
    {
        using var dataRoot = new TempDataRoot();
        Assert.Equal(Path.Combine(dataRoot.Root, "pro-license.json"), ProLicenseStore.DefaultFilePath);
        var store = new ProLicenseStore();
        Assert.Equal(ProLicenseStore.DefaultFilePath, store.FilePath);
        Assert.Equal(ProDeviceIdentity.GetDeviceId(), store.DeviceId);
        Assert.Equal(ProLicenseState.Missing, store.LoadValidated().State);
    }
}
