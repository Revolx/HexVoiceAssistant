using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.52 Store update-availability check. The real Windows.Services.Store call needs package identity, so these cover
/// the pure classification and the in-process seam used by the UI harness; the Store call itself is defensive.
/// </summary>
[Collection(SettingsStoreCollection.Name)]
public class StoreUpdateServiceTests
{
    [Theory]
    [InlineData("available", "UpdateAvailable")]
    [InlineData("  AVAILABLE  ", "UpdateAvailable")]
    [InlineData("uptodate", "UpToDate")]
    [InlineData("up-to-date", "UpToDate")]
    [InlineData("Failed", "Failed")]
    [InlineData("error", "Failed")]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("nonsense", null)]
    public void ResolveFakeOutcome_MapsHarnessValues(string? value, string? expected)
    {
        Assert.Equal(expected, StoreUpdateService.ResolveFakeOutcome(value)?.ToString());
    }

    [Theory]
    [InlineData("UpToDate")]
    [InlineData("UpdateAvailable")]
    [InlineData("Failed")]
    public async Task CheckAsync_TestOverride_ReturnsOutcomeWithoutCallingStore(string outcomeName)
    {
        var outcome = Enum.Parse<StoreUpdateCheckOutcome>(outcomeName);
        StoreUpdateService.TestOverride = outcome;
        try
        {
            var result = await StoreUpdateService.CheckAsync(CancellationToken.None);
            Assert.Equal(outcomeName, result.Outcome.ToString());
            Assert.Equal(string.Empty, result.Detail);
        }
        finally
        {
            StoreUpdateService.ResetForTests();
        }
    }

    [Fact]
    public async Task CheckAsync_WithoutOverrideOutsidePackagedBuild_ReturnsFriendlyFailure()
    {
        var previous = Environment.GetEnvironmentVariable("HEXVOICE_E2E_STORE_MODE");
        try
        {
            Environment.SetEnvironmentVariable("HEXVOICE_E2E_STORE_MODE", null);
            StoreMode.ResetForTests();
            StoreUpdateService.ResetForTests();
            if (StoreMode.IsPackaged) return; // a packaged test host is not expected; never call the real Store API here

            var result = await StoreUpdateService.CheckAsync(CancellationToken.None);
            Assert.Equal(StoreUpdateCheckOutcome.Failed, result.Outcome);
            Assert.Contains("Store build", result.Detail);
        }
        finally
        {
            Environment.SetEnvironmentVariable("HEXVOICE_E2E_STORE_MODE", previous);
            StoreMode.ResetForTests();
            StoreUpdateService.ResetForTests();
        }
    }

    [Fact]
    public void ResultFor_PreservesDetail()
    {
        Assert.Equal(new StoreUpdateCheckResult(StoreUpdateCheckOutcome.UpdateAvailable), StoreUpdateService.ResultFor(StoreUpdateCheckOutcome.UpdateAvailable));
        var failed = StoreUpdateService.ResultFor(StoreUpdateCheckOutcome.Failed, "no network");
        Assert.Equal(StoreUpdateCheckOutcome.Failed, failed.Outcome);
        Assert.Equal("no network", failed.Detail);
    }
}
