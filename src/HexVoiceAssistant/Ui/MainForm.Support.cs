using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// 0.48 Support page: GitHub ticket/feature links, a safe diagnostics preview/copy, and explicit GitHub release
/// download totals. Nothing here posts to GitHub or fetches stats on page open; the app only opens prefilled public
/// GitHub URLs in the default browser and the downloads lookup runs only when Refresh GitHub downloads is clicked.
/// </summary>
internal sealed partial class MainForm
{
    private const string SupportDiagnosticsCopiedStatus = "Copied — review before sharing";
    private const string SupportDownloadsIdleText = "Not checked yet. Choose Refresh GitHub downloads to read public GitHub release downloads. Nothing is fetched automatically.";

    private readonly ModernButton _supportReportButton = new() { Text = "Report a problem", AccessibleName = "Report a problem", Kind = ButtonKind.Primary, Size = new Size(160, 38), Margin = new Padding(0, 0, 8, 8), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _supportRequestButton = new() { Text = "Request a feature", AccessibleName = "Request a feature", Kind = ButtonKind.Secondary, Size = new Size(170, 38), Margin = new Padding(0, 0, 8, 8), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _supportBrowseButton = new() { Text = "Browse issues", AccessibleName = "Browse issues", Kind = ButtonKind.Secondary, Size = new Size(130, 38), Margin = new Padding(0, 0, 8, 8), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _supportCopyDiagnosticsButton = new() { Text = "Copy diagnostics", AccessibleName = "Copy diagnostics", Kind = ButtonKind.Primary, Size = new Size(154, 38), Margin = new Padding(0, 0, 8, 8), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _supportRefreshDiagnosticsButton = new() { Text = "Refresh diagnostics", AccessibleName = "Refresh diagnostics", Kind = ButtonKind.Secondary, Size = new Size(164, 38), Margin = new Padding(0, 0, 8, 8), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _supportRefreshDownloadsButton = new() { Text = "Refresh GitHub downloads", AccessibleName = "Refresh GitHub downloads", Kind = ButtonKind.Secondary, Size = new Size(206, 38), Margin = new Padding(0, 0, 8, 8), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };

    private Label? _supportDiagnosticsPreview;
    private Label? _supportDiagnosticsStatus;
    private Label? _supportDownloadsSummary;
    private string _supportDiagnosticsText = string.Empty;
    private bool _supportUiBuilt;
    private bool _supportDownloadsBusy;
    private int _supportDownloadsGeneration;

    private void BuildSupportPage()
    {
        var page = CreatePage("Support");

        // 1. Help & feedback: public GitHub Issues links, never auto-posted.
        var help = new CardPanel { Height = 300, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        help.AccessibleName = "Help & feedback";
        var helpLayout = NewCardLayout(help);
        AddCardTitle(helpLayout, "Help & feedback", "Tickets and feature requests go through GitHub Issues. Hex never posts for you.");
        AddAutoRow(helpLayout, SupportParagraph("GitHub Issues are public and need a free GitHub account — there is no anonymous ticket backend. Choosing a button below opens a prefilled GitHub page in your default browser; you review and edit it, then submit it yourself. Nothing is posted automatically."));
        AddAutoRow(helpLayout, SupportParagraph("Prefer not to use GitHub? Copy the safe diagnostics below and share them wherever you prefer. Issues are public — don't add private details."));
        _supportReportButton.Click += OnSupportReportProblem;
        _supportRequestButton.Click += OnSupportRequestFeature;
        _supportBrowseButton.Click += OnSupportBrowseIssues;
        AddAutoRow(helpLayout, MakeButtonRow(_supportReportButton, _supportRequestButton, _supportBrowseButton));
        page.Controls.Add(help);

        // 2. Diagnostics: read-only allowlisted safe preview + copy/refresh.
        var diagnostics = new CardPanel { Height = 430, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        diagnostics.AccessibleName = "Diagnostics";
        var diagnosticsLayout = NewCardLayout(diagnostics);
        AddCardTitle(diagnosticsLayout, "Diagnostics", "Safe environment details you can copy into a ticket. Review the preview before sharing.");
        AddAutoRow(diagnosticsLayout, SupportParagraph("Only safe environment details are included: app name/version, Windows version and architecture, edition, install type, speech engine, activation mode, silence grace, wake matching, speaker guard and theme. Wake/stop phrases, microphone names, Pro codes, transcripts, logs, usernames and file paths are never included."));
        _supportDiagnosticsPreview = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(620, 0),
            Font = new Font("Consolas", 8.75F, FontStyle.Regular, GraphicsUnit.Point),
            UseMnemonic = false,
            Margin = new Padding(0, 4, 0, 8),
            AccessibleDescription = "Safe diagnostics preview; copy it into a GitHub issue if useful.",
        };
        AddAutoRow(diagnosticsLayout, _supportDiagnosticsPreview);
        _supportCopyDiagnosticsButton.Click += OnSupportCopyDiagnostics;
        _supportRefreshDiagnosticsButton.Click += OnSupportRefreshDiagnostics;
        AddAutoRow(diagnosticsLayout, MakeButtonRow(_supportCopyDiagnosticsButton, _supportRefreshDiagnosticsButton));
        _supportDiagnosticsStatus = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, "muted");
        _supportDiagnosticsStatus.Margin = new Padding(0, 2, 0, 0);
        AddAutoRow(diagnosticsLayout, _supportDiagnosticsStatus);
        page.Controls.Add(diagnostics);

        // 3. GitHub downloads: explicit refresh only (no automatic network on page open).
        var downloads = new CardPanel { Height = 300, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        downloads.AccessibleName = "GitHub downloads";
        var downloadsLayout = NewCardLayout(downloads);
        AddCardTitle(downloadsLayout, "GitHub downloads", "Public GitHub release download totals, checked only when you ask. Not a live user count.");
        _supportDownloadsSummary = SupportParagraph(SupportDownloadsIdleText);
        AddAutoRow(downloadsLayout, _supportDownloadsSummary);
        _supportRefreshDownloadsButton.Click += OnSupportRefreshDownloads;
        AddAutoRow(downloadsLayout, MakeButtonRow(_supportRefreshDownloadsButton));
        AddAutoRow(downloadsLayout, SupportParagraph("Counts GitHub release assets whose file name ends in .exe only. GitHub downloads are not installs or active users, and they do not include Microsoft Store installs. Store installs and usage live in Microsoft Partner Center → Analytics (not public and not shown in the app). Hex collects no usage telemetry.", 8.5F));
        page.Controls.Add(downloads);

        _supportUiBuilt = true;
        RefreshSupportDiagnostics(announce: false);
    }

    private static Label SupportParagraph(string text, float size = 8.75F)
    {
        var label = MakeLabel(text, size, FontStyle.Regular, "muted");
        label.AutoSize = true;
        label.MaximumSize = new Size(620, 0);
        label.Margin = new Padding(0, 0, 0, 8);
        label.UseMnemonic = false;
        return label;
    }

    /// <summary>Refreshes the safe diagnostics preview (and its text used by Report a problem). Never touches the network.</summary>
    private void RefreshSupportDiagnostics(bool announce)
    {
        if (!_supportUiBuilt || _supportDiagnosticsPreview is null || IsDisposed) return;
        _supportDiagnosticsText = SupportDiagnostics.CollectAndBuild(_settings, _portable);
        _supportDiagnosticsPreview.Text = _supportDiagnosticsText;
        if (announce)
        {
            SetSupportDiagnosticsStatus("Diagnostics refreshed.", "muted");
            AppLog.Info("SUPPORT_DIAGNOSTICS_REFRESHED");
        }
        RelayoutSupportPage();
    }

    /// <summary>Page-open refresh: update the diagnostics snapshot from the current state; GitHub stats are NOT fetched here.</summary>
    private void RefreshSupportUi()
    {
        if (!_supportUiBuilt) return;
        RefreshSupportDiagnostics(announce: false);
    }

    private void SetSupportDiagnosticsStatus(string text, string tag)
    {
        if (_supportDiagnosticsStatus is null) return;
        _supportDiagnosticsStatus.Text = text;
        _supportDiagnosticsStatus.Tag = tag;
        _supportDiagnosticsStatus.ForeColor = tag switch
        {
            "danger" => _palette.Danger,
            "success" => _palette.Success,
            "warning" => _palette.Warning,
            "accent" => _palette.Accent,
            _ => _palette.TextSecondary,
        };
    }

    private void SetSupportDownloadsSummary(string text, string tag)
    {
        if (_supportDownloadsSummary is null) return;
        _supportDownloadsSummary.Text = text;
        _supportDownloadsSummary.Tag = tag;
        _supportDownloadsSummary.ForeColor = tag switch
        {
            "danger" => _palette.Danger,
            "success" => _palette.Success,
            "warning" => _palette.Warning,
            "accent" => _palette.Accent,
            _ => _palette.TextSecondary,
        };
        RelayoutSupportPage();
    }

    private void RelayoutSupportPage()
    {
        if (IsDisposed || !IsHandleCreated || _pageSwitchInProgress) return;
        if (!_pages.TryGetValue("Support", out var page) || page is null || page.IsDisposed || !page.Visible) return;
        _pageLayoutCache.Remove(page);
        LayoutPageCore(page, force: true);
    }

    private void OnSupportReportProblem(object? sender, EventArgs e)
    {
        RefreshSupportDiagnostics(announce: false);
        AppLog.Info("SUPPORT_ACTION: action=report-problem; label=" + SupportLinks.BugLabel);
        OpenSupportUrl(SupportLinks.BuildBugReportUrl(_supportDiagnosticsText), "report-problem");
    }

    private void OnSupportRequestFeature(object? sender, EventArgs e)
    {
        AppLog.Info("SUPPORT_ACTION: action=request-feature; label=" + SupportLinks.EnhancementLabel);
        OpenSupportUrl(SupportLinks.BuildFeatureRequestUrl(), "request-feature");
    }

    private void OnSupportBrowseIssues(object? sender, EventArgs e)
    {
        AppLog.Info("SUPPORT_ACTION: action=browse-issues");
        OpenSupportUrl(SupportLinks.IssuesUrl, "browse-issues");
    }

    /// <summary>
    /// Opens a public GitHub URL in the default browser. In quiet harness runs (HEXVOICE_E2E_OPEN_URL_DRY_RUN=1) only
    /// the URL is logged, so the prefilled issue body can be asserted without opening a browser. Normal logs carry
    /// only source metadata, not the encoded body/URL.
    /// </summary>
    private bool OpenSupportUrl(string url, string source)
    {
        if (string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_E2E_OPEN_URL_DRY_RUN"), "1", StringComparison.Ordinal))
        {
            AppLog.Info("OPEN_URL_DRY_RUN url=" + url);
            AppLog.Info("SUPPORT_OPEN_DRY_RUN source=" + source + "; url=" + url);
            return true;
        }
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            AppLog.Info("SUPPORT_OPEN: source=" + source + "; target=" + SupportLinks.DescribeTarget(url));
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException or IOException)
        {
            AppLog.Warn("SUPPORT_OPEN_FAILED: source=" + source + "; " + ex.GetType().Name + ": " + ex.Message);
            if (!IsDisposed)
                ShowErrorMessage("Could not open GitHub", "The browser could not be opened. Copy the diagnostics instead, or visit " + SupportLinks.IssuesUrl + " in your browser.");
            return false;
        }
    }

    private void OnSupportCopyDiagnostics(object? sender, EventArgs e)
    {
        RefreshSupportDiagnostics(announce: false);
        if (string.IsNullOrEmpty(_supportDiagnosticsText)) return;
        var copied = false;
        try
        {
            Clipboard.SetText(_supportDiagnosticsText);
            copied = true;
        }
        catch (Exception)
        {
            copied = false;
        }
        if (copied)
        {
            SetSupportDiagnosticsStatus(SupportDiagnosticsCopiedStatus, "success");
            AppLog.Info("SUPPORT_DIAGNOSTICS_COPIED chars=" + _supportDiagnosticsText.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        else
        {
            SetSupportDiagnosticsStatus("Could not copy diagnostics. Select the preview text and copy it instead.", "danger");
            AppLog.Warn("SUPPORT_DIAGNOSTICS_COPY_FAILED");
        }
        RelayoutSupportPage();
    }

    private void OnSupportRefreshDiagnostics(object? sender, EventArgs e)
    {
        RefreshSupportDiagnostics(announce: true);
    }

    /// <summary>Explicit GitHub downloads refresh. No automatic network on page open; one short request per click.</summary>
    private async void OnSupportRefreshDownloads(object? sender, EventArgs e)
    {
        if (_supportDownloadsBusy || IsDisposed || _shutdownStarted || _supportRefreshDownloadsButton is null) return;
        _supportDownloadsBusy = true;
        var generation = ++_supportDownloadsGeneration;
        _supportRefreshDownloadsButton.Enabled = false;
        SetSupportDownloadsSummary("Checking GitHub releases...", "muted");
        AppLog.Info("COMMUNITY_STATS_REQUESTED");
        try
        {
            var stats = await CommunityStatsService.FetchAsync(_lifetimeCts.Token);
            if (IsDisposed || generation != _supportDownloadsGeneration) return;
            SetSupportDownloadsSummary(CommunityStatsService.FormatSummary(stats), stats.ReleaseCount == 0 ? "muted" : "success");
            AppLog.Info("COMMUNITY_STATS_UI: releases=" + stats.ReleaseCount.ToString(System.Globalization.CultureInfo.InvariantCulture) + "; exeDownloads=" + stats.ExeDownloads.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (OperationCanceledException) when (_lifetimeCts.IsCancellationRequested)
        {
            return;
        }
        catch (CommunityStatsException ex)
        {
            if (IsDisposed || generation != _supportDownloadsGeneration) return;
            SetSupportDownloadsSummary("Couldn't load GitHub downloads. " + ex.Message, "warning");
            AppLog.Warn("COMMUNITY_STATS_UI_FAILED: reason=" + ex.Reason);
        }
        catch (Exception ex)
        {
            if (IsDisposed || generation != _supportDownloadsGeneration) return;
            SetSupportDownloadsSummary("Couldn't load GitHub downloads. Try again in a moment.", "warning");
            AppLog.Warn("COMMUNITY_STATS_UI_FAILED: reason=unexpected; " + ex.GetType().Name);
        }
        finally
        {
            if (!IsDisposed && generation == _supportDownloadsGeneration)
            {
                _supportDownloadsBusy = false;
                _supportRefreshDownloadsButton.Enabled = true;
            }
        }
    }
}
