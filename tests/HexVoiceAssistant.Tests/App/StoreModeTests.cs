using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// StoreMode classification tests only exercise pure helpers / the env seam; they never assume this test host is
/// packaged or unpackaged. The env seam is process-wide, so these run in the non-parallel settings collection and
/// always restore the variable + cached value.
/// </summary>
[Collection(SettingsStoreCollection.Name)]
public class StoreModeTests
{
    [Theory]
    [InlineData(StoreMode.AppModelErrorNoPackage, false)] // APPMODEL_ERROR_NO_PACKAGE = 15700 -> unpackaged
    [InlineData(122, true)]                               // ERROR_INSUFFICIENT_BUFFER -> packaged
    [InlineData(0, true)]                                 // success -> packaged
    [InlineData(5, true)]                                 // any other result -> packaged
    public void IsPackagedResult_OnlyNoPackageMeansUnpackaged(int nativeResult, bool expected)
    {
        Assert.Equal(expected, StoreMode.IsPackagedResult(nativeResult));
    }

    [Theory]
    [InlineData("1", StoreMode.AppModelErrorNoPackage, true)]
    [InlineData("1", 122, true)]
    [InlineData("0", 122, true)]
    [InlineData("0", StoreMode.AppModelErrorNoPackage, false)]
    [InlineData("", StoreMode.AppModelErrorNoPackage, false)]
    [InlineData(null, StoreMode.AppModelErrorNoPackage, false)]
    [InlineData(null, 122, true)]
    public void ResolvePackaged_EnvOverrideWinsOtherwiseNativeResult(string? envOverride, int nativeResult, bool expected)
    {
        Assert.Equal(expected, StoreMode.ResolvePackaged(envOverride, nativeResult));
    }

    [Fact]
    public void IsPackaged_EnvOverride_ForcesTrueAndResetClearsCache()
    {
        var previous = Environment.GetEnvironmentVariable("HEXVOICE_E2E_STORE_MODE");
        try
        {
            Environment.SetEnvironmentVariable("HEXVOICE_E2E_STORE_MODE", "1");
            StoreMode.ResetForTests();
            Assert.True(StoreMode.IsPackaged);

            Environment.SetEnvironmentVariable("HEXVOICE_E2E_STORE_MODE", null);
            StoreMode.ResetForTests();
            // Env absent: reads the real API result, without assuming whether this host is packaged.
            Assert.Equal(StoreMode.IsPackagedResult(StoreMode.QueryPackageResult()), StoreMode.IsPackaged);
        }
        finally
        {
            Environment.SetEnvironmentVariable("HEXVOICE_E2E_STORE_MODE", previous);
            StoreMode.ResetForTests();
        }
    }

    [Fact]
    public void StoreUpdatesUri_AndStoreCopy_AreTheExpectedStoreValues()
    {
        Assert.Equal("ms-windows-store://downloadsandupdates", StoreMode.StoreUpdatesUri);
        Assert.Equal("Check for updates", StoreMode.UpdatesButtonText);
        Assert.Equal("Open Microsoft Store", StoreMode.OpenStoreButtonText);
        Assert.Equal("Updates are handled by the Microsoft Store.", StoreMode.UpdatesInitialStatus);
        Assert.Equal("Checking the Microsoft Store for a newer version...", StoreMode.UpdatesCheckingStatus);
        Assert.Equal("A newer version is available in the Microsoft Store.", StoreMode.UpdatesAvailableStatus);
        Assert.Contains("Could not check the Microsoft Store", StoreMode.UpdatesCheckFailedStatus);
        Assert.Equal("Start with Windows is not available in the Microsoft Store build yet.", StoreMode.StartupUnavailableNote);
        Assert.Equal("Start with Windows isn't available in the Microsoft Store build.", StoreMode.SignInUnavailableSummary);
        Assert.Contains("Windows Settings", StoreMode.UninstallNote);
        Assert.Contains("Microsoft Store", StoreMode.UninstallNote);
        Assert.Contains("Microsoft Store", StoreMode.UpdatesNote);
        Assert.Contains("Check for updates", StoreMode.UpdatesNote);
        Assert.Contains("does not open the Store", StoreMode.UpdatesNote);
        Assert.DoesNotContain("Check Store updates", StoreMode.UpdatesNote);
    }

    [Fact]
    public void StoreAutoCheckCopy_IsQuietInAppAndNeverOpensTheStore()
    {
        Assert.Contains("stays in the app", StoreMode.AutoCheckSubtitle);
        Assert.Contains("no Store window", StoreMode.AutoCheckSubtitle);
        Assert.Equal("Check for updates when this app opens", StoreMode.AutoCheckToggleText);
        Assert.Contains("Quietly asks Microsoft Store", StoreMode.AutoCheckNote);
        Assert.Contains("adds a dot to Updates", StoreMode.AutoCheckNote);
        Assert.Contains("No popup", StoreMode.AutoCheckNote);
        Assert.Contains("no Store window", StoreMode.AutoCheckNote);
        Assert.DoesNotContain("downloads a verified update", StoreMode.AutoCheckNote);
    }

    [Fact]
    public void IsOpenDryRun_AcceptsEitherUrlSeam_AndRestoresEnvironment()
    {
        var previousUrl = Environment.GetEnvironmentVariable("HEXVOICE_E2E_OPEN_URL_DRY_RUN");
        var previousStore = Environment.GetEnvironmentVariable("HEXVOICE_E2E_STORE_OPEN_DRY_RUN");
        try
        {
            Environment.SetEnvironmentVariable("HEXVOICE_E2E_OPEN_URL_DRY_RUN", null);
            Environment.SetEnvironmentVariable("HEXVOICE_E2E_STORE_OPEN_DRY_RUN", null);
            Assert.False(StoreMode.IsOpenDryRun());

            Environment.SetEnvironmentVariable("HEXVOICE_E2E_OPEN_URL_DRY_RUN", "1");
            Assert.True(StoreMode.IsOpenDryRun());

            Environment.SetEnvironmentVariable("HEXVOICE_E2E_OPEN_URL_DRY_RUN", null);
            Environment.SetEnvironmentVariable("HEXVOICE_E2E_STORE_OPEN_DRY_RUN", "1");
            Assert.True(StoreMode.IsOpenDryRun());
        }
        finally
        {
            Environment.SetEnvironmentVariable("HEXVOICE_E2E_OPEN_URL_DRY_RUN", previousUrl);
            Environment.SetEnvironmentVariable("HEXVOICE_E2E_STORE_OPEN_DRY_RUN", previousStore);
        }
    }
}
