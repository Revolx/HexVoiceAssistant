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
internal abstract class SystemLiveControl : Control, IThemedControl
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
        if (history is null || history.Count == 0 || rect.Width < 4f || rect.Height < 3f) return;
        var values = new List<double>(history.Count);
        foreach (var raw in history)
        {
            if (double.IsNaN(raw) || double.IsInfinity(raw)) continue;
            values.Add(Math.Clamp(raw, 0.0, 100.0));
        }
        if (values.Count == 0) return;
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
        for (var i = 0; i < values.Count; i++)
        {
            var x = rect.Left + rect.Width * (i / (float)(values.Count - 1));
            var t = (values[i] - lo) / (hi - lo);
            var y = rect.Bottom - rect.Height * (float)t;
            pts[i] = new PointF(x, Math.Clamp(y, rect.Top + 1.5f, rect.Bottom - 1.5f));
        }
        if (fill)
        {
            using var area = new GraphicsPath();
            area.AddLines(pts);
            area.AddLine(pts[pts.Length - 1].X, rect.Bottom, pts[0].X, rect.Bottom);
            area.CloseFigure();
            using var fillBrush = new LinearGradientBrush(new PointF(0, rect.Top), new PointF(0, rect.Bottom), Color.FromArgb(color.A == 255 ? 70 : color.A / 2, color), Color.FromArgb(0, color));
            g.FillPath(fillBrush, area);
        }
        using var pen = new Pen(color, 1.6f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLines(pen, pts);
        var last = pts[pts.Length - 1];
        using var dot = new SolidBrush(color);
        g.FillEllipse(dot, last.X - 2.3f, last.Y - 2.3f, 4.6f, 4.6f);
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
/// Recommended size: 220-280 x 112 px (minimum ~180 x 96).
/// </summary>
internal sealed class SystemKpiTile : SystemLiveControl
{
    private int _preferredHeight;
    private string _caption = "";
    private string _value = "--";
    private string _detail = "";
    private IReadOnlyList<double>? _history;
    private KpiTone _tone = KpiTone.Normal;
    private string? _chipText;

    public SystemKpiTile(int height = 112)
    {
        _preferredHeight = Math.Max(84, height);
        Size = new Size(248, _preferredHeight);
        AccessibleRole = AccessibleRole.StaticText;
        SetAccessible("KPI", "", AccessibleRole.StaticText);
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
        var toneLabel = ToneLabel(_tone);
        var name = BuildAccessibleName(_caption, _value, _detail, _tone);
        var desc = _caption + ": " + _value + (string.IsNullOrEmpty(_detail) ? "" : ", " + _detail) + (string.IsNullOrEmpty(toneLabel) ? "" : " (" + toneLabel + ").");
        SetAccessible(name, desc, AccessibleRole.StaticText);
        Invalidate();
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

    public override Size GetPreferredSize(Size proposedSize)
    {
        var w = proposedSize.Width > 0 ? proposedSize.Width : Math.Max(248, Width);
        return new Size(w, _preferredHeight);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var palette = Palette;
        if (palette is null) { g.Clear(BackColor); return; }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Surface);
        if (Width < 24 || Height < 24) return;

        var tone = SystemLivePaint.ToneColor(palette, _tone);
        var bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        const float radius = 14f;
        // Soft card wash: a hint of the tone at the top fading into the card surface, then a restrained inner highlight.
        var top = ThemeColor.Blend(palette.CardBackground, tone, _tone is KpiTone.Normal or KpiTone.Muted ? 0.045 : 0.11);
        var bottom = palette.IsDark ? ThemeColor.Blend(palette.CardBackground, Surface, 0.22) : palette.CardBackground;
        UiDrawing.FillRoundedGradient(g, bounds, top, bottom, radius, LinearGradientMode.Vertical);
        if (_tone is KpiTone.Accent or KpiTone.Warning or KpiTone.Danger)
            UiDrawing.DrawRounded(g, new RectangleF(2.2f, 2.2f, Width - 4.4f, Height - 4.4f), Color.FromArgb(44, tone), radius - 1.6f, 2.2f);
        var border = ThemeColor.Blend(palette.CardBorder, tone, _tone is KpiTone.Normal or KpiTone.Muted ? 0.08 : 0.34);
        UiDrawing.DrawRounded(g, bounds, border, radius, 1f);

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

        // Optional sparkline on the right of the value area.
        var hasSpark = _history is not null && _history.Count > 0;
        var sparkW = hasSpark ? Math.Min(96, Math.Max(40, (int)(innerWidth * 0.34))) : 0;
        if (hasSpark)
        {
            var r = new RectangleF(Width - pad - sparkW, 34f, sparkW, Math.Min(30f, Math.Max(14f, Height - 66f)));
            SystemLivePaint.DrawSparkline(g, r, _history, tone);
        }
        // Big value, auto-shrinking so long values (e.g. "4.2 GB/s") still fit.
        var valueWidth = innerWidth - (hasSpark ? sparkW + 10 : 0);
        using (var valueFont = SystemLivePaint.FitFont(_value, 23f, 12f, FontStyle.Bold, valueWidth))
        using (var valueBrush = new SolidBrush(palette.TextPrimary))
        {
            var valueRect = new Rectangle(pad, 26, Math.Max(20, valueWidth), Math.Max(24, Height - 26 - 28));
            TextRenderer.DrawText(g, _value, valueFont, valueRect, palette.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
        using (var detailFont = new Font("Segoe UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point))
        {
            var detailColor = _tone == KpiTone.Muted ? palette.DisabledText : palette.TextSecondary;
            TextRenderer.DrawText(g, _detail, detailFont, new Rectangle(pad, Height - 27, innerWidth, 19), detailColor, SystemLivePaint.SingleLine | TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }
    }
}

/// <summary>
/// Responsive per-logical-core heat grid. Each tile shows the core label, a big rounded percent and a heat-coloured bar
/// (or tiny sparkline when History is supplied): calm accent for low load, amber at >= 65% (Warm), red at >= 85% (Hot)
/// with a soft glow. Columns: 8 at >= 900 px, 4 at >= 400 px, 2 below. AutoHeight (default, when Dock == None) sizes the
/// control to rows * 64 + gaps; otherwise call ComputeHeight(width) / GetPreferredSize and set Height yourself.
/// </summary>
internal sealed class SystemCoreGrid : SystemLiveControl
{
    public const int TileHeight = 64;
    public const int TileGap = 8;
    public const int WideMinWidth = 900;
    public const int NarrowMinWidth = 400;
    public const int WideColumns = 8;
    public const int NarrowColumns = 4;
    public const int TinyColumns = 2;
    public const int EmptyHeight = 76;
    private const int WarmPercent = 65;
    private const int HotPercent = 85;

    private CoreUsage[] _cores = Array.Empty<CoreUsage>();
    private bool _applyingHeight;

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
        SetAccessible(SummaryText(_cores), SummaryDescription(_cores), AccessibleRole.Grouping);
        ApplyAutoHeight();
        Invalidate();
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
        ApplyAutoHeight();
        Invalidate();
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var w = proposedSize.Width > 0 ? proposedSize.Width : (Width > 0 ? Width : 880);
        return new Size(w, ComputeHeight(w));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var palette = Palette;
        if (palette is null) { g.Clear(BackColor); return; }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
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
            var col = i % cols;
            var row = i / cols;
            var rect = new RectangleF(col * (tileW + gap), row * (TileHeight + gap), tileW, TileHeight);
            DrawTile(g, palette, rect, c);
        }
    }

    private static void DrawTile(Graphics g, ThemePalette palette, RectangleF rect, CoreUsage core)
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
        if (historyValid)
        {
            SystemLivePaint.DrawSparkline(g, new RectangleF(x, rect.Bottom - 20f, innerW, 12f), core.History, tone, fill: false);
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
        Invalidate();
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
        var sweep = SweepDegrees(_percent);
        var level = _percent.HasValue ? (CoreHeatLevel)(_percent.Value >= 85 ? 2 : (_percent.Value >= 65 ? 1 : 0)) : CoreHeatLevel.Calm;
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
/// auto-sizes the badge (default 24 px high, e.g. "LIVE · 0.5 s"). No timers or blinking.
/// </summary>
internal sealed class SystemLiveBadge : SystemLiveControl
{
    private const int BadgeHeight = 24;
    private string _text = "LIVE · 0.5 s";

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
