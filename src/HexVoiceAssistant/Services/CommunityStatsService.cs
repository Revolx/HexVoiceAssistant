using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HexVoiceAssistant;

/// <summary>Public GitHub release download totals (EXE assets only). Never includes Store installs or active users.</summary>
public sealed record CommunityDownloadStats(
    long ExeDownloads,
    int ReleaseCount,
    int ExeAssetCount,
    string? LatestReleaseTag,
    DateTimeOffset? LatestPublishedAt);

/// <summary>A user-displayable failure from the public GitHub downloads lookup (offline, rate limit, bad response).</summary>
public sealed class CommunityStatsException : Exception
{
    public string Reason { get; }

    public CommunityStatsException(string reason, string message, Exception? innerException = null) : base(message, innerException)
    {
        Reason = reason;
    }
}

/// <summary>
/// 0.48 GitHub download statistics. Explicit refresh only: the Support page never calls this on open. It reads the
/// PUBLIC GitHub releases API (no token, no personal data, no telemetry) with a short timeout and at most 10 pages.
/// Counts only release assets whose file name ends in .exe; these are downloads, not installs or active users, and
/// never include Microsoft Store installs (those live in Partner Center → Analytics, which is not public).
/// HEXVOICE_E2E_GITHUB_RELEASES is an inert-unless-set test seam: inline JSON array, a path to a JSON array file, or
/// one of offline / ratelimit / invalid to simulate a failure without touching the network.
/// </summary>
public static class CommunityStatsService
{
    public const string ReleasesApiUrl = "https://api.github.com/repos/" + AppInfo.GitHubRepository + "/releases?per_page=100";
    public const string ReleasesFixtureEnvironmentVariable = "HEXVOICE_E2E_GITHUB_RELEASES";
    private const string ReleasesApiBase = "https://api.github.com/repos/" + AppInfo.GitHubRepository + "/releases";
    private const int PerPage = 100;
    private const int MaxPages = 10;
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    public static Task<CommunityDownloadStats> FetchAsync(CancellationToken cancellationToken = default)
        => FetchAsync(cancellationToken, handler: null, releasesApiBase: null, timeout: null);

    internal static async Task<CommunityDownloadStats> FetchAsync(
        CancellationToken cancellationToken,
        HttpMessageHandler? handler,
        string? releasesApiBase,
        TimeSpan? timeout)
    {
        var fixture = Environment.GetEnvironmentVariable(ReleasesFixtureEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(fixture))
            return FetchFromFixture(fixture.Trim());

        var baseUrl = string.IsNullOrWhiteSpace(releasesApiBase) ? ReleasesApiBase : releasesApiBase!.Trim();
        using var client = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        client.Timeout = timeout ?? DefaultTimeout;
        client.DefaultRequestHeaders.UserAgent.ParseAdd(AppInfo.UserAgent);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        client.DefaultRequestHeaders.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");

        long exeDownloads = 0;
        var releaseCount = 0;
        var exeAssetCount = 0;
        string? latestTag = null;
        DateTimeOffset? latestPublished = null;
        var page = 1;
        var totalPages = 0;
        var nextUrl = PageUrl(baseUrl, page);
        try
        {
            while (!string.IsNullOrWhiteSpace(nextUrl) && page <= MaxPages)
            {
                using var response = await client.GetAsync(nextUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    var status = (int)response.StatusCode;
                    var rateLimited = response.StatusCode == (HttpStatusCode)429 || (response.StatusCode == HttpStatusCode.Forbidden && IsRateLimited(response));
                    if (rateLimited) throw new CommunityStatsException("rate-limit", "GitHub's public rate limit was reached. Try again later.");
                    throw new CommunityStatsException("http-" + status.ToString(CultureInfo.InvariantCulture), "GitHub returned an error (HTTP " + status.ToString(CultureInfo.InvariantCulture) + "). Try again in a moment.");
                }
                var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                var pageResult = ParsePage(json, isFirstPage: page == 1);
                exeDownloads += pageResult.ExeDownloads;
                releaseCount += pageResult.ReleaseCount;
                exeAssetCount += pageResult.ExeAssetCount;
                if (page == 1)
                {
                    latestTag = pageResult.LatestReleaseTag;
                    latestPublished = pageResult.LatestPublishedAt;
                }
                totalPages++;
                var linkNext = FindNextLink(response);
                if (!string.IsNullOrWhiteSpace(linkNext))
                    nextUrl = linkNext;
                else if (pageResult.PageItemCount >= PerPage)
                    nextUrl = PageUrl(baseUrl, page + 1);
                else
                    nextUrl = null;
                page++;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            AppLog.Warn("COMMUNITY_STATS_FAILED reason=timeout");
            throw new CommunityStatsException("timeout", "GitHub did not respond in time. Try again in a moment.", ex);
        }
        catch (HttpRequestException ex)
        {
            AppLog.Warn("COMMUNITY_STATS_FAILED reason=network");
            throw new CommunityStatsException("network", "Could not reach GitHub. Check your connection and try again.", ex);
        }
        catch (CommunityStatsException ex)
        {
            AppLog.Warn("COMMUNITY_STATS_FAILED reason=" + ex.Reason);
            throw;
        }
        catch (JsonException ex)
        {
            AppLog.Warn("COMMUNITY_STATS_FAILED reason=bad-response");
            throw new CommunityStatsException("bad-response", "GitHub returned an unexpected response. Try again in a moment.", ex);
        }

        var stats = new CommunityDownloadStats(exeDownloads, releaseCount, exeAssetCount, latestTag, latestPublished);
        AppLog.Info("COMMUNITY_STATS_FETCHED releases=" + releaseCount.ToString(CultureInfo.InvariantCulture)
            + "; exeDownloads=" + exeDownloads.ToString(CultureInfo.InvariantCulture)
            + "; exeAssets=" + exeAssetCount.ToString(CultureInfo.InvariantCulture)
            + "; pages=" + totalPages.ToString(CultureInfo.InvariantCulture));
        return stats;
    }

    /// <summary>Human summary for the Support card. GitHub counts EXE asset downloads only.</summary>
    public static string FormatSummary(CommunityDownloadStats stats)
    {
        if (stats.ReleaseCount == 0) return "No public GitHub releases were found yet.";
        var downloads = stats.ExeDownloads.ToString("N0", CultureInfo.InvariantCulture);
        var releases = stats.ReleaseCount.ToString(CultureInfo.InvariantCulture);
        var text = downloads + " EXE " + (stats.ExeDownloads == 1 ? "download" : "downloads") + " across " + releases
            + (stats.ReleaseCount == 1 ? " GitHub release" : " GitHub releases");
        if (!string.IsNullOrWhiteSpace(stats.LatestReleaseTag)) text += " (latest " + stats.LatestReleaseTag + ")";
        return text + ".";
    }

    private static CommunityDownloadStats FetchFromFixture(string spec)
    {
        try
        {
            string json;
            if (spec.StartsWith("[", StringComparison.Ordinal))
            {
                json = spec;
            }
            else if (IsErrorToken(spec))
            {
                throw FixtureFailure(spec);
            }
            else
            {
                if (!File.Exists(spec)) throw new CommunityStatsException("fixture-missing", "The GitHub releases fixture could not be read.");
                json = File.ReadAllText(spec).Trim();
                if (IsErrorToken(json)) throw FixtureFailure(json);
            }
            var parsed = ParsePage(json, isFirstPage: true);
            AppLog.Info("COMMUNITY_STATS_FETCHED releases=" + parsed.ReleaseCount.ToString(CultureInfo.InvariantCulture)
                + "; exeDownloads=" + parsed.ExeDownloads.ToString(CultureInfo.InvariantCulture)
                + "; exeAssets=" + parsed.ExeAssetCount.ToString(CultureInfo.InvariantCulture) + "; pages=1; source=fixture");
            return new CommunityDownloadStats(parsed.ExeDownloads, parsed.ReleaseCount, parsed.ExeAssetCount, parsed.LatestReleaseTag, parsed.LatestPublishedAt);
        }
        catch (CommunityStatsException ex)
        {
            AppLog.Warn("COMMUNITY_STATS_FAILED reason=" + ex.Reason);
            throw;
        }
        catch (JsonException ex)
        {
            AppLog.Warn("COMMUNITY_STATS_FAILED reason=bad-response");
            throw new CommunityStatsException("bad-response", "GitHub returned an unexpected response. Try again in a moment.", ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("COMMUNITY_STATS_FAILED reason=fixture");
            throw new CommunityStatsException("fixture", "The GitHub releases fixture could not be read.", ex);
        }
    }

    private static bool IsErrorToken(string value)
        => value.Equals("offline", StringComparison.OrdinalIgnoreCase)
            || value.Equals("error", StringComparison.OrdinalIgnoreCase)
            || value.Equals("ratelimit", StringComparison.OrdinalIgnoreCase)
            || value.Equals("invalid", StringComparison.OrdinalIgnoreCase);

    private static CommunityStatsException FixtureFailure(string token)
    {
        if (token.Equals("ratelimit", StringComparison.OrdinalIgnoreCase))
            return new CommunityStatsException("rate-limit", "GitHub's public rate limit was reached. Try again later.");
        if (token.Equals("invalid", StringComparison.OrdinalIgnoreCase))
            return new CommunityStatsException("bad-response", "GitHub returned an unexpected response. Try again in a moment.");
        return new CommunityStatsException("offline", "Could not reach GitHub. Check your connection and try again.");
    }

    private static string PageUrl(string baseUrl, int page)
    {
        var url = baseUrl;
        if (!url.Contains("per_page=", StringComparison.OrdinalIgnoreCase))
            url += (url.Contains('?') ? "&" : "?") + "per_page=" + PerPage.ToString(CultureInfo.InvariantCulture);
        if (page > 1) url += "&page=" + page.ToString(CultureInfo.InvariantCulture);
        return url;
    }

    private static bool IsRateLimited(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("X-RateLimit-Remaining", out var values)) return false;
        foreach (var value in values) if (value.Trim() == "0") return true;
        return false;
    }

    private static string? FindNextLink(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Link", out var values)) return null;
        foreach (var header in values)
        {
            foreach (Match match in Regex.Matches(header, "<([^>]+)>\\s*;\\s*rel=\"next\""))
            {
                if (match.Groups.Count > 1 && Uri.TryCreate(match.Groups[1].Value, UriKind.Absolute, out var uri)) return uri.ToString();
            }
        }
        return null;
    }

    private sealed record PageResult(long ExeDownloads, int ReleaseCount, int ExeAssetCount, string? LatestReleaseTag, DateTimeOffset? LatestPublishedAt, int PageItemCount);

    private static PageResult ParsePage(string json, bool isFirstPage)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            throw new CommunityStatsException("bad-response", "GitHub returned an unexpected response. Try again in a moment.");
        long exeDownloads = 0;
        var releaseCount = 0;
        var exeAssetCount = 0;
        string? latestTag = null;
        DateTimeOffset? latestPublished = null;
        var pageItemCount = 0;
        foreach (var release in document.RootElement.EnumerateArray())
        {
            pageItemCount++;
            if (release.ValueKind != JsonValueKind.Object) continue;
            if (release.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) continue;
            var tag = release.TryGetProperty("tag_name", out var tagElement) && tagElement.ValueKind == JsonValueKind.String ? tagElement.GetString() : null;
            DateTimeOffset? published = null;
            if (release.TryGetProperty("published_at", out var publishedElement) && publishedElement.ValueKind == JsonValueKind.String
                && DateTimeOffset.TryParse(publishedElement.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsedPublished))
                published = parsedPublished;
            releaseCount++;
            if (isFirstPage && latestTag is null) { latestTag = tag; latestPublished = published; }
            if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) continue;
            foreach (var asset in assets.EnumerateArray())
            {
                if (asset.ValueKind != JsonValueKind.Object) continue;
                var name = asset.TryGetProperty("name", out var nameElement) && nameElement.ValueKind == JsonValueKind.String ? nameElement.GetString() : null;
                if (string.IsNullOrWhiteSpace(name) || !name!.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                long downloads = 0;
                if (asset.TryGetProperty("download_count", out var countElement) && countElement.ValueKind == JsonValueKind.Number
                    && countElement.TryGetInt64(out var parsed)) downloads = Math.Max(0, parsed);
                exeDownloads += downloads;
                exeAssetCount++;
            }
        }
        return new PageResult(exeDownloads, releaseCount, exeAssetCount, latestTag, latestPublished, pageItemCount);
    }
}
