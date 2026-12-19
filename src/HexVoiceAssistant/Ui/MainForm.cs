using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using Microsoft.Win32;

namespace HexVoiceAssistant;

internal sealed partial class MainForm : Form
{
    private readonly VoiceAssistantService _service;
    private readonly bool _startMinimized;
    private readonly bool _portable;
    private readonly AppSettings _settings;
    private readonly CancellationTokenSource _lifetimeCts = new();
    private ThemePalette _palette;

    private readonly ModernButton _startButton = new() { Text = "Start assistant", Kind = ButtonKind.Primary, Size = new Size(164, 44), Margin = new Padding(0, 0, 0, 10), Font = new Font("Segoe UI", 10F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _stopButton = new() { Text = "Stop assistant", Kind = ButtonKind.Secondary, Size = new Size(164, 44), Margin = new Padding(0), Font = new Font("Segoe UI", 10F, FontStyle.Bold, GraphicsUnit.Point), Enabled = false };
    private readonly ModernButton _checkUpdatesButton = new() { Text = "Check for updates", Kind = ButtonKind.Primary, Size = new Size(172, 38), Margin = new Padding(0), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _openLogsButton = new() { Text = "Open logs", Kind = ButtonKind.Secondary, Size = new Size(122, 38), Margin = new Padding(0, 0, 8, 8), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _uninstallButton = new() { Text = "Uninstall Hex Voice Assistant...", Kind = ButtonKind.DangerSubtle, Size = new Size(236, 38), Margin = new Padding(0, 0, 8, 8), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };

    private readonly Label _statusDot = new() { AutoSize = true, Text = "●", Font = new Font("Segoe UI Symbol", 13F), Margin = new Padding(0, 3, 8, 0) };
    private readonly Label _statusLabel = new() { AutoSize = true, Text = "Assistant stopped", Font = new Font("Segoe UI", 17F, FontStyle.Bold), Margin = new Padding(0) };
    private readonly Label _detailLabel = new() { AutoSize = true, Text = "Start the assistant to begin using voice commands.", Tag = "muted", Font = new Font("Segoe UI", 9.5F), Margin = new Padding(0, 2, 0, 8), MaximumSize = new Size(430, 0), UseMnemonic = false };
    private readonly Label _updateStatus = new() { AutoSize = true, Text = "Updates are checked against GitHub Releases.", Tag = "muted", Font = new Font("Segoe UI", 9F), Margin = new Padding(0, 0, 0, 6), MaximumSize = new Size(620, 0), UseMnemonic = false };
    private Label _updatesNote = null!;
    private Label _advancedNote = null!;
    private readonly Label _pageTitle = new() { AutoSize = true, Text = "Home", Font = new Font("Segoe UI", 20F, FontStyle.Bold), UseMnemonic = false };
    private readonly Label _pageSubtitle = new() { AutoSize = true, Text = "Your assistant at a glance.", Tag = "muted", Font = new Font("Segoe UI", 9.5F), UseMnemonic = false };

    private readonly NavButton _navHome = new() { Text = "Home", Glyph = "\uE80F" };
    private readonly NavButton _navAppearance = new() { Text = "Appearance", Glyph = "\uE790" };
    private readonly NavButton _navCommands = new() { Text = "Commands", Glyph = "\uE765" };
    private readonly NavButton _navUpdates = new() { Text = "Updates", Glyph = "\uE895" };
    private readonly NavButton _navSettings = new() { Text = "Settings", Glyph = "\uE713" };

    private readonly ModernButton _githubButton = new() { Text = "GitHub", Kind = ButtonKind.Link, Size = new Size(60, 26), Margin = new Padding(0), Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _licenseButton = new() { Text = "License", Kind = ButtonKind.Link, Size = new Size(64, 26), Margin = new Padding(0), Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point) };

    private readonly ToggleSwitch _minimizeToggle = new();
    private readonly ToggleSwitch _startToggle = new();
    private readonly ToggleSwitch _updateOnLaunchToggle = new();
    private readonly ToggleSwitch _startWithWindowsToggle = new();

    private readonly List<ThemeCard> _themeCards = new();
    private readonly Dictionary<string, ModernScrollPage> _pages = new();

    private Panel _sidebar = null!;
    private Panel _pageHost = null!;
    private ModernScrollBar _pageScrollBar = null!;
    private bool _syncingPageScroll;
    private PictureBox _brandIconBox = null!;
    private NotifyIcon _tray = null!;
    private ContextMenuStrip _trayMenu = null!;
    private ToolStripMenuItem _trayStartItem = null!;
    private ToolStripMenuItem _trayStopItem = null!;
    private ToolStripMenuItem _trayUpdateItem = null!;
    private ToolStripMenuItem _trayCommandsItem = null!;
    private LicenseDialog? _licenseDialog;
    private Icon? _appIcon;
    private Image? _brandImage;

    private string _currentPageName = "Home";
    private AssistantState _currentState;
    private bool _layoutInProgress;
    private int _layoutPasses;
    private double _layoutMsTotal;
    private bool _pageSwitchInProgress;
    private bool _prelayoutBusy;
    private sealed class PageLayoutCache
    {
        public int Width = -1;
        public int ContentHeight;
        public int UpdateCardHeight = -1;
    }
    private readonly Dictionary<ModernScrollPage, PageLayoutCache> _pageLayoutCache = new();
    private readonly Queue<ModernScrollPage> _prelayoutQueue = new();
    private System.Windows.Forms.Timer? _prelayoutTimer;
    private string? _commandsSourceStamp;
    private bool _exitRequested;
    private bool _allowClose;
    private bool _shutdownStarted;
    private bool _maintenanceBusy;
    private bool _suppressSettingEvents;
    private bool _trayHintShown;
    private LoadingView? _loadingView;
    private readonly Stopwatch _loadingClock = new();
    private bool _interfaceReady;

    public MainForm(VoiceAssistantService service, CommandLineOptions options)
    {
        _service = service;
        _startMinimized = options.StartMinimized;
        _portable = options.Mode == AppMode.Portable;
        _settings = SettingsStore.Load();
        InitializeWhatsNew();
        _palette = ThemeCatalog.Resolve(_settings.Theme, ThemeCatalog.SystemPrefersDark());

        try { AppPaths.EnsureDataDirectories(); }
        catch (Exception ex) { AppLog.Warn("DATA_DIRECTORY_FAILED: " + ex.Message); }
        if (!UiTestMode.Quiet) _ = HexIndicatorGuard.RestoreLeftoverAsync();

        if (!_portable)
        {
            try { ConfigStore.EnsureDefaultConfig(); }
            catch (Exception ex) { AppLog.Error("DEFAULT_CONFIG_FAILED: " + ex.Message); }
        }

        LoadIcons();

        Text = AppInfo.Name;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(980, 680);
        Size = new Size(1080, 760);
        Font = new Font("Segoe UI", 9F);
        BackColor = _palette.WindowBackground;
        ForeColor = _palette.TextPrimary;
        DoubleBuffered = true;
        if (UiTestMode.Quiet) UiTestMode.ApplyToForm(this);

        if (_startMinimized)
        {
            WindowState = FormWindowState.Minimized;
            ShowInTaskbar = false;
        }

        FormClosing += OnFormClosing;
        SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;

        // Normal launches paint the loading view first and build the workspace behind it (so the first frame
        // never shows unthemed text boxes or scrollbars). Tests and tray autostarts build synchronously.
        if (UiTestMode.SkipLoading || _startMinimized) InitializeInterfaceCore();
        else ShowLoadingView();
    }

    protected override bool ShowWithoutActivation => UiTestMode.Quiet || base.ShowWithoutActivation;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            return UiTestMode.ApplyNoActivate(cp);
        }
    }

    /// <summary>Builds the real workspace once the loading view has painted (or synchronously in tests/tray autostart).</summary>
    private void InitializeInterfaceCore()
    {
        BuildLayout();
        _commandsSourceStamp = ReadCommandsSourceStamp();
        BuildTray();
        WireEngineEvents();
        ApplyTheme();

        _currentState = _service.State;
        _statusLabel.Text = TitleForState(_currentState);
        UpdateControlStates(_currentState);
        ShowPage("Home");
        if (InstallationService.IsRunningInstalled())
            InstallationService.SyncStartWithWindows(_settings.StartWithWindows);
        _interfaceReady = true;

        // Warm hidden pages once the window has real bounds (immediately when the workspace is built behind the
        // loading view; on HandleCreated when tests/tray autostart build synchronously before the form is shown).
        if (IsHandleCreated && _pageHost.ClientSize.Width > 0)
        {
            SchedulePagePrelayout();
        }
        else
        {
            HandleCreated += (_, _) => BeginInvoke(new Action(() => { if (!IsDisposed && _interfaceReady) SchedulePagePrelayout(); }));
        }

        // Load the microphone list in the background so opening Hands-free later shows a ready, responsive dropdown.
        _ = EnsureMicrophoneLoadedAsync();
    }

    private void ShowLoadingView()
    {
        _loadingClock.Restart();
        _loadingView = new LoadingView(_brandImage);
        _loadingView.ApplyTheme(_palette, _palette.WindowBackground);
        Controls.Add(_loadingView);
        _loadingView.BringToFront();
        _loadingView.StartAnimation();
    }

    private void RemoveLoadingView()
    {
        var view = _loadingView;
        _loadingView = null;
        if (view is null) return;
        view.StopAnimation();
        Controls.Remove(view);
        view.Dispose();
    }

    private async Task BuildInterfaceWithLoadingAsync()
    {
        try
        {
            var hold = UiTestMode.LoadingHoldMs;
            var elapsed = _loadingClock.ElapsedMilliseconds;
            if (elapsed < hold) await Task.Delay((int)(hold - elapsed));
            if (IsDisposed) return;
            MaybeCaptureUiForTest("loading");
            InitializeInterfaceCore();
            if (_loadingView is not null) _loadingView.BringToFront();
            RemoveLoadingView();
            Refresh();
            RunPostShowStartup();
        }
        catch (Exception ex)
        {
            AppLog.Error("STARTUP_UI_FAILED: " + ex);
            RemoveLoadingView();
            if (!IsDisposed)
            {
                MessageBox.Show(
                    "Hex Voice Assistant could not finish starting:" + Environment.NewLine + Environment.NewLine + ex.Message,
                    AppInfo.Name,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                Close();
            }
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowChrome.Apply(Handle, _palette);
    }

    private void LoadIcons()
    {
        try
        {
            _appIcon = Icon.ExtractAssociatedIcon(AppPaths.CurrentExecutablePath);
            if (_appIcon is not null) Icon = _appIcon;
        }
        catch
        {
            // The default window icon is still usable if the embedded icon cannot be read.
        }

        try
        {
            using var stream = typeof(MainForm).Assembly.GetManifestResourceStream("HexVoiceAssistant.Assets.icon.png");
            if (stream is not null)
            {
                using var source = Image.FromStream(stream);
                _brandImage = new Bitmap(source);
            }
        }
        catch
        {
            // The sidebar image is decorative.
        }
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
            Padding = new Padding(0),
            Tag = "page",
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        BuildSidebar();
        root.Controls.Add(_sidebar, 0, 0);

        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0),
            Padding = new Padding(28, 18, 28, 22),
            Tag = "page",
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var header = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
        _pageTitle.Location = new Point(0, 0);
        _pageSubtitle.Location = new Point(1, 34);
        header.Controls.Add(_pageTitle);
        header.Controls.Add(_pageSubtitle);
        WireHeaderMicChip(header);
        content.Controls.Add(header, 0, 0);

        _pageHost = new Panel { Dock = DockStyle.Fill, Tag = "page", Margin = new Padding(0), Padding = new Padding(0) };
        content.Controls.Add(_pageHost, 0, 1);
        root.Controls.Add(content, 1, 0);

        BuildPages();

        // Custom themed page scrollbar; pages keep AutoScroll for wheel/keyboard scrolling while the native
        // non-client scrollbar is hidden.
        _pageScrollBar = new ModernScrollBar { Dock = DockStyle.Right, Width = 16, TabStop = false, Text = "Page scroll", AccessibleName = "Page scroll" };
        _pageScrollBar.SmoothUserScroll = true;
        _pageScrollBar.ValueChanged += (_, _) => ScrollPageFromBar();
        _pageHost.Controls.Add(_pageScrollBar);
        _pageScrollBar.BringToFront();
    }

    private void BuildSidebar()
    {
        _sidebar = new Panel { Dock = DockStyle.Fill, Tag = "sidebar", Margin = new Padding(0), Padding = new Padding(0) };

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 96, Tag = "sidebar", Margin = new Padding(0) };
        _githubButton.Location = new Point(12, 13);
        _licenseButton.Location = new Point(76, 13);
        _githubButton.Click += (_, _) => OpenExternalLink("https://github.com/Revolx/HexVoiceAssistant");
        _licenseButton.Click += (_, _) => ShowLicense();
        var versionLabel = MakeLabel("Version " + AppInfo.VersionText, 8.5F, FontStyle.Regular, "muted");
        versionLabel.Location = new Point(20, 46);
        footer.Controls.Add(_githubButton);
        footer.Controls.Add(_licenseButton);
        footer.Controls.Add(versionLabel);
        _sidebar.Controls.Add(footer);

        _brandIconBox = new PictureBox
        {
            Location = new Point(18, 18),
            Size = new Size(44, 44),
            SizeMode = PictureBoxSizeMode.Zoom,
            Image = _brandImage,
            Tag = "sidebar",
        };
        _sidebar.Controls.Add(_brandIconBox);

        var brand = MakeLabel("Hex", 16F, FontStyle.Bold);
        brand.Location = new Point(72, 15);
        var brandSub = MakeLabel("Voice Assistant", 8.75F, FontStyle.Regular, "muted");
        brandSub.Location = new Point(73, 41);
        _sidebar.Controls.Add(brand);
        _sidebar.Controls.Add(brandSub);

        var navFlow = new FlowLayoutPanel
        {
            Location = new Point(12, 94),
            Size = new Size(196, 300),
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = new Padding(0),
            Padding = new Padding(0),
            Tag = "sidebar",
        };
        var navButtons = new[] { _navHome, _navHandsFree, _navAppearance, _navCommands, _navUpdates, _navSettings };
        foreach (var nav in navButtons)
        {
            nav.Size = new Size(196, 44);
            nav.Margin = new Padding(0, 0, 0, 5);
            navFlow.Controls.Add(nav);
        }
        _navHome.Click += (_, _) => ShowPage("Home");
        _navHandsFree.Click += (_, _) => ShowPage("Hands-free");
        _navAppearance.Click += (_, _) => ShowPage("Appearance");
        _navCommands.Click += (_, _) => ShowPage("Commands");
        _navUpdates.Click += (_, _) => ShowPage("Updates");
        _navSettings.Click += (_, _) => ShowPage("Settings");
        _sidebar.Controls.Add(navFlow);
    }

    private void BuildPages()
    {
        BuildHomePage();
        BuildHandsFreePage();
        BuildAppearancePage();
        BuildCommandsPage();
        BuildUpdatesPage();
        BuildSettingsPage();
    }

    private ModernScrollPage CreatePage(string name)
    {
        // ModernScrollPage keeps AutoScroll off and translates the cards itself, so WinForms never adds a
        // native white scrollbar (or leaves its ghost) over the dark page. The custom bar on the right mirrors
        // the page offset; wheel scrolling is handled by the page.
        var page = new ModernScrollPage
        {
            Name = name,
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Tag = "page",
            Margin = new Padding(0),
            Padding = new Padding(0),
            Visible = false,
        };
        page.Resize += (_, _) =>
        {
            if (_pageSwitchInProgress || _layoutInProgress || _prelayoutBusy) return;
            LayoutPage(page);
            SchedulePagePrelayout();
        };
        page.Scrolled += (_, _) => SyncPageScrollBar();
        _pages[name] = page;
        _pageHost.Controls.Add(page);
        return page;
    }

    /// <summary>Lays out the visible page when its size, content or theme changed; cached by width otherwise.</summary>
    private void LayoutPage(ModernScrollPage page)
    {
        if (_layoutInProgress || page.IsDisposed || !page.Visible || _pageSwitchInProgress) return;
        LayoutPageCore(page, force: false);
    }

    private void LayoutPageCore(ModernScrollPage page, bool force)
    {
        if (_layoutInProgress || page.IsDisposed) return;
        _layoutInProgress = true;
        var timing = UiTiming.Enabled ? Stopwatch.StartNew() : null;
        try
        {
            // ModernScrollPage never uses AutoScroll, so there is no native scrollbar to show or leave a white
            // ghost behind. Keep the current offset, re-fit the cards, then reapply it (clamped).
            var scrollOffset = page.ScrollOffset;
            var fullWidth = page.ClientSize.Width;
            var viewportHeight = page.ClientSize.Height;
            if (fullWidth <= 0 || viewportHeight <= 0) return; // hidden page without bounds yet (pre-layout handles it)
            var width = Math.Max(280, fullWidth - page.Padding.Horizontal - 2);
            var updatesPage = _pages.TryGetValue("Updates", out var candidate) ? candidate : null;
            var isUpdates = ReferenceEquals(updatesPage, page);
            var updateCardHeight = isUpdates && _updateTopCard is not null ? _updateTopCard.Height : -1;
            var cache = GetPageLayoutCache(page);
            int contentHeight;
            var reuse = !force
                && cache.Width == fullWidth
                && cache.ContentHeight > 0
                && (!isUpdates || cache.UpdateCardHeight == updateCardHeight);

            if (reuse)
            {
                contentHeight = cache.ContentHeight;
                page.ContentHeight = contentHeight;
            }
            else
            {
                // Measure first. A state/status refresh usually changes text only, not the height of any card;
                // in that case resizing/re-laying out the whole page (and repainting every child) is wasted work
                // and shows up as the page "flashing/loading again". Only do the full layout when geometry
                // really changed. This is what makes button clicks and Refresh stop flashing the page.
                var sameGeometry = false;
                if (cache.Width == fullWidth && cache.ContentHeight > 0)
                {
                    sameGeometry = true;
                    var measuredHeight = page.Padding.Vertical;
                    foreach (Control child in page.Controls)
                    {
                        if (!child.Visible) continue;
                        var targetHeight = child.Height;
                        if (child is CardPanel { AutoFitHeight: true } card)
                        {
                            var layout = card.Controls.OfType<TableLayoutPanel>().FirstOrDefault();
                            if (layout is not null)
                            {
                                layout.PerformLayout();
                                var innerWidth = Math.Max(160, width - card.Padding.Horizontal);
                                var preferred = layout.GetPreferredSize(new Size(innerWidth, 0)).Height;
                                targetHeight = Math.Max(64, preferred + card.Padding.Vertical + 2);
                            }
                        }
                        if (targetHeight != child.Height)
                        {
                            sameGeometry = false;
                            break;
                        }
                        measuredHeight += targetHeight + child.Margin.Vertical;
                    }
                    if (sameGeometry && measuredHeight != cache.ContentHeight) sameGeometry = false;
                }

                if (sameGeometry)
                {
                    contentHeight = cache.ContentHeight;
                    page.ContentHeight = contentHeight;
                    cache.UpdateCardHeight = updateCardHeight;
                }
                else
                {
                    page.SuspendLayout();
                    try
                    {
                        foreach (Control child in page.Controls)
                        {
                            if (child.Visible) child.Width = width;
                        }
                        page.PerformLayout();

                        // Cards fit their own content instead of using fixed heights: help text that wraps at narrow
                        // widths, larger fonts, and full-screen widths can no longer clip buttons such as Save phrases.
                        foreach (Control child in page.Controls)
                        {
                            if (!child.Visible || child is not CardPanel { AutoFitHeight: true } card) continue;
                            var layout = card.Controls.OfType<TableLayoutPanel>().FirstOrDefault();
                            if (layout is null) continue;
                            layout.PerformLayout();
                            card.PerformLayout();
                            var innerWidth = Math.Max(160, width - card.Padding.Horizontal);
                            var preferred = layout.GetPreferredSize(new Size(innerWidth, 0)).Height;
                            var cardHeight = Math.Max(64, preferred + card.Padding.Vertical + 2);
                            if (card.Height != cardHeight) card.Height = cardHeight;
                        }
                        page.PerformLayout();

                        contentHeight = page.Padding.Vertical;
                        foreach (Control child in page.Controls)
                        {
                            if (child.Visible) contentHeight += child.Height + child.Margin.Vertical;
                        }
                        page.ContentHeight = contentHeight;
                    }
                    finally
                    {
                        page.ResumeLayout(true);
                    }

                    cache.Width = fullWidth;
                    cache.ContentHeight = contentHeight;
                    cache.UpdateCardHeight = updateCardHeight;
                }
            }

            var maxScroll = Math.Max(0, contentHeight - viewportHeight);
            page.SetScrollOffset(Math.Clamp(scrollOffset, 0, maxScroll));
            UpdatePageScrollBar(page, contentHeight);
            if (timing is not null)
            {
                _layoutPasses++;
                _layoutMsTotal += timing.Elapsed.TotalMilliseconds;
                UiTiming.Log("layout page=" + page.Name + " ms=" + timing.Elapsed.TotalMilliseconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " width=" + fullWidth + " height=" + viewportHeight + " content=" + contentHeight + " cached=" + (reuse ? "1" : "0"));
            }
        }
        finally
        {
            _layoutInProgress = false;
        }
    }

    private PageLayoutCache GetPageLayoutCache(ModernScrollPage page)
    {
        if (!_pageLayoutCache.TryGetValue(page, out var cache))
        {
            cache = new PageLayoutCache();
            _pageLayoutCache[page] = cache;
        }
        return cache;
    }

    /// <summary>Re-fits the visible page after dynamic content changed (state text, history rows, etc.).</summary>
    private void RelayoutCurrentPage()
    {
        if (IsDisposed || _layoutInProgress || _pageSwitchInProgress) return;
        if (_pages.TryGetValue(_currentPageName, out var page) && page.Visible)
        {
            // Drop cached measurements for every other page (their content may have changed while hidden),
            // but keep the current page's cache so LayoutPageCore can compare measured heights and skip the
            // full layout when nothing actually moved.
            foreach (var cachedPage in new List<ModernScrollPage>(_pageLayoutCache.Keys))
                if (!ReferenceEquals(cachedPage, page)) _pageLayoutCache.Remove(cachedPage);
            LayoutPageCore(page, force: true);
        }
        else
        {
            _pageLayoutCache.Clear();
        }
    }

    /// <summary>Warms hidden pages after startup and after a resize, one page per idle tick, so the first click is instant.</summary>
    private void SchedulePagePrelayout()
    {
        if (IsDisposed || !_interfaceReady || _prelayoutBusy) return;
        _prelayoutQueue.Clear();
        foreach (var page in _pages.Values)
        {
            if (!page.IsDisposed && !page.Visible) _prelayoutQueue.Enqueue(page);
        }
        if (_prelayoutQueue.Count == 0) return;
        if (_prelayoutTimer is null)
        {
            _prelayoutTimer = new System.Windows.Forms.Timer { Interval = 40 };
            _prelayoutTimer.Tick += OnPrelayoutTick;
        }
        _prelayoutTimer.Start();
    }

    private void OnPrelayoutTick(object? sender, EventArgs e)
    {
        if (IsDisposed || _prelayoutQueue.Count == 0)
        {
            _prelayoutTimer?.Stop();
            return;
        }
        if (_layoutInProgress || _pageSwitchInProgress || _prelayoutBusy) return;
        var page = _prelayoutQueue.Dequeue();
        if (page.IsDisposed || page.Visible) return;
        var targetWidth = _pageHost.ClientSize.Width - _pageScrollBar.Width;
        var targetHeight = _pageHost.ClientSize.Height;
        if (targetWidth <= 0 || targetHeight <= 0) return;
        var timing = UiTiming.Enabled ? Stopwatch.StartNew() : null;
        _prelayoutBusy = true;
        try
        {
            // WinForms reports every child of a hidden page as Visible=false, so a layout pass on a hidden
            // page measures nothing. Present the page behind the current (opaque, full-size) page for the
            // duration of the measurement: its controls become measurable, Windows never shows it in front,
            // and it is hidden again on the next line.
            page.Dock = DockStyle.None;
            page.SetBounds(0, 0, targetWidth, targetHeight);
            page.Visible = true;
            try
            {
                LayoutPageCore(page, force: false);
            }
            finally
            {
                page.Visible = false;
                page.Dock = DockStyle.Fill;
            }
            WarmHandles(page);
        }
        finally
        {
            _prelayoutBusy = false;
        }
        if (timing is not null)
        {
            UiTiming.Log("prelayout page=" + page.Name + " ms=" + timing.Elapsed.TotalMilliseconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " width=" + targetWidth + " height=" + targetHeight + " remaining=" + _prelayoutQueue.Count);
        }
    }

    private static void WarmHandles(Control root)
    {
        foreach (Control child in root.Controls)
        {
            if (child.IsDisposed) continue;
            try { _ = child.Handle; } catch { }
            WarmHandles(child);
        }
    }

    private bool CommandsSourceChanged() => !string.Equals(_commandsSourceStamp, ReadCommandsSourceStamp(), StringComparison.Ordinal);

    private static string ReadCommandsSourceStamp()
    {
        try
        {
            var info = new FileInfo(AppPaths.ConfigPath);
            if (!info.Exists) return "missing";
            return info.LastWriteTimeUtc.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + info.Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        catch
        {
            return "error";
        }
    }

    private void UpdatePageScrollBar(ModernScrollPage page, int contentHeight)
    {
        if (_pageScrollBar is null || _pageScrollBar.IsDisposed) return;
        if (!_pages.TryGetValue(_currentPageName, out var current) || !ReferenceEquals(current, page)) return;
        var viewport = Math.Max(0, page.ClientSize.Height);
        var maxScroll = Math.Max(0, contentHeight - viewport);
        _syncingPageScroll = true;
        try
        {
            _pageScrollBar.SetRange(contentHeight, viewport);
            _pageScrollBar.SetValue(Math.Clamp(page.ScrollOffset, 0, maxScroll));
        }
        finally
        {
            _syncingPageScroll = false;
        }
    }

    private void SyncPageScrollBar()
    {
        if (_layoutInProgress || _syncingPageScroll || _pageScrollBar is null || _pageScrollBar.IsDisposed) return;
        if (!_pages.TryGetValue(_currentPageName, out var page) || !page.Visible || page.IsDisposed) return;
        var contentHeight = page.ContentHeight;
        if (contentHeight <= 0)
        {
            contentHeight = page.Padding.Vertical;
            foreach (Control child in page.Controls)
                if (child.Visible) contentHeight += child.Height + child.Margin.Vertical;
        }
        var viewport = Math.Max(0, page.ClientSize.Height);
        var maxScroll = Math.Max(0, contentHeight - viewport);
        _syncingPageScroll = true;
        try
        {
            _pageScrollBar.SetRange(contentHeight, viewport);
            _pageScrollBar.SetValue(Math.Clamp(page.ScrollOffset, 0, maxScroll));
        }
        finally
        {
            _syncingPageScroll = false;
        }
        // One snapshot per settled scroll (an animation fires Scrolled on every frame).
        if (UiTestMode.Quiet && IsHandleCreated && !page.IsScrollAnimating) BeginInvoke(new Action(() => MaybeCaptureUiForTest("page-" + (_currentPageName ?? "home").ToLowerInvariant() + "-scrolled")));
    }

    private void ScrollPageFromBar()
    {
        if (_layoutInProgress || _syncingPageScroll || _pageScrollBar is null || _pageScrollBar.IsDisposed) return;
        if (!_pages.TryGetValue(_currentPageName, out var page) || !page.Visible || page.IsDisposed) return;
        _syncingPageScroll = true;
        try
        {
            page.SetScrollOffset(_pageScrollBar.Value);
        }
        finally
        {
            _syncingPageScroll = false;
        }
    }

    private static Label MakeLabel(string text, float size, FontStyle style, string? tag = null)
    {
        return new Label
        {
            Text = text,
            AutoSize = true,
            UseMnemonic = false,
            Font = new Font("Segoe UI", size, style),
            Tag = tag,
            Margin = new Padding(0),
        };
    }

    private static TableLayoutPanel NewCardLayout(CardPanel card)
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 0,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.Controls.Add(layout);
        return layout;
    }

    private static void AddAutoRow(TableLayoutPanel layout, Control control)
    {
        var row = layout.RowCount;
        layout.RowCount = row + 1;
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(control, 0, row);
    }

    private static void AddCardTitle(TableLayoutPanel layout, string title, string description)
    {
        var heading = MakeLabel(title, 11.5F, FontStyle.Bold);
        heading.Margin = new Padding(0, 0, 0, 2);
        AddAutoRow(layout, heading);

        var body = MakeLabel(description, 9F, FontStyle.Regular, "muted");
        body.AutoSize = false;
        body.Dock = DockStyle.Fill;
        body.Height = 36;
        body.Margin = new Padding(0, 0, 0, 8);
        AddAutoRow(layout, body);
    }

    private static Panel MakeSettingRow(string title, string description, ToggleSwitch toggle)
    {
        var panel = new Panel { Height = 64, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 2) };
        var titleLabel = MakeLabel(title, 9.75F, FontStyle.Bold);
        titleLabel.Location = new Point(0, 4);
        var descriptionLabel = MakeLabel(description, 8.75F, FontStyle.Regular, "muted");
        descriptionLabel.Location = new Point(0, 27);
        toggle.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        toggle.AccessibleName = title;
        toggle.Location = new Point(Math.Max(0, panel.Width - toggle.Width), 19);
        panel.Controls.Add(descriptionLabel);
        panel.Controls.Add(titleLabel);
        panel.Controls.Add(toggle);
        panel.Resize += (_, _) =>
        {
            toggle.Left = Math.Max(0, panel.ClientSize.Width - toggle.Width);
            toggle.Top = 19;
            descriptionLabel.MaximumSize = new Size(Math.Max(120, panel.ClientSize.Width - toggle.Width - 16), 0);
        };
        return panel;
    }

    private static FlowLayoutPanel MakeButtonRow(params Control[] controls)
    {
        var row = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Margin = new Padding(0, 6, 0, 0),
            Padding = new Padding(0),
        };
        foreach (var control in controls) row.Controls.Add(control);
        return row;
    }

    private void BuildHomePage()
    {
        var page = CreatePage("Home");

        var hero = new CardPanel { IsHero = true, Height = 182, Padding = new Padding(26, 24, 26, 24), Margin = new Padding(0, 0, 0, 16) };
        var heroLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0), Padding = new Padding(0) };
        heroLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        heroLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        heroLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = new Padding(0), Padding = new Padding(0) };
        left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var statusRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0), Padding = new Padding(0) };
        statusRow.Controls.Add(_statusDot);
        statusRow.Controls.Add(_statusLabel);
        left.Controls.Add(statusRow, 0, 0);
        left.Controls.Add(_detailLabel, 0, 1);
        _homeHint = MakeLabel("Hold Ctrl + Left Alt to talk.", 9.25F, FontStyle.Bold, "accent");
        _homeHint.AutoSize = false;
        _homeHint.Height = 20;
        _homeHint.Dock = DockStyle.Fill;
        _homeHint.AutoEllipsis = true;
        _homeHint.Margin = new Padding(0, 2, 0, 0);
        left.Controls.Add(_homeHint, 0, 2);
        heroLayout.Controls.Add(left, 0, 0);

        var actions = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(24, 0, 0, 0), Padding = new Padding(0) };
        _startButton.Click += async (_, _) => await StartAssistantAsync();
        _stopButton.Click += async (_, _) => await StopAssistantAsync();
        actions.Controls.Add(_startButton);
        actions.Controls.Add(_stopButton);
        heroLayout.Controls.Add(actions, 1, 0);
        hero.Controls.Add(heroLayout);
        page.Controls.Add(hero);

        var bottom = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Height = 254, Margin = new Padding(0, 0, 0, 16), Padding = new Padding(0) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var howCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(24), Margin = new Padding(0, 0, 8, 0) };
        var howLayout = NewCardLayout(howCard);
        var howTitle = MakeLabel("How it works", 11.5F, FontStyle.Bold);
        howTitle.Margin = new Padding(0, 0, 0, 8);
        AddAutoRow(howLayout, howTitle);
        _howBody = MakeLabel("Hold Ctrl + Left Alt together.\nSpeak your command.\nRelease either key to send it.", 9.25F, FontStyle.Regular);
        _howBody.Margin = new Padding(0, 0, 0, 10);
        AddAutoRow(howLayout, _howBody);
        _howNote = MakeLabel("Hex handles transcription. Only approved actions run.", 8.75F, FontStyle.Regular, "muted");
        _howNote.MaximumSize = new Size(300, 0);
        AddAutoRow(howLayout, _howNote);

        var examplesCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(24), Margin = new Padding(8, 0, 0, 0) };
        var examplesLayout = NewCardLayout(examplesCard);
        var examplesTitle = MakeLabel("Try saying", 11.5F, FontStyle.Bold);
        examplesTitle.Margin = new Padding(0, 0, 0, 8);
        AddAutoRow(examplesLayout, examplesTitle);
        var examplesBody = MakeLabel("“Show desktop”\n“Open Downloads”\n“Minimize this window”\n“Lock my computer”", 9.25F, FontStyle.Regular);
        examplesBody.Margin = new Padding(0, 0, 0, 10);
        AddAutoRow(examplesLayout, examplesBody);
        var examplesNote = MakeLabel("Or add your own apps in Commands.", 8.75F, FontStyle.Regular, "muted");
        examplesNote.MaximumSize = new Size(300, 0);
        AddAutoRow(examplesLayout, examplesNote);

        bottom.Controls.Add(howCard, 0, 0);
        bottom.Controls.Add(examplesCard, 1, 0);
        page.Controls.Add(bottom);

        BuildHistoryCard(page);
    }

    private void BuildAppearancePage()
    {
        var page = CreatePage("Appearance");
        var grid = new TableLayoutPanel { ColumnCount = 4, RowCount = 2, Height = 264, Margin = new Padding(0, 0, 0, 8), Padding = new Padding(0) };
        for (var column = 0; column < 4; column++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        for (var row = 0; row < 2; row++) grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 132));

        var index = 0;
        foreach (var info in ThemeCatalog.Themes)
        {
            var card = new ThemeCard(info) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 14, 14) };
            card.Click += (_, _) => SelectTheme(card.ThemeName);
            _themeCards.Add(card);
            grid.Controls.Add(card, index % 4, index / 4);
            index++;
        }
        page.Controls.Add(grid);

        var note = MakeLabel("Themes apply immediately and are saved for this Windows user.", 9F, FontStyle.Regular, "muted");
        note.AutoSize = false;
        note.Height = 36;
        page.Controls.Add(note);
    }

    private void BuildUpdatesPage()
    {
        var page = CreatePage("Updates");

        // One version card holds everything: version, status, download progress, inline actions, and the
        // post-update "What's new" summary. There is no separate update card.
        var updates = new CardPanel { Height = 176, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        updates.AccessibleName = "Version and updates";
        _updateTopCard = updates;
        updates.AutoFitHeight = false;
        var updatesLayout = NewCardLayout(updates);
        _updateTopLayout = updatesLayout;
        var versionRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Height = 42, Margin = new Padding(0, 0, 0, 2), Padding = new Padding(0) };
        versionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        versionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        versionRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var versionLeft = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Anchor = AnchorStyles.Left | AnchorStyles.Top, Margin = new Padding(0), Padding = new Padding(0) };
        var versionLabel = MakeLabel("Version " + AppInfo.VersionText, 14F, FontStyle.Bold);
        versionLabel.Margin = new Padding(0, 4, 10, 0);
        _whatsNewButton = new ModernButton { Text = "What's new", Kind = ButtonKind.Link, Size = new Size(150, 30), Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point), Margin = new Padding(0, 4, 0, 0), Visible = false };
        _whatsNewButton.Click += (_, _) => ToggleWhatsNew();
        versionLeft.Controls.Add(versionLabel);
        versionLeft.Controls.Add(_whatsNewButton);
        _checkUpdatesButton.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        _checkUpdatesButton.Click += async (_, _) => await CheckForUpdatesAsync();
        versionRow.Controls.Add(versionLeft, 0, 0);
        versionRow.Controls.Add(_checkUpdatesButton, 1, 0);
        AddAutoRow(updatesLayout, versionRow);
        AddAutoRow(updatesLayout, _updateStatus);
        AddUpdateStateControls(updatesLayout);
        _updatesNote = MakeLabel("Updates are downloaded from GitHub Releases and verified before they run.", 9F, FontStyle.Regular, "muted");
        _updatesNote.MaximumSize = new Size(620, 0);
        AddAutoRow(updatesLayout, _updatesNote);
        AddWhatsNewControls(updatesLayout);
        page.Controls.Add(updates);
        RefreshWhatsNewUi();
        RelayoutUpdateCard();

        var automatic = new CardPanel { Height = 196, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        var automaticLayout = NewCardLayout(automatic);
        AddCardTitle(automaticLayout, "Automatic checks", "Updates are handled inside the app — no popups or separate update windows.");
        _updateOnLaunchToggle.Checked = _settings.CheckForUpdatesOnLaunch;
        _updateOnLaunchToggle.CheckedChanged += OnCheckForUpdatesOnLaunchChanged;
        var row = MakeSettingRow("Check for updates when this app opens", "Checks on launch and downloads a verified update in the background. It installs when you exit, or via Restart to update in Updates. No popup; progress is shown in Updates.", _updateOnLaunchToggle);
        AddAutoRow(automaticLayout, row);
        page.Controls.Add(automatic);
    }

    private void BuildSettingsPage()
    {
        var page = CreatePage("Settings");

        var behavior = new CardPanel { Height = 316, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        var behaviorLayout = NewCardLayout(behavior);
        AddCardTitle(behaviorLayout, "Startup & behavior", "These preferences are saved for this Windows user.");
        var rows = new TableLayoutPanel { ColumnCount = 1, RowCount = 3, Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 2, 0, 0), Padding = new Padding(0) };
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < 3; i++) rows.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _minimizeToggle.Checked = _settings.MinimizeToTray;
        _minimizeToggle.CheckedChanged += OnMinimizeToTrayChanged;
        _startToggle.Checked = _settings.StartAssistantOnLaunch;
        _startToggle.CheckedChanged += OnStartAssistantOnLaunchChanged;
        _startWithWindowsToggle.Checked = _settings.StartWithWindows;
        _startWithWindowsToggle.CheckedChanged += OnStartWithWindowsChanged;

        rows.Controls.Add(MakeSettingRow("Minimize to system tray when closed", "Closing the window keeps the assistant running in the tray.", _minimizeToggle), 0, 0);
        rows.Controls.Add(MakeSettingRow("Start listening when this app opens", "Begin listening automatically when the app launches, using hands-free when it is on.", _startToggle), 0, 1);
        rows.Controls.Add(MakeSettingRow("Start with Windows (runs minimized to the tray)", "Open this app automatically when you sign in.", _startWithWindowsToggle), 0, 2);
        AddAutoRow(behaviorLayout, rows);
        page.Controls.Add(behavior);

        var advanced = new CardPanel { Height = 214, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        var advancedLayout = NewCardLayout(advanced);
        AddCardTitle(advancedLayout, "Advanced", "Troubleshoot the assistant or remove it from this Windows account.");
        _advancedNote = MakeLabel("Uninstalling asks whether to also remove your settings, logs, and command mappings.", 9F, FontStyle.Regular, "muted");
        _advancedNote.AutoSize = false;
        _advancedNote.Height = 38;
        _advancedNote.Dock = DockStyle.Fill;
        _advancedNote.Margin = new Padding(0, 0, 0, 4);
        AddAutoRow(advancedLayout, _advancedNote);
        _openLogsButton.Click += (_, _) => OpenLogsFolder();
        _uninstallButton.Click += async (_, _) => await UninstallAsync();
        AddAutoRow(advancedLayout, MakeButtonRow(_openLogsButton, _uninstallButton));
        page.Controls.Add(advanced);
    }

    private void ShowPage(string pageName)
    {
        var timing = UiTiming.Enabled ? Stopwatch.StartNew() : null;
        _layoutPasses = 0;
        _layoutMsTotal = 0;
        if (!_pages.TryGetValue(pageName, out var page))
        {
            pageName = "Home";
            page = _pages["Home"];
        }

        var alreadyShowing = page.Visible;
        _pageSwitchInProgress = true;
        var refreshCommands = false;
        try
        {
            if (!alreadyShowing)
            {
                // Bring the incoming page to the front BEFORE showing it: that way its Dock=Fill bounds are
                // worked out once, at the final (scrollbar-reserved) width, instead of a transient full-width
                // layout followed by an immediate re-layout after BringToFront.
                foreach (var candidate in _pages.Values) candidate.Visible = false;
                page.BringToFront();
                page.Visible = true;
            }
            _currentPageName = pageName;

            switch (pageName)
            {
                case "Hands-free":
                    _pageTitle.Text = "Hands-free";
                    _pageSubtitle.Text = "Wake-phrase commands with live captions.";
                    _ = EnsureMicrophoneLoadedAsync();
                    break;
                case "Appearance":
                    _pageTitle.Text = "Appearance";
                    _pageSubtitle.Text = "Choose the look and feel of your assistant.";
                    break;
                case "Commands":
                    _pageTitle.Text = "Commands";
                    _pageSubtitle.Text = "Manage phrases and what they open, right inside the app.";
                    // Rebuilding every command row is the single most expensive part of opening this page.
                    // Do it only when applications.json changed since the list was last built (edits, restores
                    // and hand-edited/corrupt files all change the file stamp).
                    refreshCommands = CommandsSourceChanged();
                    if (refreshCommands) RefreshCommandsList();
                    break;
                case "Updates":
                    _pageTitle.Text = "Updates";
                    _pageSubtitle.Text = "Keep Hex Voice Assistant current.";
                    break;
                case "Settings":
                    _pageTitle.Text = "Settings";
                    _pageSubtitle.Text = "Startup behavior and advanced tools.";
                    break;
                default:
                    _pageTitle.Text = "Home";
                    _pageSubtitle.Text = "Your assistant at a glance.";
                    break;
            }

            _navHome.Selected = pageName == "Home";
            _navHandsFree.Selected = pageName == "Hands-free";
            _navAppearance.Selected = pageName == "Appearance";
            _navCommands.Selected = pageName == "Commands";
            _navUpdates.Selected = pageName == "Updates";
            _navSettings.Selected = pageName == "Settings";

            // Update every dynamic label first; the single layout pass below then measures the fresh content.
            RefreshHandsFreeUi();
        }
        finally
        {
            _pageSwitchInProgress = false;
        }

        if (refreshCommands) _pageLayoutCache.Remove(page);
        LayoutPageCore(page, force: refreshCommands);
        if (pageName == "Updates") RelayoutUpdateCard();
        if (pageName == "Commands") _commandsSourceStamp = ReadCommandsSourceStamp();
        if (timing is not null)
        {
            UiTiming.Log("showpage page=" + pageName + " totalMs=" + timing.Elapsed.TotalMilliseconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " layouts=" + _layoutPasses + " layoutMs=" + _layoutMsTotal.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
        }
        if (UiTestMode.Quiet && IsHandleCreated) BeginInvoke(new Action(() => MaybeCaptureUiForTest("page-" + pageName.ToLowerInvariant())));
    }

    /// <summary>Test-only: render the window off-screen to PNGs when HEXVOICE_E2E_SHOT_DIR is set (no desktop capture needed).</summary>
    private void MaybeCaptureUiForTest(string name)
    {
        var directory = Environment.GetEnvironmentVariable("HEXVOICE_E2E_SHOT_DIR");
        if (string.IsNullOrWhiteSpace(directory) || IsDisposed || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
        try
        {
            Directory.CreateDirectory(directory);
            var bounds = new Rectangle(0, 0, ClientSize.Width, ClientSize.Height);
            using var bitmap = new Bitmap(bounds.Width, bounds.Height);
            DrawToBitmap(bitmap, bounds);
            bitmap.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
        }
        catch (Exception ex)
        {
            AppLog.Warn("E2E_SHOT_FAILED: " + ex.Message);
        }
    }

    private void SelectTheme(string themeName)
    {
        _settings.Theme = ThemeCatalog.NormalizeName(themeName);
        SaveSettings();
        ApplyTheme();
    }

    private void UpdateThemeSelection()
    {
        foreach (var card in _themeCards)
            card.IsSelected = string.Equals(card.ThemeName, _settings.Theme, StringComparison.OrdinalIgnoreCase);
    }

    private void ApplyTheme()
    {
        _palette = ThemeCatalog.Resolve(_settings.Theme, ThemeCatalog.SystemPrefersDark());
        BackColor = _palette.WindowBackground;
        ForeColor = _palette.TextPrimary;
        ApplyTrayMenuTheme();
        ApplyThemeToControl(this, _palette);
        UpdateThemeSelection();
        UpdateStatusColor();
        if (_whatsNewPanel is not null && _whatsNewEntries.Count > 0 && _whatsNewExpanded) RebuildWhatsNewPanel();
        RelayoutUpdateCard();
        RefreshHandsFreeUi();
        if (IsHandleCreated) WindowChrome.Apply(Handle, _palette);
    }

    private void ApplyThemeToControl(Control control, ThemePalette palette)
    {
        var tag = control.Tag as string;
        if (control is IThemedControl themed)
        {
            themed.ApplyTheme(palette, SurfaceFor(control, palette));
        }
        else if (string.Equals(tag, "page", StringComparison.Ordinal))
        {
            control.BackColor = palette.WindowBackground;
        }
        else if (string.Equals(tag, "sidebar", StringComparison.Ordinal))
        {
            control.BackColor = palette.SidebarBackground;
        }
        else if (string.Equals(tag, "divider", StringComparison.Ordinal))
        {
            control.BackColor = palette.Divider;
        }
        else if (control is Panel or TableLayoutPanel or FlowLayoutPanel)
        {
            control.BackColor = SurfaceFor(control, palette);
        }

        if (control is LinkLabel link)
        {
            link.LinkColor = palette.Accent;
            link.ActiveLinkColor = palette.AccentHover;
            link.VisitedLinkColor = palette.Accent;
            link.ForeColor = palette.TextSecondary;
        }
        else if (control is TextBox textBox)
        {
            textBox.BackColor = SurfaceFor(textBox, palette);
            textBox.ForeColor = palette.TextPrimary;
        }
        else if (control is ComboBox comboBox)
        {
            comboBox.BackColor = SurfaceFor(comboBox, palette);
            comboBox.ForeColor = palette.TextPrimary;
        }
        else if (control is Label label)
        {
            label.ForeColor = tag switch
            {
                "muted" => palette.TextSecondary,
                "accent" => palette.Accent,
                "success" => palette.Success,
                "warning" => palette.Warning,
                "danger" => palette.Danger,
                _ => palette.TextPrimary,
            };
        }

        foreach (Control child in control.Controls) ApplyThemeToControl(child, palette);
    }

    private static Color SurfaceFor(Control control, ThemePalette palette)
    {
        for (Control? parent = control.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is CardPanel card) return card.SurfaceColor;
            var tag = parent.Tag as string;
            if (string.Equals(tag, "sidebar", StringComparison.Ordinal)) return palette.SidebarBackground;
            if (string.Equals(tag, "page", StringComparison.Ordinal) || parent is Form) return palette.WindowBackground;
        }
        return palette.WindowBackground;
    }

    private void UpdateStatusColor()
    {
        if (IsDisposed) return;
        var color = _currentState switch
        {
            AssistantState.Listening => _palette.Success,
            AssistantState.Recording => _palette.Warning,
            AssistantState.Starting or AssistantState.Transcribing or AssistantState.Processing or AssistantState.Stopping => _palette.Accent,
            AssistantState.Error => _palette.Danger,
            _ => _palette.TextPrimary,
        };
        _statusLabel.ForeColor = color;
        _statusDot.ForeColor = _currentState == AssistantState.Stopped ? _palette.TextSecondary : color;
    }

    private void OnSystemPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General || IsDisposed) return;
        if (!string.Equals(_settings.Theme, "System", StringComparison.OrdinalIgnoreCase)) return;
        PostToUi(ApplyTheme);
    }

    private void BuildTray()
    {
        _trayMenu = new ContextMenuStrip();
        _trayStartItem = new ToolStripMenuItem("Start assistant", null, async (_, _) => await StartAssistantAsync());
        _trayStopItem = new ToolStripMenuItem("Stop assistant", null, async (_, _) => await StopAssistantAsync());
        _trayUpdateItem = new ToolStripMenuItem("Check for updates", null, async (_, _) => await CheckForUpdatesAsync());
        _trayCommandsItem = new ToolStripMenuItem("Commands...", null, (_, _) => { ShowFromTray(); ShowPage("Commands"); });
        var settingsItem = new ToolStripMenuItem("Settings...", null, (_, _) => { ShowFromTray(); ShowPage("Settings"); });
        _trayMenu.Items.Add(new ToolStripMenuItem("Open Hex Voice Assistant", null, (_, _) => ShowFromTray()));
        _trayMenu.Items.Add(_trayStartItem);
        _trayMenu.Items.Add(_trayStopItem);
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add(_trayCommandsItem);
        _trayMenu.Items.Add(settingsItem);
        _trayMenu.Items.Add(_trayUpdateItem);
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add(new ToolStripMenuItem("Exit", null, (_, _) => ExitApplication()));
        _trayMenu.Opened += OnTrayMenuOpened;

        _tray = new NotifyIcon
        {
            Text = AppInfo.Name,
            Icon = _appIcon ?? SystemIcons.Application,
            ContextMenuStrip = _trayMenu,
            // Quiet tests must not add a notification-area icon to the user's desktop.
            Visible = !UiTestMode.Quiet,
        };
        _tray.DoubleClick += (_, _) => ShowFromTray();
    }

    private void ApplyTrayMenuTheme()
    {
        if (_trayMenu is null) return;
        _trayMenu.Renderer = new ModernMenuRenderer(_palette);
        _trayMenu.BackColor = _palette.CardBackground;
        _trayMenu.ForeColor = _palette.TextPrimary;
        _trayMenu.Font = new Font("Segoe UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
        _trayMenu.ShowImageMargin = false;
        _trayMenu.ShowCheckMargin = false;
        _trayMenu.Padding = new Padding(6, 6, 6, 6);
        foreach (ToolStripItem item in _trayMenu.Items)
        {
            if (item is ToolStripMenuItem menuItem) menuItem.Padding = new Padding(8, 4, 10, 4);
        }
    }

    /// <summary>Test-only preview hook so the isolated tray-menu harness can capture the themed dropdown.</summary>
    private void PreviewTrayMenuForTestIfRequested()
    {
        // The tray dropdown is a native top-level popup and would appear on the real desktop; the tray-menu
        // harness is therefore a visual/VM-only check and is skipped in quiet mode.
        if (UiTestMode.Quiet) return;
        if (!string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_E2E_SHOW_TRAY_MENU"), "1", StringComparison.Ordinal)) return;
        if (_trayMenu is null || IsDisposed) return;
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        var point = new Point(
            Math.Min(area.Right - 280, Math.Max(area.Left + 40, Right + 12)),
            Math.Min(area.Bottom - 320, Math.Max(area.Top + 40, Top + 90)));
        BeginInvoke(new Action(() => { if (!IsDisposed && _trayMenu is not null) _trayMenu.Show(point); }));
    }

    private void OnTrayMenuOpened(object? sender, EventArgs e)
    {
        if (_trayMenu is null || _trayMenu.Width <= 0 || _trayMenu.Height <= 0) return;
        using var path = UiDrawing.RoundedRect(new RectangleF(0, 0, _trayMenu.Width, _trayMenu.Height), 12f);
        var old = _trayMenu.Region;
        _trayMenu.Region = new Region(path);
        old?.Dispose();
    }

    private void OpenExternalLink(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            AppLog.Error("OPEN_LINK_FAILED: " + ex.Message);
        }
    }

    private void ShowLicense()
    {
        AppLog.Info("LICENSE_VIEW_REQUESTED");
        if (_licenseDialog is { IsDisposed: false } existing)
        {
            if (existing.WindowState == FormWindowState.Minimized) existing.WindowState = FormWindowState.Normal;
            existing.Activate();
            existing.BringToFront();
            return;
        }

        try
        {
            var dialog = new LicenseDialog(_palette);
            _licenseDialog = dialog;
            dialog.FormClosed += (_, _) =>
            {
                if (ReferenceEquals(_licenseDialog, dialog)) _licenseDialog = null;
            };
            dialog.Show(this);
            AppLog.Info("LICENSE_VIEW_OPENED");
        }
        catch (Exception ex)
        {
            AppLog.Error("LICENSE_VIEW_FAILED: " + ex);
            ShowErrorMessage("Could not open license", ex.Message);
        }
    }
}
