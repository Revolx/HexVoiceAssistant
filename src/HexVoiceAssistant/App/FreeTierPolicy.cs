namespace HexVoiceAssistant;

/// <summary>
/// 0.40 free-tier limits (0.43: the application cap was lowered from 50 to 20). One place for the rules behind the three free caps:
///   - Commands: a free profile can hold 20 applications; Pro is unlimited.
///   - Activity (Home history): free shows the 2 most recent commands with an upsell; Pro shows the 20 most recent
///     commands by default, or Unlimited (everything until the app exits, in memory) via the ProHistoryMode setting.
///   - System: free gets 2 Detailed view previews in total; Pro is unlimited.
/// Everything here is pure (no disk, no UI, no entitlement lookup) so the rules can be unit tested;
/// MainForm, the catalog loader and the command editor apply them. 0.44: the 20-application cap is enforced at
/// runtime by exposing only the first 20 configured entries on free (the rest stay in the file for Pro), and the
/// Detailed-preview counter is mirrored outside app-settings.json by FreeTierState.
/// </summary>
internal static class FreeTierPolicy
{
    public const int FreeApplicationLimit = 20;
    public const int FreeHistoryPreviewCount = 2;
    // 0.45: Pro history is a choice: the 20 most recent commands (default) or Unlimited for this session.
    public const int ProHistoryDefaultCount = 20;
    public const string ProHistoryRecentMode = "20";
    public const string ProHistoryUnlimitedMode = "Unlimited";
    /// <summary>Safety cap for Unlimited retention so a runaway session cannot grow without bound.</summary>
    public const int ProHistoryUnlimitedSafetyCap = 5000;
    /// <summary>Labels shown in the Settings combo (the stored value is ProHistoryRecentMode / ProHistoryUnlimitedMode).</summary>
    public const string ProHistoryRecentOption = "20 recent commands";
    public const string ProHistoryUnlimitedOption = "Unlimited";
    public const int FreeDetailedSystemPreviewLimit = 2;

    public const string ApplicationLimitTitle = "Application limit reached";
    public const string SeeProText = "See Pro";
    public const string NotNowText = "Not now";
    public const string DetailedGateTitle = "Detailed view is a Pro feature";

    // ----- Commands: applications -----

    /// <summary>
    /// How many configured applications the current tier may actually use. Pro sees every entry; free sees only
    /// the first <see cref="FreeApplicationLimit"/> entries in file order (0.44: no grandfathering - a hand-edited
    /// 25-entry file stays on disk, but only its first 20 entries are listed, counted or matched by voice).
    /// </summary>
    public static int EffectiveApplicationCount(int configuredCount, bool isPro)
    {
        var count = Math.Max(0, configuredCount);
        return isPro ? count : Math.Min(count, FreeApplicationLimit);
    }

    /// <summary>Saved entries that exist in the file but are unavailable on the free tier until Pro is unlocked.</summary>
    public static int LockedApplicationCount(int configuredCount, bool isPro) =>
        Math.Max(0, Math.Max(0, configuredCount) - EffectiveApplicationCount(configuredCount, isPro));

    /// <summary>The usable subset of configured applications, in file order: first 20 on free, all on Pro.</summary>
    public static IReadOnlyList<T> EffectiveApplications<T>(IReadOnlyList<T> configured, bool isPro)
    {
        ArgumentNullException.ThrowIfNull(configured);
        var take = EffectiveApplicationCount(configured.Count, isPro);
        if (take == configured.Count) return configured;
        var effective = new List<T>(take);
        for (var i = 0; i < take; i++) effective.Add(configured[i]);
        return effective;
    }

    /// <summary>True when a new application/command may be added: free only below the effective 20-entry cap.</summary>
    public static bool CanAddApplication(int configuredApplicationCount, bool isPro) =>
        isPro || EffectiveApplicationCount(configuredApplicationCount, isPro) < FreeApplicationLimit;

    /// <summary>True for a free profile whose effective (usable) application count has reached the 20-application cap.</summary>
    public static bool IsApplicationLimitReached(int configuredApplicationCount, bool isPro) =>
        !isPro && EffectiveApplicationCount(configuredApplicationCount, isPro) >= FreeApplicationLimit;

    /// <summary>Short in-page note showing how many of the 20 free applications are used (and any locked saved entries).</summary>
    public static string ApplicationLimitSummary(int configuredApplicationCount, bool isPro)
    {
        var count = Math.Max(0, configuredApplicationCount);
        if (isPro) return "Pro: unlimited applications.";
        var effective = EffectiveApplicationCount(count, isPro);
        var locked = LockedApplicationCount(count, isPro);
        if (locked > 0)
            return "Free edition: " + effective + " of " + FreeApplicationLimit + " applications used; " + locked
                + (locked == 1 ? " saved entry is" : " saved entries are") + " available with Pro.";
        if (effective >= FreeApplicationLimit)
            return "Free limit reached: " + FreeApplicationLimit + " of " + FreeApplicationLimit + " applications. Pro unlocks unlimited applications.";
        return "Free edition: " + effective + " of " + FreeApplicationLimit + " applications used. Pro unlocks unlimited applications.";
    }

    /// <summary>Themed upsell dialog body shown when a free profile tries to add an application at the cap.</summary>
    public static string ApplicationLimitDialogMessage(int configuredApplicationCount)
    {
        var count = Math.Max(0, configuredApplicationCount);
        var effective = EffectiveApplicationCount(count, isPro: false);
        var locked = LockedApplicationCount(count, isPro: false);
        var message = "Free edition holds up to " + FreeApplicationLimit + " applications in Commands. You have " + effective + ".";
        if (locked > 0)
            message += " " + locked + (locked == 1 ? " saved entry is" : " saved entries are") + " available with Pro.";
        return message + " Pro unlocks unlimited applications. You can still edit or remove your existing commands, or restore the defaults.";
    }

    // ----- Activity history -----

    /// <summary>Normalizes a stored ProHistoryMode: only "Unlimited" (case-insensitive) is Unlimited; anything else is "20".</summary>
    public static string NormalizeProHistoryMode(string? mode) =>
        string.Equals((mode ?? string.Empty).Trim(), ProHistoryUnlimitedMode, StringComparison.OrdinalIgnoreCase)
            ? ProHistoryUnlimitedMode
            : ProHistoryRecentMode;

    public static bool IsUnlimitedProHistory(string? mode) => NormalizeProHistoryMode(mode) == ProHistoryUnlimitedMode;

    /// <summary>The combo label for a stored ProHistoryMode value (never throws; unknown modes show the default label).</summary>
    public static string ProHistoryModeOption(string? mode) =>
        IsUnlimitedProHistory(mode) ? ProHistoryUnlimitedOption : ProHistoryRecentOption;

    /// <summary>
    /// How many in-memory history entries are retained: 20 on free and in the default Pro mode; every entry up to the
    /// safety cap when a Pro user chose Unlimited. Free retention stays 20 so unlocking Pro never loses entries.
    /// </summary>
    public static int HistoryRetentionLimit(bool isPro, string? proHistoryMode) =>
        isPro && IsUnlimitedProHistory(proHistoryMode) ? ProHistoryUnlimitedSafetyCap : ProHistoryDefaultCount;

    /// <summary>
    /// How many of the in-memory history entries are visible: 2 on free (preview); on Pro, the 20 most recent by
    /// default, or every retained entry when the ProHistoryMode setting is Unlimited.
    /// </summary>
    public static int VisibleHistoryCount(int totalEntries, bool isPro, string? proHistoryMode = null)
    {
        if (totalEntries <= 0) return 0;
        if (!isPro) return Math.Min(totalEntries, FreeHistoryPreviewCount);
        if (IsUnlimitedProHistory(proHistoryMode)) return Math.Min(totalEntries, ProHistoryUnlimitedSafetyCap);
        return Math.Min(totalEntries, ProHistoryDefaultCount);
    }

    /// <summary>True when the free preview hides older entries; the in-card upsell note is shown only then.</summary>
    public static bool ShouldShowHistoryUpsell(int totalEntries, bool isPro) =>
        !isPro && totalEntries > FreeHistoryPreviewCount;

    /// <summary>The in-card upsell note shown above the free history preview when older entries exist.</summary>
    public static string HistoryPreviewNote(int totalEntries) =>
        "Free preview: showing the " + FreeHistoryPreviewCount + " most recent of " + Math.Max(totalEntries, 0)
        + ". Pro shows the " + ProHistoryDefaultCount + " most recent, or Unlimited in Settings.";

    // ----- System Detailed view previews -----

    /// <summary>Clamps a stored preview counter to its valid 0..2 range (missing/old settings load as 0).</summary>
    public static int NormalizeDetailedPreviewUses(int used) =>
        used <= 0 ? 0 : Math.Min(used, FreeDetailedSystemPreviewLimit);

    public static int RemainingDetailedPreviews(int used) =>
        FreeDetailedSystemPreviewLimit - NormalizeDetailedPreviewUses(used);

    /// <summary>True when Detailed may be shown now: always for Pro, otherwise while a free preview remains.</summary>
    public static bool CanViewDetailed(int used, bool isPro) =>
        isPro || NormalizeDetailedPreviewUses(used) < FreeDetailedSystemPreviewLimit;

    /// <summary>Counts one free Detailed view; never goes above the limit. Pro users do not consume previews.</summary>
    public static int NextDetailedPreviewUses(int used) =>
        NormalizeDetailedPreviewUses(NormalizeDetailedPreviewUses(used) + 1);

    /// <summary>True when a free user has spent all Detailed previews; System then opens (and falls back to) Basic.</summary>
    public static bool IsDetailedPreviewExhausted(int used, bool isPro) =>
        !isPro && NormalizeDetailedPreviewUses(used) >= FreeDetailedSystemPreviewLimit;

    /// <summary>Header state label for the System page. Free Detailed visits show which preview is on screen.</summary>
    public static string DetailedViewStateText(int used, bool isPro)
    {
        if (isPro) return "Detailed view";
        var normalized = NormalizeDetailedPreviewUses(used);
        return normalized > 0
            ? "Detailed view \u00B7 free preview " + normalized + " of " + FreeDetailedSystemPreviewLimit
            : "Detailed view";
    }

    /// <summary>Header state label for Basic. Once free previews are spent the label says so, so the gate is no surprise.</summary>
    public static string BasicViewStateText(int used, bool isPro)
    {
        if (isPro) return "Basic view";
        return IsDetailedPreviewExhausted(used, isPro) ? "Basic view \u00B7 free previews used" : "Basic view";
    }

    /// <summary>Themed upsell dialog body when a free user clicks Detailed after spending both previews.</summary>
    public static string DetailedGateMessage() =>
        "You've used both free Detailed view previews. Basic view stays free - Live overview, the CPU total graph and System specs. "
        + "Pro unlocks the full System dashboard: per-core CPU, processes, storage, GPU, disk, timers and quick actions.";
}
