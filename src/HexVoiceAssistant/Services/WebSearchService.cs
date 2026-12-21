using System.Diagnostics;

namespace HexVoiceAssistant;

/// <summary>Outcome of one web-search request: dry runs report success without opening a browser.</summary>
public sealed record WebSearchOutcome(bool Success, bool DryRun, string ProviderKey, string Message, string? Error = null);

/// <summary>
/// Opens the user's default browser at a fixed search URL for a <see cref="WebSearchCommand"/> (Google or
/// YouTube). No scraping, no network API, no LLM. The query is URI-escaped and passed as a ProcessStartInfo
/// argument (never interpolated into a shell string). Activity logs record only the provider (plus dryRun=true
/// for the E2E seam), never the query text. HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN=1 skips the browser launch and
/// still emits the normal notify/history plus a dry-run log. Launch is injectable for tests.
/// </summary>
public sealed class WebSearchService
{
    public const string GoogleBaseUrl = "https://www.google.com/search?q=";
    public const string YouTubeBaseUrl = "https://www.youtube.com/results?search_query=";

    private readonly Func<string, bool> _launch;
    private readonly bool _dryRun;
    private readonly Action<string> _logInfo;
    private readonly Action<string> _logWarn;
    private readonly Action<string> _notify;
    private readonly Action<string, bool, string?> _record;

    public WebSearchService(
        Action<string> notify,
        Action<string, bool, string?> record,
        Func<string, bool>? launch = null,
        bool? dryRun = null,
        Action<string>? logInfo = null,
        Action<string>? logWarn = null)
    {
        _notify = notify ?? throw new ArgumentNullException(nameof(notify));
        _record = record ?? throw new ArgumentNullException(nameof(record));
        _launch = launch ?? LaunchWithShell;
        _dryRun = dryRun ?? IsDryRunRequested();
        _logInfo = logInfo ?? AppLog.Info;
        _logWarn = logWarn ?? AppLog.Warn;
    }

    /// <summary>Existing E2E dry-run switch shared with the system-actions executor.</summary>
    public static bool IsDryRunRequested() => SystemCommandExecutor.IsDryRunRequested();

    public static string BuildUrl(WebSearchCommand command)
    {
        var encoded = Uri.EscapeDataString(command.Query);
        return command.Provider == WebSearchProvider.YouTube
            ? YouTubeBaseUrl + encoded
            : GoogleBaseUrl + encoded;
    }

    public WebSearchOutcome Execute(WebSearchCommand command)
    {
        if (command is null) throw new ArgumentNullException(nameof(command));
        var providerKey = command.Provider == WebSearchProvider.YouTube ? "youtube" : "google";
        var providerName = command.Provider == WebSearchProvider.YouTube ? "YouTube" : "Google";
        var notifyMessage = "Searching " + providerName + " for " + command.Query + "...";
        var historyResult = "Searching " + providerName + " for " + command.Query;

        if (_dryRun)
        {
            // Provider metadata only: the query (and the URL) is never written to the activity log.
            _logInfo("WEB_SEARCH provider=" + providerKey + " dryRun=true");
            _notify(notifyMessage);
            _record(historyResult, true, null);
            return new WebSearchOutcome(true, true, providerKey, notifyMessage);
        }

        var url = BuildUrl(command);
        bool opened = false;
        string? error = null;
        try { opened = _launch(url); }
        catch (Exception ex) { error = ex.GetType().Name + ": " + ex.Message; }
        if (!opened)
        {
            _logWarn("WEB_SEARCH_FAILED provider=" + providerKey);
            _notify("I couldn't open a web search.");
            _record("Couldn't open a web search", false, null);
            return new WebSearchOutcome(false, false, providerKey, "I couldn't open a web search.", error);
        }

        _logInfo("WEB_SEARCH provider=" + providerKey);
        _notify(notifyMessage);
        _record(historyResult, true, null);
        return new WebSearchOutcome(true, false, providerKey, notifyMessage);
    }

    private static bool LaunchWithShell(string url)
    {
        try
        {
            // Fixed base URL + URI-escaped query; UseShellExecute opens the user's default browser. No shell string.
            return Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }) is not null;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
