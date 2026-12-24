using System.Diagnostics;

namespace HexVoiceAssistant;

/// <summary>Outcome of one Spotify text-search request: dry runs report success without opening the URI.</summary>
public sealed record SpotifySearchOutcome(bool Success, bool DryRun, string Message, string? Error = null);

/// <summary>
/// Opens Spotify's desktop search via the fixed <c>spotify:search:&lt;URI-escaped query&gt;</c> URI. Windows hands
/// the URI to the registered Spotify app, which launches/focuses it and shows the results. This is SEARCH ONLY:
/// Spotify's desktop URI cannot select or auto-play an arbitrary text-search result, so Hex does not claim it does -
/// the user picks a result in Spotify. The query is URI-escaped and never written to the activity log (metadata
/// only: SPOTIFY_SEARCH / SPOTIFY_SEARCH dryRun=true / SPOTIFY_SEARCH_FAILED); the in-memory history keeps the
/// request. Dry run: HEXVOICE_E2E_SPOTIFY_SEARCH_DRY_RUN=1, or the existing HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN /
/// HEXVOICE_E2E_OPEN_URL_DRY_RUN seams, so harnesses never launch real Spotify. Launch is injectable for tests.
/// </summary>
public sealed class SpotifySearchService
{
    public const string SearchUriPrefix = "spotify:search:";
    public const string DryRunVariable = "HEXVOICE_E2E_SPOTIFY_SEARCH_DRY_RUN";
    /// <summary>In-memory history detail: honest that this opens search results, not playback.</summary>
    public const string SearchOnlyDetail = "search only — pick a result in Spotify";

    private readonly Func<string, bool> _launch;
    private readonly bool _dryRun;
    private readonly Action<string> _logInfo;
    private readonly Action<string> _logWarn;
    private readonly Action<string> _notify;
    private readonly Action<string, bool, string?> _record;

    public SpotifySearchService(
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

    /// <summary>Dry run when the dedicated Spotify seam or either existing URL/system-action dry-run seam is on.</summary>
    public static bool IsDryRunRequested() =>
        IsSet(DryRunVariable) || SystemCommandExecutor.IsDryRunRequested() || IsSet(SystemSpecsLinks.OpenUrlDryRunEnv);

    private static bool IsSet(string name) =>
        string.Equals(Environment.GetEnvironmentVariable(name), "1", StringComparison.Ordinal);

    /// <summary>Fixed scheme + URI-escaped query: never a shell string and never a caller-chosen scheme.</summary>
    public static string BuildUri(string query) => SearchUriPrefix + Uri.EscapeDataString(query ?? string.Empty);

    public SpotifySearchOutcome Execute(SpotifySearchCommand command)
    {
        if (command is null) throw new ArgumentNullException(nameof(command));
        if (string.IsNullOrWhiteSpace(command.Query)) throw new ArgumentException("Spotify search needs a query.", nameof(command));
        var query = command.Query;
        var notifyMessage = "Searching Spotify for " + query + "...";

        if (_dryRun)
        {
            // Metadata only: no query and no URI in the activity log.
            _logInfo("SPOTIFY_SEARCH dryRun=true");
            _notify(notifyMessage);
            _record("Opened Spotify search", true, SearchOnlyDetail);
            return new SpotifySearchOutcome(true, true, notifyMessage);
        }

        var uri = BuildUri(query);
        bool opened = false;
        string? error = null;
        try { opened = _launch(uri); }
        catch (Exception ex) { error = ex.GetType().Name; }
        if (!opened)
        {
            _logWarn("SPOTIFY_SEARCH_FAILED");
            _notify("I couldn't open Spotify search.");
            _record("Couldn't open Spotify search", false, null);
            return new SpotifySearchOutcome(false, false, "I couldn't open Spotify search.", error);
        }

        _logInfo("SPOTIFY_SEARCH");
        _notify(notifyMessage);
        _record("Opened Spotify search", true, SearchOnlyDetail);
        return new SpotifySearchOutcome(true, false, notifyMessage);
    }

    private static bool LaunchWithShell(string uri)
    {
        try
        {
            // Fixed spotify:search:<escaped> URI, handed to the registered Spotify handler. No shell string.
            return Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }) is not null;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
