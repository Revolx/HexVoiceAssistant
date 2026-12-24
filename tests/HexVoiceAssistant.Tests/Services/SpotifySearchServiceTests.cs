using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SpotifySearchServiceTests
{
    private sealed class Rig
    {
        public readonly List<string> Launched = new();
        public readonly List<string> Notifications = new();
        public readonly List<(string Result, bool Success, string? Detail)> Records = new();
        public readonly List<string> Logs = new();
        public Func<string, bool>? LaunchBehavior;
        public bool? DryRun;

        public SpotifySearchService Build() => new(
            Notifications.Add,
            (result, success, detail) => Records.Add((result, success, detail)),
            uri => { Launched.Add(uri); return LaunchBehavior?.Invoke(uri) ?? true; },
            DryRun,
            Logs.Add,
            Logs.Add);
    }

    [Theory]
    [InlineData("christmas jingles", "spotify:search:christmas%20jingles")]
    [InlineData("jingle bells by mariah carey", "spotify:search:jingle%20bells%20by%20mariah%20carey")]
    [InlineData("AC/DC", "spotify:search:AC%2FDC")]
    [InlineData("don't stop", "spotify:search:don%27t%20stop")]
    [InlineData("café", "spotify:search:caf%C3%A9")]
    public void BuildUri_UsesFixedSpotifySearchScheme_WithEscapedQuery(string query, string expected)
    {
        var uri = SpotifySearchService.BuildUri(query);
        Assert.Equal(expected, uri);
        Assert.StartsWith("spotify:search:", uri, StringComparison.Ordinal);
    }

    [Fact]
    public void Execute_DryRun_NotifiesAndRecords_ButNeverLaunchesOrLogsTheQuery()
    {
        var rig = new Rig { DryRun = true };
        var outcome = rig.Build().Execute(new SpotifySearchCommand("christmas jingles"));

        Assert.True(outcome.Success);
        Assert.True(outcome.DryRun);
        Assert.Empty(rig.Launched);
        Assert.Contains("Searching Spotify for christmas jingles...", rig.Notifications);
        Assert.Equal(("Opened Spotify search", true, SpotifySearchService.SearchOnlyDetail), rig.Records[^1]);
        Assert.Contains("SPOTIFY_SEARCH dryRun=true", rig.Logs);
        Assert.DoesNotContain(rig.Logs, line => line.Contains("christmas", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(rig.Logs, line => line.Contains("spotify:search", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Execute_Real_LaunchesEscapedSearchUri_AndReportsSearchOnlyOutcome()
    {
        var rig = new Rig();
        var outcome = rig.Build().Execute(new SpotifySearchCommand("christmas jingles"));

        Assert.True(outcome.Success);
        Assert.False(outcome.DryRun);
        Assert.Equal(new[] { "spotify:search:christmas%20jingles" }, rig.Launched);
        Assert.Contains("Searching Spotify for christmas jingles...", rig.Notifications);
        Assert.Equal(("Opened Spotify search", true, SpotifySearchService.SearchOnlyDetail), rig.Records[^1]);
        Assert.Contains("SPOTIFY_SEARCH", rig.Logs);
        Assert.DoesNotContain("SPOTIFY_SEARCH dryRun=true", rig.Logs);
        Assert.DoesNotContain(rig.Logs, line => line.Contains("christmas", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(rig.Logs, line => line.Contains("spotify:search", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(rig.Notifications, n => n.Contains("Playing", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Execute_LaunchFailure_ReportsActualFailure_AndNeverLogsTheQuery()
    {
        var rig = new Rig { LaunchBehavior = _ => false };
        var outcome = rig.Build().Execute(new SpotifySearchCommand("christmas jingles"));

        Assert.False(outcome.Success);
        Assert.Contains("I couldn't open Spotify search.", rig.Notifications);
        Assert.Equal(("Couldn't open Spotify search", false, (string?)null), rig.Records[^1]);
        Assert.Contains("SPOTIFY_SEARCH_FAILED", rig.Logs);
        Assert.DoesNotContain(rig.Logs, line => line.Contains("christmas", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Execute_LaunchThrows_IsReportedAsFailure()
    {
        var rig = new Rig { LaunchBehavior = _ => throw new InvalidOperationException("boom") };
        var outcome = rig.Build().Execute(new SpotifySearchCommand("silent night"));

        Assert.False(outcome.Success);
        Assert.Contains("I couldn't open Spotify search.", rig.Notifications);
        Assert.Equal(("Couldn't open Spotify search", false, (string?)null), rig.Records[^1]);
        Assert.Contains("SPOTIFY_SEARCH_FAILED", rig.Logs);
        Assert.DoesNotContain(rig.Logs, line => line.Contains("silent", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Execute_EmptyQuery_IsRejected()
    {
        var rig = new Rig { DryRun = true };
        Assert.Throws<ArgumentException>(() => rig.Build().Execute(new SpotifySearchCommand(string.Empty)));
        Assert.Empty(rig.Launched);
    }

    [Fact]
    public void IsDryRunRequested_AcceptsDedicatedAndExistingSeams()
    {
        var oldSpotify = Environment.GetEnvironmentVariable(SpotifySearchService.DryRunVariable);
        var oldSystem = Environment.GetEnvironmentVariable(SystemCommandExecutor.DryRunVariable);
        var oldOpenUrl = Environment.GetEnvironmentVariable(SystemSpecsLinks.OpenUrlDryRunEnv);
        try
        {
            Environment.SetEnvironmentVariable(SpotifySearchService.DryRunVariable, null);
            Environment.SetEnvironmentVariable(SystemCommandExecutor.DryRunVariable, null);
            Environment.SetEnvironmentVariable(SystemSpecsLinks.OpenUrlDryRunEnv, null);
            Assert.False(SpotifySearchService.IsDryRunRequested());
            Environment.SetEnvironmentVariable(SpotifySearchService.DryRunVariable, "1");
            Assert.True(SpotifySearchService.IsDryRunRequested());
            Environment.SetEnvironmentVariable(SpotifySearchService.DryRunVariable, null);
            Environment.SetEnvironmentVariable(SystemCommandExecutor.DryRunVariable, "1");
            Assert.True(SpotifySearchService.IsDryRunRequested());
            Environment.SetEnvironmentVariable(SystemCommandExecutor.DryRunVariable, null);
            Environment.SetEnvironmentVariable(SystemSpecsLinks.OpenUrlDryRunEnv, "1");
            Assert.True(SpotifySearchService.IsDryRunRequested());
        }
        finally
        {
            Environment.SetEnvironmentVariable(SpotifySearchService.DryRunVariable, oldSpotify);
            Environment.SetEnvironmentVariable(SystemCommandExecutor.DryRunVariable, oldSystem);
            Environment.SetEnvironmentVariable(SystemSpecsLinks.OpenUrlDryRunEnv, oldOpenUrl);
        }
    }
}
