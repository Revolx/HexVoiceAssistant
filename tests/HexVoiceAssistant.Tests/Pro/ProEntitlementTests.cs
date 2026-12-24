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

    [Fact]
    public async Task RefreshAsync_EnvOverrideOne_UnlocksWithoutStore()
    {
        var previous = Environment.GetEnvironmentVariable(ProEntitlement.EnvOverride);
        try
        {
            Environment.SetEnvironmentVariable(ProEntitlement.EnvOverride, "1");
            ProEntitlement.ResetForTests();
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
        finally
        {
            Environment.SetEnvironmentVariable(ProEntitlement.EnvOverride, previous);
            ProEntitlement.ResetForTests();
        }
    }

    [Fact]
    public async Task RefreshAsync_EnvOverrideZero_KeepsFree()
    {
        var previous = Environment.GetEnvironmentVariable(ProEntitlement.EnvOverride);
        try
        {
            Environment.SetEnvironmentVariable(ProEntitlement.EnvOverride, "0");
            ProEntitlement.ResetForTests();
            await ProEntitlement.RefreshAsync();
            Assert.False(ProEntitlement.IsPro);
            Assert.True(ProEntitlement.HasChecked);
            Assert.Contains("locked", ProEntitlement.Detail);
        }
        finally
        {
            Environment.SetEnvironmentVariable(ProEntitlement.EnvOverride, previous);
            ProEntitlement.ResetForTests();
        }
    }

    [Fact]
    public async Task RefreshAsync_NoOverrideInUnpackagedHost_StaysFreeAndExplainsStore()
    {
        var previous = Environment.GetEnvironmentVariable(ProEntitlement.EnvOverride);
        var previousStore = Environment.GetEnvironmentVariable("HEXVOICE_E2E_STORE_MODE");
        // 0.43: the no-override path also reads a redeemed licence under AppPaths.DataRoot. Isolate the data root so a
        // real redeemed pro-license.json on the developer's PC cannot turn this free-tier assertion into Pro.
        using var dataRoot = new TempDataRoot();
        try
        {
            Environment.SetEnvironmentVariable(ProEntitlement.EnvOverride, null);
            Environment.SetEnvironmentVariable("HEXVOICE_E2E_STORE_MODE", null);
            StoreMode.ResetForTests();
            ProEntitlement.ResetForTests();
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
            Environment.SetEnvironmentVariable(ProEntitlement.EnvOverride, previous);
            Environment.SetEnvironmentVariable("HEXVOICE_E2E_STORE_MODE", previousStore);
            StoreMode.ResetForTests();
            ProEntitlement.ResetForTests();
        }
    }

    [Fact]
    public async Task RefreshAsync_SecondCallWithSameState_DoesNotRaiseChangedAgain()
    {
        var previous = Environment.GetEnvironmentVariable(ProEntitlement.EnvOverride);
        try
        {
            Environment.SetEnvironmentVariable(ProEntitlement.EnvOverride, "1");
            ProEntitlement.ResetForTests();
            await ProEntitlement.RefreshAsync();
            var events = 0;
            Action handler = () => events++;
            ProEntitlement.Changed += handler;
            try { await ProEntitlement.RefreshAsync(); }
            finally { ProEntitlement.Changed -= handler; }
            Assert.True(ProEntitlement.IsPro);
            Assert.Equal(0, events);
        }
        finally
        {
            Environment.SetEnvironmentVariable(ProEntitlement.EnvOverride, previous);
            ProEntitlement.ResetForTests();
        }
    }

    [Fact]
    public async Task RefreshAsync_EnvOneAfterZero_RaisesChangedAndUnlocks()
    {
        var previous = Environment.GetEnvironmentVariable(ProEntitlement.EnvOverride);
        try
        {
            Environment.SetEnvironmentVariable(ProEntitlement.EnvOverride, "0");
            ProEntitlement.ResetForTests();
            await ProEntitlement.RefreshAsync();
            Assert.False(ProEntitlement.IsPro);
            var events = 0;
            Action handler = () => events++;
            ProEntitlement.Changed += handler;
            try
            {
                Environment.SetEnvironmentVariable(ProEntitlement.EnvOverride, "1");
                await ProEntitlement.RefreshAsync();
            }
            finally { ProEntitlement.Changed -= handler; }
            Assert.True(ProEntitlement.IsPro);
            Assert.True(events >= 1);
        }
        finally
        {
            Environment.SetEnvironmentVariable(ProEntitlement.EnvOverride, previous);
            ProEntitlement.ResetForTests();
        }
    }

    [Fact]
    public void ResetForTests_ClearsStateWithoutRaisingChanged()
    {
        ProEntitlement.ResetForTests();
        Assert.False(ProEntitlement.IsPro);
        Assert.False(ProEntitlement.HasChecked);
        Assert.False(ProEntitlement.CheckFailed);
        Assert.Equal(string.Empty, ProEntitlement.Detail);
    }
}
