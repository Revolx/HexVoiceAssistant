using Xunit;

namespace HexVoiceAssistant.Tests.Ui;

/// <summary>
/// 0.55: pure fallback choice for a failed page switch (a Commands glitch must return to the previous page / Home
/// instead of leaving the page host blank or hidden).
/// </summary>
public sealed class PageSwitchRecoveryTests
{
    private static readonly string[] AllPages = { "Home", "System", "Hands-free", "Appearance", "Commands", "Snippets", "Pro", "Updates", "Support", "Settings" };

    [Fact]
    public void PreparePhaseFailure_LeavesTheCurrentPageAlone()
    {
        // Nothing was swapped yet: the previous page is still fully visible, so no recovery switch is needed.
        Assert.Null(PageSwitchRecovery.ChooseFallback(swapStarted: false, "Commands", "Home", AllPages));
        Assert.Null(PageSwitchRecovery.ChooseFallback(swapStarted: false, "Commands", "Commands", AllPages));
    }

    [Fact]
    public void AfterTheSwap_ReturnsToThePageThatWasOnScreenBeforeTheClick()
    {
        Assert.Equal("Home", PageSwitchRecovery.ChooseFallback(true, "Commands", "Home", AllPages));
        Assert.Equal("System", PageSwitchRecovery.ChooseFallback(true, "Commands", "System", AllPages));
        Assert.Equal("Pro", PageSwitchRecovery.ChooseFallback(true, "Settings", "Pro", AllPages));
    }

    [Fact]
    public void WhenThePreviousPageIsTheFailedOne_OrIsGone_UsesHome()
    {
        Assert.Equal("Home", PageSwitchRecovery.ChooseFallback(true, "Commands", "Commands", AllPages));
        Assert.Equal("Home", PageSwitchRecovery.ChooseFallback(true, "Commands", "Removed", AllPages));
        Assert.Equal("Home", PageSwitchRecovery.ChooseFallback(true, "Commands", "", AllPages));
    }

    [Fact]
    public void WhenHomeIsUnavailable_PicksAnotherUsablePage_AndNullWhenNothingIsUsable()
    {
        var withoutHome = new[] { "Commands", "Settings", "Support" };
        Assert.Equal("Settings", PageSwitchRecovery.ChooseFallback(true, "Commands", "Commands", withoutHome));
        Assert.Equal("Commands", PageSwitchRecovery.ChooseFallback(true, "Settings", "Settings", withoutHome));
        Assert.Null(PageSwitchRecovery.ChooseFallback(true, "Commands", "Commands", new[] { "Commands" }));
        Assert.Null(PageSwitchRecovery.ChooseFallback(true, "Commands", "Home", Array.Empty<string>()));
    }

    [Fact]
    public void CustomDefaultPage_IsUsedWhenHomeIsNotUsable()
    {
        Assert.Equal("Settings", PageSwitchRecovery.ChooseFallback(true, "Commands", "Commands", new[] { "Commands", "Settings" }, defaultPage: "Settings"));
    }
}
