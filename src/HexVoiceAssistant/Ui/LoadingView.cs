using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Themed startup view painted immediately when the main window appears, while the rest of the workspace is built.
/// It replaces the half-painted first frame (unthemed text boxes and scrollbars) with a calm brand screen.
/// </summary>
internal sealed class LoadingView : Control, IThemedControl
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 33 };
    private readonly Stopwatch _clock = new();
    private readonly List<double> _paintGapsMs = new();
    private double _firstPaintMs = -1;
    private double _lastPaintMs = -1;
    private int _paintCount;
    private int _tickCount;
    private readonly List<double> _tickGapsMs = new();
    private double _firstTickMs = -1;
    private double _lastTickMs = -1;
    private readonly Image? _icon;
    private readonly Font _titleFont = new("Segoe UI", 18F, FontStyle.Bold, GraphicsUnit.Point);
    private readonly Font _subtitleFont = new("Segoe UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
    private ThemePalette _palette = ThemeCatalog.Resolve("Dark", true);

    public LoadingView(Image? icon)
    {
        _icon = icon;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Fill;
        TabStop = false;
        Text = "Loading Hex Voice Assistant";
        AccessibleName = "Loading Hex Voice Assistant";
        AccessibleRole = AccessibleRole.Indicator;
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

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        BackColor = palette.WindowBackground;
        Invalidate();
    }

    public void StartAnimation()
    {
        _clock.Restart();
        _timer.Start();
    }

    /// <summary>
    /// Stops the cadence and, when UI timing is enabled, emits one summary line describing the real painted frame
    /// cadence of the loading view (including the tail gap up to the moment it was removed, which is where a blocked
    /// UI thread during startup shows up).
    /// </summary>
    public void StopAnimation()
    {
        _timer.Stop();
        if (!UiTiming.Enabled) return;
        var removedMs = _clock.Elapsed.TotalMilliseconds;
        // Ticks are what schedule the animation frames (Invalidate) and they keep firing in quiet off-screen runs
        // where the window manager does not deliver WM_PAINT; measure their cadence and include the tail gap up to
        // the moment the loading view was removed, which is where a UI thread blocked by startup shows up.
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
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        UiTiming.Log(string.Format(inv,
            "loading-view-frames ticks={0} paints={1} firstTickMs={2:F1} lastTickMs={3:F1} removedMs={4:F1} tickMaxGapMs={5:F1} tickP95GapMs={6:F1} tickMeanGapMs={7:F1} tickOver50={8} tickOver100={9} paintMaxGapMs={10:F1}",
            _tickCount, _paintCount, _firstTickMs < 0 ? 0 : _firstTickMs, _lastTickMs < 0 ? 0 : _lastTickMs, removedMs, maxTickGap, p95, mean, over50, over100, maxPaintGap));
    }

    private void RecordFrame()
    {
        var now = _clock.Elapsed.TotalMilliseconds;
        _paintCount++;
        if (_firstPaintMs < 0) _firstPaintMs = now;
        if (_lastPaintMs >= 0)
        {
            var gap = now - _lastPaintMs;
            _paintGapsMs.Add(gap);
        }
        _lastPaintMs = now;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        LoadingCanvas.Paint(e.Graphics, ClientSize, DeviceDpi, _palette, _icon, _clock.Elapsed.TotalSeconds, _titleFont, _subtitleFont);
        RecordFrame();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _titleFont.Dispose();
            _subtitleFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
