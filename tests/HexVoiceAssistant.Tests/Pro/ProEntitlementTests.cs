using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests.Pro;

[Collection(SettingsStoreCollection.Name)]
public class ProEntitlementTests
{
    [Fact]
    public void StoreConstants_MatchTheCreatedDurableAddOn()
    {
        Assert.Equal("9MTRVT81M9J5", ProEntitlement.AddOnStoreId);
        Assert.Equal("HexVoiceAssistantPro", ProEntitlement.AddOnProductId);
        Assert.Equal("$9.99", ProEntitlement.DisplayPrice);
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("0", false)]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("true", null)]
    public void ResolveOverride_OnlyRecognisesOneOrZero(string? value, bool? expected)
    {
        Assert.Equal(expected, ProEntitlement.ResolveOverride(value));
    }

    /// <summary>Sets the in-process unit-test seam (never an environment variable) and clears cached state.</summary>
    private static void SetTestOverride(bool? value)
    {
        ProEntitlement.TestOverride = value;
        ProEntitlement.ResetForTests();
    }

    private static void ClearTestOverride()
    {
        ProEntitlement.TestOverride = null;
        ProEntitlement.ResetForTests();
    }

    [Fact]
    public async Task RefreshAsync_TestOverrideOne_UnlocksWithoutStore()
    {
        try
        {
            SetTestOverride(true);
            var events = 0;
            Action handler = () => events++;
            ProEntitlement.Changed += handler;
            try { await ProEntitlement.RefreshAsync(); }
            finally { ProEntitlement.Changed -= handler; }
            Assert.True(ProEntitlement.IsPro);
            Assert.True(ProEntitlement.HasChecked);
            Assert.False(ProEntitlement.CheckFailed);
            Assert.Contains("Pro is unlocked", ProEntitlement.Detail);
            Assert.True(events >= 1);
        }
        finally { ClearTestOverride(); }
    }

    [Fact]
    public async Task RefreshAsync_TestOverrideZero_KeepsFree()
    {
        try
        {
            SetTestOverride(false);
            await ProEntitlement.RefreshAsync();
            Assert.False(ProEntitlement.IsPro);
            Assert.True(ProEntitlement.HasChecked);
            Assert.Contains("locked", ProEntitlement.Detail);
        }
        finally { ClearTestOverride(); }
    }

    [Fact]
    public async Task RefreshAsync_NoOverrideInUnpackagedHost_StaysFreeAndExplainsStore()
    {
        var previousStore = Environment.GetEnvironmentVariable("HEXVOICE_E2E_STORE_MODE");
        // 0.43: the no-override path also reads a redeemed licence under AppPaths.DataRoot. Isolate the data root so a
        // real redeemed pro-license.json on the developer's PC cannot turn this free-tier assertion into Pro.
        using var dataRoot = new TempDataRoot();
        try
        {
            Environment.SetEnvironmentVariable("HEXVOICE_E2E_STORE_MODE", null);
            StoreMode.ResetForTests();
            ClearTestOverride();
            await ProEntitlement.RefreshAsync();
            Assert.False(ProEntitlement.IsPro);
            Assert.True(ProEntitlement.HasChecked);
            if (!StoreMode.IsPackaged)
            {
                Assert.False(ProEntitlement.IsStoreBuild);
                Assert.Contains("Microsoft Store version", ProEntitlement.Detail);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("HEXVOICE_E2E_STORE_MODE", previousStore);
            StoreMode.ResetForTests();
            ClearTestOverride();
        }
    }

    [Fact]
    public async Task RefreshAsync_SecondCallWithSameState_DoesNotRaiseChangedAgain()
    {
        try
        {
            SetTestOverride(true);
            await ProEntitlement.RefreshAsync();
            var events = 0;
            Action handler = () => events++;
            ProEntitlement.Changed += handler;
            try { await ProEntitlement.RefreshAsync(); }
            finally { ProEntitlement.Changed -= handler; }
            Assert.True(ProEntitlement.IsPro);
            Assert.Equal(0, events);
        }
        finally { ClearTestOverride(); }
    }

    [Fact]
    public async Task RefreshAsync_OverrideOneAfterZero_RaisesChangedAndUnlocks()
    {
        try
        {
            SetTestOverride(false);
            await ProEntitlement.RefreshAsync();
            Assert.False(ProEntitlement.IsPro);
            var events = 0;
            Action handler = () => events++;
            ProEntitlement.Changed += handler;
            try
            {
                ProEntitlement.TestOverride = true;
                await ProEntitlement.RefreshAsync();
            }
            finally { ProEntitlement.Changed -= handler; }
            Assert.True(ProEntitlement.IsPro);
            Assert.True(events >= 1);
        }
        finally { ClearTestOverride(); }
    }

    [Fact]
    public async Task RefreshAsync_EnvOverride_OnlyAppliesWhenTestHooksAreCompiledIn()
    {
        var previous = Environment.GetEnvironmentVariable(ProEntitlement.EnvOverride);
        var previousStore = Environment.GetEnvironmentVariable("HEXVOICE_E2E_STORE_MODE");
        using var dataRoot = new TempDataRoot();
        try
        {
            // 0.44 hardening: a shipped build (E2eTestHooks=false) must ignore HEXVOICE_E2E_PRO entirely.
            Environment.SetEnvironmentVariable(ProEntitlement.EnvOverride, "1");
            Environment.SetEnvironmentVariable("HEXVOICE_E2E_STORE_MODE", null);
            StoreMode.ResetForTests();
            ClearTestOverride();
            await ProEntitlement.RefreshAsync();
            if (ProEntitlement.TestHooksCompiledIn)
            {
                Assert.True(ProEntitlement.IsPro, "a harness build (E2eTestHooks=true) must honour HEXVOICE_E2E_PRO=1");
                Assert.Contains("override", ProEntitlement.Detail, StringComparison.OrdinalIgnoreCase);
            }
            else
            {
                Assert.False(ProEntitlement.IsPro, "a release/unit-test build must ignore HEXVOICE_E2E_PRO=1");
                Assert.DoesNotContain("override", ProEntitlement.Detail, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("Microsoft Store version", ProEntitlement.Detail);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(ProEntitlement.EnvOverride, previous);
            Environment.SetEnvironmentVariable("HEXVOICE_E2E_STORE_MODE", previousStore);
            StoreMode.ResetForTests();
            ClearTestOverride();
        }
    }

    [Fact]
    public async Task PurchaseAsync_UsesTheInProcessTestSeam_AndNotTheEnvironment()
    {
        var previous = Environment.GetEnvironmentVariable(ProEntitlement.EnvOverride);
        try
        {
            Environment.SetEnvironmentVariable(ProEntitlement.EnvOverride, "1");
            ClearTestOverride();
            if (!ProEntitlement.TestHooksCompiledIn)
                Assert.Equal(ProPurchaseOutcome.NotAvailable, await ProEntitlement.PurchaseAsync());

            SetTestOverride(true);
            Assert.Equal(ProPurchaseOutcome.AlreadyOwned, await ProEntitlement.PurchaseAsync());

            SetTestOverride(false);
            Assert.Equal(ProPurchaseOutcome.NotAvailable, await ProEntitlement.PurchaseAsync());
        }
        finally
        {
            Environment.SetEnvironmentVariable(ProEntitlement.EnvOverride, previous);
            ClearTestOverride();
        }
    }

    [Fact]
    public void ResetForTests_ClearsStateWithoutRaisingChanged()
    {
        ClearTestOverride();
        Assert.False(ProEntitlement.IsPro);
        Assert.False(ProEntitlement.HasChecked);
        Assert.False(ProEntitlement.CheckFailed);
        Assert.Equal(string.Empty, ProEntitlement.Detail);
    }
}
