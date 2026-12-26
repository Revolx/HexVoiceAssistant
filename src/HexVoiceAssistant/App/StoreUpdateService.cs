using Windows.Services.Store;

namespace HexVoiceAssistant;

internal enum StoreUpdateCheckOutcome { UpToDate, UpdateAvailable, Failed }

internal readonly record struct StoreUpdateCheckResult(StoreUpdateCheckOutcome Outcome, string Detail = "");

/// <summary>
/// 0.52 Microsoft Store update availability check. The Store build uses the Microsoft Store package-update API to
/// see whether a newer version is available, without opening the Store update panel and without running the direct
/// build's GitHub download/install path. The Store API reports only that an update exists: StorePackageUpdate.Package
/// is the installed package, not a target version, so the UI deliberately does not promise a version number.
/// </summary>
internal static class StoreUpdateService
{
    internal const string EnvFake = "HEXVOICE_E2E_STORE_UPDATE";

    /// <summary>In-process unit-test seam. A null value means use the real Store API.</summary>
    internal static StoreUpdateCheckOutcome? TestOverride { get; set; }

    internal static StoreUpdateCheckOutcome? ResolveFakeOutcome(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "available" => StoreUpdateCheckOutcome.UpdateAvailable,
        "uptodate" or "up-to-date" => StoreUpdateCheckOutcome.UpToDate,
        "failed" or "error" => StoreUpdateCheckOutcome.Failed,
        _ => null,
    };

    internal static StoreUpdateCheckResult ResultFor(StoreUpdateCheckOutcome outcome, string detail = "") =>
        new(outcome, detail ?? string.Empty);

    internal static void ResetForTests() => TestOverride = null;

    private static StoreUpdateCheckOutcome? ConfiguredOverride()
    {
#if HEXVOICE_E2E_TEST_HOOKS
        var configured = Environment.GetEnvironmentVariable(EnvFake);
        // UI-harness seam: @path lets one process switch the fake outcome between clicks without restarting.
        if (configured is not null && configured.StartsWith('@'))
        {
            try { configured = File.ReadAllText(configured[1..]).Trim(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppLog.Warn("STORE_UPDATE_CHECK_FAKE_FILE_FAILED: " + ex.Message);
                configured = null;
            }
        }
        var fromEnvironment = ResolveFakeOutcome(configured);
        if (fromEnvironment.HasValue) return fromEnvironment;
#endif
        return TestOverride;
    }

    /// <summary>
    /// Asks the Microsoft Store whether an app/package update is available. Never throws for a Store/API/network
    /// failure: it returns Failed with a short detail for the log. Cancellation from shutdown is rethrown.
    /// </summary>
    public static async Task<StoreUpdateCheckResult> CheckAsync(CancellationToken cancellationToken)
    {
        var overridden = ConfiguredOverride();
        if (overridden.HasValue)
        {
            AppLog.Info("STORE_UPDATE_CHECK_FAKE outcome=" + overridden.Value);
            return ResultFor(overridden.Value);
        }

        if (!StoreMode.IsPackaged)
            return ResultFor(StoreUpdateCheckOutcome.Failed, "The Microsoft Store update check is only available in the Store build.");

        try
        {
            var context = StoreContext.GetDefault();
            var updates = await context.GetAppAndOptionalStorePackageUpdatesAsync();
            cancellationToken.ThrowIfCancellationRequested();
            if (updates.Count == 0)
            {
                AppLog.Info("STORE_UPDATE_CHECK_RESULT outcome=uptodate version=" + AppInfo.VersionText);
                return ResultFor(StoreUpdateCheckOutcome.UpToDate);
            }

            AppLog.Info("STORE_UPDATE_CHECK_RESULT outcome=available count=" + updates.Count);
            return ResultFor(StoreUpdateCheckOutcome.UpdateAvailable);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            AppLog.Warn("STORE_UPDATE_CHECK_FAILED: " + ex.GetType().Name + ": " + ex.Message);
            return ResultFor(StoreUpdateCheckOutcome.Failed, ex.Message);
        }
    }
}
