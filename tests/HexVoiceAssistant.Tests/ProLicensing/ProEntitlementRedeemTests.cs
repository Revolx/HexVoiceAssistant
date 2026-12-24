using System.Security.Cryptography;
using System.Text;
using HexVoiceAssistant;
using HexVoiceAssistant.Tests.Pro;
using Xunit;

namespace HexVoiceAssistant.Tests.ProLicensing;

[Collection(SettingsStoreCollection.Name)]
public class ProEntitlementRedeemTests
{
    private static string ReadLog(string dataRoot)
    {
        var path = Path.Combine(dataRoot, "logs", "activity.log");
        return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : string.Empty;
    }

    [Theory]
    [InlineData(true, false, true, ProEntitlement.RedeemDetail, "redeem")]
    [InlineData(false, true, false, ProEntitlement.DirectInvalidDetail, "none")]
    [InlineData(false, false, false, ProEntitlement.DirectFreeDetail, "none")]
    public void DecideProState_DirectBuild_CombinesRedeemAndFree(bool redeemValid, bool redeemInvalid, bool expectedPro, string expectedDetail, string expectedSource)
    {
        var decision = ProEntitlement.DecideProState(storeBuild: false, storeOwned: false, storeCheckFailed: false, redeemValid, redeemInvalid);
        Assert.Equal(expectedPro, decision.IsPro);
        Assert.Equal(expectedDetail, decision.Detail);
        Assert.Equal(expectedSource, decision.Source);
        Assert.False(decision.CheckFailed);
    }

    [Theory]
    [InlineData(true, false, false, false, true, ProEntitlement.StoreDetail, "store", false)]   // Store owned -> Pro (account)
    [InlineData(true, false, true, false, true, ProEntitlement.StoreDetail, "store", false)]    // both valid -> Store detail wins
    [InlineData(false, true, true, false, true, ProEntitlement.RedeemDetail, "redeem", false)]  // Store check failed + valid local -> still Pro
    [InlineData(false, true, false, false, false, ProEntitlement.StoreFailedDetail, "store", true)]
    [InlineData(false, true, false, true, false, ProEntitlement.StoreFailedDetail, "store", true)]
    [InlineData(false, false, false, true, false, ProEntitlement.StoreInvalidDetail, "none", false)]
    [InlineData(false, false, false, false, false, ProEntitlement.StoreFreeDetail, "none", false)]
    public void DecideProState_StoreBuild_StoreFailureNeverHidesAValidRedeem(bool storeOwned, bool storeCheckFailed, bool redeemValid, bool redeemInvalid, bool expectedPro, string expectedDetail, string expectedSource, bool expectedCheckFailed)
    {
        var decision = ProEntitlement.DecideProState(storeBuild: true, storeOwned, storeCheckFailed, redeemValid, redeemInvalid);
        Assert.Equal(expectedPro, decision.IsPro);
        Assert.Equal(expectedDetail, decision.Detail);
        Assert.Equal(expectedSource, decision.Source);
        Assert.Equal(expectedCheckFailed, decision.CheckFailed);
    }

    [Fact]
    public async Task RefreshAsync_WithAValidRedeemedLicence_UnlocksPro_InTheDirectBuild()
    {
        using var dataRoot = new TempDataRoot();
        using var temp = new TempDirectory();
        using var scope = new ProEntitlementScope();
        using var key = ProTestCodes.NewKey();
        var store = new ProLicenseStore(temp.File("pro-license.json"), ProTestCodes.DeviceA, key);
        var codeId = new byte[] { 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F };
        var code = ProTestCodes.Issue(key, ProTestCodes.DeviceA, codeId);
        Assert.True(store.Redeem(code).Success);

        var events = 0;
        Action handler = () => events++;
        ProEntitlement.Changed += handler;
        try { await ProEntitlement.RefreshAsync(store); }
        finally { ProEntitlement.Changed -= handler; }

        Assert.True(ProEntitlement.IsPro);
        Assert.True(ProEntitlement.HasChecked);
        Assert.False(ProEntitlement.CheckFailed);
        Assert.Equal(ProEntitlement.RedeemDetail, ProEntitlement.Detail);
        Assert.True(events >= 1);

        var log = ReadLog(dataRoot.Root);
        Assert.Contains("PRO_STATUS source=redeem pro=true", log);
        Assert.Contains("PRO_LICENSE_VALID codeId=0A0B0C0D0E0F device=ABCD-EFGH", log);
        Assert.DoesNotContain(code, log);
        Assert.DoesNotContain(code.Substring(5), log);
        Assert.DoesNotContain("PRIVATE KEY", log, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RefreshAsync_ReValidatesTheLocalLicenceEveryTime_TamperingAndDeletingRevokePro()
    {
        using var dataRoot = new TempDataRoot();
        using var temp = new TempDirectory();
        using var scope = new ProEntitlementScope();
        using var key = ProTestCodes.NewKey();
        var path = temp.File("pro-license.json");
        var store = new ProLicenseStore(path, ProTestCodes.DeviceA, key);
        var code = ProTestCodes.Issue(key, ProTestCodes.DeviceA);
        Assert.True(store.Redeem(code).Success);

        await ProEntitlement.RefreshAsync(store);
        Assert.True(ProEntitlement.IsPro);
        Assert.Equal(ProEntitlement.RedeemDetail, ProEntitlement.Detail);

        var changed = 0;
        Action handler = () => changed++;
        ProEntitlement.Changed += handler;
        try
        {
            // (1) Tamper with the signed code on disk -> the next refresh must drop Pro.
            var tampered = ProTestCodes.FlipRawByte(code, ProCodeCodec.PayloadBytes + 7);
            File.WriteAllText(path, ProTestCodes.LicenseJson(tampered));
            await ProEntitlement.RefreshAsync(store);
            Assert.False(ProEntitlement.IsPro);
            Assert.Equal(ProEntitlement.DirectInvalidDetail, ProEntitlement.Detail);
            Assert.False(ProEntitlement.CheckFailed);
            Assert.True(changed >= 1);
            var log = ReadLog(dataRoot.Root);
            Assert.Contains("PRO_LICENSE_INVALID reason=bad_signature", log);
            Assert.Contains("PRO_STATUS source=none pro=false", log);
            Assert.DoesNotContain(code, log);
            Assert.DoesNotContain(code.Substring(5), log);

            // (2) Put the genuine code back -> Pro again (re-validated, not cached).
            File.WriteAllText(path, ProTestCodes.LicenseJson(code));
            await ProEntitlement.RefreshAsync(store);
            Assert.True(ProEntitlement.IsPro);
            Assert.Equal(ProEntitlement.RedeemDetail, ProEntitlement.Detail);

            // (3) Delete the licence -> Free again.
            File.Delete(path);
            await ProEntitlement.RefreshAsync(store);
            Assert.False(ProEntitlement.IsPro);
            Assert.Equal(ProEntitlement.DirectFreeDetail, ProEntitlement.Detail);
            Assert.True(changed >= 3);

            // (4) Missing licence is not an error state.
            Assert.False(ProEntitlement.CheckFailed);
        }
        finally
        {
            ProEntitlement.Changed -= handler;
        }
    }

    [Fact]
    public async Task RefreshAsync_TestOverride_IsTheTopPrecedence_OverAValidRedeemedLicence()
    {
        using var dataRoot = new TempDataRoot();
        using var temp = new TempDirectory();
        using var scope = new ProEntitlementScope(proOverride: "0");
        using var key = ProTestCodes.NewKey();
        var store = new ProLicenseStore(temp.File("pro-license.json"), ProTestCodes.DeviceA, key);
        Assert.True(store.Redeem(ProTestCodes.Issue(key)).Success);

        await ProEntitlement.RefreshAsync(store);
        Assert.False(ProEntitlement.IsPro);
        Assert.Equal("Pro is locked (test override).", ProEntitlement.Detail);
        Assert.Contains("PRO_STATUS source=override pro=false", ReadLog(dataRoot.Root));

        ProEntitlement.TestOverride = true;
        await ProEntitlement.RefreshAsync(store);
        Assert.True(ProEntitlement.IsPro);
        Assert.Equal(ProEntitlement.OverrideDetail, ProEntitlement.Detail);
        Assert.Contains("PRO_STATUS source=override pro=true", ReadLog(dataRoot.Root));

        ProEntitlement.TestOverride = null;
        await ProEntitlement.RefreshAsync(store);
        Assert.True(ProEntitlement.IsPro);
        Assert.Equal(ProEntitlement.RedeemDetail, ProEntitlement.Detail);
        Assert.Contains("PRO_STATUS source=redeem pro=true", ReadLog(dataRoot.Root));
    }

    [Fact]
    public async Task RefreshAsync_TestOverrideOne_UnlocksWithoutAnyLicence()
    {
        using var dataRoot = new TempDataRoot();
        using var temp = new TempDirectory();
        using var scope = new ProEntitlementScope(proOverride: "1");
        using var key = ProTestCodes.NewKey();
        var store = new ProLicenseStore(temp.File("pro-license.json"), ProTestCodes.DeviceA, key);

        await ProEntitlement.RefreshAsync(store);

        Assert.True(ProEntitlement.IsPro);
        Assert.Equal(ProEntitlement.OverrideDetail, ProEntitlement.Detail);
        Assert.Contains("PRO_STATUS source=override pro=true", ReadLog(dataRoot.Root));
        Assert.False(File.Exists(store.FilePath));
    }

    [Fact]
    public async Task RefreshAsync_MissingLicence_StaysFree_AndExplainsStoreAndRedeem()
    {
        using var dataRoot = new TempDataRoot();
        using var temp = new TempDirectory();
        using var scope = new ProEntitlementScope();
        using var key = ProTestCodes.NewKey();
        var store = new ProLicenseStore(temp.File("pro-license.json"), ProTestCodes.DeviceA, key);

        await ProEntitlement.RefreshAsync(store);

        Assert.False(ProEntitlement.IsPro);
        Assert.True(ProEntitlement.HasChecked);
        Assert.False(ProEntitlement.CheckFailed);
        Assert.Equal(ProEntitlement.DirectFreeDetail, ProEntitlement.Detail);
        Assert.Contains("Microsoft Store version", ProEntitlement.Detail);
        Assert.Contains("Redeem a Pro code", ProEntitlement.Detail);
        Assert.Contains("PRO_STATUS source=none pro=false", ReadLog(dataRoot.Root));
    }

    [Fact]
    public async Task RefreshAsync_InvalidLicence_NeverGrantsPro_AndLogsMetadataOnly()
    {
        using var dataRoot = new TempDataRoot();
        using var temp = new TempDirectory();
        using var scope = new ProEntitlementScope();
        using var ownerKey = ProTestCodes.NewKey();
        using var otherKey = ProTestCodes.NewKey();
        var path = temp.File("pro-license.json");
        var store = new ProLicenseStore(path, ProTestCodes.DeviceA, ownerKey);
        var codeId = new byte[] { 0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF };
        var forged = ProTestCodes.Issue(otherKey, ProTestCodes.DeviceA, codeId);
        File.WriteAllText(path, ProTestCodes.LicenseJson(forged));

        await ProEntitlement.RefreshAsync(store);

        Assert.False(ProEntitlement.IsPro);
        Assert.True(ProEntitlement.HasChecked);
        Assert.Equal(ProEntitlement.DirectInvalidDetail, ProEntitlement.Detail);
        Assert.Contains("isn't valid", ProEntitlement.Detail);

        var log = ReadLog(dataRoot.Root);
        Assert.Contains("PRO_LICENSE_INVALID reason=bad_signature codeId=AABBCCDDEEFF device=ABCD-EFGH", log);
        Assert.Contains("PRO_STATUS source=none pro=false", log);
        Assert.DoesNotContain(forged, log);
        Assert.DoesNotContain(forged.Substring(5), log);
    }

    [Fact]
    public async Task RefreshAsync_EditableProFlagAndMetadataInTheLicenceFile_NeverUnlockPro()
    {
        using var dataRoot = new TempDataRoot();
        using var temp = new TempDirectory();
        using var scope = new ProEntitlementScope();
        using var key = ProTestCodes.NewKey();
        var path = temp.File("pro-license.json");
        var store = new ProLicenseStore(path, ProTestCodes.DeviceA, key);
        // Hand-edited file with a "pro" flag and believable metadata but no valid signed code.
        File.WriteAllText(path, "{\"format\":\"hexvoice-pro-license\",\"version\":1,\"pro\":true,\"codeId\":\"112233445566\",\"deviceId\":\"ABCD-EFGH-JKMN-PQRS\",\"keyFingerprint\":\"deadbeef\",\"issuedOn\":\"2026-01-01\",\"note\":\"Pro unlocked\"}");

        await ProEntitlement.RefreshAsync(store);

        Assert.False(ProEntitlement.IsPro);
        Assert.True(ProEntitlement.HasChecked);
        Assert.Equal(ProEntitlement.DirectInvalidDetail, ProEntitlement.Detail);
        var log = ReadLog(dataRoot.Root);
        Assert.Contains("PRO_LICENSE_INVALID", log);
        Assert.Contains("PRO_STATUS source=none pro=false", log);
        Assert.DoesNotContain("source=redeem pro=true", log);
    }

    [Fact]
    public async Task RefreshAsync_LicenceForAnotherPc_NeverGrantsPro_AndExplainsWhy()
    {
        using var dataRoot = new TempDataRoot();
        using var temp = new TempDirectory();
        using var scope = new ProEntitlementScope();
        using var key = ProTestCodes.NewKey();
        var path = temp.File("pro-license.json");
        var store = new ProLicenseStore(path, ProTestCodes.DeviceA, key);
        File.WriteAllText(path, ProTestCodes.LicenseJson(ProTestCodes.Issue(key, ProTestCodes.DeviceB)));

        await ProEntitlement.RefreshAsync(store);

        Assert.False(ProEntitlement.IsPro);
        Assert.Equal(ProEntitlement.DirectInvalidDetail, ProEntitlement.Detail);
        var log = ReadLog(dataRoot.Root);
        Assert.Contains("PRO_LICENSE_INVALID reason=wrong_device", log);
        Assert.DoesNotContain("Pro is unlocked", ProEntitlement.Detail);
    }

    [Fact]
    public async Task RefreshAsync_PublicOverload_UsesTheDataRootStore_AndStaysFreeWithoutALicence()
    {
        using var dataRoot = new TempDataRoot();
        using var scope = new ProEntitlementScope();

        await ProEntitlement.RefreshAsync();

        Assert.False(ProEntitlement.IsPro);
        Assert.Equal(ProEntitlement.DirectFreeDetail, ProEntitlement.Detail);
        Assert.False(File.Exists(ProLicenseStore.DefaultFilePath));
        Assert.Contains("PRO_STATUS source=none pro=false", ReadLog(dataRoot.Root));
    }

    [Fact]
    public async Task RefreshAsync_ValidRedeemedLicence_SurvivesAStoreBuildStoreCheckFailure()
    {
        // Force the packaged/Store code path (HEXVOICE_E2E_STORE_MODE=1). In the unpackaged test host the Store
        // licence call cannot succeed; the valid local redeemed licence must still keep Pro unlocked. If this host
        // happens to answer the Store call, the outcome is still Pro (either source), so the assertions hold.
        using var dataRoot = new TempDataRoot();
        using var temp = new TempDirectory();
        using var scope = new ProEntitlementScope(storeMode: "1");
        using var key = ProTestCodes.NewKey();
        var store = new ProLicenseStore(temp.File("pro-license.json"), ProTestCodes.DeviceA, key);
        Assert.True(store.Redeem(ProTestCodes.Issue(key)).Success);
        Assert.True(StoreMode.IsPackaged);

        await ProEntitlement.RefreshAsync(store);

        Assert.True(ProEntitlement.IsPro);
        Assert.False(ProEntitlement.CheckFailed);
        Assert.Equal(ProEntitlement.RedeemDetail, ProEntitlement.Detail);
        var log = ReadLog(dataRoot.Root);
        Assert.Contains("PRO_STATUS source=redeem pro=true", log);
        Assert.Contains("redeem=true", log);
    }
}
