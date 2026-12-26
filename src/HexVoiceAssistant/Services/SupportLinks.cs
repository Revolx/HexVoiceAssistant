using System.Text;

namespace HexVoiceAssistant;

public enum SupportIssueKind { Bug, Feature }

/// <summary>
/// 0.48 Support page links. Everything here is pure string building: opening a GitHub new-issue URL is just a normal
/// browser navigation; Hex has no token, never posts by itself and there is no anonymous ticket backend.
/// </summary>
public static class SupportLinks
{
    public const string RepositoryUrl = "https://github.com/Revolx/HexVoiceAssistant";
    public const string IssuesUrl = RepositoryUrl + "/issues";
    public const string NewIssueUrl = RepositoryUrl + "/issues/new";
    public const string ReleasesUrl = RepositoryUrl + "/releases";
    public const string TroubleshootingUrl = RepositoryUrl + "/blob/main/docs/TROUBLESHOOTING.md";

    public const string BugLabel = "bug";
    public const string EnhancementLabel = "enhancement";
    public const string BugTitle = "[Bug]: ";
    public const string FeatureTitle = "[Feature]: ";

    public static string LabelFor(SupportIssueKind kind) => kind == SupportIssueKind.Bug ? BugLabel : EnhancementLabel;

    public static string TitleFor(SupportIssueKind kind) => kind == SupportIssueKind.Bug ? BugTitle : FeatureTitle;

    /// <summary>Public, prefilled GitHub new-issue URL. GitHub requires a free account to submit; the app only opens it.</summary>
    public static string BuildIssueUrl(SupportIssueKind kind, string? diagnostics = null)
    {
        var query = "labels=" + Uri.EscapeDataString(LabelFor(kind))
            + "&title=" + Uri.EscapeDataString(TitleFor(kind))
            + "&body=" + Uri.EscapeDataString(BuildIssueBody(kind, diagnostics));
        return NewIssueUrl + "?" + query;
    }

    public static string BuildIssueBody(SupportIssueKind kind, string? diagnostics = null)
    {
        if (kind == SupportIssueKind.Feature)
        {
            return string.Join("\n", new[]
            {
                "## What would you like?",
                "",
                "<!-- Describe the feature or improvement you would like to see. -->",
                "",
                "## Why is it useful?",
                "",
                "<!-- What problem would it solve, or what would it make easier? -->",
                "",
                "## Anything else?",
                "",
                "<!-- Optional: examples, alternatives or screenshots. Please do not include private details. -->",
            });
        }

        var block = string.IsNullOrWhiteSpace(diagnostics)
            ? "<!-- Paste safe diagnostics from Hex Voice Assistant -> Support -> Copy diagnostics here. -->"
            : diagnostics!.Trim();
        return string.Join("\n", new[]
        {
            "## What happened",
            "",
            "<!-- Describe what went wrong and what you expected to happen instead. -->",
            "",
            "## Steps to reproduce",
            "",
            "1. ",
            "2. ",
            "3. ",
            "",
            "## Diagnostics",
            "",
            "```text",
            block,
            "```",
            "",
            "<!-- GitHub Issues are public. Please review this issue before submitting, and do not include wake/stop phrases, microphone names, Pro codes, transcripts, logs, usernames or file paths. -->",
        });
    }

    public static string BuildBugReportUrl(string? diagnostics) => BuildIssueUrl(SupportIssueKind.Bug, diagnostics);

    public static string BuildFeatureRequestUrl() => BuildIssueUrl(SupportIssueKind.Feature);

    /// <summary>Escapes a title/body for display in logs without logging the full URL (used outside the dry-run seam).</summary>
    internal static string DescribeTarget(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "none";
        try
        {
            var uri = new Uri(url);
            return uri.Host + uri.AbsolutePath;
        }
        catch (UriFormatException)
        {
            return "invalid";
        }
    }

    internal static string DecodeQueryValue(string url, string key)
    {
        // Small helper for tests/diagnostics: returns the decoded query value for key, or empty when absent.
        var index = url.IndexOf('?');
        if (index < 0) return string.Empty;
        foreach (var pair in url[(index + 1)..].Split('&'))
        {
            var equals = pair.IndexOf('=');
            if (equals <= 0) continue;
            if (string.Equals(Uri.UnescapeDataString(pair[..equals]), key, StringComparison.Ordinal))
                return Uri.UnescapeDataString(pair[(equals + 1)..]);
        }
        return string.Empty;
    }
}
