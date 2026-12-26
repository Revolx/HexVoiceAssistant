using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Compact 0-100 themed slider for the Home Quick controls card (brightness, volume). It mirrors ModernSlider's
/// accessibility contract: a native off-screen HScrollBar is the UIA Slider/RangeValue + keyboard focus target
/// (Left/Right = ±SmallChange, PageUp/Down = ±LargeChange, Home/End = min/max), while this control paints the track
/// and thumb. The visible value label is supplied by the card (e.g. 'Brightness: 72%'), so percentages stay in
/// one place. Programmatic Value sets raise ValueChanged; callers guard with a syncing flag so reads never write DDC.
/// </summary>
internal sealed class QuickPercentSlider : Control, IThemedControl
{
    private const int TrackInset = 12;
    private const int TrackHeight = 8;
    private const int ThumbSize = 18;
    private readonly Label _noLabel = new() { Visible = false };
    private readonly QuickRangeBar _range;
    private ThemePalette? _palette;
    private Color _surface = SystemColors.Control;
    private int _minimum;
    private int _maximum = 100;
    private int _smallChange = 1;
    private int _largeChange = 10;
    private int _value;
    private bool _syncing;
    private bool _dragging;
    private bool _hover;

    public event EventHandler? ValueChanged;

    public QuickPercentSlider()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = false;
        Height = 40;
        AccessibleRole = AccessibleRole.Slider;
        AccessibleName = "Slider";
        _range = new QuickRangeBar
        {
            Location = new Point(-2400, -2400),
            Size = new Size(160, 24),
            TabStop = true,
            AccessibleRole = AccessibleRole.Slider,
            AccessibleName = "Slider",
        };
        _range.ValueChanged += OnRangeValueChanged;
        _range.GotFocus += (_, _) => Invalidate();
        _range.LostFocus += (_, _) => Invalidate();
        Controls.Add(_range);
        SyncRangeBounds();
        _range.Value = _value;
    }

    public int Minimum { get => _minimum; set { _minimum = Math.Max(0, value); SyncRangeBounds(); NormalizeCurrent(); } }
    public int Maximum { get => _maximum; set { _maximum = Math.Max(_minimum, value); SyncRangeBounds(); NormalizeCurrent(); } }
    public int SmallChange { get => _smallChange; set { _smallChange = Math.Max(1, value); _range.SmallChange = _smallChange; } }
    public int LargeChange { get => _largeChange; set { _largeChange = Math.Max(1, value); _range.LargeChange = _largeChange; } }

    public int Value
    {
        get => _value;
        set
        {
            var normalized = Normalize(value);
            if (normalized == _value) return;
            _syncing = true;
            try { if (_range.Value != normalized) _range.Value = normalized; }
            finally { _syncing = false; }
            _value = Normalize(_range.Value);
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Sets the UIA name on both the host control and the native RangeValue provider.</summary>
    public void SetAccessibleName(string name)
    {
        AccessibleName = name;
        _range.AccessibleName = name;
        _range.AccessibleDescription = name + " slider, 0 to 100 percent.";
        _noLabel.AccessibleName = name;
    }

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        _surface = surface;
        BackColor = surface;
        Invalidate();
    }

    private void SyncRangeBounds()
    {
        _range.Minimum = Math.Min(_minimum, _maximum);
        _range.Maximum = Math.Max(_minimum, _maximum);
        _range.SmallChange = _smallChange;
        _range.LargeChange = _largeChange;
    }

    private void NormalizeCurrent()
    {
        var normalized = Normalize(_value);
        if (normalized == _value) return;
        _value = normalized;
        _syncing = true;
        try { _range.Value = normalized; } finally { _syncing = false; }
        Invalidate();
    }

    private int Normalize(int value)
    {
        var low = Math.Min(_minimum, _maximum);
        var high = Math.Max(_minimum, _maximum);
        var clamped = Math.Clamp(value, low, high);
        if (_smallChange <= 0) return clamped;
        var steps = (int)Math.Round((clamped - low) / (double)_smallChange, MidpointRounding.AwayFromZero);
        return Math.Clamp(low + steps * _smallChange, low, high);
    }

    private void OnRangeValueChanged(object? sender, EventArgs e)
    {
        if (_syncing) return;
        var normalized = Normalize(_range.Value);
        if (normalized != _range.Value)
        {
            _syncing = true;
            try { _range.Value = normalized; } finally { _syncing = false; }
        }
        if (normalized == _value) { Invalidate(); return; }
        _value = normalized;
        Invalidate();
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); _range.Enabled = Enabled; Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Enabled || e.Button != MouseButtons.Left) return;
        _dragging = true;
        Capture = true;
        if (!_range.Focused) _range.Focus();
        SetValueFromX(e.X);
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging) SetValueFromX(e.X);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_dragging) return;
        _dragging = false;
        Capture = false;
        Invalidate();
    }

    private void SetValueFromX(int x)
    {
        var left = TrackInset;
        var right = Math.Max(left + 1, Width - TrackInset);
        var fraction = Math.Clamp((x - left) / (double)(right - left), 0d, 1d);
        Value = Minimum + (int)Math.Round(fraction * (Maximum - Minimum));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Left: Value = _value - _smallChange; e.Handled = true; return;
            case Keys.Right: Value = _value + _smallChange; e.Handled = true; return;
            case Keys.PageUp: Value = _value - _largeChange; e.Handled = true; return;
            case Keys.PageDown: Value = _value + _largeChange; e.Handled = true; return;
            case Keys.Home: Value = Minimum; e.Handled = true; return;
            case Keys.End: Value = Maximum; e.Handled = true; return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var palette = _palette;
        if (palette is null) { base.OnPaint(e); return; }
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(_surface);
        if (Width < 40 || Height < 24) return;
        var trackLeft = (float)TrackInset;
        var trackRight = Math.Max(trackLeft + 1f, Width - TrackInset);
        var centerY = Height / 2f;
        var trackRect = new RectangleF(trackLeft, centerY - TrackHeight / 2f, trackRight - trackLeft, TrackHeight);
        var radius = TrackHeight / 2f;
        var focused = _range.Focused && ShowFocusCues;
        var trackColor = !Enabled ? UiDrawing.Blend(palette.SwitchOff, _surface, 0.55)
            : _hover || _dragging ? UiDrawing.Blend(palette.SwitchOff, palette.TextSecondary, 0.18) : palette.SwitchOff;
        UiDrawing.FillRounded(g, trackRect, trackColor, radius);
        UiDrawing.DrawRounded(g, trackRect, UiDrawing.Blend(trackColor, palette.TextPrimary, palette.IsDark ? 0.08f : 0.05f), radius, 1f);
        var fraction = _maximum > _minimum ? Math.Clamp((_value - _minimum) / (double)(_maximum - _minimum), 0d, 1d) : 0d;
        var thumbRadius = ThumbSize / 2f;
        var thumbCenterX = Math.Clamp(trackLeft + (float)(fraction * (trackRight - trackLeft)), trackLeft, trackRight);
        var fillWidth = Math.Max(0f, thumbCenterX - trackLeft);
        if (fillWidth > 0.5f)
        {
            var fillColor = Enabled ? palette.Accent : UiDrawing.Blend(palette.Accent, _surface, 0.5f);
            UiDrawing.FillRounded(g, new RectangleF(trackLeft, trackRect.Y, fillWidth, trackRect.Height), fillColor, radius);
        }
        var thumbRect = new RectangleF(thumbCenterX - thumbRadius, centerY - thumbRadius, ThumbSize, ThumbSize);
        if (Enabled && (focused || _hover || _dragging))
        {
            using var haloBrush = new SolidBrush(Color.FromArgb(focused ? 66 : 40, palette.Accent));
            g.FillEllipse(haloBrush, RectangleF.Inflate(thumbRect, 5f, 5f));
        }
        var thumbColor = Enabled ? palette.AccentText : UiDrawing.Blend(palette.AccentText, _surface, 0.5f);
        using (var thumbBrush = new SolidBrush(thumbColor)) g.FillEllipse(thumbBrush, thumbRect);
        using (var thumbPen = new Pen(UiDrawing.Blend(palette.Accent, palette.AccentText, 0.22f), 1.6f)) g.DrawEllipse(thumbPen, thumbRect);
        using (var dotBrush = new SolidBrush(Enabled ? palette.Accent : UiDrawing.Blend(palette.Accent, _surface, 0.5f)))
            g.FillEllipse(dotBrush, thumbCenterX - 3f, centerY - 3f, 6f, 6f);
        if (focused) UiDrawing.DrawRounded(g, new RectangleF(2f, centerY - 16f, Math.Max(8f, Width - 4f), 32f), UiDrawing.Blend(_surface, palette.Accent, 0.92f), 16f, 1.6f);
    }

    private sealed class QuickRangeBar : HScrollBar
    {
        private const int WmKeyDown = 0x0100;
        private const int WmKeyUp = 0x0101;
        private static bool IsSliderKey(Keys key) => key is Keys.Left or Keys.Right or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End;
        protected override void WndProc(ref Message m)
        {
            if ((m.Msg == WmKeyDown || m.Msg == WmKeyUp) && IsSliderKey((Keys)(int)m.WParam))
            {
                if (m.Msg == WmKeyDown) ApplySliderKey((Keys)(int)m.WParam);
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }
        private void ApplySliderKey(Keys key)
        {
            var target = key switch { Keys.Home => Minimum, Keys.End => Maximum, Keys.Left => Value - SmallChange, Keys.Right => Value + SmallChange, Keys.PageUp => Value - LargeChange, Keys.PageDown => Value + LargeChange, _ => Value };
            target = Math.Clamp(target, Minimum, Maximum);
            if (Value != target) Value = target; else Invalidate();
        }
    }
}
