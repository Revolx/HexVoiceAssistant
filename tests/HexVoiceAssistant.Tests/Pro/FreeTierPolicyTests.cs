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
    public void GrandfatheredProfile_WithMoreThanTwenty_KeepsEntries_ButCannotAdd()
    {
        // Reading a pre-existing 25- (or 55-) application file is never blocked or trimmed by the policy; only Add is.
        Assert.True(FreeTierPolicy.IsApplicationLimitReached(25, isPro: false));
        Assert.False(FreeTierPolicy.CanAddApplication(25, isPro: false));
        Assert.True(FreeTierPolicy.CanAddApplication(25, isPro: true));
        var summary = FreeTierPolicy.ApplicationLimitSummary(25, isPro: false);
        Assert.Contains("25 applications", summary);
        Assert.Contains("above the 20 limit", summary);
        Assert.Contains("Pro unlocks unlimited applications", summary);
        // A profile created under the old 50-app cap is grandfathered the same way.
        Assert.True(FreeTierPolicy.IsApplicationLimitReached(55, isPro: false));
        Assert.Contains("above the 20 limit", FreeTierPolicy.ApplicationLimitSummary(55, isPro: false));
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
    public void ApplicationLimitDialog_IsClearAtTheCapAndWhenGrandfathered_AndKeepsEditRemoveRestore()
    {
        var atCap = FreeTierPolicy.ApplicationLimitDialogMessage(20);
        Assert.Contains("up to 20 applications", atCap);
        Assert.Contains("You have 20", atCap);
        Assert.Contains("Pro unlocks unlimited applications", atCap);
        Assert.Contains("edit or remove", atCap);
        Assert.Contains("restore the defaults", atCap);
        // A grandfathered profile is told its actual (higher) count; the dialog never suggests data loss.
        var grandfathered = FreeTierPolicy.ApplicationLimitDialogMessage(55);
        Assert.Contains("You have 55", grandfathered);
        Assert.DoesNotContain("delete", grandfathered, StringComparison.OrdinalIgnoreCase);
    }

    // ----- Activity history: 2 most recent on free, up to 5 on Pro -----

    [Fact]
    public void History_Free_ShowsOnlyTheTwoMostRecent()
    {
        Assert.Equal(0, FreeTierPolicy.VisibleHistoryCount(0, isPro: false));
        Assert.Equal(1, FreeTierPolicy.VisibleHistoryCount(1, isPro: false));
        Assert.Equal(2, FreeTierPolicy.VisibleHistoryCount(2, isPro: false));
        Assert.Equal(2, FreeTierPolicy.VisibleHistoryCount(3, isPro: false));
        Assert.Equal(2, FreeTierPolicy.VisibleHistoryCount(20, isPro: false));
        Assert.Equal(2, FreeTierPolicy.VisibleHistoryCount(200, isPro: false));
    }

    [Fact]
    public void History_Pro_ShowsUpToTheExistingFiveEntries()
    {
        Assert.Equal(0, FreeTierPolicy.VisibleHistoryCount(0, isPro: true));
        Assert.Equal(3, FreeTierPolicy.VisibleHistoryCount(3, isPro: true));
        Assert.Equal(5, FreeTierPolicy.VisibleHistoryCount(5, isPro: true));
        Assert.Equal(5, FreeTierPolicy.VisibleHistoryCount(6, isPro: true));
        Assert.Equal(5, FreeTierPolicy.VisibleHistoryCount(20, isPro: true));
        Assert.Equal(5, FreeTierPolicy.VisibleHistoryCount(200, isPro: true));
    }

    [Fact]
    public void History_NeverShowsMoreEntriesThanExist_AndTheTwentyKeptInMemoryAreNotTouched()
    {
        for (var total = 0; total <= 20; total++)
        {
            Assert.InRange(FreeTierPolicy.VisibleHistoryCount(total, isPro: false), 0, total);
            Assert.InRange(FreeTierPolicy.VisibleHistoryCount(total, isPro: true), 0, total);
        }
        // Simulated in-memory list: presenting 2 entries for free then 5 for Pro never removes any of the 20.
        var stored = Enumerable.Range(1, 20).ToList();
        var freeView = stored.Take(FreeTierPolicy.VisibleHistoryCount(stored.Count, isPro: false)).ToList();
        var proView = stored.Take(FreeTierPolicy.VisibleHistoryCount(stored.Count, isPro: true)).ToList();
        Assert.Equal(2, freeView.Count);
        Assert.Equal(5, proView.Count);
        Assert.Equal(Enumerable.Range(1, 20), stored);
        Assert.Equal(freeView, proView.Take(2));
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
    }

    [Fact]
    public void HistoryPreviewNote_NamesTheCountAndTheProOffer()
    {
        Assert.Equal("Free preview: showing the 2 most recent of 3. Pro unlocks your full history.", FreeTierPolicy.HistoryPreviewNote(3));
        Assert.Equal("Free preview: showing the 2 most recent of 20. Pro unlocks your full history.", FreeTierPolicy.HistoryPreviewNote(20));
        Assert.Equal(2, FreeTierPolicy.FreeHistoryPreviewCount);
        Assert.Equal(5, FreeTierPolicy.ProHistoryVisibleCount);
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
