using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.40 free-tier limits (0.43: the application cap is 20, lowered from 50): 20 applications in Commands,
/// 2 visible history entries and 2 System Detailed previews. These tests pin the pure rules; the UI harness
/// pro_limits_run drives the real dialogs and persisted counter.
/// </summary>
public class FreeTierPolicyTests
{
    // ----- Commands: 20 applications (0.43; was 50) -----

    [Fact]
    public void ApplicationLimit_IsTwentyApplications()
    {
        Assert.Equal(20, FreeTierPolicy.FreeApplicationLimit);
        Assert.Equal("Application limit reached", FreeTierPolicy.ApplicationLimitTitle);
        Assert.Equal("See Pro", FreeTierPolicy.SeeProText);
        Assert.Equal("Not now", FreeTierPolicy.NotNowText);
    }

    [Fact]
    public void CanAddApplication_Free_AllowsBelowLimit_BlocksAtAndAbove()
    {
        Assert.True(FreeTierPolicy.CanAddApplication(0, isPro: false));
        Assert.True(FreeTierPolicy.CanAddApplication(9, isPro: false));
        Assert.True(FreeTierPolicy.CanAddApplication(19, isPro: false));
        Assert.False(FreeTierPolicy.CanAddApplication(20, isPro: false));
        Assert.False(FreeTierPolicy.CanAddApplication(21, isPro: false));
        Assert.False(FreeTierPolicy.CanAddApplication(50, isPro: false));
        Assert.False(FreeTierPolicy.CanAddApplication(500, isPro: false));
    }

    [Fact]
    public void CanAddApplication_Pro_IsAlwaysAllowed()
    {
        Assert.True(FreeTierPolicy.CanAddApplication(0, isPro: true));
        Assert.True(FreeTierPolicy.CanAddApplication(19, isPro: true));
        Assert.True(FreeTierPolicy.CanAddApplication(20, isPro: true));
        Assert.True(FreeTierPolicy.CanAddApplication(21, isPro: true));
        Assert.True(FreeTierPolicy.CanAddApplication(50, isPro: true));
        Assert.True(FreeTierPolicy.CanAddApplication(1000, isPro: true));
    }

    [Fact]
    public void IsApplicationLimitReached_FreeOnly_AtOrAboveTwenty()
    {
        Assert.False(FreeTierPolicy.IsApplicationLimitReached(0, isPro: false));
        Assert.False(FreeTierPolicy.IsApplicationLimitReached(19, isPro: false));
        Assert.True(FreeTierPolicy.IsApplicationLimitReached(20, isPro: false));
        Assert.True(FreeTierPolicy.IsApplicationLimitReached(21, isPro: false));
        Assert.True(FreeTierPolicy.IsApplicationLimitReached(50, isPro: false));
        Assert.False(FreeTierPolicy.IsApplicationLimitReached(20, isPro: true));
        Assert.False(FreeTierPolicy.IsApplicationLimitReached(50, isPro: true));
    }

    [Fact]
    public void EffectiveApplicationCount_Free_CapsAtTwenty_ProSeesEveryEntry()
    {
        Assert.Equal(0, FreeTierPolicy.EffectiveApplicationCount(0, isPro: false));
        Assert.Equal(19, FreeTierPolicy.EffectiveApplicationCount(19, isPro: false));
        Assert.Equal(20, FreeTierPolicy.EffectiveApplicationCount(20, isPro: false));
        Assert.Equal(20, FreeTierPolicy.EffectiveApplicationCount(21, isPro: false));
        Assert.Equal(20, FreeTierPolicy.EffectiveApplicationCount(25, isPro: false));
        Assert.Equal(20, FreeTierPolicy.EffectiveApplicationCount(55, isPro: false));
        Assert.Equal(0, FreeTierPolicy.EffectiveApplicationCount(-7, isPro: false));
        Assert.Equal(25, FreeTierPolicy.EffectiveApplicationCount(25, isPro: true));
        Assert.Equal(55, FreeTierPolicy.EffectiveApplicationCount(55, isPro: true));
        Assert.Equal(5, FreeTierPolicy.LockedApplicationCount(25, isPro: false));
        Assert.Equal(35, FreeTierPolicy.LockedApplicationCount(55, isPro: false));
        Assert.Equal(0, FreeTierPolicy.LockedApplicationCount(20, isPro: false));
        Assert.Equal(0, FreeTierPolicy.LockedApplicationCount(55, isPro: true));
        Assert.Equal(0, FreeTierPolicy.LockedApplicationCount(0, isPro: false));
    }

    [Fact]
    public void EffectiveApplications_Free_TakesTheFirstTwentyInFileOrder_ProTakesAll()
    {
        var configured = Enumerable.Range(1, 25)
            .Select(i => "App " + i.ToString("D2", System.Globalization.CultureInfo.InvariantCulture))
            .ToArray();

        var free = FreeTierPolicy.EffectiveApplications(configured, isPro: false);

        Assert.Equal(20, free.Count);
        Assert.Equal("App 01", free[0]);
        Assert.Equal("App 20", free[19]);
        Assert.DoesNotContain("App 21", free);
        Assert.DoesNotContain("App 25", free);

        var pro = FreeTierPolicy.EffectiveApplications(configured, isPro: true);
        Assert.Equal(25, pro.Count);
        Assert.Equal("App 25", pro[24]);
        Assert.Equal(configured, pro);
    }

    [Fact]
    public void EffectiveApplications_AtOrBelowTheCap_ReturnsEveryEntry()
    {
        var twenty = Enumerable.Range(1, 20).ToArray();
        var free = FreeTierPolicy.EffectiveApplications(twenty, isPro: false);
        Assert.Equal(20, free.Count);
        Assert.Equal(twenty, free);
        Assert.Empty(FreeTierPolicy.EffectiveApplications(Array.Empty<int>(), isPro: false));
    }

    [Fact]
    public void OverLimitProfile_Free_SeesOnlyTwenty_UsesTwenty_AndCannotAdd()
    {
        // 0.44: no grandfathering. A pre-existing or hand-edited 25- (or 55-) application file keeps all its entries
        // on disk, but free counts and uses only the first 20, so the cap is reached and Add stays blocked.
        Assert.True(FreeTierPolicy.IsApplicationLimitReached(25, isPro: false));
        Assert.True(FreeTierPolicy.IsApplicationLimitReached(55, isPro: false));
        Assert.False(FreeTierPolicy.CanAddApplication(25, isPro: false));
        Assert.False(FreeTierPolicy.CanAddApplication(55, isPro: false));
        Assert.True(FreeTierPolicy.CanAddApplication(25, isPro: true));
        Assert.False(FreeTierPolicy.IsApplicationLimitReached(55, isPro: true));

        var summary25 = FreeTierPolicy.ApplicationLimitSummary(25, isPro: false);
        Assert.Equal("Free edition: 20 of 20 applications used; 5 saved entries are available with Pro.", summary25);
        Assert.DoesNotContain("above the 20 limit", summary25);
        var summary55 = FreeTierPolicy.ApplicationLimitSummary(55, isPro: false);
        Assert.Equal("Free edition: 20 of 20 applications used; 35 saved entries are available with Pro.", summary55);
        Assert.DoesNotContain("above the 20 limit", summary55);
        Assert.Equal("Free edition: 20 of 20 applications used; 1 saved entry is available with Pro.", FreeTierPolicy.ApplicationLimitSummary(21, isPro: false));
    }

    [Fact]
    public void ApplicationLimitSummary_ShowsUsedCount_AtLimitAndForPro()
    {
        Assert.Equal("Free edition: 0 of 20 applications used. Pro unlocks unlimited applications.", FreeTierPolicy.ApplicationLimitSummary(0, isPro: false));
        Assert.Equal("Free edition: 19 of 20 applications used. Pro unlocks unlimited applications.", FreeTierPolicy.ApplicationLimitSummary(19, isPro: false));
        Assert.Equal("Free limit reached: 20 of 20 applications. Pro unlocks unlimited applications.", FreeTierPolicy.ApplicationLimitSummary(20, isPro: false));
        Assert.Equal("Pro: unlimited applications.", FreeTierPolicy.ApplicationLimitSummary(20, isPro: true));
        Assert.Equal("Pro: unlimited applications.", FreeTierPolicy.ApplicationLimitSummary(250, isPro: true));
    }

    [Fact]
    public void ApplicationLimitDialog_IsClearAtTheCapAndOverTheCap_AndKeepsEditRemoveRestore()
    {
        var atCap = FreeTierPolicy.ApplicationLimitDialogMessage(20);
        Assert.Contains("up to 20 applications", atCap);
        Assert.Contains("You have 20", atCap);
        Assert.Contains("Pro unlocks unlimited applications", atCap);
        Assert.Contains("edit or remove", atCap);
        Assert.Contains("restore the defaults", atCap);
        // An over-limit (hand-edited / saved-with-Pro) profile is told its usable count and that its extra saved
        // entries unlock with Pro; the dialog never suggests data loss (and never claims the user has 55 usable).
        var over = FreeTierPolicy.ApplicationLimitDialogMessage(55);
        Assert.Contains("You have 20.", over);
        Assert.Contains("35 saved entries are available with Pro.", over);
        Assert.DoesNotContain("You have 55", over);
        Assert.DoesNotContain("delete", over, StringComparison.OrdinalIgnoreCase);
        var oneOver = FreeTierPolicy.ApplicationLimitDialogMessage(21);
        Assert.Contains("You have 20.", oneOver);
        Assert.Contains("1 saved entry is available with Pro.", oneOver);
    }

    // ----- Activity history: 2 most recent on free; Pro = 20 recent (default) or Unlimited -----

    [Fact]
    public void History_Free_ShowsOnlyTheTwoMostRecent_InEveryMode()
    {
        foreach (var mode in new[] { null, "", "20", "Unlimited", "garbage" })
        {
            Assert.Equal(0, FreeTierPolicy.VisibleHistoryCount(0, isPro: false, mode));
            Assert.Equal(1, FreeTierPolicy.VisibleHistoryCount(1, isPro: false, mode));
            Assert.Equal(2, FreeTierPolicy.VisibleHistoryCount(2, isPro: false, mode));
            Assert.Equal(2, FreeTierPolicy.VisibleHistoryCount(3, isPro: false, mode));
            Assert.Equal(2, FreeTierPolicy.VisibleHistoryCount(20, isPro: false, mode));
            Assert.Equal(2, FreeTierPolicy.VisibleHistoryCount(200, isPro: false, mode));
        }
    }

    [Fact]
    public void History_Pro_DefaultsToTheTwentyMostRecent()
    {
        Assert.Equal(0, FreeTierPolicy.VisibleHistoryCount(0, isPro: true));
        Assert.Equal(3, FreeTierPolicy.VisibleHistoryCount(3, isPro: true));
        Assert.Equal(20, FreeTierPolicy.VisibleHistoryCount(20, isPro: true));
        Assert.Equal(20, FreeTierPolicy.VisibleHistoryCount(21, isPro: true));
        Assert.Equal(20, FreeTierPolicy.VisibleHistoryCount(200, isPro: true));
        Assert.Equal(20, FreeTierPolicy.VisibleHistoryCount(200, isPro: true, "20"));
        Assert.Equal(20, FreeTierPolicy.VisibleHistoryCount(200, isPro: true, "garbage"));
    }

    [Fact]
    public void History_Pro_Unlimited_ShowsEveryRetainedEntry()
    {
        Assert.Equal(0, FreeTierPolicy.VisibleHistoryCount(0, isPro: true, "Unlimited"));
        Assert.Equal(3, FreeTierPolicy.VisibleHistoryCount(3, isPro: true, "Unlimited"));
        Assert.Equal(21, FreeTierPolicy.VisibleHistoryCount(21, isPro: true, "Unlimited"));
        Assert.Equal(200, FreeTierPolicy.VisibleHistoryCount(200, isPro: true, "Unlimited"));
        Assert.Equal(5000, FreeTierPolicy.VisibleHistoryCount(5000, isPro: true, "Unlimited"));
        // Never exposes more than the safety cap even if a caller hands in a bigger list.
        Assert.Equal(FreeTierPolicy.ProHistoryUnlimitedSafetyCap, FreeTierPolicy.VisibleHistoryCount(9999, isPro: true, "Unlimited"));
    }

    [Fact]
    public void ProHistoryMode_NormalizesOnlyUnlimited_AndDefaultsToTwenty()
    {
        Assert.Equal("20", FreeTierPolicy.ProHistoryRecentMode);
        Assert.Equal("Unlimited", FreeTierPolicy.ProHistoryUnlimitedMode);
        Assert.Equal("20", FreeTierPolicy.NormalizeProHistoryMode(null));
        Assert.Equal("20", FreeTierPolicy.NormalizeProHistoryMode(""));
        Assert.Equal("20", FreeTierPolicy.NormalizeProHistoryMode("20"));
        Assert.Equal("20", FreeTierPolicy.NormalizeProHistoryMode(" 20 "));
        Assert.Equal("20", FreeTierPolicy.NormalizeProHistoryMode("Unlimited-ish"));
        Assert.Equal("20", FreeTierPolicy.NormalizeProHistoryMode("true"));
        Assert.Equal("Unlimited", FreeTierPolicy.NormalizeProHistoryMode("Unlimited"));
        Assert.Equal("Unlimited", FreeTierPolicy.NormalizeProHistoryMode(" unlimited "));
        Assert.Equal("Unlimited", FreeTierPolicy.NormalizeProHistoryMode("UNLIMITED"));
        Assert.True(FreeTierPolicy.IsUnlimitedProHistory("unlimited"));
        Assert.False(FreeTierPolicy.IsUnlimitedProHistory("20"));
        Assert.Equal("20 recent commands", FreeTierPolicy.ProHistoryModeOption("20"));
        Assert.Equal("20 recent commands", FreeTierPolicy.ProHistoryModeOption("nonsense"));
        Assert.Equal("Unlimited", FreeTierPolicy.ProHistoryModeOption("unlimited"));
    }

    [Fact]
    public void HistoryRetention_FreeAndDefaultProKeepTwenty_UnlimitedKeepsUpToTheSafetyCap()
    {
        Assert.Equal(20, FreeTierPolicy.HistoryRetentionLimit(isPro: false, "20"));
        Assert.Equal(20, FreeTierPolicy.HistoryRetentionLimit(isPro: false, "Unlimited"));
        Assert.Equal(20, FreeTierPolicy.HistoryRetentionLimit(isPro: true, "20"));
        Assert.Equal(20, FreeTierPolicy.HistoryRetentionLimit(isPro: true, null));
        Assert.Equal(5000, FreeTierPolicy.HistoryRetentionLimit(isPro: true, "Unlimited"));
        Assert.Equal(5000, FreeTierPolicy.ProHistoryUnlimitedSafetyCap);
        Assert.InRange(FreeTierPolicy.ProHistoryUnlimitedSafetyCap, 20, 100000);
    }

    [Fact]
    public void History_NeverShowsMoreEntriesThanExist_AndTheTwentyKeptInMemoryAreNotTouched()
    {
        for (var total = 0; total <= 20; total++)
        {
            Assert.InRange(FreeTierPolicy.VisibleHistoryCount(total, isPro: false), 0, total);
            Assert.InRange(FreeTierPolicy.VisibleHistoryCount(total, isPro: true), 0, total);
        }
        // Simulated in-memory list: presenting 2 entries for free then 20 for Pro never removes any of the 20.
        var stored = Enumerable.Range(1, 20).ToList();
        var freeView = stored.Take(FreeTierPolicy.VisibleHistoryCount(stored.Count, isPro: false)).ToList();
        var proView = stored.Take(FreeTierPolicy.VisibleHistoryCount(stored.Count, isPro: true)).ToList();
        Assert.Equal(2, freeView.Count);
        Assert.Equal(20, proView.Count);
        Assert.Equal(Enumerable.Range(1, 20), stored);
        Assert.Equal(freeView, proView.Take(2));
    }

    [Fact]
    public void History_Unlimited_KeepsEntriesBeyondTwenty_VisibleOnlyOnProUnlimited()
    {
        var stored = Enumerable.Range(1, 30).Reverse().ToList(); // newest first: index 0 is 30, index 29 is 1
        var freeView = stored.Take(FreeTierPolicy.VisibleHistoryCount(stored.Count, isPro: false, "Unlimited")).ToList();
        var proDefaultView = stored.Take(FreeTierPolicy.VisibleHistoryCount(stored.Count, isPro: true, "20")).ToList();
        var proUnlimitedView = stored.Take(FreeTierPolicy.VisibleHistoryCount(stored.Count, isPro: true, "Unlimited")).ToList();
        Assert.Equal(new[] { 30, 29 }, freeView);
        Assert.Equal(20, proDefaultView.Count);
        Assert.Equal(30, proDefaultView[0]);
        Assert.Equal(11, proDefaultView[19]);
        Assert.Equal(30, proUnlimitedView.Count);
        Assert.Equal(1, proUnlimitedView[29]);
        Assert.Equal(stored, proUnlimitedView);
        Assert.Equal(proDefaultView, proUnlimitedView.Take(20));
    }

    [Fact]
    public void HistoryUpsell_OnlyWhenFreeAndOlderEntriesExist()
    {
        Assert.False(FreeTierPolicy.ShouldShowHistoryUpsell(0, isPro: false));
        Assert.False(FreeTierPolicy.ShouldShowHistoryUpsell(1, isPro: false));
        Assert.False(FreeTierPolicy.ShouldShowHistoryUpsell(2, isPro: false));
        Assert.True(FreeTierPolicy.ShouldShowHistoryUpsell(3, isPro: false));
        Assert.True(FreeTierPolicy.ShouldShowHistoryUpsell(20, isPro: false));
        Assert.False(FreeTierPolicy.ShouldShowHistoryUpsell(3, isPro: true));
        Assert.False(FreeTierPolicy.ShouldShowHistoryUpsell(20, isPro: true));
        Assert.False(FreeTierPolicy.ShouldShowHistoryUpsell(30, isPro: true));
    }

    [Fact]
    public void HistoryPreviewNote_NamesTheCountAndTheProOffer()
    {
        Assert.Equal("Free preview: showing the 2 most recent of 3. Pro shows the 20 most recent, or Unlimited in Settings.", FreeTierPolicy.HistoryPreviewNote(3));
        Assert.Equal("Free preview: showing the 2 most recent of 20. Pro shows the 20 most recent, or Unlimited in Settings.", FreeTierPolicy.HistoryPreviewNote(20));
        Assert.Equal(2, FreeTierPolicy.FreeHistoryPreviewCount);
        Assert.Equal(20, FreeTierPolicy.ProHistoryDefaultCount);
    }

    // ----- System Detailed view: 2 free previews, then Basic + gate; Pro unlimited -----

    [Fact]
    public void DetailedPreview_UsageCounter_NormalizesToZeroThroughTwo()
    {
        Assert.Equal(2, FreeTierPolicy.FreeDetailedSystemPreviewLimit);
        Assert.Equal(0, FreeTierPolicy.NormalizeDetailedPreviewUses(-100));
        Assert.Equal(0, FreeTierPolicy.NormalizeDetailedPreviewUses(-1));
        Assert.Equal(0, FreeTierPolicy.NormalizeDetailedPreviewUses(0));
        Assert.Equal(1, FreeTierPolicy.NormalizeDetailedPreviewUses(1));
        Assert.Equal(2, FreeTierPolicy.NormalizeDetailedPreviewUses(2));
        Assert.Equal(2, FreeTierPolicy.NormalizeDetailedPreviewUses(3));
        Assert.Equal(2, FreeTierPolicy.NormalizeDetailedPreviewUses(999));
    }

    [Fact]
    public void DetailedPreview_FreeGetsTwoViews_ThenCanViewIsFalse()
    {
        Assert.True(FreeTierPolicy.CanViewDetailed(0, isPro: false));
        Assert.True(FreeTierPolicy.CanViewDetailed(1, isPro: false));
        Assert.False(FreeTierPolicy.CanViewDetailed(2, isPro: false));
        Assert.False(FreeTierPolicy.CanViewDetailed(3, isPro: false));
        Assert.Equal(2, FreeTierPolicy.RemainingDetailedPreviews(0));
        Assert.Equal(1, FreeTierPolicy.RemainingDetailedPreviews(1));
        Assert.Equal(0, FreeTierPolicy.RemainingDetailedPreviews(2));
        Assert.Equal(0, FreeTierPolicy.RemainingDetailedPreviews(9));
        Assert.False(FreeTierPolicy.IsDetailedPreviewExhausted(0, isPro: false));
        Assert.False(FreeTierPolicy.IsDetailedPreviewExhausted(1, isPro: false));
        Assert.True(FreeTierPolicy.IsDetailedPreviewExhausted(2, isPro: false));
        Assert.True(FreeTierPolicy.IsDetailedPreviewExhausted(7, isPro: false));
    }

    [Fact]
    public void DetailedPreview_NextUse_CountsUpOnceAndNeverExceedsTheLimit()
    {
        Assert.Equal(1, FreeTierPolicy.NextDetailedPreviewUses(0));
        Assert.Equal(2, FreeTierPolicy.NextDetailedPreviewUses(1));
        Assert.Equal(2, FreeTierPolicy.NextDetailedPreviewUses(2));
        Assert.Equal(2, FreeTierPolicy.NextDetailedPreviewUses(99));
        // A negative stored value behaves like a fresh profile.
        Assert.Equal(1, FreeTierPolicy.NextDetailedPreviewUses(-5));
    }

    [Fact]
    public void DetailedPreview_Pro_IsUnlimited_EvenAfterFreePreviewsWereUsed()
    {
        Assert.True(FreeTierPolicy.CanViewDetailed(0, isPro: true));
        Assert.True(FreeTierPolicy.CanViewDetailed(1, isPro: true));
        Assert.True(FreeTierPolicy.CanViewDetailed(2, isPro: true));
        Assert.True(FreeTierPolicy.CanViewDetailed(7, isPro: true));
        Assert.False(FreeTierPolicy.IsDetailedPreviewExhausted(2, isPro: true));
        Assert.False(FreeTierPolicy.IsDetailedPreviewExhausted(7, isPro: true));
    }

    [Fact]
    public void DetailedPreview_FullFreeThenProFlow_LeavesTheCounterFrozenForPro()
    {
        // Free visit 1
        Assert.True(FreeTierPolicy.CanViewDetailed(0, isPro: false));
        var afterFirst = FreeTierPolicy.NextDetailedPreviewUses(0);
        Assert.Equal(1, afterFirst);
        Assert.True(FreeTierPolicy.CanViewDetailed(afterFirst, isPro: false));
        // Free visit 2 (the last one)
        var afterSecond = FreeTierPolicy.NextDetailedPreviewUses(afterFirst);
        Assert.Equal(2, afterSecond);
        Assert.True(FreeTierPolicy.IsDetailedPreviewExhausted(afterSecond, isPro: false));
        Assert.False(FreeTierPolicy.CanViewDetailed(afterSecond, isPro: false));
        // Upgrading to Pro unlocks Detailed without spending or resetting the counter.
        Assert.True(FreeTierPolicy.CanViewDetailed(afterSecond, isPro: true));
        Assert.Equal(2, afterSecond);
        Assert.False(FreeTierPolicy.IsDetailedPreviewExhausted(afterSecond, isPro: true));
    }

    [Fact]
    public void DetailedViewStateLabel_ShowsWhichFreePreviewIsOnScreen_AndPlainDetailedForPro()
    {
        Assert.Equal("Detailed view \u00B7 free preview 1 of 2", FreeTierPolicy.DetailedViewStateText(1, isPro: false));
        Assert.Equal("Detailed view \u00B7 free preview 2 of 2", FreeTierPolicy.DetailedViewStateText(2, isPro: false));
        Assert.Equal("Detailed view", FreeTierPolicy.DetailedViewStateText(0, isPro: false));
        Assert.Equal("Detailed view", FreeTierPolicy.DetailedViewStateText(1, isPro: true));
        Assert.Equal("Detailed view", FreeTierPolicy.DetailedViewStateText(2, isPro: true));
        Assert.DoesNotContain("free preview", FreeTierPolicy.DetailedViewStateText(2, isPro: true));
    }

    [Fact]
    public void BasicViewStateLabel_SaysWhenTheFreePreviewsAreUsed_AndPlainBasicForPro()
    {
        Assert.Equal("Basic view", FreeTierPolicy.BasicViewStateText(0, isPro: false));
        Assert.Equal("Basic view", FreeTierPolicy.BasicViewStateText(1, isPro: false));
        Assert.Equal("Basic view \u00B7 free previews used", FreeTierPolicy.BasicViewStateText(2, isPro: false));
        Assert.Equal("Basic view \u00B7 free previews used", FreeTierPolicy.BasicViewStateText(9, isPro: false));
        Assert.Equal("Basic view", FreeTierPolicy.BasicViewStateText(2, isPro: true));
    }

    [Fact]
    public void DetailedGate_ExplainsTheLimit_KeepsBasicFree_AndOffersProWithoutThreats()
    {
        Assert.Equal("Detailed view is a Pro feature", FreeTierPolicy.DetailedGateTitle);
        var message = FreeTierPolicy.DetailedGateMessage();
        Assert.Contains("both free Detailed view previews", message);
        Assert.Contains("Basic view stays free", message);
        Assert.Contains("Live overview", message);
        Assert.Contains("CPU total graph", message);
        Assert.Contains("System specs", message);
        Assert.Contains("Pro unlocks", message);
        Assert.Contains("per-core CPU", message);
        Assert.Contains("processes", message);
        Assert.Contains("storage", message);
        Assert.Contains("timers", message);
        Assert.Contains("quick actions", message);
        Assert.DoesNotContain("delete", message, StringComparison.OrdinalIgnoreCase);
    }
}
