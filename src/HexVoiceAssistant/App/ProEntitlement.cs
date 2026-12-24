using Windows.Services.Store;

namespace HexVoiceAssistant;

internal enum ProPurchaseOutcome { Succeeded, AlreadyOwned, Cancelled, NotAvailable, Failed }

/// <summary>Pure entitlement decision (kept separate from the Store call and the file system so it is unit-testable).</summary>
internal readonly record struct ProEntitlementDecision(bool IsPro, string Detail, bool CheckFailed, string Source);

/// <summary>
/// 0.39-0.43 Pro entitlement. The core app is free; "Hex Voice Assistant Pro" can be unlocked in two ways:
/// (a) the durable Microsoft Store add-on (Store ID 9MTRVT81M9J5, product ID HexVoiceAssistantPro) in the packaged
/// Store build, or (b) a signed, device-bound redeem code saved to pro-license.json on this PC (offline; works in
/// both the direct download build and the Store build). Pro if either is valid.
///
/// 0.44 hardening: the HEXVOICE_E2E_PRO=1 / 0 environment override is a test-only seam that is compiled in only for
/// UI-harness builds (-p:E2eTestHooks=true -&gt; HEXVOICE_E2E_TEST_HOOKS). Shipped release and Store builds ignore the
/// variable completely; only the Store add-on or a valid signed device-bound code can unlock Pro there. Unit tests
/// use the internal in-process <see cref="TestOverride"/> seam instead of the environment.
/// </summary>
internal static class ProEntitlement
{
    internal const string AddOnStoreId = "9MTRVT81M9J5";
    internal const string AddOnProductId = "HexVoiceAssistantPro";
    internal const string EnvOverride = "HEXVOICE_E2E_PRO";
    internal const string DisplayPrice = "$9.99";

    /// <summary>True only when compiled with the E2eTestHooks MSBuild switch (UI harness builds).</summary>
    internal static bool TestHooksCompiledIn =>
#if HEXVOICE_E2E_TEST_HOOKS
        true;
#else
        false;
#endif

    /// <summary>
    /// In-process seam for unit tests only (InternalsVisibleTo). Never read from the environment, the data folder or
    /// any user-editable file, so it is not a bypass in a shipped build. Harness builds use HEXVOICE_E2E_PRO instead.
    /// </summary>
    internal static bool? TestOverride { get; set; }

    internal const string RedeemDetail = "Pro is unlocked on this PC by a redeemed code.";
    internal const string StoreDetail = "Pro is unlocked on this Microsoft account.";
    internal const string OverrideDetail = "Pro is unlocked (test override).";
    internal const string DirectFreeDetail = "Pro is available in the Microsoft Store version of Hex Voice Assistant. Redeem a Pro code to unlock Pro on this PC.";
    internal const string StoreFreeDetail = "Pro has not been purchased on this Microsoft account yet. Redeem a Pro code to unlock Pro on this PC.";
    internal const string DirectInvalidDetail = "The saved Pro code on this PC isn't valid. Redeem a new code, or contact the owner.";
    internal const string StoreInvalidDetail = "The saved Pro code on this PC isn't valid. Redeem a new code, or buy Pro in the Microsoft Store.";
    internal const string StoreFailedDetail = "Could not check your Microsoft Store Pro licence yet. Try again in a moment.";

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

    /// <summary>True in the packaged Microsoft Store build. The direct/GitHub build can still unlock Pro with a redeemed code.</summary>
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

    /// <summary>
    /// The override that applies right now. The environment variable is consulted only in test-hook builds and wins
    /// over the in-process test seam; release/Store builds can only see the (normally null) in-process seam.
    /// </summary>
    private static bool? ResolveConfiguredOverride()
    {
#if HEXVOICE_E2E_TEST_HOOKS
        var fromEnvironment = ResolveOverride(Environment.GetEnvironmentVariable(EnvOverride));
        if (fromEnvironment.HasValue) return fromEnvironment;
#endif
        return TestOverride;
    }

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

    /// <summary>
    /// Pure combination of the two entitlement sources. Store ownership wins the detail when both are valid; a
    /// failed Store check never hides a valid local redeemed licence; a missing/invalid licence never grants Pro.
    /// </summary>
    internal static ProEntitlementDecision DecideProState(bool storeBuild, bool storeOwned, bool storeCheckFailed, bool redeemValid, bool redeemInvalid)
    {
        if (!storeBuild)
        {
            if (redeemValid) return new ProEntitlementDecision(true, RedeemDetail, false, "redeem");
            if (redeemInvalid) return new ProEntitlementDecision(false, DirectInvalidDetail, false, "none");
            return new ProEntitlementDecision(false, DirectFreeDetail, false, "none");
        }

        if (storeOwned) return new ProEntitlementDecision(true, StoreDetail, false, "store");
        if (redeemValid) return new ProEntitlementDecision(true, RedeemDetail, false, "redeem");
        if (storeCheckFailed) return new ProEntitlementDecision(false, StoreFailedDetail, true, "store");
        if (redeemInvalid) return new ProEntitlementDecision(false, StoreInvalidDetail, false, "none");
        return new ProEntitlementDecision(false, StoreFreeDetail, false, "none");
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
    /// Refreshes the current entitlement. Re-reads and re-verifies the local redeemed licence every time. Safe for the
    /// unpackaged build (no Store call). Never throws; a failed Store check leaves a valid local licence in force and
    /// otherwise falls back to the free tier with a friendly detail.
    /// </summary>
    public static Task RefreshAsync() => RefreshCoreAsync(null);

    /// <summary>Test seam: the same refresh with an explicit (temp / ephemeral-key) licence store.</summary>
    internal static Task RefreshAsync(ProLicenseStore localLicenseStore)
    {
        ArgumentNullException.ThrowIfNull(localLicenseStore);
        return RefreshCoreAsync(localLicenseStore);
    }

    private static async Task RefreshCoreAsync(ProLicenseStore? localLicenseStore)
    {
        var overridden = ResolveConfiguredOverride();
        if (overridden.HasValue)
        {
            TrySet(overridden.Value, overridden.Value ? OverrideDetail : "Pro is locked (test override).");
            AppLog.Info("PRO_STATUS source=override pro=" + (overridden.Value ? "true" : "false"));
            return;
        }

        // (b) Local redeemed licence first: cheap, offline, and independent of the Store.
        ProLicenseCheck license;
        try
        {
            license = (localLicenseStore ?? new ProLicenseStore()).LoadValidated();
        }
        catch (Exception ex)
        {
            license = new ProLicenseCheck { State = ProLicenseState.Invalid, Reason = "unreadable", CodeStatus = ProCodeStatus.Malformed };
            AppLog.Warn("PRO_LICENSE_FAILED: " + ex.GetType().Name + ": " + ex.Message);
        }

        var redeemValid = license.State == ProLicenseState.Valid;
        var redeemInvalid = license.State == ProLicenseState.Invalid;
        if (redeemValid)
            AppLog.Info("PRO_LICENSE_VALID codeId=" + license.CodeId + " device=" + license.DeviceShort + " key=" + ProCodeKeys.FingerprintShort);
        else if (redeemInvalid)
            AppLog.Warn("PRO_LICENSE_INVALID reason=" + license.Reason + (license.CodeId.Length > 0 ? " codeId=" + license.CodeId : string.Empty) + (license.DeviceShort.Length > 0 ? " device=" + license.DeviceShort : string.Empty));

        if (!StoreMode.IsPackaged)
        {
            var direct = DecideProState(false, false, false, redeemValid, redeemInvalid);
            TrySet(direct.IsPro, direct.Detail, direct.CheckFailed);
            AppLog.Info("PRO_STATUS source=" + direct.Source + " pro=" + (direct.IsPro ? "true" : "false") + (redeemValid ? " codeId=" + license.CodeId : string.Empty));
            return;
        }

        // (a) Store add-on entitlement, packaged builds only. A failure here must not drop a valid redeemed licence.
        var storeOwned = false;
        var storeFailed = false;
        var storeInfo = string.Empty;
        try
        {
            var context = StoreContext.GetDefault();
            var storeLicense = await context.GetAppLicenseAsync();
            var matched = string.Empty;
            foreach (var pair in storeLicense.AddOnLicenses)
            {
                var item = pair.Value;
                if (item is null || !item.IsActive) continue;
                if (string.Equals(pair.Key, AddOnStoreId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(item.InAppOfferToken, AddOnProductId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(item.SkuStoreId, AddOnStoreId, StringComparison.OrdinalIgnoreCase))
                {
                    storeOwned = true;
                    matched = string.IsNullOrEmpty(item.InAppOfferToken) ? pair.Key : item.InAppOfferToken!;
                    break;
                }
            }
            storeInfo = " licenses=" + storeLicense.AddOnLicenses.Count + (matched.Length > 0 ? " matches=" + matched : string.Empty);
        }
        catch (Exception ex)
        {
            storeFailed = true;
            storeInfo = " storeError=" + ex.GetType().Name;
            AppLog.Warn("PRO_STORE_CHECK_FAILED: " + ex.GetType().Name + ": " + ex.Message);
        }

        var decision = DecideProState(true, storeOwned, storeFailed, redeemValid, redeemInvalid);
        TrySet(decision.IsPro, decision.Detail, decision.CheckFailed);
        AppLog.Info("PRO_STATUS source=" + decision.Source + " pro=" + (decision.IsPro ? "true" : "false") + " store=" + (storeOwned ? "owned" : (storeFailed ? "failed" : "not_owned")) + (redeemValid ? " redeem=true codeId=" + license.CodeId : string.Empty) + storeInfo);
    }

    /// <summary>Starts the Microsoft Store purchase dialog for the durable Pro add-on and refreshes entitlement.</summary>
    public static async Task<ProPurchaseOutcome> PurchaseAsync()
    {
        var overridden = ResolveConfiguredOverride();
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
