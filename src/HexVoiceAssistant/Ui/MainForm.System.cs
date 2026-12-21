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
    private Label _systemCpuLabel = null!;
    private Label _systemCpuNameLabel = null!;
    private Label _systemBrightnessLabel = null!;
    private Label _systemTimerCountdownLabel = null!;
    private Label _systemTimerDetailLabel = null!;
    private Label _systemQuickStatus = null!;
    private bool _systemQuickActionsDryRun;

    // ----- 0.32 dashboard: live graph histories, all-drive Storage, GPU, Processes, richer About -----
    private const int SystemHistorySeconds = 60;
    private const int SystemProcessRowsShown = 12;
    private readonly SystemHistory _cpuHistory = new(SystemHistorySeconds);
    private readonly SystemHistory _memoryHistory = new(SystemHistorySeconds);
    private readonly SystemHistory _gpuHistory = new(SystemHistorySeconds);
    private SystemGraphControl _systemCpuGraph = null!;
    private SystemGraphControl _systemMemoryGraph = null!;
    private SystemGraphControl _systemGpuGraph = null!;
    private Label _systemCpuNowLabel = null!;
    private Label _systemMemoryNowLabel = null!;
    private Label _systemGpuNowLabel = null!;
    private Label _systemCpuStatsLabel = null!;
    private Label _systemMemoryStatsLabel = null!;
    private Label _systemGpuStatsLabel = null!;
    private TableLayoutPanel _systemDriveRows = null!;
    private Label _systemStorageNote = null!;
    private readonly List<(string Letter, Label Label)> _systemDriveLabels = new();
    private string _systemDriveSignature = string.Empty;
    private Label _systemGpuNamesLabel = null!;
    private Label _systemGpuDriversLabel = null!;
    private Label _systemGpuVramTotalLabel = null!;
    private Label _systemGpuVramUsedLabel = null!;
    private Label _systemGpuUsageLabel = null!;
    private TableLayoutPanel _systemProcessRows = null!;
    private Label _systemProcessMetaLabel = null!;
    private ModernButton _systemProcessCpuButton = null!;
    private ModernButton _systemProcessMemoryButton = null!;
    private bool _systemProcessSortByMemory;
    private string _systemProcessSignature = string.Empty;
    private int _systemProcessVisibleCount;
    private int _systemLayoutTicks;
    private bool _systemRelayoutDue = true;
    private TableLayoutPanel _systemProcessHeaderRow = null!;
    private readonly List<Label[]> _systemProcessRowLabels = new();
    private readonly List<TableLayoutPanel> _systemProcessRowPanels = new();
    private Label _systemGpuAboutLabel = null!;
    private Label _systemGpuDriverAboutLabel = null!;
    private Label _systemBoardLabel = null!;
    private Label _systemBiosLabel = null!;
    private Label _systemCpuDetailsLabel = null!;
    private Label _systemTotalRamLabel = null!;
    private Label _systemWindowsEditionLabel = null!;

    // ----- 0.33: disk activity graph, storage usage bars, process search + guarded End task -----
    private readonly SystemHistory _diskHistory = new(SystemHistorySeconds);
    private SystemGraphControl _systemDiskGraph = null!;
    private Label _systemDiskNowLabel = null!;
    private Label _systemDiskStatsLabel = null!;
    private readonly List<SystemUsageBar> _systemDriveBars = new();
    private ModernSearchBox _systemProcessSearch = null!;
    private Label _systemProcessStatus = null!;
    private string _systemProcessQuery = string.Empty;
    private List<ProcessSnapshot> _systemProcessDisplayed = new();
    private readonly List<ModernButton> _systemProcessEndButtons = new();
    private bool _systemProcessDryRun;
    private System.Windows.Forms.Timer? _systemProcessReloadTimer;

    // Live dashboard state: one 1-second WinForms timer, started only while the System page is on screen and the
    // window is visible (never while hidden to tray or minimized), and disposed with the form.
    private System.Windows.Forms.Timer? _systemTimer;
    private SystemPageSnapshot? _systemSnapshot;
    private int _systemRefreshCount;
    private bool _systemTickLogging;

    /// <summary>
    /// Builds the "System" (This PC) page: a live clock/uptime/network/battery card, the live Timers card
    /// (countdown + Cancel timer), Quick actions (screenshot / lock / settings / Task Manager / logs), resource usage
    /// (CPU/memory/system drive/brightness), About this PC (incl. CPU name), and a small pointer to the built-in voice
    /// controls. Cards sit in the shared responsive card grid: one column at 980/1080, two columns on wide screens
    /// (This PC | About this PC, Resources | Timers, Quick actions | Voice & windows).
    /// </summary>
    private void BuildSystemPage()
    {
        var page = CreatePage("System");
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
        _systemCpuLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemCpuLabel.AccessibleDescription = "Aggregate CPU usage for this PC.";
        AddSystemFact(resourceFacts, "CPU usage", _systemCpuLabel);
        _systemMemoryLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemMemoryLabel.AccessibleDescription = "Physical memory in use out of the total installed.";
        AddSystemFact(resourceFacts, "Memory", _systemMemoryLabel);
        _systemDriveLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemDriveLabel.AccessibleDescription = "Free and total space on the drive Windows is installed on.";
        AddSystemFact(resourceFacts, "System drive", _systemDriveLabel);
        _systemBrightnessLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemBrightnessLabel.AccessibleDescription = "Monitor brightness reported by DDC/CI for the active display.";
        AddSystemFact(resourceFacts, "Brightness", _systemBrightnessLabel);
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
        _systemWindowsEditionLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemWindowsEditionLabel.AccessibleDescription = "Windows edition, display version and build number.";
        AddSystemFact(aboutFacts, "Windows edition", _systemWindowsEditionLabel);
        _systemArchLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        AddSystemFact(aboutFacts, "Architecture", _systemArchLabel);
        _systemCpuNameLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemCpuNameLabel.AccessibleDescription = "The processor model reported by Windows.";
        AddSystemFact(aboutFacts, "Processor", _systemCpuNameLabel);
        _systemCpuDetailsLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemCpuDetailsLabel.AccessibleDescription = "Physical cores, logical threads and base clock speed.";
        AddSystemFact(aboutFacts, "CPU details", _systemCpuDetailsLabel);
        _systemTotalRamLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemTotalRamLabel.AccessibleDescription = "Total physical memory installed.";
        AddSystemFact(aboutFacts, "Total RAM", _systemTotalRamLabel);
        _systemGpuAboutLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemGpuAboutLabel.AccessibleDescription = "Graphics adapters installed, with dedicated memory where known.";
        AddSystemFact(aboutFacts, "GPU adapters", _systemGpuAboutLabel);
        _systemGpuDriverAboutLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemGpuDriverAboutLabel.AccessibleDescription = "Installed graphics driver versions, in adapter order.";
        AddSystemFact(aboutFacts, "GPU driver", _systemGpuDriverAboutLabel);
        _systemRuntimeLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        AddSystemFact(aboutFacts, ".NET runtime", _systemRuntimeLabel);
        _systemAppVersionLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        AddSystemFact(aboutFacts, "App version", _systemAppVersionLabel);
        _systemDisplayLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        AddSystemFact(aboutFacts, "Display", _systemDisplayLabel);
        _systemBoardLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemBoardLabel.AccessibleDescription = "Motherboard manufacturer and model from the BIOS registry key.";
        AddSystemFact(aboutFacts, "Motherboard", _systemBoardLabel);
        _systemBiosLabel = MakeLabel(string.Empty, 9.75F, FontStyle.Regular);
        _systemBiosLabel.AccessibleDescription = "BIOS version and release date from the BIOS registry key.";
        AddSystemFact(aboutFacts, "BIOS", _systemBiosLabel);
        AddAutoRow(aboutLayout, aboutFacts);

        // ----- Timers: live countdown for the single voice timer + Cancel timer (same service as voice commands) -----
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

        // ----- Quick actions: the same built-in actions the voice commands run, as plain buttons -----
        var quick = new CardPanel { Height = 220, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        quick.AccessibleName = "Quick actions";
        var quickLayout = NewCardLayout(quick);
        AddCardTitle(quickLayout, "Quick actions", "The same built-in actions as the voice commands. Screenshot saves the active monitor; Lock is immediate.");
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

        // ----- Performance: live 60-second history graphs for CPU, memory and GPU -----
        var performance = new CardPanel { Height = 420, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        performance.AccessibleName = "Performance";
        var performanceLayout = NewCardLayout(performance);
        AddCardTitle(performanceLayout, "Performance", "Live graphs for the last 60 seconds — one sample per second while this page is open.");
        AddAutoRow(performanceLayout, MakeSystemGraphBlock("CPU usage", "CPU usage history graph", out _systemCpuNowLabel, out _systemCpuGraph, out _systemCpuStatsLabel));
        AddAutoRow(performanceLayout, MakeSystemGraphBlock("Memory usage", "Memory usage history graph", out _systemMemoryNowLabel, out _systemMemoryGraph, out _systemMemoryStatsLabel));
        AddAutoRow(performanceLayout, MakeSystemGraphBlock("GPU utilization", "GPU utilization history graph", out _systemGpuNowLabel, out _systemGpuGraph, out _systemGpuStatsLabel));
        // Disk activity comes from PDH PhysicalDisk(_Total) "% Disk Time" - labelled truthfully as % active time.
        AddAutoRow(performanceLayout, MakeSystemGraphBlock("Disk activity (% active time)", "Disk activity history graph", out _systemDiskNowLabel, out _systemDiskGraph, out _systemDiskStatsLabel));

        // ----- Storage: every ready drive, system drive first -----
        var storage = new CardPanel { Height = 360, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        storage.AccessibleName = "Storage";
        var storageLayout = NewCardLayout(storage);
        AddCardTitle(storageLayout, "Storage", "Every ready drive on this PC — free space and usage. The system drive is listed first.");
        _systemDriveRows = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 0, Margin = new Padding(0, 2, 0, 0), Padding = new Padding(0) };
        _systemDriveRows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddAutoRow(storageLayout, _systemDriveRows);
        _systemStorageNote = MakeLabel("No ready drives found", 8.5F, FontStyle.Regular, "muted");
        _systemStorageNote.Margin = new Padding(0, 8, 0, 0);
        _systemStorageNote.AccessibleDescription = "Count and total free space of the ready drives.";
        AddAutoRow(storageLayout, _systemStorageNote);

        // ----- GPU: adapter names/drivers from the registry + live PDH GPU counters -----
        var gpu = new CardPanel { Height = 240, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        gpu.AccessibleName = "GPU";
        var gpuLayout = NewCardLayout(gpu);
        AddCardTitle(gpuLayout, "GPU", "Graphics adapters and live GPU load from Windows performance counters.");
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
        AddAutoRow(gpuLayout, gpuFacts);
        var gpuNote = MakeLabel("Live load sums Windows' GPU Engine counters across all adapters; VRAM in use sums GPU Adapter Memory dedicated usage.", 8.5F, FontStyle.Regular, "muted");
        gpuNote.MaximumSize = new Size(560, 0);
        gpuNote.Margin = new Padding(0, 8, 0, 0);
        AddAutoRow(gpuLayout, gpuNote);

        // ----- Processes: Task Manager-style top list, 2 s background sampling, By CPU / By memory -----
        var processes = new CardPanel { Height = 380, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0) };
        processes.AccessibleName = "Processes";
        var processesLayout = NewCardLayout(processes);
        AddCardTitle(processesLayout, "Processes", "Search by name or PID, sort by CPU or memory, and end a task (with confirmation). Sampled in the background every 2 seconds while this page is open.");
        _systemProcessSearch = new ModernSearchBox
        {
            PlaceholderText = "Search processes by name or PID",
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
            Kind = ButtonKind.Secondary,
            Size = new Size(92, 32),
            Margin = new Padding(0, 0, 8, 8),
            Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point),
            AccessibleName = "Sort processes by CPU",
            AccessibleDescription = "Show the top processes ordered by CPU usage.",
        };
        _systemProcessMemoryButton = new ModernButton
        {
            Text = "By memory",
            Kind = ButtonKind.Link,
            Size = new Size(108, 32),
            Margin = new Padding(0, 0, 8, 8),
            Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point),
            AccessibleName = "Sort processes by memory",
            AccessibleDescription = "Show the top processes ordered by memory (working set).",
        };
        _systemProcessCpuButton.Click += (_, _) => SetSystemProcessSort(byMemory: false);
        _systemProcessMemoryButton.Click += (_, _) => SetSystemProcessSort(byMemory: true);
        var processSortRow = MakeButtonRow(_systemProcessCpuButton, _systemProcessMemoryButton);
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
        grid.AddCard(timers);
        grid.AddCard(quick);
        grid.AddCard(performance);
        grid.AddCard(resources);
        grid.AddCard(storage);
        grid.AddCard(gpu);
        grid.AddCard(processes);
        grid.AddCard(about);
        grid.AddCard(voice);
        // Single column (980/1080): This PC → Timers → Quick actions → Performance → Resources → Storage → GPU →
        // Processes → About this PC → Voice & windows.
        // Wide (two columns): This PC | About this PC, Performance | GPU, Resources | Timers, Quick actions | Voice & windows,
        // Storage | Processes.
        grid.SetWideOrder(thisPc, about, performance, gpu, resources, timers, quick, voice, storage, processes);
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
    private void RefreshSystemSnapshot(bool manual = false, bool resampleProcesses = false)
    {
        if (IsDisposed || _systemTimeLabel is null) return;
        var timing = _systemTickLogging ? Stopwatch.StartNew() : null;
        SystemPageSnapshot? snapshot = null;
        try { snapshot = SystemPageProvider.Capture(forceBrightnessRefresh: manual, forceProcessRefresh: resampleProcesses); }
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
            (manual || _systemRelayoutDue || _systemLayoutTicks >= 6))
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
            _systemNetworkLabel.Text = "Unavailable";
            _systemBatteryLabel.Text = "Unavailable";
            _systemMemoryLabel.Text = "Unavailable";
            _systemDriveLabel.Text = "Unavailable";
            _systemCpuLabel.Text = "Unavailable";
            _systemCpuNameLabel.Text = "Unavailable";
            _systemBrightnessLabel.Text = "Brightness unavailable";
            _systemPcNameLabel.Text = "Unavailable";
            _systemOsLabel.Text = "Unavailable";
            _systemArchLabel.Text = "Unavailable";
            _systemRuntimeLabel.Text = "Unavailable";
            _systemAppVersionLabel.Text = "Unavailable";
            _systemDisplayLabel.Text = "Unavailable";
            _systemUpdatedLabel.Text = "Could not read this PC's readings. Try Refresh now.";
            UpdateSystemDashboard(null);
            _systemRelayoutDue = true;
            return;
        }

        _systemTimeLabel.Text = SystemMetrics.FormatLocalTime(snapshot.CapturedAtLocal);
        _systemDateLabel.Text = SystemMetrics.FormatLocalDate(snapshot.CapturedAtLocal);
        _systemUptimeLabel.Text = SystemMetrics.FormatUptime(snapshot.Uptime);
        _systemNetworkLabel.Text = SystemMetrics.FormatNetwork(snapshot.IPv4Addresses);
        _systemBatteryLabel.Text = SystemMetrics.FormatBattery(snapshot.BatteryPresent, snapshot.BatteryPercent, snapshot.BatteryOnAc);
        _systemCpuLabel.Text = SystemMetrics.FormatCpuUsage(snapshot.CpuUsagePercent, snapshot.CpuAvailable);
        _systemMemoryLabel.Text = SystemMetrics.FormatMemory(snapshot.MemoryUsedBytes, snapshot.MemoryTotalBytes);
        _systemDriveLabel.Text = SystemMetrics.FormatDrive(snapshot.DriveName, snapshot.DriveReady, snapshot.DriveFreeBytes, snapshot.DriveTotalBytes);
        _systemBrightnessLabel.Text = SystemMetrics.FormatBrightness(snapshot.BrightnessPercent, snapshot.BrightnessAvailable);
        _systemPcNameLabel.Text = ValueOrUnavailable(snapshot.ComputerName);
        _systemOsLabel.Text = ValueOrUnavailable(snapshot.OperatingSystem);
        _systemArchLabel.Text = ValueOrUnavailable(snapshot.Architecture);
        _systemCpuNameLabel.Text = SystemMetrics.FormatCpuName(snapshot.CpuName);
        _systemRuntimeLabel.Text = ValueOrUnavailable(snapshot.RuntimeVersion);
        _systemAppVersionLabel.Text = ValueOrUnavailable(snapshot.AppVersion);
        _systemDisplayLabel.Text = SystemMetrics.FormatDisplay(snapshot.MonitorCount, snapshot.PrimaryDisplay);
        _systemUpdatedLabel.Text = SystemMetrics.FormatUpdated(snapshot.CapturedAtLocal);
        UpdateSystemDashboard(snapshot);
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
            "screenshot" => "Save a screenshot of the active monitor, then show where it was saved.",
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
                {
                    var path = new SystemActions().SaveScreenshot();
                    if (string.IsNullOrWhiteSpace(path))
                    {
                        AppLog.Warn("QUICK_ACTION_SCREENSHOT_FAILED: the screen could not be captured");
                        SetSystemQuickStatus("Could not take a screenshot.", error: true);
                        break;
                    }
                    AppLog.Info("SCREENSHOT_SAVED " + path);
                    SetSystemQuickStatus("Screenshot saved to " + path);
                    ShowBalloon("Screenshot saved to " + path);
                    break;
                }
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
                    SetSystemQuickStatus("Opening Windows Settings...");
                    ShowBalloon("Opening Settings");
                    break;
                case "taskmanager":
                    if (!AppLauncher.TryOpenShellTarget("taskmgr.exe", out var taskManagerError))
                        throw new InvalidOperationException(taskManagerError ?? "Could not open Task Manager.");
                    AppLog.Info("ACTION TASK_MANAGER");
                    SetSystemQuickStatus("Opening Task Manager...");
                    ShowBalloon("Opening Task Manager");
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

    /// <summary>Updates every 0.32 dashboard card from one snapshot (null snapshot = read failed: show fallbacks).</summary>
    private void UpdateSystemDashboard(SystemPageSnapshot? snapshot)
    {
        UpdateSystemGraphs(snapshot);
        UpdateSystemStorage(snapshot);
        UpdateSystemGpu(snapshot);
        UpdateSystemProcesses(snapshot);
        UpdateSystemAboutExtras(snapshot);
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
        _systemCpuStatsLabel.Text = snapshot is null ? "Collecting samples..." : SystemMetrics.FormatHistorySummary(_cpuHistory);
        _systemMemoryStatsLabel.Text = snapshot is null ? "Collecting samples..." : SystemMetrics.FormatHistorySummary(_memoryHistory);
        _systemGpuStatsLabel.Text = snapshot is null ? "Collecting samples..." : (snapshot.GpuUsageAvailable ? SystemMetrics.FormatHistorySummary(_gpuHistory) : "GPU utilization unavailable");
        _systemDiskStatsLabel.Text = snapshot is null ? "Collecting samples..." : (snapshot.DiskActivityAvailable ? SystemMetrics.FormatHistorySummary(_diskHistory) : "Disk activity unavailable");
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
                _systemDriveLabels.Clear();
                _systemDriveBars.Clear();
                _systemRelayoutDue = true;
                foreach (var drive in drives)
                {
                    var label = MakeLabel(string.Empty, 9.25F, FontStyle.Regular);
                    label.AutoSize = true;
                    label.MaximumSize = new Size(620, 0);
                    label.Margin = new Padding(0, 3, 0, 3);
                    label.AccessibleDescription = "Drive " + drive.Name + " free space and usage.";
                    var labelRow = _systemDriveRows.RowCount;
                    _systemDriveRows.RowCount = labelRow + 1;
                    _systemDriveRows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    _systemDriveRows.Controls.Add(label, 0, labelRow);
                    _systemDriveLabels.Add((drive.Name, label));

                    // Thin themed usage bar under each drive row; accessible name comes from the live percent.
                    var bar = new SystemUsageBar { Dock = DockStyle.Fill, Height = 8, Margin = new Padding(0, 0, 0, 9) };
                    bar.ApplyTheme(_palette, _palette.CardBackground);
                    var barRow = _systemDriveRows.RowCount;
                    _systemDriveRows.RowCount = barRow + 1;
                    _systemDriveRows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    _systemDriveRows.Controls.Add(bar, 0, barRow);
                    _systemDriveBars.Add(bar);
                }
            }
            finally
            {
                _systemDriveRows.ResumeLayout();
            }
        }
        for (var i = 0; i < _systemDriveLabels.Count && i < drives.Count; i++)
        {
            var drive = drives[i];
            var text = SystemMetrics.FormatDriveRow(drive);
            if (!string.Equals(_systemDriveLabels[i].Label.Text, text, StringComparison.Ordinal)) _systemDriveLabels[i].Label.Text = text;
            if (i < _systemDriveBars.Count)
            {
                var usedPercent = SystemMetrics.DriveUsedPercent(drive.FreeBytes, drive.TotalBytes) ?? 0;
                var barDetail = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? drive.Name : drive.Name + " " + drive.VolumeLabel.Trim();
                _systemDriveBars[i].SetValue(usedPercent, drive.Name, barDetail + " — " + usedPercent.ToString(CultureInfo.InvariantCulture) + "% used, " +
                    SystemMetrics.FormatBytes(Math.Clamp(drive.FreeBytes, 0, Math.Max(0, drive.TotalBytes))) + " free of " + SystemMetrics.FormatBytes(drive.TotalBytes) + ".");
            }
        }
        _systemStorageNote.Text = SystemMetrics.FormatStorageSummary(drives);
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
        _systemGpuAboutLabel.Text = names;
        _systemGpuDriverAboutLabel.Text = drivers;
    }

    private void UpdateSystemAboutExtras(SystemPageSnapshot? snapshot)
    {
        if (_systemBoardLabel is null) return;
        _systemWindowsEditionLabel.Text = snapshot is null ? "Unavailable" : ValueOrUnavailable(snapshot.WindowsEdition);
        _systemCpuDetailsLabel.Text = snapshot is null ? "Unavailable" : SystemMetrics.FormatCpuDetails(snapshot.CpuCores, snapshot.CpuThreads, snapshot.CpuBaseMhz);
        _systemTotalRamLabel.Text = snapshot is null || snapshot.MemoryTotalBytes <= 0 ? "Unavailable" : SystemMetrics.FormatBytes(snapshot.MemoryTotalBytes) + " installed";
        _systemBoardLabel.Text = snapshot is null ? "Unavailable" : ValueOrUnavailable(snapshot.Motherboard);
        _systemBiosLabel.Text = snapshot is null ? "Unavailable" : ValueOrUnavailable(snapshot.Bios);
    }

    private void UpdateSystemProcesses(SystemPageSnapshot? snapshot)
    {
        if (_systemProcessRows is null) return;
        if (snapshot is null)
        {
            _systemProcessMetaLabel.Text = "Processes unavailable";
            SetSystemProcessRows(null);
            return;
        }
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
        var top = SystemMetrics.RankProcesses(matched, _systemProcessSortByMemory, SystemProcessRowsShown).ToList();
        _systemProcessMetaLabel.Text = query.Length == 0
            ? "Top " + top.Count + " of " + snapshot.ProcessCount + " processes · CPU % is the share of all cores · refreshed every 2 s"
            : "Top " + top.Count + " of " + matched.Count + " matching processes · CPU % is the share of all cores · refreshed every 2 s";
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

    /// <summary>Toggles "By CPU" / "By memory": re-sorts the cached process rows immediately and restyles both buttons.</summary>
    private void SetSystemProcessSort(bool byMemory)
    {
        _systemProcessSortByMemory = byMemory;
        if (_systemProcessCpuButton is not null)
        {
            _systemProcessCpuButton.Kind = byMemory ? ButtonKind.Link : ButtonKind.Secondary;
            _systemProcessCpuButton.Invalidate();
        }
        if (_systemProcessMemoryButton is not null)
        {
            _systemProcessMemoryButton.Kind = byMemory ? ButtonKind.Secondary : ButtonKind.Link;
            _systemProcessMemoryButton.Invalidate();
        }
        UpdateSystemProcesses(_systemSnapshot);
        if (_interfaceReady && _currentPageName == "System" && Visible) RelayoutCurrentPage();
    }

    /// <summary>
    /// Builds the Processes table once (header + a fixed pool of 12 data rows) so the 2-second refresh only changes
    /// label text and row visibility — nothing is created or disposed while the page is live. That keeps the UI
    /// Automation tree stable for screen readers and the UI harness.
    /// </summary>
    private void BuildSystemProcessTable()
    {
        _systemProcessHeaderRow = MakeSystemProcessRowControl("Process", "PID", "CPU", "Memory", header: true, out _, out _, out _, out _, out _);
        _systemProcessHeaderRow.Visible = false;
        AddSystemProcessTableRow(_systemProcessHeaderRow);
        for (var i = 0; i < SystemProcessRowsShown; i++)
        {
            var rowIndex = i;
            var row = MakeSystemProcessRowControl(string.Empty, string.Empty, "0.0%", string.Empty, header: false,
                out var nameLabel, out var pidLabel, out var cpuLabel, out var memoryLabel, out var endButton);
            row.Visible = false;
            AddSystemProcessTableRow(row);
            _systemProcessRowPanels.Add(row);
            _systemProcessRowLabels.Add(new[] { nameLabel, pidLabel, cpuLabel, memoryLabel });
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
                  p.CpuPercent.ToString("0.00", CultureInfo.InvariantCulture) + ":" + p.WorkingSetBytes.ToString(CultureInfo.InvariantCulture)));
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
                cells[1].Text = process.Pid.ToString(CultureInfo.InvariantCulture);
                cells[2].Text = SystemMetrics.FormatProcessCpu(process.CpuPercent);
                cells[3].Text = SystemMetrics.FormatProcessMemory(process.WorkingSetBytes);
                cells[0].AccessibleDescription = "Process name " + process.Name + " (PID " + process.Pid.ToString(CultureInfo.InvariantCulture) + ").";
                if (i < _systemProcessEndButtons.Count)
                {
                    var endButton = _systemProcessEndButtons[i];
                    endButton.AccessibleName = "End task " + process.Name + " (PID " + process.Pid.ToString(CultureInfo.InvariantCulture) + ")";
                    endButton.AccessibleDescription = "End " + process.Name + " (PID " + process.Pid.ToString(CultureInfo.InvariantCulture) + "). Shows a confirmation first.";
                }
                panel.Visible = true;
            }
        }
        finally
        {
            _systemProcessRows.ResumeLayout();
        }
    }

    private static TableLayoutPanel MakeSystemProcessRowControl(string name, string pid, string cpu, string memory, bool header,
        out Label nameLabel, out Label pidLabel, out Label cpuLabel, out Label memoryLabel, out ModernButton? endButton)
    {
        var row = new TableLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            ColumnCount = 5,
            RowCount = 1,
            Margin = new Padding(0, header ? 0 : 1, 0, header ? 2 : 1),
            Padding = new Padding(0),
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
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
        pidLabel = MakeLabel(pid, size, style, header ? "muted" : null);
        pidLabel.AutoSize = true;
        pidLabel.TextAlign = ContentAlignment.MiddleRight;
        pidLabel.Margin = new Padding(8, header ? 0 : 4, 0, 0);
        pidLabel.MinimumSize = new Size(46, 0);
        row.Controls.Add(pidLabel, 1, 0);
        cpuLabel = MakeLabel(cpu, size, style, header ? "muted" : null);
        cpuLabel.AutoSize = true;
        cpuLabel.TextAlign = ContentAlignment.MiddleRight;
        cpuLabel.Margin = new Padding(10, header ? 0 : 4, 0, 0);
        cpuLabel.MinimumSize = new Size(52, 0);
        row.Controls.Add(cpuLabel, 2, 0);
        memoryLabel = MakeLabel(memory, size, style, header ? "muted" : null);
        memoryLabel.AutoSize = true;
        memoryLabel.TextAlign = ContentAlignment.MiddleRight;
        memoryLabel.Margin = new Padding(10, header ? 0 : 4, 0, 0);
        memoryLabel.MinimumSize = new Size(70, 0);
        row.Controls.Add(memoryLabel, 3, 0);
        if (header)
        {
            var endHeader = MakeLabel("End task", size, FontStyle.Bold, "muted");
            endHeader.AutoSize = true;
            endHeader.TextAlign = ContentAlignment.MiddleRight;
            endHeader.Margin = new Padding(10, 0, 0, 0);
            endHeader.MinimumSize = new Size(50, 0);
            row.Controls.Add(endHeader, 4, 0);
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
            row.Controls.Add(endButton, 4, 0);
        }
        return row;
    }

    // ----- 0.33: guarded End task (per-row button -> themed danger confirmation -> guards -> kill -> reload) -------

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
