using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Pure rolling history for the System page's live graphs: a fixed-capacity ring of 0..100 samples. <see cref="ToArray"/>
/// returns oldest-to-newest so callers can map it left-to-right; <see cref="Resample"/> averages into N buckets for a
/// narrower plot. Unit-tested without any UI.
/// </summary>
public sealed class SystemHistory
{
    private readonly double[] _samples;
    private int _next;

    public SystemHistory(int capacity)
    {
        if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
        _samples = new double[capacity];
    }

    public int Capacity => _samples.Length;
    public int Count { get; private set; }

    /// <summary>Adds one sample clamped to 0..100; NaN/Infinity are ignored (never poison min/max/avg).</summary>
    public void Add(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return;
        _samples[_next] = Math.Clamp(value, 0.0, 100.0);
        _next = (_next + 1) % _samples.Length;
        if (Count < _samples.Length) Count++;
    }

    public void Clear()
    {
        Array.Clear(_samples, 0, _samples.Length);
        _next = 0;
        Count = 0;
    }

    /// <summary>Oldest-to-newest copy of the samples currently held.</summary>
    public double[] ToArray()
    {
        var result = new double[Count];
        var start = (Count == _samples.Length) ? _next : 0;
        for (var i = 0; i < Count; i++) result[i] = _samples[(start + i) % _samples.Length];
        return result;
    }

    public double? Current => Count == 0 ? null : ToArray()[Count - 1];

    public double Min => Count == 0 ? 0 : ToArray().Min();
    public double Max => Count == 0 ? 0 : ToArray().Max();
    public double Average => Count == 0 ? 0 : ToArray().Average();

    /// <summary>
    /// Downsamples to <paramref name="buckets"/> points by averaging contiguous slices (used when the plot is narrower
    /// than the sample count). Fewer samples than buckets just returns the samples unchanged.
    /// </summary>
    public double[] Resample(int buckets)
    {
        if (buckets <= 0 || Count == 0) return Array.Empty<double>();
        var values = ToArray();
        if (buckets >= Count) return values;
        var result = new double[buckets];
        for (var b = 0; b < buckets; b++)
        {
            var from = (int)((long)b * Count / buckets);
            var to = (int)((long)(b + 1) * Count / buckets);
            if (to <= from) to = Math.Min(Count, from + 1);
            var sum = 0.0;
            for (var i = from; i < to; i++) sum += values[i];
            result[b] = sum / (to - from);
        }
        return result;
    }
}

/// <summary>
/// Small theme-aware history plot for the System page (no Chart dependency): accent line + soft area fill over a
/// subtle grid, drawn on the card surface. Samples fill from the left at one point per second; when the 60-slot
/// window is full the line slides. The latest value is marked with a dot. Exposes an accessible name/description with
/// current/average/min/max and redraws on ApplyTheme (Dark, Light and Custom palettes all recolour it).
/// </summary>
internal sealed class SystemGraphControl : Control, IThemedControl, ISystemMotionClient
{
    private readonly SystemGraphMotion _motion;
    private ThemePalette? _palette;
    // Instanced bitmap cache for the static dotted grid (GDI+ dashed pens on 930 px are ~3.7 ms per paint; a cached
    // strip is a fraction of that). Rebuilt on resize/theme only, so animation frames pay almost nothing for guides.
    private Bitmap? _gridCache;
    private Font? _hintFont;
    private Color _surface = Color.Empty;
    private string _name = "Usage history";
    private string _unit = "%";
    private string _placeholder = "Collecting...";

    public SystemGraphControl(int capacity = 60)
    {
        _motion = new SystemGraphMotion(capacity);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        TabStop = true;
        Height = 78;
        Margin = new Padding(0, 2, 0, 0);
        AccessibleRole = AccessibleRole.Chart;
        AccessibleName = _name;
        AccessibleDescription = "No samples yet; collecting.";
    }

    /// <summary>Accessible name, also used for the fallback placeholder text.</summary>
    public string GraphName
    {
        get => _name;
        set { _name = string.IsNullOrWhiteSpace(value) ? "Usage history" : value; AccessibleName = _name; Text = _name; }
    }

    public string EmptyText { get => _placeholder; set => _placeholder = value ?? ""; }

    public void SetHistory(IReadOnlyList<double> values)
    {
        // The target (accessibility + history count) updates immediately; only the painted frame eases towards it.
        _motion.SetTarget(values, animate: SystemMotion.CanAnimate(this));
        UpdateAccessibility();
        Invalidate();
        if (_motion.IsAnimating) SystemMotion.RequestFrame(this);
    }

    private void UpdateAccessibility()
    {
        var values = _motion.Target;
        var count = values.Count;
        if (count == 0)
        {
            AccessibleDescription = "No samples yet; collecting.";
            return;
        }
        double min = values[0], max = values[0], sum = 0;
        for (var i = 0; i < count; i++) { min = Math.Min(min, values[i]); max = Math.Max(max, values[i]); sum += values[i]; }
        var inv = CultureInfo.InvariantCulture;
        AccessibleDescription = string.Format(inv, "Current {0:0.#}{4}, average {1:0.#}{4}, min {2:0.#}{4}, max {3:0.#}{4} over the last {5} seconds.",
            values[count - 1], sum / count, min, max, _unit, count);
    }

    // ----- Shared System motion scheduler hooks (visual only; no data/accessibility changes here) -------------------

    bool ISystemMotionClient.IsMotionAlive => !IsDisposed;

    bool ISystemMotionClient.IsMotionVisible => SystemMotion.IsVisibleOnScreen(this);

    bool ISystemMotionClient.StepMotion(double elapsedSeconds)
    {
        var more = _motion.Advance(elapsedSeconds);
        Invalidate();
        return more;
    }

    void ISystemMotionClient.SnapMotion()
    {
        _motion.Snap();
        if (!Visible) Invalidate();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) _motion.Snap();
        else if (_motion.IsAnimating) SystemMotion.RequestFrame(this);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            SystemMotion.Unregister(this);
            _gridCache?.Dispose();
            _gridCache = null;
            _hintFont?.Dispose();
            _hintFont = null;
        }
        base.Dispose(disposing);
    }

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        _surface = surface;
        BackColor = surface;
        _gridCache?.Dispose();
        _gridCache = null;
        Invalidate();
    }

    /// <summary>
    /// WinForms' default accessibility object for a custom-painted Control does not surface AccessibleName,
    /// Description or Role, so expose the graph explicitly for screen readers and the UI harness (as ColorWheelControl
    /// does for the colour wheel).
    /// </summary>
    protected override AccessibleObject CreateAccessibilityInstance() => new GraphAccessibleObject(this);

    private sealed class GraphAccessibleObject : ControlAccessibleObject
    {
        private readonly SystemGraphControl _owner;

        public GraphAccessibleObject(SystemGraphControl owner) : base(owner)
        {
            _owner = owner;
        }

        public override string? Name
        {
            get => _owner._name;
            set { }
        }

        public override string? Description => _owner.AccessibleDescription;

        // MSAA Help maps to UIA HelpText, so screen readers (and the harness) can read the live current/avg/min/max text.
        public override string? Help => _owner.AccessibleDescription;
        public override AccessibleRole Role => AccessibleRole.Chart;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var width = proposedSize.Width > 0 ? proposedSize.Width : 320;
        return new Size(width, Height);
    }

    private void EnsureGridCache(ThemePalette palette, int left, int right, int top, int bottom)
    {
        if (_gridCache is not null && _gridCache.Width == Width && _gridCache.Height == Height) return;
        _gridCache?.Dispose();
        _gridCache = null;
        if (Width <= 0 || Height <= 0) return;
        var bmp = new Bitmap(Width, Height);
        try
        {
            using var gg = Graphics.FromImage(bmp);
            gg.SmoothingMode = SmoothingMode.AntiAlias;
            gg.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using var gridPen = new Pen(Color.FromArgb(palette.IsDark ? 24 : 32, palette.TextSecondary), 1f) { DashStyle = DashStyle.Dot };
            for (var q = 1; q <= 4; q++)
            {
                var y = bottom - (int)Math.Round((bottom - top) * (q / 4.0));
                gg.DrawLine(gridPen, left, y, right, y);
            }
            _gridCache = bmp;
        }
        catch
        {
            bmp.Dispose();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var palette = _palette;
        if (palette is null)
        {
            g.Clear(BackColor);
            return;
        }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        // Default compositing: HighQuality made the cached-grid blit ~4.3 ms per graph (vs 0.26 ms) and slowed the alpha
        // area/glow passes; source-over looks identical here and keeps animation frames cheap.
        g.CompositingQuality = CompositingQuality.Default;
        g.Clear(_surface);
        var left = 2; var right = Math.Max(left + 1, Width - 4);
        var top = 6; var bottom = Math.Max(top + 5, Height - 4);
        var plotHeight = bottom - top;

        // Faint 25/50/75% guides + floor, low contrast so the accent stroke and its soft glow stay dominant. The dotted
        // grid is static, so it is drawn once into a cached strip and blitted per frame (dotted pens cost ~3.7 ms each).
        EnsureGridCache(palette, left, right, top, bottom);
        if (_gridCache is not null) g.DrawImageUnscaled(_gridCache, 0, 0);

        var target = _motion.Target;
        var values = _motion.FrameValues;
        var count = values.Count;
        if (count == 0)
        {
            using var font = new Font("Segoe UI", 8.75F, FontStyle.Regular, GraphicsUnit.Point);
            using var brush = new SolidBrush(palette.TextSecondary);
            var size = g.MeasureString(_placeholder, font);
            g.DrawString(_placeholder, font, brush, (Width - size.Width) / 2f, (Height - size.Height) / 2f);
            return;
        }

        // The frame may hold one extra (old) sample while sliding: the whole window then shifts by the eased fractional
        // offset, so the previous frame maps exactly at phase 0 and the new window exactly at phase 1 (no hard jump).
        var slots = Math.Max(1, _motion.Capacity - 1);
        var sliding = _motion.Kind == SystemHistoryMotionKind.Slide;
        var phase = _motion.Phase;
        var points = new PointF[count];
        for (var i = 0; i < count; i++)
        {
            var x = sliding
                ? SystemMotionMath.SlideX(left, right - left, i, slots, phase)
                : SystemMotionMath.SlotX(left, right - left, i, slots);
            var y = bottom - (float)(plotHeight * (values[i] / 100.0));
            points[i] = new PointF(x, y);
        }

        // Average guide, hint and peak tick describe the real (immediate) history, not the in-between visual frame.
        double average = 0, peak = 0;
        if (target.Count > 0)
        {
            double sum = 0; peak = target[0];
            for (var i = 0; i < target.Count; i++) { sum += target[i]; if (target[i] > peak) peak = target[i]; }
            average = sum / target.Count;
        }

        // Smooth Catmull-Rom -> cubic Bezier curve through the frame, clamped to the plot band so it cannot overshoot.
        using var curve = SystemLivePaint.BuildSmoothCurve(points, top, bottom);

        // Richer area wash: a stronger accent at the line fading toward the floor.
        if (count > 1)
        {
            using var area = (GraphicsPath)curve.Clone();
            area.AddLine(points[count - 1].X, bottom, points[0].X, bottom);
            area.CloseFigure();
            using var fill = new LinearGradientBrush(
                new Point(0, top), new Point(0, bottom),
                Color.FromArgb(palette.IsDark ? 96 : 84, palette.Accent),
                Color.FromArgb(palette.IsDark ? 6 : 8, palette.Accent));
            g.FillPath(fill, area);
        }

        // Average guide (dashed) with a tiny right-aligned "avg N%" hint; a small peak tick marks the high point.
        var avgY = bottom - (float)(plotHeight * (average / 100.0));
        // Solid hairline instead of a dashed pen: visually equivalent at 1 px and ~0.3 ms cheaper per graph per frame.
        using (var avgPen = new Pen(Color.FromArgb(palette.IsDark ? 78 : 84, palette.Accent), 1f))
            g.DrawLine(avgPen, left, avgY, right, avgY);
        if (Width >= 110)
        {
            _hintFont ??= new Font("Segoe UI", 7f, FontStyle.Bold, GraphicsUnit.Point);
            using var hintBrush = new SolidBrush(Color.FromArgb(palette.IsDark ? 185 : 195, ThemeColor.Blend(palette.TextSecondary, palette.Accent, 0.35)));
            var hint = "avg " + average.ToString("0.#", CultureInfo.InvariantCulture) + _unit;
            var hintSize = g.MeasureString(hint, _hintFont);
            var hintY = avgY - hintSize.Height - 1f;
            if (hintY < 0f) hintY = Math.Min(Height - hintSize.Height, avgY + 1f);
            g.DrawString(hint, _hintFont, hintBrush, right - hintSize.Width, hintY);
        }
        var peakY = bottom - (float)(plotHeight * (peak / 100.0));
        using (var peakPen = new Pen(Color.FromArgb(palette.IsDark ? 120 : 130, ThemeColor.Blend(palette.TextSecondary, palette.Accent, 0.5)), 1f))
            g.DrawLine(peakPen, right - 7, peakY, right, peakY);

        // Soft glow under the stroke (two broad low-alpha passes), then a crisp 2.2 px accent line - both smooth paths.
        if (count > 1)
        {
            // One soft glow pass (was two): keeps the accent bloom while trimming ~0.25 ms per graph per animation frame.
            using var glowPen = new Pen(Color.FromArgb(palette.IsDark ? 58 : 42, palette.Accent), 5.2f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawPath(glowPen, curve);
        }
        Brush? strokeBrush = null;
        Pen? linePen = null;
        try
        {
            if (palette.HasAccentGradient)
            {
                strokeBrush = new LinearGradientBrush(new Point(left, 0), new Point(right, 0), palette.Accent, palette.AccentGradient);
                linePen = new Pen(strokeBrush, 2.2f);
            }
            else
            {
                linePen = new Pen(palette.Accent, 2.2f);
            }
            linePen.LineJoin = LineJoin.Round;
            linePen.StartCap = LineCap.Round;
            linePen.EndCap = LineCap.Round;
            if (count > 1) g.DrawPath(linePen, curve);
        }
        finally
        {
            linePen?.Dispose();
            strokeBrush?.Dispose();
        }

        // Latest-point marker: a soft halo that expands while a new sample settles, then bright dot with a white core.
        // While the window slides the newest point enters from the right edge, so the marker appears with it.
        var last = points[count - 1];
        if (last.X > right + 6f) return;
        var pulse = _motion.IsAnimating ? 1.0 - _motion.Phase : 0.0;
        var markerX = Math.Clamp(last.X, left + 5f, Width - 6f);
        var markerY = Math.Clamp(last.Y, top, bottom);
        var markerColor = palette.HasAccentGradient ? palette.AccentGradient : palette.Accent;
        var haloRadius = 7.5f + 3.2f * (float)pulse;
        var haloAlpha = Math.Min(255, (int)Math.Round((palette.IsDark ? 62 : 46) + 28 * pulse));
        using (var halo = new SolidBrush(Color.FromArgb(haloAlpha, markerColor)))
            g.FillEllipse(halo, markerX - haloRadius, markerY - haloRadius, haloRadius * 2f, haloRadius * 2f);
        using (var ring = new SolidBrush(Color.FromArgb(palette.IsDark ? 120 : 100, markerColor)))
            g.FillEllipse(ring, markerX - 4.8f, markerY - 4.8f, 9.6f, 9.6f);
        using (var dot = new SolidBrush(markerColor))
            g.FillEllipse(dot, markerX - 3.1f, markerY - 3.1f, 6.2f, 6.2f);
        using (var core = new SolidBrush(Color.FromArgb(235, palette.IsDark ? Color.White : Color.White)))
            g.FillEllipse(core, markerX - 1.2f, markerY - 1.2f, 2.4f, 2.4f);
    }
}

/// <summary>
/// Thin themed usage bar for one drive row in the Storage card: a rounded track with an accent fill (danger tone
/// at >= 90% used). Colours follow ApplyTheme (Dark/Light/Custom), it never takes focus or handles clicks, and it
/// exposes an accessible name like "C: usage 91 percent" (ProgressBar role) plus a description with free/total.
/// </summary>
internal sealed class SystemUsageBar : Control, IThemedControl
{
    private ThemePalette? _palette;
    private Color _surface = SystemColors.Control;
    private int _percent;
    private string _driveName = "drive";
    private string _detail = string.Empty;

    public SystemUsageBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        Height = 8;
        Margin = new Padding(0, 0, 0, 8);
        AccessibleRole = AccessibleRole.ProgressBar;
        AccessibleDescription = "Drive usage bar.";
    }

    public int Percent
    {
        get => _percent;
        set
        {
            var clamped = Math.Clamp(value, 0, 100);
            if (_percent == clamped) return;
            _percent = clamped;
            UpdateAccessibility();
            Invalidate();
        }
    }

    public void SetValue(int percent, string driveName, string detail)
    {
        _percent = Math.Clamp(percent, 0, 100);
        _driveName = string.IsNullOrWhiteSpace(driveName) ? "drive" : driveName.Trim();
        _detail = detail ?? string.Empty;
        UpdateAccessibility();
        Invalidate();
    }

    private void UpdateAccessibility()
    {
        // Drive names already end in ':' ("C:") -> "C: usage 92 percent" (no double colon).
        var prefix = _driveName.EndsWith(":", StringComparison.Ordinal) ? _driveName + " usage " : _driveName + ": usage ";
        AccessibleName = prefix + _percent.ToString(CultureInfo.InvariantCulture) + " percent";
        // Mirror the name into Text: WinForms only surfaces a custom-painted Control's accessible object to UIA when
        // the control has text (the graphs needed the same after their accessible-object override).
        Text = AccessibleName;
        AccessibleDescription = string.IsNullOrWhiteSpace(_detail)
            ? "Disk usage " + _percent.ToString(CultureInfo.InvariantCulture) + " percent used."
            : _detail;
    }

    public override Size GetPreferredSize(Size proposedSize) => new(proposedSize.Width > 0 ? proposedSize.Width : 320, Height);

    protected override AccessibleObject CreateAccessibilityInstance() => new UsageBarAccessibleObject(this);

    private sealed class UsageBarAccessibleObject : ControlAccessibleObject
    {
        private readonly SystemUsageBar _owner;

        public UsageBarAccessibleObject(SystemUsageBar owner) : base(owner)
        {
            _owner = owner;
        }

        public override string? Name { get => _owner.AccessibleName; set { } }
        public override string? Description => _owner.AccessibleDescription;
        public override AccessibleRole Role => AccessibleRole.ProgressBar;
    }

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        _surface = surface;
        BackColor = surface;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var palette = _palette;
        if (palette is null)
        {
            g.Clear(BackColor);
            return;
        }
        g.Clear(_surface);
        if (Width <= 2 || Height <= 1) return;
        var trackRect = new Rectangle(0, 0, Width - 1, Height - 1);
        var radius = Math.Max(2f, Height / 2f);
        using (var trackPath = RoundedRect(trackRect, radius))
        using (var trackBrush = new SolidBrush(Color.FromArgb(palette.IsDark ? 58 : 42, palette.TextSecondary)))
            g.FillPath(trackBrush, trackPath);
        var fillWidth = (int)Math.Round((Width - 1) * (_percent / 100.0));
        if (fillWidth <= 0) return;
        var fillColor = _percent >= 90 ? palette.Danger : palette.Accent;
        var fillRect = new Rectangle(0, 0, Math.Max(Height, fillWidth), Height - 1);
        using var fillPath = RoundedRect(fillRect, radius);
        using var fillBrush = new SolidBrush(fillColor);
        g.FillPath(fillBrush, fillPath);
    }

    private static GraphicsPath RoundedRect(Rectangle rect, float radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(radius * 2f, Math.Min(rect.Width, rect.Height));
        if (d <= 0.1f)
        {
            path.AddRectangle(rect);
            return path;
        }
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
