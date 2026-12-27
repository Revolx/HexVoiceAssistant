namespace HexVoiceAssistant;

/// <summary>
/// 0.55: pure fallback choice for a failed page switch (see MainForm.ShowPage / RecoverFromPageSwitchFailure). Kept
/// separate so the "where do we go when Commands could not be shown?" decision is unit tested without a live window.
/// </summary>
internal static class PageSwitchRecovery
{
    /// <summary>
    /// Returns the page to show after <paramref name="failedPage"/> could not be shown, or null when the failed switch
    /// never replaced the current page (a prepare-phase failure leaves the previous page untouched on screen). Once the
    /// swap started, prefers the page that was on screen before the click, then Home (or <paramref name="defaultPage"/>),
    /// then any usable page other than the failed one. Returns null when no usable fallback exists.
    /// </summary>
    public static string? ChooseFallback(
        bool swapStarted,
        string failedPage,
        string previousPage,
        IReadOnlyCollection<string> availablePages,
        string defaultPage = "Home")
    {
        if (!swapStarted) return null;
        if (!string.Equals(previousPage, failedPage, StringComparison.Ordinal) && availablePages.Contains(previousPage))
            return previousPage;
        if (availablePages.Contains(defaultPage)) return defaultPage;
        // Ordered fallback: deterministic order comes from the caller's collection (dictionary insertion order).
        foreach (var page in availablePages)
        {
            if (!string.Equals(page, failedPage, StringComparison.Ordinal)) return page;
        }
        return null;
    }
}
