using System.Diagnostics;
using System.Drawing;
using System.Globalization;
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
    private readonly ModernButton _systemCancelTimerButton = new()
    {
        Text = "Cancel timer",
        Kind = ButtonKind.Secondary,
        Size = new Size(128, 36),
        Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
        Enabled = false,
    };

    private SystemDashboardPanel _systemDashboard = null!;
    private Label _systemTimeLabel = null!;
    private Label _systemDateLabel = null!;
    private Label _systemUptimeLabel = null!;
    private Label _systemBatteryLabel = null!;
    private Label _systemUpdatedLabel = null!;
    // 0.55: the brightness reading is a link to Quick controls; the two IP address values are click-to-preview links.
    private LinkLabel _systemBrightnessLabel = null!;
    private ModernButton _systemIpv4PreviewButton = null!;
    private ModernButton _systemIpv6PreviewButton = null!;
    private Label _systemTimerCountdownLabel = null!;
    private Label _systemTimerDetailLabel = null!;
    private Label _systemQuickStatus = null!;
    private bool _systemQuickActionsDryRun;
    private SystemLiveBadge _systemLiveBadge = null!;
    private Label _systemKpiSummaryLabel = null!;
    private SystemKpiTile _systemKpiCpu = null!;
    private SystemKpiTile _systemKpiMemory = null!;
    private SystemKpiTile _systemKpiGpu = null!;
    private SystemKpiTile _systemKpiDisk = null!;
    private SystemRingGauge _systemMemoryGauge = null!;
    private SystemRingGauge _systemGpuGauge = null!;
    private SystemCoreGrid _systemCoreGrid = null!;
    private Label _systemCoreSummaryLabel = null!;
    private Label _systemCpuHardwareLabel = null!;
    private FlowLayoutPanel _systemCoreLegend = null!;
    private Label[] _systemCoreLegendDots = Array.Empty<Label>();
    private Label _systemBasicHint = null!;
    private TableLayoutPanel _systemBasicHintRow = null!;
    private ModernButton _systemBasicSpecsButton = null!;
    private Label _systemMemoryLabel = null!;
    private Label _systemSpecsSummaryLabel = null!;
    private ModernButton _systemViewSpecsButton = null!;
    // 0.34 add-ons: Basic/Detailed System view + Storage rows + first-paint prefill state.
    private CardPanel _systemHeroCard = null!;
    private CardPanel _systemCpuCard = null!;
    private CardPanel _systemMemoryCard = null!;
    private CardPanel _systemGpuCard = null!;
    private CardPanel _systemDiskCard = null!;
    private CardPanel _systemProcessesCard = null!;
    private CardPanel _systemStorageCard = null!;
    private CardPanel _systemGpuDetailsCard = null!;
    private CardPanel _systemTimersCard = null!;
    private CardPanel _systemQuickCard = null!;
    private CardPanel _systemSpecsCard = null!;
    private ModernButton _systemViewDetailedButton = null!;
    private ModernButton _systemViewBasicButton = null!;
    private Label _systemViewStateLabel = null!;
    private Panel? _systemViewHeader;
    private bool _systemViewBasic;
    // 0.40: true while the System page is the current page; only a fresh entry consumes a free Detailed preview.
    private bool _systemSelectorActive;
    private bool _systemPrimed;

    // ----- 0.34 live dashboard: 2 Hz graphs (120 samples = 60 s), per-core CPU hero, process summary -----
    private const int SystemHistorySeconds = 60;
    private const int SystemSamplesPerSecond = 2;
    private const int SystemHistoryCapacity = SystemHistorySeconds * SystemSamplesPerSecond;
    private const double SystemSecondsPerSample = 1.0 / SystemSamplesPerSecond;
    private const int SystemProcessRowsShown = 12;
    private readonly SystemHistory _cpuHistory = new(SystemHistoryCapacity);
    private readonly SystemHistory _memoryHistory = new(SystemHistoryCapacity);
    private readonly SystemHistory _gpuHistory = new(SystemHistoryCapacity);
    private readonly SystemHistory _diskHistory = new(SystemHistoryCapacity);
    private SystemHistory[] _coreHistories = Array.Empty<SystemHistory>();
    private int[] _coreValues = Array.Empty<int>();
    private string _systemCoreSignature = string.Empty;
    private SystemGraphControl _systemCpuGraph = null!;
    private SystemGraphControl _systemMemoryGraph = null!;
    private SystemGraphControl _systemGpuGraph = null!;
    private SystemGraphControl _systemDiskGraph = null!;
    private Label _systemCpuNowLabel = null!;
    private Label _systemMemoryNowLabel = null!;
    private Label _systemGpuNowLabel = null!;
    private Label _systemDiskNowLabel = null!;
    private Label _systemCpuStatsLabel = null!;
    private Label _systemMemoryStatsLabel = null!;
    private Label _systemGpuStatsLabel = null!;
    private Label _systemDiskStatsLabel = null!;
    private TableLayoutPanel _systemDriveRows = null!;
    private Label _systemStorageNote = null!;
    private readonly List<SystemDriveRow> _systemDriveRowViews = new();
    private Label _systemStorageStatus = null!;
    private string _systemDriveSignature = string.Empty;
    private Label _systemGpuNamesLabel = null!;
    private Label _systemGpuDriversLabel = null!;
    private Label _systemGpuVramTotalLabel = null!;
    private Label _systemGpuVramUsedLabel = null!;
    private Label _systemGpuUsageLabel = null!;
    private TableLayoutPanel _systemProcessRows = null!;
    private Label _systemProcessMetaLabel = null!;
    private Label _systemProcessSummaryLabel = null!;
    private ModernButton _systemProcessCpuButton = null!;
    private ModernButton _systemProcessMemoryButton = null!;
    private ModernButton _systemProcessGraphicsButton = null!;
    private ModernButton _systemProcessNameButton = null!;
    // 0.46: By CPU (default), By Memory, By Graphics, or Fixed by name (stable alphabetical order, values update in place).
    private SystemProcessSortMode _systemProcessSort = SystemProcessSortMode.Cpu;
    private string _systemProcessSignature = string.Empty;
    private int _systemProcessVisibleCount;
    private int _systemLayoutTicks;
    private bool _systemRelayoutDue = true;
    private TableLayoutPanel _systemProcessHeaderRow = null!;
    private readonly List<Label[]> _systemProcessRowLabels = new();
    private readonly List<TableLayoutPanel> _systemProcessRowPanels = new();
    private readonly List<Label> _systemProcessCpuLabels = new();
    // (_systemDriveBars replaced by the thick SystemDriveBar inside each SystemDriveRow view.)
    private ModernSearchBox _systemProcessSearch = null!;
    private Label _systemProcessStatus = null!;
    private string _systemProcessQuery = string.Empty;
    private List<ProcessSnapshot> _systemProcessDisplayed = new();
    private readonly List<ModernButton> _systemProcessEndButtons = new();
    private bool _systemProcessDryRun;
    private System.Windows.Forms.Timer? _systemProcessReloadTimer;

    // Live dashboard state: one 0.5 s WinForms timer, started only while the System page is on screen and the window
    // is visible (never while hidden to tray or minimized), and disposed with the form.
    private System.Windows.Forms.Timer? _systemTimer;
    private SystemPageSnapshot? _systemSnapshot;
    private int _systemRefreshCount;
    private bool _systemTickLogging;

    /// <summary>
    /// Builds the 0.34 System dashboard: live 2 Hz overview (KPI tiles for CPU / Memory / GPU / Disk + clock/status
    /// strip), CPU hero with the total graph and a per-logical-processor heat grid, Memory/GPU/Disk live cards,
    /// Processes (search/sort/confirmed End task + summary strip), Storage (all drives + usage bars), GPU details,
    /// Timers, Quick actions and a compact System specs summary whose "View system specs" button opens the read-only
    /// SystemSpecsDialog. Cards sit in a responsive 12/6/1-column dashboard grid (SystemDashboardPanel, per-card spans):
    /// 1920 wide = 12 cols, 1600 = 6 cols, 980/1080 = single column in critical order.
    /// </summary>
    private void BuildSystemPage()
    {
        var page = CreatePage("System");
        _systemViewBasic = SystemViewSettings.IsBasic(_settings.SystemViewMode);
        _systemTickLogging = string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_E2E_SYSTEM_TICKS"), "1", StringComparison.Ordinal);
        // Test-only seam (HEXVOICE_E2E_QUICK_ACTIONS_DRY_RUN=1): Quick action buttons log QUICK_ACTION_DRY_RUN and
        // perform no real screenshot/lock/process/log-folder action. Never set in normal runs.
        _systemQuickActionsDryRun = string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_E2E_QUICK_ACTIONS_DRY_RUN"), "1", StringComparison.Ordinal);
        // Test-only seam (HEXVOICE_E2E_SYSTEM_PROCESS_DRY_RUN=1): Process End logs PROCESS_END_DRY_RUN name=... pid=...
        // and performs no confirmation and no kill (the target process stays alive). Never set in normal runs.
        _systemProcessDryRun = string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_E2E_SYSTEM_PROCESS_DRY_RUN"), "1", StringComparison.Ordinal);
        // Test-only seam (HEXVOICE_E2E_SYSTEM_TIMER_SECONDS=600): seed one active timer at launch so the harness can
        // exercise the Timers card / Cancel timer without the fake voice API. Never set in normal runs.
        if (int.TryParse(Environment.GetEnvironmentVariable("HEXVOICE_E2E_SYSTEM_TIMER_SECONDS"), out var seededTimerSeconds) && seededTimerSeconds > 0)
        {
            try { _service.StartTimerForTest(TimeSpan.FromSeconds(Math.Min(seededTimerSeconds, 86400))); }
            catch (Exception ex) { AppLog.Warn("SYSTEM_TIMER_SEED_FAILED: " + ex.GetType().Name); }
        }
        var dashboard = new SystemDashboardPanel { Width = 760 };
        _systemDashboard = dashboard;

        // ----- 1) Live overview hero: 4 KPI tiles + compact clock/status strip -----
        var hero = new CardPanel { Height = 320, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        hero.AccessibleName = "Live overview";
        var heroLayout = NewCardLayout(hero);
        var heroHeader = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = new Padding(0, 0, 0, 4), Padding = new Padding(0) };
        heroHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        heroHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        heroHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var heroHeading = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0), Padding = new Padding(0) };
        heroHeading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        heroHeading.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        heroHeading.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var heroTitle = MakeLabel("Live overview", 11.5F, FontStyle.Bold);
        heroTitle.Margin = new Padding(0, 0, 0, 2);
        var heroDesc = MakeLabel("Live performance at a glance — refreshed twice a second while this page is open. Click a tile to jump to its section.", 9F, FontStyle.Regular, "muted");
        heroHeading.Controls.Add(heroTitle, 0, 0);
        heroHeading.Controls.Add(heroDesc, 0, 1);
        heroHeader.Controls.Add(heroHeading, 0, 0);
        _systemLiveBadge = new SystemLiveBadge { Anchor = AnchorStyles.Top | AnchorStyles.Right, Margin = new Padding(12, 4, 12, 0) };
        _systemLiveBadge.SetText("LIVE · 0.5 s");
        heroHeader.Controls.Add(_systemLiveBadge, 1, 0);
        _systemRefreshButton.Margin = new Padding(12, 0, 0, 0);
        _systemRefreshButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        heroHeader.Controls.Add(_systemRefreshButton, 2, 0);
        AddAutoRow(heroLayout, heroHeader);

        var kpiRow = new SystemKpiRow { Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 0) };
        _systemKpiCpu = new SystemKpiTile();
        _systemKpiMemory = new SystemKpiTile();
        _systemKpiGpu = new SystemKpiTile();
        _systemKpiDisk = new SystemKpiTile();
        // 0.55: all four KPI tiles are clickable "open details" buttons; the source key picks the matching card.
        _systemKpiCpu.Name = "SystemKpiCpu";
        _systemKpiMemory.Name = "SystemKpiMemory";
        _systemKpiGpu.Name = "SystemKpiGpu";
        _systemKpiDisk.Name = "SystemKpiDisk";
        _systemKpiCpu.Activated += (_, _) => JumpToSystemSection(SystemOverviewNav.CpuSource);
        _systemKpiMemory.Activated += (_, _) => JumpToSystemSection(SystemOverviewNav.MemorySource);
        _systemKpiGpu.Activated += (_, _) => JumpToSystemSection(SystemOverviewNav.GpuSource);
        _systemKpiDisk.Activated += (_, _) => JumpToSystemSection(SystemOverviewNav.DiskSource);
        kpiRow.AddTile(_systemKpiCpu);
        kpiRow.AddTile(_systemKpiMemory);
        kpiRow.AddTile(_systemKpiGpu);
        kpiRow.AddTile(_systemKpiDisk);
        AddAutoRow(heroLayout, kpiRow);
        // Screen-reader / harness friendly numeric mirror of the four painted KPI tiles (UIA text), e.g.
        // "CPU 32% · Memory 69% · GPU 15% · Disk activity 22%". Also keeps the hero values in the text tree.
        _systemKpiSummaryLabel = MakeLabel("Measuring live readings...", 8.25F, FontStyle.Regular, "muted");
        _systemKpiSummaryLabel.Margin = new Padding(0, 8, 0, 0);
        _systemKpiSummaryLabel.AccessibleDescription = "Live KPI values: CPU, memory, GPU and disk activity percentages.";
        AddAutoRow(heroLayout, _systemKpiSummaryLabel);

        var liveStrip = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Margin = new Padding(0, 10, 0, 0), Padding = new Padding(0) };
        var clockBlock = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 0, 18, 4), Padding = new Padding(0) };
        clockBlock.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        clockBlock.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        clockBlock.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _systemTimeLabel = MakeLabel("--:--:-- --", 12.5F, FontStyle.Bold);
        _systemTimeLabel.Margin = new Padding(0);
        _systemTimeLabel.AccessibleDescription = "Current local time.";
        _systemDateLabel = MakeLabel(string.Empty, 8.25F, FontStyle.Regular, "muted");
        _systemDateLabel.Margin = new Padding(0);
        _systemDateLabel.AccessibleDescription = "Today's date.";
        clockBlock.Controls.Add(_systemTimeLabel, 0, 0);
        clockBlock.Controls.Add(_systemDateLabel, 0, 1);
        liveStrip.Controls.Add(clockBlock);
        _systemUptimeLabel = MakeLabel(string.Empty, 9.25F, FontStyle.Regular);
        _systemUptimeLabel.AccessibleDescription = "How long this PC has been running.";
        _systemBatteryLabel = MakeLabel(string.Empty, 9.25F, FontStyle.Regular);
        _systemBatteryLabel.AccessibleDescription = "Battery charge and power source, when a battery is present.";
        // 0.55: IP addresses are hidden by default. Both family captions show a "Click to preview" link that opens
        // the shared read-only Network addresses dialog (never the raw addresses in the overview).
        _systemIpv4PreviewButton = MakeSystemIpPreviewButton("IPv4");
        _systemIpv6PreviewButton = MakeSystemIpPreviewButton("IPv6");
        // 0.55: the numeric brightness reading is a link that scrolls to Quick controls; text/description unchanged
        // apart from the appended action hint.
        var brightnessLink = new LinkLabel
        {
            Name = "SystemBrightnessLink",
            Text = string.Empty,
            AutoSize = true,
            UseMnemonic = false,
            Font = new Font("Segoe UI", 9.25F, FontStyle.Regular, GraphicsUnit.Point),
            Margin = new Padding(0),
            TabStop = true,
            LinkBehavior = LinkBehavior.HoverUnderline,
            AccessibleDescription = "Monitor brightness reported by DDC/CI for the active display. Opens the Quick controls section.",
        };
        brightnessLink.LinkClicked += (_, _) => JumpToSystemSection(SystemOverviewNav.BrightnessSource);
        _systemBrightnessLabel = brightnessLink;
        liveStrip.Controls.Add(MakeSystemLiveFact("Uptime", _systemUptimeLabel));
        liveStrip.Controls.Add(MakeSystemLiveFact("IPv4 address", _systemIpv4PreviewButton));
        liveStrip.Controls.Add(MakeSystemLiveFact("IPv6 address", _systemIpv6PreviewButton));
        liveStrip.Controls.Add(MakeSystemLiveFact("Battery", _systemBatteryLabel));
        liveStrip.Controls.Add(MakeSystemLiveFact("Brightness", _systemBrightnessLabel));
        _systemUpdatedLabel = MakeLabel(string.Empty, 8.25F, FontStyle.Regular, "muted");
        _systemUpdatedLabel.Margin = new Padding(0, 12, 0, 4);
        liveStrip.Controls.Add(_systemUpdatedLabel);
        AddAutoRow(heroLayout, liveStrip);

        // ----- 2) CPU + per-core hero: big total graph + 16-tile per-core heat grid + avg/min/max summary -----
        var cpu = new CardPanel { Height = 420, Padding = new Padding(20, 16, 20, 12), Margin = new Padding(0) };
        cpu.AccessibleName = "CPU";
        var cpuLayout = NewCardLayout(cpu);
        AddCardTitle(cpuLayout, "CPU", "Total CPU usage and per-logical-processor load — one sample every 0.5 s while this page is open.");
        // 0.37: the CPU card is the densest card — its one-line description gets a compact 20 px body (instead of the
        // 36 px two-line body used elsewhere) so the 16 per-core tiles fit above the fold at 1080x760.
        if (cpuLayout.Controls.Count >= 2 && cpuLayout.Controls[1] is Label cpuDesc)
        {
            cpuDesc.Height = 20;
            cpuDesc.Margin = new Padding(0, 0, 0, 4);
        }
        // 0.36: one concise hardware line (model · physical cores · logical processors · base clock [+ live speed]).
        _systemCpuHardwareLabel = MakeLabel("Reading processor details...", 9F, FontStyle.Regular, "muted");
        _systemCpuHardwareLabel.Margin = new Padding(0, 0, 0, 2);
        _systemCpuHardwareLabel.AccessibleDescription = "CPU model, physical core count, logical processor count and base clock.";
        AddAutoRow(cpuLayout, _systemCpuHardwareLabel);
        var cpuValueRow = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0), Padding = new Padding(0) };
        cpuValueRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        cpuValueRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _systemCpuNowLabel = MakeLabel("Measuring...", 20F, FontStyle.Bold);
        _systemCpuNowLabel.Margin = new Padding(0, 0, 14, 0);
        _systemCpuNowLabel.AccessibleDescription = "Current total CPU usage.";
        _systemCpuStatsLabel = MakeLabel("Collecting samples...", 8.5F, FontStyle.Regular, "muted");
        _systemCpuStatsLabel.AutoSize = true;
        _systemCpuStatsLabel.Anchor = AnchorStyles.Left;
        _systemCpuStatsLabel.Margin = new Padding(0, 8, 0, 0);
        _systemCpuStatsLabel.AccessibleDescription = "CPU usage summary: average, minimum and maximum over the last 60 seconds.";
        cpuValueRow.Controls.Add(_systemCpuNowLabel, 0, 0);
        cpuValueRow.Controls.Add(_systemCpuStatsLabel, 1, 0);
        AddAutoRow(cpuLayout, cpuValueRow);
        _systemCoreSummaryLabel = MakeLabel("Measuring per-core usage...", 8.75F, FontStyle.Regular, "muted");
        _systemCoreSummaryLabel.Margin = new Padding(0);
        _systemCoreSummaryLabel.Anchor = AnchorStyles.Left;
        _systemCoreSummaryLabel.AccessibleDescription = "Summary of per-logical-processor CPU usage: count, average, minimum and maximum.";
        var coreSummaryRow = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 6, 0, 0), Padding = new Padding(0) };
        coreSummaryRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        coreSummaryRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        coreSummaryRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        coreSummaryRow.Controls.Add(_systemCoreSummaryLabel, 0, 0);
        // 0.36 heat legend: explains the calm / warm / hot tile colours next to the per-core summary.
        _systemCoreLegend = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(10, 0, 0, 0), Padding = new Padding(0), Anchor = AnchorStyles.Right };
        _systemCoreLegend.AccessibleName = "CPU heat legend";
        _systemCoreLegend.AccessibleDescription = "Heat colours for the per-core tiles: calm below 65 percent, warm 65 to 84 percent, hot 85 percent and above.";
        _systemCoreLegendDots = new Label[3];
        AddSystemLegendItem(_systemCoreLegend, _systemCoreLegendDots, 0, "calm <65%");
        AddSystemLegendItem(_systemCoreLegend, _systemCoreLegendDots, 1, "warm 65–84%");
        AddSystemLegendItem(_systemCoreLegend, _systemCoreLegendDots, 2, "hot ≥85%");
        coreSummaryRow.Controls.Add(_systemCoreLegend, 1, 0);
        AddAutoRow(cpuLayout, coreSummaryRow);
        _systemCoreGrid = new SystemCoreGrid { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 0) };
        AddAutoRow(cpuLayout, _systemCoreGrid);
        // 0.37: the total graph now sits BELOW the per-core grid, so the 16 tiles come right after the header, big
        // value and per-core summary and fit above the fold at a 1080x760 window (the graph scrolls below it there;
        // at 1920/2560 everything is still visible without scrolling).
        // 0.37: the graph is the last row now; cap its height at the designed 112 px so a TableLayoutPanel with slack
        // cannot stretch it (SystemGraphControl.GetPreferredSize returns its current Height, which would otherwise
        // feed the auto-fit measurement and grow the card on every tick).
        _systemCpuGraph = new SystemGraphControl(SystemHistoryCapacity) { GraphName = "CPU usage history graph", Dock = DockStyle.Fill, Height = 112, MaximumSize = new Size(0, 112), Margin = new Padding(0, 8, 0, 0) };
        AddAutoRow(cpuLayout, _systemCpuGraph);

        // ----- 3) Memory, GPU, Disk live cards (ring gauge + big value + graph + summary) -----
        var memory = new CardPanel { Height = 300, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        memory.AccessibleName = "Memory";
        var memoryLayout = NewCardLayout(memory);
        AddCardTitle(memoryLayout, "Memory", "Physical memory in use — one sample every 0.5 s.");
        var memTop = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 2, 0, 0), Padding = new Padding(0) };
        memTop.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        memTop.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _systemMemoryGauge = new SystemRingGauge { Size = new Size(124, 118), Margin = new Padding(0, 0, 14, 0) };
        memTop.Controls.Add(_systemMemoryGauge, 0, 0);
        var memText = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = new Padding(0), Padding = new Padding(0) };
        memText.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        memText.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        memText.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        memText.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _systemMemoryNowLabel = MakeLabel("Measuring...", 20F, FontStyle.Bold);
        _systemMemoryNowLabel.Margin = new Padding(0, 8, 0, 0);
        _systemMemoryNowLabel.AccessibleDescription = "Current memory usage percentage.";
        _systemMemoryLabel = MakeLabel(string.Empty, 9F, FontStyle.Regular, "muted");
        _systemMemoryLabel.MaximumSize = new Size(520, 0);
        _systemMemoryLabel.Margin = new Padding(0, 4, 0, 0);
        _systemMemoryLabel.AccessibleDescription = "Physical memory in use out of the total installed.";
        _systemMemoryStatsLabel = MakeLabel("Collecting samples...", 8.25F, FontStyle.Regular, "muted");
        _systemMemoryStatsLabel.Margin = new Padding(0, 6, 0, 0);
        _systemMemoryStatsLabel.AccessibleDescription = "Memory usage summary: average, minimum and maximum over the last 60 seconds.";
        memText.Controls.Add(_systemMemoryNowLabel, 0, 0);
        memText.Controls.Add(_systemMemoryLabel, 0, 1);
        memText.Controls.Add(_systemMemoryStatsLabel, 0, 2);
        memTop.Controls.Add(memText, 1, 0);
        AddAutoRow(memoryLayout, memTop);
        _systemMemoryGraph = new SystemGraphControl(SystemHistoryCapacity) { GraphName = "Memory usage history graph", Dock = DockStyle.Fill, Height = 80, Margin = new Padding(0, 8, 0, 0) };
        AddAutoRow(memoryLayout, _systemMemoryGraph);

        var gpu = new CardPanel { Height = 300, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        gpu.AccessibleName = "GPU";
        var gpuLayout = NewCardLayout(gpu);
        AddCardTitle(gpuLayout, "GPU", "Live GPU load and dedicated memory in use from Windows performance counters.");
        var gpuTop = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 2, 0, 0), Padding = new Padding(0) };
        gpuTop.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        gpuTop.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _systemGpuGauge = new SystemRingGauge { Size = new Size(124, 118), Margin = new Padding(0, 0, 14, 0) };
        gpuTop.Controls.Add(_systemGpuGauge, 0, 0);
        var gpuText = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0), Padding = new Padding(0) };
        gpuText.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        gpuText.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        gpuText.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _systemGpuNowLabel = MakeLabel("Measuring...", 20F, FontStyle.Bold);
        _systemGpuNowLabel.Margin = new Padding(0, 8, 0, 0);
        _systemGpuNowLabel.AccessibleDescription = "Current GPU utilization percentage, summed across GPU Engine counters.";
        _systemGpuStatsLabel = MakeLabel("Collecting samples...", 8.25F, FontStyle.Regular, "muted");
        _systemGpuStatsLabel.Margin = new Padding(0, 6, 0, 0);
        _systemGpuStatsLabel.AccessibleDescription = "GPU utilization summary: average, minimum and maximum over the last 60 seconds.";
        gpuText.Controls.Add(_systemGpuNowLabel, 0, 0);
        gpuText.Controls.Add(_systemGpuStatsLabel, 0, 1);
        gpuTop.Controls.Add(gpuText, 1, 0);
        AddAutoRow(gpuLayout, gpuTop);
        _systemGpuGraph = new SystemGraphControl(SystemHistoryCapacity) { GraphName = "GPU utilization history graph", Dock = DockStyle.Fill, Height = 80, Margin = new Padding(0, 8, 0, 0) };
        AddAutoRow(gpuLayout, _systemGpuGraph);

        var disk = new CardPanel { Height = 280, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        disk.AccessibleName = "Disk";
        var diskLayout = NewCardLayout(disk);
        AddCardTitle(diskLayout, "Disk activity (% active time)", "All physical disks, % active time — one sample every 0.5 s.");
        var diskTop = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0), Padding = new Padding(0) };
        diskTop.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        diskTop.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _systemDiskNowLabel = MakeLabel("Measuring...", 20F, FontStyle.Bold);
        _systemDiskNowLabel.Margin = new Padding(0, 0, 14, 0);
        _systemDiskNowLabel.AccessibleDescription = "Current disk activity percentage (PhysicalDisk _Total % Disk Time).";
        _systemDiskStatsLabel = MakeLabel("Collecting samples...", 8.25F, FontStyle.Regular, "muted");
        _systemDiskStatsLabel.AutoSize = true;
        _systemDiskStatsLabel.Anchor = AnchorStyles.Left;
        _systemDiskStatsLabel.Margin = new Padding(0, 8, 0, 0);
        _systemDiskStatsLabel.AccessibleDescription = "Disk activity summary: average, minimum and maximum over the last 60 seconds.";
        diskTop.Controls.Add(_systemDiskNowLabel, 0, 0);
        diskTop.Controls.Add(_systemDiskStatsLabel, 1, 0);
        AddAutoRow(diskLayout, diskTop);
        _systemDiskGraph = new SystemGraphControl(SystemHistoryCapacity) { GraphName = "Disk activity history graph", Dock = DockStyle.Fill, Height = 92, Margin = new Padding(0, 8, 0, 0) };
        AddAutoRow(diskLayout, _systemDiskGraph);
        var diskNote = MakeLabel("PhysicalDisk(_Total) % Disk Time from Windows performance counters — capped at 100% (several busy disks can read higher).", 8.25F, FontStyle.Regular, "muted");
        diskNote.MaximumSize = new Size(560, 0);
        diskNote.Margin = new Padding(0, 8, 0, 0);
        AddAutoRow(diskLayout, diskNote);

        // ----- 4) Processes: summary strip, search, sort, table, guarded End task -----
        var processes = new CardPanel { Height = 420, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        processes.AccessibleName = "Processes";
        var processesLayout = NewCardLayout(processes);
        AddCardTitle(processesLayout, "Processes", "Search by name, sort by CPU, memory or graphics, or keep a fixed name order so rows don\u2019t jump, and end a task (with confirmation). Sampled in the background every second while this page is open.");
        _systemProcessSummaryLabel = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, "muted");
        _systemProcessSummaryLabel.Margin = new Padding(0, 0, 0, 4);
        _systemProcessSummaryLabel.MaximumSize = new Size(620, 0);
        _systemProcessSummaryLabel.AccessibleDescription = "Process summary: process count, total threads, total CPU and memory in use.";
        AddAutoRow(processesLayout, _systemProcessSummaryLabel);
        _systemProcessSearch = new ModernSearchBox
        {
            PlaceholderText = "Search processes by name",
            AccessibleName = "Search processes",
            Height = 40,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 4),
            ShowShortcutHint = false,
        };
        _systemProcessSearch.ApplyTheme(_palette, _palette.CardBackground);
        _systemProcessSearch.ClearButton.AccessibleName = "Clear process search";
        _systemProcessSearch.TextChanged += (_, _) => OnSystemProcessSearchChanged();
        AddAutoRow(processesLayout, _systemProcessSearch);
        _systemProcessCpuButton = new ModernButton
        {
            Text = "By CPU",
            Kind = ButtonKind.Link,
            Size = new Size(92, 32),
            Margin = new Padding(0, 0, 8, 8),
            Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point),
            AccessibleName = "Sort processes by CPU",
            AccessibleDescription = "Show the top processes ordered by CPU usage.",
        };
        _systemProcessMemoryButton = new ModernButton
        {
            Text = "By Memory",
            Kind = ButtonKind.Secondary,
            Size = new Size(106, 32),
            Margin = new Padding(0, 0, 8, 8),
            Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point),
            AccessibleName = "Sort processes by memory",
            AccessibleDescription = "Show the top processes ordered by memory (working set).",
        };
        _systemProcessGraphicsButton = new ModernButton
        {
            Text = "By Graphics",
            Kind = ButtonKind.Secondary,
            Size = new Size(118, 32),
            Margin = new Padding(0, 0, 8, 8),
            Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point),
            AccessibleName = "Sort processes by graphics",
            AccessibleDescription = "Show the top processes ordered by per-process GPU usage (GPU memory as the fallback); uses CPU when no GPU data is available.",
        };
        _systemProcessNameButton = new ModernButton
        {
            Text = "Fixed by name",
            Kind = ButtonKind.Secondary,
            Size = new Size(134, 32),
            Margin = new Padding(0, 0, 8, 8),
            Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point),
            AccessibleName = "Sort processes by name (fixed position)",
            AccessibleDescription = "Keep rows in a fixed alphabetical order by name so they do not jump around; CPU, memory and GPU values update in place.",
        };
        _systemProcessCpuButton.Click += (_, _) => SetSystemProcessSort(SystemProcessSortMode.Cpu);
        _systemProcessMemoryButton.Click += (_, _) => SetSystemProcessSort(SystemProcessSortMode.Memory);
        _systemProcessGraphicsButton.Click += (_, _) => SetSystemProcessSort(SystemProcessSortMode.Graphics);
        _systemProcessNameButton.Click += (_, _) => SetSystemProcessSort(SystemProcessSortMode.Name);
        var processSortRow = MakeButtonRow(_systemProcessCpuButton, _systemProcessMemoryButton, _systemProcessGraphicsButton, _systemProcessNameButton);
        processSortRow.Margin = new Padding(0, 6, 0, 2);
        AddAutoRow(processesLayout, processSortRow);
        _systemProcessRows = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 0, Margin = new Padding(0, 4, 0, 0), Padding = new Padding(0) };
        _systemProcessRows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddAutoRow(processesLayout, _systemProcessRows);
        BuildSystemProcessTable();
        _systemProcessMetaLabel = MakeLabel("Scanning processes...", 8.5F, FontStyle.Regular, "muted");
        _systemProcessMetaLabel.Margin = new Padding(0, 6, 0, 0);
        _systemProcessMetaLabel.MaximumSize = new Size(560, 0);
        _systemProcessMetaLabel.AccessibleDescription = "How many processes are running, what the CPU percentage means, and the refresh interval.";
        AddAutoRow(processesLayout, _systemProcessMetaLabel);
        _systemProcessStatus = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, "muted");
        _systemProcessStatus.AutoSize = true;
        _systemProcessStatus.MaximumSize = new Size(560, 0);
        _systemProcessStatus.Margin = new Padding(0, 4, 0, 0);
        _systemProcessStatus.AccessibleDescription = "Result of the last process search or End task action.";
        AddAutoRow(processesLayout, _systemProcessStatus);

        // ----- 5) Storage: every ready drive, system drive first, with usage bars -----
        var storage = new CardPanel { Height = 360, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        storage.AccessibleName = "Storage";
        var storageLayout = NewCardLayout(storage);
        AddCardTitle(storageLayout, "Storage", "Every ready drive — click a drive name or its row to open it in File Explorer. The system drive is listed first.");
        _systemDriveRows = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 0, Margin = new Padding(0, 2, 0, 0), Padding = new Padding(0) };
        _systemDriveRows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddAutoRow(storageLayout, _systemDriveRows);
        _systemStorageNote = MakeLabel("No ready drives found", 8.5F, FontStyle.Regular, "muted");
        _systemStorageNote.Margin = new Padding(0, 8, 0, 0);
        _systemStorageNote.AccessibleDescription = "Count and total free space of the ready drives.";
        AddAutoRow(storageLayout, _systemStorageNote);
        _systemStorageStatus = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, "muted");
        _systemStorageStatus.Margin = new Padding(0, 4, 0, 0);
        _systemStorageStatus.AccessibleDescription = "Result of the last Open drive action.";
        _systemStorageStatus.Visible = false;
        AddAutoRow(storageLayout, _systemStorageStatus);

        // ----- 6) GPU details: adapters, drivers, dedicated VRAM, live VRAM in use/utilization -----
        var gpuDetails = new CardPanel { Height = 260, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        gpuDetails.AccessibleName = "GPU details";
        var gpuDetailsLayout = NewCardLayout(gpuDetails);
        AddCardTitle(gpuDetailsLayout, "GPU details", "Adapters, drivers and dedicated memory from the Windows registry and PDH counters.");
        var gpuFacts = MakeSystemFactTable();
        _systemGpuNamesLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemGpuNamesLabel.AccessibleDescription = "Graphics adapters installed, with dedicated memory where known.";
        AddSystemFact(gpuFacts, "Graphics", _systemGpuNamesLabel);
        _systemGpuDriversLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemGpuDriversLabel.AccessibleDescription = "Installed graphics driver versions, in adapter order.";
        AddSystemFact(gpuFacts, "Driver", _systemGpuDriversLabel);
        _systemGpuVramTotalLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemGpuVramTotalLabel.AccessibleDescription = "Total dedicated video memory across the graphics adapters.";
        AddSystemFact(gpuFacts, "Dedicated VRAM", _systemGpuVramTotalLabel);
        _systemGpuVramUsedLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemGpuVramUsedLabel.AccessibleDescription = "Dedicated GPU memory in use, from GPU Adapter Memory counters.";
        AddSystemFact(gpuFacts, "VRAM in use", _systemGpuVramUsedLabel);
        _systemGpuUsageLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemGpuUsageLabel.AccessibleDescription = "Live GPU utilization, summed across GPU Engine counters.";
        AddSystemFact(gpuFacts, "GPU utilization", _systemGpuUsageLabel);
        AddAutoRow(gpuDetailsLayout, gpuFacts);
        var gpuNote = MakeLabel("Live load sums Windows' GPU Engine counters across all adapters; VRAM in use sums GPU Adapter Memory dedicated usage.", 8.5F, FontStyle.Regular, "muted");
        gpuNote.MaximumSize = new Size(560, 0);
        gpuNote.Margin = new Padding(0, 8, 0, 0);
        AddAutoRow(gpuDetailsLayout, gpuNote);

        // ----- 7) Timers: live countdown for the single voice timer + Cancel timer (same service as voice commands) -----
        var timers = new CardPanel { Height = 190, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        timers.AccessibleName = "Timers";
        var timersLayout = NewCardLayout(timers);
        AddCardTitle(timersLayout, "Timers", "The voice timer you set from hands-free commands.");
        _systemTimerCountdownLabel = MakeLabel("No timer is running.", 14F, FontStyle.Bold);
        _systemTimerCountdownLabel.Margin = new Padding(0, 4, 0, 2);
        _systemTimerCountdownLabel.MaximumSize = new Size(520, 0);
        _systemTimerCountdownLabel.AccessibleDescription = "Countdown for the active voice timer, or a note that no timer is running.";
        AddAutoRow(timersLayout, _systemTimerCountdownLabel);
        _systemTimerDetailLabel = MakeLabel("Say: set a timer for 5 minutes.", 9F, FontStyle.Regular, "muted");
        _systemTimerDetailLabel.Margin = new Padding(0, 0, 0, 8);
        _systemTimerDetailLabel.MaximumSize = new Size(520, 0);
        AddAutoRow(timersLayout, _systemTimerDetailLabel);
        _systemCancelTimerButton.AccessibleDescription = "Cancel the active timer now; same as saying cancel timer.";
        _systemCancelTimerButton.Click += OnSystemCancelTimerClicked;
        AddAutoRow(timersLayout, MakeButtonRow(_systemCancelTimerButton));

        // ----- 8) Quick actions: the same built-in actions the voice commands run, as plain buttons -----
        var quick = new CardPanel { Height = 220, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        quick.AccessibleName = "Quick actions";
        var quickLayout = NewCardLayout(quick);
        AddCardTitle(quickLayout, "Quick actions", "The same built-in actions as the voice commands. Screenshot uses your Settings → Screenshots tool and Ask what to capture choice; Lock is immediate.");
        AddAutoRow(quickLayout, MakeButtonRow(
            MakeSystemQuickActionButton("Take a screenshot", 150, "screenshot"),
            MakeSystemQuickActionButton("Lock PC", 92, "lock"),
            MakeSystemQuickActionButton("Windows settings", 140, "settings"),
            MakeSystemQuickActionButton("Task Manager", 120, "taskmanager"),
            MakeSystemQuickActionButton("Open logs", 100, "logs")));
        _systemQuickStatus = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, "muted");
        _systemQuickStatus.AutoSize = true;
        _systemQuickStatus.MaximumSize = new Size(540, 0);
        _systemQuickStatus.Margin = new Padding(0, 4, 0, 0);
        _systemQuickStatus.AccessibleDescription = "Result of the last Quick action.";
        AddAutoRow(quickLayout, _systemQuickStatus);

        // ----- 9) System specs summary + View system specs button (full details live in the dialog) -----
        var specs = new CardPanel { Height = 180, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        specs.AccessibleName = "System specs";
        var specsLayout = NewCardLayout(specs);
        AddCardTitle(specsLayout, "System specs", "Hardware and Windows details live in a read-only dialog — the dashboard stays focused on live readings.");
        _systemSpecsSummaryLabel = MakeLabel(string.Empty, 10F, FontStyle.Bold);
        _systemSpecsSummaryLabel.MaximumSize = new Size(900, 0);
        _systemSpecsSummaryLabel.Margin = new Padding(0, 2, 0, 8);
        _systemSpecsSummaryLabel.AccessibleDescription = "Short hardware summary; open View system specs for the full details.";
        AddAutoRow(specsLayout, _systemSpecsSummaryLabel);
        _systemViewSpecsButton = new ModernButton
        {
            Text = "View system specs",
            Kind = ButtonKind.Primary,
            Size = new Size(190, 38),
            Margin = new Padding(0, 0, 10, 8),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
            AccessibleName = "View system specs",
            AccessibleDescription = "Open the read-only System specs dialog with Windows, CPU, memory, GPU, storage and firmware details.",
        };
        _systemViewSpecsButton.Click += (_, _) => OnSystemViewSpecsClicked();
        AddAutoRow(specsLayout, MakeButtonRow(_systemViewSpecsButton));
        var voiceNote = MakeLabel("Voice & windows: media, volume, power and app controls still work by voice — see Commands → Voice controls. The System page never sends commands; its only action is a confirmed End task.", 8.5F, FontStyle.Regular, "muted");
        voiceNote.MaximumSize = new Size(900, 0);
        voiceNote.Margin = new Padding(0, 4, 0, 0);
        AddAutoRow(specsLayout, voiceNote);

        // Reading order = controls order too: hero, CPU hero, memory/GPU/disk, processes+storage, GPU details/timers/quick,
        // specs. Wide grid (12 cols): hero; CPU; Memory|GPU|Disk; Processes|Storage; GPU details|Timers|Quick actions; specs.
        // Medium (6 cols): hero; CPU; Memory|GPU|Disk; Processes|Storage; GPU details|Timers|Quick actions; specs.
        // Narrow: the same order, single column.
        _systemHeroCard = hero; _systemCpuCard = cpu; _systemMemoryCard = memory; _systemGpuCard = gpu; _systemDiskCard = disk;
        _systemProcessesCard = processes; _systemStorageCard = storage; _systemGpuDetailsCard = gpuDetails; _systemTimersCard = timers;
        _systemQuickCard = quick; _systemSpecsCard = specs;
        dashboard.AddCard(hero, 12, 6);
        dashboard.AddCard(cpu, 12, 6);
        dashboard.AddCard(memory, 4, 2);
        dashboard.AddCard(gpu, 4, 2);
        dashboard.AddCard(disk, 4, 2);
        dashboard.AddCard(processes, 8, 4);
        dashboard.AddCard(storage, 4, 2);
        dashboard.AddCard(gpuDetails, 4, 2);
        dashboard.AddCard(timers, 4, 2);
        dashboard.AddCard(quick, 4, 2);
        dashboard.AddCard(specs, 12, 6);
        // 0.37 Basic hint row at the top of the page (right below the view selector in the header): hint text on the
        // left and the only Basic action — View system specs — on the right. Hidden in Detailed (the System specs card
        // with its own button is shown there instead); only one View system specs button is visible at a time.
        _systemBasicHintRow = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, 6), Padding = new Padding(0) };
        _systemBasicHintRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _systemBasicHintRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _systemBasicHintRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _systemBasicHint = MakeLabel(SystemViewLayoutPlan.BasicHint, 8.75F, FontStyle.Regular, "muted");
        _systemBasicHint.AutoSize = false;
        _systemBasicHint.Dock = DockStyle.Fill;
        _systemBasicHint.Height = 36;
        _systemBasicHint.Margin = new Padding(0, 0, 12, 0);
        _systemBasicHint.TextAlign = ContentAlignment.MiddleLeft;
        _systemBasicHint.AccessibleDescription = "Basic view explanation: the essentials at a glance. Switch to Detailed for per-core CPU, processes, storage, GPU and disk, timers and quick actions.";
        _systemBasicHintRow.Controls.Add(_systemBasicHint, 0, 0);
        _systemBasicSpecsButton = new ModernButton
        {
            Text = "View system specs",
            Kind = ButtonKind.Primary,
            Size = new Size(190, 38),
            Margin = new Padding(0),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
            AccessibleName = "View system specs",
            AccessibleDescription = "Open the read-only System specs dialog with Windows, CPU, memory, GPU, storage and firmware details.",
        };
        _systemBasicSpecsButton.Click += (_, _) => OnSystemViewSpecsClicked();
        _systemBasicHintRow.Controls.Add(_systemBasicSpecsButton, 1, 0);
        // 0.51: full Quick controls card at the TOP of System, visible in both Detailed and Basic, after the Basic hint
        // row and before the Live overview/dashboard grid. One instance only (Home has a shortcut button instead).
        _systemQuickControlsCard = BuildQuickControlsCard();
        page.Controls.Add(_systemBasicHintRow);
        page.Controls.Add(_systemQuickControlsCard);
        page.Controls.Add(dashboard);

        _systemRefreshButton.Click += (_, _) => RefreshSystemSnapshot(manual: true);
        // Window state (minimized/restored) only drives the live timer: restart + immediate refresh on restore.
        Resize += (_, _) => SyncSystemTimer(refreshIfStarting: true);
        Disposed += (_, _) => DisposeSystemTimer();
        // Apply the persisted view (Detailed default / Basic) before the first layout; priming happens at the end
        // of the workspace build (loading view still covering) so the very first System paint has real readings.
        ApplySystemViewLayout();
        PrimeSystemPage();
    }

    /// <summary>One caption/value block in the compact live strip (small muted caption above a 9.25 pt value).</summary>
    private static TableLayoutPanel MakeSystemLiveFact(string caption, Control value)
    {
        var block = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 0, 18, 4), Padding = new Padding(0) };
        block.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        block.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        block.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var captionLabel = MakeLabel(caption, 7.75F, FontStyle.Bold, "muted");
        captionLabel.Margin = new Padding(0);
        value.Margin = new Padding(0);
        block.Controls.Add(captionLabel, 0, 0);
        block.Controls.Add(value, 0, 1);
        return block;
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
    private void RefreshSystemSnapshot(bool manual = false, bool resampleProcesses = false)
    {
        if (IsDisposed || _systemTimeLabel is null) return;
        var timing = _systemTickLogging ? Stopwatch.StartNew() : null;
        SystemPageSnapshot? snapshot = null;
        // Manual Refresh now forces every cache (facts, GPU registry, drives, brightness, process sample) to re-read.
        try { snapshot = SystemPageProvider.Capture(forceBrightnessRefresh: manual, forceProcessRefresh: resampleProcesses, forceAll: manual); }
        catch (Exception ex) { AppLog.Warn("SYSTEM_INFO_FAILED: " + ex.GetType().Name); }
        var captureMs = timing?.ElapsedMilliseconds ?? 0;
        ApplySystemSnapshot(snapshot);
        UpdateSystemTimersCard();
        var applyMs = timing?.ElapsedMilliseconds ?? 0;
        _systemRefreshCount++;
        if (_systemTickLogging)
        {
            // Test-only seam (HEXVOICE_E2E_SYSTEM_TICKS=1): lets the harness prove the timer pauses off-page.
            AppLog.Info("SYSTEM_REFRESH: " + _systemRefreshCount);
            if (manual) AppLog.Info("SYSTEM_REFRESH_MANUAL: " + _systemRefreshCount);
        }
        // Refitting the page measures every card; with the dashboard's many labels that is too costly on every 1 s
        // tick. Refit when a card's structure changes (first reading, drive set, process list shape, manual refresh)
        // and otherwise at most every 6 ticks so small text changes still get a chance to re-wrap.
        _systemLayoutTicks++;
        if (_interfaceReady && _currentPageName == "System" && Visible &&
            (manual || _systemRelayoutDue || _systemLayoutTicks >= 12))
        {
            _systemLayoutTicks = 0;
            _systemRelayoutDue = false;
            RelayoutCurrentPage();
        }
        if (timing is not null)
        {
            try { AppLog.Info("SYSTEM_REFRESH_TIMING capture=" + captureMs + " apply=" + (applyMs - captureMs) + " layout=" + (timing.ElapsedMilliseconds - applyMs) + " total=" + timing.ElapsedMilliseconds); }
            catch { }
        }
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
            _systemBatteryLabel.Text = "Unavailable";
            _systemMemoryLabel.Text = "Unavailable";
            _systemBrightnessLabel.Text = "Brightness unavailable";
            _systemUpdatedLabel.Text = "Could not read this PC's readings. Try Refresh now.";
            UpdateSystemDashboard(null);
            _systemRelayoutDue = true;
            return;
        }

        _systemTimeLabel.Text = SystemMetrics.FormatLocalTime(snapshot.CapturedAtLocal);
        _systemDateLabel.Text = SystemMetrics.FormatLocalDate(snapshot.CapturedAtLocal);
        _systemUptimeLabel.Text = SystemMetrics.FormatUptime(snapshot.Uptime);
        _systemBatteryLabel.Text = SystemMetrics.FormatBattery(snapshot.BatteryPresent, snapshot.BatteryPercent, snapshot.BatteryOnAc);
        _systemBrightnessLabel.Text = SystemMetrics.FormatBrightness(snapshot.BrightnessPercent, snapshot.BrightnessAvailable);
        _systemUpdatedLabel.Text = SystemMetrics.FormatUpdated(snapshot.CapturedAtLocal);
        UpdateSystemDashboard(snapshot);
    }

    // ----- 0.55: clickable Live overview + private IPv4/IPv6 preview --------------------------------------------

    /// <summary>One live-strip "Click to preview" link: both family links open the same read-only Network addresses dialog.</summary>
    private ModernButton MakeSystemIpPreviewButton(string family)
    {
        var button = new ModernButton
        {
            Name = family == "IPv4" ? "SystemIpv4PreviewButton" : "SystemIpv6PreviewButton",
            Text = "Click to preview",
            AccessibleName = "Click to preview " + family + " addresses",
            AccessibleDescription = "Open a read-only preview of this PC's local " + family + " addresses. Addresses stay hidden until you open the preview; they are never logged or uploaded.",
            Kind = ButtonKind.Link,
            Size = new Size(112, 24),
            Font = new Font("Segoe UI", 9.25F, FontStyle.Regular, GraphicsUnit.Point),
            TabStop = true,
            Margin = new Padding(0),
        };
        button.Click += (_, _) => OpenNetworkAddressesPreview();
        return button;
    }

    /// <summary>
    /// Opens the shared read-only Network addresses preview from the current snapshot. Logs IP_PREVIEW_OPENED with
    /// counts only (never an address); the overview keeps showing only the preview links.
    /// </summary>
    private void OpenNetworkAddressesPreview()
    {
        if (IsDisposed) return;
        var snapshot = _systemSnapshot;
        var ipv4 = NetworkAddresses.Clean(snapshot?.IPv4Addresses);
        var ipv6 = NetworkAddresses.Clean(snapshot?.IPv6Addresses);
        try { AppLog.Info(NetworkAddresses.BuildOpenedLog(ipv4.Count, ipv6.Count)); }
        catch { }
        using var dialog = new NetworkAddressesDialog(_palette, ipv4, ipv6);
        var ownerVisible = Visible && WindowState != FormWindowState.Minimized;
        if (ownerVisible) dialog.ShowDialog(this);
        else dialog.ShowDialog();
    }

    /// <summary>Resolves the System card a Live overview jump source points at (null for an unknown source).</summary>
    private CardPanel? ResolveSystemJumpCard(string source) => source switch
    {
        SystemOverviewNav.CpuSource => _systemCpuCard,
        SystemOverviewNav.MemorySource => _systemMemoryCard,
        SystemOverviewNav.GpuSource => _systemGpuCard,
        SystemOverviewNav.DiskSource => _systemDiskCard,
        SystemOverviewNav.BrightnessSource => _systemQuickControlsCard,
        _ => null,
    };

    /// <summary>Clicking the active System nav item returns to the Live overview (top of the page); otherwise opens System.</summary>
    private void OnSystemNavClicked()
    {
        if (IsDisposed) return;
        if (_currentPageName == "System" && _pages.TryGetValue("System", out var page) && page is not null && page.Visible && !page.IsDisposed)
        {
            if (page.ScrollOffset > 0) AppLog.Info("SYSTEM_SCROLL_TOP: from=" + page.ScrollOffset.ToString(CultureInfo.InvariantCulture));
            page.AnimateScrollTo(0);
            return;
        }
        ShowPage("System");
    }

    /// <summary>
    /// 0.55: activates a Live overview tile (or the Brightness link): scroll the matching System card to the top of the
    /// viewport (not merely if it is off-screen), flash its short accent highlight and log SYSTEM_JUMP (metadata only).
    /// Memory/GPU/Disk live in Detailed view, so a Basic-view click opens Detailed first under the normal free-preview rules.
    /// </summary>
    private void JumpToSystemSection(string source)
    {
        if (IsDisposed || _currentPageName != "System") return;
        if (!_pages.TryGetValue("System", out var page) || page is null || page.IsDisposed || !page.Visible) return;
        var target = SystemOverviewNav.TargetForSource(source);
        var card = ResolveSystemJumpCard(source);
        if (target.Length == 0 || card is null || card.IsDisposed) return;
        if (!card.Visible && _systemViewBasic)
        {
            // The target card is hidden by the two-card Basic view: switch to Detailed through the same path as the
            // Detailed selector (free previews, gate when exhausted) so the jump has a real destination.
            AppLog.Info("SYSTEM_JUMP_VIEW: source=" + source + "; from=Basic; to=Detailed");
            SetSystemViewMode(basic: false, persist: true);
            if (_systemViewBasic || card.IsDisposed || !card.Visible) return;
        }
        if (!card.Visible) return;
        // Same arithmetic as RevealQuickControls: summed Top values are viewport-relative (the scroll page shifts its
        // children), so add the current scroll offset to get the card's position in the page content.
        var cardTop = 0;
        for (Control? control = card; control is not null && !ReferenceEquals(control, page); control = control.Parent)
            cardTop += control.Top;
        var cardContentTop = cardTop + page.ScrollOffset;
        var from = page.ScrollOffset;
        var to = SystemOverviewNav.JumpScrollTarget(cardContentTop, page.ContentHeight, page.ClientSize.Height);
        AppLog.Info(SystemOverviewNav.BuildJumpLog(source, from, to));
        page.AnimateScrollTo(to);
        card.HighlightAccent();
        AppLog.Info(SystemOverviewNav.BuildHighlightLog(target, CardPanel.AccentHighlightDurationMs));
    }

    /// <summary>
    /// Updates the Timers card from the service's single active timer (read-only snapshot): active countdown +
    /// "Set for ..." detail + enabled Cancel timer, or "No timer is running." + hint + disabled button. Called on
    /// every refresh (1 s tick, page show, Refresh now) and right after the Cancel timer button is clicked.
    /// </summary>
    private void UpdateSystemTimersCard()
    {
        if (_systemTimerCountdownLabel is null || _systemCancelTimerButton is null) return;
        SystemTimerService.TimerSnapshot? timer = null;
        try { timer = _service.CurrentTimer; } catch { }
        if (timer is null)
        {
            const string none = "No timer is running.";
            const string hint = "Say: set a timer for 5 minutes.";
            if (!string.Equals(_systemTimerCountdownLabel.Text, none, StringComparison.Ordinal)) _systemTimerCountdownLabel.Text = none;
            if (!string.Equals(_systemTimerDetailLabel.Text, hint, StringComparison.Ordinal)) _systemTimerDetailLabel.Text = hint;
            if (_systemCancelTimerButton.Enabled) _systemCancelTimerButton.Enabled = false;
            return;
        }
        _systemTimerCountdownLabel.Text = "Timer: " + TimerCommandParser.FormatCountdown(timer.Remaining) + " left.";
        _systemTimerDetailLabel.Text = "Set for " + TimerCommandParser.FormatDuration(timer.Duration) + ".";
        if (!_systemCancelTimerButton.Enabled) _systemCancelTimerButton.Enabled = true;
    }

    /// <summary>
    /// Cancel timer button: cancels the active voice timer through the service (same TIMER_CANCELLED log, notification
    /// and Home-history entry as saying "cancel timer"), then updates the card immediately. If the timer already
    /// fired or was cancelled in the meantime the service returns false (TIMER_CANCEL_NONE) and the card shows none.
    /// </summary>
    private void OnSystemCancelTimerClicked(object? sender, EventArgs e)
    {
        try { _service.CancelTimerFromUi(); }
        catch (Exception ex) { AppLog.Warn("SYSTEM_TIMER_CANCEL_FAILED: " + ex.GetType().Name); }
        UpdateSystemTimersCard();
        if (_interfaceReady && _currentPageName == "System" && Visible) RelayoutCurrentPage();
    }

    /// <summary>Builds one themed Quick action button: accessible name = visible text, keyboard focusable (TabStop).</summary>
    private ModernButton MakeSystemQuickActionButton(string text, int width, string action)
    {
        var button = new ModernButton
        {
            Text = text,
            Kind = ButtonKind.Secondary,
            Size = new Size(width, 36),
            Margin = new Padding(0, 0, 8, 8),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
        };
        button.AccessibleName = text;
        button.AccessibleDescription = action switch
        {
            "screenshot" => "Take a screenshot using your chosen Screenshots setting: ShareX, the Ask what to capture prompt, or the active monitor directly.",
            "lock" => "Lock this PC immediately.",
            "settings" => "Open the Windows Settings app.",
            "taskmanager" => "Open Task Manager.",
            _ => "Open the Hex Voice Assistant logs folder.",
        };
        button.Click += (_, _) => OnSystemQuickActionClicked(action);
        return button;
    }

    /// <summary>
    /// Runs one Quick action - the same built-in actions the voice commands use: screenshot via
    /// SystemActions.SaveScreenshot (same folder/naming + SCREENSHOT_SAVED log), Lock via NativeMethods.LockWorkStation
    /// (ACTION LOCK), Settings/Task Manager via AppLauncher.TryOpenShellTarget (ACTION SETTINGS / ACTION TASK_MANAGER),
    /// logs via the existing Settings Open logs handler. With HEXVOICE_E2E_QUICK_ACTIONS_DRY_RUN=1 nothing real runs:
    /// only QUICK_ACTION_DRY_RUN action=... is logged and the card shows a dry-run note.
    /// </summary>
    private void OnSystemQuickActionClicked(string action)
    {
        if (_systemQuickActionsDryRun)
        {
            AppLog.Info("QUICK_ACTION_DRY_RUN action=" + action);
            SetSystemQuickStatus(action switch
            {
                "screenshot" => "Dry run: screenshot not saved.",
                "lock" => "Dry run: PC not locked.",
                "settings" => "Dry run: Windows settings not opened.",
                "taskmanager" => "Dry run: Task Manager not opened.",
                _ => "Dry run: logs folder not opened.",
            });
            return;
        }

        try
        {
            switch (action)
            {
                case "screenshot":
                    RunQuickScreenshot();
                    break;
                case "lock":
                    if (!NativeMethods.LockWorkStation())
                        throw new InvalidOperationException("Windows refused the lock request.");
                    AppLog.Info("ACTION LOCK");
                    SetSystemQuickStatus("Lock requested.");
                    break;
                case "settings":
                    if (!AppLauncher.TryOpenShellTarget("ms-settings:", out var settingsError))
                        throw new InvalidOperationException(settingsError ?? "Could not open Settings.");
                    AppLog.Info("ACTION SETTINGS");
                    // 0.46: terminal wording - a persistent "Opening ..." quick status is what made cancelled/closed
                    // ShareX and other hand-offs look stuck in progress.
                    SetSystemQuickStatus("Opened Windows Settings.");
                    ShowBalloon("Opened Settings");
                    break;
                case "taskmanager":
                    if (!AppLauncher.TryOpenShellTarget("taskmgr.exe", out var taskManagerError))
                        throw new InvalidOperationException(taskManagerError ?? "Could not open Task Manager.");
                    AppLog.Info("ACTION TASK_MANAGER");
                    SetSystemQuickStatus("Opened Task Manager.");
                    ShowBalloon("Opened Task Manager");
                    break;
                case "logs":
                    OpenLogsFolder();
                    AppLog.Info("ACTION OPEN_LOGS");
                    SetSystemQuickStatus("Opened the logs folder.");
                    break;
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("QUICK_ACTION_" + action.ToUpperInvariant() + "_FAILED: " + ex.Message);
            SetSystemQuickStatus("That action failed: " + ex.Message, error: true);
        }
    }

    /// <summary>
    /// 0.35 Quick action "Take a screenshot": the same flow as the voice command — ShareX launches ShareX directly
    /// (region capture), Built-in + Ask what to capture on shows the themed prompt (screen / All monitors / ShareX /
    /// Cancel, plus the copy-to-clipboard checkbox), Built-in + Ask off captures the active monitor directly.
    /// The QUICK_ACTIONS_DRY_RUN seam returns earlier and never prompts/captures.
    /// </summary>
    private void RunQuickScreenshot()
    {
        var preferences = ScreenshotPreferences.FromSettings(_settings);
        var actions = new SystemActions();
        // 0.35 test-only seam (HEXVOICE_E2E_QUICK_ACTION_SCREENSHOT_DRY_RUN=1): run the same Settings/prompt choices
        // (including the real themed prompt when Ask is on) but skip the actual capture/clipboard/ShareX launch.
        // Separate from QUICK_ACTIONS_DRY_RUN, which keeps its old "log and never prompt" behaviour.
        var dryRun = string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_E2E_QUICK_ACTION_SCREENSHOT_DRY_RUN"), "1", StringComparison.Ordinal);
        if (preferences.UseShareX)
        {
            if (dryRun) { RunQuickScreenshotDryShareX(); return; }
            LaunchQuickShareX(actions);
            return;
        }
        if (!preferences.AskWhatToCapture)
        {
            if (dryRun) { RunQuickScreenshotDryBuiltIn(); return; }
            SaveQuickScreenshotActive(actions);
            return;
        }

        var screens = ScreenshotEnvironment.GetScreens();
        if (screens.Count == 0)
        {
            FailQuickScreenshot("no screens were reported", "Could not take a screenshot.");
            return;
        }
        string? sharexPath = ShareXSupport.FindExecutable();
        var request = new ScreenshotPromptRequest(screens, !string.IsNullOrWhiteSpace(sharexPath), sharexPath);
        ScreenshotPromptChoice choice;
        try
        {
            choice = ScreenshotPromptDialog.Prompt(request);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or ThreadStateException)
        {
            FailQuickScreenshot("screenshot prompt failed: " + ex.Message, "Could not show the screenshot options.");
            return;
        }

        if (choice.Kind == ScreenshotPromptChoiceKind.Cancel)
        {
            AppLog.Info("SCREENSHOT_CANCELLED");
            SetSystemQuickStatus("Screenshot cancelled.");
            return;
        }
        if (choice.Kind == ScreenshotPromptChoiceKind.ShareX)
        {
            if (dryRun) { RunQuickScreenshotDryShareX(); return; }
            LaunchQuickShareX(actions);
            return;
        }
        if (dryRun) { RunQuickScreenshotDryBuiltIn(); return; }
        if (choice.Kind == ScreenshotPromptChoiceKind.AllMonitors)
        {
            if (choice.CopyToClipboard)
            {
                if (!actions.CopyAllMonitorsScreenshotToClipboard())
                {
                    FailQuickScreenshot("the clipboard did not accept the image (it may be busy)", "I couldn't copy the screenshot to the clipboard. The clipboard may be busy.");
                    return;
                }
                AppLog.Info("SCREENSHOT_CLIPBOARD monitors=all");
                SetSystemQuickStatus("Screenshot copied to clipboard.");
                ShowBalloon("Screenshot copied to clipboard.");
                return;
            }
            var allPath = actions.SaveScreenshotAllMonitors();
            if (string.IsNullOrWhiteSpace(allPath))
            {
                FailQuickScreenshot("the screen could not be captured", "Could not take a screenshot.");
                return;
            }
            AppLog.Info("SCREENSHOT_SAVED monitors=all " + allPath);
            SetSystemQuickStatus("Screenshot saved to " + allPath);
            ShowBalloon("Screenshot saved to " + allPath);
            return;
        }

        // A specific screen was chosen. Re-read the screen list so a display change while the prompt was open
        // can never capture the wrong screen.
        var currentScreens = ScreenshotEnvironment.GetScreens();
        var index = choice.ScreenIndex;
        if (index < 0 || index >= currentScreens.Count)
        {
            FailQuickScreenshot("the chosen screen is no longer available (index=" + (index + 1) + ", screens=" + currentScreens.Count + ")", "That screen is no longer available. Try again.");
            return;
        }
        if (choice.CopyToClipboard)
        {
            if (!actions.CopyScreenshotOfScreenToClipboard(index))
            {
                FailQuickScreenshot("the clipboard did not accept the image (it may be busy)", "I couldn't copy the screenshot to the clipboard. The clipboard may be busy.");
                return;
            }
            AppLog.Info("SCREENSHOT_CLIPBOARD screen=" + (index + 1));
            SetSystemQuickStatus("Screenshot copied to clipboard.");
            ShowBalloon("Screenshot copied to clipboard.");
            return;
        }
        var path = actions.SaveScreenshotOfScreen(index);
        if (string.IsNullOrWhiteSpace(path))
        {
            FailQuickScreenshot("the screen could not be captured", "Could not take a screenshot.");
            return;
        }
        AppLog.Info("SCREENSHOT_SAVED screen=" + (index + 1) + " " + path);
        SetSystemQuickStatus("Screenshot saved to " + path);
        ShowBalloon("Screenshot saved to " + path);
    }

    private void RunQuickScreenshotDryBuiltIn()
    {
        AppLog.Info("QUICK_ACTION_DRY_RUN action=screenshot");
        AppLog.Info("SCREENSHOT_DRY_RUN");
        SetSystemQuickStatus("Dry run: screenshot not saved.");
    }

    private void RunQuickScreenshotDryShareX()
    {
        AppLog.Info("QUICK_ACTION_DRY_RUN action=screenshot");
        var sharex = ShareXSupport.FindExecutable();
        if (string.IsNullOrWhiteSpace(sharex))
        {
            AppLog.Warn("SHAREX_SCREENSHOT_FAILED: ShareX wasn't found");
            FailQuickScreenshot("ShareX wasn't found", "ShareX wasn't found. Install it or use the built-in screenshot.");
            return;
        }
        AppLog.Info("SHAREX_SCREENSHOT path=" + sharex); // planned launch only; dry-run never launches ShareX
        SetSystemQuickStatus("Dry run: ShareX not launched.");
    }

    private void SaveQuickScreenshotActive(SystemActions actions)
    {
        var path = actions.SaveScreenshot();
        if (string.IsNullOrWhiteSpace(path))
        {
            FailQuickScreenshot("the screen could not be captured", "Could not take a screenshot.");
            return;
        }
        AppLog.Info("SCREENSHOT_SAVED " + path);
        SetSystemQuickStatus("Screenshot saved to " + path);
        ShowBalloon("Screenshot saved to " + path);
    }

    private void LaunchQuickShareX(SystemActions actions)
    {
        var sharex = ShareXSupport.FindExecutable();
        if (string.IsNullOrWhiteSpace(sharex))
        {
            AppLog.Warn("SHAREX_SCREENSHOT_FAILED: ShareX wasn't found");
            FailQuickScreenshot("ShareX wasn't found", "ShareX wasn't found. Install it or use the built-in screenshot.");
            return;
        }
        if (!actions.LaunchShareXRegion(sharex!, out var error))
        {
            var detail = error ?? "the ShareX launch failed";
            AppLog.Warn("SHAREX_SCREENSHOT_FAILED: " + detail);
            FailQuickScreenshot(detail, "I couldn't open ShareX.");
            return;
        }
        AppLog.Info("SHAREX_SCREENSHOT path=" + sharex);
        // 0.46: ShareX's own region-capture UI owns the rest of the task (the user may capture or cancel there).
        // Never leave the persistent quick status as "Opening ShareX..." - use the same terminal hand-off wording as
        // the voice path. A later screenshot outcome (saved / cancelled / failure) replaces this text.
        SetSystemQuickStatus(SystemCommandExecutor.ShareXOpenedMessage);
        ShowBalloon(SystemCommandExecutor.ShareXOpenedMessage);
    }

    private void FailQuickScreenshot(string detail, string status)
    {
        AppLog.Warn("QUICK_ACTION_SCREENSHOT_FAILED: " + detail);
        SetSystemQuickStatus(status, error: true);
    }

    /// <summary>Updates the status line under the Quick action buttons and re-fits the page if the text wraps.</summary>
    private void SetSystemQuickStatus(string text, bool error = false)
    {
        if (_systemQuickStatus is null) return;
        _systemQuickStatus.Text = text;
        _systemQuickStatus.Tag = error ? "danger" : "muted";
        _systemQuickStatus.ForeColor = error ? _palette.Danger : _palette.TextSecondary;
        if (_interfaceReady && _currentPageName == "System" && Visible) RelayoutCurrentPage();
    }

    // ----- 0.32 dashboard: graph blocks, Storage, GPU, Processes, richer About -------------------------------

    private static TableLayoutPanel MakeSystemGraphBlock(string caption, string accessibleName, out Label nowLabel, out SystemGraphControl graph, out Label statsLabel)
    {
        var block = new TableLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 3,
            Margin = new Padding(0, 8, 0, 4),
            Padding = new Padding(0),
        };
        block.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        block.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        block.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        block.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        block.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var header = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0), Padding = new Padding(0) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var captionLabel = MakeLabel(caption, 9.75F, FontStyle.Bold);
        captionLabel.Margin = new Padding(0);
        nowLabel = MakeLabel("Measuring...", 10.5F, FontStyle.Bold);
        nowLabel.AutoSize = true;
        nowLabel.TextAlign = ContentAlignment.MiddleRight;
        nowLabel.Margin = new Padding(0);
        nowLabel.AccessibleDescription = caption + " current reading.";
        header.Controls.Add(captionLabel, 0, 0);
        header.Controls.Add(nowLabel, 1, 0);
        block.Controls.Add(header, 0, 0);
        block.SetColumnSpan(header, 2);

        graph = new SystemGraphControl(SystemHistorySeconds)
        {
            GraphName = accessibleName,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 0),
        };
        block.Controls.Add(graph, 0, 1);
        block.SetColumnSpan(graph, 2);

        statsLabel = MakeLabel(string.Empty, 8.25F, FontStyle.Regular, "muted");
        statsLabel.AutoSize = true;
        statsLabel.Margin = new Padding(0, 3, 0, 0);
        statsLabel.AccessibleDescription = caption + " summary: average, minimum and maximum over the last 60 seconds.";
        block.Controls.Add(statsLabel, 0, 2);
        block.SetColumnSpan(statsLabel, 2);
        return block;
    }

    /// <summary>Updates every 0.34 dashboard card from one snapshot (null snapshot = read failed: show fallbacks).</summary>
    private void UpdateSystemDashboard(SystemPageSnapshot? snapshot)
    {
        UpdateSystemKpis(snapshot);
        UpdateSystemGraphs(snapshot);
        UpdateSystemCores(snapshot);
        UpdateSystemStorage(snapshot);
        UpdateSystemGpu(snapshot);
        UpdateSystemProcesses(snapshot);
        UpdateSystemSpecsSummary(snapshot);
    }

    /// <summary>KPI tone for a 0..100 reading: normal below 65, warning 65-84, danger at 85+ (same bands as UsageStatus,
    /// core heat and the ring gauge); muted when unavailable.</summary>
    private static KpiTone ToneFor(int? percent, bool available) =>
        !available || percent is null ? KpiTone.Muted : (percent.Value >= 85 ? KpiTone.Danger : (percent.Value >= 65 ? KpiTone.Warning : KpiTone.Normal));

    private static string CpuKpiDetail(SystemPageSnapshot? snapshot)
    {
        var n = snapshot?.CoreUsagePercent?.Count ?? snapshot?.CpuThreads ?? 0;
        return n > 0 ? n.ToString(CultureInfo.InvariantCulture) + " logical processors" : "Total CPU load";
    }

    private static string GpuKpiDetail(SystemPageSnapshot? snapshot)
    {
        if (snapshot is null) return "GPU unavailable";
        if (snapshot.GpuMemoryUsedBytes is long used && snapshot.GpuMemoryUsedBytes >= 0) return SystemMetrics.FormatBytes(used) + " VRAM in use";
        return "GPU utilization";
    }

    /// <summary>Four KPI tiles (CPU, Memory, GPU, Disk): live value, sparkline of the 60 s history, status chip and detail.</summary>
    private void UpdateSystemKpis(SystemPageSnapshot? snapshot)
    {
        if (_systemKpiCpu is null) return;
        var cpuAvailable = snapshot?.CpuAvailable ?? false;
        var cpuPercent = snapshot?.CpuUsagePercent;
        _systemKpiCpu.SetData("CPU",
            cpuAvailable && cpuPercent is int c ? c.ToString(CultureInfo.InvariantCulture) + "%" : "Unavailable",
            CpuKpiDetail(snapshot), _cpuHistory.ToArray(), ToneFor(cpuPercent, cpuAvailable));
        _systemKpiCpu.ChipText = snapshot is null ? "Unavailable" : SystemMetrics.UsageStatus(cpuPercent, cpuAvailable);

        var memPercent = snapshot is null ? null : SystemMetrics.MemoryPercent(snapshot.MemoryUsedBytes, snapshot.MemoryTotalBytes);
        _systemKpiMemory.SetData("Memory",
            memPercent is int m ? m.ToString(CultureInfo.InvariantCulture) + "%" : "Unavailable",
            snapshot is null || snapshot.MemoryTotalBytes <= 0
                ? "Memory information unavailable"
                : SystemMetrics.FormatBytes(snapshot.MemoryUsedBytes) + " used of " + SystemMetrics.FormatBytes(snapshot.MemoryTotalBytes),
            _memoryHistory.ToArray(), ToneFor(memPercent, snapshot is not null && snapshot.MemoryTotalBytes > 0));
        _systemKpiMemory.ChipText = snapshot is null ? "Unavailable" : SystemMetrics.UsageStatus(memPercent, snapshot.MemoryTotalBytes > 0);

        var gpuAvailable = snapshot?.GpuUsageAvailable ?? false;
        var gpuPercent = snapshot?.GpuUsagePercent;
        _systemKpiGpu.SetData("GPU",
            gpuAvailable && gpuPercent is int g ? g.ToString(CultureInfo.InvariantCulture) + "%" : "Unavailable",
            GpuKpiDetail(snapshot), _gpuHistory.ToArray(), ToneFor(gpuPercent, gpuAvailable));
        _systemKpiGpu.ChipText = snapshot is null ? "Unavailable" : SystemMetrics.UsageStatus(gpuPercent, gpuAvailable);

        var diskAvailable = snapshot?.DiskActivityAvailable ?? false;
        var diskPercent = snapshot?.DiskActivityPercent;
        _systemKpiDisk.SetData("Disk activity",
            diskAvailable && diskPercent is int d ? d.ToString(CultureInfo.InvariantCulture) + "%" : "Unavailable",
            "active time · all disks", _diskHistory.ToArray(), ToneFor(diskPercent, diskAvailable));
        _systemKpiDisk.ChipText = snapshot is null ? "Unavailable" : SystemMetrics.UsageStatus(diskPercent, diskAvailable);
        _systemKpiSummaryLabel.Text = snapshot is null
            ? "Live readings unavailable"
            : "CPU " + _systemKpiCpu.Value + " · Memory " + _systemKpiMemory.Value + " · GPU " + _systemKpiGpu.Value + " · Disk activity " + _systemKpiDisk.Value;
    }

    private void UpdateSystemGraphs(SystemPageSnapshot? snapshot)
    {
        if (_systemCpuGraph is null) return;
        var cpu = snapshot is { CpuAvailable: true } ? snapshot.CpuUsagePercent : null;
        var memory = snapshot is null ? null : SystemMetrics.MemoryPercent(snapshot.MemoryUsedBytes, snapshot.MemoryTotalBytes);
        var gpu = snapshot is { GpuUsageAvailable: true } ? snapshot.GpuUsagePercent : null;
        var disk = snapshot is { DiskActivityAvailable: true } ? snapshot.DiskActivityPercent : null;
        if (snapshot is not null)
        {
            if (cpu is int c) _cpuHistory.Add(c);
            if (memory is int m) _memoryHistory.Add(m);
            if (gpu is int g) _gpuHistory.Add(g);
            if (disk is int d) _diskHistory.Add(d);
        }
        _systemCpuNowLabel.Text = snapshot is null ? "Unavailable" : SystemMetrics.FormatCpuUsage(snapshot.CpuUsagePercent, snapshot.CpuAvailable);
        _systemMemoryNowLabel.Text = snapshot is null ? "Unavailable" : (memory is int mp ? mp.ToString(CultureInfo.InvariantCulture) + "%" : "Unavailable");
        _systemGpuNowLabel.Text = snapshot is null ? "Unavailable" : SystemMetrics.FormatGpuUsage(snapshot.GpuUsagePercent, snapshot.GpuUsageAvailable);
        _systemDiskNowLabel.Text = snapshot is null ? "Unavailable" : SystemMetrics.FormatDiskActivity(snapshot.DiskActivityPercent, snapshot.DiskActivityAvailable);
        _systemCpuGraph.SetHistory(_cpuHistory.ToArray());
        _systemMemoryGraph.SetHistory(_memoryHistory.ToArray());
        _systemGpuGraph.SetHistory(_gpuHistory.ToArray());
        _systemDiskGraph.SetHistory(_diskHistory.ToArray());
        _systemCpuStatsLabel.Text = snapshot is null ? "Collecting samples..." : SystemMetrics.FormatHistorySummary(_cpuHistory, "%", SystemSecondsPerSample);
        _systemMemoryStatsLabel.Text = snapshot is null ? "Collecting samples..." : SystemMetrics.FormatHistorySummary(_memoryHistory, "%", SystemSecondsPerSample);
        _systemGpuStatsLabel.Text = snapshot is null ? "Collecting samples..." : (snapshot.GpuUsageAvailable ? SystemMetrics.FormatHistorySummary(_gpuHistory, "%", SystemSecondsPerSample) : "GPU utilization unavailable");
        _systemDiskStatsLabel.Text = snapshot is null ? "Collecting samples..." : (snapshot.DiskActivityAvailable ? SystemMetrics.FormatHistorySummary(_diskHistory, "%", SystemSecondsPerSample) : "Disk activity unavailable");
        _systemMemoryLabel.Text = snapshot is null ? "Unavailable" : SystemMetrics.FormatMemory(snapshot.MemoryUsedBytes, snapshot.MemoryTotalBytes);
        _systemMemoryGauge.SetValue(memory, memory is int mg ? mg.ToString(CultureInfo.InvariantCulture) + "%" : "--", "Memory");
        _systemGpuGauge.SetValue(gpu, gpu is int gg ? gg.ToString(CultureInfo.InvariantCulture) + "%" : "--", "GPU");
    }

    /// <summary>One dot + caption in the CPU heat legend (calm accent / warm amber / hot red, coloured each tick).</summary>
    private static void AddSystemLegendItem(FlowLayoutPanel legend, Label[] dots, int index, string caption)
    {
        var dot = MakeLabel("●", 8F, FontStyle.Regular);
        dot.Margin = new Padding(index == 0 ? 0 : 10, 0, 3, 0);
        dot.AccessibleDescription = caption + " heat tile colour";
        var text = MakeLabel(caption, 8.25F, FontStyle.Regular, "muted");
        text.Margin = new Padding(0, 1, 0, 0);
        legend.Controls.Add(dot);
        legend.Controls.Add(text);
        dots[index] = dot;
    }

    /// <summary>0.36 CPU card header: model · cores · logical processors · base clock, plus the legend dot colours.</summary>
    private void UpdateSystemCpuHeader(SystemPageSnapshot? snapshot)
    {
        if (_systemCpuHardwareLabel is not null)
        {
            _systemCpuHardwareLabel.Text = snapshot is null
                ? "CPU details unavailable"
                : SystemMetrics.FormatCpuHardwareLine(snapshot.CpuName, snapshot.CpuCores, snapshot.CpuThreads, snapshot.CpuBaseMhz, snapshot.CpuCurrentGhz);
        }
        if (_systemCoreLegendDots.Length == 3)
        {
            if (_systemCoreLegendDots[0].ForeColor != _palette.Accent) _systemCoreLegendDots[0].ForeColor = _palette.Accent;
            if (_systemCoreLegendDots[1].ForeColor != _palette.Warning) _systemCoreLegendDots[1].ForeColor = _palette.Warning;
            if (_systemCoreLegendDots[2].ForeColor != _palette.Danger) _systemCoreLegendDots[2].ForeColor = _palette.Danger;
        }
    }

    /// <summary>
    /// Per-core heat grid: one CoreUsage per logical processor with its own 60 s / 120-sample mini history; the summary
    /// line carries count/average/min/max. First sample is "Measuring...", unsupported queries hide the grid and say
    /// "Per-core usage unavailable". A change in core count (or availability) marks the page for a structural refit.
    /// </summary>
    private void UpdateSystemCores(SystemPageSnapshot? snapshot)
    {
        if (_systemCoreGrid is null) return;
        UpdateSystemCpuHeader(snapshot);
        var cores = snapshot is { CoreUsageAvailable: true } ? snapshot.CoreUsagePercent : null;
        if (snapshot is null || !snapshot.CoreUsageAvailable)
        {
            if (!string.Equals(_systemCoreSignature, "unavailable", StringComparison.Ordinal))
            {
                _systemCoreSignature = "unavailable";
                _systemRelayoutDue = true;
            }
            _systemCoreSummaryLabel.Text = "Per-core usage unavailable";
            _systemCoreSummaryLabel.Visible = !_systemViewBasic;
            _systemCoreLegend.Visible = !_systemViewBasic;
            _systemCoreGrid.Visible = false;
            return;
        }
        if (cores is null || cores.Count == 0)
        {
            if (!string.Equals(_systemCoreSignature, "measuring", StringComparison.Ordinal))
            {
                _systemCoreSignature = "measuring";
                _systemRelayoutDue = true;
            }
            _systemCoreSummaryLabel.Text = "Measuring per-core usage...";
            _systemCoreSummaryLabel.Visible = !_systemViewBasic;
            _systemCoreLegend.Visible = !_systemViewBasic;
            _systemCoreGrid.Visible = !_systemViewBasic;
            return;
        }
        var n = cores.Count;
        if (_coreHistories.Length != n)
        {
            _coreHistories = new SystemHistory[n];
            for (var i = 0; i < n; i++) _coreHistories[i] = new SystemHistory(SystemHistoryCapacity);
            _coreValues = new int[n];
        }
        var usages = new List<CoreUsage>(n);
        for (var i = 0; i < n; i++)
        {
            var value = Math.Clamp(cores[i], 0, 100);
            _coreValues[i] = value;
            _coreHistories[i].Add(value);
            usages.Add(new CoreUsage(i, "CPU " + (i + 1).ToString(CultureInfo.InvariantCulture), value, _coreHistories[i].ToArray()));
        }
        var signature = "cores:" + n.ToString(CultureInfo.InvariantCulture);
        if (!string.Equals(signature, _systemCoreSignature, StringComparison.Ordinal))
        {
            _systemCoreSignature = signature;
            _systemRelayoutDue = true;
        }
        _systemCoreSummaryLabel.Text = SystemMetrics.FormatCoreSummary(cores);
        _systemCoreSummaryLabel.Visible = !_systemViewBasic;
        _systemCoreLegend.Visible = !_systemViewBasic;
        _systemCoreGrid.Visible = !_systemViewBasic;
        _systemCoreGrid.SetCores(usages);
    }

    private void UpdateSystemStorage(SystemPageSnapshot? snapshot)
    {
        if (_systemDriveRows is null) return;
        var drives = snapshot?.Drives ?? Array.Empty<DriveSnapshot>();
        var signature = string.Join("|", drives.Select(d => d.Name + "/" + d.VolumeLabel + "/" + d.Kind + "/" + (d.IsSystem ? "1" : "0")));
        if (!string.Equals(signature, _systemDriveSignature, StringComparison.Ordinal))
        {
            _systemDriveSignature = signature;
            _systemDriveRows.SuspendLayout();
            try
            {
                var old = new List<Control>();
                foreach (Control control in _systemDriveRows.Controls) old.Add(control);
                _systemDriveRows.Controls.Clear();
                _systemDriveRows.RowStyles.Clear();
                _systemDriveRows.RowCount = 0;
                foreach (var control in old) control.Dispose();
                _systemDriveRowViews.Clear();
                _systemRelayoutDue = true;
                foreach (var drive in drives)
                {
                    // Windows-Storage-style row: folder glyph + natural name (link) + bold % + "X used of Y" +
                    // thick rounded bar with the percentage inside. Whole row/name/bar opens the fixed drive root.
                    var row = new SystemDriveRow(drive) { Dock = DockStyle.Fill };
                    row.ApplyTheme(_palette, _palette.CardBackground);
                    var captured = drive;
                    row.OpenRequested += (_, _) => OpenSystemDrive(captured);
                    var index = _systemDriveRows.RowCount;
                    _systemDriveRows.RowCount = index + 1;
                    _systemDriveRows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    _systemDriveRows.Controls.Add(row, 0, index);
                    _systemDriveRowViews.Add(row);
                }
            }
            finally
            {
                _systemDriveRows.ResumeLayout();
            }
        }
        for (var i = 0; i < _systemDriveRowViews.Count && i < drives.Count; i++)
        {
            if (!ReferenceEquals(_systemDriveRowViews[i].Drive, drives[i])) _systemDriveRowViews[i].UpdateDrive(drives[i]);
        }
        _systemStorageNote.Text = SystemMetrics.FormatStorageSummary(drives);
    }

    /// <summary>
    /// Storage row / name / bar click: open the drive root in File Explorer. The only path passed to explorer.exe is
    /// the fixed root built from the snapshot's drive letter (SystemStorageActions.TryGetRoot — never arbitrary text).
    /// HEXVOICE_E2E_OPEN_DRIVE_DRY_RUN=1 (or the quiet UI harness) only logs OPEN_DRIVE_DRY_RUN path=... and opens
    /// nothing, so the harness can check the click without launching Explorer.
    /// </summary>
    private void OpenSystemDrive(DriveSnapshot drive)
    {
        var dryRun = SystemStorageActions.DryRunEnabled();
        var result = SystemStorageActions.OpenDrive(drive, dryRun: dryRun);
        try { if (result.LogLine is not null) AppLog.Info(result.LogLine); } catch { }
        var display = SystemStorageActions.DisplayName(drive);
        if (_systemStorageStatus is not null)
        {
            _systemStorageStatus.Visible = true;
            if (!result.Success)
            {
                _systemStorageStatus.Text = "Couldn't open " + display + " in File Explorer.";
                _systemStorageStatus.ForeColor = _palette.Danger;
            }
            else
            {
                _systemStorageStatus.Text = dryRun
                    ? "Dry run: would open " + result.Root + " in File Explorer."
                    : "Opened " + display + " in File Explorer.";
                _systemStorageStatus.ForeColor = _palette.TextSecondary;
            }
        }
        if (_interfaceReady && _currentPageName == "System" && Visible) RelayoutCurrentPage();
    }

    // ----- 0.34 add-ons: Detailed / Basic System view, header selector, and first-paint prefill -----

    /// <summary>
    /// Adds the Detailed / Basic segmented selector to the shared page header (only shown while the System page is
    /// active). Fixed accessible names ("System view Detailed"/"System view Basic"); the selected state is described
    /// in AccessibleDescription ("Selected. ...") and shown by the Primary accent segment.
    /// </summary>
    private void WireSystemViewSelector(Panel header)
    {
        _systemViewHeader = header;
        _systemViewDetailedButton = new ModernButton
        {
            Text = "Detailed",
            Kind = ButtonKind.Primary,
            Size = new Size(82, 30),
            Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point),
            TabStop = true,
            Visible = false,
            AccessibleName = "System view Detailed",
            AccessibleDescription = "Not selected. Switches to the full System dashboard.",
        };
        _systemViewBasicButton = new ModernButton
        {
            Text = "Basic",
            Kind = ButtonKind.Secondary,
            Size = new Size(82, 30),
            Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point),
            TabStop = true,
            Visible = false,
            AccessibleName = "System view Basic",
            AccessibleDescription = "Not selected. Switches to a calmer essentials-only view.",
        };
        _systemViewStateLabel = new Label
        {
            AutoSize = true,
            Text = "Detailed view",
            Font = new Font("Segoe UI", 8.25F, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = _palette.TextSecondary,
            UseMnemonic = false,
            Visible = false,
            Tag = "muted",
        };
        _systemViewStateLabel.AccessibleDescription = "The System view currently selected: Detailed or Basic.";
        _systemViewDetailedButton.Click += (_, _) => SetSystemViewMode(basic: false, persist: true);
        _systemViewBasicButton.Click += (_, _) => SetSystemViewMode(basic: true, persist: true);
        header.Controls.Add(_systemViewStateLabel);
        header.Controls.Add(_systemViewDetailedButton);
        header.Controls.Add(_systemViewBasicButton);
        _systemViewDetailedButton.SizeChanged += (_, _) => PositionSystemViewSelector();
        _systemViewBasicButton.SizeChanged += (_, _) => PositionSystemViewSelector();
        _micChip.SizeChanged += (_, _) => PositionSystemViewSelector();
        header.Resize += (_, _) => PositionSystemViewSelector();
        PositionSystemViewSelector();
    }

    private void PositionSystemViewSelector()
    {
        if (_systemViewHeader is null || _systemViewDetailedButton is null || _systemViewBasicButton is null) return;
        var header = _systemViewHeader;
        var right = Math.Max(0, header.ClientSize.Width - _micChip.Width - 14);
        var basicLeft = Math.Max(0, right - _systemViewBasicButton.Width);
        var detailedLeft = Math.Max(0, basicLeft - _systemViewDetailedButton.Width - 6);
        _systemViewDetailedButton.Location = new Point(detailedLeft, 10);
        _systemViewBasicButton.Location = new Point(basicLeft, 10);
        if (_systemViewStateLabel is not null)
        {
            var stateW = TextRenderer.MeasureText(_systemViewStateLabel.Text ?? string.Empty, _systemViewStateLabel.Font).Width;
            _systemViewStateLabel.Location = new Point(Math.Max(0, detailedLeft - stateW - 12), 17);
        }
    }

    /// <summary>Shows the view selector only on the System page (the mic chip stays on every page).</summary>
    private void UpdateSystemViewSelectorForPage(bool onSystem)
    {
        if (_systemViewDetailedButton is null || _systemViewBasicButton is null) return;
        if (_systemViewDetailedButton.Visible != onSystem) _systemViewDetailedButton.Visible = onSystem;
        if (_systemViewBasicButton.Visible != onSystem) _systemViewBasicButton.Visible = onSystem;
        if (_systemViewStateLabel is not null && _systemViewStateLabel.Visible != onSystem) _systemViewStateLabel.Visible = onSystem;
        if (onSystem)
        {
            // 0.40 free tier: count a Detailed visit only on a real page entry. Clicking the already-active System
            // nav item (same ShowPage call) and the hidden startup prewarm/prime never reach this branch.
            if (!_systemSelectorActive) HandleSystemPageEntered();
            PositionSystemViewSelector();
            _systemViewDetailedButton.BringToFront();
            _systemViewBasicButton.BringToFront();
        }
        _systemSelectorActive = onSystem;
    }

    /// <summary>
    /// Switches Detailed (all cards) ↔ Basic (hero KWIs, CPU total graph, Memory, Processes, Storage, specs).
    /// Persists to app-settings.json (SystemViewMode) unless persist:false (initial apply), then re-lays out the
    /// dashboard immediately (per-view spans; hidden cards stay alive and keep their state).
    /// </summary>
    private void SetSystemViewMode(bool basic, bool persist)
    {
        if (!basic)
        {
            // Selecting Detailed while it is already on screen is a no-op: it must not spend another free preview
            // or overwrite the persisted Basic fallback written when the last preview was used.
            if (!_systemViewBasic) return;
            if (!ProEntitlement.IsPro)
            {
                var used = FreeTierState.EffectiveDetailedPreviewUses(_settings.SystemDetailedPreviewUses);
                if (!FreeTierPolicy.CanViewDetailed(used, false))
                {
                    AppLog.Info("FREE_SYSTEM_PREVIEW_EXHAUSTED uses=" + used + " limit=" + FreeTierPolicy.FreeDetailedSystemPreviewLimit);
                    ShowSystemDetailedPreviewGate();
                    return;
                }
                if (!ConsumeDetailedPreview())
                {
                    ShowSystemDetailedPreviewGate();
                    return;
                }
                _systemViewBasic = false;
                ApplySystemViewLayout();
                AppLog.Info("SYSTEM_VIEW: Detailed (free preview " + _settings.SystemDetailedPreviewUses + " of " + FreeTierPolicy.FreeDetailedSystemPreviewLimit + ")");
                return;
            }
            _systemViewBasic = false;
            if (persist)
            {
                _settings.SystemViewMode = SystemViewSettings.Detailed;
                SaveSettings();
            }
            ApplySystemViewLayout();
            if (_systemTickLogging)
            {
                try { AppLog.Info("SYSTEM_VIEW: Detailed"); } catch { }
            }
            return;
        }

        var changed = _systemViewBasic != basic;
        _systemViewBasic = basic;
        if (persist)
        {
            _settings.SystemViewMode = SystemViewSettings.Basic;
            SaveSettings();
        }
        ApplySystemViewLayout();
        if (changed && _systemTickLogging)
        {
            try { AppLog.Info("SYSTEM_VIEW: Basic"); } catch { }
        }
    }

    /// <summary>
    /// 0.40: called on every real entry to the System page (ShowPage, before its layout pass). Free users spend one
    /// of the 2 total Detailed previews when the persisted view is Detailed; once both are used, System opens Basic
    /// and the Basic choice is persisted so a restart cannot bypass the gate. Pro and Basic visits consume nothing.
    /// </summary>
    private void HandleSystemPageEntered()
    {
        if (_systemViewBasic)
        {
            ApplySystemViewLayout();
            return;
        }
        if (ProEntitlement.IsPro)
        {
            ApplySystemViewLayout();
            return;
        }
        var used = FreeTierState.EffectiveDetailedPreviewUses(_settings.SystemDetailedPreviewUses);
        if (!FreeTierPolicy.CanViewDetailed(used, false))
        {
            _systemViewBasic = true;
            _settings.SystemViewMode = SystemViewSettings.Basic;
            SaveSettings();
            InvalidateSystemLayoutCache();
            ApplySystemViewLayout();
            AppLog.Info("FREE_SYSTEM_PREVIEW_FALLBACK_BASIC uses=" + used + " limit=" + FreeTierPolicy.FreeDetailedSystemPreviewLimit);
            return;
        }
        if (!ConsumeDetailedPreview()) return;
        InvalidateSystemLayoutCache();
        ApplySystemViewLayout();
    }

    /// <summary>
    /// Counts and persists one free Detailed view. When the second (last) preview is spent, SystemViewMode is
    /// saved as Basic so the next launch opens Basic even though this preview stays on screen now. Returns false
    /// when no preview remains (Pro uses no previews and never calls this).
    /// </summary>
    private bool ConsumeDetailedPreview()
    {
        var used = FreeTierState.EffectiveDetailedPreviewUses(_settings.SystemDetailedPreviewUses);
        if (!FreeTierPolicy.CanViewDetailed(used, false))
        {
            AppLog.Info("FREE_SYSTEM_PREVIEW_EXHAUSTED uses=" + used + " limit=" + FreeTierPolicy.FreeDetailedSystemPreviewLimit);
            return false;
        }
        var next = FreeTierPolicy.NextDetailedPreviewUses(used);
        // 0.44: mirror the consumed count outside app-settings.json before saving the editable copy. Editing
        // SystemDetailedPreviewUses in app-settings.json down to 0 can no longer grant extra previews.
        FreeTierState.RecordDetailedPreviewUses(next);
        _settings.SystemDetailedPreviewUses = next;
        _settings.SystemViewMode = FreeTierPolicy.IsDetailedPreviewExhausted(next, false) ? SystemViewSettings.Basic : SystemViewSettings.Detailed;
        SaveSettings();
        AppLog.Info("FREE_SYSTEM_PREVIEW_USED uses=" + next + " of " + FreeTierPolicy.FreeDetailedSystemPreviewLimit);
        return true;
    }

    /// <summary>The themed Pro gate shown when a free user clicks Detailed after both previews are spent. Staying
    /// on Basic on cancel; choosing See Pro opens the Pro page (no dead end).</summary>
    private void ShowSystemDetailedPreviewGate()
    {
        AppLog.Info("FREE_SYSTEM_PREVIEW_GATE");
        using var gate = new ConfirmActionDialog(
            _palette,
            FreeTierPolicy.DetailedGateTitle,
            FreeTierPolicy.DetailedGateMessage(),
            FreeTierPolicy.SeeProText,
            danger: false,
            cancelText: FreeTierPolicy.NotNowText);
        if (gate.ShowDialog(this) == DialogResult.OK)
        {
            AppLog.Info("FREE_SYSTEM_PREVIEW_GATE_SEE_PRO");
            ShowPage("Pro");
            return;
        }
        ApplySystemViewLayout();
    }

    /// <summary>0.40: refreshes the System free-tier state after an entitlement change (called from OnProEntitlementChanged).
    /// A free user still on Detailed when the previews are gone falls back to Basic and saves it; a user whose Pro
    /// goes away while on Detailed spends a preview for the visit now on screen (or falls back when none remain).</summary>
    private void RefreshSystemLimitUi()
    {
        if (IsDisposed || _systemDashboard is null || _systemViewStateLabel is null) return;
        if (!ProEntitlement.IsPro && _currentPageName == "System" && !_systemViewBasic)
        {
            var used = FreeTierState.EffectiveDetailedPreviewUses(_settings.SystemDetailedPreviewUses);
            if (!FreeTierPolicy.CanViewDetailed(used, false))
            {
                _systemViewBasic = true;
                _settings.SystemViewMode = SystemViewSettings.Basic;
                SaveSettings();
                InvalidateSystemLayoutCache();
                AppLog.Info("FREE_SYSTEM_PREVIEW_FALLBACK_BASIC uses=" + used + " from=entitlement-change");
            }
            else if (ConsumeDetailedPreview())
            {
                InvalidateSystemLayoutCache();
            }
        }
        ApplySystemViewLayout();
    }

    private void InvalidateSystemLayoutCache()
    {
        if (_pages.TryGetValue("System", out var systemPage)) _pageLayoutCache.Remove(systemPage);
    }

    private void ApplySystemViewLayout()
    {
        if (_systemDashboard is null || _systemHeroCard is null) return;
        var detailed = !_systemViewBasic;
        var isPro = ProEntitlement.IsPro;
        var previewUses = FreeTierState.EffectiveDetailedPreviewUses(_settings.SystemDetailedPreviewUses);
        if (_systemViewStateLabel is not null)
        {
            _systemViewStateLabel.Text = detailed ? FreeTierPolicy.DetailedViewStateText(previewUses, isPro) : FreeTierPolicy.BasicViewStateText(previewUses, isPro);
            _systemViewStateLabel.ForeColor = _palette.TextSecondary;
            _systemViewStateLabel.AccessibleDescription = detailed
                ? "Selected System view: Detailed" + (!isPro && previewUses > 0 ? ". Free preview " + previewUses + " of " + FreeTierPolicy.FreeDetailedSystemPreviewLimit + "." : ".")
                : "Selected System view: Basic" + (FreeTierPolicy.IsDetailedPreviewExhausted(previewUses, isPro) ? ". Both free Detailed previews are used." : ".");
            PositionSystemViewSelector();
        }
        if (_systemViewDetailedButton is not null)
        {
            _systemViewDetailedButton.Kind = detailed ? ButtonKind.Primary : ButtonKind.Secondary;
            _systemViewDetailedButton.AccessibleDescription = detailed
                ? "Selected. Shows every System card: live graphs, per-core grid, GPU, Disk, Timers and Quick actions."
                : isPro
                    ? "Not selected. Switches to the full System dashboard."
                    : FreeTierPolicy.CanViewDetailed(previewUses, false)
                        ? "Not selected. Switches to the full System dashboard. Free preview " + (FreeTierPolicy.NormalizeDetailedPreviewUses(previewUses) + 1) + " of " + FreeTierPolicy.FreeDetailedSystemPreviewLimit + "."
                        : "Not selected. Detailed view is a Pro feature; both free previews are used.";
            _systemViewDetailedButton.Invalidate();
        }
        if (_systemViewBasicButton is not null)
        {
            _systemViewBasicButton.Kind = detailed ? ButtonKind.Secondary : ButtonKind.Primary;
            _systemViewBasicButton.AccessibleDescription = detailed
                ? "Not selected. Switches to the two-card essentials view: live overview and the CPU total graph."
                : "Selected. Shows two cards only: live overview and the CPU total graph. View system specs opens the specs dialog from the hint row.";
            _systemViewBasicButton.Invalidate();
        }
        // Assign unconditionally: Control.Visible reads false while the page is not yet shown, so a compare-and-set would
        // leave the hint visible on the very first Detailed layout (seen in the 0.36 probe).
        if (_systemBasicHintRow is not null) _systemBasicHintRow.Visible = !detailed;
        // 0.37: both plans are data (SystemViewLayoutPlan): Basic = Live overview + CPU(total) only, both full width
        // (View system specs lives in the Basic hint row); Detailed = every card. Cards not in the plan stay alive but
        // hidden, so switching back keeps state.
        var panels = new Dictionary<string, CardPanel>(StringComparer.Ordinal)
        {
            ["Live overview"] = _systemHeroCard,
            ["CPU"] = _systemCpuCard,
            ["Memory"] = _systemMemoryCard,
            ["GPU"] = _systemGpuCard,
            ["Disk"] = _systemDiskCard,
            ["Processes"] = _systemProcessesCard,
            ["Storage"] = _systemStorageCard,
            ["GPU details"] = _systemGpuDetailsCard,
            ["Timers"] = _systemTimersCard,
            ["Quick actions"] = _systemQuickCard,
            ["System specs"] = _systemSpecsCard,
        };
        var plan = detailed ? SystemViewLayoutPlan.Detailed : SystemViewLayoutPlan.Basic;
        var view = new List<SystemDashboardCard>(plan.Length);
        foreach (var entry in plan) view.Add(new SystemDashboardCard(panels[entry.Name], entry.Wide, entry.Medium));
        _systemDashboard.SetView(view.ToArray());
        UpdateSystemCores(_systemSnapshot);
        if (_interfaceReady && _currentPageName == "System" && Visible) RelayoutCurrentPage();
    }

    /// <summary>
    /// First-paint prefill (0.34 add-on): while the startup loading view is still covering the workspace (or before
    /// ShowPage paints the System page if it was somehow not primed), take a baseline snapshot, wait ~260 ms and take
    /// a second snapshot with real CPU/per-core/process deltas (forced process resample), then one more sample
    /// ~260 ms later, and apply all of them. This seeds the 2 Hz graph histories, KPI tiles, gauges, per-core grid
    /// and process table so the first System frame shows real readings — no 'Measuring...', 'Collecting...',
    /// 'Waiting for per-core samples...' or 'Scanning processes...' placeholders. Honest unavailable counters stay
    /// unavailable. Timings are logged as SYSTEM_PREFILL ms=... for the startup audit.
    /// </summary>
    private void PrimeSystemPage()
    {
        if (_systemPrimed) return;
        var sw = Stopwatch.StartNew();
        try
        {
            var first = SystemPageProvider.Capture();
            ApplySystemSnapshot(first);
            Thread.Sleep(260);
            var second = SystemPageProvider.Capture(forceBrightnessRefresh: true, forceProcessRefresh: true);
            ApplySystemSnapshot(second);
            Thread.Sleep(260);
            var third = SystemPageProvider.Capture();
            ApplySystemSnapshot(third);
        }
        catch (Exception ex)
        {
            try { AppLog.Warn("SYSTEM_PREFILL_FAILED: " + ex); } catch { }
        }
        _systemPrimed = true;
        try { AppLog.Info("SYSTEM_PREFILL ms=" + sw.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture)); } catch { }
    }

    private void UpdateSystemGpu(SystemPageSnapshot? snapshot)
    {
        if (_systemGpuNamesLabel is null) return;
        var gpus = snapshot?.Gpus;
        var hasGpu = gpus is { Count: > 0 };
        var names = hasGpu ? SystemMetrics.FormatGpuNames(gpus) : "GPU information unavailable";
        var drivers = hasGpu ? SystemMetrics.FormatGpuDrivers(gpus) : "GPU driver unavailable";
        var total = hasGpu ? SystemMetrics.GpuTotalDedicatedBytes(gpus) : 0;
        string totalText, usedText, usageText;
        if (snapshot is null || !hasGpu)
        {
            totalText = "Unavailable";
            usedText = "GPU memory unavailable";
            usageText = "GPU unavailable";
        }
        else
        {
            totalText = total > 0 ? SystemMetrics.FormatBytes(total) + " total" : "Unavailable";
            usedText = total > 0 ? SystemMetrics.FormatGpuMemory(snapshot.GpuMemoryUsedBytes, total, snapshot.GpuMemoryAvailable) : "GPU memory unavailable";
            usageText = SystemMetrics.FormatGpuUsage(snapshot.GpuUsagePercent, snapshot.GpuUsageAvailable);
        }
        _systemGpuNamesLabel.Text = names;
        _systemGpuDriversLabel.Text = drivers;
        _systemGpuVramTotalLabel.Text = totalText;
        _systemGpuVramUsedLabel.Text = usedText;
        _systemGpuUsageLabel.Text = usageText;
    }

    /// <summary>Compact one-line hardware summary under the dashboard; full details open in SystemSpecsDialog.</summary>
    private void UpdateSystemSpecsSummary(SystemPageSnapshot? snapshot)
    {
        if (_systemSpecsSummaryLabel is null) return;
        _systemSpecsSummaryLabel.Text = snapshot is null
            ? "System specs unavailable"
            : SystemMetrics.FormatSpecsSummary(snapshot.WindowsEdition, snapshot.CpuName, snapshot.MemoryTotalBytes, snapshot.Gpus);
    }

    private void UpdateSystemProcesses(SystemPageSnapshot? snapshot)
    {
        if (_systemProcessRows is null) return;
        if (snapshot is null)
        {
            _systemProcessSummaryLabel.Text = "Process summary unavailable";
            _systemProcessMetaLabel.Text = "Processes unavailable";
            SetSystemProcessRows(null);
            return;
        }
        _systemProcessSummaryLabel.Text = SystemMetrics.FormatProcessSummary(snapshot.ProcessCount, snapshot.ProcessThreadCount,
            snapshot.ProcessTotalCpuPercent, snapshot.ProcessTotalMemoryBytes);
        // Search/rank runs over ALL readable live processes (not just the previous top-12), so a process outside the
        // default top list is still findable by name or PID.
        var all = snapshot.AllProcesses ?? snapshot.Processes;
        if (all is null || all.Count == 0)
        {
            _systemProcessMetaLabel.Text = "Scanning processes...";
            SetSystemProcessRows(null);
            return;
        }
        var query = _systemProcessQuery;
        var matched = SystemMetrics.FilterProcesses(all, query);
        if (matched.Count == 0)
        {
            _systemProcessMetaLabel.Text = "No processes match \"" + query + "\".";
            SetSystemProcessRows(null);
            return;
        }
        var top = SystemMetrics.RankProcesses(matched, _systemProcessSort, SystemProcessRowsShown).ToList();
        var order = SystemProcessOrderText();
        _systemProcessMetaLabel.Text = query.Length == 0
            ? "Top " + top.Count + " of " + snapshot.ProcessCount + " processes · " + order + " · refreshed every 1 s"
            : "Top " + top.Count + " of " + matched.Count + " matching processes · " + order + " · refreshed every 1 s";
        SetSystemProcessRows(top);
    }

    /// <summary>Search box text changed: filter the cached all-process list instantly (no new sampling) and refit.</summary>
    private void OnSystemProcessSearchChanged()
    {
        if (_systemProcessSearch is null) return;
        _systemProcessQuery = (_systemProcessSearch.Text ?? string.Empty).Trim();
        UpdateSystemProcesses(_systemSnapshot);
        if (_interfaceReady && _currentPageName == "System" && Visible) RelayoutCurrentPage();
    }

    /// <summary>Muted/danger status line under the Processes table (search results stay in the meta line).</summary>
    private void SetSystemProcessStatus(string text, bool error = false)
    {
        if (_systemProcessStatus is null) return;
        _systemProcessStatus.Text = text;
        _systemProcessStatus.Tag = error ? "danger" : "muted";
        _systemProcessStatus.ForeColor = error ? _palette.Danger : _palette.TextSecondary;
        if (_interfaceReady && _currentPageName == "System" && Visible) RelayoutCurrentPage();
    }

    /// <summary>
    /// 0.46: the order explanation shown in the Processes meta line for the active sort mode. CPU mode keeps the
    /// original wording; Fixed by name and By Graphics describe themselves, including the graceful GPU fallback.
    /// </summary>
    private string SystemProcessOrderText()
    {
        switch (_systemProcessSort)
        {
            case SystemProcessSortMode.Memory:
                return "sorted by memory (working set)";
            case SystemProcessSortMode.Graphics:
            {
                var usage = _systemSnapshot?.ProcessGpuUsageAvailable == true;
                var memory = _systemSnapshot?.ProcessGpuMemoryAvailable == true;
                if (usage && memory) return "sorted by graphics (GPU usage, then GPU memory)";
                if (usage) return "sorted by graphics (GPU usage)";
                if (memory) return "sorted by graphics (GPU memory; per-process GPU usage isn't available)";
                return "per-process GPU data isn't available — showing the top processes by CPU instead";
            }
            case SystemProcessSortMode.Name:
                return "fixed alphabetical order by name · values update in place";
            default:
                return "CPU % is the share of all cores";
        }
    }

    /// <summary>0.46: switches the Processes sort mode and re-ranks the cached rows immediately.</summary>
    private void SetSystemProcessSort(SystemProcessSortMode mode)
    {
        _systemProcessSort = mode;
        ApplySystemProcessSortButtons();
        UpdateSystemProcesses(_systemSnapshot);
        if (_interfaceReady && _currentPageName == "System" && Visible) RelayoutCurrentPage();
    }

    /// <summary>Styles the active sort button as a link and the others as secondary (also sets the initial state).</summary>
    private void ApplySystemProcessSortButtons()
    {
        static void Style(ModernButton? button, bool selected)
        {
            if (button is null) return;
            button.Kind = selected ? ButtonKind.Link : ButtonKind.Secondary;
            button.Invalidate();
        }
        Style(_systemProcessCpuButton, _systemProcessSort == SystemProcessSortMode.Cpu);
        Style(_systemProcessMemoryButton, _systemProcessSort == SystemProcessSortMode.Memory);
        Style(_systemProcessGraphicsButton, _systemProcessSort == SystemProcessSortMode.Graphics);
        Style(_systemProcessNameButton, _systemProcessSort == SystemProcessSortMode.Name);
    }

    /// <summary>Inline CPU heat tint for one process row: neutral at ~0, accent-blue low, amber mid, red hot.</summary>
    private Color ProcessCpuHeat(double cpuPercent)
    {
        var p = Math.Clamp(cpuPercent, 0, 100) / 100.0;
        if (p <= 0.01) return _palette.CardBackground;
        var tone = p >= 0.5 ? _palette.Danger : (p >= 0.2 ? _palette.Warning : _palette.Accent);
        return ThemeColor.Blend(_palette.CardBackground, tone, Math.Min(0.5, 0.10 + p * 0.55));
    }

    /// <summary>
    /// Builds the Processes table once (header + a fixed pool of 12 data rows) so the 1-second refresh only changes
    /// label text, heat tints and row visibility — nothing is created or disposed while the page is live. That keeps
    /// the UI Automation tree stable for screen readers and the UI harness.
    /// </summary>
    private void BuildSystemProcessTable()
    {
        // 0.46: PID is no longer a column; a GPU column (Between CPU and Threads) replaces it. The visible GPU cell is
        // short ("12.3%" or "512 MB") while its accessible name says which metric it is ("GPU usage 12.3%").
        _systemProcessHeaderRow = MakeSystemProcessRowControl("Process", "CPU", "GPU", "Threads", "Memory", header: true,
            out _, out _, out _, out _, out _, out _);
        _systemProcessHeaderRow.Visible = false;
        AddSystemProcessTableRow(_systemProcessHeaderRow);
        for (var i = 0; i < SystemProcessRowsShown; i++)
        {
            var rowIndex = i;
            var row = MakeSystemProcessRowControl(string.Empty, "0.0%", "—", "0", string.Empty, header: false,
                out var nameLabel, out var cpuLabel, out var gpuLabel, out var threadsLabel, out var memoryLabel, out var endButton);
            row.Visible = false;
            AddSystemProcessTableRow(row);
            _systemProcessRowPanels.Add(row);
            _systemProcessRowLabels.Add(new[] { nameLabel, cpuLabel, gpuLabel, threadsLabel, memoryLabel });
            _systemProcessCpuLabels.Add(cpuLabel);
            if (endButton is not null)
            {
                endButton.Click += (_, _) => OnSystemProcessEndClicked(rowIndex);
                _systemProcessEndButtons.Add(endButton);
            }
        }
    }

    private void AddSystemProcessTableRow(TableLayoutPanel row)
    {
        var index = _systemProcessRows.RowCount;
        _systemProcessRows.RowCount = index + 1;
        _systemProcessRows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _systemProcessRows.Controls.Add(row, 0, index);
    }

    private void SetSystemProcessRows(IReadOnlyList<ProcessSnapshot>? rows)
    {
        if (_systemProcessRows is null) return;
        var list = rows ?? Array.Empty<ProcessSnapshot>();
        var signature = list.Count == 0
            ? string.Empty
            : string.Join("|", list.Select(p => p.Pid.ToString(CultureInfo.InvariantCulture) + ":" + p.Name + ":" +
                  p.CpuPercent.ToString("0.00", CultureInfo.InvariantCulture) + ":" + p.WorkingSetBytes.ToString(CultureInfo.InvariantCulture) + ":" + p.ThreadCount + ":" +
                  (p.GpuPercent.HasValue ? p.GpuPercent.Value.ToString("0.00", CultureInfo.InvariantCulture) : "-") + ":" +
                  (p.GpuMemoryBytes.HasValue ? p.GpuMemoryBytes.Value.ToString(CultureInfo.InvariantCulture) : "-")));
        if (string.Equals(signature, _systemProcessSignature, StringComparison.Ordinal)) return;
        _systemProcessSignature = signature;
        if (list.Count != _systemProcessVisibleCount) _systemRelayoutDue = true;
        _systemProcessVisibleCount = list.Count;
        _systemProcessDisplayed = list.ToList();
        _systemProcessRows.SuspendLayout();
        try
        {
            _systemProcessHeaderRow.Visible = list.Count > 0;
            for (var i = 0; i < _systemProcessRowLabels.Count; i++)
            {
                var panel = _systemProcessRowPanels[i];
                if (i >= list.Count)
                {
                    panel.Visible = false;
                    continue;
                }
                var process = list[i];
                var cells = _systemProcessRowLabels[i];
                cells[0].Text = process.Name;
                cells[1].Text = SystemMetrics.FormatProcessCpu(process.CpuPercent);
                cells[2].Text = SystemMetrics.FormatProcessGpuCell(process);
                cells[3].Text = process.ThreadCount.ToString(CultureInfo.InvariantCulture);
                cells[4].Text = SystemMetrics.FormatProcessMemory(process.WorkingSetBytes);
                if (i < _systemProcessCpuLabels.Count) _systemProcessCpuLabels[i].BackColor = ProcessCpuHeat(process.CpuPercent);
                cells[0].AccessibleDescription = "Process name " + process.Name + ".";
                if (i < _systemProcessEndButtons.Count)
                {
                    var endButton = _systemProcessEndButtons[i];
                    // 0.46: PID is no longer shown in rows; it stays in the End task confirmation and logs for safety.
                    endButton.AccessibleName = "End task " + process.Name;
                    endButton.AccessibleDescription = "End " + process.Name + ". Shows a confirmation first.";
                }
                panel.Visible = true;
            }
        }
        finally
        {
            _systemProcessRows.ResumeLayout();
        }
    }

    private static TableLayoutPanel MakeSystemProcessRowControl(string name, string cpu, string gpu, string threads, string memory, bool header,
        out Label nameLabel, out Label cpuLabel, out Label gpuLabel, out Label threadsLabel, out Label memoryLabel, out ModernButton? endButton)
    {
        var row = new TableLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            ColumnCount = 6,
            RowCount = 1,
            Margin = new Padding(0, header ? 0 : 1, 0, header ? 2 : 1),
            Padding = new Padding(0),
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var size = header ? 8.25F : 9.1F;
        var style = header ? FontStyle.Bold : FontStyle.Regular;
        nameLabel = MakeLabel(name, size, style, header ? "muted" : null);
        nameLabel.AutoSize = false;
        nameLabel.Dock = DockStyle.Fill;
        nameLabel.AutoEllipsis = true;
        nameLabel.Height = header ? 18 : 24;
        nameLabel.Margin = new Padding(0, header ? 0 : 3, 10, 0);
        if (!header) nameLabel.AccessibleDescription = "Process name " + name + ".";
        row.Controls.Add(nameLabel, 0, 0);
        cpuLabel = MakeLabel(cpu, size, style, header ? "muted" : null);
        cpuLabel.AutoSize = true;
        cpuLabel.TextAlign = ContentAlignment.MiddleRight;
        cpuLabel.Margin = new Padding(10, header ? 0 : 4, 0, 0);
        cpuLabel.MinimumSize = new Size(50, 0);
        row.Controls.Add(cpuLabel, 1, 0);
        gpuLabel = MakeLabel(gpu, size, style, header ? "muted" : null);
        gpuLabel.AutoSize = true;
        gpuLabel.TextAlign = ContentAlignment.MiddleRight;
        gpuLabel.Margin = new Padding(10, header ? 0 : 4, 0, 0);
        gpuLabel.MinimumSize = new Size(56, 0);
        row.Controls.Add(gpuLabel, 2, 0);
        threadsLabel = MakeLabel(threads, size, style, header ? "muted" : null);
        threadsLabel.AutoSize = true;
        threadsLabel.TextAlign = ContentAlignment.MiddleRight;
        threadsLabel.Margin = new Padding(10, header ? 0 : 4, 0, 0);
        threadsLabel.MinimumSize = new Size(32, 0);
        row.Controls.Add(threadsLabel, 3, 0);
        memoryLabel = MakeLabel(memory, size, style, header ? "muted" : null);
        memoryLabel.AutoSize = true;
        memoryLabel.TextAlign = ContentAlignment.MiddleRight;
        memoryLabel.Margin = new Padding(10, header ? 0 : 4, 0, 0);
        memoryLabel.MinimumSize = new Size(68, 0);
        row.Controls.Add(memoryLabel, 4, 0);
        if (header)
        {
            var endHeader = MakeLabel("End task", size, FontStyle.Bold, "muted");
            endHeader.AutoSize = true;
            endHeader.TextAlign = ContentAlignment.MiddleRight;
            endHeader.Margin = new Padding(10, 0, 0, 0);
            endHeader.MinimumSize = new Size(50, 0);
            row.Controls.Add(endHeader, 5, 0);
            endButton = null;
        }
        else
        {
            endButton = new ModernButton
            {
                Text = "End",
                Kind = ButtonKind.DangerSubtle,
                Size = new Size(50, 24),
                Margin = new Padding(10, 0, 0, 0),
                Font = new Font("Segoe UI", 8.25F, FontStyle.Bold, GraphicsUnit.Point),
                TabStop = true,
                AccessibleName = "End task",
                AccessibleDescription = "End this process after a confirmation.",
            };
            row.Controls.Add(endButton, 5, 0);
        }
        return row;
    }

    private static ProcessEndProbe ProbeSystemProcessForEnd(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            if (process.HasExited) return new ProcessEndProbe(false, null, -1);
            return new ProcessEndProbe(true, process.ProcessName, process.SessionId);
        }
        catch
        {
            return new ProcessEndProbe(false, null, -1);
        }
    }

    private static void KillSystemProcess(int pid)
    {
        using var process = Process.GetProcessById(pid);
        process.Kill();
        process.WaitForExit(3000);
    }

    /// <summary>
    /// Row "End" button. Re-validates the current row against the displayed list (never ends on an empty/stale
    /// selection), refuses this app, core Windows processes and session-0 processes with a clear status + 
    /// PROCESS_END_FAILED reason=..., asks for confirmation through the themed ConfirmActionDialog naming process
    /// and PID, then kills and reloads the process list. HEXVOICE_E2E_SYSTEM_PROCESS_DRY_RUN=1 logs
    /// PROCESS_END_DRY_RUN name=... pid=... and never asks or kills.
    /// </summary>
    private void OnSystemProcessEndClicked(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= _systemProcessDisplayed.Count)
        {
            SetSystemProcessStatus("That process is no longer in the list. Search again.", error: true);
            return;
        }
        var target = _systemProcessDisplayed[rowIndex];
        var displayName = SystemMetrics.ProcessDisplayName(target.Name);
        var safePid = target.Pid.ToString(CultureInfo.InvariantCulture);
        var ownPid = Environment.ProcessId;

        if (_systemProcessDryRun)
        {
            var dry = SystemMetrics.AttemptEndProcess(target.Pid, target.Name, ownPid, ProbeSystemProcessForEnd, KillSystemProcess, dryRun: true);
            if (dry.LogLine is not null) AppLog.Info(dry.LogLine);
            if (dry.Success) SetSystemProcessStatus("Dry run: would end " + displayName + " (PID " + safePid + "). Nothing was killed.");
            else SetSystemProcessStatus(SystemMetrics.ProcessEndFailureText(dry.FailureReason, target.Name, target.Pid), error: true);
            return;
        }

        var probe = ProbeSystemProcessForEnd(target.Pid);
        if (!probe.Exists)
        {
            AppLog.Info(SystemMetrics.FormatProcessEndFailedLog("already_exited"));
            SetSystemProcessStatus(SystemMetrics.ProcessEndFailureText("already_exited", target.Name, target.Pid), error: true);
            ReloadSystemProcessesSoon();
            return;
        }
        if (!string.Equals(probe.Name, target.Name, StringComparison.OrdinalIgnoreCase))
        {
            AppLog.Info(SystemMetrics.FormatProcessEndFailedLog("stale"));
            SetSystemProcessStatus(SystemMetrics.ProcessEndFailureText("stale", target.Name, target.Pid), error: true);
            ReloadSystemProcessesSoon();
            return;
        }
        var guard = SystemMetrics.ProcessEndGuardReason(target.Pid, probe.Name, probe.SessionId, ownPid);
        if (guard is not null)
        {
            AppLog.Info(SystemMetrics.FormatProcessEndFailedLog(guard));
            SetSystemProcessStatus(SystemMetrics.ProcessEndFailureText(guard, target.Name, target.Pid), error: true);
            return;
        }

        using var confirm = new ConfirmActionDialog(
            _palette,
            "End task?",
            SystemMetrics.FormatProcessEndConfirmation(target.Name, target.Pid),
            "End task");
        if (confirm.ShowDialog(this) != DialogResult.OK)
        {
            SetSystemProcessStatus("Cancelled — nothing was ended.");
            return;
        }

        var attempt = SystemMetrics.AttemptEndProcess(target.Pid, target.Name, ownPid, ProbeSystemProcessForEnd, KillSystemProcess, dryRun: false);
        if (attempt.LogLine is not null) AppLog.Info(attempt.LogLine);
        if (attempt.Success)
        {
            SetSystemProcessStatus("Ended " + displayName + " (PID " + safePid + ").");
            ReloadSystemProcessesSoon();
        }
        else
        {
            SetSystemProcessStatus(SystemMetrics.ProcessEndFailureText(attempt.FailureReason, target.Name, target.Pid), error: true);
            if (attempt.FailureReason is "already_exited" or "stale") ReloadSystemProcessesSoon();
        }
    }

    /// <summary>
    /// Forces a fresh background process sample, refreshes now, then refreshes again ~0.5 s later so a just-ended
    /// row disappears from the list immediately (the 2 s background cadence is not waited for).
    /// </summary>
    private void ReloadSystemProcessesSoon()
    {
        try { RefreshSystemSnapshot(resampleProcesses: true); } catch { }
        if (_systemProcessReloadTimer is null)
        {
            _systemProcessReloadTimer = new System.Windows.Forms.Timer { Interval = 500 };
            _systemProcessReloadTimer.Tick += OnSystemProcessReloadTick;
        }
        _systemProcessReloadTimer.Stop();
        _systemProcessReloadTimer.Start();
    }

    private void OnSystemProcessReloadTick(object? sender, EventArgs e)
    {
        if (_systemProcessReloadTimer is not null) _systemProcessReloadTimer.Stop();
        if (!IsDisposed && _currentPageName == "System" && Visible) RefreshSystemSnapshot();
    }

    /// <summary>"View system specs": opens the read-only System specs dialog for the latest snapshot (wired to SystemSpecsDialog).</summary>
    private void OnSystemViewSpecsClicked()
    {
        SystemPageSnapshot? snapshot = _systemSnapshot;
        if (snapshot is null) return;
        try { SystemSpecsDialog.Show(FindForm(), _palette, snapshot); }
        catch (Exception ex) { AppLog.Warn("SYSTEM_SPECS_DIALOG_FAILED: " + ex.GetType().Name); }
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
            _systemTimer = new System.Windows.Forms.Timer { Interval = 500 };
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
        if (timer is not null)
        {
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
        var reload = _systemProcessReloadTimer;
        _systemProcessReloadTimer = null;
        if (reload is not null)
        {
            try
            {
                reload.Stop();
                reload.Tick -= OnSystemProcessReloadTick;
                reload.Dispose();
            }
            catch
            {
            }
        }
    }
}
