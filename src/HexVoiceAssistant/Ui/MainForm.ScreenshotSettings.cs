using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// 0.33 Settings -> Screenshots card (placed after Floating bubble, before Startup &amp; behavior): Screenshot tool
/// Built-in/ShareX pills and the Built-in-only "Ask what to capture" toggle. All changes save immediately.
/// </summary>
internal sealed partial class MainForm
{
    private const string ShareXDownloadUrl = "https://github.com/ShareX/ShareX/releases/latest";

    private ModernButton _screenshotToolBuiltInButton = null!;
    private ModernButton _screenshotToolShareXButton = null!;
    private ModernButton _screenshotGetShareXButton = null!;
    private ToggleSwitch _screenshotAskToggle = new();
    private Label _screenshotToolStateLabel = null!;
    private Label _screenshotShareXStatus = null!;
    private bool _screenshotUiSyncing;

    private CardPanel BuildScreenshotSettingsCard()
    {
        var card = new CardPanel { Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        var layout = NewCardLayout(card);
        AddCompactCardTitle(layout, "Screenshots", "Choose how Hex takes screenshots. These preferences are saved for this Windows user.");

        var toolLabel = MakeLabel("Screenshot tool", 9.25F, FontStyle.Bold);
        toolLabel.Margin = new Padding(0, 2, 0, 4);
        AddAutoRow(layout, toolLabel);

        _screenshotToolBuiltInButton = CreateScreenshotToolButton("Built-in", ScreenshotSettings.BuiltIn);
        _screenshotToolShareXButton = CreateScreenshotToolButton("ShareX", ScreenshotSettings.ShareX);
        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 2),
            Padding = new Padding(0),
        };
        buttons.Controls.Add(_screenshotToolBuiltInButton);
        buttons.Controls.Add(_screenshotToolShareXButton);
        _screenshotGetShareXButton = new ModernButton
        {
            Text = "Get ShareX",
            Kind = ButtonKind.Link,
            Size = new Size(110, 30),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
            AccessibleName = "Get ShareX",
            AccessibleDescription = "Open the official ShareX releases page on GitHub in your default browser.",
            Margin = new Padding(2, 3, 0, 0),
        };
        _screenshotGetShareXButton.Click += (_, _) => OnGetShareXClicked();
        buttons.Controls.Add(_screenshotGetShareXButton);
        AddAutoRow(layout, buttons);

        _screenshotToolStateLabel = MakeLabel(string.Empty, 8.5F, FontStyle.Regular, "muted");
        _screenshotToolStateLabel.AutoSize = false;
        _screenshotToolStateLabel.Dock = DockStyle.Fill;
        _screenshotToolStateLabel.Height = 18;
        _screenshotToolStateLabel.Margin = new Padding(0, 0, 0, 0);
        AddAutoRow(layout, _screenshotToolStateLabel);

        _screenshotShareXStatus = MakeLabel(string.Empty, 8.5F, FontStyle.Regular, "muted");
        _screenshotShareXStatus.AutoSize = false;
        _screenshotShareXStatus.Dock = DockStyle.Fill;
        _screenshotShareXStatus.Height = 18;
        _screenshotShareXStatus.Margin = new Padding(0, 0, 0, 4);
        AddAutoRow(layout, _screenshotShareXStatus);

        var helper = MakeLabel("Built-in captures each screen, All monitors or to the clipboard. ShareX opens ShareX's region-capture window for immediate and delayed screenshots. Screenshot all monitors and Copy screenshot to clipboard always stay built-in.", 8.5F, FontStyle.Regular, "muted");
        helper.AutoSize = false;
        helper.Dock = DockStyle.Fill;
        helper.Height = 36;
        helper.Margin = new Padding(0, 0, 0, 6);
        AddAutoRow(layout, helper);

        _screenshotAskToggle.AccessibleName = "Ask what to capture";
        _screenshotAskToggle.CheckedChanged += OnScreenshotAskToggleChanged;
        AddAutoRow(layout, MakeCompactToggleRow(
            "Ask what to capture",
            "Built-in only: choose a screen first. Off captures the active monitor immediately. ShareX handles its own capture UI.",
            _screenshotAskToggle));

        RefreshScreenshotSettingsUi();
        return card;
    }

    private ModernButton CreateScreenshotToolButton(string text, string value)
    {
        var button = new ModernButton
        {
            Text = text,
            Kind = ButtonKind.Secondary,
            Size = new Size(146, 36),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
            AccessibleName = "Screenshot tool " + text,
            Margin = new Padding(0, 0, 10, 0),
            Tag = value,
        };
        button.Click += (_, _) => OnScreenshotToolClicked(value);
        return button;
    }

    private void OnScreenshotToolClicked(string tool)
    {
        if (_screenshotUiSyncing || _maintenanceBusy || _shutdownStarted) return;
        tool = ScreenshotSettings.NormalizeTool(tool);
        if (tool == ScreenshotSettings.ShareX && string.IsNullOrWhiteSpace(ShareXSupport.FindExecutable()))
        {
            // ShareX missing: clicking the option must NOT select it — open the download page and explain inline.
            var opened = OpenShareXDownloadPage();
            RefreshScreenshotSettingsUi();
            _screenshotShareXStatus.Text = opened
                ? "ShareX isn't installed — opened the ShareX download page."
                : "ShareX isn't installed. Could not open the download page — visit github.com/ShareX/ShareX/releases/latest.";
            AppLog.Info("SCREENSHOT_SHAREX_MISSING: opened=" + (opened ? "true" : "false"));
            return;
        }
        if (ScreenshotSettings.NormalizeTool(_settings.ScreenshotTool) == tool)
        {
            RefreshScreenshotSettingsUi();
            return;
        }
        _settings.ScreenshotTool = tool;
        SaveSettings();
        AppLog.Info("SCREENSHOT_TOOL: " + tool);
        RefreshScreenshotSettingsUi();
    }

    private void OnGetShareXClicked()
    {
        if (_screenshotUiSyncing || _maintenanceBusy || _shutdownStarted) return;
        var opened = OpenShareXDownloadPage();
        AppLog.Info("SCREENSHOT_GET_SHAREX: opened=" + (opened ? "true" : "false"));
        if (string.IsNullOrWhiteSpace(ShareXSupport.FindExecutable()))
        {
            _screenshotShareXStatus.Text = opened
                ? "ShareX isn't installed — opened the ShareX download page."
                : "ShareX isn't installed. Could not open the download page — visit github.com/ShareX/ShareX/releases/latest.";
        }
    }

    /// <summary>Opens the official ShareX releases page in the default browser; test seam logs only.</summary>
    private static bool OpenShareXDownloadPage()
    {
        if (string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_E2E_OPEN_URL_DRY_RUN"), "1", StringComparison.Ordinal))
        {
            AppLog.Info("OPEN_URL_DRY_RUN url=" + ShareXDownloadUrl);
            return true;
        }
        try
        {
            Process.Start(new ProcessStartInfo(ShareXDownloadUrl) { UseShellExecute = true });
            AppLog.Info("OPEN_URL url=" + ShareXDownloadUrl);
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or PlatformNotSupportedException or IOException)
        {
            AppLog.Warn("OPEN_URL_FAILED: " + ex.Message);
            return false;
        }
    }

    /// <summary>Uppercase eyebrow heading above a Settings group (SHORTCUTS, LISTENING, SCREENSHOTS, APPLICATION).</summary>
    private Label MakeSettingsSectionLabel(string text)
    {
        var label = MakeLabel(text, 8.25F, FontStyle.Bold, "accent");
        label.AutoSize = false;
        label.Height = 24;
        label.Margin = new Padding(2, 12, 0, 6);
        label.TextAlign = ContentAlignment.BottomLeft;
        label.UseMnemonic = false;
        label.Padding = new Padding(2, 0, 0, 0);
        return label;
    }

    private void OnScreenshotAskToggleChanged(object? sender, EventArgs e)
    {
        if (_screenshotUiSyncing) return;
        if (_settings.ScreenshotAskWhatToCapture == _screenshotAskToggle.Checked) return;
        _settings.ScreenshotAskWhatToCapture = _screenshotAskToggle.Checked;
        SaveSettings();
        AppLog.Info("SCREENSHOT_ASK: " + (_settings.ScreenshotAskWhatToCapture ? "on" : "off"));
        RefreshScreenshotSettingsUi();
    }

    private void RefreshScreenshotSettingsUi()
    {
        if (_screenshotToolBuiltInButton is null || _screenshotAskToggle is null) return;
        var previous = _screenshotUiSyncing;
        _screenshotUiSyncing = true;
        try
        {
            var sharexPath = ShareXSupport.FindExecutable();
            var sharexAvailable = !string.IsNullOrWhiteSpace(sharexPath);
            var tool = ScreenshotSettings.NormalizeTool(_settings.ScreenshotTool);
            var builtInSelected = tool == ScreenshotSettings.BuiltIn;
            var sharexSelected = tool == ScreenshotSettings.ShareX;

            _screenshotToolBuiltInButton.Kind = builtInSelected ? ButtonKind.Primary : ButtonKind.Secondary;
            _screenshotToolBuiltInButton.AccessibleDescription = builtInSelected ? "Selected" : "Not selected";
            _screenshotToolBuiltInButton.Invalidate();

            _screenshotToolShareXButton.Kind = sharexSelected ? ButtonKind.Primary : ButtonKind.Secondary;
            // 0.35: the ShareX option stays clickable when ShareX is missing — clicking opens the download page
            // (never selects ShareX). The pill is only disabled while maintenance/shutdown is in progress.
            _screenshotToolShareXButton.Enabled = !_maintenanceBusy && !_shutdownStarted;
            _screenshotToolShareXButton.AccessibleDescription = (sharexSelected ? "Selected" : "Not selected") +
                (sharexAvailable ? string.Empty : "; ShareX not installed: click to open the ShareX download page");
            _screenshotToolShareXButton.Invalidate();
            if (_screenshotGetShareXButton is not null)
            {
                _screenshotGetShareXButton.Enabled = !_maintenanceBusy && !_shutdownStarted;
            }

            _screenshotToolStateLabel.Text = "Current screenshot tool: " + tool;
            if (sharexAvailable)
            {
                var version = TryReadShareXVersion(sharexPath!);
                _screenshotShareXStatus.Text = "ShareX detected: " + sharexPath + (version is null ? string.Empty : " (version " + version + ")");
            }
            else if (sharexSelected)
            {
                _screenshotShareXStatus.Text = "ShareX not found. Screenshots will fail until ShareX is installed or you choose Built-in.";
            }
            else
            {
                _screenshotShareXStatus.Text = "ShareX not found. Install ShareX to use it as the screenshot tool.";
            }

            _screenshotAskToggle.Enabled = builtInSelected && !_maintenanceBusy && !_shutdownStarted;
            _screenshotAskToggle.Checked = _settings.ScreenshotAskWhatToCapture;
        }
        finally
        {
            _screenshotUiSyncing = previous;
        }
    }

    private static string? TryReadShareXVersion(string path)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            var version = !string.IsNullOrWhiteSpace(info.ProductVersion) ? info.ProductVersion : info.FileVersion;
            return string.IsNullOrWhiteSpace(version) ? null : version.Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or FileNotFoundException)
        {
            return null;
        }
    }
}
