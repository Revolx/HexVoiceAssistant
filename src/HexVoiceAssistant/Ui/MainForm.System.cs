using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal sealed partial class MainForm
{
    private readonly NavButton _navSystem = new() { Text = "System", Glyph = "\uE770" };
    private readonly ModernButton _systemRefreshButton = new()
    {
        Text = "Refresh now",
        Kind = ButtonKind.Secondary,
        Size = new Size(128, 36),
        Margin = new Padding(12, 0, 0, 0),
        Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
    };

    private CardGridPanel _systemCardGrid = null!;
    private Label _systemTimeLabel = null!;
    private Label _systemDateLabel = null!;
    private Label _systemUptimeLabel = null!;
    private Label _systemNetworkLabel = null!;
    private Label _systemBatteryLabel = null!;
    private Label _systemUpdatedLabel = null!;
    private Label _systemMemoryLabel = null!;
    private Label _systemDriveLabel = null!;
    private Label _systemPcNameLabel = null!;
    private Label _systemOsLabel = null!;
    private Label _systemArchLabel = null!;
    private Label _systemRuntimeLabel = null!;
    private Label _systemAppVersionLabel = null!;
    private Label _systemDisplayLabel = null!;

    // Live dashboard state: one 1-second WinForms timer, started only while the System page is on screen and the
    // window is visible (never while hidden to tray or minimized), and disposed with the form.
    private System.Windows.Forms.Timer? _systemTimer;
    private SystemPageSnapshot? _systemSnapshot;
    private int _systemRefreshCount;
    private bool _systemTickLogging;

    /// <summary>
    /// Builds the read-only "System" (This PC) page: a live clock/uptime/network/battery card, resource usage
    /// (memory + system drive), About this PC, and a small pointer to the built-in voice controls. The cards sit in
    /// the shared responsive card grid: one column at 980/1080, two columns (This PC | About, Resources | Voice)
    /// on wide screens.
    /// </summary>
    private void BuildSystemPage()
    {
        var page = CreatePage("System");
        _systemTickLogging = string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_E2E_SYSTEM_TICKS"), "1", StringComparison.Ordinal);
        var grid = new CardGridPanel { Width = 760 };
        _systemCardGrid = grid;

        // ----- This PC: clock, date, uptime, network, battery + Refresh now -----
        var thisPc = new CardPanel { Height = 320, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        thisPc.AccessibleName = "This PC";
        var thisPcLayout = NewCardLayout(thisPc);
        AddAutoRow(thisPcLayout, MakeSystemCardHeader("This PC", "Live readings from this computer.", _systemRefreshButton));

        _systemTimeLabel = MakeLabel("--:--:-- --", 22F, FontStyle.Bold);
        _systemTimeLabel.Margin = new Padding(0, 8, 0, 0);
        _systemTimeLabel.AccessibleDescription = "Current local time.";
        AddAutoRow(thisPcLayout, _systemTimeLabel);
        _systemDateLabel = MakeLabel(string.Empty, 10.5F, FontStyle.Regular, "muted");
        _systemDateLabel.Margin = new Padding(0, 0, 0, 8);
        _systemDateLabel.AccessibleDescription = "Today's date.";
        AddAutoRow(thisPcLayout, _systemDateLabel);

        var liveFacts = MakeSystemFactTable();
        _systemUptimeLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemUptimeLabel.AccessibleDescription = "How long this PC has been running.";
        AddSystemFact(liveFacts, "Uptime", _systemUptimeLabel);
        _systemNetworkLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemNetworkLabel.AccessibleDescription = "Active IPv4 network addresses for this PC.";
        AddSystemFact(liveFacts, "IPv4 address", _systemNetworkLabel);
        _systemBatteryLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemBatteryLabel.AccessibleDescription = "Battery charge and power source, when a battery is present.";
        AddSystemFact(liveFacts, "Battery", _systemBatteryLabel);
        AddAutoRow(thisPcLayout, liveFacts);

        _systemUpdatedLabel = MakeLabel(string.Empty, 8.5F, FontStyle.Regular, "muted");
        _systemUpdatedLabel.Margin = new Padding(0, 8, 0, 0);
        AddAutoRow(thisPcLayout, _systemUpdatedLabel);

        // ----- Resources: memory + system drive -----
        var resources = new CardPanel { Height = 190, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        resources.AccessibleName = "Resources";
        var resourcesLayout = NewCardLayout(resources);
        AddCardTitle(resourcesLayout, "Resources", "Memory and storage as reported by Windows.");
        var resourceFacts = MakeSystemFactTable();
        _systemMemoryLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemMemoryLabel.AccessibleDescription = "Physical memory in use out of the total installed.";
        AddSystemFact(resourceFacts, "Memory", _systemMemoryLabel);
        _systemDriveLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemDriveLabel.AccessibleDescription = "Free and total space on the drive Windows is installed on.";
        AddSystemFact(resourceFacts, "System drive", _systemDriveLabel);
        AddAutoRow(resourcesLayout, resourceFacts);
        var resourcesNote = MakeLabel("Read-only: nothing on this page changes your PC.", 8.5F, FontStyle.Regular, "muted");
        resourcesNote.Margin = new Padding(0, 8, 0, 0);
        AddAutoRow(resourcesLayout, resourcesNote);

        // ----- About this PC: name, Windows, architecture, runtime, app version, display -----
        var about = new CardPanel { Height = 300, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        about.AccessibleName = "About this PC";
        var aboutLayout = NewCardLayout(about);
        AddCardTitle(aboutLayout, "About this PC", "Read-only details about this Windows PC.");
        var aboutFacts = MakeSystemFactTable();
        _systemPcNameLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        AddSystemFact(aboutFacts, "Computer name", _systemPcNameLabel);
        _systemOsLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        AddSystemFact(aboutFacts, "Windows", _systemOsLabel);
        _systemArchLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        AddSystemFact(aboutFacts, "Architecture", _systemArchLabel);
        _systemRuntimeLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        AddSystemFact(aboutFacts, ".NET runtime", _systemRuntimeLabel);
        _systemAppVersionLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        AddSystemFact(aboutFacts, "App version", _systemAppVersionLabel);
        _systemDisplayLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        AddSystemFact(aboutFacts, "Display", _systemDisplayLabel);
        AddAutoRow(aboutLayout, aboutFacts);

        // ----- Voice & windows: pointer to the built-in voice controls (no duplication of that card) -----
        var voice = new CardPanel { Height = 170, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        voice.AccessibleName = "Voice and windows";
        var voiceLayout = NewCardLayout(voice);
        AddCardTitle(voiceLayout, "Voice & windows", "System controls are part of Hex's built-in voice commands.");
        var voiceBody = MakeLabel("Commands → Voice controls lists the built-in media, volume, power and app controls. Try “volume up”, “mute” or “lock my computer” — they work without setup.", 9.25F, FontStyle.Regular);
        voiceBody.AutoSize = true;
        voiceBody.MaximumSize = new Size(560, 0);
        AddAutoRow(voiceLayout, voiceBody);
        var voiceNote = MakeLabel("The System page itself is read-only and never sends commands.", 8.5F, FontStyle.Regular, "muted");
        voiceNote.Margin = new Padding(0, 8, 0, 0);
        AddAutoRow(voiceLayout, voiceNote);

        grid.AddCard(thisPc);
        grid.AddCard(resources);
        grid.AddCard(about);
        grid.AddCard(voice);
        // Single column (980/1080): This PC → Resources → About → Voice & windows.
        // Wide (two columns): This PC | About this PC, then Resources | Voice & windows.
        grid.SetWideOrder(thisPc, about, resources, voice);
        page.Controls.Add(grid);

        _systemRefreshButton.Click += (_, _) => RefreshSystemSnapshot(manual: true);
        // Window state (minimized/restored) only drives the live timer: restart + immediate refresh on restore.
        Resize += (_, _) => SyncSystemTimer(refreshIfStarting: true);
        Disposed += (_, _) => DisposeSystemTimer();
    }

    private static TableLayoutPanel MakeSystemFactTable()
    {
        var facts = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 0, Margin = new Padding(0), Padding = new Padding(0) };
        facts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return facts;
    }

    /// <summary>Card heading row with an optional right-aligned action button (used for Refresh now on This PC).</summary>
    private static TableLayoutPanel MakeSystemCardHeader(string title, string description, Control? action)
    {
        var header = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, 2), Padding = new Padding(0) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var heading = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0), Padding = new Padding(0) };
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        heading.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        heading.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var titleLabel = MakeLabel(title, 11.5F, FontStyle.Bold);
        titleLabel.Margin = new Padding(0, 0, 0, 2);
        var body = MakeLabel(description, 9F, FontStyle.Regular, "muted");
        heading.Controls.Add(titleLabel, 0, 0);
        heading.Controls.Add(body, 0, 1);
        header.Controls.Add(heading, 0, 0);
        if (action is not null)
        {
            action.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            action.Margin = new Padding(12, 0, 0, 0);
            header.Controls.Add(action, 1, 0);
        }
        return header;
    }

    /// <summary>Adds one caption/value row to a facts table. Captions are muted; values are normal text labels.</summary>
    private static void AddSystemFact(TableLayoutPanel facts, string caption, Label value)
    {
        var row = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, 4), Padding = new Padding(0) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var captionLabel = MakeLabel(caption, 8.75F, FontStyle.Regular, "muted");
        captionLabel.Margin = new Padding(0, 2, 14, 0);
        value.AutoSize = true;
        value.MaximumSize = new Size(520, 0);
        value.Margin = new Padding(0);
        row.Controls.Add(captionLabel, 0, 0);
        row.Controls.Add(value, 1, 0);
        var index = facts.RowCount;
        facts.RowCount = index + 1;
        facts.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        facts.Controls.Add(row, 0, index);
    }

    /// <summary>Records a fresh snapshot and updates every System label in place (UI thread only).</summary>
    private void RefreshSystemSnapshot(bool manual = false)
    {
        if (IsDisposed || _systemTimeLabel is null) return;
        SystemPageSnapshot? snapshot = null;
        try { snapshot = SystemPageProvider.Capture(); }
        catch (Exception ex) { AppLog.Warn("SYSTEM_INFO_FAILED: " + ex.GetType().Name); }
        ApplySystemSnapshot(snapshot);
        _systemRefreshCount++;
        if (_systemTickLogging)
        {
            // Test-only seam (HEXVOICE_E2E_SYSTEM_TICKS=1): lets the harness prove the timer pauses off-page.
            AppLog.Info("SYSTEM_REFRESH: " + _systemRefreshCount);
            if (manual) AppLog.Info("SYSTEM_REFRESH_MANUAL: " + _systemRefreshCount);
        }
        // Texts changed (clock digits, memory/disk numbers): refit the visible System page without disturbing others.
        if (_interfaceReady && _currentPageName == "System" && Visible) RelayoutCurrentPage();
    }

    private void ApplySystemSnapshot(SystemPageSnapshot? snapshot)
    {
        if (_systemTimeLabel is null) return;
        _systemSnapshot = snapshot;
        if (snapshot is null)
        {
            _systemTimeLabel.Text = "--:--:-- --";
            _systemDateLabel.Text = "System readings unavailable.";
            _systemUptimeLabel.Text = "Unavailable";
            _systemNetworkLabel.Text = "Unavailable";
            _systemBatteryLabel.Text = "Unavailable";
            _systemMemoryLabel.Text = "Unavailable";
            _systemDriveLabel.Text = "Unavailable";
            _systemPcNameLabel.Text = "Unavailable";
            _systemOsLabel.Text = "Unavailable";
            _systemArchLabel.Text = "Unavailable";
            _systemRuntimeLabel.Text = "Unavailable";
            _systemAppVersionLabel.Text = "Unavailable";
            _systemDisplayLabel.Text = "Unavailable";
            _systemUpdatedLabel.Text = "Could not read this PC's readings. Try Refresh now.";
            return;
        }

        _systemTimeLabel.Text = SystemMetrics.FormatLocalTime(snapshot.CapturedAtLocal);
        _systemDateLabel.Text = SystemMetrics.FormatLocalDate(snapshot.CapturedAtLocal);
        _systemUptimeLabel.Text = SystemMetrics.FormatUptime(snapshot.Uptime);
        _systemNetworkLabel.Text = SystemMetrics.FormatNetwork(snapshot.IPv4Addresses);
        _systemBatteryLabel.Text = SystemMetrics.FormatBattery(snapshot.BatteryPresent, snapshot.BatteryPercent, snapshot.BatteryOnAc);
        _systemMemoryLabel.Text = SystemMetrics.FormatMemory(snapshot.MemoryUsedBytes, snapshot.MemoryTotalBytes);
        _systemDriveLabel.Text = SystemMetrics.FormatDrive(snapshot.DriveName, snapshot.DriveReady, snapshot.DriveFreeBytes, snapshot.DriveTotalBytes);
        _systemPcNameLabel.Text = ValueOrUnavailable(snapshot.ComputerName);
        _systemOsLabel.Text = ValueOrUnavailable(snapshot.OperatingSystem);
        _systemArchLabel.Text = ValueOrUnavailable(snapshot.Architecture);
        _systemRuntimeLabel.Text = ValueOrUnavailable(snapshot.RuntimeVersion);
        _systemAppVersionLabel.Text = ValueOrUnavailable(snapshot.AppVersion);
        _systemDisplayLabel.Text = SystemMetrics.FormatDisplay(snapshot.MonitorCount, snapshot.PrimaryDisplay);
        _systemUpdatedLabel.Text = SystemMetrics.FormatUpdated(snapshot.CapturedAtLocal);
    }

    private static string ValueOrUnavailable(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "Unavailable" : value!.Trim();

    /// <summary>
    /// Starts or stops the 1-second live timer: it runs only while the System page is the visible page and the window
    /// is shown (not hidden to tray, not minimized). When it starts from a stopped state it can refresh immediately.
    /// </summary>
    private void SyncSystemTimer(bool refreshIfStarting = false)
    {
        if (IsDisposed || !_interfaceReady) return;
        var shouldRun = _currentPageName == "System" && Visible && WindowState != FormWindowState.Minimized && !_shutdownStarted;
        if (!shouldRun)
        {
            if (_systemTimer is { Enabled: true }) _systemTimer.Stop();
            return;
        }
        var wasRunning = _systemTimer is { Enabled: true };
        if (_systemTimer is null)
        {
            _systemTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _systemTimer.Tick += OnSystemTimerTick;
        }
        if (!wasRunning)
        {
            _systemTimer.Start();
            if (refreshIfStarting) RefreshSystemSnapshot();
        }
    }

    private void OnSystemTimerTick(object? sender, EventArgs e)
    {
        if (IsDisposed || _shutdownStarted || _currentPageName != "System" || !Visible || WindowState == FormWindowState.Minimized)
        {
            // Hidden, minimized or on another page: stop until the page/window comes back (SyncSystemTimer restarts it).
            _systemTimer?.Stop();
            return;
        }
        RefreshSystemSnapshot();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && _interfaceReady) SyncSystemTimer(refreshIfStarting: true);
        else SyncSystemTimer();
    }

    private void DisposeSystemTimer()
    {
        var timer = _systemTimer;
        _systemTimer = null;
        if (timer is null) return;
        try
        {
            timer.Stop();
            timer.Tick -= OnSystemTimerTick;
            timer.Dispose();
        }
        catch
        {
        }
    }
}
