using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>Visual tone for a KPI tile: controls its accent, status chip and glow.</summary>
public enum KpiTone
{
    Normal,
    Accent,
    Warning,
    Danger,
    Muted,
}

/// <summary>Heat band for one logical CPU core: calm accent, amber warning (>= 65%), red danger (>= 85%).</summary>
public enum CoreHeatLevel
{
    Calm,
    Warm,
    Hot,
}

/// <summary>One logical processor sample for <see cref="SystemCoreGrid"/>.</summary>
public sealed record CoreUsage(int Index, string Label, double Percent, IReadOnlyList<double>? History = null);

/// <summary>
/// Shared plumbing for the small System dashboard visuals: double-buffered custom paint, theme application, no focus or
/// click handling, and an accessibility object that exposes the computed live name/description as UIA Name/HelpText.
/// </summary>
internal abstract class SystemLiveControl : Control, IThemedControl, ISystemMotionClient
{
    protected ThemePalette? Palette;
    protected Color Surface = SystemColors.Control;

    internal string LiveName { get; private set; } = string.Empty;
    internal string LiveDescription { get; private set; } = string.Empty;
    internal AccessibleRole LiveRole { get; private set; } = AccessibleRole.StaticText;

    protected SystemLiveControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        Margin = new Padding(0);
    }

    public virtual void ApplyTheme(ThemePalette palette, Color surface)
    {
        Palette = palette;
        Surface = surface;
        BackColor = surface;
        Invalidate();
    }

    protected void SetAccessible(string name, string description, AccessibleRole role)
    {
        LiveName = name;
        LiveDescription = description;
        LiveRole = role;
        AccessibleName = name;
        AccessibleDescription = description;
        AccessibleRole = role;
    }

    // ----- Shared System motion scheduler hooks. Motion is visual only; text, values and accessibility stay immediate --

    protected virtual bool HasActiveMotion => false;

    protected virtual bool StepMotionCore(double elapsedSeconds) => false;

    protected virtual void SnapMotionCore() { }

    bool ISystemMotionClient.IsMotionAlive => !IsDisposed;

    bool ISystemMotionClient.IsMotionVisible => SystemMotion.IsVisibleOnScreen(this);

    bool ISystemMotionClient.StepMotion(double elapsedSeconds) => StepMotionCore(elapsedSeconds);

    void ISystemMotionClient.SnapMotion() => SnapMotionCore();

    protected void RequestMotionFrame()
    {
        if (HasActiveMotion) SystemMotion.RequestFrame(this);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) SnapMotionCore();
        else if (HasActiveMotion) RequestMotionFrame();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) SystemMotion.Unregister(this);
        base.Dispose(disposing);
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new LiveAccessibleObject(this);

    private sealed class LiveAccessibleObject : ControlAccessibleObject
    {
        private readonly SystemLiveControl _owner;
        public LiveAccessibleObject(SystemLiveControl owner) : base(owner) { _owner = owner; }
        public override string? Name { get => _owner.LiveName; set { } }
        public override string? Description => _owner.LiveDescription;
        public override string? Help => _owner.LiveDescription;
        public override AccessibleRole Role => _owner.LiveRole;
    }
}

/// <summary>Gradient/heat paint helpers shared by <see cref="SystemKpiTile"/>, <see cref="SystemCoreGrid"/> and
/// <see cref="SystemRingGauge"/>.</summary>
internal static class SystemLivePaint
{
    public static Color ToneColor(ThemePalette p, KpiTone tone) => tone switch
    {
        KpiTone.Warning => p.Warning,
        KpiTone.Danger => p.Danger,
        KpiTone.Muted => p.TextSecondary,
        _ => p.Accent,
    };

    public static Color HeatColor(ThemePalette p, CoreHeatLevel level) => level switch
    {
        CoreHeatLevel.Warm => p.Warning,
        CoreHeatLevel.Hot => p.Danger,
        _ => p.Accent,
    };

    public static Color TrackColor(ThemePalette p) => ThemeColor.Blend(p.CardBorder, p.TextSecondary, p.IsDark ? 0.22 : 0.18);

    /// <summary>Draws the latest history as a small auto-scaled line + soft fill ending in a dot. Ignores NaN/Infinity;
    /// a single sample is drawn as a dot; an empty history draws nothing.</summary>
    public static void DrawSparkline(Graphics g, RectangleF rect, IReadOnlyList<double>? history, Color color, bool fill = true)
    {
        DrawSparklineValues(g, rect, SystemMotionMath.Sanitize(history), null, color, fill);
    }

    /// <summary>Motion-aware overload: during an animation the frame is drawn with the fractional slide (full window) or
    /// the smooth spread/newest-point rise (growing window); at rest it draws the exact target history.</summary>
    public static void DrawSparkline(Graphics g, RectangleF rect, SystemSparklineMotion motion, Color color, bool fill = true)
    {
        if (motion is null) return;
        if (!motion.IsAnimating)
        {
            DrawSparklineValues(g, rect, motion.Target, null, color, fill);
            return;
        }
        DrawSparklineValues(g, rect, motion.FrameValues, motion, color, fill);
    }

    private static void DrawSparklineValues(Graphics g, RectangleF rect, IReadOnlyList<double> values, SystemSparklineMotion? motion, Color color, bool fill)
    {
        if (values.Count == 0 || rect.Width < 4f || rect.Height < 3f) return;
        if (values.Count == 1)
        {
            using var dotBrush = new SolidBrush(color);
            g.FillEllipse(dotBrush, rect.Right - 2.2f, rect.Bottom - 2.2f - 4f, 4.4f, 4.4f);
            return;
        }
        double lo = values[0], hi = values[0];
        foreach (var v in values) { if (v < lo) lo = v; if (v > hi) hi = v; }
        if (hi - lo < 6.0) { var mid = (lo + hi) / 2.0; lo = Math.Max(0, mid - 3.0); hi = Math.Min(100, lo + 6.0); if (hi - lo < 6.0) hi = lo + 6.0; }
        var pts = new PointF[values.Count];
        var sliding = motion is not null && motion.Kind == SystemHistoryMotionKind.Slide;
        var rising = motion is not null && motion.Kind == SystemHistoryMotionKind.Rise;
        for (var i = 0; i < values.Count; i++)
        {
            float x;
            if (sliding)
                x = SystemMotionMath.SlideX(rect.Left, rect.Width, i, Math.Max(1, motion!.Target.Count - 1), motion.Phase);
            else if (rising)
                x = SystemMotionMath.GrowingX(rect.Left, rect.Width, i, motion!.OldCount, values.Count, motion.Phase);
            else
                x = rect.Left + rect.Width * (i / (float)(values.Count - 1));
            var t = (values[i] - lo) / (hi - lo);
            var y = rect.Bottom - rect.Height * (float)t;
            pts[i] = new PointF(x, Math.Clamp(y, rect.Top + 1.5f, rect.Bottom - 1.5f));
        }
        using var curve = BuildSmoothCurve(pts, rect.Top + 1.5f, rect.Bottom - 1.5f);
        if (fill)
        {
            using var area = (GraphicsPath)curve.Clone();
            area.AddLine(pts[pts.Length - 1].X, rect.Bottom, pts[0].X, rect.Bottom);
            area.CloseFigure();
            using var fillBrush = new LinearGradientBrush(new PointF(0, rect.Top), new PointF(0, rect.Bottom), Color.FromArgb(color.A == 255 ? 70 : color.A / 2, color), Color.FromArgb(0, color));
            g.FillPath(fillBrush, area);
        }
        using var pen = new Pen(color, 1.6f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawPath(pen, curve);
        var last = pts[pts.Length - 1];
        if (last.X <= rect.Right + 2.5f)
        {
            using var dot = new SolidBrush(color);
            g.FillEllipse(dot, last.X - 2.3f, last.Y - 2.3f, 4.6f, 4.6f);
        }
    }

    /// <summary>Smooth Catmull-Rom curve through <paramref name="points"/> as cubic Beziers, with control points clamped
    /// to [minY, maxY] so the curve cannot overshoot its plot band. Shared by the big graphs and the mini sparklines.</summary>
    public static GraphicsPath BuildSmoothCurve(IReadOnlyList<PointF> points, float minY, float maxY)
    {
        var path = new GraphicsPath();
        if (points.Count >= 2)
        {
            for (var i = 0; i < points.Count - 1; i++)
            {
                var p0 = points[i];
                var p1 = points[i + 1];
                var prev = i > 0 ? points[i - 1] : p0;
                var next = i + 2 < points.Count ? points[i + 2] : p1;
                var c1 = new PointF(p0.X + (p1.X - prev.X) / 6f, Math.Clamp(p0.Y + (p1.Y - prev.Y) / 6f, minY, maxY));
                var c2 = new PointF(p1.X - (next.X - p0.X) / 6f, Math.Clamp(p1.Y - (next.Y - p0.Y) / 6f, minY, maxY));
                path.AddBezier(p0, c1, c2, p1);
            }
        }
        else if (points.Count == 1)
        {
            path.AddLine(points[0], points[0]);
        }
        return path;
    }

    /// <summary>Shrinks a bold value font until <paramref name="text"/> fits <paramref name="maxWidth"/>.</summary>
    public static Font FitFont(string text, float startSize, float minSize, FontStyle style, int maxWidth)
    {
        var size = startSize;
        while (size > minSize)
        {
            var f = new Font("Segoe UI", size, style, GraphicsUnit.Point);
            var w = TextRenderer.MeasureText(text, f, new Size(int.MaxValue, 1000), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
            if (w <= Math.Max(8, maxWidth)) return f;
            f.Dispose();
            size -= 1f;
        }
        return new Font("Segoe UI", Math.Max(6f, minSize), style, GraphicsUnit.Point);
    }

    public static readonly TextFormatFlags SingleLine = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
    public static readonly TextFormatFlags LeftCenter = SingleLine | TextFormatFlags.Left | TextFormatFlags.VerticalCenter;
    public static readonly TextFormatFlags CenterCenter = SingleLine | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;
    public static readonly TextFormatFlags RightCenter = SingleLine | TextFormatFlags.Right | TextFormatFlags.VerticalCenter;
}

/// <summary>
/// Rounded KPI card for a System dashboard hero strip: caption, big value, status/tone chip, one-line detail and an
/// optional sparkline of recent history. Paints its own card surface (no CardPanel needed). SetData updates all text and
/// the accessible name ("CPU 16%, Normal, 8 logical processors"); ApplyTheme follows Dark / Light / Custom palettes.
/// 0.55: every tile is a real push button (hover/focus border + wash, hand cursor, "Open details" affordance,
/// Enter/Space, UIA Invoke) whose accessible description ends with the System section it opens.
/// Recommended size: 220-280 x 112 px (minimum ~180 x 96).
/// </summary>
internal sealed class SystemKpiTile : Button, IThemedControl, ISystemMotionClient
{
    private ThemePalette? _palette;
    private Color _surface = SystemColors.Control;
    private int _preferredHeight;
    private string _caption = "";
    private string _value = "--";
    private string _detail = "";
    private IReadOnlyList<double>? _history;
    private KpiTone _tone = KpiTone.Normal;
    private string? _chipText;
    private readonly SystemSparklineMotion _spark = new();
    private bool _partialSpark;
    private bool _hovered;
    private bool _pressed;

    public SystemKpiTile(int height = 112)
    {
        _preferredHeight = Math.Max(84, height);
        Size = new Size(248, _preferredHeight);
        // 0.55: every KPI tile is a real push button ("open details"): focusable, hand cursor, Enter/Space and UIA Invoke.
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        TabStop = true;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.PushButton;
        SetAccessible("KPI", "", AccessibleRole.PushButton);
    }

    private void SetAccessible(string name, string description, AccessibleRole role)
    {
        AccessibleName = name;
        AccessibleDescription = description;
        AccessibleRole = role;
    }

    /// <summary>Optional override for the top-right chip text (default derives from the tone: Normal/Live/Warm/High/Idle).</summary>
    public string? ChipText { get => _chipText; set { _chipText = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); Invalidate(); } }

    public KpiTone Tone => _tone;
    public string Caption => _caption;
    public string Value => _value;
    public string Detail => _detail;

    public void SetData(string caption, string value, string detail, IReadOnlyList<double>? history = null, KpiTone tone = KpiTone.Normal)
    {
        _caption = caption ?? "";
        _value = string.IsNullOrWhiteSpace(value) ? "--" : value;
        _detail = detail ?? "";
        _history = history;
        _tone = tone;
        // Sparkline eases towards the new history visually only; value/caption/accessibility above are already final.
        _spark.SetTarget(history, animate: SystemMotion.CanAnimate(this));
        var toneLabel = ToneLabel(_tone);
        var name = BuildAccessibleName(_caption, _value, _detail, _tone);
        // Name/value keep the exact pre-0.55 format; the description now ends with the section the tile opens.
        var desc = _caption + ": " + _value + (string.IsNullOrEmpty(_detail) ? "" : ", " + _detail) + (string.IsNullOrEmpty(toneLabel) ? "" : " (" + toneLabel + ").") + SystemOverviewNav.DescribeAction(_caption);
        SetAccessible(name, desc, AccessibleRole.PushButton);
        _partialSpark = false;
        Invalidate();
        RequestMotionFrame();
    }

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        _surface = surface;
        BackColor = surface;
        _partialSpark = false;
        Invalidate();
    }

    private RectangleF SparkRect()
    {
        const int pad = 14;
        var innerWidth = Math.Max(20, Width - pad * 2);
        var hasSpark = _history is not null && _history.Count > 0;
        var sparkW = hasSpark ? Math.Min(96, Math.Max(40, (int)(innerWidth * 0.34))) : 0;
        return new RectangleF(Width - pad - sparkW, 34f, sparkW, Math.Min(30f, Math.Max(14f, Height - 66f)));
    }

    private void InvalidateSpark()
    {
        if (IsDisposed || !IsHandleCreated) return;
        var r = SparkRect();
        if (r.Width >= 4f && r.Height >= 3f)
        {
            _partialSpark = true;
            Invalidate(Rectangle.Ceiling(RectangleF.Inflate(r, 2f, 2f)));
        }
        else Invalidate();
    }

    public static string ToneLabel(KpiTone tone) => tone switch
    {
        KpiTone.Warning => "Warm",
        KpiTone.Danger => "High",
        KpiTone.Accent => "Live",
        KpiTone.Muted => "Idle",
        _ => "Normal",
    };

    public static string BuildAccessibleName(string caption, string value, string detail, KpiTone tone)
    {
        var label = ToneLabel(tone);
        var parts = new List<string> { (caption + " " + value).Trim() };
        if (!string.IsNullOrEmpty(label)) parts.Add(label);
        if (!string.IsNullOrWhiteSpace(detail)) parts.Add(detail.Trim());
        return string.Join(", ", parts);
    }

    // ----- 0.55: clickable overview tile -------------------------------------------------------------------------

    /// <summary>Raised when a mouse click, Enter/Space or the accessibility default action activates the tile.</summary>
    public event EventHandler? Activated;

    /// <summary>Jump source key derived from the caption ("cpu" / "memory" / "gpu" / "disk"), or empty.</summary>
    public string JumpSource => SystemOverviewNav.SourceForCaption(_caption);

    private void Activate()
    {
        if (!Enabled || IsDisposed) return;
        Activated?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Test seam: the same path as a mouse click, Enter/Space or an accessibility default action.</summary>
    internal void ActivateForTest() => Activate();

    /// <summary>Test seam: raises Click the way a mouse click / BM_CLICK invoke does (OnClick activates the tile).</summary>
    internal void ClickForTest() => OnClick(EventArgs.Empty);

    /// <summary>Test seam: runs a key through the real OnKeyDown handler; false when the key is not an activation key.</summary>
    internal bool HandleKeyForTest(Keys key)
    {
        if (key is not (Keys.Enter or Keys.Space)) return false;
        OnKeyDown(new KeyEventArgs(key));
        return true;
    }

    /// <summary>Test seam: confirms Enter/Space are input keys (they reach OnKeyDown instead of the dialog-key path).</summary>
    internal bool IsInputKeyForTest(Keys key) => IsInputKey(key);

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        Activate();
    }

    protected override bool IsInputKey(Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        if (key is Keys.Enter or Keys.Space) return true;
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            if (Enabled) OnClick(EventArgs.Empty);
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        // Enter/Space already activated on key-down (or through the dialog-key path); swallow the key-up so the
        // Button base never treats it as a second activation.
        if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            return;
        }
        base.OnKeyUp(e);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; _pressed = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (_pressed) { _pressed = false; Invalidate(); } }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    // ----- Sparkline motion plumbing (shared scheduler; only the sparkline rectangle is repainted per frame) ---------

    private bool HasActiveMotion => _spark.IsAnimating;

    private bool StepMotionCore(double elapsedSeconds)
    {
        if (!_spark.Advance(elapsedSeconds)) { InvalidateSpark(); return false; }
        InvalidateSpark();
        return true;
    }

    private void SnapMotionCore()
    {
        _spark.Snap();
        _partialSpark = false;
    }

    bool ISystemMotionClient.IsMotionAlive => !IsDisposed;

    bool ISystemMotionClient.IsMotionVisible => SystemMotion.IsVisibleOnScreen(this);

    bool ISystemMotionClient.StepMotion(double elapsedSeconds) => StepMotionCore(elapsedSeconds);

    void ISystemMotionClient.SnapMotion() => SnapMotionCore();

    private void RequestMotionFrame()
    {
        if (HasActiveMotion) SystemMotion.RequestFrame(this);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) SnapMotionCore();
        else if (HasActiveMotion) RequestMotionFrame();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) SystemMotion.Unregister(this);
        base.Dispose(disposing);
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var w = proposedSize.Width > 0 ? proposedSize.Width : Math.Max(248, Width);
        return new Size(w, _preferredHeight);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var palette = _palette;
        if (palette is null) { g.Clear(BackColor); return; }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        // Per-frame sparkline motion only invalidates the small spark rectangle: repaint just that clip, not the card.
        var partial = _partialSpark;
        _partialSpark = false;
        if (partial)
        {
            var sparkOnly = SparkRect();
            if (sparkOnly.Width >= 4f && RectangleF.Inflate(sparkOnly, 2f, 2f).Contains(e.ClipRectangle))
            {
                g.Clear(_surface);
                SystemLivePaint.DrawSparkline(g, sparkOnly, _spark, SystemLivePaint.ToneColor(palette, _tone));
                return;
            }
        }
        g.Clear(_surface);
        if (Width < 24 || Height < 24) return;

        var tone = SystemLivePaint.ToneColor(palette, _tone);
        var hot = _hovered || _pressed || Focused;
        var bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        const float radius = 14f;
        // Soft card wash: a hint of the tone at the top fading into the card surface, then a restrained inner highlight.
        // 0.55: clickable tiles deepen the wash and switch the hairline to the accent on hover / keyboard focus.
        var wash = _tone is KpiTone.Normal or KpiTone.Muted ? 0.045 : 0.11;
        if (hot) wash += palette.IsDark ? 0.05 : 0.035;
        var top = ThemeColor.Blend(palette.CardBackground, tone, wash);
        var bottom = palette.IsDark ? ThemeColor.Blend(palette.CardBackground, _surface, 0.22) : palette.CardBackground;
        UiDrawing.FillRoundedGradient(g, bounds, top, bottom, radius, LinearGradientMode.Vertical);
        if (_tone is KpiTone.Accent or KpiTone.Warning or KpiTone.Danger)
            UiDrawing.DrawRounded(g, new RectangleF(2.2f, 2.2f, Width - 4.4f, Height - 4.4f), Color.FromArgb(44, tone), radius - 1.6f, 2.2f);
        var border = hot
            ? ThemeColor.Blend(palette.Accent, palette.CardBorder, 0.18)
            : ThemeColor.Blend(palette.CardBorder, tone, _tone is KpiTone.Normal or KpiTone.Muted ? 0.08 : 0.34);
        UiDrawing.DrawRounded(g, bounds, border, radius, hot ? 1.5f : 1f);
        if (Focused && ShowFocusCues)
            UiDrawing.DrawRounded(g, new RectangleF(2.9f, 2.9f, Width - 5.8f, Height - 5.8f), ThemeColor.Blend(palette.Accent, palette.CardBackground, 0.25), radius - 2f, 1.6f);

        const int pad = 14;
        var innerWidth = Math.Max(20, Width - pad * 2);
        // Caption + tone chip on the top row.
        using (var capFont = new Font("Segoe UI", 8.25F, FontStyle.Bold, GraphicsUnit.Point))
        using (var capBrush = new SolidBrush(ThemeColor.Blend(palette.TextSecondary, palette.TextPrimary, 0.25)))
            g.DrawString(string.IsNullOrEmpty(_caption) ? "KPI" : _caption, capFont, capBrush, pad - 1, 8f);
        var chip = _chipText ?? ToneLabel(_tone);
        if (!string.IsNullOrEmpty(chip))
        {
            using var chipFont = new Font("Segoe UI", 7.25F, FontStyle.Bold, GraphicsUnit.Point);
            var chipTextSize = TextRenderer.MeasureText(chip, chipFont, new Size(int.MaxValue, 100), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            var chipW = Math.Min(innerWidth / 2, chipTextSize.Width + 16);
            var chipRect = new RectangleF(Width - pad - chipW, 8f, chipW, 19f);
            UiDrawing.FillRounded(g, chipRect, ThemeColor.Blend(palette.CardBackground, tone, palette.IsDark ? 0.26 : 0.15), 9.5f);
            UiDrawing.DrawRounded(g, chipRect, ThemeColor.Blend(palette.CardBorder, tone, 0.42), 9.5f, 1f);
            var chipInk = _tone == KpiTone.Normal ? ThemeColor.EnsureContrast(tone, ThemeColor.Blend(palette.CardBackground, tone, 0.26), 4.0) : ThemeColor.EnsureContrast(tone, ThemeColor.Blend(palette.CardBackground, tone, palette.IsDark ? 0.26 : 0.15), 4.0);
            TextRenderer.DrawText(g, chip, chipFont, Rectangle.Round(chipRect), chipInk, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        // Optional sparkline on the right of the value area (eased towards the latest history; target is already final).
        var sparkRect = SparkRect();
        var sparkW = (int)Math.Round(sparkRect.Width);
        var hasSpark = sparkW > 0;
        if (hasSpark) SystemLivePaint.DrawSparkline(g, sparkRect, _spark, tone);
        // Big value, auto-shrinking so long values (e.g. "4.2 GB/s") still fit.
        var valueWidth = innerWidth - (hasSpark ? sparkW + 10 : 0);
        using (var valueFont = SystemLivePaint.FitFont(_value, 23f, 12f, FontStyle.Bold, valueWidth))
        using (var valueBrush = new SolidBrush(palette.TextPrimary))
        {
            var valueRect = new Rectangle(pad, 26, Math.Max(20, valueWidth), Math.Max(24, Height - 26 - 28));
            TextRenderer.DrawText(g, _value, valueFont, valueRect, palette.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
        // 0.55: small "open details" affordance at the bottom-right (always visible; accent on hover/focus); the
        // detail line keeps the remaining width and ellipsizes instead of colliding with the affordance.
        const string affordance = "Open details";
        using (var affordFont = new Font("Segoe UI", 7.25F, FontStyle.Bold, GraphicsUnit.Point))
        using (var detailFont = new Font("Segoe UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point))
        {
            var affordSize = TextRenderer.MeasureText(affordance, affordFont, new Size(int.MaxValue, 100), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            var affordW = Math.Min(innerWidth / 2, affordSize.Width + 2);
            var affordColor = hot ? palette.Accent : ThemeColor.Blend(palette.TextSecondary, palette.Accent, 0.35);
            TextRenderer.DrawText(g, affordance, affordFont, new Rectangle(Width - pad - affordW, Height - 27, affordW, 19), affordColor,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            var detailColor = _tone == KpiTone.Muted ? palette.DisabledText : palette.TextSecondary;
            var detailWidth = Math.Max(24, innerWidth - affordW - 10);
            TextRenderer.DrawText(g, _detail, detailFont, new Rectangle(pad, Height - 27, detailWidth, 19), detailColor, SystemLivePaint.SingleLine | TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }
    }
}

/// <summary>
/// Responsive per-logical-core heat grid. Each tile shows the core label, a big rounded percent and a heat-coloured bar
/// (or tiny sparkline when History is supplied): calm accent for low load, amber at >= 65% (Warm), red at >= 85% (Hot)
/// with a soft glow. Columns: 8 at >= 700 px (so a 1080-wide window shows 8 x 2 compact rows), 4 at >= 400 px, 2 below. AutoHeight (default, when Dock == None) sizes the
/// control to rows * 64 + gaps; otherwise call ComputeHeight(width) / GetPreferredSize and set Height yourself.
/// </summary>
internal sealed class SystemCoreGrid : SystemLiveControl
{
    public const int TileHeight = 64;
    public const int TileGap = 8;
    public const int WideMinWidth = 700;
    public const int NarrowMinWidth = 400;
    public const int WideColumns = 8;
    public const int NarrowColumns = 4;
    public const int TinyColumns = 2;
    public const int EmptyHeight = 76;
    private const int WarmPercent = 65;
    private const int HotPercent = 85;

    private CoreUsage[] _cores = Array.Empty<CoreUsage>();
    private bool _applyingHeight;
    private SystemSparklineMotion[] _sparks = Array.Empty<SystemSparklineMotion>();
    private bool _partialSpark;

    public SystemCoreGrid()
    {
        Size = new Size(880, ComputeHeight(880));
        AccessibleRole = AccessibleRole.Grouping;
        SetAccessible("CPU cores: waiting for samples.", "Per-logical-processor CPU usage heat grid.", AccessibleRole.Grouping);
    }

    /// <summary>When true (default) and Dock is None, SetCores / resize set Height to ComputeHeight(Width).</summary>
    public bool AutoHeight { get; set; } = true;

    public IReadOnlyList<CoreUsage> Cores => _cores;

    public void SetCores(IReadOnlyList<CoreUsage> cores)
    {
        var list = new List<CoreUsage>();
        if (cores is not null)
        {
            foreach (var c in cores)
            {
                if (c is null) continue;
                var hist = c.History is null ? null : c.History.ToArray();
                list.Add(new CoreUsage(c.Index, string.IsNullOrWhiteSpace(c.Label) ? "CPU " + (c.Index + 1).ToString(CultureInfo.InvariantCulture) : c.Label, double.IsNaN(c.Percent) ? 0 : Math.Clamp(c.Percent, 0, 100), hist));
            }
        }
        _cores = list.ToArray();
        // Each tile keeps the previous mini-history only for its visual ease; percentages, summary text and Cores are final.
        // 16 mini sparklines stay static (a partial repaint of all 16 strips still measured ~6.8 ms/frame; they are 12 px
        // tall and read fine at the 2 Hz cadence). Only the four big graphs + four KPI sparklines animate.
        const bool animate = false;
        if (_sparks.Length != _cores.Length)
        {
            var resized = new SystemSparklineMotion[_cores.Length];
            for (var i = 0; i < resized.Length; i++) resized[i] = i < _sparks.Length ? _sparks[i] : new SystemSparklineMotion();
            _sparks = resized;
        }
        for (var i = 0; i < _cores.Length; i++) _sparks[i].SetTarget(_cores[i].History, animate);
        _partialSpark = false;
        SetAccessible(SummaryText(_cores), SummaryDescription(_cores), AccessibleRole.Grouping);
        ApplyAutoHeight();
        SyncTileProxies();
        Invalidate();
        RequestMotionFrame();
    }

    // ----- Core mini-history motion (shared scheduler). Only the 12 px spark strips are repainted per frame ------------

    protected override bool HasActiveMotion
    {
        get
        {
            for (var i = 0; i < _sparks.Length; i++) if (_sparks[i].IsAnimating) return true;
            return false;
        }
    }

    protected override bool StepMotionCore(double elapsedSeconds)
    {
        if (_cores.Length == 0) return false;
        var any = false;
        for (var i = 0; i < _sparks.Length && i < _cores.Length; i++)
        {
            var motion = _sparks[i];
            if (!motion.IsAnimating) continue;
            var more = motion.Advance(elapsedSeconds);
            var r = SparkRectFor(i);
            if (r.Width >= 4f)
            {
                _partialSpark = true;
                Invalidate(Rectangle.Ceiling(RectangleF.Inflate(r, 2f, 2f)));
            }
            else
            {
                _partialSpark = false;
                Invalidate();
            }
            if (more) any = true;
        }
        return any;
    }

    protected override void SnapMotionCore()
    {
        for (var i = 0; i < _sparks.Length; i++) _sparks[i].Snap();
        _partialSpark = false;
    }

    public override void ApplyTheme(ThemePalette palette, Color surface)
    {
        _partialSpark = false;
        base.ApplyTheme(palette, surface);
    }

    private RectangleF SparkRectFor(int index)
    {
        if (_cores.Length == 0 || index < 0 || index >= _cores.Length) return RectangleF.Empty;
        var cols = ColumnsForWidth(Width, _cores.Length);
        if (cols <= 0) return RectangleF.Empty;
        var tileW = (Width - TileGap * (cols - 1)) / (float)cols;
        if (tileW < 24f) return RectangleF.Empty;
        var col = index % cols;
        var row = index / cols;
        var rect = new RectangleF(col * (tileW + TileGap), row * (TileHeight + TileGap), tileW, TileHeight);
        var innerW = Math.Max(12f, rect.Width - 18f);
        return new RectangleF(rect.X + 9f, rect.Bottom - 20f, innerW, 12f);
    }

    /// <summary>8 columns at >= 900 px, 4 at >= 400 px, 2 below (never more columns than cores).</summary>
    public static int ColumnsForWidth(int width, int coreCount)
    {
        if (coreCount <= 0) return 0;
        var cols = width >= WideMinWidth ? WideColumns : (width >= NarrowMinWidth ? NarrowColumns : TinyColumns);
        return Math.Min(cols, coreCount);
    }

    public static int RowsFor(int coreCount, int columns)
    {
        if (coreCount <= 0 || columns <= 0) return 0;
        return (coreCount + columns - 1) / columns;
    }

    public static CoreHeatLevel HeatFor(double percent)
    {
        if (double.IsNaN(percent)) return CoreHeatLevel.Calm;
        var p = Math.Clamp(percent, 0, 100);
        if (p >= HotPercent) return CoreHeatLevel.Hot;
        if (p >= WarmPercent) return CoreHeatLevel.Warm;
        return CoreHeatLevel.Calm;
    }

    public int ComputeHeight(int width) => HeightForWidth(width, _cores.Length);

    /// <summary>Height the grid needs for <paramref name="coreCount"/> cores at the given content width (pure; used by tests and AutoHeight).</summary>
    public static int HeightForWidth(int width, int coreCount)
    {
        if (coreCount <= 0) return EmptyHeight;
        var cols = ColumnsForWidth(Math.Max(1, width), coreCount);
        var rows = RowsFor(coreCount, cols);
        return rows * TileHeight + Math.Max(0, rows - 1) * TileGap;
    }

    public static string SummaryText(IReadOnlyList<CoreUsage> cores)
    {
        if (cores is null || cores.Count == 0) return "CPU cores: waiting for samples.";
        var n = cores.Count; double sum = 0; var best = cores[0];
        foreach (var c in cores)
        {
            var p = double.IsNaN(c.Percent) ? 0 : Math.Clamp(c.Percent, 0, 100);
            sum += p;
            if (p > Math.Clamp(best.Percent, 0, 100)) best = c;
        }
        var avg = (int)Math.Round(sum / n, MidpointRounding.AwayFromZero);
        var hi = (int)Math.Round(double.IsNaN(best.Percent) ? 0 : Math.Clamp(best.Percent, 0, 100), MidpointRounding.AwayFromZero);
        var bestLabel = string.IsNullOrWhiteSpace(best.Label) ? "CPU " + (best.Index + 1).ToString(CultureInfo.InvariantCulture) : best.Label;
        return "CPU cores: " + n.ToString(CultureInfo.InvariantCulture) + (n == 1 ? " logical processor, average " : " logical processors, average ") + avg.ToString(CultureInfo.InvariantCulture) + "%, highest " + bestLabel + " at " + hi.ToString(CultureInfo.InvariantCulture) + "%.";
    }

    private static string SummaryDescription(IReadOnlyList<CoreUsage> cores)
    {
        if (cores is null || cores.Count == 0) return "Per-logical-processor CPU usage heat grid; waiting for samples.";
        return SummaryText(cores) + " Tiles are colour-coded calm accent, amber >= 65% and red >= 85%.";
    }

    private void ApplyAutoHeight()
    {
        if (_applyingHeight || !AutoHeight || Dock != DockStyle.None) return;
        var w = Math.Max(1, Width);
        var want = ComputeHeight(w);
        if (Height == want) return;
        _applyingHeight = true;
        try { Height = want; } finally { _applyingHeight = false; }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        _partialSpark = false;
        ApplyAutoHeight();
        SyncTileProxies();
        Invalidate();
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var w = proposedSize.Width > 0 ? proposedSize.Width : (Width > 0 ? Width : 880);
        return new Size(w, ComputeHeight(w));
    }

    /// <summary>0.36: exact tile rectangle (control coordinates) for core <paramref name="index"/> — the same maths
    /// OnPaint uses, shared by tests, the accessibility children and the tile-layout test log.</summary>
    internal static RectangleF TileRectAt(int width, int coreCount, int index)
    {
        if (index < 0 || index >= coreCount) return RectangleF.Empty;
        var cols = ColumnsForWidth(width, coreCount);
        if (cols <= 0) return RectangleF.Empty;
        var tileW = (width - TileGap * (cols - 1)) / (float)cols;
        if (tileW < 1f) return RectangleF.Empty;
        return new RectangleF((index % cols) * (tileW + TileGap), (index / cols) * (TileHeight + TileGap), tileW, TileHeight);
    }

    internal RectangleF TileRectFor(int index) => TileRectAt(Width, _cores.Length, index);

    internal Rectangle TileBoundsFor(int index) => Rectangle.Round(TileRectFor(index));

    /// <summary>Test-only layout seam (HEXVOICE_E2E_SYSTEM_TICKS=1): logs the screen-space rectangle of the grid and
    /// every tile whenever the geometry changes, so the harness can prove all 16 tiles sit inside the grid/card and
    /// are not clipped (the custom control's UIA bounding rectangle is not reliable inside the scrolled page).</summary>
    private string _tileLogSignature = string.Empty;
    private void LogTileLayoutForTest()
    {
        if (_cores.Length == 0 || Width <= 0 || Height <= 0) return;
        Rectangle grid;
        try { grid = RectangleToScreen(ClientRectangle); } catch { return; }
        var sig = grid.X + "," + grid.Y + "," + grid.Width + "," + grid.Height + ":" + _cores.Length;
        if (sig == _tileLogSignature) return;
        _tileLogSignature = sig;
        try
        {
            var cols = ColumnsForWidth(Width, _cores.Length);
            var sb = new System.Text.StringBuilder();
            for (var i = 0; i < _cores.Length; i++)
            {
                var r = RectangleToScreen(TileBoundsFor(i));
                if (i > 0) sb.Append(';');
                sb.Append(i + 1).Append(':').Append(r.X).Append(',').Append(r.Y).Append(',').Append(r.Width).Append(',').Append(r.Height);
            }
            AppLog.Info("SYSTEM_CORES_TILES grid=" + grid.X + "," + grid.Y + "," + grid.Width + "," + grid.Height + " w=" + Width + " h=" + Height + " cols=" + cols + " rows=" + RowsFor(_cores.Length, cols) + " count=" + _cores.Length + " tiles=" + sb);
        }
        catch { }
    }

    // ----- 0.36 tile accessibility: one real child control per tile (empty region = invisible, no paint cost) -----
    // The custom control used to expose only the summary string through UIA, which is how clipping went unnoticed
    // (all 16 names were "present" while half were painted outside the card). Each tile now has a child control at
    // the tile's exact bounds, so UIA reports both a name ("CPU 9, 42%") and the real rectangle to check clipping.
    private CoreTileProxy[] _tileProxies = Array.Empty<CoreTileProxy>();

    private sealed class CoreTileProxy : Control
    {
        public CoreTileProxy()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            TabStop = false;
            AccessibleRole = AccessibleRole.StaticText;
            Region = new Region(Rectangle.Empty);
        }
        protected override void OnPaint(PaintEventArgs e) { }
        protected override void OnPaintBackground(PaintEventArgs pevent) { }
    }

    private void SyncTileProxies()
    {
        var n = _cores.Length;
        if (_tileProxies.Length != n)
        {
            foreach (var old in _tileProxies) { Controls.Remove(old); old.Dispose(); }
            _tileProxies = new CoreTileProxy[n];
            for (var i = 0; i < n; i++)
            {
                var proxy = new CoreTileProxy();
                Controls.Add(proxy);
                _tileProxies[i] = proxy;
            }
        }
        for (var i = 0; i < n; i++)
        {
            var p = _tileProxies[i];
            var core = _cores[i];
            var pct = (int)Math.Round(double.IsNaN(core.Percent) ? 0 : Math.Clamp(core.Percent, 0, 100), MidpointRounding.AwayFromZero);
            var name = "CPU " + (i + 1).ToString(CultureInfo.InvariantCulture) + ", " + pct.ToString(CultureInfo.InvariantCulture) + "%";
            if (p.AccessibleName != name) p.AccessibleName = name;
            if (p.Text != name) p.Text = name;
            p.AccessibleDescription = "Logical processor " + (i + 1).ToString(CultureInfo.InvariantCulture) + " current load.";
            var b = TileBoundsFor(i);
            if (p.Bounds != b) p.Bounds = b;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var palette = Palette;
        if (palette is null) { g.Clear(BackColor); return; }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        if (string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_E2E_SYSTEM_TICKS"), "1", StringComparison.Ordinal)) LogTileLayoutForTest();
        // Per-frame motion repaints only the invalidated 12 px spark strips (a partial clip), not every tile.
        var partial = _partialSpark;
        _partialSpark = false;
        if (partial && _cores.Length > 0 && _cores.Length == _sparks.Length &&
            e.ClipRectangle.Width < Width && e.ClipRectangle.Height < Height)
        {
            g.Clear(Surface);
            for (var i = 0; i < _cores.Length; i++)
            {
                var core = _cores[i];
                if (core.History is null || core.History.Count < 2) continue;
                var sparkRect = SparkRectFor(i);
                if (sparkRect.Width < 4f || !g.Clip.IsVisible(sparkRect)) continue;
                var percent = double.IsNaN(core.Percent) ? 0 : Math.Clamp(core.Percent, 0, 100);
                SystemLivePaint.DrawSparkline(g, sparkRect, _sparks[i], SystemLivePaint.HeatColor(palette, HeatFor(percent)), fill: false);
            }
            return;
        }
        g.Clear(Surface);
        if (Width < 8 || Height < 8) return;
        if (_cores.Length == 0)
        {
            using var emptyFont = new Font("Segoe UI", 8.75F, FontStyle.Regular, GraphicsUnit.Point);
            TextRenderer.DrawText(g, "Waiting for per-core samples...", emptyFont, new Rectangle(0, 0, Width, Height), palette.TextSecondary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            return;
        }
        var cols = ColumnsForWidth(Width, _cores.Length);
        if (cols <= 0) return;
        var gap = TileGap;
        var tileW = (Width - gap * (cols - 1)) / (float)cols;
        if (tileW < 24f) return;
        for (var i = 0; i < _cores.Length; i++)
        {
            var c = _cores[i];
            var rect = TileRectFor(i);
            DrawTile(g, palette, rect, c, i < _sparks.Length ? _sparks[i] : null);
        }
    }

    private static void DrawTile(Graphics g, ThemePalette palette, RectangleF rect, CoreUsage core, SystemSparklineMotion? motion)
    {
        var percent = double.IsNaN(core.Percent) ? 0 : Math.Clamp(core.Percent, 0, 100);
        var level = HeatFor(percent);
        var tone = SystemLivePaint.HeatColor(palette, level);
        var p = (float)(percent / 100.0);
        var radius = 10f;
        // Soft tint: calm accent becomes amber / red with load; Hot tiles get a faint outer glow.
        var mix = level == CoreHeatLevel.Calm ? 0.05 + 0.06 * p : (level == CoreHeatLevel.Warm ? 0.12 + 0.08 * p : 0.18 + 0.10 * p);
        if (level == CoreHeatLevel.Hot)
            UiDrawing.FillRounded(g, RectangleF.Inflate(rect, 1.5f, 1.5f), Color.FromArgb(palette.IsDark ? 58 : 40, palette.Danger), radius + 2f);
        var top = ThemeColor.Blend(palette.CardBackground, tone, mix);
        var bottom = palette.IsDark ? ThemeColor.Blend(palette.CardBackground, palette.WindowBackground, 0.16) : ThemeColor.Blend(palette.CardBackground, tone, mix * 0.45);
        UiDrawing.FillRoundedGradient(g, rect, top, bottom, radius, LinearGradientMode.Vertical);
        var border = ThemeColor.Blend(palette.CardBorder, tone, level == CoreHeatLevel.Calm ? 0.10 : (level == CoreHeatLevel.Warm ? 0.38 : 0.55));
        UiDrawing.DrawRounded(g, rect, border, radius, 1f);
        if (level == CoreHeatLevel.Hot)
            UiDrawing.DrawRounded(g, RectangleF.Inflate(rect, -1.5f, -1.5f), Color.FromArgb(72, palette.Danger), radius - 1f, 1.25f);

        var label = string.IsNullOrWhiteSpace(core.Label) ? "CPU " + (core.Index + 1).ToString(CultureInfo.InvariantCulture) : core.Label;
        var x = rect.X + 9f;
        var innerW = Math.Max(12f, rect.Width - 18f);
        using (var labelFont = new Font("Segoe UI", 7.75F, FontStyle.Bold, GraphicsUnit.Point))
            TextRenderer.DrawText(g, label, labelFont, Rectangle.Round(new RectangleF(x, rect.Y + 5f, innerW, 15f)), ThemeColor.Blend(palette.TextSecondary, palette.TextPrimary, 0.15), SystemLivePaint.SingleLine | TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        var value = ((int)Math.Round(percent, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture) + "%";
        var valueColor = level == CoreHeatLevel.Calm ? palette.TextPrimary : tone;
        using (var valueFont = SystemLivePaint.FitFont(value, 15.5F, 10F, FontStyle.Bold, (int)innerW))
            TextRenderer.DrawText(g, value, valueFont, Rectangle.Round(new RectangleF(x - 1f, rect.Y + 18f, innerW + 2f, 25f)), valueColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

        // Bottom strip: tiny sparkline when history is supplied, otherwise a rounded heat bar.
        var barRect = new RectangleF(x, rect.Bottom - 15f, innerW, 5f);
        var historyValid = core.History is not null && core.History.Count >= 2;
        if (historyValid && motion is not null)
        {
            SystemLivePaint.DrawSparkline(g, new RectangleF(x, rect.Bottom - 20f, innerW, 12f), motion, tone, fill: false);
        }
        else
        {
            UiDrawing.FillRounded(g, barRect, SystemLivePaint.TrackColor(palette), 2.5f);
            var fillW = Math.Max(barRect.Height, barRect.Width * p);
            if (p > 0.005)
            {
                var fill = new RectangleF(barRect.X, barRect.Y, Math.Min(barRect.Width, fillW), barRect.Height);
                UiDrawing.FillRoundedGradient(g, fill, tone, ThemeColor.Blend(tone, Color.White, palette.IsDark ? 0.22 : 0.10), 2.5f, LinearGradientMode.Horizontal);
            }
        }
    }
}

/// <summary>
/// Rounded donut gauge: track ring, accent-tinted progress arc (amber >= 65%, red >= 85%, custom gradient when active),
/// big centre value and small caption. null percent draws an empty track, "--" and an unavailable description.
/// Recommended size: ~148 x 140 px (square-ish, minimum ~96 x 96); SetValue(int? percent, string centerText, string caption).
/// </summary>
internal sealed class SystemRingGauge : SystemLiveControl
{
    private int? _percent;
    private string _centerText = "--";
    private string _caption = "";
    private int _thickness = 11;
    private double _displayPercent;
    private double _arcFrom;
    private double _arcTo;
    private double _arcProgress = 1.0;
    private bool _arcAnimating;

    public SystemRingGauge()
    {
        Size = new Size(148, 140);
        MinimumSize = new Size(80, 80);
        AccessibleRole = AccessibleRole.ProgressBar;
        SetAccessible("Gauge unavailable", "Gauge unavailable.", AccessibleRole.ProgressBar);
    }

    public int Thickness { get => _thickness; set { _thickness = Math.Clamp(value, 4, 24); Invalidate(); } }
    public int? Percent => _percent;
    public string CenterText => _centerText;
    public string Caption => _caption;

    public void SetValue(int? percent, string centerText, string caption)
    {
        _percent = ClampPercent(percent);
        _caption = caption ?? "";
        _centerText = string.IsNullOrWhiteSpace(centerText) ? (_percent.HasValue ? _percent.Value.ToString(CultureInfo.InvariantCulture) + "%" : "--") : centerText.Trim();
        if (_percent.HasValue)
        {
            var name = (string.IsNullOrEmpty(_caption) ? _centerText : _caption + " " + _centerText);
            var desc = (string.IsNullOrEmpty(_caption) ? "Gauge" : _caption) + ": " + _centerText + " (" + _percent.Value.ToString(CultureInfo.InvariantCulture) + "%).";
            SetAccessible(name, desc, AccessibleRole.ProgressBar);
        }
        else
        {
            var name = (string.IsNullOrEmpty(_caption) ? "Gauge" : _caption) + " " + _centerText;
            SetAccessible(name, (string.IsNullOrEmpty(_caption) ? "Gauge" : _caption) + " is unavailable.", AccessibleRole.ProgressBar);
        }
        // The ring is a tiny full-control repaint, so it stays static: Percent/CenterText/accessibility and the arc all
        // show the new value immediately (no whole-ring repaint per frame while the graphs and KPI sparklines animate).
        var target = _percent ?? 0;
        _arcFrom = target;
        _arcTo = target;
        _displayPercent = target;
        _arcAnimating = false;
        _arcProgress = 1.0;
        Invalidate();
    }

    // ----- Arc motion (visual only; Percent/CenterText/accessibility are always the immediate target) ---------------

    protected override bool HasActiveMotion => _arcAnimating;

    protected override bool StepMotionCore(double elapsedSeconds)
    {
        if (!_arcAnimating) return false;
        _arcProgress = Math.Min(1.0, _arcProgress + Math.Max(0.0, elapsedSeconds) / SystemMotionMath.DurationSeconds);
        _displayPercent = SystemMotionMath.Lerp(_arcFrom, _arcTo, SystemMotionMath.EaseOutCubic(_arcProgress));
        if (_arcProgress >= 1.0)
        {
            _displayPercent = _arcTo;
            _arcAnimating = false;
            Invalidate();
            return false;
        }
        Invalidate();
        return true;
    }

    protected override void SnapMotionCore()
    {
        _arcAnimating = false;
        _arcProgress = 1.0;
        _displayPercent = _percent ?? 0;
    }

    public static int? ClampPercent(int? percent) => percent.HasValue ? Math.Clamp(percent.Value, 0, 100) : null;

    /// <summary>Arc sweep in degrees clockwise from 12 o'clock: null/0 -> 0, 100 -> 359.9 (full ring).</summary>
    public static float SweepDegrees(int? percent)
    {
        var p = ClampPercent(percent);
        if (!p.HasValue || p.Value <= 0) return 0f;
        return Math.Min(359.9f, (float)(p.Value * 3.6));
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var w = proposedSize.Width > 0 ? proposedSize.Width : 148;
        var h = proposedSize.Height > 0 ? proposedSize.Height : (w >= 148 ? 140 : Math.Max(88, w - 6));
        return new Size(w, h);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var palette = Palette;
        if (palette is null) { g.Clear(BackColor); return; }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Surface);
        var d = Math.Min(Width - 8, Height - 8);
        if (d < 36) return;
        var thickness = Math.Min(_thickness, Math.Max(5, d / 7));
        var cx = Width / 2f;
        var cy = Height / 2f;
        var rect = new RectangleF(cx - d / 2f, cy - d / 2f, d, d);
        var trackColor = SystemLivePaint.TrackColor(palette);
        using (var trackPen = new Pen(trackColor, thickness) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawArc(trackPen, rect, -90f, 359.9f);
        var sweep = _displayPercent <= 0 ? 0f : Math.Min(359.9f, (float)(_displayPercent * 3.6));
        var level = (CoreHeatLevel)(_displayPercent >= 85 ? 2 : (_displayPercent >= 65 ? 1 : 0));
        var tone = SystemLivePaint.HeatColor(palette, level);
        if (sweep > 0f)
        {
            using (var glow = new Pen(Color.FromArgb(palette.IsDark ? 46 : 34, tone), thickness + 6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawArc(glow, rect, -90f, sweep);
            Pen? mainPen = null;
            Brush? arcBrush = null;
            try
            {
                if (level == CoreHeatLevel.Calm && palette.HasAccentGradient)
                {
                    arcBrush = new LinearGradientBrush(rect, palette.Accent, palette.AccentGradient, LinearGradientMode.ForwardDiagonal);
                    mainPen = new Pen(arcBrush, thickness);
                }
                else
                {
                    mainPen = new Pen(tone, thickness);
                }
                mainPen.StartCap = LineCap.Round;
                mainPen.EndCap = LineCap.Round;
                g.DrawArc(mainPen, rect, -90f, sweep);
                // GDI+ DrawArc caps are not always rounded: paint explicit end caps for a soft marker-like finish.
                var cr = (float)(d / 2.0 - thickness / 2.0);
                using var capBrush = new SolidBrush(level == CoreHeatLevel.Calm && palette.HasAccentGradient ? palette.Accent : tone);
                DrawCap(g, capBrush, cx, cy, cr, -90f, thickness);
                DrawCap(g, capBrush, cx, cy, cr, -90f + sweep, thickness);
            }
            finally
            {
                mainPen?.Dispose();
                arcBrush?.Dispose();
            }
        }

        var holeW = Math.Max(24f, d - thickness * 2f);
        using (var valueFont = SystemLivePaint.FitFont(_centerText, Math.Min(20f, Math.Max(11f, holeW * 0.26f)), 10f, FontStyle.Bold, (int)(holeW - 6)))
            TextRenderer.DrawText(g, _centerText, valueFont, new Rectangle((int)(cx - holeW / 2f), (int)(cy - 22f), (int)holeW, 28), palette.TextPrimary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        if (!string.IsNullOrEmpty(_caption))
        {
            using var capFont = SystemLivePaint.FitFont(_caption, 8.25F, 6.5F, FontStyle.Bold, (int)(holeW - 4));
                TextRenderer.DrawText(g, _caption, capFont, new Rectangle((int)(cx - holeW / 2f), (int)(cy + 6f), (int)holeW, 18), palette.TextSecondary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }

    private static void DrawCap(Graphics g, Brush brush, float cx, float cy, float radius, float angleDegrees, float thickness)
    {
        var rad = angleDegrees * Math.PI / 180.0;
        var x = cx + (float)Math.Cos(rad) * radius;
        var y = cy + (float)Math.Sin(rad) * radius;
        var r = thickness / 2f;
        g.FillEllipse(brush, x - r, y - r, r * 2f, r * 2f);
    }
}

/// <summary>
/// Compact LIVE pill: accent dot with a soft static halo + bold label. SetText updates the label, accessible name and
/// auto-sizes the badge (default 24 px high, e.g. "LIVE Â· 0.5 s"). No timers or blinking.
/// </summary>
internal sealed class SystemLiveBadge : SystemLiveControl
{
    private const int BadgeHeight = 24;
    private string _text = "LIVE Â· 0.5 s";

    public SystemLiveBadge()
    {
        AccessibleRole = AccessibleRole.StaticText;
        SetText(_text);
    }

    public void SetText(string text)
    {
        _text = string.IsNullOrWhiteSpace(text) ? "LIVE" : text.Trim();
        Text = _text;
        SetAccessible(_text, "Live update badge: " + _text + ".", AccessibleRole.StaticText);
        var pref = GetPreferredSize(Size.Empty);
        if (Width != pref.Width || Height != pref.Height) Size = pref;
        Invalidate();
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        using var font = new Font("Segoe UI", 8.25F, FontStyle.Bold, GraphicsUnit.Point);
        var tw = TextRenderer.MeasureText(_text, font, new Size(int.MaxValue, 100), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
        return new Size(Math.Max(54, 12 + 6 + 6 + tw + 11), BadgeHeight);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var palette = Palette;
        if (palette is null) { g.Clear(BackColor); return; }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Surface);
        if (Width < 24 || Height < 12) return;
        var bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        var radius = bounds.Height / 2f;
        UiDrawing.FillRoundedGradient(g, bounds, ThemeColor.Blend(palette.CardBackground, palette.Accent, palette.IsDark ? 0.16 : 0.10), ThemeColor.Blend(palette.CardBackground, palette.Accent, palette.IsDark ? 0.24 : 0.16), radius, LinearGradientMode.Horizontal);
        var border = ThemeColor.Blend(palette.CardBorder, palette.Accent, 0.46);
        UiDrawing.DrawRounded(g, bounds, border, radius, 1f);
        var cy = Height / 2f;
        using (var halo = new SolidBrush(Color.FromArgb(palette.IsDark ? 60 : 44, palette.Accent)))
            g.FillEllipse(halo, 11f - 6f, cy - 6f, 12f, 12f);
        using (var dot = new SolidBrush(palette.Accent))
            g.FillEllipse(dot, 11f - 3f, cy - 3f, 6f, 6f);
        using var font = new Font("Segoe UI", 8.25F, FontStyle.Bold, GraphicsUnit.Point);
        TextRenderer.DrawText(g, _text, font, new Rectangle(23, 0, Math.Max(8, Width - 23 - 8), Height), palette.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }
}
