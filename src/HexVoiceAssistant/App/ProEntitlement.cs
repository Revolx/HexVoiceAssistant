using Windows.Services.Store;

namespace HexVoiceAssistant;

internal enum ProPurchaseOutcome { Succeeded, AlreadyOwned, Cancelled, NotAvailable, Failed }

/// <summary>
/// 0.39 Pro entitlement. The core app is free; "Hex Voice Assistant Pro" is a durable Microsoft Store
/// add-on (Store ID 9MTRVT81M9J5, product ID HexVoiceAssistantPro). In the packaged Store build we read
/// the Store add-on licence; the unpackaged/GitHub build cannot purchase it and stays on the free tier.
/// HEXVOICE_E2E_PRO=1 / 0 is a test-only override used by the UI harness and unit tests.
/// </summary>
internal static class ProEntitlement
{
    internal const string AddOnStoreId = "9MTRVT81M9J5";
    internal const string AddOnProductId = "HexVoiceAssistantPro";
    internal const string EnvOverride = "HEXVOICE_E2E_PRO";
    internal const string DisplayPrice = "$9.99";

    private static readonly object Gate = new();
    private static bool _isPro;
    private static bool _hasChecked;
    private static string _detail = string.Empty;
    private static bool _checkFailed;

    /// <summary>Raised on the calling thread after the entitlement changes (RefreshAsync / PurchaseAsync).</summary>
    public static event Action? Changed;

    public static bool IsPro
    {
        get { lock (Gate) { return _isPro; } }
    }

    /// <summary>False for the direct/GitHub build: Pro can only be bought through the Store package.</summary>
    public static bool IsStoreBuild => StoreMode.IsPackaged;

    public static bool HasChecked
    {
        get { lock (Gate) { return _hasChecked; } }
    }

    public static bool CheckFailed
    {
        get { lock (Gate) { return _checkFailed; } }
    }

    public static string Detail
    {
        get { lock (Gate) { return _detail; } }
    }

    /// <summary>Pure environment override classification (null = use the real licence).</summary>
    internal static bool? ResolveOverride(string? value) => value switch
    {
        "1" => true,
        "0" => false,
        _ => null,
    };

    internal static void ResetForTests()
    {
        lock (Gate)
        {
            _isPro = false;
            _hasChecked = false;
            _detail = string.Empty;
            _checkFailed = false;
        }
    }

    private static bool TrySet(bool value, string detail, bool failed = false)
    {
        bool changed;
        lock (Gate)
        {
            changed = !_hasChecked || _isPro != value || _checkFailed != failed || !string.Equals(_detail, detail, StringComparison.Ordinal);
            _isPro = value;
            _hasChecked = true;
            _detail = detail;
            _checkFailed = failed;
        }
        if (changed)
        {
            try { Changed?.Invoke(); } catch (Exception ex) { AppLog.Warn("PRO_CHANGED_HANDLER_FAILED: " + ex.Message); }
        }
        return changed;
    }

    /// <summary>
    /// Refreshes the current entitlement. Safe for the unpackaged build (no Store call). Never throws;
    /// a failed Store check leaves the user on the free tier and records a friendly detail.
    /// </summary>
    public static async Task RefreshAsync()
    {
        var overridden = ResolveOverride(Environment.GetEnvironmentVariable(EnvOverride));
        if (overridden.HasValue)
        {
            TrySet(overridden.Value, overridden.Value ? "Pro is unlocked (test override)." : "Pro is locked (test override).");
            return;
        }

        if (!StoreMode.IsPackaged)
        {
            TrySet(false, "Pro is available in the Microsoft Store version of Hex Voice Assistant.");
            return;
        }

        try
        {
            var context = StoreContext.GetDefault();
            var license = await context.GetAppLicenseAsync();
            var owned = false;
            var matched = string.Empty;
            foreach (var pair in license.AddOnLicenses)
            {
                var item = pair.Value;
                if (item is null || !item.IsActive) continue;
                if (string.Equals(pair.Key, AddOnStoreId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(item.InAppOfferToken, AddOnProductId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(item.SkuStoreId, AddOnStoreId, StringComparison.OrdinalIgnoreCase))
                {
                    owned = true;
                    matched = string.IsNullOrEmpty(item.InAppOfferToken) ? pair.Key : item.InAppOfferToken!;
                    break;
                }
            }
            TrySet(owned, owned ? "Pro is unlocked on this Microsoft account." : "Pro has not been purchased on this Microsoft account yet.");
            AppLog.Info("PRO_STATUS source=store pro=" + (owned ? "true" : "false") + " licenses=" + license.AddOnLicenses.Count + (matched.Length > 0 ? " matches=" + matched : string.Empty));
        }
        catch (Exception ex)
        {
            TrySet(false, "Could not check your Microsoft Store Pro licence yet. Try again in a moment.", failed: true);
            AppLog.Warn("PRO_STATUS_FAILED: " + ex.GetType().Name + ": " + ex.Message);
        }
    }

    /// <summary>Starts the Microsoft Store purchase dialog for the durable Pro add-on and refreshes entitlement.</summary>
    public static async Task<ProPurchaseOutcome> PurchaseAsync()
    {
        var overridden = ResolveOverride(Environment.GetEnvironmentVariable(EnvOverride));
        if (overridden.HasValue)
        {
            if (overridden.Value) return ProPurchaseOutcome.AlreadyOwned;
            return ProPurchaseOutcome.NotAvailable;
        }

        if (!StoreMode.IsPackaged)
        {
            return ProPurchaseOutcome.NotAvailable;
        }

        try
        {
            var context = StoreContext.GetDefault();
            var result = await context.RequestPurchaseAsync(AddOnStoreId);
            switch (result.Status)
            {
                case StorePurchaseStatus.Succeeded:
                    await RefreshAsync();
                    AppLog.Info("PRO_PURCHASE_STATUS result=succeeded");
                    return ProPurchaseOutcome.Succeeded;
                case StorePurchaseStatus.AlreadyPurchased:
                    await RefreshAsync();
                    AppLog.Info("PRO_PURCHASE_STATUS result=already_purchased");
                    return ProPurchaseOutcome.AlreadyOwned;
                case StorePurchaseStatus.NotPurchased:
                    AppLog.Info("PRO_PURCHASE_STATUS result=not_purchased");
                    return ProPurchaseOutcome.Cancelled;
                default:
                    AppLog.Warn("PRO_PURCHASE_STATUS result=" + result.Status);
                    return ProPurchaseOutcome.Failed;
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("PRO_PURCHASE_FAILED: " + ex.GetType().Name + ": " + ex.Message);
            return ProPurchaseOutcome.Failed;
        }
    }
}
