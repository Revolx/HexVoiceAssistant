using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Paints the startup loading look (brand icon, title, "Getting things ready..." caption and the indeterminate accent
/// bar) into an arbitrary surface. Shared by the in-window <see cref="LoadingView"/> and the independent
/// <see cref="LoadingSplash"/> window so both surfaces are pixel-identical and theme-aware.
/// </summary>
internal static class LoadingCanvas
{
    public static void Paint(Graphics g, Size clientSize, float dpi, ThemePalette palette, Image? icon, double seconds, Font titleFont, Font subtitleFont)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var background = new SolidBrush(palette.WindowBackground)) g.FillRectangle(background, new Rectangle(Point.Empty, clientSize));
        var s = Math.Max(1f, dpi / 96f);
        var centerX = clientSize.Width / 2f;
        var centerY = clientSize.Height / 2f;
        var iconSize = 76f * s;
        var iconTop = centerY - (150f * s);
        if (icon is not null)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(icon, new RectangleF(centerX - (iconSize / 2f), iconTop, iconSize, iconSize));
        }
        var titleRect = new RectangleF(0, iconTop + iconSize + (22f * s), clientSize.Width, 34f * s);
        TextRenderer.DrawText(g, AppInfo.Name, titleFont, Rectangle.Round(titleRect), palette.TextPrimary,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        var dots = (int)(seconds * 2.4) % 4;
        var subtitle = "Getting things ready" + new string('.', dots);
        var subtitleRect = new RectangleF(0, iconTop + iconSize + (58f * s), clientSize.Width, 24f * s);
        TextRenderer.DrawText(g, subtitle, subtitleFont, Rectangle.Round(subtitleRect), palette.TextSecondary,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        // Slim indeterminate bar under the caption.
        var barWidth = Math.Min(260f * s, Math.Max(140f * s, clientSize.Width * 0.28f));
        var barHeight = 4f * s;
        var bar = new RectangleF(centerX - (barWidth / 2f), subtitleRect.Bottom + (18f * s), barWidth, barHeight);
        using (var trackBrush = new SolidBrush(UiDrawing.Blend(palette.WindowBackground, palette.TextSecondary, 0.18f)))
        using (var trackPath = UiDrawing.RoundedRect(bar, barHeight / 2f))
            g.FillPath(trackBrush, trackPath);
        var segmentWidth = barWidth * 0.34f;
        var phase = (float)((seconds * 0.7) % 1.0);
        var segmentX = bar.X + ((bar.Width - segmentWidth) * phase);
        var segment = new RectangleF(segmentX, bar.Y, segmentWidth, bar.Height);
        using (var segmentBrush = new SolidBrush(palette.Accent))
        using (var segmentPath = UiDrawing.RoundedRect(segment, barHeight / 2f))
            g.FillPath(segmentBrush, segmentPath);
    }
}

/// <summary>
/// Independent, click-through loading animation used for a normal startup. The workspace is built on the main UI
/// thread, which then cannot pump its own animation timer while a page is measured or the System snapshot is primed;
/// this borderless, never-activated window is painted by its own STA thread, positioned exactly over the main
/// window's client area, and closed after <see cref="MainForm.RevealBuiltInterface"/> has painted the real workspace.
/// The in-window <see cref="LoadingView"/> stays present underneath as the accessible loading element and as the
/// fallback animation if the splash cannot start. The look is shared through <see cref="LoadingCanvas"/> so the splash
/// is indistinguishable from the in-window view.
/// </summary>
internal sealed class LoadingSplash
{
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _shown = new(false);
    private readonly Rectangle _bounds;
    private readonly ThemePalette _palette;
    private readonly IntPtr _ownerHandle;
    private volatile bool _stop;
    private volatile bool _ready;
    private LoadingSplashForm? _form;

    private LoadingSplash(Rectangle bounds, ThemePalette palette, IntPtr ownerHandle)
    {
        _bounds = bounds;
        _palette = palette;
        _ownerHandle = ownerHandle;
        _thread = new Thread(Run) { IsBackground = true, Name = "HexLoadingSplash" };
        _thread.SetApartmentState(ApartmentState.STA);
    }

    /// <summary>Starts the splash thread and waits (briefly) for its window to be on screen; null means fall back to the in-window view.</summary>
    public static LoadingSplash? TryStart(Rectangle bounds, ThemePalette palette, IntPtr ownerHandle)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return null;
        try
        {
            var splash = new LoadingSplash(bounds, palette, ownerHandle);
            splash._thread.Start();
            if (splash._shown.Wait(3000) && splash._ready) return splash;
            splash._stop = true;
            try { splash._form?.BeginInvoke(new Action(() => { try { splash._form?.Close(); } catch { } })); } catch { }
            AppLog.Warn("LOADING_SPLASH_NOT_READY");
            return null;
        }
        catch (Exception ex)
        {
            AppLog.Warn("LOADING_SPLASH_FAILED: " + ex.Message);
            return null;
        }
    }

    private void Run()
    {
        try
        {
            var form = new LoadingSplashForm(_bounds, _palette, _ownerHandle, () => _stop, OnReady);
            _form = form;
            Application.Run(form);
        }
        catch (Exception ex)
        {
            AppLog.Warn("LOADING_SPLASH_FAILED: " + ex.Message);
            _shown.Set();
        }
    }

    private void OnReady()
    {
        _ready = true;
        _shown.Set();
    }

    /// <summary>Closes the splash window on its own thread and waits for that thread to finish (it also logs the cadence summary).</summary>
    public void Stop()
    {
        _stop = true;
        var form = _form;
        if (form is not null)
        {
            try { form.BeginInvoke(new Action(() => { try { form.Close(); } catch { } })); } catch { }
        }
        try { _thread.Join(2500); } catch { }
    }

    /// <summary>Borderless overlay: never activates (WS_EX_NOACTIVATE + ShowWithoutActivation) and has no taskbar/Alt-Tab slot.</summary>
    private sealed class LoadingSplashForm : Form
    {
        private readonly System.Windows.Forms.Timer _timer = new() { Interval = 33 };
        private readonly Stopwatch _clock = new();
        private readonly ThemePalette _palette;
        private readonly IntPtr _ownerHandle;
        private readonly Func<bool> _abandoned;
        private readonly Action _onReady;
        private readonly Image? _icon;
        private readonly Font _titleFont = new("Segoe UI", 18F, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _subtitleFont = new("Segoe UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
        private readonly List<double> _tickGapsMs = new();
        private readonly List<double> _paintGapsMs = new();
        private double _firstTickMs = -1;
        private double _lastTickMs = -1;
        private double _firstPaintMs = -1;
        private double _lastPaintMs = -1;
        private int _tickCount;
        private int _paintCount;

        public LoadingSplashForm(Rectangle bounds, ThemePalette palette, IntPtr ownerHandle, Func<bool> abandoned, Action onReady)
        {
            _palette = palette;
            _ownerHandle = ownerHandle;
            _abandoned = abandoned;
            _onReady = onReady;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            ShowIcon = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Bounds = bounds;
            BackColor = palette.WindowBackground;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Text = "Loading Hex Voice Assistant";
            AccessibleName = "Hex Voice Assistant loading animation";
            AccessibleRole = AccessibleRole.Indicator;
            _icon = LoadBrandIcon();
            _timer.Tick += (_, _) =>
            {
                var now = _clock.Elapsed.TotalMilliseconds;
                _tickCount++;
                if (_firstTickMs < 0) _firstTickMs = now;
                if (_lastTickMs >= 0) _tickGapsMs.Add(now - _lastTickMs);
                _lastTickMs = now;
                Invalidate();
            };
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000080; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW: never steals focus, no taskbar/Alt-Tab entry
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_ownerHandle == IntPtr.Zero) return;
            try { SetWindowLongPtr(Handle, -8 /* GWL_HWNDPARENT */, _ownerHandle); } catch { }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // WinForms gives a ShowInTaskbar=false form a hidden parking-window owner while showing it, which would
            // let the main window cover the splash when it is activated. Re-point the owner at the main window now
            // that both handles exist so the splash stays above the main window (and hides with it when minimised).
            if (_ownerHandle != IntPtr.Zero)
            {
                try { SetWindowLongPtr(Handle, -8 /* GWL_HWNDPARENT */, _ownerHandle); } catch { }
            }
            if (_abandoned())
            {
                BeginInvoke(new Action(() => { try { Close(); } catch { } }));
                return;
            }
            _clock.Restart();
            _timer.Start();
            Update();
            SaveSplashShotForTest();
            _onReady();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            LoadingCanvas.Paint(e.Graphics, ClientSize, DeviceDpi, _palette, _icon, _clock.Elapsed.TotalSeconds, _titleFont, _subtitleFont);
            var now = _clock.Elapsed.TotalMilliseconds;
            _paintCount++;
            if (_firstPaintMs < 0) _firstPaintMs = now;
            if (_lastPaintMs >= 0) _paintGapsMs.Add(now - _lastPaintMs);
            _lastPaintMs = now;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _timer.Stop();
            if (UiTiming.Enabled) LogCadence();
            base.OnFormClosed(e);
        }

        /// <summary>Test-only: with HEXVOICE_E2E_SHOT_DIR set, render the splash itself to loading-splash.png from its own thread (no desktop capture).</summary>
        private void SaveSplashShotForTest()
        {
            var directory = Environment.GetEnvironmentVariable("HEXVOICE_E2E_SHOT_DIR");
            if (string.IsNullOrWhiteSpace(directory) || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            try
            {
                Directory.CreateDirectory(directory);
                using var bitmap = new Bitmap(ClientSize.Width, ClientSize.Height);
                DrawToBitmap(bitmap, new Rectangle(Point.Empty, ClientSize));
                bitmap.Save(Path.Combine(directory, "loading-splash.png"), ImageFormat.Png);
            }
            catch
            {
                // The screenshot is a test aid only.
            }
        }

        private void LogCadence()
        {
            var removedMs = _clock.Elapsed.TotalMilliseconds;
            var tickGaps = new List<double>(_tickGapsMs);
            if (_lastTickMs >= 0) tickGaps.Add(Math.Max(0, removedMs - _lastTickMs));
            tickGaps.Sort();
            var maxTickGap = tickGaps.Count > 0 ? tickGaps[tickGaps.Count - 1] : 0;
            var p95 = tickGaps.Count > 0 ? tickGaps[Math.Min(tickGaps.Count - 1, (int)Math.Ceiling(tickGaps.Count * 0.95) - 1)] : 0;
            double mean = 0;
            var over50 = 0;
            var over100 = 0;
            foreach (var gap in tickGaps)
            {
                mean += gap;
                if (gap > 50) over50++;
                if (gap > 100) over100++;
            }
            if (tickGaps.Count > 0) mean /= tickGaps.Count;
            var paintGaps = new List<double>(_paintGapsMs);
            if (_lastPaintMs >= 0) paintGaps.Add(Math.Max(0, removedMs - _lastPaintMs));
            var maxPaintGap = 0.0;
            foreach (var gap in paintGaps) if (gap > maxPaintGap) maxPaintGap = gap;
            UiTiming.Log(string.Format(CultureInfo.InvariantCulture,
                "loading-splash ticks={0} paints={1} firstTickMs={2:F1} lastTickMs={3:F1} removedMs={4:F1} tickMaxGapMs={5:F1} tickP95GapMs={6:F1} tickMeanGapMs={7:F1} tickOver50={8} tickOver100={9} paintMaxGapMs={10:F1}",
                _tickCount, _paintCount, _firstTickMs < 0 ? 0 : _firstTickMs, _lastTickMs < 0 ? 0 : _lastTickMs, removedMs, maxTickGap, p95, mean, over50, over100, maxPaintGap));
        }

        private static Image? LoadBrandIcon()
        {
            try
            {
                using var stream = typeof(LoadingSplash).Assembly.GetManifestResourceStream("HexVoiceAssistant.Assets.icon.png");
                if (stream is null) return null;
                using var source = Image.FromStream(stream);
                return new Bitmap(source);
            }
            catch
            {
                return null;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                _titleFont.Dispose();
                _subtitleFont.Dispose();
                _icon?.Dispose();
            }
            base.Dispose(disposing);
        }

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
    }
}
