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
internal sealed class SystemGraphControl : Control, IThemedControl
{
    private readonly double[] _samples;
    private int _count;
    private ThemePalette? _palette;
    private Color _surface = Color.Empty;
    private string _name = "Usage history";
    private string _unit = "%";
    private string _placeholder = "Collecting...";

    public SystemGraphControl(int capacity = 60)
    {
        _samples = new double[Math.Max(2, capacity)];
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
        _count = Math.Min(_samples.Length, values.Count);
        for (var i = 0; i < _count; i++) _samples[i] = Math.Clamp(values[i], 0.0, 100.0);
        UpdateAccessibility();
        Invalidate();
    }

    private void UpdateAccessibility()
    {
        if (_count == 0)
        {
            AccessibleDescription = "No samples yet; collecting.";
            return;
        }
        double min = _samples[0], max = _samples[0], sum = 0;
        for (var i = 0; i < _count; i++) { min = Math.Min(min, _samples[i]); max = Math.Max(max, _samples[i]); sum += _samples[i]; }
        var inv = CultureInfo.InvariantCulture;
        AccessibleDescription = string.Format(inv, "Current {0:0.#}{4}, average {1:0.#}{4}, min {2:0.#}{4}, max {3:0.#}{4} over the last {5} seconds.",
            _samples[_count - 1], sum / _count, min, max, _unit, _count);
    }

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        _surface = surface;
        BackColor = surface;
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
        g.Clear(_surface);
        var left = 1; var right = Math.Max(left + 1, Width - 2);
        var top = 5; var bottom = Math.Max(top + 4, Height - 3);
        var plotHeight = bottom - top;

        // Subtle 25/50/75% guide lines and a floor line - low-contrast so the accent line stays dominant.
        using (var gridPen = new Pen(Color.FromArgb(palette.IsDark ? 26 : 34, palette.TextSecondary), 1f))
        {
            gridPen.DashStyle = DashStyle.Dot;
            for (var q = 1; q <= 4; q++)
            {
                var y = bottom - (int)Math.Round(plotHeight * (q / 4.0));
                g.DrawLine(gridPen, left, y, right, y);
            }
        }

        if (_count == 0)
        {
            using var font = new Font("Segoe UI", 8.75F, FontStyle.Regular, GraphicsUnit.Point);
            using var brush = new SolidBrush(palette.TextSecondary);
            var size = g.MeasureString(_placeholder, font);
            g.DrawString(_placeholder, font, brush, (Width - size.Width) / 2f, (Height - size.Height) / 2f);
            return;
        }

        var slots = Math.Max(1, _samples.Length - 1);
        var points = new PointF[_count];
        for (var i = 0; i < _count; i++)
        {
            var x = left + (right - left) * (i / (float)slots);
            var y = bottom - (float)(plotHeight * (_samples[i] / 100.0));
            points[i] = new PointF(x, y);
        }

        // Soft area fill under the line (transparent accent fading toward the floor).
        using (var area = new GraphicsPath())
        {
            area.AddLines(points);
            area.AddLine(points[_count - 1].X, bottom, points[0].X, bottom);
            area.CloseFigure();
            using var fill = new LinearGradientBrush(
                new Point(0, top), new Point(0, bottom),
                Color.FromArgb(palette.IsDark ? 70 : 58, palette.Accent),
                Color.FromArgb(palette.IsDark ? 5 : 6, palette.Accent));
            g.FillPath(fill, area);
        }

        using (var linePen = new Pen(palette.Accent, 2f))
        {
            linePen.LineJoin = LineJoin.Round;
            linePen.StartCap = LineCap.Round;
            linePen.EndCap = LineCap.Round;
            if (_count > 1) g.DrawLines(linePen, points);
            using var dot = new SolidBrush(palette.Accent);
            var last = points[_count - 1];
            g.FillEllipse(dot, last.X - 2.5f, last.Y - 2.5f, 5f, 5f);
        }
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
