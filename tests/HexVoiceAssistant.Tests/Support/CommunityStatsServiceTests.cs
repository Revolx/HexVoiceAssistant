using System.Net;
using System.Net.Http;
using System.Text;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.48/0.49 GitHub downloads card service. Unit tests use an injected HttpMessageHandler (no network) and inject fixture
/// text through the internal fixtureSpec parameter (no environment dependency); the harness build still reads
/// HEXVOICE_E2E_GITHUB_RELEASES only when compiled with E2eTestHooks=true. Also covers the pagination Link allowlist and
/// secondary-rate-limit Retry-After classification.
/// </summary>
public class CommunityStatsServiceTests
{
    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;
        public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) { _respond = respond; }
        public List<HttpRequestMessage> Requests { get; } = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(_respond(request));
        }
    }

    private static HttpResponseMessage Json(string json, string? link = null)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        if (link is not null) response.Headers.TryAddWithoutValidation("Link", link);
        return response;
    }

    private static Task<CommunityDownloadStats> Fetch(FakeHandler handler, string? fixtureSpec = null)
        => CommunityStatsService.FetchAsync(CancellationToken.None, handler, "https://test.local/releases", TimeSpan.FromSeconds(5), fixtureSpec);

    private static async Task<CommunityStatsException> Fail(FakeHandler handler, string? fixtureSpec = null)
        => await Assert.ThrowsAsync<CommunityStatsException>(() => Fetch(handler, fixtureSpec));

    [Fact]
    public async Task Fetch_SumsOnlyExeAssetDownloads_AcrossReleases_SkipsDrafts_AndPicksLatest()
    {
        const string json = "[" +
            "{\"tag_name\":\"v0.47.0\",\"published_at\":\"2026-12-20T00:00:00Z\",\"assets\":[" +
              "{\"name\":\"HexVoiceAssistant-0.47.0.exe\",\"download_count\":1200}," +
              "{\"name\":\"HexVoiceAssistant.exe\",\"download_count\":300}," +
              "{\"name\":\"HexVoiceAssistant-0.47.0.msix\",\"download_count\":100}," +
              "{\"name\":\"source.zip\",\"download_count\":9999}," +
              "{\"name\":\"SHA256SUMS.txt\",\"download_count\":50}]}," +
            "{\"tag_name\":\"v0.46.0\",\"published_at\":\"2026-12-10T00:00:00Z\",\"assets\":[" +
              "{\"name\":\"HexVoiceAssistant.exe\",\"download_count\":250}," +
              "{\"name\":\"HexVoiceAssistant-0.46.0.exe\",\"download_count\":50}," +
              "{\"name\":\"source.zip\",\"download_count\":10}]}," +
            "{\"tag_name\":\"draft-0.48\",\"draft\":true,\"assets\":[{\"name\":\"HexVoiceAssistant.exe\",\"download_count\":1000}]}" +
            "]";
        var handler = new FakeHandler(_ => Json(json));
        var stats = await Fetch(handler);

        Assert.Equal(1800, stats.ExeDownloads);
        Assert.Equal(2, stats.ReleaseCount);
        Assert.Equal(4, stats.ExeAssetCount);
        Assert.Equal("v0.47.0", stats.LatestReleaseTag);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero), stats.LatestPublishedAt);
        Assert.Single(handler.Requests);
        Assert.Equal("https://test.local/releases?per_page=100", handler.Requests[0].RequestUri!.ToString());
        Assert.Contains("HexVoiceAssistant/", handler.Requests[0].Headers.UserAgent.ToString());
        Assert.Contains("application/vnd.github+json", handler.Requests[0].Headers.Accept.ToString());
        Assert.Equal("1,800 EXE downloads across 2 GitHub releases (latest v0.47.0).", CommunityStatsService.FormatSummary(stats));
    }

    [Fact]
    public async Task Fetch_FollowsLinkHeader_AndSumsAllPages()
    {
        var handler = new FakeHandler(request =>
        {
            var uri = request.RequestUri!.ToString();
            if (uri.Contains("page=2", StringComparison.Ordinal))
                return Json("[{\"tag_name\":\"v0.45.0\",\"assets\":[{\"name\":\"HexVoiceAssistant.exe\",\"download_count\":5}]}]");
            return Json("[{\"tag_name\":\"v0.46.0\",\"assets\":[{\"name\":\"HexVoiceAssistant-0.46.0.exe\",\"download_count\":10}]}]",
                "<https://test.local/releases?per_page=100&page=2>; rel=\"next\", <https://test.local/releases?per_page=100&page=2>; rel=\"last\"");
        });
        var stats = await Fetch(handler);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("https://test.local/releases?per_page=100&page=2", handler.Requests[1].RequestUri!.ToString());
        Assert.Equal(15, stats.ExeDownloads);
        Assert.Equal(2, stats.ReleaseCount);
        Assert.Equal(2, stats.ExeAssetCount);
        Assert.Equal("v0.46.0", stats.LatestReleaseTag);
    }

    [Fact]
    public async Task Fetch_MoreThan100Releases_WithoutLinkHeader_RequestsTheNextPage()
    {
        var page1Items = Enumerable.Range(0, 100).Select(i => "{\"tag_name\":\"v1.0." + i + "\",\"assets\":[{\"name\":\"a.exe\",\"download_count\":1}]}");
        var page1 = "[" + string.Join(",", page1Items) + "]";
        const string page2 = "[{\"tag_name\":\"v0.9.0\",\"assets\":[{\"name\":\"b.exe\",\"download_count\":5}]}]";
        var handler = new FakeHandler(request => request.RequestUri!.Query.Contains("page=2", StringComparison.Ordinal) ? Json(page2) : Json(page1));
        var stats = await Fetch(handler);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Contains("page=2", handler.Requests[1].RequestUri!.Query);
        Assert.Equal(105, stats.ExeDownloads);
        Assert.Equal(101, stats.ReleaseCount);
        Assert.Equal(101, stats.ExeAssetCount);
    }

    [Fact]
    public async Task Fetch_EmptyReleases_FormatsANeutralSummary()
    {
        var stats = await Fetch(new FakeHandler(_ => Json("[]")));
        Assert.Equal(0, stats.ExeDownloads);
        Assert.Equal(0, stats.ReleaseCount);
        Assert.Equal(0, stats.ExeAssetCount);
        Assert.Null(stats.LatestReleaseTag);
        Assert.Equal("No public GitHub releases were found yet.", CommunityStatsService.FormatSummary(stats));
    }

    [Fact]
    public async Task Fetch_RateLimited403_ReportsARateLimitError_NotAnException()
    {
        var handler = new FakeHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("{\"message\":\"API rate limit exceeded\"}") };
            response.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", "0");
            return response;
        });
        var error = await Fail(handler);
        Assert.Equal("rate-limit", error.Reason);
        Assert.Contains("rate limit", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("rate-limit", typeof(CommunityStatsException).GetProperty("Reason")!.GetValue(error));
    }

    [Fact]
    public async Task Fetch_HttpError_ReportsTheStatus()
    {
        var error = await Fail(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)));
        Assert.Equal("http-500", error.Reason);
        Assert.Contains("HTTP 500", error.Message);
    }

    [Fact]
    public async Task Fetch_NetworkFailure_IsFriendly()
    {
        var error = await Fail(new FakeHandler(_ => throw new HttpRequestException("no route")));
        Assert.Equal("network", error.Reason);
        Assert.Contains("Could not reach GitHub", error.Message);
    }

    [Fact]
    public async Task Fetch_TimeoutOrBadJson_IsReportedAsTimeoutOrBadResponse()
    {
        var timeout = await Fail(new FakeHandler(_ => throw new TaskCanceledException("timed out")));
        Assert.Equal("timeout", timeout.Reason);
        Assert.Contains("did not respond in time", timeout.Message);

        var bad = await Fail(new FakeHandler(_ => Json("not json")));
        Assert.Equal("bad-response", bad.Reason);
        Assert.Contains("unexpected response", bad.Message);

        var notArray = await Fail(new FakeHandler(_ => Json("{\"message\":\"nope\"}")));
        Assert.Equal("bad-response", notArray.Reason);
    }

    [Fact]
    public async Task FixtureInjection_InlineJson_IsUsedWithoutNetwork()
    {
        var handler = new FakeHandler(_ => throw new InvalidOperationException("network must not be used"));
        var stats = await Fetch(handler, "[{\"tag_name\":\"v0.48.0\",\"assets\":[{\"name\":\"HexVoiceAssistant.exe\",\"download_count\":7},{\"name\":\"notes.zip\",\"download_count\":100}]}]");
        Assert.Equal(7, stats.ExeDownloads);
        Assert.Equal(1, stats.ReleaseCount);
        Assert.Equal(1, stats.ExeAssetCount);
        Assert.Equal("v0.48.0", stats.LatestReleaseTag);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task FixtureInjection_FilePath_AndErrorTokens_AreSupported()
    {
        var directory = Path.Combine(Path.GetTempPath(), "hex-support-stats-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var file = Path.Combine(directory, "releases.json");
            File.WriteAllText(file, "[{\"tag_name\":\"v0.47.0\",\"assets\":[{\"name\":\"HexVoiceAssistant.exe\",\"download_count\":9}]}]");
            var stats = await Fetch(new FakeHandler(_ => throw new InvalidOperationException("network must not be used")), file);
            Assert.Equal(9, stats.ExeDownloads);

            File.WriteAllText(file, "offline");
            var offline = await Fail(new FakeHandler(_ => throw new InvalidOperationException("network must not be used")), file);
            Assert.Equal("offline", offline.Reason);
            Assert.Contains("Could not reach GitHub", offline.Message);

            var limited = await Fail(new FakeHandler(_ => throw new InvalidOperationException("network must not be used")), "ratelimit");
            Assert.Equal("rate-limit", limited.Reason);

            var empty = await Fetch(new FakeHandler(_ => throw new InvalidOperationException("network must not be used")), "[]");
            Assert.Equal(0, empty.ReleaseCount);
            Assert.Equal("No public GitHub releases were found yet.", CommunityStatsService.FormatSummary(empty));
        }
        finally
        {
            try { Directory.Delete(directory, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task Fetch_FollowsHttpsApiGitHubLink_EvenWhenTestsUseALocalBase()
    {
        const string apiNext = "https://api.github.com/repos/Revolx/HexVoiceAssistant/releases?per_page=100&page=2";
        var handler = new FakeHandler(request =>
        {
            if (string.Equals(request.RequestUri!.Host, "api.github.com", StringComparison.OrdinalIgnoreCase))
                return Json("[{\"tag_name\":\"v0.45.0\",\"assets\":[{\"name\":\"HexVoiceAssistant.exe\",\"download_count\":5}]}]");
            return Json("[{\"tag_name\":\"v0.46.0\",\"assets\":[{\"name\":\"HexVoiceAssistant-0.46.0.exe\",\"download_count\":10}]}]",
                "<" + apiNext + ">; rel=\"next\"");
        });
        var stats = await Fetch(handler);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("test.local", handler.Requests[0].RequestUri!.Host);
        Assert.Equal("api.github.com", handler.Requests[1].RequestUri!.Host);
        Assert.Equal(apiNext, handler.Requests[1].RequestUri!.ToString());
        Assert.Equal(15, stats.ExeDownloads);
        Assert.Equal(2, stats.ReleaseCount);
        Assert.Equal("v0.46.0", stats.LatestReleaseTag);
    }

    [Theory]
    [InlineData("http://test.local/releases?per_page=100&page=2")] // same host but not HTTPS
    [InlineData("https://evil.example/releases?per_page=100&page=2")] // other host
    [InlineData("http://api.github.com/repos/Revolx/HexVoiceAssistant/releases?per_page=100&page=2")] // api.github.com but not HTTPS
    [InlineData("https://api.github.com:8443/repos/Revolx/HexVoiceAssistant/releases?per_page=100&page=2")] // non-default api port
    [InlineData("https://api.github.com.evil.example/releases?per_page=100&page=2")] // lookalike host
    public async Task Fetch_IgnoresNextLinks_ThatAreNotHttpsApiGitHubOrSameOrigin(string badNext)
    {
        var handler = new FakeHandler(request =>
        {
            if (request.RequestUri!.AbsoluteUri.Contains("page=2", StringComparison.Ordinal))
                return Json("[{\"tag_name\":\"v0.1.0\",\"assets\":[{\"name\":\"evil.exe\",\"download_count\":999}]}]");
            return Json("[{\"tag_name\":\"v0.46.0\",\"assets\":[{\"name\":\"HexVoiceAssistant.exe\",\"download_count\":10}]}]",
                "<" + badNext + ">; rel=\"next\"");
        });
        var stats = await Fetch(handler);

        Assert.Single(handler.Requests);
        Assert.Equal("test.local", handler.Requests[0].RequestUri!.Host);
        Assert.Equal(10, stats.ExeDownloads);
        Assert.Equal(1, stats.ReleaseCount);
        Assert.Equal("v0.46.0", stats.LatestReleaseTag);
    }

    [Fact]
    public void IsAllowedNextLink_AcceptsOnlyHttpsApiGitHubOrConfiguredHttpsOrigin()
    {
        var baseUri = new Uri("https://test.local/releases");
        Assert.True(CommunityStatsService.IsAllowedNextLink(new Uri("https://test.local/releases?page=2"), baseUri));
        Assert.True(CommunityStatsService.IsAllowedNextLink(new Uri("https://api.github.com/repos/Revolx/HexVoiceAssistant/releases?page=2"), baseUri));
        Assert.False(CommunityStatsService.IsAllowedNextLink(new Uri("http://test.local/releases?page=2"), baseUri));
        Assert.False(CommunityStatsService.IsAllowedNextLink(new Uri("https://evil.example/releases?page=2"), baseUri));
        Assert.False(CommunityStatsService.IsAllowedNextLink(new Uri("http://api.github.com/repos/Revolx/HexVoiceAssistant/releases?page=2"), baseUri));
        Assert.False(CommunityStatsService.IsAllowedNextLink(new Uri("https://api.github.com:8443/releases"), baseUri));
        Assert.False(CommunityStatsService.IsAllowedNextLink(new Uri("https://api.github.com.evil.example/releases"), baseUri));
        Assert.True(CommunityStatsService.IsAllowedNextLink(new Uri("https://api.github.com/releases"), null)); // api.github.com is always allowed over HTTPS
    }

    [Fact]
    public async Task Fetch_SecondaryRateLimit403WithRetryAfter_IsClassifiedAsRateLimit()
    {
        var handler = new FakeHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("{\"message\":\"You have exceeded a secondary rate limit\"}") };
            response.Headers.TryAddWithoutValidation("Retry-After", "60");
            response.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", "4999");
            return response;
        });
        var error = await Fail(handler);
        Assert.Equal("rate-limit", error.Reason);
        Assert.Contains("rate limit", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Fetch_Plain403WithoutRateLimitHeaders_RemainsAnHttpError()
    {
        var error = await Fail(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden)));
        Assert.Equal("http-403", error.Reason);
        Assert.Contains("HTTP 403", error.Message);
    }
}
