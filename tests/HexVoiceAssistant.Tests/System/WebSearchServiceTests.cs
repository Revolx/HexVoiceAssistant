using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class WebSearchServiceTests
{
    private sealed class Captured
    {
        public List<string> Logs { get; } = new();
        public List<string> Warns { get; } = new();
        public List<string> Notes { get; } = new();
        public List<(string Result, bool Success, string? Detail)> Records { get; } = new();
        public string? LaunchedUrl { get; set; }
        public int LaunchCalls { get; set; }
        public string AllLogText => string.Join("\n", Logs) + "\n" + string.Join("\n", Warns);
    }

    private static WebSearchCommand Parse(string transcript)
    {
        Assert.True(WebSearchCommandParser.TryParse(transcript, out var command), "Expected a web search: " + transcript);
        return command!;
    }

    private static (WebSearchService Service, Captured Captured) Create(bool? dryRun, Func<string, bool>? launch = null)
    {
        var captured = new Captured();
        launch ??= url => { captured.LaunchedUrl = url; captured.LaunchCalls++; return true; };
        var service = new WebSearchService(
            captured.Notes.Add,
            (result, success, detail) => captured.Records.Add((result, success, detail)),
            launch,
            dryRun,
            captured.Logs.Add,
            captured.Warns.Add);
        return (service, captured);
    }

    [Theory]
    [InlineData("google 7zip", "https://www.google.com/search?q=7zip")]
    [InlineData("google lofi beats", "https://www.google.com/search?q=lofi%20beats")]
    [InlineData("search the web for windows timer", "https://www.google.com/search?q=windows%20timer")]
    [InlineData("google c# tips & tricks", "https://www.google.com/search?q=c%23%20tips%20%26%20tricks")]
    [InlineData("google 100% café", "https://www.google.com/search?q=100%25%20caf%C3%A9")]
    [InlineData("google a/b?c=d", "https://www.google.com/search?q=a%2Fb%3Fc%3Dd")]
    [InlineData("youtube lofi beats", "https://www.youtube.com/results?search_query=lofi%20beats")]
    [InlineData("youtube cats & dogs", "https://www.youtube.com/results?search_query=cats%20%26%20dogs")]
    [InlineData("search YouTube for 7zip", "https://www.youtube.com/results?search_query=7zip")]
    public void BuildUrl_UsesFixedProviderUrlAndEscapesTheQuery(string transcript, string expectedUrl)
    {
        Assert.Equal(expectedUrl, WebSearchService.BuildUrl(Parse(transcript)));
    }

    [Fact]
    public void GoogleSearch_LaunchesEscapedUrl_LogsProviderOnly_AndNotifiesWithHistory()
    {
        var (service, captured) = Create(dryRun: false);
        var outcome = service.Execute(Parse("google 7zip"));

        Assert.True(outcome.Success);
        Assert.False(outcome.DryRun);
        Assert.Equal("google", outcome.ProviderKey);
        Assert.Equal(1, captured.LaunchCalls);
        Assert.Equal("https://www.google.com/search?q=7zip", captured.LaunchedUrl);
        Assert.Equal(new[] { "WEB_SEARCH provider=google" }, captured.Logs);
        Assert.Empty(captured.Warns);
        Assert.Equal(new[] { "Searching Google for 7zip..." }, captured.Notes);
        Assert.Single(captured.Records);
        Assert.Equal("Searching Google for 7zip", captured.Records[0].Result);
        Assert.True(captured.Records[0].Success);
        Assert.Null(captured.Records[0].Detail);
        // The provider-only log must never include the query text.
        Assert.DoesNotContain("7zip", captured.AllLogText);
    }

    [Fact]
    public void YouTubeSearch_UsesTheYouTubeUrl_AndCapitalisedWording()
    {
        var (service, captured) = Create(dryRun: false);
        var outcome = service.Execute(Parse("youtube lofi beats"));

        Assert.True(outcome.Success);
        Assert.Equal("youtube", outcome.ProviderKey);
        Assert.Equal("https://www.youtube.com/results?search_query=lofi%20beats", captured.LaunchedUrl);
        Assert.Equal(new[] { "WEB_SEARCH provider=youtube" }, captured.Logs);
        Assert.Equal(new[] { "Searching YouTube for lofi beats..." }, captured.Notes);
        Assert.Equal("Searching YouTube for lofi beats", captured.Records[0].Result);
        Assert.True(captured.Records[0].Success);
        Assert.DoesNotContain("lofi", captured.AllLogText);
        Assert.DoesNotContain("beats", captured.AllLogText);
    }

    [Fact]
    public void DryRun_DoesNotLaunch_LogsProviderAndDryRun_AndStillNotifiesAndRecordsHistory()
    {
        var (service, captured) = Create(dryRun: true, launch: _ => throw new InvalidOperationException("browser must not launch in dry-run"));
        var outcome = service.Execute(Parse("search Google for 7zip"));

        Assert.True(outcome.Success);
        Assert.True(outcome.DryRun);
        Assert.Equal(0, captured.LaunchCalls);
        Assert.Equal(new[] { "WEB_SEARCH provider=google dryRun=true" }, captured.Logs);
        Assert.Empty(captured.Warns);
        Assert.Equal(new[] { "Searching Google for 7zip..." }, captured.Notes);
        Assert.Single(captured.Records);
        Assert.Equal("Searching Google for 7zip", captured.Records[0].Result);
        Assert.True(captured.Records[0].Success);
        Assert.DoesNotContain("7zip", captured.AllLogText);
    }

    [Fact]
    public void DryRun_YouTube_LogsProviderOnly_AndDoesNotLaunch()
    {
        var captured = new Captured();
        var service = new WebSearchService(
            captured.Notes.Add,
            (result, success, detail) => captured.Records.Add((result, success, detail)),
            _ => { captured.LaunchCalls++; return true; },
            dryRun: true,
            captured.Logs.Add,
            captured.Warns.Add);
        var outcome = service.Execute(Parse("youtube lofi beats"));

        Assert.True(outcome.Success);
        Assert.True(outcome.DryRun);
        Assert.Equal(0, captured.LaunchCalls);
        Assert.Equal(new[] { "WEB_SEARCH provider=youtube dryRun=true" }, captured.Logs);
        Assert.Equal(new[] { "Searching YouTube for lofi beats..." }, captured.Notes);
        Assert.Equal("Searching YouTube for lofi beats", captured.Records[0].Result);
    }

    [Fact]
    public void LaunchReturningFalse_LogsFailure_AndNotifiesClearMessage()
    {
        var (service, captured) = Create(dryRun: false, launch: _ => false);
        var outcome = service.Execute(Parse("google secret query 7zip"));

        Assert.False(outcome.Success);
        Assert.False(outcome.DryRun);
        Assert.Equal(0, captured.LaunchCalls);
        Assert.Empty(captured.Logs);
        Assert.Equal(new[] { "WEB_SEARCH_FAILED provider=google" }, captured.Warns);
        Assert.Equal(new[] { "I couldn't open a web search." }, captured.Notes);
        Assert.Single(captured.Records);
        Assert.Equal("Couldn't open a web search", captured.Records[0].Result);
        Assert.False(captured.Records[0].Success);
        // Provider only: no query text (or exception text) may reach the activity log.
        Assert.DoesNotContain("secret", captured.AllLogText);
        Assert.DoesNotContain("7zip", captured.AllLogText);
    }

    [Fact]
    public void LaunchThrowing_IsCaught_LogsFailureWithoutQuery_AndReturnsOutcomeError()
    {
        var (service, captured) = Create(dryRun: false, launch: _ => throw new InvalidOperationException("boom secret query 7zip"));
        var outcome = service.Execute(Parse("google secret query 7zip"));

        Assert.False(outcome.Success);
        Assert.NotNull(outcome.Error);
        Assert.Contains("InvalidOperationException", outcome.Error);
        Assert.Equal(new[] { "WEB_SEARCH_FAILED provider=google" }, captured.Warns);
        Assert.Equal(new[] { "I couldn't open a web search." }, captured.Notes);
        Assert.False(captured.Records[0].Success);
        Assert.DoesNotContain("secret", captured.AllLogText);
        Assert.DoesNotContain("boom", captured.AllLogText);
    }

    [Fact]
    public void NullArguments_AreRejected()
    {
        Assert.Throws<ArgumentNullException>(() => new WebSearchService(null!, (_, _, _) => { }));
        Assert.Throws<ArgumentNullException>(() => new WebSearchService(_ => { }, null!));
        var (service, _) = Create(dryRun: true);
        Assert.Throws<ArgumentNullException>(() => service.Execute(null!));
    }

    [Fact]
    public void DryRunFlag_IsTheSharedSystemActionsDryRunSwitch()
    {
        var previous = Environment.GetEnvironmentVariable("HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN");
        try
        {
            Environment.SetEnvironmentVariable("HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN", "1");
            Assert.True(WebSearchService.IsDryRunRequested());
            var captured = new Captured();
            var service = new WebSearchService(
                captured.Notes.Add,
                (result, success, detail) => captured.Records.Add((result, success, detail)),
                _ => { captured.LaunchCalls++; return true; },
                dryRun: null,
                captured.Logs.Add,
                captured.Warns.Add);
            var outcome = service.Execute(Parse("google 7zip"));
            Assert.True(outcome.DryRun);
            Assert.Equal(0, captured.LaunchCalls);
            Assert.Equal(new[] { "WEB_SEARCH provider=google dryRun=true" }, captured.Logs);
        }
        finally
        {
            Environment.SetEnvironmentVariable("HEXVOICE_E2E_SYSTEM_ACTIONS_DRY_RUN", previous);
        }
    }
}
