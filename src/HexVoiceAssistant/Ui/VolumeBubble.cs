using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Compact, click-through, always-on-top listening wave bar shown while voice detection/capture is active when
/// the "Compact volume bubble" option is on. It replaces the larger status/live-caption bubble with a slim
/// 126×30 dotted waveform and contains no text. The wave mirrors the incoming audio envelope: real Hex local API
/// levels in hands-free, real app-side RMS levels for push-to-talk (the Hex CLI exposes none), and a gentle
/// synthetic fallback only if no live levels are available.
/// </summary>
internal sealed class VolumeBubble : Form
{
    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExTransparent = 0x00000020;
    private const int WsExTopMost = 0x00000008;
    private const int DotColumns = 25;
    private const int MaxDotsPerColumn = 7;
    private const int HistorySamples = 13; // centre + 12 mirrored steps (~400 ms of incoming audio at 33 ms)

    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 33 };
    private readonly Stopwatch _clock = new();
    private readonly double[] _history = new double[HistorySamples];
    private double _targetLevel;
    private double _shownLevel;
    private Color _accent = HandsFreeBubble.ListeningAccent;
    private string _position = OverlayPosition.Default;
    private bool _synthetic;

    public VolumeBubble()
    {
        Text = "Voice activity";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(126, 30);
        BackColor = Color.FromArgb(20, 23, 32);
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AccessibleName = "Voice volume";
        AccessibleRole = AccessibleRole.StatusBar;
        _timer.Tick += (_, _) => Animate();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WsExNoActivate | WsExToolWindow | WsExTransparent | WsExTopMost;
            return cp;
        }
    }

    private float PixelScale => Math.Max(1f, DeviceDpi / 96f);

    /// <summary>Shows/updates the pill. Caller must be on the UI thread.</summary>
    /// <param name="level">0..1 input level (ignored while <paramref name="synthetic"/> is true).</param>
    /// <param name="accent">Listening teal or capturing violet.</param>
    /// <param name="synthetic">True only for the fallback when no live levels are available.</param>
    public void ShowLevel(double level, Color accent, bool synthetic)
    {
        _targetLevel = Math.Clamp(level, 0d, 1d);
        _accent = accent;
        _synthetic = synthetic;
        var s = PixelScale;
        ApplyLogicalSize(s);
        PositionOnScreen(s);
        AccessibleDescription = synthetic ? "Push-to-talk microphone activity" : "Microphone level while listening";
        if (!Visible)
        {
            Array.Clear(_history, 0, _history.Length);
            _shownLevel = _targetLevel;
            _clock.Restart();
            Show();
            OverlayMonitor.ShowNoActivate(Handle);
        }
        // Every show/update re-asserts topmost without activating so the wave cannot be left behind another
        // topmost window. PositionOnScreen above already picked the active monitor.
        OverlayMonitor.ReassertTopMost(Handle);
        if (!_timer.Enabled) _timer.Start();
        Invalidate();
    }

    /// <summary>Updates the target level without changing visibility (used for live input levels).</summary>
    public void SetLevel(double level, Color accent, bool synthetic = false)
    {
        _targetLevel = Math.Clamp(level, 0d, 1d);
        _accent = accent;
        _synthetic = synthetic;
    }

    public void HideBubble()
    {
        _timer.Stop();
        if (Visible) Hide();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ApplyRegion();
        PositionOnScreen(PixelScale);
        OverlayMonitor.ShowNoActivate(Handle);
        OverlayMonitor.ReassertTopMost(Handle);
        Invalidate();
    }

    /// <summary>Re-fits and re-places the wave bar when the window moves to a monitor with a different DPI.</summary>
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        if (!IsHandleCreated) return;
        ApplyLogicalSize(PixelScale);
        PositionOnScreen(PixelScale);
        if (Visible) OverlayMonitor.ReassertTopMost(Handle);
    }

    private void ApplyLogicalSize(float s)
    {
        var width = (int)Math.Round(126 * s);
        var height = (int)Math.Round(30 * s);
        if (ClientSize.Width == width && ClientSize.Height == height) return;
        ClientSize = new Size(width, height);
        ApplyRegion();
    }

    private void Animate()
    {
        if (_synthetic)
        {
            // Fallback only: if no real levels arrive (monitor unavailable), keep a gentle synthetic motion.
            var t = _clock.Elapsed.TotalSeconds;
            _targetLevel = Math.Clamp(0.24 + (0.44 * (0.5 + (0.5 * Math.Sin(t * 6.2)))) + (0.12 * Math.Sin(t * 2.4 + 0.8)), 0.14, 0.9);
        }
        // Fast attack and slower release so the wave visibly follows incoming speech.
        var smoothing = _targetLevel > _shownLevel ? 0.62 : 0.24;
        _shownLevel += (_targetLevel - _shownLevel) * smoothing;
        if (Math.Abs(_targetLevel - _shownLevel) < 0.004) _shownLevel = _targetLevel;
        for (var i = HistorySamples - 1; i > 0; i--) _history[i] = _history[i - 1];
        _history[0] = _shownLevel;
        Invalidate();
    }

    /// <summary>Updates the preferred screen position (safe while hidden or visible).</summary>
    public void SetPosition(string? position)
    {
        _position = OverlayPosition.Normalize(position);
        if (IsHandleCreated)
        {
            PositionOnScreen(PixelScale);
            if (Visible) OverlayMonitor.ReassertTopMost(Handle);
        }
    }

    private void PositionOnScreen(float s)
    {
        // Quiet tests must not put a topmost wave bar on the user's desktop; keep it with the off-screen test window.
        if (UiTestMode.Quiet)
        {
            Location = UiTestMode.Offscreen;
            return;
        }
        // Follow the active monitor (foreground window -> cursor -> main window -> primary), not PrimaryScreen.
        var area = OverlayMonitor.ActiveScreen(this).WorkingArea;
        Location = OverlayPosition.Compute(area, Size, s, _position);
    }

    private void ApplyRegion()
    {
        if (Width <= 0 || Height <= 0) return;
        var radius = Height / 2f;
        using var path = UiDrawing.RoundedRect(new RectangleF(0, 0, Width, Height), radius);
        var old = Region;
        Region = new Region(path);
        old?.Dispose();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var s = PixelScale;
        var radius = Height / 2f;
        using (var background = new SolidBrush(Color.FromArgb(20, 23, 32)))
        using (var path = UiDrawing.RoundedRect(new RectangleF(0, 0, Width, Height), radius))
            g.FillPath(background, path);
        using (var border = new Pen(Color.FromArgb(140, _accent), 1.2f * s))
        using (var path = UiDrawing.RoundedRect(new RectangleF(0.7f * s, 0.7f * s, Width - 1.4f * s, Height - 1.4f * s), (Height - 1.4f * s) / 2f))
            g.DrawPath(border, path);

        // Slim dotted waveform: 25 dotted columns mirroring the incoming audio envelope. The newest level is
        // at the centre and older samples ripple outward to both edges, so the wave follows speech rather than
        // oscillating on its own. Silence leaves a quiet single-dot row.
        var padding = 14f * s;
        var usable = Math.Max(1f, Width - (padding * 2f));
        var spacing = usable / Math.Max(1, DotColumns - 1);
        var dotSize = 2.2f * s;
        var dotGap = 3.9f * s;
        var centerY = Height / 2f;
        var mid = (DotColumns - 1) / 2f;
        for (var i = 0; i < DotColumns; i++)
        {
            var distance = Math.Abs(i - mid);
            var sampleIndex = Math.Clamp((int)MathF.Round(distance), 0, HistorySamples - 1);
            var sample = _history[sampleIndex];
            var centerWeight = 1f - ((distance / mid) * 0.5f);
            var count = Math.Clamp((int)MathF.Round((float)(1f + (sample * centerWeight * 7.4f))), 1, MaxDotsPerColumn);
            var alpha = (int)Math.Clamp(150f + (85f * centerWeight), 0f, 255f);
            var x = padding + (i * spacing) - (dotSize / 2f);
            using var brush = new SolidBrush(Color.FromArgb(alpha, _accent));
            for (var row = 0; row < count; row++)
            {
                var y = centerY + ((row - ((count - 1) / 2f)) * dotGap) - (dotSize / 2f);
                g.FillEllipse(brush, x, y, dotSize, dotSize);
            }
        }
    }
}
