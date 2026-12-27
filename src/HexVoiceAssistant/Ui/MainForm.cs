using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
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
    private readonly NavButton _navPro = new() { Text = "Pro", Glyph = "\uE735" };
    private readonly NavButton _navAppearance = new() { Text = "Appearance", Glyph = "\uE790" };
    private readonly NavButton _navCommands = new() { Text = "Commands", Glyph = "\uE765" };
    private readonly NavButton _navSnippets = new() { Text = "Snippets & notes", Glyph = "\uE8A5" };
    private readonly NavButton _navUpdates = new() { Text = "Updates", Glyph = "\uE895" };
    private readonly NavButton _navSupport = new() { Text = "Support", Glyph = "\uE897" };
    private readonly NavButton _navSettings = new() { Text = "Settings", Glyph = "\uE713" };

    private readonly ModernButton _githubButton = new() { Text = "GitHub", Kind = ButtonKind.Link, Size = new Size(60, 26), Margin = new Padding(0), Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _licenseButton = new() { Text = "License", Kind = ButtonKind.Link, Size = new Size(64, 26), Margin = new Padding(0), Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point) };

    private readonly ToggleSwitch _minimizeToggle = new();
    private readonly ToggleSwitch _startToggle = new();
    private readonly ToggleSwitch _updateOnLaunchToggle = new();
    private readonly ToggleSwitch _startWithWindowsToggle = new();

    // Push-to-talk + separate Hex dictation shortcut card (Settings).
    private readonly ModernButton _pttChangeButton = new() { Text = "Change shortcut", Kind = ButtonKind.Secondary, Size = new Size(150, 36), Margin = new Padding(0, 0, 8, 0), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _pttResetButton = new() { Text = "Reset to default", Kind = ButtonKind.Link, Size = new Size(136, 36), Margin = new Padding(0), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _hexDictationChangeButton = new() { Text = "Change Hex shortcut", Kind = ButtonKind.Secondary, Size = new Size(166, 36), Margin = new Padding(0, 0, 8, 0), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private readonly ModernButton _hexDictationDefaultButton = new() { Text = "Use Hex default (Left Alt)", Kind = ButtonKind.Link, Size = new Size(186, 36), Margin = new Padding(0), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point) };
    private Label _pttChordLabel = null!;
    private Label _pttStatus = null!;
    private Label _pttNote = null!;
    private Label _hexDictationValue = null!;
    private Label _hexDictationRaw = null!;
    private Label _hexDictationStatus = null!;
    private Label _hexDictationNote = null!;
    private HotkeyChord _pttChord = HotkeyChord.Default;
    private bool _pttShortcutBusy;
    private bool _hexDictationKnown;
    private string? _hexDictationBinding;
    private string? _hexDictationError;
    private Task? _hexDictationLoadTask;
    private bool _lastPushToTalkActive;

    private readonly List<ThemeCard> _themeCards = new();
    private ThemeCard? _customThemeCard;
    // 0.42: observable current-theme caption under the gallery (also what the smart-actions UI read-back check uses).
    private Label? _currentThemeLabel;
    private ColorSwatchButton _primarySwatch = null!;
    private ColorSwatchButton _gradientSwatch = null!;
    private Label _gradientEndLabel = null!;
    private ToggleSwitch _gradientToggle = null!;
    private ToggleSwitch _lightBaseToggle = null!;
    private ModernButton _applyCustomButton = null!;
    private Label _customStatus = null!;
    private bool _syncingCustomControls;
    // 0.46: Custom colours are Pro. These labels explain the free fallback/lock, and See Pro opens the Pro page.
    private Label? _customThemeFallbackNote;
    private Label _customProNote = null!;
    private ModernButton _customSeeProButton = null!;
    private string _appliedEffectiveTheme = string.Empty;
    private bool _appliedThemeIsPro;
    private readonly Dictionary<string, ModernScrollPage> _pages = new();

    private Panel _sidebar = null!;
    private Panel _pageHost = null!;
    private TableLayoutPanel? _contentPanel;
    // Drag-time snapshot overlay: a stretched bitmap of the content shown over the page while the user drags a window
    // edge, so boxes never repaint at intermediate widths; removed and replaced by the real accurate layout on ResizeEnd.
    private DragPreviewPanel? _dragPreviewOverlay;
    private Bitmap? _dragPreviewImage;
    private ModernScrollBar _pageScrollBar = null!;
    private bool _syncingPageScroll;
    private PictureBox _brandIconBox = null!;
    private NotifyIcon _tray = null!;
    // 0.47: custom themed tray flyout replaces the native ContextMenuStrip. These mirror UpdateControlStates so the
    // flyout always opens with the same Start/Stop/update enabled state and dynamic update label as the main UI.
    private TrayFlyout? _trayFlyout;
    private long _trayFlyoutHiddenAt;
    private string _trayUpdateText = "Check for updates";
    private bool _trayCanStart;
    private bool _trayCanStop;
    private bool _trayCanCheckUpdates;
    private LicenseDialog? _licenseDialog;
    private Icon? _appIcon;
    private Image? _brandImage;

    private string _currentPageName = "Home";
    private AssistantState _currentState;
    private bool _layoutInProgress;
    private int _layoutPasses;
    private double _layoutMsTotal;
    private bool _pageSwitchInProgress;
    // 0.55: true once ShowPage actually began hiding the old page / showing the new one (so a failure can recover
    // to the previous page). _pageSwitchRecoveryInProgress guards the recovery ShowPage against recursion.
    private bool _pageSwitchSwapped;
    private bool _pageSwitchRecoveryInProgress;
    // True while a ShowPage swap is frozen/re-painted so the page change is painted all at once.
    private bool _pageSwitchComposited;
    // True after the loading-view startup prewarm captured a fresh System snapshot; the first System visit reuses it.
    private bool _systemPrewarmed;
    private bool _prelayoutBusy;
    // Resize coalescing: page.Resize must not run the full auto-fit layout synchronously on every WM_SIZE.
    // While the user is still resizing/dragging we only stretch the page children cheaply (resize-preview); one
    // accurate auto-fit layout runs once the bursts go quiet or the interactive resize ends (ResizeEnd). Hidden-page
    // prelayout is dropped during a resize and restarted only after a longer quiet period.
    private const int ResizeLayoutIntervalMs = 35;
    private const int ResizeAccurateAfterMs = 90;
    private const int ResizePreviewMinIntervalMs = 100;
    private const int PrelayoutAfterResizeQuietMs = 350;
    private const int PrelayoutWarmBudgetMs = 12;
    private const int PrelayoutWarmMaxControlsPerTick = 500;
    // Startup warm-up waits ~1.2 s after the window is revealed, and any sweep (startup or after a resize) also waits
    // for ~0.9 s without user mouse/keyboard input, so the expensive first Commands warm never competes with early use.
    private const int PrelayoutAfterStartupQuietMs = 1200;
    private const int PrelayoutIdleQuietMs = 900;
    private const int PrelayoutIdleActivityMs = 250;
    private System.Windows.Forms.Timer? _resizeLayoutTimer;
    private System.Windows.Forms.Timer? _prelayoutDelayTimer;
    private ModernScrollPage? _resizeLayoutPage;
    private bool _resizeLayoutPending;
    private long _lastResizeTimestamp;
    private long _lastResizePreviewTimestamp;
    private int _resizePreviewWidth = -1;
    // Window-state transitions (maximize / restore / minimize -> maximize) are discrete: the new frame must be
    // laid out before it paints, unlike a live drag where intermediate WM_SIZE steps are coalesced. WM_SIZE's
    // wParam tells them apart (SIZE_MAXIMIZED / SIZE_MINIMIZED, or SIZE_RESTORED arriving from a minimized or
    // maximized state). The last non-minimized state is remembered so tray/second-instance restore returns to it.
    private const int WmSize = 0x0005;
    private const int SizeRestored = 0;
    private const int SizeMinimized = 1;
    private const int SizeMaximized = 2;
    private const int ResizeDiscreteGapMs = 180;
    private int _wmSizeKind = -1;
    private int _lastWmSizeKind;
    private bool _wmSizeIsStateTransition;
    private bool _interactiveResize;
    private FormWindowState _lastObservedWindowState = FormWindowState.Normal;
    private FormWindowState _lastNonMinimizedWindowState = FormWindowState.Normal;
    // One measured layout per page width, kept in a small per-page LRU so repeated normal <-> maximized switches,
    // repeated maximize/restore toggles and minimize -> restore -> maximize do not re-run the expensive auto-fit
    // measuring. Entries live inside the page's PageLayoutCache, so every existing content/theme/commands
    // invalidation (cache removal or a force layout) drops them together with the same-width cache.
    private const int LayoutWidthCacheSize = 4;
    private sealed class WidthLayoutSnapshot
    {
        public int FullWidth;
        public int ContentHeight;
        public int UpdateCardHeight = -1;
        public int[] ChildHeights = System.Array.Empty<int>();
        public int[] GridIndexes = System.Array.Empty<int>();
        public int[][] GridCardHeights = System.Array.Empty<int[]>();
    }
    private sealed class PageLayoutCache
    {
        public int Width = -1;
        public int ContentHeight;
        public int UpdateCardHeight = -1;
        public readonly List<WidthLayoutSnapshot> WidthSnapshots = new();
    }
    /// <summary>Double-buffered scaled snapshot shown over the content while a border drag is live (one paint pass per
    /// resize, no child re-layout; the accurate layout replaces it on ResizeEnd).</summary>
    private sealed class DragPreviewPanel : Panel
    {
        private readonly Image _image;
        private readonly Color _surface;

        public DragPreviewPanel(Image image, Color surface)
        {
            _image = image;
            _surface = surface;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = surface;
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.Clear(_surface);
            // Bicubic + high-quality pixel offset keeps text and card edges noticeably crisper than bilinear when the
            // snapshot is stretched during a drag (still one cheap DrawImage per resize).
            graphics.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            graphics.DrawImage(_image, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height));
        }
    }

    /// <summary>Application-wide message filter: remembers the last real mouse/keyboard input so prelayout can wait for idle.</summary>
    private sealed class InputActivityFilter : IMessageFilter
    {
        private static readonly HashSet<int> InputMessages = new()
        {
            // Deliberately NOT plain mouse-move/hover (WM_MOUSEMOVE / WM_NCMOUSEMOVE): the desktop can synthesize hover
            // moves (e.g. when the window appears under the cursor), which would snooze prelayout forever. Clicks, wheel
            // and key presses are the real "user is using the window" signal.
            0x0201, 0x0202, 0x0203, 0x0204, 0x0205, 0x0206, 0x0207, 0x020A, 0x020E,
            0x0100, 0x0101, 0x0102, 0x0104, 0x0105,
            0x00A1, 0x00A2, 0x00A3, 0x00A4, 0x00A5, 0x00A6, 0x00A7, 0x00A8, 0x00A9,
            0x00AA, 0x00AB, 0x00AC, 0x00AD, 0x00AE,
        };
        public long LastInputTimestamp;
        public int LastInputMessage;
        public bool PreFilterMessage(ref Message m)
        {
            if (InputMessages.Contains(m.Msg)) { LastInputTimestamp = Stopwatch.GetTimestamp(); LastInputMessage = m.Msg; }
            return false;
        }
    }
    private readonly Dictionary<ModernScrollPage, PageLayoutCache> _pageLayoutCache = new();
    private readonly Queue<ModernScrollPage> _prelayoutQueue = new();
    private readonly Queue<Control> _warmQueue = new();
    private System.Windows.Forms.Timer? _prelayoutTimer;
    private InputActivityFilter? _inputActivity;
    private bool _inputActivityInstalled;
    private string? _commandsSourceStamp;
    private bool _exitRequested;
    private bool _allowClose;
    private bool _shutdownStarted;
    private bool _maintenanceBusy;
    private bool _suppressSettingEvents;
    private bool _trayHintShown;
    private LoadingView? _loadingView;
    private LoadingSplash? _loadingSplash;
    private readonly Stopwatch _loadingClock = new();
    private bool _interfaceReady;
    // Startup only: the window and all children are composed off-screen while the loading view is showing and
    // during the swap to the workspace, so the first visible frame is the painted loading screen (never the
    // default white client) and the reveal can never show a half-painted UI.
    private bool _startupComposited;

    public MainForm(VoiceAssistantService service, CommandLineOptions options)
    {
        _service = service;
        _startMinimized = options.StartMinimized;
        _portable = options.Mode == AppMode.Portable;
        _settings = SettingsStore.Load();
        _pttChord = HotkeyChord.ParseOrDefault(_settings.PushToTalkShortcut);
        InitializeWhatsNew();
        // 0.46: entitlement is not checked yet at construction (Pro defaults false), so a saved Custom palette starts on
        // its built-in base fallback until the startup licence refresh raises ProEntitlement.Changed -> re-apply.
        _palette = ThemeCatalog.ResolveForTier(_settings, ProEntitlement.IsPro);
        _appliedEffectiveTheme = ThemeCatalog.EffectiveThemeName(_settings, ProEntitlement.IsPro);
        _appliedThemeIsPro = ProEntitlement.IsPro;

        try { AppPaths.EnsureDataDirectories(); }
        catch (Exception ex) { AppLog.Warn("DATA_DIRECTORY_FAILED: " + ex.Message); }
        if (!UiTestMode.Quiet && LegacyHexEngineMode) _ = HexIndicatorGuard.RestoreLeftoverAsync();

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
        else
        {
            _startupComposited = true;
            ShowLoadingView();
        }
    }

    protected override bool ShowWithoutActivation => UiTestMode.Quiet || base.ShowWithoutActivation;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            if (_startupComposited) cp.ExStyle |= 0x02000000; // WS_EX_COMPOSITED: paint bottom-to-top into one buffer
            return UiTestMode.ApplyNoActivate(cp);
        }
    }

    /// <summary>Builds the real workspace once the loading view has painted (or synchronously in tests/tray autostart).</summary>
    private void InitializeInterfaceCore()
    {
        var initTiming = UiTiming.Enabled ? Stopwatch.StartNew() : null;
        var stageTiming = UiTiming.Enabled ? Stopwatch.StartNew() : null;
        InstallInputActivityFilter();
        LogLoadingStage("init-input-filter", stageTiming);
        BuildLayout();
        LogLoadingStage("init-build-layout", stageTiming);
        _commandsSourceStamp = ReadCommandsSourceStamp();
        BuildTray();
        LogLoadingStage("init-tray", stageTiming);
        WireEngineEvents();
        LogLoadingStage("init-wire", stageTiming);
        ApplyTheme();
        LogLoadingStage("init-theme", stageTiming);

        _currentState = _service.State;
        _statusLabel.Text = TitleForState(_currentState);
        UpdateControlStates(_currentState);
        ShowPage("Home");
        LogLoadingStage("init-show-home", stageTiming);
        if (!StoreMode.IsPackaged && InstallationService.IsRunningInstalled())
            InstallationService.SyncStartWithWindows(_settings.StartWithWindows);
        _interfaceReady = true;
        InitializeProIntegration();
        LogLoadingStage("init-pro", stageTiming);
        if (initTiming is not null)
            UiTiming.Log("loading-stage name=init-total ms=" + initTiming.Elapsed.TotalMilliseconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));

        // Startup warm-up is deliberately delayed and idle-aware (see DeferPrelayoutAfterResize): the first Commands
        // warm is ~1.2 s, so it must not start while the freshly revealed window is still being used.
        DeferPrelayoutAfterResize(PrelayoutAfterStartupQuietMs);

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

    /// <summary>
    /// Atomically swaps the loading view for the built workspace. With WS_EX_COMPOSITED active the window and all
    /// children are painted bottom-to-top into one buffer; we additionally freeze redraw, remove the loading view,
    /// invalidate the whole tree, repaint everything synchronously (RedrawWindow RDW_UPDATENOW | RDW_ALLCHILDREN)
    /// and only then release redraw and drop the temporary composited style. The first frame of the real UI is
    /// therefore the complete, themed workspace - never the old half-painted skeleton or a white flash.
    /// </summary>
    private void RevealBuiltInterface()
    {
        if (IsDisposed) return;
        var handle = Handle;
        if (_loadingView is not null)
        {
            // Freeze redraw so nothing reaches the screen between removing the loading view and the full repaint.
            try { StartupRevealNative.SendMessage(handle, 0x000B /* WM_SETREDRAW */, IntPtr.Zero, IntPtr.Zero); } catch { }
            try
            {
                _loadingView.BringToFront();
                RemoveLoadingView();
                Invalidate(true);
                foreach (Control child in Controls) child.Invalidate(true);
            }
            finally
            {
                try { StartupRevealNative.SendMessage(handle, 0x000B, new IntPtr(1), IntPtr.Zero); } catch { }
            }
        }
        // Repaint the form and every child in this UI-thread turn, before any other layout work can interleave.
        try
        {
            StartupRevealNative.RedrawWindow(handle, IntPtr.Zero, IntPtr.Zero,
                0x0001 | 0x0004 | 0x0080 | 0x0100 | 0x0400); // INVALIDATE | ERASE | ALLCHILDREN | UPDATENOW | FRAME
        }
        catch { }
        if (_startupComposited)
        {
            _startupComposited = false;
            try { StartupRevealNative.DropComposited(handle); } catch { }
            Refresh();
        }
    }

    /// <summary>Win32 helpers used only by the startup loading → workspace swap.</summary>
    private static class StartupRevealNative
    {
        [DllImport("user32.dll")]
        internal static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool RedrawWindow(IntPtr hWnd, IntPtr updateRect, IntPtr updateRegion, uint flags);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        /// <summary>Adds WS_EX_COMPOSITED (bottom-to-top off-screen composition) for the duration of an atomic UI swap.</summary>
        internal static void ApplyComposited(IntPtr hWnd)
        {
            const int GwlExStyle = -20;
            var ex = GetWindowLongPtr(hWnd, GwlExStyle).ToInt64();
            if ((ex & 0x02000000L) != 0) return;
            SetWindowLongPtr(hWnd, GwlExStyle, new IntPtr(ex | 0x02000000L));
            // SWP_NOSIZE | SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED
            SetWindowPos(hWnd, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020);
        }

        internal static void DropComposited(IntPtr hWnd)
        {
            const int GwlExStyle = -20;
            var ex = GetWindowLongPtr(hWnd, GwlExStyle).ToInt64();
            if ((ex & 0x02000000L) == 0) return;
            SetWindowLongPtr(hWnd, GwlExStyle, new IntPtr(ex & ~0x02000000L));
            // SWP_NOSIZE | SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED
            SetWindowPos(hWnd, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020);
        }
    }

    /// <summary>
    /// Starts the independent loading animation overlay (its own UI thread) over the main window's client area while the
    /// main UI thread builds the workspace and prewarms the hidden pages. Those synchronous stages can block for many
    /// seconds, which freezes the in-window loading timer; the overlay keeps the dots and indeterminate bar moving at
    /// the 33 ms cadence until RevealBuiltInterface has painted the real workspace beneath it. The in-window
    /// LoadingView stays in place as the accessible loading element and as a fallback if the overlay cannot start.
    /// </summary>
    private void StartLoadingSplash()
    {
        if (_loadingSplash is not null || _loadingView is null || IsDisposed || !IsHandleCreated || !Visible) return;
        try
        {
            var origin = PointToScreen(Point.Empty);
            var bounds = new Rectangle(origin.X, origin.Y, ClientSize.Width, ClientSize.Height);
            _loadingSplash = LoadingSplash.TryStart(bounds, _palette, Handle);
        }
        catch (Exception ex)
        {
            AppLog.Warn("LOADING_SPLASH_FAILED: " + ex.Message);
            _loadingSplash = null;
        }
        UiTiming.Log("loading-splash-start elapsed=" + _loadingClock.ElapsedMilliseconds + (_loadingSplash is null ? " available=0" : " available=1"));
    }

    private void StopLoadingSplash()
    {
        var splash = _loadingSplash;
        if (splash is null) return;
        _loadingSplash = null;
        try { splash.Stop(); } catch { }
        UiTiming.Log("loading-splash-closed elapsed=" + _loadingClock.ElapsedMilliseconds);
    }

    private async Task BuildInterfaceWithLoadingAsync()
    {
        try
        {
            // The main thread is about to block for the workspace build + page prewarm; let the independent overlay
            // take over the animation first (a no-op fallback when it cannot start).
            StartLoadingSplash();
            var hold = UiTestMode.LoadingHoldMs;
            var elapsed = _loadingClock.ElapsedMilliseconds;
            if (elapsed < hold) await Task.Delay((int)(hold - elapsed));
            if (IsDisposed) return;
            UiTiming.Log("loading-hold-done elapsed=" + _loadingClock.ElapsedMilliseconds);
            MaybeCaptureUiForTest("loading");
            UiTiming.Log("loading-init-start elapsed=" + _loadingClock.ElapsedMilliseconds);
            InitializeInterfaceCore();
            UiTiming.Log("loading-init-done elapsed=" + _loadingClock.ElapsedMilliseconds);
            // Build/measure every hidden page once behind the loading view while it still covers the window: this fills
            // the per-width layout snapshot cache and the System snapshot before the reveal. Page switches then reuse the
            // built pages and cached layout, and no delayed prelayout sweep is left to block the freshly revealed UI.
            UiTiming.Log("loading-prewarm-start elapsed=" + _loadingClock.ElapsedMilliseconds);
            PrewarmAllPagesForStartup();
            UiTiming.Log("loading-prewarm-end elapsed=" + _loadingClock.ElapsedMilliseconds);
            UiTiming.Log("loading-reveal-start elapsed=" + _loadingClock.ElapsedMilliseconds);
            RevealBuiltInterface();
            UiTiming.Log("loading-reveal-done elapsed=" + _loadingClock.ElapsedMilliseconds);
            // The workspace is already painted under the overlay (RedrawWindow UPDATENOW ran with the loading view
            // removed), so closing the overlay now exposes the complete themed workspace in one step.
            StopLoadingSplash();
            RunPostShowStartup();
            UiTiming.Log("loading-postshow-done elapsed=" + _loadingClock.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            AppLog.Error("STARTUP_UI_FAILED: " + ex);
            StopLoadingSplash();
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
        var stageTiming = UiTiming.Enabled ? Stopwatch.StartNew() : null;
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
        LogLoadingStage("layout-sidebar", stageTiming);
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
        _contentPanel = content;
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var header = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
        _pageTitle.Location = new Point(0, 0);
        _pageSubtitle.Location = new Point(1, 34);
        header.Controls.Add(_pageTitle);
        header.Controls.Add(_pageSubtitle);
        AddContentHeaderLogo(header);
        WireHeaderMicChip(header);
        WireSystemViewSelector(header);
        content.Controls.Add(header, 0, 0);

        _pageHost = new Panel { Dock = DockStyle.Fill, Tag = "page", Margin = new Padding(0), Padding = new Padding(0) };
        content.Controls.Add(_pageHost, 0, 1);
        root.Controls.Add(content, 1, 0);

        BuildPages();
        LogLoadingStage("layout-pages", stageTiming);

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
        // 0.45: the Pro pill sits right of the "Hex" wordmark; it stays hidden until Pro is unlocked (see MainForm.Pro.cs).
        AddSidebarProBadge(brand);

        var navFlow = new FlowLayoutPanel
        {
            Location = new Point(12, 94),
            // 0.53: ten 40 px items + 4 px gaps (440 px) still fit before the 96 px footer at the 680 px minimum height.
            Size = new Size(196, 450),
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = new Padding(0),
            Padding = new Padding(0),
            Tag = "sidebar",
        };
        var navButtons = new[] { _navHome, _navSystem, _navHandsFree, _navAppearance, _navCommands, _navSnippets, _navPro, _navUpdates, _navSupport, _navSettings };
        foreach (var nav in navButtons)
        {
            nav.Size = new Size(196, 40);
            nav.Margin = new Padding(0, 0, 0, 4);
            navFlow.Controls.Add(nav);
        }
        _navHome.Click += (_, _) => ShowPage("Home");
        // 0.55: clicking System while already on the page returns to the Live overview (top); otherwise opens System.
        _navSystem.Click += (_, _) => OnSystemNavClicked();
        _navHandsFree.Click += (_, _) => ShowPage("Hands-free");
        _navAppearance.Click += (_, _) => ShowPage("Appearance");
        _navCommands.Click += (_, _) => ShowPage("Commands");
        _navSnippets.Click += (_, _) => ShowPage("Snippets");
        _navPro.Click += (_, _) => ShowPage("Pro");
        _navUpdates.Click += (_, _) => ShowPage("Updates");
        _navSupport.Click += (_, _) => ShowPage("Support");
        _navSettings.Click += (_, _) => ShowPage("Settings");
        _sidebar.Controls.Add(navFlow);
    }

    private void BuildPages()
    {
        var timing = UiTiming.Enabled ? Stopwatch.StartNew() : null;
        BuildHomePage();
        LogLoadingStage("page-Home", timing);
        BuildSystemPage();
        LogLoadingStage("page-System", timing);
        BuildHandsFreePage();
        LogLoadingStage("page-Hands-free", timing);
        BuildAppearancePage();
        LogLoadingStage("page-Appearance", timing);
        BuildCommandsPage();
        LogLoadingStage("page-Commands", timing);
        BuildSnippetsPage();
        LogLoadingStage("page-Snippets", timing);
        BuildProPage();
        LogLoadingStage("page-Pro", timing);
        BuildUpdatesPage();
        LogLoadingStage("page-Updates", timing);
        BuildSupportPage();
        LogLoadingStage("page-Support", timing);
        BuildSettingsPage();
        LogLoadingStage("page-Settings", timing);
    }

    private static void LogLoadingStage(string name, Stopwatch? stage)
    {
        if (stage is null || !UiTiming.Enabled) return;
        UiTiming.Log("loading-stage name=" + name + " ms=" + stage.Elapsed.TotalMilliseconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
        stage.Restart();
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
            OnPageResize(page);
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

    /// <summary>
    /// A WM_SIZE changed the visible page's size. Instead of re-measuring every card on each intermediate size
    /// (what made dragging/maximizing crawl), record the pending size and let the coalescing timer decide: cheap
    /// horizontal previews while the size is still changing, then one accurate auto-fit pass once it settles.
    /// </summary>
    private void OnPageResize(ModernScrollPage page)
    {
        if (IsDisposed || page.IsDisposed) return;
        if (_pageSwitchInProgress || _layoutInProgress || _prelayoutBusy) return;
        if (!page.Visible) return; // hidden pages are warmed later by the deferred prelayout pass
        StopPrelayoutForResize();

        var state = WindowState;
        if (state != FormWindowState.Minimized) _lastNonMinimizedWindowState = state;
        var stateTransition = _wmSizeIsStateTransition || state != _lastObservedWindowState;

        // Minimising shrinks the window to the iconic bounds (or 0x0): drop any pending coalesced pass and do no
        // layout. Restoring fires a fresh WM_SIZE that is handled as a state transition below.
        if (_wmSizeKind == SizeMinimized || state == FormWindowState.Minimized)
        {
            CancelPendingResizeLayout();
            _interactiveResize = false;
            RemoveDragPreviewOverlay();
            _lastObservedWindowState = state;
            UiTiming.Log("resize-minimized page=" + page.Name + " width=" + page.ClientSize.Width + " height=" + page.ClientSize.Height);
            return;
        }

        var now = Stopwatch.GetTimestamp();
        // A one-off resize that is not part of an interactive drag or a burst (programmatic MoveWindow, snap, a
        // DPI change) is also discrete: waiting for the coalescing timer would show the same stale-width frame.
        var discrete = !_interactiveResize
            && !_resizeLayoutPending
            && (now - _lastResizeTimestamp) * 1000.0 / Stopwatch.Frequency >= ResizeDiscreteGapMs;
        if (stateTransition || discrete)
        {
            _lastObservedWindowState = state;
            _lastResizeTimestamp = now;
            RunImmediateResizeLayout(page, stateTransition ? "state" : "discrete");
            return;
        }

        _lastObservedWindowState = state;
        _resizeLayoutPage = page;
        _resizeLayoutPending = true;
        _lastResizeTimestamp = now;
        EnsureResizeLayoutTimer();
    }

    private void CancelPendingResizeLayout()
    {
        _resizeLayoutTimer?.Stop();
        _resizeLayoutPending = false;
        _resizePreviewWidth = -1;
        _lastResizePreviewTimestamp = 0;
    }

    /// <summary>
    /// Accurate visible-page layout run synchronously inside the WM_SIZE dispatch (or the tray/state change) so the
    /// very next paint already has the final geometry: no stale-width frame on maximize, restore, restore-down,
    /// minimize->maximize or a one-off resize. Live drags still go through the coalescing/preview path.
    /// </summary>
    private void RunImmediateResizeLayout(ModernScrollPage page, string reason)
    {
        CancelPendingResizeLayout();
        RemoveDragPreviewOverlay();
        if (IsDisposed || page.IsDisposed || !page.Visible) return;
        if (_layoutInProgress || _pageSwitchInProgress || _prelayoutBusy) return;
        var fullWidth = page.ClientSize.Width;
        var viewportHeight = page.ClientSize.Height;
        if (fullWidth <= 0 || viewportHeight <= 0) return;
        var timing = UiTiming.Enabled ? Stopwatch.StartNew() : null;
        // Window-state transitions (maximize / restore) change the window size BEFORE WM_SIZE reaches us. The
        // re-measure below can take 100-900 ms; without freezing redraw Windows would repaint the half-laid-out tree
        // in many separate child WM_PAINTs during that time - the "blank black cells that fill in a split second
        // later" glitch. Freeze redraw for the whole transition, lay out + measure, then do ONE synchronous
        // bottom-up repaint (the same all-at-once pattern as the startup reveal and the atomic page switch).
        var frozen = false;
        var composited = false;
        try
        {
            if (IsHandleCreated)
            {
                // Freeze redraw FIRST: ApplyComposited/FRAMECHANGED itself triggers a paint of the resized window with
                // the old child geometry, which would flash a stale-width frame.
                StartupRevealNative.SendMessage(Handle, 0x000B /* WM_SETREDRAW */, IntPtr.Zero, IntPtr.Zero);
                frozen = true;
                // Bottom-to-top off-screen composition for the duration of the transition: the OS then presents the
                // tree only once every child has painted, even on slower machines / at 2560x1440 full screen.
                StartupRevealNative.ApplyComposited(Handle);
                composited = true;
            }
            LayoutPageCore(page, force: false);
        }
        finally
        {
            if (frozen) FinishAtomicResizePaint();
            if (composited) StartupRevealNative.DropComposited(Handle);
        }
        if (timing is not null)
        {
            UiTiming.Log("resize-immediate page=" + page.Name + " ms=" + timing.Elapsed.TotalMilliseconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " width=" + fullWidth + " height=" + viewportHeight + " reason=" + reason + " state=" + WindowState);
        }
        DeferPrelayoutAfterResize();
    }

    /// <summary>
    /// Ends the redraw freeze taken around a window-state transition layout (maximize, restore, minimize->maximize,
    /// discrete resize): invalidates the whole tree, releases WM_SETREDRAW and paints every child synchronously in
    /// this UI turn, so DWM presents the final geometry+content as one complete frame (no blank-cell intermediates).
    /// </summary>
    private void FinishAtomicResizePaint()
    {
        try
        {
            Invalidate(true);
            foreach (Control child in Controls) child.Invalidate(true);
            StartupRevealNative.SendMessage(Handle, 0x000B /* WM_SETREDRAW */, new IntPtr(1), IntPtr.Zero);
            StartupRevealNative.RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero,
                0x0001 | 0x0004 | 0x0080 | 0x0100 | 0x0400); // INVALIDATE | ERASE | ALLCHILDREN | UPDATENOW | FRAME
            Update();
        }
        catch
        {
            try { StartupRevealNative.SendMessage(Handle, 0x000B, new IntPtr(1), IntPtr.Zero); } catch { }
        }
    }

    private void EnsureResizeLayoutTimer()
    {
        if (_resizeLayoutTimer is null)
        {
            _resizeLayoutTimer = new System.Windows.Forms.Timer { Interval = ResizeLayoutIntervalMs };
            _resizeLayoutTimer.Tick += OnResizeLayoutTick;
        }
        if (!_resizeLayoutTimer.Enabled) _resizeLayoutTimer.Start();
    }

    /// <summary>Coalescing timer: at most one cheap preview per tick during a burst, then one accurate pass.</summary>
    private void OnResizeLayoutTick(object? sender, EventArgs e)
    {
        if (IsDisposed) { _resizeLayoutTimer?.Stop(); return; }
        if (!_resizeLayoutPending) { _resizeLayoutTimer?.Stop(); return; }
        if (_layoutInProgress || _pageSwitchInProgress || _prelayoutBusy) return;
        var page = _resizeLayoutPage;
        if (page is null || page.IsDisposed || !page.Visible)
        {
            _resizeLayoutPending = false;
            _resizeLayoutTimer?.Stop();
            return;
        }
        var fullWidth = page.ClientSize.Width;
        var viewportHeight = page.ClientSize.Height;
        if (fullWidth <= 0 || viewportHeight <= 0)
        {
            // Minimised / no real bounds: nothing to lay out; restoring the window fires another Resize.
            _resizeLayoutPending = false;
            _resizeLayoutTimer?.Stop();
            return;
        }
        var now = Stopwatch.GetTimestamp();
        var idleMs = (now - _lastResizeTimestamp) * 1000.0 / Stopwatch.Frequency;
        if (idleMs < ResizeAccurateAfterMs)
        {
            // While the snapshot overlay is up it already stretches with the window; no child re-layout runs mid-drag.
            if (_dragPreviewOverlay is not null) return;
            // Still inside a resize burst: keep the cards following the window edge with a cheap width stretch only,
            // at most about ten times a second so the stretch itself stays lighter than the drag (the accurate pass
            // below catches up as soon as the burst settles, and ResizeEnd flushes it immediately).
            var sincePreviewMs = _lastResizePreviewTimestamp == 0 ? double.MaxValue : (now - _lastResizePreviewTimestamp) * 1000.0 / Stopwatch.Frequency;
            if (_resizePreviewWidth != fullWidth && sincePreviewMs >= ResizePreviewMinIntervalMs && PreviewPageResize(page))
                _lastResizePreviewTimestamp = now;
            return;
        }

        _resizeLayoutTimer?.Stop();
        _resizeLayoutPending = false;
        _resizePreviewWidth = -1;
        _lastResizePreviewTimestamp = 0;
        UiTiming.Log("resize-settle page=" + page.Name + " width=" + fullWidth + " idleMs=" + idleMs.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
        LayoutPageCore(page, force: false);
        DeferPrelayoutAfterResize();
    }

    /// <summary>
    /// Cheap mid-drag follow: stretch the visible page's children to the new width and re-stack them (and keep the
    /// scroll range in step), without re-measuring auto-fit card heights or the responsive card grid. The accurate
    /// pass runs when the resize goes quiet (or immediately on ResizeEnd), so heights are never left stale.
    /// </summary>
    private bool PreviewPageResize(ModernScrollPage page)
    {
        if (IsDisposed || page.IsDisposed || _layoutInProgress || _pageSwitchInProgress || _prelayoutBusy || !page.Visible) return false;
        var fullWidth = page.ClientSize.Width;
        var viewportHeight = page.ClientSize.Height;
        if (fullWidth <= 0 || viewportHeight <= 0) return false;
        _layoutInProgress = true;
        var timing = UiTiming.Enabled ? Stopwatch.StartNew() : null;
        try
        {
            // The preview changes child widths without measuring heights, so the cached measurement no longer
            // describes this page: the next accurate pass must re-measure even if the width comes back to the
            // cached one (e.g. a rapid maximize -> restore before the maximized size ever settled).
            if (_pageLayoutCache.TryGetValue(page, out var previewCache)) previewCache.Width = -1;
            var width = Math.Max(280, fullWidth - page.Padding.Horizontal - 2);
            // Suspend every child while its width is applied and resume once after the page re-stacks them: each card's
            // inner TableLayoutPanel then lays out and paints once per preview instead of mid-update (which made boxes
            // flash partial old/new colours while dragging).
            page.SuspendLayout();
            var suspended = new List<Control>();
            try
            {
                foreach (Control child in page.Controls)
                {
                    if (!child.Visible) continue;
                    child.SuspendLayout();
                    suspended.Add(child);
                    child.Width = width;
                }
                page.PerformLayout();
            }
            finally
            {
                foreach (var child in suspended) child.ResumeLayout(true);
                page.ResumeLayout(true);
            }
            var contentHeight = page.Padding.Vertical;
            foreach (Control child in page.Controls)
                if (child.Visible) contentHeight += child.Height + child.Margin.Vertical;
            page.ContentHeight = contentHeight;
            page.SetScrollOffset(Math.Clamp(page.ScrollOffset, 0, Math.Max(0, contentHeight - viewportHeight)));
            UpdatePageScrollBar(page, contentHeight);
        }
        finally
        {
            _layoutInProgress = false;
        }
        _resizePreviewWidth = fullWidth;
        if (timing is not null)
            UiTiming.Log("resize-preview page=" + page.Name + " ms=" + timing.Elapsed.TotalMilliseconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " width=" + fullWidth + " content=" + page.ContentHeight);
        return true;
    }

    /// <summary>
    /// Captures the content area once at the start of a drag (WM_ENTERSIZEMOVE, before the size changes) and puts a
    /// stretched bitmap overlay over it. While dragging, the overlay follows the window edge as one scaled image (no
    /// intermediate card widths/heights, no per-preview repaints in wrong colours); ResizeEnd removes it after the
    /// accurate layout pass so the final frame is the real UI.
    /// </summary>
    private void EnsureDragSnapshot()
    {
        if (_dragPreviewImage is not null || _dragPreviewOverlay is not null) return;
        var content = _contentPanel;
        if (content is null || content.IsDisposed || !content.IsHandleCreated) return;
        var size = content.ClientSize;
        if (size.Width < 80 || size.Height < 80) return;
        try
        {
            var timing = UiTiming.Enabled ? Stopwatch.StartNew() : null;
            var snapshot = new Bitmap(size.Width, size.Height);
            content.DrawToBitmap(snapshot, new Rectangle(0, 0, size.Width, size.Height));
            _dragPreviewImage = snapshot;
            // Host the overlay on the form (not inside the TableLayoutPanel: a TLP cell only covers one row and showed
            // the real header above a body-only snapshot). Anchored to all four form edges it tracks the content area
            // exactly while the window is resized.
            var contentOnForm = RectangleToClient(content.RectangleToScreen(content.ClientRectangle));
            var overlay = new DragPreviewPanel(snapshot, _palette.WindowBackground)
            {
                Bounds = contentOnForm,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                Margin = new Padding(0),
            };
            Controls.Add(overlay);
            overlay.BringToFront();
            overlay.Refresh();
            _dragPreviewOverlay = overlay;
            if (timing is not null)
                UiTiming.Log("drag-snapshot page=on ms=" + timing.Elapsed.TotalMilliseconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " width=" + size.Width + " height=" + size.Height + " scaling=bicubic");
        }
        catch
        {
            _dragPreviewImage?.Dispose();
            _dragPreviewImage = null;
        }
    }

    private void RemoveDragPreviewOverlay()
    {
        var overlay = _dragPreviewOverlay;
        _dragPreviewOverlay = null;
        if (overlay is not null)
        {
            try { overlay.Parent?.Controls.Remove(overlay); overlay.Dispose(); } catch { }
            UiTiming.Log("drag-snapshot page=off");
        }
        var image = _dragPreviewImage;
        _dragPreviewImage = null;
        if (image is not null) { try { image.Dispose(); } catch { } }
    }

    /// <summary>Ending a user drag (WM_EXITSIZEMOVE): apply the accurate final layout immediately.</summary>
    protected override void OnResizeBegin(EventArgs e)
    {
        _interactiveResize = true;
        StopPrelayoutForResize();
        base.OnResizeBegin(e);
        EnsureDragSnapshot();
    }

    protected override void OnResizeEnd(EventArgs e)
    {
        _interactiveResize = false;
        base.OnResizeEnd(e);
        FlushResizeLayout();
        DeferPrelayoutAfterResize(); // a move-only gesture also restarts the warm-up after the drag goes quiet
        // Drop the stretched snapshot after the accurate layout is in place, then paint the real content synchronously
        // so the release frame is already the correct final UI.
        RemoveDragPreviewOverlay();
        try
        {
            if (_contentPanel is { IsDisposed: false } content)
            {
                content.Invalidate(true);
                content.Update();
            }
        }
        catch { }
    }

    /// <summary>
    /// Watches WM_SIZE so window-state transitions can be told apart from interactive drag steps. SIZE_MAXIMIZED
    /// is always a transition; SIZE_RESTORED is one only when coming from minimized (restore / tray restore) or
    /// maximized (restore-down). The last non-minimized state is remembered for ShowFromTray/second-instance restore.
    /// </summary>
    protected override void WndProc(ref Message m)
    {
#if HEXVOICE_E2E_TEST_HOOKS
        // 0.50 quick-controls harness seam: toggle KeepAwakeService from a background thread (the same way the voice
        // executor calls it) so the UI's Changed → BeginInvoke → toggle sync can be asserted without speaking.
        if (m.Msg == WmQuickKeepAwakeTestToggle)
        {
            _ = Task.Run(() =>
            {
                try { KeepAwakeService.Toggle(KeepAwakeService.IsDryRunRequested()); }
                catch (Exception ex) { AppLog.Warn("KEEP_AWAKE_TEST_TOGGLE_FAILED: " + ex.GetType().Name); }
            });
            AppLog.Info("KEEP_AWAKE_TEST_TOGGLE");
            m.Result = IntPtr.Zero;
            return;
        }
#endif
        // 0.47 quiet-harness seam: re-show the tray flyout without a real notification-area click (only when the
        // existing tray preview switch is set). Lets the harness exercise every flyout action repeatedly, off-screen.
        if (m.Msg == TrayFlyout.WmTrayTestShow
            && string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_E2E_SHOW_TRAY_MENU"), "1", StringComparison.Ordinal))
        {
            try { ShowTrayFlyoutForPreview(); }
            catch (Exception ex) { AppLog.Warn("TRAY_TEST_SHOW_FAILED: " + ex.Message); }
            m.Result = IntPtr.Zero;
            return;
        }
        if (m.Msg == WmSize)
        {
            var kind = (int)(m.WParam.ToInt64() & 0xFFFF);
            _wmSizeKind = kind;
            _wmSizeIsStateTransition = kind == SizeMaximized
                || (kind == SizeRestored && (_lastWmSizeKind == SizeMinimized || _lastWmSizeKind == SizeMaximized));
            try
            {
                base.WndProc(ref m);
            }
            finally
            {
                _lastWmSizeKind = kind;
                _wmSizeKind = -1;
                _wmSizeIsStateTransition = false;
                var state = WindowState;
                if (state != FormWindowState.Minimized) _lastNonMinimizedWindowState = state;
            }
            return;
        }
        base.WndProc(ref m);
    }

    private void FlushResizeLayout()
    {
        _resizeLayoutTimer?.Stop();
        if (IsDisposed || !_resizeLayoutPending) return;
        var page = _resizeLayoutPage;
        if (_pageSwitchInProgress || _layoutInProgress || _prelayoutBusy || page is null || page.IsDisposed || !page.Visible)
        {
            if (!_pageSwitchInProgress && !_layoutInProgress && !_prelayoutBusy) _resizeLayoutPending = false;
            return;
        }
        _resizeLayoutPending = false;
        _resizePreviewWidth = -1;
        _lastResizePreviewTimestamp = 0;
        UiTiming.Log("resize-end page=" + page.Name + " width=" + page.ClientSize.Width);
        if (page.ClientSize.Width > 0 && page.ClientSize.Height > 0) LayoutPageCore(page, force: false);
        DeferPrelayoutAfterResize();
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
            // 0.51: an async relayout (for example the Hex dictation read completing right after Settings opens)
            // must not cancel a page-scroll animation mid-flight. Continue to the in-flight target (clamped below)
            // instead of freezing at the current intermediate offset.
            var scrollOffset = page.IsScrollAnimating ? page.ScrollTarget : page.ScrollOffset;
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
            else if (!force
                && cache.Width != fullWidth
                && TryApplyWidthSnapshot(page, cache, fullWidth, updateCardHeight, out var snapshotHeight))
            {
                // This exact width was measured before (normal <-> maximized, repeated toggles): restore the recorded
                // child/card heights (grid cards use their cached heights) instead of re-running GetPreferredSize.
                contentHeight = snapshotHeight;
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
                        var previousHeight = child.Height;
                        var targetHeight = MeasurePageChildForLayout(child, width);
                        if (targetHeight != previousHeight)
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
                    // Geometry at this width is unchanged; real content changes already dropped this page's cache through
                    // the existing invalidation paths, so the other widths' snapshots stay valid. Refresh this width's.
                    RememberWidthSnapshot(page, cache, fullWidth, contentHeight, updateCardHeight);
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
                        // The Hands-free card grid uses the same measuring pass for its cards, then picks one or two
                        // columns from the content width (wide windows show cards side by side).
                        foreach (Control child in page.Controls)
                        {
                            if (!child.Visible) continue;
                            if (child is CardGridPanel grid)
                            {
                                grid.FitToWidth(width, MeasureAutoFitCard);
                                continue;
                            }
                            if (child is SystemDashboardPanel dashboard)
                            {
                                dashboard.FitToWidth(width, MeasureAutoFitCard);
                                continue;
                            }
                            if (child is not CardPanel { AutoFitHeight: true } card) continue;
                            var cardHeight = MeasureAutoFitCard(card, width);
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

                    // A forced/same-width rebuild means content may have changed: old measurements for every width are
                    // suspect. A width-change miss (content unchanged) keeps the other widths' snapshots.
                    if (force || cache.Width == fullWidth) cache.WidthSnapshots.Clear();
                    RememberWidthSnapshot(page, cache, fullWidth, contentHeight, updateCardHeight);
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
            // Any accurate pass at the pending size satisfies the queued resize (avoids a duplicate cached pass).
            if (_resizeLayoutPending && ReferenceEquals(page, _resizeLayoutPage) && cache.Width == fullWidth)
            {
                _resizeLayoutPending = false;
                _resizePreviewWidth = -1;
            }
        }
        finally
        {
            _layoutInProgress = false;
        }
    }

    /// <summary>
    /// Measures one top-level page child at <paramref name="width"/>: auto-fit cards fit their content, the responsive
    /// Hands-free card grid measures/repositions its cards and returns its own height, other children keep theirs.
    /// </summary>
    private static int MeasurePageChildForLayout(Control child, int width)
    {
        if (child is CardGridPanel grid) return grid.FitToWidth(width, MeasureAutoFitCard);
        if (child is SystemDashboardPanel dashboard) return dashboard.FitToWidth(width, MeasureAutoFitCard);
        if (child is CardPanel { AutoFitHeight: true } card) return MeasureAutoFitCard(card, width);
        return child.Height;
    }

    /// <summary>Content height for one auto-fit card at the given outer width (the shared card measuring pass).</summary>
    private static int MeasureAutoFitCard(CardPanel card, int width)
    {
        var layout = card.Controls.OfType<TableLayoutPanel>().FirstOrDefault();
        if (layout is null) return card.Height;
        var innerWidth = Math.Max(160, width - card.Padding.Horizontal);
        // 0.37: TableLayoutPanel sizes an AutoSize row from a non-AutoSize child's *current* Height. Prime the per-core
        // grid to the height its width needs (136 px at 8 cols, 280 px at 4 cols) before the layout passes below,
        // otherwise the grid row keeps the stale squeezed Height (76) and the second core row is clipped.
        foreach (var coreGrid in layout.Controls.OfType<SystemCoreGrid>())
        {
            if (!coreGrid.Visible) continue;
            var gridWidth = Math.Max(80, innerWidth - coreGrid.Margin.Horizontal);
            var gridHeight = coreGrid.ComputeHeight(gridWidth);
            if (coreGrid.Height != gridHeight) coreGrid.Height = gridHeight;
        }
        layout.PerformLayout();
        card.PerformLayout();
        var preferred = layout.GetPreferredSize(new Size(innerWidth, 0)).Height;
        // TableLayoutPanel.GetPreferredSize only asks AutoSize children for their preferred height; a Dock=Fill
        // child (the per-core grid, a graph) is measured from its *current* Height, which the previous squeezed
        // layout may have shrunk (0.36 fix: the 16-tile grid had been squeezed to 78 px instead of 136, so the
        // CPU card was measured at 363 px, its second core row was clipped and the graph could collapse).
        // For a single-column card the content height is the sum of each row's real need: max(child height at the
        // current layout, child preferred height at the column width) + the child's vertical margin. Only ever
        // raises the measured height, so no other card can get shorter because of this pass.
        // Scoped to the CPU card (0.36): other cards keep their previous measured height, so this cannot inflate the
        // hero/other cards' auto-fit.
        if (layout.ColumnCount == 1 && layout.RowCount is > 0 and <= 64 && layout.Controls.OfType<SystemCoreGrid>().Any())
        {
            var rowHeights = new int[layout.RowCount];
            foreach (Control child in layout.Controls)
            {
                if (!child.Visible) continue;
                var pos = layout.GetPositionFromControl(child);
                if (pos.Row < 0 || pos.Row >= rowHeights.Length) continue;
                var childWidth = Math.Max(80, innerWidth - child.Margin.Horizontal);
                var need = Math.Max(child.Height, child.GetPreferredSize(new Size(childWidth, 0)).Height) + child.Margin.Vertical;
                if (need > rowHeights[pos.Row]) rowHeights[pos.Row] = need;
            }
            var rowSum = 0;
            for (var i = 0; i < rowHeights.Length; i++) rowSum += rowHeights[i];
            if (rowSum > preferred) preferred = rowSum;
        }
        return Math.Max(64, preferred + card.Padding.Vertical + 2);
    }

    /// <summary>Restores the previously measured layout for this exact page width without re-running card measuring.</summary>
    private bool TryApplyWidthSnapshot(ModernScrollPage page, PageLayoutCache cache, int fullWidth, int updateCardHeight, out int contentHeight)
    {
        contentHeight = 0;
        // The System dashboard has variable column spans per card; cached card heights cannot restore its geometry,
        // so it always re-measures (its grid itself caches nothing).
        foreach (Control pageChild in page.Controls)
            if (pageChild is SystemDashboardPanel) return false;
        WidthLayoutSnapshot? snapshot = null;
        for (var i = 0; i < cache.WidthSnapshots.Count; i++)
        {
            if (cache.WidthSnapshots[i].FullWidth == fullWidth) { snapshot = cache.WidthSnapshots[i]; break; }
        }
        if (snapshot is null || snapshot.UpdateCardHeight != updateCardHeight) return false;
        if (snapshot.ChildHeights.Length != page.Controls.Count) return false;
        var width = Math.Max(280, fullWidth - page.Padding.Horizontal - 2);
        var timing = UiTiming.Enabled ? Stopwatch.StartNew() : null;
        page.SuspendLayout();
        // Setting a card's width and height normally runs its inner layout once per property change. Suspend each child
        // for the restore and resume once, so a cached width switch pays one layout pass instead of two or three.
        var suspended = new List<Control>();
        try
        {
            for (var i = 0; i < page.Controls.Count; i++)
            {
                var child = page.Controls[i];
                if (!child.Visible) continue;
                if (child is CardGridPanel grid)
                {
                    var gridHeights = GridHeightsForSnapshot(snapshot, i);
                    foreach (Control gridChild in grid.Controls)
                    {
                        if (!gridChild.Visible) continue;
                        gridChild.SuspendLayout();
                        suspended.Add(gridChild);
                    }
                    if (gridHeights is not null)
                    {
                        var cachedHeights = new Dictionary<CardPanel, int>();
                        for (var j = 0; j < grid.Controls.Count && j < gridHeights.Length; j++)
                            if (grid.Controls[j] is CardPanel card) cachedHeights[card] = gridHeights[j];
                        grid.FitToWidth(width, (card, cardWidth) =>
                            cachedHeights.TryGetValue(card, out var cachedHeight) ? cachedHeight : MeasureAutoFitCard(card, cardWidth));
                        continue;
                    }
                    grid.FitToWidth(width, MeasureAutoFitCard);
                    continue;
                }
                child.SuspendLayout();
                suspended.Add(child);
                child.Width = width;
                var height = snapshot.ChildHeights[i];
                if (height > 0 && child.Height != height) child.Height = height;
            }
            page.PerformLayout();
            foreach (var child in suspended) child.ResumeLayout(true);
            contentHeight = snapshot.ContentHeight;
            page.ContentHeight = contentHeight;
        }
        finally
        {
            page.ResumeLayout(true);
        }
        cache.WidthSnapshots.Remove(snapshot);
        cache.WidthSnapshots.Add(snapshot);
        cache.Width = fullWidth;
        cache.ContentHeight = contentHeight;
        cache.UpdateCardHeight = updateCardHeight;
        if (timing is not null)
            UiTiming.Log("layout-cache-hit page=" + page.Name + " ms=" + timing.Elapsed.TotalMilliseconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " width=" + fullWidth + " content=" + contentHeight + " entries=" + cache.WidthSnapshots.Count);
        return true;
    }

    private static int[]? GridHeightsForSnapshot(WidthLayoutSnapshot snapshot, int childIndex)
    {
        for (var i = 0; i < snapshot.GridIndexes.Length; i++)
            if (snapshot.GridIndexes[i] == childIndex) return snapshot.GridCardHeights[i];
        return null;
    }

    /// <summary>Stores (or refreshes) the measured layout for the page's current width; the oldest width is evicted.</summary>
    private static void RememberWidthSnapshot(ModernScrollPage page, PageLayoutCache cache, int fullWidth, int contentHeight, int updateCardHeight)
    {
        var childHeights = new int[page.Controls.Count];
        var gridIndexes = new List<int>();
        var gridHeights = new List<int[]>();
        for (var i = 0; i < page.Controls.Count; i++)
        {
            var child = page.Controls[i];
            childHeights[i] = child.Height;
            if (child is CardGridPanel grid)
            {
                var heights = new int[grid.Controls.Count];
                for (var j = 0; j < grid.Controls.Count; j++)
                    heights[j] = grid.Controls[j] is CardPanel card ? card.Height : 0;
                gridIndexes.Add(i);
                gridHeights.Add(heights);
            }
        }
        cache.WidthSnapshots.RemoveAll(s => s.FullWidth == fullWidth);
        cache.WidthSnapshots.Add(new WidthLayoutSnapshot
        {
            FullWidth = fullWidth,
            ContentHeight = contentHeight,
            UpdateCardHeight = updateCardHeight,
            ChildHeights = childHeights,
            GridIndexes = gridIndexes.ToArray(),
            GridCardHeights = gridHeights.ToArray(),
        });
        while (cache.WidthSnapshots.Count > LayoutWidthCacheSize) cache.WidthSnapshots.RemoveAt(0);
        cache.Width = fullWidth;
        cache.ContentHeight = contentHeight;
        cache.UpdateCardHeight = updateCardHeight;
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
        _warmQueue.Clear();
        foreach (var page in _pages.Values)
        {
            if (page.IsDisposed || page.Visible) continue;
            _prelayoutQueue.Enqueue(page);
            // Create the hidden controls' native handles up front, in small budgeted slices. Making the page
            // briefly visible for measuring is much cheaper once its handles already exist.
            EnqueueWarmHandles(page, _warmQueue);
        }
        if (_prelayoutQueue.Count == 0) return;
        if (_prelayoutTimer is null)
        {
            _prelayoutTimer = new System.Windows.Forms.Timer { Interval = 40 };
            _prelayoutTimer.Tick += OnPrelayoutTick;
        }
        _prelayoutTimer.Start();
    }

    /// <summary>Drops pending/queued hidden-page warming when a live resize starts; it restarts after the resize settles.</summary>
    private void StopPrelayoutForResize()
    {
        _prelayoutTimer?.Stop();
        _prelayoutQueue.Clear();
        _warmQueue.Clear();
        _prelayoutDelayTimer?.Stop();
    }

    /// <summary>Schedules one hidden-page prelayout sweep after a quiet period following the final resize layout or startup reveal.</summary>
    private void DeferPrelayoutAfterResize(int delayMs = PrelayoutAfterResizeQuietMs)
    {
        if (IsDisposed || !_interfaceReady || _prelayoutBusy) return;
        _prelayoutTimer?.Stop();
        _prelayoutQueue.Clear();
        _warmQueue.Clear();
        if (_prelayoutDelayTimer is null)
        {
            _prelayoutDelayTimer = new System.Windows.Forms.Timer { Interval = PrelayoutAfterResizeQuietMs };
            _prelayoutDelayTimer.Tick += OnPrelayoutDelayTick;
        }
        _prelayoutDelayTimer.Interval = Math.Max(50, delayMs);
        _prelayoutDelayTimer.Stop();
        _prelayoutDelayTimer.Start();
    }

    private double UserIdleMs()
    {
        if (_inputActivity is null || _inputActivity.LastInputTimestamp == 0) return double.MaxValue;
        return (Stopwatch.GetTimestamp() - _inputActivity.LastInputTimestamp) * 1000.0 / Stopwatch.Frequency;
    }

    private void InstallInputActivityFilter()
    {
        if (_inputActivityInstalled) return;
        _inputActivity ??= new InputActivityFilter();
        Application.AddMessageFilter(_inputActivity);
        _inputActivityInstalled = true;
    }

    private void OnPrelayoutDelayTick(object? sender, EventArgs e)
    {
        _prelayoutDelayTimer?.Stop();
        if (IsDisposed) return;
        var idleMs = UserIdleMs();
        if (idleMs < PrelayoutIdleQuietMs)
        {
            // The window is still being used: snooze until there is a real quiet gap before warming hidden pages.
            if (_prelayoutDelayTimer is not null)
            {
                _prelayoutDelayTimer.Interval = 250;
                _prelayoutDelayTimer.Start();
            }
            UiTiming.Log("prelayout-deferred idleMs=" + Math.Min(idleMs, 99999).ToString("F0", System.Globalization.CultureInfo.InvariantCulture) + " msg=0x" + (_inputActivity is null ? 0 : _inputActivity.LastInputMessage).ToString("X"));
            return;
        }
        SchedulePagePrelayout();
    }

    private void OnPrelayoutTick(object? sender, EventArgs e)
    {
        if (IsDisposed)
        {
            _prelayoutTimer?.Stop();
            return;
        }
        if (_layoutInProgress || _pageSwitchInProgress || _prelayoutBusy) return;
        if (UserIdleMs() < PrelayoutIdleActivityMs)
        {
            // The user touched the window mid-warm-up: stop and wait for another quiet period.
            _prelayoutTimer?.Stop();
            _prelayoutQueue.Clear();
            _warmQueue.Clear();
            UiTiming.Log("prelayout-paused idleMs=" + Math.Min(UserIdleMs(), 99999).ToString("F0", System.Globalization.CultureInfo.InvariantCulture));
            DeferPrelayoutAfterResize();
            return;
        }
        // Native handles are created in small budgeted slices before any page is toggled visible for measuring,
        // so first-time handle creation no longer lands inside the page-visible prelayout tick.
        if (_warmQueue.Count > 0)
        {
            WarmQueuedHandles();
            FinishPrelayoutTick();
            return;
        }
        if (_prelayoutQueue.Count == 0)
        {
            _prelayoutTimer?.Stop();
            return;
        }
        var page = _prelayoutQueue.Dequeue();
        if (page.IsDisposed || page.Visible)
        {
            FinishPrelayoutTick();
            return;
        }
        var targetWidth = _pageHost.ClientSize.Width - _pageScrollBar.Width;
        var targetHeight = _pageHost.ClientSize.Height;
        if (targetWidth <= 0 || targetHeight <= 0)
        {
            FinishPrelayoutTick();
            return;
        }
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

    /// <summary>
    /// Startup prewarm for the normal loading-view launch: create the hidden pages' native handles and measure/lay out
    /// every hidden page once at the current content width while the loading view still covers the window. This fills
    /// the per-width layout snapshot cache (and a fresh System snapshot) before the reveal, so the first visit to any
    /// page only swaps the already-built page and reuses the cached layout - instead of a delayed post-reveal prelayout
    /// sweep blocking the fresh UI for seconds. Theme/settings edits and resizes keep using the existing cache invalidation.
    /// </summary>
    private void PrewarmAllPagesForStartup()
    {
        if (IsDisposed || !_interfaceReady || _prelayoutBusy || _layoutInProgress || _pageSwitchInProgress) return;
        var targetWidth = _pageHost.ClientSize.Width - _pageScrollBar.Width;
        var targetHeight = _pageHost.ClientSize.Height;
        if (targetWidth <= 0 || targetHeight <= 0) return;
        var timing = UiTiming.Enabled ? Stopwatch.StartNew() : null;
        var pages = 0;
        StopPrelayoutForResize(); // cancel the deferred post-reveal sweep: everything is warmed once, right here.
        _prelayoutBusy = true;
        ModernScrollPage? systemPage = null;
        try
        {
            _prelayoutQueue.Clear();
            _warmQueue.Clear();
            var others = new List<ModernScrollPage>();
            foreach (var candidate in _pages.Values)
            {
                if (candidate.IsDisposed || candidate.Visible) continue;
                if (string.Equals(candidate.Name, "System", StringComparison.Ordinal)) systemPage = candidate;
                // Commands is the one heavy page whose first show costs ~1.6-3 s; leave it lazy so the loading view stays
                // shorter. Its first visit still prepares data while the old page is visible and swaps atomically.
                else if (!string.Equals(candidate.Name, "Commands", StringComparison.Ordinal)) others.Add(candidate);
            }
            _warmQueue.Clear(); // handle creation happens inside the first Visible=true of each page; no separate slice pass

            void Measure(ModernScrollPage candidate)
            {
                var pageTiming = UiTiming.Enabled ? Stopwatch.StartNew() : null;
                // Suspend layout while the hidden page becomes visible: showing it normally runs an implicit first layout of
                // every child before our measured pass, which is where the expensive Commands/System show cost came from.
                candidate.SuspendLayout();
                try
                {
                    candidate.Dock = DockStyle.None;
                    candidate.SetBounds(0, 0, targetWidth, targetHeight);
                    candidate.Visible = true;
                }
                finally { candidate.ResumeLayout(false); }
                try { LayoutPageCore(candidate, force: false); }
                finally { candidate.Visible = false; candidate.Dock = DockStyle.Fill; }
                pages++;
                if (pageTiming is not null)
                    UiTiming.Log("prewarm page=" + candidate.Name + " ms=" + pageTiming.Elapsed.TotalMilliseconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " width=" + targetWidth + " height=" + targetHeight);
            }

            foreach (var candidate in others) Measure(candidate);

            if (systemPage is not null && !systemPage.IsDisposed)
            {
                // Capture the first System reading while still behind the loading view, then measure its populated content
                // so the cached layout matches what the first System visit will show (no re-read, no placeholder layout).
                try
                {
                    // PrimeSystemPage already captured the baseline/delta/delta readings behind the loading view
                    // (hflayout 0.34); do not pay for a second sensor capture here. If priming was skipped for any
                    // reason, do it now; either way the first System visit reuses this snapshot.
                    if (!_systemPrimed) PrimeSystemPage();
                    _systemPrewarmed = true;
                }
                catch { _systemPrewarmed = false; }
                // Measure the populated System content too: its first show+layout is ~0.7 s and, measured here, the first
                // System visit only swaps the already-built page (measured selective-prewarm first visit: 2.3 s without).
                _pageLayoutCache.Remove(systemPage);
                Measure(systemPage);
            }
        }
        finally
        {
            _prelayoutQueue.Clear();
            _warmQueue.Clear();
            _prelayoutBusy = false;
        }
        if (timing is not null)
            UiTiming.Log("prewarm-done pages=" + pages + " ms=" + timing.Elapsed.TotalMilliseconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " width=" + targetWidth + " height=" + targetHeight);
    }
    private void FinishPrelayoutTick()
    {
        if (_prelayoutQueue.Count == 0 && _warmQueue.Count == 0) _prelayoutTimer?.Stop();
    }

    /// <summary>Queues a control tree for budgeted handle creation (parent before children, depth first).</summary>
    private static void EnqueueWarmHandles(Control root, Queue<Control> queue)
    {
        foreach (Control child in root.Controls)
        {
            if (child.IsDisposed) continue;
            queue.Enqueue(child);
            EnqueueWarmHandles(child, queue);
        }
    }

    /// <summary>Creates native handles for at most a short time slice per tick so no single prelayout tick blocks.</summary>
    private void WarmQueuedHandles()
    {
        var timing = UiTiming.Enabled ? Stopwatch.StartNew() : null;
        var warmed = 0;
        while (_warmQueue.Count > 0 && warmed < PrelayoutWarmMaxControlsPerTick)
        {
            var child = _warmQueue.Dequeue();
            if (child.IsDisposed) continue;
            try { _ = child.Handle; } catch { }
            warmed++;
            if (timing is not null && timing.Elapsed.TotalMilliseconds >= PrelayoutWarmBudgetMs) break;
        }
        if (timing is not null)
            UiTiming.Log("prelayout-warm ms=" + timing.Elapsed.TotalMilliseconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " warmed=" + warmed + " remaining=" + _warmQueue.Count);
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
        _homeHint = MakeLabel(PushToTalkHoldHint, 9.25F, FontStyle.Bold, "accent");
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

        // 0.51: Quick controls moved to the TOP of the System page. Home keeps a small shortcut that opens System and scrolls to the card.
        _quickControlsShortcutButton = new ModernButton
        {
            Text = "Open Quick controls",
            AccessibleName = "Open Quick controls",
            AccessibleDescription = "Open the System page and jump to Quick controls: brightness, volume, timers, media and Keep awake.",
            Kind = ButtonKind.Link,
            Size = new Size(190, 34),
            Margin = new Padding(0, 0, 10, 4),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
        };
        _quickControlsShortcutButton.Click += (_, _) => OpenQuickControlsFromHome();
        var quickShortcutRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Margin = new Padding(0, 0, 0, 12), Padding = new Padding(0) };
        quickShortcutRow.Controls.Add(_quickControlsShortcutButton);
        var quickShortcutHint = MakeLabel("Brightness, volume, timers and Keep awake are in System.", 8.75F, FontStyle.Regular, "muted");
        quickShortcutHint.Margin = new Padding(0, 8, 0, 0);
        quickShortcutHint.UseMnemonic = false;
        quickShortcutRow.Controls.Add(quickShortcutHint);
        page.Controls.Add(quickShortcutRow);

        var bottom = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Height = 254, Margin = new Padding(0, 0, 0, 16), Padding = new Padding(0) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var howCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(24), Margin = new Padding(0, 0, 8, 0) };
        var howLayout = NewCardLayout(howCard);
        var howTitle = MakeLabel("How it works", 11.5F, FontStyle.Bold);
        howTitle.Margin = new Padding(0, 0, 0, 8);
        AddAutoRow(howLayout, howTitle);
        _howBody = MakeLabel(PushToTalkHowBody, 9.25F, FontStyle.Regular);
        _howBody.Margin = new Padding(0, 0, 0, 10);
        AddAutoRow(howLayout, _howBody);
        _howNote = MakeLabel(LegacyHexEngineMode ? "Hex handles transcription. Only approved actions run." : "The local speech engine transcribes on this PC. Only approved actions run.", 8.75F, FontStyle.Regular, "muted");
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
        if (_historyEmpty is not null) _historyEmpty.Text = BuildHistoryEmptyText();
    }

    private void BuildAppearancePage()
    {
        var page = CreatePage("Appearance");
        _currentThemeLabel = MakeLabel(CurrentThemeCaption(), 9.5F, FontStyle.Bold);
        _currentThemeLabel.Margin = new Padding(0, 0, 0, 10);
        page.Controls.Add(_currentThemeLabel);
        // 0.46: shown only while a saved Custom theme is locked behind Pro (built-in fallback is on screen instead).
        _customThemeFallbackNote = MakeLabel(string.Empty, 9F, FontStyle.Bold, "accent");
        _customThemeFallbackNote.AutoSize = true;
        _customThemeFallbackNote.MaximumSize = new Size(820, 0);
        _customThemeFallbackNote.Margin = new Padding(0, 0, 0, 10);
        _customThemeFallbackNote.Visible = false;
        page.Controls.Add(_customThemeFallbackNote);
        var grid = new TableLayoutPanel { ColumnCount = 4, RowCount = 2, Height = 264, Margin = new Padding(0, 0, 0, 8), Padding = new Padding(0) };
        for (var column = 0; column < 4; column++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        for (var row = 0; row < 2; row++) grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 132));

        var index = 0;
        foreach (var info in ThemeCatalog.Themes)
        {
            var card = new ThemeCard(info) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 14, 14) };
            card.Click += (_, _) => SelectTheme(card.ThemeName);
            _themeCards.Add(card);
            if (info.IsCustom) _customThemeCard = card;
            grid.Controls.Add(card, index % 4, index / 4);
            index++;
        }
        page.Controls.Add(grid);

        // Custom accent editor: its own card under the gallery so the picker, gradient and base choices stay discoverable.
        var customCard = new CardPanel { Padding = new Padding(24), Margin = new Padding(0, 0, 0, 12), AccessibleName = "Custom colours" };
        var customLayout = NewCardLayout(customCard);
        AddCardTitle(customLayout, "Custom colours", "Pick one accent colour, or blend two as a gradient. Changes save as you go.");
        // 0.46: free-tier lock note + See Pro link (hidden for Pro). Placed above the disabled controls so the lock is
        // the first thing a free user reads; every control below has an explicit AccessibleName, so the label cannot
        // leak into their UIA names.
        _customProNote = MakeLabel(ProFeaturePolicy.CustomThemeCardNote, 8.75F, FontStyle.Bold, "accent");
        _customProNote.AutoSize = true;
        _customProNote.MaximumSize = new Size(620, 0);
        _customProNote.Margin = new Padding(0, 0, 0, 8);
        _customProNote.Visible = false;
        AddAutoRow(customLayout, _customProNote);

        var swatchRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0, 0, 0, 12), Padding = new Padding(0) };
        var primaryLabel = MakeLabel("Primary colour", 9.25F, FontStyle.Bold);
        primaryLabel.Margin = new Padding(0, 10, 8, 0);
        _primarySwatch = new ColorSwatchButton { Size = new Size(150, 36), Margin = new Padding(0, 0, 22, 0), AccessibleName = "Primary colour" };
        _primarySwatch.Click += (_, _) => EditCustomColor(gradientEnd: false);
        _gradientEndLabel = MakeLabel("Gradient end", 9.25F, FontStyle.Bold);
        _gradientEndLabel.Margin = new Padding(0, 10, 8, 0);
        _gradientSwatch = new ColorSwatchButton { Size = new Size(150, 36), Margin = new Padding(0), AccessibleName = "Gradient end" };
        _gradientSwatch.Click += (_, _) => EditCustomColor(gradientEnd: true);
        swatchRow.Controls.Add(primaryLabel);
        swatchRow.Controls.Add(_primarySwatch);
        swatchRow.Controls.Add(_gradientEndLabel);
        swatchRow.Controls.Add(_gradientSwatch);
        AddAutoRow(customLayout, swatchRow);

        var optionsRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Margin = new Padding(0, 0, 0, 12), Padding = new Padding(0) };
        _gradientToggle = new ToggleSwitch { AccessibleName = "Gradient (two colours)", Margin = new Padding(0, 1, 8, 0) };
        _gradientToggle.CheckedChanged += OnCustomOptionChanged;
        var gradientToggleLabel = MakeLabel("Gradient (two colours)", 9.25F, FontStyle.Bold);
        gradientToggleLabel.Margin = new Padding(0, 5, 26, 0);
        _lightBaseToggle = new ToggleSwitch { AccessibleName = "Light base", Margin = new Padding(0, 1, 8, 0) };
        _lightBaseToggle.CheckedChanged += OnCustomOptionChanged;
        var lightBaseLabel = MakeLabel("Light base", 9.25F, FontStyle.Bold);
        lightBaseLabel.Margin = new Padding(0, 5, 10, 0);
        var lightBaseHint = MakeLabel("Off keeps the dark surfaces above.", 8.75F, FontStyle.Regular, "muted");
        lightBaseHint.Margin = new Padding(0, 7, 0, 0);
        optionsRow.Controls.Add(_gradientToggle);
        optionsRow.Controls.Add(gradientToggleLabel);
        optionsRow.Controls.Add(_lightBaseToggle);
        optionsRow.Controls.Add(lightBaseLabel);
        optionsRow.Controls.Add(lightBaseHint);
        AddAutoRow(customLayout, optionsRow);

        var actionsRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Margin = new Padding(0), Padding = new Padding(0) };
        _applyCustomButton = new ModernButton { Text = "Apply custom theme", Kind = ButtonKind.Primary, Size = new Size(176, 38), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point), Margin = new Padding(0, 0, 14, 4), AccessibleName = "Apply custom theme" };
        _applyCustomButton.Click += (_, _) => ApplyCustomTheme();
        _customStatus = MakeLabel(string.Empty, 9F, FontStyle.Regular, "muted");
        _customStatus.AutoSize = true;
        _customStatus.MaximumSize = new Size(420, 0);
        _customStatus.Margin = new Padding(0, 10, 0, 4);
        _customStatus.UseMnemonic = false;
        _customSeeProButton = new ModernButton { Text = "See Pro", Kind = ButtonKind.Link, Size = new Size(90, 38), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point), Margin = new Padding(0, 0, 14, 4), AccessibleName = "See Pro", AccessibleDescription = "Open the Pro page to unlock custom colour themes." };
        _customSeeProButton.Click += (_, _) => ShowPage("Pro");
        _customSeeProButton.Visible = false;
        actionsRow.Controls.Add(_applyCustomButton);
        actionsRow.Controls.Add(_customSeeProButton);
        actionsRow.Controls.Add(_customStatus);
        AddAutoRow(customLayout, actionsRow);
        page.Controls.Add(customCard);

        var note = MakeLabel("Themes apply immediately and are saved for this Windows user.", 9F, FontStyle.Regular, "muted");
        note.AutoSize = false;
        note.Height = 36;
        page.Controls.Add(note);
        // First build: reflect the current entitlement right away (ApplyTheme runs again after layout).
        UpdateThemeSelection();
        UpdateCustomControls();
    }

    private bool IsCustomTheme => string.Equals(_settings.Theme, ThemeCatalog.CustomThemeName, StringComparison.OrdinalIgnoreCase);

    /// <summary>0.46: Custom theme/colour editing is Pro-only. A free attempt logs THEME_GATE and opens the Pro page.</summary>
    private bool EnsureCustomThemeAllowed()
    {
        if (ProEntitlement.IsPro) return true;
        AppLog.Info(ProFeaturePolicy.CustomThemeGateLog);
        ShowPage("Pro");
        return false;
    }

    private void ApplyCustomTheme()
    {
        if (!EnsureCustomThemeAllowed()) return;
        _settings.Theme = ThemeCatalog.CustomThemeName;
        SaveSettings();
        ApplyTheme();
    }

    private void EditCustomColor(bool gradientEnd)
    {
        if (!EnsureCustomThemeAllowed()) return;
        if (gradientEnd && !_settings.CustomAccentGradient) return;
        var currentHex = gradientEnd ? _settings.CustomAccentGradientColor : _settings.CustomAccentColor;
        var fallbackHex = gradientEnd ? ThemeColor.DefaultGradientEndHex : ThemeColor.DefaultAccentHex;
        var initial = ThemeColor.ParseHex(currentHex, fallbackHex);
        using var dialog = new ColorPickerDialog(_palette, gradientEnd ? "Gradient end colour" : "Primary colour", initial);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var hex = ThemeColor.ToHex(dialog.SelectedColor);
        if (gradientEnd) _settings.CustomAccentGradientColor = hex;
        else _settings.CustomAccentColor = hex;
        SaveSettings();
        if (IsCustomTheme) ApplyTheme();
        else UpdateCustomControls();
    }

    private void OnCustomOptionChanged(object? sender, EventArgs e)
    {
        if (_syncingCustomControls) return;
        // A free user's toggles are disabled; never persist a change if anything flips them anyway.
        if (!ProEntitlement.IsPro) { UpdateCustomControls(); return; }
        _settings.CustomAccentGradient = _gradientToggle.Checked;
        _settings.CustomThemeBase = _lightBaseToggle.Checked ? "Light" : "Dark";
        SaveSettings();
        if (IsCustomTheme) ApplyTheme();
        else UpdateCustomControls();
    }

    /// <summary>Refreshes the custom accent card from settings: swatch colours/names, toggles, status and tile preview.</summary>
    private void UpdateCustomControls()
    {
        if (_primarySwatch is null || _primarySwatch.IsDisposed) return;
        _syncingCustomControls = true;
        try
        {
            var isPro = ProEntitlement.IsPro;
            var savedCustom = IsCustomTheme;
            var fallbackName = ThemeCatalog.FallbackThemeName(_settings);
            var primaryHex = ThemeColor.NormalizeHex(_settings.CustomAccentColor, ThemeColor.DefaultAccentHex);
            var gradientHex = ThemeColor.NormalizeHex(_settings.CustomAccentGradientColor, ThemeColor.DefaultGradientEndHex);
            var gradientOn = _settings.CustomAccentGradient;
            var baseName = ThemeCatalog.NormalizeCustomBase(_settings.CustomThemeBase);

            _primarySwatch.SwatchColor = ThemeColor.ParseHex(primaryHex, ThemeColor.DefaultAccentHex);
            _primarySwatch.ShowGradient = false;
            _primarySwatch.Text = primaryHex;
            _primarySwatch.AccessibleName = "Primary colour " + primaryHex;
            _primarySwatch.AccessibleDescription = "Current primary accent colour. Opens the colour picker.";

            _gradientSwatch.SwatchColor = ThemeColor.ParseHex(gradientHex, ThemeColor.DefaultGradientEndHex);
            _gradientSwatch.ShowGradient = false;
            // Disabled = an unmistakable neutral grey pill labelled "Off" (the saved second colour stays in the accessible
            // name/description); enabled = the real second colour, clickable. The row label is dimmed and suffixed too.
            _gradientSwatch.Text = gradientOn ? gradientHex : "Off";
            _gradientSwatch.AccessibleName = "Gradient end " + gradientHex;
            _gradientSwatch.AccessibleDescription = gradientOn
                ? "Second colour used when the gradient accent is on. Opens the colour picker."
                : ColorSwatchButton.GradientOffDescription;
            _gradientSwatch.Enabled = isPro && gradientOn;
            _gradientEndLabel.Text = gradientOn ? "Gradient end" : "Gradient end (off)";
            _gradientEndLabel.ForeColor = gradientOn ? _palette.TextPrimary : _palette.DisabledText;

            _gradientToggle.Checked = gradientOn;
            _lightBaseToggle.Checked = string.Equals(baseName, "Light", StringComparison.OrdinalIgnoreCase);

            // 0.46: Custom is Pro. A free user still sees the saved values read-only (so nothing looks lost) but the
            // colour wheel, gradient/base toggles and Apply are disabled; the lock note + See Pro link are shown.
            _primarySwatch.Enabled = isPro;
            _gradientToggle.Enabled = isPro;
            _lightBaseToggle.Enabled = isPro;
            _applyCustomButton.Enabled = isPro;
            if (_customProNote is not null) _customProNote.Visible = !isPro;
            if (_customSeeProButton is not null) _customSeeProButton.Visible = !isPro;
            _customThemeCard?.SetLocked(!isPro);

            if (!isPro)
            {
                _customStatus.Text = "Pro required. Built-in themes stay free; unlock Pro to use your own colours.";
                _customStatus.ForeColor = _palette.TextSecondary;
            }
            else
            {
                var active = IsCustomTheme;
                var mode = gradientOn ? "gradient " + primaryHex + " to " + gradientHex : "single colour " + primaryHex;
                _customStatus.Text = active
                    ? "Active: " + baseName + " base, " + mode + "."
                    : "Not applied yet. Choose Apply custom theme to use these colours.";
                _customStatus.ForeColor = active ? _palette.Accent : _palette.TextSecondary;
            }

            if (_customThemeFallbackNote is not null)
            {
                var suppressed = !isPro && savedCustom;
                _customThemeFallbackNote.Text = suppressed
                    ? "Saved Custom theme is a Pro feature. Showing " + fallbackName + " instead — your saved colours are kept and return when Pro is unlocked."
                    : string.Empty;
                _customThemeFallbackNote.Visible = suppressed;
            }
            _customThemeCard?.SetCustomPreview(ThemeCatalog.ResolveCustom(_settings));
        }
        finally
        {
            _syncingCustomControls = false;
        }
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
        if (StoreMode.IsPackaged)
        {
            // 0.52 Microsoft Store build: Check for updates asks the Store API whether a newer version is available,
            // in place; there is no GitHub check, in-app download or Restart to update flow. 0.53 adds the optional
            // quiet launch availability check (same setting/toggle as the direct build).
            _updateStatus.Text = StoreMode.UpdatesInitialStatus;
            _updateStatus.Tag = "muted";
            _checkUpdatesButton.Text = StoreMode.UpdatesButtonText;
        }
        AddAutoRow(updatesLayout, _updateStatus);
        AddUpdateStateControls(updatesLayout);
        _updatesNote = MakeLabel(StoreMode.IsPackaged ? StoreMode.UpdatesNote : "Updates are downloaded from GitHub Releases and verified before they run.", 9F, FontStyle.Regular, "muted");
        _updatesNote.MaximumSize = new Size(620, 0);
        AddAutoRow(updatesLayout, _updatesNote);
        AddWhatsNewControls(updatesLayout);
        page.Controls.Add(updates);
        RefreshWhatsNewUi();
        RelayoutUpdateCard();

        // 0.53: both builds have the automatic-check setting. Direct checks GitHub and can download/restart; the
        // Store build only asks whether a newer version exists, silently, and raises the Updates dot — it never
        // opens the Store window, downloads or restarts.
        var automatic = new CardPanel { Height = 196, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        var automaticLayout = NewCardLayout(automatic);
        AddCardTitle(automaticLayout, "Automatic checks", StoreMode.IsPackaged
            ? StoreMode.AutoCheckSubtitle
            : "Updates are handled inside the app — no popups or separate update windows.");
        _updateOnLaunchToggle.Checked = _settings.CheckForUpdatesOnLaunch;
        _updateOnLaunchToggle.CheckedChanged += OnCheckForUpdatesOnLaunchChanged;
        var autoRow = MakeSettingRow(
            StoreMode.IsPackaged ? StoreMode.AutoCheckToggleText : "Check for updates when this app opens",
            StoreMode.IsPackaged
                ? StoreMode.AutoCheckNote
                : "Checks on launch and downloads a verified update in the background. It installs when you exit, or via Restart to update in Updates. No popup; progress is shown in Updates.",
            _updateOnLaunchToggle);
        AddAutoRow(automaticLayout, autoRow);
        page.Controls.Add(automatic);
    }

    private void BuildSettingsPage()
    {
        var page = CreatePage("Settings");
        // 0.44: a jump bar before the first section keeps this longer Settings page easy to navigate. Each pill
        // animates the page to the section eyebrow recorded by AddSettingsSection (see MainForm.Sounds.cs).
        page.Controls.Add(BuildSettingsJumpCard());
        page.Controls.Add(AddSettingsSection(page, "shortcuts", "SHORTCUTS"));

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
        if (StoreMode.IsPackaged)
        {
            // 0.38: the Store build does not implement the StartupTask yet; no toggle and never a startup shortcut.
            _startWithWindowsToggle.Enabled = false;
            var startupNote = MakeLabel(StoreMode.StartupUnavailableNote, 9F, FontStyle.Regular, "muted");
            startupNote.AutoSize = true;
            startupNote.MaximumSize = new Size(620, 0);
            startupNote.Margin = new Padding(0, 10, 0, 4);
            rows.Controls.Add(startupNote, 0, 2);
        }
        else
        {
            rows.Controls.Add(MakeSettingRow("Start with Windows (runs minimized to the tray)", "Open this app automatically when you sign in.", _startWithWindowsToggle), 0, 2);
        }
        AddAutoRow(behaviorLayout, rows);

        var shortcut = new CardPanel { Height = 560, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        shortcut.AccessibleName = "Push-to-talk shortcut";
        var shortcutLayout = NewCardLayout(shortcut);
        AddCardTitle(shortcutLayout, "Push-to-talk shortcut", LegacyHexEngineMode
            ? "Choose the keys you hold to talk when Hands-free mode is off. Hex's own dictation shortcut is set separately below, so the two never share the same keys."
            : "Choose the keys you hold to talk when Hands-free mode is off. The built-in local speech engine records while you hold the keys and transcribes on this PC.");

        var chordRow = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 2, 0, 6), Padding = new Padding(0) };
        chordRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        chordRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        chordRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var chordText = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, RowCount = 2, Margin = new Padding(0), Padding = new Padding(0), Anchor = AnchorStyles.Left | AnchorStyles.Top };
        chordText.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        chordText.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        chordText.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var chordCaption = MakeLabel("Current shortcut", 8.75F, FontStyle.Regular, "muted");
        _pttChordLabel = MakeLabel(_pttChord.Display, 14F, FontStyle.Bold, "accent");
        _pttChordLabel.Margin = new Padding(0, 2, 0, 0);
        _pttChordLabel.AccessibleDescription = "The push-to-talk shortcut currently saved.";
        chordText.Controls.Add(chordCaption, 0, 0);
        chordText.Controls.Add(_pttChordLabel, 0, 1);
        var chordButtons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Anchor = AnchorStyles.Right | AnchorStyles.Top, Margin = new Padding(12, 10, 0, 0), Padding = new Padding(0) };
        chordButtons.Controls.Add(_pttChangeButton);
        chordButtons.Controls.Add(_pttResetButton);
        chordRow.Controls.Add(chordText, 0, 0);
        chordRow.Controls.Add(chordButtons, 1, 0);
        AddAutoRow(shortcutLayout, chordRow);

        _pttStatus = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, "muted");
        _pttStatus.AutoSize = true;
        _pttStatus.MaximumSize = new Size(620, 0);
        _pttStatus.Margin = new Padding(0, 8, 0, 2);
        _pttStatus.UseMnemonic = false;
        AddAutoRow(shortcutLayout, _pttStatus);

        _pttNote = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, "muted");
        _pttNote.AutoSize = true;
        _pttNote.MaximumSize = new Size(620, 0);
        _pttNote.Margin = new Padding(0, 0, 0, 0);
        _pttNote.UseMnemonic = false;
        AddAutoRow(shortcutLayout, _pttNote);

        if (LegacyHexEngineMode)
        {
            // Hex's own dictation shortcut is a separate control. It is never set to the same chord as push-to-talk.
            var hexHeading = MakeLabel("Hex dictation shortcut", 10.5F, FontStyle.Bold);
            hexHeading.Margin = new Padding(0, 14, 0, 2);
            AddAutoRow(shortcutLayout, hexHeading);
            var hexBody = MakeLabel("Hex's own shortcut for dictating directly in Hex. It must differ from push-to-talk; the shortcut guard still temporarily moves conflicting Hex shortcuts aside while the assistant runs and restores them when you stop.", 8.75F, FontStyle.Regular, "muted");
            hexBody.AutoSize = true;
            hexBody.MaximumSize = new Size(620, 0);
            hexBody.Margin = new Padding(0, 0, 0, 6);
            AddAutoRow(shortcutLayout, hexBody);

            var hexRow = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 2, 0, 4), Padding = new Padding(0) };
            hexRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            hexRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            hexRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var hexText = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, RowCount = 3, Margin = new Padding(0), Padding = new Padding(0), Anchor = AnchorStyles.Left | AnchorStyles.Top };
            hexText.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            for (var i = 0; i < 3; i++) hexText.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var hexCaption = MakeLabel("Current Hex shortcut", 8.75F, FontStyle.Regular, "muted");
            _hexDictationValue = MakeLabel("Reading Hex...", 13F, FontStyle.Bold, "accent");
            _hexDictationValue.Margin = new Padding(0, 1, 0, 0);
            _hexDictationValue.AccessibleDescription = "Hex's current dictation shortcut.";
            _hexDictationRaw = MakeLabel(string.Empty, 8.25F, FontStyle.Regular, "muted");
            _hexDictationRaw.AutoSize = true;
            _hexDictationRaw.MaximumSize = new Size(300, 0);
            _hexDictationRaw.Margin = new Padding(0, 1, 0, 0);
            hexText.Controls.Add(hexCaption, 0, 0);
            hexText.Controls.Add(_hexDictationValue, 0, 1);
            hexText.Controls.Add(_hexDictationRaw, 0, 2);
            var hexButtons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Anchor = AnchorStyles.Right | AnchorStyles.Top, Margin = new Padding(12, 10, 0, 0), Padding = new Padding(0) };
            hexButtons.Controls.Add(_hexDictationChangeButton);
            hexButtons.Controls.Add(_hexDictationDefaultButton);
            hexRow.Controls.Add(hexText, 0, 0);
            hexRow.Controls.Add(hexButtons, 1, 0);
            AddAutoRow(shortcutLayout, hexRow);

            _hexDictationStatus = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, "muted");
            _hexDictationStatus.AutoSize = true;
            _hexDictationStatus.MaximumSize = new Size(620, 0);
            _hexDictationStatus.Margin = new Padding(0, 6, 0, 2);
            _hexDictationStatus.UseMnemonic = false;
            AddAutoRow(shortcutLayout, _hexDictationStatus);

            _hexDictationNote = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, "muted");
            _hexDictationNote.AutoSize = true;
            _hexDictationNote.MaximumSize = new Size(620, 0);
            _hexDictationNote.Margin = new Padding(0, 0, 0, 0);
            _hexDictationNote.UseMnemonic = false;
            AddAutoRow(shortcutLayout, _hexDictationNote);
        }

        _pttChangeButton.Click += async (_, _) => await ChangePushToTalkShortcutAsync();
        _pttResetButton.Click += async (_, _) => await ResetPushToTalkShortcutAsync();
        if (LegacyHexEngineMode)
        {
            _hexDictationChangeButton.Click += async (_, _) => await ChangeHexDictationShortcutAsync();
            _hexDictationDefaultButton.Click += async (_, _) => await SetHexDictationDefaultAsync();
        }
        SetPushToTalkStatus(
            _pttChord.IsDefault ? "Using the default shortcut." : "Custom shortcut saved.",
            "muted");
        UpdatePushToTalkUi(_service.IsActive);
        page.Controls.Add(shortcut);

        // ----- listening & overlays (moved from Hands-free in 0.32): microphone incl. hear-yourself, silence grace,
        // floating bubble. They live here regardless of whether hands-free mode is on. -----
        page.Controls.Add(AddSettingsSection(page, "listening", "LISTENING"));
        // 0.46 Speech engine choice (Bundled local default vs Hex installed) before the Microphone card.
        page.Controls.Add(BuildSpeechEngineCard());
        page.Controls.Add(BuildMicrophoneCard());
        page.Controls.Add(BuildSilenceGraceCard());
        page.Controls.Add(BuildFloatingBubbleCard());
        page.Controls.Add(AddSettingsSection(page, "screenshots", "SCREENSHOTS"));
        page.Controls.Add(BuildScreenshotSettingsCard());
        page.Controls.Add(AddSettingsSection(page, "application", "APPLICATION"));
        page.Controls.Add(behavior);
        // 0.45: Pro activity-history choice (20 recent commands or Unlimited), inside APPLICATION.
        page.Controls.Add(BuildProHistorySettingsCard());

        // 0.44 App actions (beta), formerly "Smart local actions": default-off, on-device intent parser, allowlisted settings only.
        page.Controls.Add(MakeSettingsSectionLabel("APP ACTIONS"));
        page.Controls.Add(BuildSmartActionsCard());

        // 0.44: Sounds & notifications follows App actions; the App actions eyebrow itself is found at runtime
        // by RegisterLateSettingsAnchors (its label text is owned by the Smart actions work).
        page.Controls.Add(AddSettingsSection(page, "sounds", "SOUNDS & NOTIFICATIONS"));
        page.Controls.Add(BuildSoundsSettingsCard());
        page.Controls.Add(AddSettingsSection(page, "advanced", "ADVANCED"));

        var advanced = new CardPanel { Height = 214, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        var advancedLayout = NewCardLayout(advanced);
        AddCardTitle(advancedLayout, "Advanced", StoreMode.IsPackaged ? StoreMode.AdvancedStoreDescription : "Troubleshoot the assistant or remove it from this Windows account.");
        _advancedNote = MakeLabel(StoreMode.IsPackaged ? StoreMode.UninstallNote : "Uninstalling asks whether to also remove your settings, logs, and command mappings.", 9F, FontStyle.Regular, "muted");
        _advancedNote.AutoSize = false;
        _advancedNote.Height = StoreMode.IsPackaged ? 42 : 38;
        _advancedNote.Dock = DockStyle.Fill;
        _advancedNote.Margin = new Padding(0, 0, 0, 4);
        AddAutoRow(advancedLayout, _advancedNote);
        _openLogsButton.Click += (_, _) => OpenLogsFolder();
        _uninstallButton.Click += async (_, _) => await UninstallAsync();
        _uninstallButton.Visible = !StoreMode.IsPackaged;
        var advancedButtons = new List<Control> { _openLogsButton };
        if (!StoreMode.IsPackaged) advancedButtons.Add(_uninstallButton);
        AddAutoRow(advancedLayout, MakeButtonRow(advancedButtons.ToArray()));
        page.Controls.Add(advanced);

        // 0.44: a quiet Back to top link after the last section returns to the jump bar without a long scroll.
        var backRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0, 2, 0, 10), Padding = new Padding(0) };
        var backButton = new ModernButton { Text = "Back to top", Kind = ButtonKind.Link, Size = new Size(112, 32), Margin = new Padding(0), Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point), AccessibleName = "Back to top" };
        backButton.Click += (_, _) => JumpToSettingsSection("top");
        backRow.Controls.Add(backButton);
        page.Controls.Add(backRow);
        RegisterLateSettingsAnchors(page);
    }

    private string PushToTalkDisplay => _pttChord.Display;

    /// <summary>True only when the legacy Hex speech engine was explicitly selected (HEXVOICE_HEX_PATH / engine=hex).</summary>
    private static bool LegacyHexEngineMode => SpeechEnginePolicy.Resolve() == SpeechEngineMode.Hex;

    private string PushToTalkHoldHint => "Hold " + _pttChord.Display + " to talk.";

    private string PushToTalkHowBody
    {
        get
        {
            var together = _pttChord.KeyCount > 1 ? " together" : string.Empty;
            return "Hold " + _pttChord.Display + together + "." + Environment.NewLine + "Speak your command." + Environment.NewLine + "Release " + _pttChord.ReleaseSubject + " to send it.";
        }
    }

    private string BuildHistoryEmptyText() =>
        "No voice commands yet. Hold " + _pttChord.Display + " and speak, or use hands-free — what was heard and what happened will appear here.";

    /// <summary>Refreshes the shortcut card's chord, buttons and active-mode notes (edit controls are off while active).</summary>
    private void UpdatePushToTalkUi(bool active)
    {
        if (_pttChordLabel is null) return;
        var canEdit = !active && !_maintenanceBusy && !_shutdownStarted && !_pttShortcutBusy;
        _pttChordLabel.Text = _pttChord.Display;
        _pttChangeButton.Enabled = canEdit;
        _pttResetButton.Enabled = canEdit && !_pttChord.IsDefault;
        if (LegacyHexEngineMode)
        {
            _hexDictationChangeButton.Enabled = canEdit;
            _hexDictationDefaultButton.Enabled = canEdit;
        }
        if (_pttNote is not null)
        {
            _pttNote.Text = active
                ? "Stop the assistant to change the push-to-talk shortcut."
                : "Used in push-to-talk mode. Shortcut changes apply the next time you start the assistant.";
            _pttNote.Tag = active ? "warning" : "muted";
            _pttNote.ForeColor = active ? _palette.Warning : _palette.TextSecondary;
        }
        if (_hexDictationNote is not null)
        {
            var conflict = _hexDictationKnown && _hexDictationBinding is not null && _pttChord.ConflictsWithHexBinding(_hexDictationBinding);
            if (active)
            {
                _hexDictationNote.Text = "Stop the assistant to change Hex's dictation shortcut.";
                _hexDictationNote.Tag = "warning";
                _hexDictationNote.ForeColor = _palette.Warning;
            }
            else if (conflict)
            {
                _hexDictationNote.Text = "Hex's dictation shortcut conflicts with your push-to-talk shortcut. Change one of them so they never share the same keys.";
                _hexDictationNote.Tag = "warning";
                _hexDictationNote.ForeColor = _palette.Warning;
            }
            else
            {
                _hexDictationNote.Text = "Changes are written to Hex immediately. Hex and push-to-talk never share the same keys.";
                _hexDictationNote.Tag = "muted";
                _hexDictationNote.ForeColor = _palette.TextSecondary;
            }
        }
        var becameIdle = _lastPushToTalkActive && !active;
        _lastPushToTalkActive = active;
        if (becameIdle && _interfaceReady && _currentPageName == "Settings") _ = RefreshHexDictationAsync();
    }

    private void SetPushToTalkStatus(string text, string tag = "muted")
    {
        if (_pttStatus is null || IsDisposed) return;
        _pttStatus.Text = text;
        _pttStatus.Tag = tag;
        _pttStatus.ForeColor = StatusColor(tag);
        RelayoutCurrentPage();
    }

    private void SetHexDictationStatus(string text, string tag = "muted")
    {
        if (_hexDictationStatus is null || IsDisposed) return;
        _hexDictationStatus.Text = text;
        _hexDictationStatus.Tag = tag;
        _hexDictationStatus.ForeColor = StatusColor(tag);
        RelayoutCurrentPage();
    }

    private Color StatusColor(string tag) => tag switch
    {
        "success" => _palette.Success,
        "warning" => _palette.Warning,
        "danger" => _palette.Danger,
        "accent" => _palette.Accent,
        _ => _palette.TextSecondary,
    };

    /// <summary>Shows the last Hex dictation read (or "Hex unavailable" + the reason) and the conflict note.</summary>
    private void ApplyHexDictationDisplay()
    {
        if (_hexDictationValue is null || IsDisposed) return;
        if (!_hexDictationKnown)
        {
            _hexDictationValue.Text = "Hex unavailable";
            _hexDictationValue.Tag = "warning";
            _hexDictationValue.ForeColor = _palette.Warning;
            _hexDictationRaw.Text = string.IsNullOrWhiteSpace(_hexDictationError) ? "Could not read Hex's dictation shortcut." : _hexDictationError;
        }
        else
        {
            var conflict = _hexDictationBinding is not null && _pttChord.ConflictsWithHexBinding(_hexDictationBinding);
            _hexDictationValue.Text = HotkeyChord.DescribeHexBinding(_hexDictationBinding);
            _hexDictationValue.Tag = conflict ? "warning" : "accent";
            _hexDictationValue.ForeColor = conflict ? _palette.Warning : _palette.Accent;
            _hexDictationRaw.Text = "Hex setting: " + (_hexDictationBinding ?? "none");
        }
        // 0.51: this async completion can land immediately after the header mic chip focused the source combo;
        // keep that focus through the forced relayout (focus loss here was the intermittent Enter/Space failure).
        var comboHadFocus = _micSourceCombo.Focused;
        UpdatePushToTalkUi(_service.IsActive);
        RelayoutCurrentPage();
        if (comboHadFocus && !_micSourceCombo.Focused && !_micSourceCombo.IsDisposed && _micSourceCombo.CanFocus)
            _micSourceCombo.Focus();
    }

    /// <summary>Re-reads Hex's dictation_hotkey (coalesces concurrent reads; safe to fire from UI events).</summary>
    private async Task RefreshHexDictationAsync()
    {
        // The Hex dictation shortcut card only exists in the opt-in legacy Hex mode. Local mode never runs Hex CLI.
        if (!LegacyHexEngineMode) return;
        var pending = _hexDictationLoadTask;
        if (pending is { IsCompleted: false })
        {
            await pending;
            return;
        }
        var task = LoadHexDictationAsync();
        _hexDictationLoadTask = task;
        await task;
    }

    private async Task LoadHexDictationAsync()
    {
        string? binding = null;
        string? error = null;
        var known = false;
        try
        {
            var hex = HexCli.Locate();
            if (hex is null)
            {
                error = "Hex CLI was not found.";
            }
            else
            {
                binding = await HexShortcuts.ReadDictationBindingAsync(hex, CancellationToken.None);
                known = true;
            }
        }
        catch (Exception ex)
        {
            var detail = (ex.Message ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
            if (detail.Length > 160) detail = detail[..157] + "...";
            error = detail.Length == 0 ? "Could not read Hex's dictation shortcut." : detail;
            AppLog.Warn("HEX_DICTATION_READ_FAILED: " + detail);
        }
        if (IsDisposed) return;
        _hexDictationKnown = known;
        _hexDictationBinding = binding;
        _hexDictationError = error;
        if (known) AppLog.Info("HEX_DICTATION_READ: " + (binding ?? "none"));
        ApplyHexDictationDisplay();
    }

    private static string? PushToTalkConflictMessage(HotkeyChord chord, string? hexBinding)
    {
        if (string.IsNullOrWhiteSpace(hexBinding) || !chord.ConflictsWithHexBinding(hexBinding)) return null;
        return "That shortcut conflicts with Hex's current dictation shortcut (" + HotkeyChord.DescribeHexBinding(hexBinding) + "). Pick a different push-to-talk chord, or change Hex's dictation shortcut first.";
    }

    /// <summary>Candidate check for the push-to-talk capture dialog: never accept a chord that overlaps Hex's dictation.</summary>
    private Func<HotkeyChord, string?> BuildPushToTalkConflictCheck()
    {
        var hexBinding = _hexDictationKnown ? _hexDictationBinding : null;
        return chord => PushToTalkConflictMessage(chord, hexBinding);
    }

    private string? HexDictationConflictMessage(HotkeyChord chord)
    {
        var binding = chord.ToHexBinding();
        if (!_pttChord.ConflictsWithHexBinding(binding)) return null;
        return "That shortcut conflicts with your push-to-talk shortcut (" + _pttChord.Display + "). Pick a different Hex shortcut, or change the push-to-talk chord first.";
    }

    private static string HexDictationSuccessText(string hexBinding)
    {
        var display = HotkeyChord.DescribeHexBinding(hexBinding);
        return "Hex's dictation shortcut is now " + display + (string.Equals(display, hexBinding, StringComparison.OrdinalIgnoreCase) ? "." : " (" + hexBinding + ").");
    }

    /// <summary>
    /// 0.55: page switch with a safety net. A failure while preparing/showing a page (a Commands row/icon/paint
    /// problem, malformed data, anything non-fatal) is logged as PAGE_SWITCH_FAILED, the previous page (or Home) is
    /// restored and the window is kept visible - a transient failure must never make the app look closed. Returns
    /// false when the requested page could not be shown. Callers that don't care may ignore the result.
    /// </summary>
    private bool ShowPage(string pageName)
    {
        if (IsDisposed) return false;
        var previousPageName = _currentPageName;
        try
        {
            ShowPageCore(pageName);
            return true;
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            AppLog.Error("PAGE_SWITCH_FAILED: page=" + pageName + "; previous=" + previousPageName + "; swapped=" + _pageSwitchSwapped + "; " + UiResilience.Describe(ex));
            RecoverFromPageSwitchFailure(pageName, previousPageName, _pageSwitchSwapped);
            return false;
        }
    }

    /// <summary>Page switch, made atomic for the user: expensive data refreshes run first while the outgoing page is still on
    /// screen, then the incoming page is revealed in one composited, fully repainted turn (no skeleton/partial frame).</summary>
    private void ShowPageCore(string pageName)
    {
        _pageSwitchSwapped = false;
        var timing = UiTiming.Enabled ? Stopwatch.StartNew() : null;
        _layoutPasses = 0;
        _layoutMsTotal = 0;
        if (!_pages.TryGetValue(pageName, out var page))
        {
            pageName = "Home";
            page = _pages["Home"];
        }

        var alreadyShowing = page.Visible;
        var refreshCommands = false;
        var atomicSwap = false;
        try
        {
            _pageSwitchInProgress = true;
            try
            {
                // Phase 1 - prepare the incoming page while the outgoing page is still fully visible. The expensive
                // parts of a switch (the first System sensor capture is ~0.5-1.4 s; rebuilding command rows is
                // ~0.25 s) must not leave the page host half-erased or with placeholder-looking boxes on screen.
                switch (pageName)
                {
                    case "System":
                        // Reuse the snapshot captured while the loading view was up for the first System visit (so switching
                        // does not re-read every sensor/process synchronously); the 0.5 s timer started below refreshes it live.
                        // BuildSystemPage already primed the page with a fresh baseline/delta/delta sample (also behind the
                        // loading view in the normal path). Reuse it for the first paint; the live timer refreshes from there.
                        if (_systemPrewarmed) _systemPrewarmed = false;
                        else if (!_systemPrimed) PrimeSystemPage();
                        break;
                    case "Commands":
                        // Rebuilding every command row is the single most expensive part of opening this page.
                        // Do it only when applications.json changed since the list was last built (edits, restores
                        // and hand-edited/corrupt files all change the file stamp).
                        refreshCommands = CommandsSourceChanged();
                        if (refreshCommands) RefreshCommandsList();
                        break;
                    case "Snippets":
                        // 0.53: pick up snippets/notes added, edited or deleted by voice since the last visit.
                        RefreshSnippetsForPageOpen();
                        break;
                    case "Settings":
                        _ = EnsureMicrophoneLoadedAsync();
                        _ = RefreshHexDictationAsync();
                        RefreshScreenshotSettingsUi(); // 0.35: re-detect ShareX each time Settings opens
                        RefreshSoundsUi(); // 0.44: reset the Sounds card from saved state each time Settings opens
                        break;
                    case "Support":
                        RefreshSupportUi(); // 0.48: refresh the safe diagnostics snapshot; GitHub stats are NOT fetched here
                        break;
                }

                // Phase 2 - atomic swap: freeze redraw (WM_SETREDRAW) so the old page stays untouched until the new
                // page is laid out; EndAtomicPageSwitch does one synchronous whole-tree repaint and releases it.
                if (!alreadyShowing) BeginAtomicPageSwitch();
                atomicSwap = _pageSwitchComposited;
                if (!alreadyShowing)
                {
                    // From here on the old page may already be hidden, so a failure must restore a page explicitly.
                    _pageSwitchSwapped = true;
                    // Bring the incoming page to the front BEFORE showing it: that way its Dock=Fill bounds are
                    // worked out once, at the final (scrollbar-reserved) width, instead of a transient full-width
                    // layout followed by an immediate re-layout after BringToFront.
                    foreach (var candidate in _pages.Values) candidate.Visible = false;
                    page.BringToFront();
                    page.Visible = true;
                }
                _currentPageName = pageName;
                // 0.47: page navigation is observable (tray Commands/Settings, sidebar, starts) without logging content.
                AppLog.Info("PAGE_SHOW: page=" + pageName);
                UpdateSystemViewSelectorForPage(pageName == "System");

                switch (pageName)
                {
                    case "System":
                        _pageTitle.Text = "System";
                        _pageSubtitle.Text = "A live look at this PC.";
                        // The dashboard is prefilled at startup (and primed above if that was somehow skipped): cached
                        // readings and graph histories are already applied, so the page shows real data on its first
                        // frame. The 0.5 s timer (started below) refreshes from there; Refresh now forces all caches.
                        if (!_systemPrimed) PrimeSystemPage();
                        else UpdateSystemTimersCard();
                        // 0.51: Quick controls live at the top of System; read brightness/volume only AFTER PAGE_SHOW, when System is actually visible.
                        if (_interfaceReady && Visible && WindowState != FormWindowState.Minimized) RefreshQuickControlsUi();
                        break;
                    case "Hands-free":
                        _pageTitle.Text = "Hands-free";
                        _pageSubtitle.Text = "Wake-phrase commands with live captions.";
                        break;
                    case "Appearance":
                        _pageTitle.Text = "Appearance";
                        _pageSubtitle.Text = "Choose the look and feel of your assistant.";
                        break;
                    case "Commands":
                        _pageTitle.Text = "Commands";
                        _pageSubtitle.Text = "Manage phrases and what they open, right inside the app.";
                        break;
                    case "Snippets":
                        _pageTitle.Text = "Snippets & notes";
                        _pageSubtitle.Text = "Reusable text and quick notes, saved only on this PC.";
                        break;
                    case "Pro":
                        _pageTitle.Text = "Pro";
                        _pageSubtitle.Text = "Remove the free limits and unlock Routines, alerts and backups.";
                        RefreshProUi();
                        break;
                    case "Updates":
                        _pageTitle.Text = "Updates";
                        _pageSubtitle.Text = "Keep Hex Voice Assistant current.";
                        break;
                    case "Support":
                        _pageTitle.Text = "Support";
                        _pageSubtitle.Text = "Help, feedback and diagnostics.";
                        break;
                    case "Settings":
                        _pageTitle.Text = "Settings";
                        _pageSubtitle.Text = "Listening, shortcuts, startup behavior and advanced tools.";
                        break;
                    default:
                        _pageTitle.Text = "Home";
                        _pageSubtitle.Text = "Your assistant at a glance.";
                        break;
                }

                UpdateNavSelection(pageName);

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
            // Only the System page runs the live timer; showing any other page (or leaving System) stops it.
            SyncSystemTimer();
        }
        finally
        {
            if (atomicSwap) EndAtomicPageSwitch();
        }
        if (timing is not null)
        {
            UiTiming.Log("showpage page=" + pageName + " totalMs=" + timing.Elapsed.TotalMilliseconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " layouts=" + _layoutPasses + " layoutMs=" + _layoutMsTotal.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
        }
        if (UiTestMode.Quiet && IsHandleCreated) BeginInvoke(new Action(() => MaybeCaptureUiForTest("page-" + pageName.ToLowerInvariant())));
    }

    private void UpdateNavSelection(string pageName)
    {
        _navHome.Selected = pageName == "Home";
        _navSystem.Selected = pageName == "System";
        _navHandsFree.Selected = pageName == "Hands-free";
        _navAppearance.Selected = pageName == "Appearance";
        _navCommands.Selected = pageName == "Commands";
        _navSnippets.Selected = pageName == "Snippets";
        _navPro.Selected = pageName == "Pro";
        _navUpdates.Selected = pageName == "Updates";
        _navSupport.Selected = pageName == "Support";
        _navSettings.Selected = pageName == "Settings";
    }

    /// <summary>
    /// 0.55: called from ShowPage's catch. Puts a real page back on screen (previous page first, then Home), keeps the
    /// sidebar selection honest and - when a page switch was driven from a hidden/minimized window - verifies the main
    /// window is visible again. Never throws: the app must stay reachable even if recovery itself hits the same fault.
    /// </summary>
    private void RecoverFromPageSwitchFailure(string failedPage, string previousPage, bool swapped)
    {
        if (IsDisposed) return;
        if (_pageSwitchRecoveryInProgress)
        {
            // Recovery's own ShowPageCore failed too: do only the minimal, non-recursive safety net below.
            AppLog.Warn("PAGE_SWITCH_RECOVERY_SKIPPED: page=" + failedPage);
            EnsurePageHostHasVisiblePage(failedPage);
            return;
        }
        _pageSwitchRecoveryInProgress = true;
        try
        {
            // A prepare-phase failure never hid the old page, so there is nothing to switch back to. Once the swap
            // started, the failed page may be visible (partly set up): switch back to the previous page, else Home.
            if (swapped)
            {
                var availablePages = _pages.Where(kv => !kv.Value.IsDisposed).Select(kv => kv.Key).ToArray();
                var fallback = PageSwitchRecovery.ChooseFallback(swapped, failedPage, previousPage, availablePages);
                if (fallback is not null)
                {
                    try
                    {
                        AppLog.Info("PAGE_SWITCH_RECOVERY: page=" + fallback);
                        ShowPageCore(fallback);
                        AppLog.Info("PAGE_SWITCH_RECOVERED: page=" + fallback);
                    }
                    catch (Exception ex) when (UiResilience.IsNonFatal(ex))
                    {
                        AppLog.Error("PAGE_SWITCH_RECOVERY_FAILED: page=" + fallback + "; " + UiResilience.Describe(ex));
                    }
                }
            }
            EnsurePageHostHasVisiblePage(failedPage);
            try { UpdateNavSelection(_currentPageName); }
            catch (Exception ex) when (UiResilience.IsNonFatal(ex)) { AppLog.Warn("PAGE_SWITCH_RECOVERY_NAV_FAILED: " + UiResilience.Describe(ex)); }
            EnsureWindowVisibleAfterPageSwitchFailure(failedPage);
        }
        finally
        {
            _pageSwitchRecoveryInProgress = false;
        }
    }

    /// <summary>0.55 safety net: at least one page must be visible in the page host; falls back to Home (or the first
    /// usable page) when the failed switch left every page hidden.</summary>
    private void EnsurePageHostHasVisiblePage(string failedPage)
    {
        try
        {
            if (_pages.Values.Any(p => !p.IsDisposed && p.Visible))
            {
                var visible = _pages.FirstOrDefault(kv => !kv.Value.IsDisposed && kv.Value.Visible);
                if (visible.Key is not null && !string.Equals(_currentPageName, visible.Key, StringComparison.Ordinal))
                    _currentPageName = visible.Key;
                return;
            }
            string? fallbackName = null;
            if (_pages.TryGetValue("Home", out var home) && !home.IsDisposed) fallbackName = "Home";
            else fallbackName = _pages.Where(kv => !kv.Value.IsDisposed).Select(kv => kv.Key).FirstOrDefault();
            if (fallbackName is null) return;
            var fallback = _pages[fallbackName];
            foreach (var candidate in _pages.Values) if (!candidate.IsDisposed) candidate.Visible = false;
            fallback.Visible = true;
            _currentPageName = fallbackName;
            AppLog.Warn("PAGE_SWITCH_FALLBACK_SHOW: page=" + fallbackName + "; failed=" + failedPage);
            try { LayoutPageCore(fallback, force: true); }
            catch (Exception ex) when (UiResilience.IsNonFatal(ex)) { AppLog.Warn("PAGE_SWITCH_RECOVERY_LAYOUT_FAILED: " + UiResilience.Describe(ex)); }
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            AppLog.Error("PAGE_SWITCH_RECOVERY_PAGE_FAILED: " + UiResilience.Describe(ex));
        }
    }

    /// <summary>0.55: if a failed page switch left the main window hidden/minimized (e.g. a tray restore), bring it
    /// back through the verified ShowFromTray path so the app never ends up running with no visible way back.</summary>
    private void EnsureWindowVisibleAfterPageSwitchFailure(string failedPage)
    {
        if (IsDisposed || UiTestMode.Quiet) return;
        try
        {
            if (Visible && WindowState != FormWindowState.Minimized) return;
            AppLog.Warn("PAGE_SWITCH_VISIBILITY_RECOVERY: page=" + failedPage + "; visible=" + Visible + "; state=" + WindowState);
            ShowFromTray();
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            AppLog.Error("PAGE_SWITCH_VISIBILITY_RECOVERY_FAILED: " + UiResilience.Describe(ex));
        }
    }

    /// <summary>Enables WS_EX_COMPOSITED for an atomic page swap (ignored while the startup reveal's own composited
    /// style / loading view is active). Pair with <see cref="EndAtomicPageSwitch"/>.</summary>
    private void BeginAtomicPageSwitch()
    {
        if (_pageSwitchComposited || !IsHandleCreated) return;
        try
        {
            // Freeze redraw for the swap itself: the old page stays on screen untouched until the new page is laid out.
            StartupRevealNative.SendMessage(Handle, 0x000B /* WM_SETREDRAW */, IntPtr.Zero, IntPtr.Zero);
            _pageSwitchComposited = true;
        }
        catch { }
    }

    /// <summary>Paints the whole newly shown page tree synchronously under composition, then drops the temporary
    /// composited style so the user only ever sees the complete incoming page.</summary>
    private void EndAtomicPageSwitch()
    {
        if (!_pageSwitchComposited) return;
        _pageSwitchComposited = false;
        try
        {
            // Repaint the whole new page tree synchronously in this UI turn (one WM_PAINT cycle for every child), then
            // release the redraw freeze - the first frame the user sees is the complete incoming page.
            Invalidate(true);
            foreach (Control child in Controls) child.Invalidate(true);
            StartupRevealNative.SendMessage(Handle, 0x000B, new IntPtr(1), IntPtr.Zero);
            StartupRevealNative.RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero,
                0x0001 | 0x0004 | 0x0080 | 0x0100 | 0x0400); // INVALIDATE | ERASE | ALLCHILDREN | UPDATENOW | FRAME
            Update();
        }
        catch { }
    }

    /// <summary>Test-only: render the window off-screen to PNGs when HEXVOICE_E2E_SHOT_DIR is set (no desktop capture needed).</summary>
    private void MaybeCaptureUiForTest(string name)
    {
        var directory = Environment.GetEnvironmentVariable("HEXVOICE_E2E_SHOT_DIR");
        if (string.IsNullOrWhiteSpace(directory) || IsDisposed || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
        ModernScrollPage? scrollPage = null;
        var restoreOffset = 0;
        var scrolled = false;
        try
        {
            // Test-only seam (HEXVOICE_E2E_SHOT_SCROLL=<px>|end): scroll the current page before the DrawToBitmap
            // capture so harnesses can review lower sections (e.g. the Storage rows) too; restored right after.
            var scrollSpec = Environment.GetEnvironmentVariable("HEXVOICE_E2E_SHOT_SCROLL");
            if (!string.IsNullOrWhiteSpace(scrollSpec) && _pages.TryGetValue(_currentPageName, out scrollPage) && scrollPage.Visible && scrollPage.ContentHeight > scrollPage.ClientSize.Height)
            {
                var maxScroll = Math.Max(0, scrollPage.ContentHeight - scrollPage.ClientSize.Height);
                var offset = -1;
                if (string.Equals(scrollSpec, "end", StringComparison.OrdinalIgnoreCase)) offset = maxScroll;
                else if (int.TryParse(scrollSpec, out var px)) offset = Math.Clamp(px, 0, maxScroll);
                if (offset > 0)
                {
                    restoreOffset = scrollPage.ScrollOffset;
                    scrollPage.SetScrollOffset(offset);
                    _pageScrollBar.SetValue(scrollPage.ScrollOffset);
                    scrollPage.Refresh();
                    scrolled = true;
                }
            }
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
        finally
        {
            if (scrolled && scrollPage is not null)
            {
                try
                {
                    scrollPage.SetScrollOffset(restoreOffset);
                    _pageScrollBar.SetValue(scrollPage.ScrollOffset);
                    scrollPage.Refresh();
                }
                catch { }
            }
        }
    }

    private void SelectTheme(string themeName)
    {
        var normalized = ThemeCatalog.NormalizeName(themeName);
        // 0.46: Custom is Pro-only. Keep the saved Theme untouched and take a free user to the Pro page upsell.
        if (!ThemeCatalog.IsThemeAvailable(normalized, ProEntitlement.IsPro))
        {
            AppLog.Info(ProFeaturePolicy.CustomThemeGateLog);
            ShowPage("Pro");
            return;
        }
        _settings.Theme = normalized;
        SaveSettings();
        ApplyTheme();
    }

    /// <summary>Caption under the Appearance gallery; names the built-in fallback while a saved Custom choice is locked.</summary>
    private string CurrentThemeCaption()
    {
        var isPro = ProEntitlement.IsPro;
        var effective = ThemeCatalog.EffectiveThemeName(_settings, isPro);
        var savedCustom = IsCustomTheme;
        return !isPro && savedCustom
            ? "Current theme: " + effective + " (saved Custom is a Pro feature — showing the built-in fallback)"
            : "Current theme: " + effective;
    }

    private void UpdateThemeSelection()
    {
        var isPro = ProEntitlement.IsPro;
        foreach (var card in _themeCards)
            card.IsSelected = string.Equals(card.ThemeName, _settings.Theme, StringComparison.OrdinalIgnoreCase)
                              && ThemeCatalog.IsThemeAvailable(card.ThemeName, isPro);
        _customThemeCard?.SetLocked(!isPro);
        if (_currentThemeLabel is not null) _currentThemeLabel.Text = CurrentThemeCaption();
    }

    /// <summary>
    /// 0.46: called from OnProEntitlementChanged (startup licence refresh, redeem, purchase, lapse). Re-applies the theme
    /// only when the effective palette or the Pro lock state changed; a saved Custom theme becomes active again as soon
    /// as Pro is unlocked and falls back to its built-in base if Pro lapses (saved values stay untouched).
    /// </summary>
    private void RefreshThemeEntitlement()
    {
        if (IsDisposed || _currentThemeLabel is null) return;
        var isPro = ProEntitlement.IsPro;
        var effective = ThemeCatalog.EffectiveThemeName(_settings, isPro);
        if (!string.Equals(effective, _appliedEffectiveTheme, StringComparison.OrdinalIgnoreCase) || _appliedThemeIsPro != isPro)
            ApplyTheme();
        else
        {
            UpdateThemeSelection();
            UpdateCustomControls();
        }
        if (_interfaceReady) RelayoutCurrentPage();
    }

    private void ApplyTheme()
    {
        var isPro = ProEntitlement.IsPro;
        _palette = ThemeCatalog.ResolveForTier(_settings, isPro);
        _appliedEffectiveTheme = ThemeCatalog.EffectiveThemeName(_settings, isPro);
        _appliedThemeIsPro = isPro;
        BackColor = _palette.WindowBackground;
        ForeColor = _palette.TextPrimary;
        ApplyTrayMenuTheme();
        ApplyThemeToControl(this, _palette);
        UpdateThemeSelection();
        UpdateCustomControls();
        UpdateStatusColor();
        if (_whatsNewPanel is not null && _whatsNewEntries.Count > 0 && _whatsNewExpanded) RebuildWhatsNewPanel();
        RelayoutUpdateCard();
        RefreshHandsFreeUi();
        RefreshSoundsUi();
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
        // 0.47: custom WhatPulse-style themed flyout instead of the native ContextMenuStrip. The same events are
        // raised as before (open/start/stop/commands/settings/update/exit) plus footer gear/refresh/close; the action
        // handler closes the flyout first and defers restore/show so the closing popup cannot hide the main window.
        _trayFlyout = new TrayFlyout(_palette, _brandImage, BuildTrayFlyoutState());
        _trayFlyout.ActionRequested += OnTrayFlyoutActionRequested;
        _trayFlyout.BrightnessValueChanged += OnTrayBrightnessSliderChanged;
        _trayFlyout.VolumeValueChanged += OnTrayVolumeSliderChanged;
        _trayFlyout.AllDisplaysChanged += OnTrayAllDisplaysChanged;
        _trayFlyout.MuteToggleRequested += OnTrayMuteToggleRequested;
        _trayFlyout.KeepAwakeToggleRequested += OnTrayKeepAwakeToggleRequested;
        _trayFlyout.SetKeepAwakeState(KeepAwakeService.IsEnabled);
        // 0.56: All displays is shared with the System Quick controls toggle (the tray reads it on open as well).
        _trayFlyout.SetAllDisplaysState(_quickAllDisplaysToggle.Checked);
        _trayFlyout.Hidden += () => _trayFlyoutHiddenAt = Environment.TickCount64;

        _tray = new NotifyIcon
        {
            Text = AppInfo.Name,
            Icon = _appIcon ?? SystemIcons.Application,
            // Quiet tests must not add a notification-area icon to the user's desktop.
            Visible = !UiTestMode.Quiet,
        };
        // Left or right click opens the flyout; double-click still restores the main window (preserved tray semantics).
        _tray.MouseUp += OnTrayIconMouseUp;
        _tray.DoubleClick += OnTrayIconDoubleClick;
    }

    private void ApplyTrayMenuTheme()
    {
        _trayFlyout?.ApplyTheme(_palette);
    }

    /// <summary>Snapshot for the flyout: assistant state, mode, edition, recent command count and tray-action state.</summary>
    private TrayFlyoutState BuildTrayFlyoutState()
    {
        var state = _currentState;
        var statusWord = state switch
        {
            AssistantState.Starting => "Starting",
            AssistantState.Listening => "Listening",
            AssistantState.Recording => "Recording",
            AssistantState.Transcribing => "Transcribing",
            AssistantState.Processing => "Processing",
            AssistantState.Stopping => "Stopping",
            AssistantState.Error => "Error",
            _ => "Stopped",
        };
        var tone = state switch
        {
            AssistantState.Listening or AssistantState.Recording => TrayStatusTone.Success,
            AssistantState.Starting or AssistantState.Transcribing or AssistantState.Processing or AssistantState.Stopping => TrayStatusTone.Accent,
            AssistantState.Error => TrayStatusTone.Danger,
            _ => TrayStatusTone.Neutral,
        };
        var mode = HandsFreeSettings.IsOpenMic(_settings) ? "Hands-free" : "Push-to-talk";
        var edition = ProEntitlement.IsPro ? "Pro" : "Free";
        var commands = _commandHistory.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return new TrayFlyoutState(statusWord, tone, statusWord, mode, edition, commands,
            _trayCanStart, _trayCanStop, _trayUpdateText, _trayCanCheckUpdates, "v" + AppInfo.VersionText);
    }

    private void RefreshTrayFlyoutIfOpen()
    {
        if (_trayFlyout is null || _trayFlyout.IsDisposed || !_trayFlyout.Visible) return;
        _trayFlyout.UpdateState(BuildTrayFlyoutState());
    }

    /// <summary>Footer refresh: re-read state and update the open flyout without closing it (logged as TRAY_ACTION).</summary>
    private void RefreshTrayFlyoutState()
    {
        RefreshTrayFlyoutIfOpen();
        if (_trayFlyout is { Visible: true, IsDisposed: false }) BeginTrayBrightnessRead();
        if (_trayFlyout is { Visible: true, IsDisposed: false }) BeginTrayVolumeRead();
        AppLog.Info("TRAY_ACTION: action=refresh; page=" + _currentPageName + "; visible=" + Visible);
    }

    /// <summary>Shows the flyout for the test hooks: off-screen in quiet mode, beside the main window in interactive mode.</summary>
    private void ShowTrayFlyoutForPreview()
    {
        if (IsDisposed || _shutdownStarted || _trayFlyout is null || _trayFlyout.IsDisposed) return;
        _trayFlyout.UpdateState(BuildTrayFlyoutState());
        BeginTrayBrightnessRead();
        BeginTrayVolumeRead();
        _trayFlyout.SetKeepAwakeState(KeepAwakeService.IsEnabled);
        if (UiTestMode.Quiet)
        {
            // Quiet harnesses run off-screen: keep the flyout off-screen too (visible to Win32/UIA, never to the user).
            _trayFlyout.ShowAt(new Point(-3900, 80));
        }
        else
        {
            var area = Screen.FromControl(this)?.WorkingArea ?? Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
            var x = Math.Min(area.Right - _trayFlyout.Width - 20, Math.Max(area.Left + 20, Right + 12));
            var y = Math.Min(area.Bottom - _trayFlyout.Height - 20, Math.Max(area.Top + 20, Top + 70));
            _trayFlyout.ShowAt(new Point(x, y));
        }
        AppLog.Info("TRAY_ACTION: action=show; source=preview");
        MaybeCaptureTrayFlyoutForTest();
    }

    /// <summary>Test-only preview hook: HEXVOICE_E2E_SHOW_TRAY_MENU=1 opens the flyout (quiet harnesses keep it off-screen).</summary>
    private void PreviewTrayMenuForTestIfRequested()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_E2E_SHOW_TRAY_MENU"), "1", StringComparison.Ordinal)) return;
        if (_trayFlyout is null || IsDisposed) return;
        BeginInvoke(new Action(ShowTrayFlyoutForPreview));
    }

    private void MaybeCaptureTrayFlyoutForTest()
    {
        var directory = Environment.GetEnvironmentVariable("HEXVOICE_E2E_SHOT_DIR");
        if (string.IsNullOrWhiteSpace(directory) || _trayFlyout is null || _trayFlyout.IsDisposed) return;
        BeginInvoke(new Action(() =>
        {
            if (IsDisposed || _trayFlyout is null || _trayFlyout.IsDisposed) return;
            try
            {
                Directory.CreateDirectory(directory);
                _trayFlyout.Refresh();
                using var bitmap = new Bitmap(_trayFlyout.ClientSize.Width, _trayFlyout.ClientSize.Height);
                _trayFlyout.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
                bitmap.Save(Path.Combine(directory, "tray-flyout.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            catch (Exception ex) { AppLog.Warn("E2E_TRAY_SHOT_FAILED: " + ex.Message); }
        }));
    }

    private void OnTrayIconMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left && e.Button != MouseButtons.Right) return;
        if (IsDisposed || _shutdownStarted || _exitRequested) return;
        if (_trayFlyout is { Visible: true })
        {
            _trayFlyout.HideFlyout();
            return;
        }
        // Clicking the tray icon dismisses an open flyout via Deactivate first; don't immediately reopen it.
        if (Environment.TickCount64 - _trayFlyoutHiddenAt < 350) return;
        ShowTrayFlyoutAtCursor("tray-click");
    }

    private void OnTrayIconDoubleClick(object? sender, EventArgs e)
    {
        if (IsDisposed || _shutdownStarted || _exitRequested) return;
        _trayFlyout?.HideFlyout();
        AppLog.Info("TRAY_ACTION: action=open; source=double-click");
        // 0.55: same settled, verified restore as the flyout Open action (deferred until any closing flyout is gone).
        DeferTrayAction("open", () => RestoreTrayWindowAndPage("open", null));
    }

    /// <summary>Anchors the flyout above/left of the tray icon/cursor, clamped to the working area of that screen.</summary>
    private void ShowTrayFlyoutAtCursor(string source)
    {
        if (IsDisposed || _shutdownStarted || _trayFlyout is null || _trayFlyout.IsDisposed) return;
        _trayFlyout.UpdateState(BuildTrayFlyoutState());
        BeginTrayBrightnessRead();
        BeginTrayVolumeRead();
        _trayFlyout.SetKeepAwakeState(KeepAwakeService.IsEnabled);
        var cursor = Cursor.Position;
        var area = Screen.FromPoint(cursor).WorkingArea;
        var x = Math.Clamp(cursor.X - _trayFlyout.Width, area.Left + 8, Math.Max(area.Left + 8, area.Right - _trayFlyout.Width - 8));
        var y = Math.Clamp(cursor.Y - _trayFlyout.Height - 8, area.Top + 8, Math.Max(area.Top + 8, area.Bottom - _trayFlyout.Height - 8));
        _trayFlyout.ShowAt(new Point(x, y));
        AppLog.Info("TRAY_ACTION: action=show; source=" + source);
    }

    private void HideTrayFlyout()
    {
        if (_trayFlyout is { IsDisposed: false, Visible: true }) _trayFlyout.HideFlyout();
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
