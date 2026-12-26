using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.48 Support page URLs: public prefilled GitHub issue links, labels/titles/body encoding and stable destinations.
/// The app only opens these URLs in the browser; nothing here posts automatically and there is no anonymous backend.
/// </summary>
public class SupportLinksTests
{
    [Fact]
    public void BugReport_IsAPrefilledPublicGitHubIssueUrl_WithTheBugLabelAndDiagnosticsBlock()
    {
        const string diagnostics = "Hex Voice Assistant diagnostics (safe to share)\nApp: Hex Voice Assistant 0.47.0\nEdition: Free";
        var url = SupportLinks.BuildBugReportUrl(diagnostics);

        Assert.StartsWith("https://github.com/Revolx/HexVoiceAssistant/issues/new?labels=bug&title=", url);
        Assert.Equal("bug", SupportLinks.DecodeQueryValue(url, "labels"));
        Assert.Equal("[Bug]: ", SupportLinks.DecodeQueryValue(url, "title"));
        var body = SupportLinks.DecodeQueryValue(url, "body");
        Assert.Contains("## What happened", body);
        Assert.Contains("## Steps to reproduce", body);
        Assert.Contains("## Diagnostics", body);
        Assert.Contains(diagnostics, body);
        Assert.Contains("GitHub Issues are public", body);
        Assert.Contains("do not include wake/stop phrases, microphone names, Pro codes, transcripts, logs, usernames or file paths", body);
        // The URL on the wire is a single encoded line, never raw diagnostics/newlines.
        Assert.DoesNotContain("\n", url);
        Assert.DoesNotContain("\r", url);
        Assert.DoesNotContain(" ", url);
    }

    [Fact]
    public void FeatureRequest_UsesEnhancementLabel_AndHasItsOwnStructuredBody()
    {
        var url = SupportLinks.BuildFeatureRequestUrl();
        Assert.StartsWith("https://github.com/Revolx/HexVoiceAssistant/issues/new?labels=enhancement&title=", url);
        Assert.Equal("enhancement", SupportLinks.DecodeQueryValue(url, "labels"));
        Assert.Equal("[Feature]: ", SupportLinks.DecodeQueryValue(url, "title"));
        var body = SupportLinks.DecodeQueryValue(url, "body");
        Assert.Contains("## What would you like?", body);
        Assert.Contains("## Why is it useful?", body);
        Assert.Contains("## Anything else?", body);
        Assert.DoesNotContain("## Diagnostics", body);
        Assert.DoesNotContain("App: Hex Voice Assistant", body);
    }

    [Fact]
    public void QueryEncoding_RoundTrips_ReservedCharactersNewlinesAndUnicode()
    {
        const string diagnostics = "Line 1 & more\nLine 2 #hash ?query = value + plus — em dash\nWindows: C:\\Users\\nobody\n<!-- note -->";
        var url = SupportLinks.BuildBugReportUrl(diagnostics);
        Assert.DoesNotContain("#hash", url);
        Assert.DoesNotContain("&more", url);
        Assert.DoesNotContain("\n", url);
        var body = SupportLinks.DecodeQueryValue(url, "body");
        Assert.Contains("Line 1 & more\nLine 2 #hash ?query = value + plus — em dash", body);
        Assert.Contains(diagnostics, body);
        // labels/title must not be polluted by the body's & / = characters.
        Assert.Equal("bug", SupportLinks.DecodeQueryValue(url, "labels"));
        Assert.Equal("[Bug]: ", SupportLinks.DecodeQueryValue(url, "title"));
    }

    [Fact]
    public void StaticDestinations_AreTheExpectedPublicGitHubPages()
    {
        Assert.Equal("https://github.com/Revolx/HexVoiceAssistant", SupportLinks.RepositoryUrl);
        Assert.Equal("https://github.com/Revolx/HexVoiceAssistant/issues", SupportLinks.IssuesUrl);
        Assert.Equal("https://github.com/Revolx/HexVoiceAssistant/issues/new", SupportLinks.NewIssueUrl);
        Assert.Equal("https://github.com/Revolx/HexVoiceAssistant/releases", SupportLinks.ReleasesUrl);
        Assert.Equal("https://github.com/Revolx/HexVoiceAssistant/blob/main/docs/TROUBLESHOOTING.md", SupportLinks.TroubleshootingUrl);
        Assert.Equal("bug", SupportLinks.LabelFor(SupportIssueKind.Bug));
        Assert.Equal("enhancement", SupportLinks.LabelFor(SupportIssueKind.Feature));
        Assert.Equal("github.com/Revolx/HexVoiceAssistant/issues", SupportLinks.DescribeTarget(SupportLinks.IssuesUrl));
        Assert.Equal("none", SupportLinks.DescribeTarget(""));
    }

    [Fact]
    public void BugReport_WithoutDiagnostics_StillExplainsHowToPasteThem()
    {
        var body = SupportLinks.BuildIssueBody(SupportIssueKind.Bug, null);
        Assert.Contains("## Diagnostics", body);
        Assert.Contains("Copy diagnostics", body);
    }
}
