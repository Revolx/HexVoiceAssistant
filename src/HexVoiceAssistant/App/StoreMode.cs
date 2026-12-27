using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace HexVoiceAssistant;

/// <summary>
/// 0.38 Microsoft Store (MSIX) mode. A packaged process has Windows package identity; the same EXE outside a
/// package does not. The real check is the Win32 package-identity API (not the install path): GetCurrentPackageFullName
/// returns APPMODEL_ERROR_NO_PACKAGE (15700) for an unpackaged process and any other result (for example
/// ERROR_INSUFFICIENT_BUFFER 122 when called with a zero-length buffer) for a packaged one.
/// HEXVOICE_E2E_STORE_MODE=1 is a test-only seam so the normal unpackaged test EXE can exercise Store behaviour.
/// </summary>
internal static class StoreMode
{
    internal const int AppModelErrorNoPackage = 15700;
    internal const string StoreUpdatesUri = "ms-windows-store://downloadsandupdates";

    // Exact Store-mode copy shared by the Updates page, Settings and Hands-free.
    internal const string UpdatesInitialStatus = "Updates are handled by the Microsoft Store.";
    internal const string UpdatesNote = "The Microsoft Store installs updates automatically. Check for updates to see whether a newer version is available — checking stays in the app and does not open the Store.";
    internal const string UpdatesCheckingStatus = "Checking the Microsoft Store for a newer version...";
    internal const string UpdatesAvailableStatus = "A newer version is available in the Microsoft Store.";
    internal const string UpdatesCheckFailedStatus = "Could not check the Microsoft Store for a newer version. Try again later.";
    internal const string UpdatesOpeningStatus = "Opening Microsoft Store → Library → Get updates...";
    internal const string UpdatesOpenFailedStatus = "Could not open Microsoft Store. Open Microsoft Store → Library → Get updates to update Hex Voice Assistant.";
    internal const string UpdatesButtonText = "Check for updates";
    internal const string OpenStoreButtonText = "Open Microsoft Store";
    internal const string AutoCheckSubtitle = "Checking for updates stays in the app — no popups and no Store window.";
    internal const string AutoCheckToggleText = "Check for updates when this app opens";
    internal const string AutoCheckNote = "Quietly asks Microsoft Store whether a newer version is available and adds a dot to Updates when one is ready. No popup and no Store window opens.";
    internal const string StartupUnavailableNote = "Start with Windows is not available in the Microsoft Store build yet.";
    internal const string SignInUnavailableSummary = "Start with Windows isn't available in the Microsoft Store build.";
    internal const string UninstallNote = "To uninstall Hex Voice Assistant, use Windows Settings → Apps → Installed apps, or the Microsoft Store.";
    internal const string AdvancedStoreDescription = "Troubleshoot the assistant or see how to remove it from this Windows account.";
    internal const string CommandHandledByStore = "This action is handled by the Microsoft Store.";

    private static readonly object Gate = new();
    private static bool? _cached;

    /// <summary>True when this process has MSIX package identity (or the test seam forces it). Cached for the process lifetime.</summary>
    internal static bool IsPackaged
    {
        get
        {
            lock (Gate)
            {
                if (_cached.HasValue) return _cached.Value;
                _cached = ResolvePackaged(Environment.GetEnvironmentVariable("HEXVOICE_E2E_STORE_MODE"), QueryPackageResult());
                return _cached.Value;
            }
        }
    }

    /// <summary>Pure classification: the env override wins; otherwise only APPMODEL_ERROR_NO_PACKAGE means unpackaged.</summary>
    internal static bool ResolvePackaged(string? envOverride, int nativeResult) =>
        string.Equals(envOverride, "1", StringComparison.Ordinal) || IsPackagedResult(nativeResult);

    /// <summary>Any Win32 result other than APPMODEL_ERROR_NO_PACKAGE means the process has package identity.</summary>
    internal static bool IsPackagedResult(int nativeResult) => nativeResult != AppModelErrorNoPackage;

    /// <summary>Clears the cached value so tests can exercise the env seam independently.</summary>
    internal static void ResetForTests()
    {
        lock (Gate) { _cached = null; }
    }

    internal static bool IsOpenDryRun() =>
        string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_E2E_OPEN_URL_DRY_RUN"), "1", StringComparison.Ordinal) ||
        string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_E2E_STORE_OPEN_DRY_RUN"), "1", StringComparison.Ordinal);

    /// <summary>
    /// Opens the Microsoft Store downloads/updates page, only when the user explicitly chooses Open Microsoft Store.
    /// Test seams only log OPEN_URL_DRY_RUN and open nothing. Checking for updates never calls this.
    /// </summary>
    internal static bool OpenUpdatesPage()
    {
        if (IsOpenDryRun())
        {
            AppLog.Info("OPEN_URL_DRY_RUN url=" + StoreUpdatesUri);
            return true;
        }
        try
        {
            Process.Start(new ProcessStartInfo(StoreUpdatesUri) { UseShellExecute = true });
            AppLog.Info("STORE_UPDATES_OPENED url=" + StoreUpdatesUri);
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            AppLog.Warn("STORE_UPDATES_OPEN_FAILED: " + ex.Message);
            return false;
        }
    }

    /// <summary>The raw Win32 package-identity result (exposed for the non-packaged-dependent unit test).</summary>
    internal static int QueryPackageResult()
    {
        try
        {
            uint length = 0;
            return GetCurrentPackageFullName(ref length, null);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return AppModelErrorNoPackage;
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref uint packageFullNameLength, StringBuilder? packageFullName);
}
