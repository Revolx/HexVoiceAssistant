using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>Which moment of a triggered hands-free command the speech bubble is showing.</summary>
internal enum SpeechBubblePhase
{
    Recording,
    Transcribing,
    Processing,
}

/// <summary>
/// Compact, click-through, always-on-top Hex-style speech bubble shown only while a hands-free
/// command has actually been triggered (after the wake phrase), through Recording, Transcribing
/// and Processing. Passive listening shows no bubble at all: the old permanent status panel is gone.
/// The left side is a field of dots lit by two braided oscilloscope traces that follow the voice
/// (a small CPU dot-scope in the spirit of Hex's recording HUD); the right side is the live caption
/// or state. It fades and slides in on trigger and fades out when the command is handed over or the
/// assistant stops. It never activates or takes focus.
/// </summary>
internal sealed class HandsFreeBubble : Form
{
    public static readonly Color ListeningAccent = Color.FromArgb(45, 212, 191);
    public static readonly Color CapturingAccent = Color.FromArgb(167, 139, 250);

    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExTransparent = 0x00000020;
    private const int WsExTopMost = 0x00000008;

    private const int LogicalWidth = 460;
    private const int LogicalHeight = 46;
    private const int DotColumns = 31;
    private const int DotRows = 5;
    private const int HistorySamples = 15;

    private readonly System.Windows.Forms.Timer _frame = new() { Interval = 33 };
    private readonly Stopwatch _clock = new();
    private readonly double[] _history = new double[HistorySamples];

    private string _text = string.Empty;
    private SpeechBubblePhase _phase = SpeechBubblePhase.Recording;
    private Color _accent = CapturingAccent;
    private Color _fromAccent = CapturingAccent;
    private Color _toAccent = CapturingAccent;
    private double _accentMix = 1d;
    private string _position = OverlayPosition.Default;
    private Point _anchor;
    private double _targetLevel;
    private double _shownLevel;
    private double _opacity;
    private long _hideAt;
    private bool _hiding;

    public HandsFreeBubble()
    {
        Text = "Hands-free status";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(LogicalWidth, LogicalHeight);
        BackColor = Color.FromArgb(18, 21, 29);
        DoubleBuffered = true;
        Opacity = 0.01;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AccessibleName = "Hands-free status";
        AccessibleRole = AccessibleRole.StatusBar;
        _frame.Tick += (_, _) => Animate();
    }

    protected override bool ShowWithoutActivation => true;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _frame.Stop();
            _frame.Dispose();
        }
        base.Dispose(disposing);
    }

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

    /// <summary>
    /// Shows or updates the bubble with the current triggered-state text. Caller must be on the UI thread.
    /// </summary>
    public void ShowSpeech(string text, SpeechBubblePhase phase, Color accent)
    {
        _text = text?.Trim() ?? string.Empty;
        _phase = phase;
        if (accent != _toAccent)
        {
            _fromAccent = _accent;
            _toAccent = accent;
            _accentMix = 0d;
        }
        _accent = accent;

        var s = PixelScale;
        ApplyLogicalSize(s);
        _anchor = ComputeLocation(s);
        AccessibleDescription = _text;
        if (!Visible)
        {
            Array.Clear(_history, 0, _history.Length);
            _shownLevel = _targetLevel;
            _hiding = false;
            _opacity = 0.01;
            _clock.Restart();
            Location = _anchor;
            Opacity = _opacity;
            Show();
            OverlayMonitor.ShowNoActivate(Handle);
        }
        else if (_hiding)
        {
            _hiding = false;
        }
        // Every show/update re-asserts topmost without activating: an already-visible bubble must not stay buried
        // behind another topmost window. The active-monitor anchor was just recomputed above.
        OverlayMonitor.ReassertTopMost(Handle);
        if (!_frame.Enabled) _frame.Start();
        Invalidate();
    }

    /// <summary>Updates the live input level without changing the bubble text.</summary>
    public void SetLevel(double level) => _targetLevel = Math.Clamp(level, 0d, 1d);

    /// <summary>Fades the bubble out; a later ShowSpeech cancels the fade.</summary>
    public void HideBubble()
    {
        if (!Visible)
        {
            _frame.Stop();
            return;
        }
        if (_hiding) return;
        _hiding = true;
        _hideAt = _clock.ElapsedMilliseconds;
        if (!_frame.Enabled) _frame.Start();
    }

    /// <summary>Hides immediately (used on shutdown).</summary>
    public void HideNow()
    {
        _frame.Stop();
        _hiding = false;
        Opacity = 0.01;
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

    /// <summary>Re-fits and re-places the bubble when the window moves to a monitor with a different DPI.</summary>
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
        var width = (int)Math.Round(LogicalWidth * s);
        var height = (int)Math.Round(LogicalHeight * s);
        if (ClientSize.Width == width && ClientSize.Height == height) return;
        ClientSize = new Size(width, height);
        ApplyRegion();
    }

    private void Animate()
    {
        var now = _clock.ElapsedMilliseconds;
        if (_hiding)
        {
            var t = Math.Clamp((now - _hideAt) / 120d, 0d, 1d);
            _opacity = 0.01 + (0.99 * (1d - t));
            Opacity = _opacity;
            if (t >= 1d)
            {
                _frame.Stop();
                _hiding = false;
                if (Visible) Hide();
                Opacity = 0.01;
                return;
            }
            Invalidate();
            return;
        }

        var appear = Math.Clamp(now / 170d, 0d, 1d);
        var eased = 1d - Math.Pow(1d - appear, 3d);
        _opacity = 0.01 + (0.99 * eased);
        Opacity = _opacity;
        UpdateLocation(eased);

        var smoothing = _targetLevel > _shownLevel ? 0.6 : 0.2;
        _shownLevel += (_targetLevel - _shownLevel) * smoothing;
        if (Math.Abs(_targetLevel - _shownLevel) < 0.003) _shownLevel = _targetLevel;
        for (var i = HistorySamples - 1; i > 0; i--) _history[i] = _history[i - 1];
        _history[0] = _shownLevel;

        // Smoothly blend the accent (teal listening/capturing -> violet processing if ever needed).
        if (_accentMix < 1d)
        {
            _accentMix = Math.Min(1d, _accentMix + 0.16d);
            _accent = Blend(_fromAccent, _toAccent, _accentMix);
        }
        Invalidate();
    }

    private void UpdateLocation(double eased)
    {
        if (UiTestMode.Quiet)
        {
            Location = UiTestMode.Offscreen;
            return;
        }
        // A small slide-up as it appears, settling exactly on the user's chosen anchor.
        var slide = (int)Math.Round((1d - eased) * 8d * PixelScale);
        var target = new Point(_anchor.X, _anchor.Y + slide);
        if (Location != target) Location = target;
    }

    /// <summary>Updates the preferred screen position (safe while hidden or visible).</summary>
    public void SetPosition(string? position)
    {
        _position = OverlayPosition.Normalize(position);
        _anchor = ComputeLocation(PixelScale);
        if (IsHandleCreated && Visible && !_hiding && !UiTestMode.Quiet)
        {
            Location = _anchor;
            OverlayMonitor.ReassertTopMost(Handle);
        }
    }

    private Point ComputeLocation(float s)
    {
        if (UiTestMode.Quiet) return UiTestMode.Offscreen;
        // Follow the active monitor (foreground window -> cursor -> main window -> primary), not PrimaryScreen.
        var area = OverlayMonitor.ActiveScreen(this).WorkingArea;
        return OverlayPosition.Compute(area, Size, s, _position);
    }

    private void PositionOnScreen(float s)
    {
        _anchor = ComputeLocation(s);
        if (UiTestMode.Quiet) { Location = UiTestMode.Offscreen; return; }
        if (!_hiding) Location = _anchor;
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
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var s = PixelScale;
        var w = Width;
        var h = Height;

        using (var background = new SolidBrush(Color.FromArgb(18, 21, 29)))
        using (var shell = UiDrawing.RoundedRect(new RectangleF(0, 0, w, h), h / 2f))
            g.FillPath(background, shell);
        using (var border = new Pen(Color.FromArgb(138, _accent), 1.25f * s))
        using (var shell = UiDrawing.RoundedRect(new RectangleF(0.7f * s, 0.7f * s, w - 1.4f * s, h - 1.4f * s), (h - 1.4f * s) / 2f))
            g.DrawPath(border, shell);

        var plateLeft = 15f * s;
        var plateWidth = 106f * s;
        DrawDotScope(g, new RectangleF(plateLeft, 0f, plateWidth, h), s);

        // A soft hairline separator between the dot scope and the live caption.
        using (var divider = new Pen(Color.FromArgb(42, _accent), 1f * s))
            g.DrawLine(divider, plateLeft + plateWidth + 8f * s, 13f * s, plateLeft + plateWidth + 8f * s, h - 13f * s);

        var textLeft = plateLeft + plateWidth + 20f * s;
        var textRight = w - 17f * s;
        using var font = new Font("Segoe UI", 10.5F, FontStyle.Regular, GraphicsUnit.Point);
        using var textBrush = new SolidBrush(Color.FromArgb(244, 247, 252));
        using var format = new StringFormat
        {
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap,
            LineAlignment = StringAlignment.Center,
            Alignment = StringAlignment.Near,
        };
        var text = string.IsNullOrEmpty(_text) ? "Listening..." : _text;
        g.DrawString(text, font, textBrush, new RectangleF(textLeft, 0f, Math.Max(1f, textRight - textLeft), h), format);
    }

    /// <summary>
    /// Draws the small "dot scope": a field of dim dots with two braided oscilloscope traces whose
    /// amplitude follows the smoothed input level plus the recent level history. During processing
    /// the traces calm down and a bright shimmer sweeps across, so the bubble visibly changes
    /// state without changing its capsule silhouette (the way Hex's HUD morphs between states).
    /// </summary>
    private void DrawDotScope(Graphics g, RectangleF area, float s)
    {
        var t = (float)_clock.Elapsed.TotalSeconds;
        var mid = (DotRows - 1) / 2f;
        var spacingX = (area.Width - (10f * s)) / (DotColumns - 1);
        var spacingY = (area.Height - (17f * s)) / (DotRows - 1);
        var startX = area.Left + (5f * s);
        var startY = area.Top + (8.5f * s);
        var amplitude = 0.55f + ((float)_shownLevel * 1.65f);
        var recording = _phase == SpeechBubblePhase.Recording;
        if (!recording) amplitude = 0.42f + ((float)_shownLevel * 0.35f);
        var shimmerCenter = recording ? float.NaN : (float)(((t * 0.62) % 1.4) - 0.7); // sweeps left->right
        var dotSize = 2.1f * s;

        for (var c = 0; c < DotColumns; c++)
        {
            var u = ((c / (float)(DotColumns - 1)) * 2f) - 1f; // -1..1
            var envelope = MathF.Exp(-(u * u) * 1.15f);
            var env = Math.Clamp(0.28f + (0.72f * envelope), 0.1f, 1f);
            var phaseShift = u * 3.25f;
            var y1 = mid + (MathF.Sin((t * 5.3f) + phaseShift) * amplitude * env);
            var y2 = mid + (MathF.Sin((t * -4.15f) + phaseShift + 1.75f) * amplitude * env);
            // Recent level history feeds the newest side of the plate (mirrors the old wave).
            var sampleIndex = Math.Clamp((int)MathF.Round(Math.Abs(u) * (HistorySamples - 1)), 0, HistorySamples - 1);
            var history = (float)_history[sampleIndex];
            var shimmer = 0f;
            if (!float.IsNaN(shimmerCenter))
            {
                var d = (u * 0.82f) - shimmerCenter;
                shimmer = MathF.Exp(-(d * d) / 0.018f);
            }

            for (var r = 0; r < DotRows; r++)
            {
                var dy1 = MathF.Abs(r - y1);
                var dy2 = MathF.Abs(r - y2);
                var lit = MathF.Max(MathF.Exp(-(dy1 * dy1) / 0.72f), MathF.Exp(-(dy2 * dy2) / 0.72f));
                lit = Math.Clamp((lit * (0.72f + (0.38f * env))) + (shimmer * 0.85f) + (history * 0.1f), 0f, 1f);
                var alpha = (int)Math.Clamp(36f + (219f * lit), 26f, 255f);
                var colour = Blend(_accent, Color.FromArgb(245, 248, 255), Math.Clamp(lit * 0.62f, 0f, 1f));
                var x = startX + (c * spacingX);
                var y = startY + (r * spacingY);
                using var brush = new SolidBrush(Color.FromArgb(alpha, colour));
                g.FillEllipse(brush, x - (dotSize / 2f), y - (dotSize / 2f), dotSize, dotSize);
            }
        }
    }

    private static Color Blend(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0d, 1d);
        return Color.FromArgb(
            (int)Math.Round(a.R + ((b.R - a.R) * t)),
            (int)Math.Round(a.G + ((b.G - a.G) * t)),
            (int)Math.Round(a.B + ((b.B - a.B) * t)));
    }
}
