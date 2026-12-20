using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// HSV colour wheel for the colour picker: a hue ring around a saturation/brightness square. Click or drag the
/// ring to change hue, click or drag the square for saturation/brightness. The wheel is focusable and handles
/// its own arrow keys: Left/Right adjust hue, Up/Down adjust brightness, Shift+Left/Right or Shift+Up/Down
/// adjust saturation. The ring is cached as a bitmap so dragging stays smooth.
/// </summary>
internal sealed class ColorWheelControl : Control
{
    private const float RingThickness = 24f;
    private const float RingGap = 6f;
    private const float HueStep = 2f;
    private const float SaturationStep = 0.04f;
    private const float ValueStep = 0.04f;

    private ThemePalette _palette = ThemeCatalog.Resolve("Dark", systemPrefersDark: true);
    private Color _surface = Color.FromArgb(255, 0x18, 0x19, 0x1D);
    private double _hue;
    private double _saturation;
    private double _value = 1d;
    private Bitmap? _ringCache;
    private bool _draggingRing;
    private bool _draggingSquare;

    public ColorWheelControl()
    {
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Cross;
        BackColor = _surface;
        Size = new Size(264, 264);
        Text = "Colour wheel";
        AccessibleName = "Colour wheel";
        AccessibleRole = AccessibleRole.Slider;
        AccessibleDescription = "Hue ring and saturation/brightness square. Drag to pick a colour. Keyboard: Left and Right adjust hue, Up and Down adjust brightness, Shift with Left/Right or Up/Down adjusts saturation.";
    }

    public event EventHandler? ColorChanged;

    public Color SelectedColor => ThemeColor.HsvToRgb(_hue, _saturation, _value);

    /// <summary>
    /// WinForms' default accessibility object for a custom-painted Control does not surface AccessibleName,
    /// Role or focusability, so expose the wheel explicitly for screen readers and the UI harness.
    /// </summary>
    protected override AccessibleObject CreateAccessibilityInstance() => new WheelAccessibleObject(this);

    private sealed class WheelAccessibleObject : ControlAccessibleObject
    {
        private readonly ColorWheelControl _owner;

        public WheelAccessibleObject(ColorWheelControl owner) : base(owner)
        {
            _owner = owner;
        }

        public override string? Name
        {
            get => "Colour wheel";
            set { }
        }

        public override string? Description => _owner.AccessibleDescription;

        public override AccessibleRole Role => AccessibleRole.Slider;

        public override AccessibleStates State
        {
            get
            {
                var state = AccessibleStates.Focusable;
                if (_owner.Focused) state |= AccessibleStates.Focused;
                return state;
            }
        }

        public override string? Value
        {
            get => ThemeColor.ToHex(_owner.SelectedColor);
            set { }
        }
    }

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        _surface = surface;
        BackColor = surface;
        ClearRingCache();
        Invalidate();
    }

    /// <summary>Moves the wheel to the HSV equivalent of the supplied RGB colour.</summary>
    public void SetColor(Color color)
    {
        ThemeColor.RgbToHsv(color, out var hue, out var saturation, out var value);
        SetHsv(hue, saturation, value);
    }

    /// <summary>Sets the wheel from HSV components (hue degrees, saturation/value 0-1) and raises ColorChanged.</summary>
    public void SetHsv(double hue, double saturation, double value)
    {
        _hue = ((hue % 360d) + 360d) % 360d;
        _saturation = Math.Clamp(saturation, 0d, 1d);
        _value = Math.Clamp(value, 0d, 1d);
        Invalidate();
        ColorChanged?.Invoke(this, EventArgs.Empty);
    }

    private float CenterX => Width / 2f;
    private float CenterY => Height / 2f;
    private float OuterRadius => Math.Max(4f, (Math.Min(Width, Height) / 2f) - 3f);
    private float InnerRadius => Math.Max(8f, OuterRadius - RingThickness - RingGap);
    private float SquareSide => Math.Max(24f, InnerRadius * 1.41421356f * 0.90f);
    private float HueMarkerRadius => (OuterRadius + InnerRadius) / 2f;

    private RectangleF SquareBounds
    {
        get
        {
            var side = SquareSide;
            return new RectangleF(CenterX - (side / 2f), CenterY - (side / 2f), side, side);
        }
    }

    private static double NormalizeDegrees(double degrees)
    {
        degrees %= 360d;
        return degrees < 0d ? degrees + 360d : degrees;
    }

    private bool TryRingHue(Point point, out double hue)
    {
        var dx = point.X - CenterX;
        var dy = point.Y - CenterY;
        var distance = Math.Sqrt((dx * dx) + (dy * dy));
        hue = 0d;
        if (distance < InnerRadius - 3f || distance > OuterRadius + 3f) return false;
        hue = NormalizeDegrees(Math.Atan2(dy, dx) * 180d / Math.PI);
        return true;
    }

    private void SetSvFromPoint(Point point)
    {
        var rect = SquareBounds;
        var saturation = Math.Clamp((point.X - rect.X) / rect.Width, 0d, 1d);
        var value = 1d - Math.Clamp((point.Y - rect.Y) / rect.Height, 0d, 1d);
        SetHsv(_hue, saturation, value);
    }

    private void SetHueFromPoint(Point point)
    {
        var dx = point.X - CenterX;
        var dy = point.Y - CenterY;
        SetHsv(NormalizeDegrees(Math.Atan2(dy, dx) * 180d / Math.PI), _saturation, _value);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        var code = keyData & Keys.KeyCode;
        if (code is Keys.Left or Keys.Right or Keys.Up or Keys.Down) return true;
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var shift = e.Shift;
        var handled = true;
        switch (e.KeyCode)
        {
            case Keys.Left:
                if (shift) SetHsv(_hue, _saturation - SaturationStep, _value);
                else SetHsv(_hue - HueStep, _saturation, _value);
                break;
            case Keys.Right:
                if (shift) SetHsv(_hue, _saturation + SaturationStep, _value);
                else SetHsv(_hue + HueStep, _saturation, _value);
                break;
            case Keys.Up:
                if (shift) SetHsv(_hue, _saturation + SaturationStep, _value);
                else SetHsv(_hue, _saturation, _value + ValueStep);
                break;
            case Keys.Down:
                if (shift) SetHsv(_hue, _saturation - SaturationStep, _value);
                else SetHsv(_hue, _saturation, _value - ValueStep);
                break;
            default:
                handled = false;
                break;
        }
        if (handled)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
        else
        {
            base.OnKeyDown(e);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        if (SquareBounds.Contains(e.Location))
        {
            _draggingSquare = true;
            _draggingRing = false;
            Capture = true;
            SetSvFromPoint(e.Location);
        }
        else if (TryRingHue(e.Location, out var hue))
        {
            _draggingRing = true;
            _draggingSquare = false;
            Capture = true;
            SetHsv(hue, _saturation, _value);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_draggingSquare) SetSvFromPoint(e.Location);
        else if (_draggingRing) SetHueFromPoint(e.Location);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _draggingSquare = false;
        _draggingRing = false;
        Capture = false;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ClearRingCache();
    }

    private void ClearRingCache()
    {
        _ringCache?.Dispose();
        _ringCache = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ClearRingCache();
        base.Dispose(disposing);
    }

    private void EnsureRingCache()
    {
        var width = Math.Max(1, Width);
        var height = Math.Max(1, Height);
        if (_ringCache is not null && _ringCache.Width == width && _ringCache.Height == height) return;
        ClearRingCache();
        _ringCache = new Bitmap(width, height);
        using var graphics = Graphics.FromImage(_ringCache);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(_surface);

        var outer = OuterRadius;
        var inner = InnerRadius;
        var cx = CenterX;
        var cy = CenterY;
        const float step = 1.5f;
        const float overlap = 0.45f;
        for (var angle = 0f; angle < 360f; angle += step)
        {
            var hue = angle + (step / 2f);
            using var wedge = new GraphicsPath();
            wedge.AddArc(cx - outer, cy - outer, outer * 2f, outer * 2f, angle - overlap, step + (overlap * 2f));
            wedge.AddArc(cx - inner, cy - inner, inner * 2f, inner * 2f, angle + step + overlap, -(step + (overlap * 2f)));
            wedge.CloseFigure();
            using var brush = new SolidBrush(ThemeColor.HsvToRgb(hue, 1d, 1d));
            graphics.FillPath(brush, wedge);
        }

        var rim = UiDrawing.Blend(_surface, _palette.TextPrimary, 0.18f);
        using var rimPen = new Pen(rim, 1f);
        graphics.DrawEllipse(rimPen, cx - outer, cy - outer, outer * 2f, outer * 2f);
        graphics.DrawEllipse(rimPen, cx - inner, cy - inner, inner * 2f, inner * 2f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(_surface);
        EnsureRingCache();
        if (_ringCache is not null) graphics.DrawImageUnscaled(_ringCache, 0, 0);

        var square = SquareBounds;
        var hueColor = ThemeColor.HsvToRgb(_hue, 1d, 1d);
        var state = graphics.Save();
        try
        {
            using var clip = UiDrawing.RoundedRect(square, 6f);
            graphics.SetClip(clip, CombineMode.Intersect);
            var fillRect = new RectangleF(square.X - 1f, square.Y - 1f, square.Width + 2f, square.Height + 2f);
            using (var saturation = new LinearGradientBrush(fillRect, Color.White, hueColor, LinearGradientMode.Horizontal))
                graphics.FillRectangle(saturation, fillRect);
            using (var brightness = new LinearGradientBrush(fillRect, Color.FromArgb(0, 0, 0, 0), Color.Black, LinearGradientMode.Vertical))
                graphics.FillRectangle(brightness, fillRect);
        }
        finally
        {
            graphics.Restore(state);
        }
        UiDrawing.DrawRounded(graphics, square, UiDrawing.Blend(_surface, _palette.TextPrimary, 0.24f), 6f, 1f);

        // Hue marker on the ring.
        var angle = _hue * Math.PI / 180d;
        var hx = CenterX + (float)(Math.Cos(angle) * HueMarkerRadius);
        var hy = CenterY + (float)(Math.Sin(angle) * HueMarkerRadius);
        using (var halo = new SolidBrush(Color.FromArgb(110, 0, 0, 0))) graphics.FillEllipse(halo, hx - 9f, hy - 9f, 18f, 18f);
        using (var fill = new SolidBrush(hueColor)) graphics.FillEllipse(fill, hx - 7f, hy - 7f, 14f, 14f);
        using (var ring = new Pen(Color.White, 2f)) graphics.DrawEllipse(ring, hx - 7f, hy - 7f, 14f, 14f);
        using (var outline = new Pen(Color.FromArgb(170, 0, 0, 0), 1f)) graphics.DrawEllipse(outline, hx - 8.5f, hy - 8.5f, 17f, 17f);

        // Saturation/value marker inside the square.
        var sx = square.X + (float)(_saturation * square.Width);
        var sy = square.Y + (float)((1d - _value) * square.Height);
        using (var shade = new Pen(Color.FromArgb(170, 0, 0, 0), 3.5f)) graphics.DrawEllipse(shade, sx - 6f, sy - 6f, 12f, 12f);
        using (var marker = new Pen(Color.White, 2f)) graphics.DrawEllipse(marker, sx - 6f, sy - 6f, 12f, 12f);

        if (Focused && ShowFocusCues)
            UiDrawing.DrawRounded(graphics, new RectangleF(1f, 1f, Width - 2f, Height - 2f), _palette.Accent, 12f, 2f);
    }
}
