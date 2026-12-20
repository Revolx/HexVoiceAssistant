using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Themed slider used for the hands-free auto-endpoint (silence grace). The control paints its own track,
/// accent fill, thumb, hover/focus ring, current value and range hint from the active <see cref="ThemePalette"/>.
/// Mouse click/drag changes the value in steps; a native scroll bar carries the accessibility contract
/// (role Slider, RangeValuePattern, keyboard focus) and is kept out of view because this control does the painting.
/// Keyboard: Left/Right = -/+ SmallChange (250 ms), PageUp/PageDown = -/+ LargeChange (1 s), Home/End = min/max.
/// </summary>
internal sealed class ModernSlider : Control, IThemedControl
{
    private const int TrackInset = 12;
    private const int TrackHeight = 8;
    private const int ThumbSize = 20;
    private const int TrackCenterY = 36;
    private static readonly Font ValueFont = new("Segoe UI", 10.5F, FontStyle.Bold, GraphicsUnit.Point);
    private static readonly Font RangeFont = new("Segoe UI", 8.25F, FontStyle.Regular, GraphicsUnit.Point);

    private readonly Label _valueLabel = new() { AutoSize = true, UseMnemonic = false, Font = ValueFont };
    private readonly Label _rangeLabel = new() { AutoSize = true, UseMnemonic = false, Font = RangeFont };
    private readonly RangeBar _range;
    private ThemePalette? _palette;
    private Color _surface = SystemColors.Control;
    private int _minimum = 250;
    private int _maximum = 10000;
    private int _smallChange = 250;
    private int _largeChange = 1000;
    private int _value = 750;
    private bool _syncing;
    private bool _dragging;
    private bool _hover;

    /// <summary>Raised once per value change (mouse, keyboard, RangeValue or the Value setter).</summary>
    public event EventHandler? ValueChanged;

    public ModernSlider()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = false;
        Height = 74;
        AccessibleRole = AccessibleRole.Slider;
        AccessibleName = "Silence grace";

        _valueLabel.BackColor = Color.Transparent;
        Controls.Add(_valueLabel);
        _rangeLabel.BackColor = Color.Transparent;
        Controls.Add(_rangeLabel);

        // The native scroll bar is the keyboard focus target and the UIA Slider/RangeValue surface. It sits outside
        // the painted area so only the themed drawing is visible; Win32 still tab-focuses it and UIA still sees it.
        _range = new RangeBar
        {
            Location = new Point(-2400, -2400),
            Size = new Size(160, 24),
            TabStop = true,
            AccessibleRole = AccessibleRole.Slider,
            AccessibleName = "Silence grace",
        };
        _range.ValueChanged += OnRangeValueChanged;
        _range.GotFocus += (_, _) => Invalidate();
        _range.LostFocus += (_, _) => Invalidate();
        Controls.Add(_range);

        SyncRangeBounds();
        _range.Value = _value;
        UpdateLabels();
        PositionLabels();
    }

    public int Minimum
    {
        get => _minimum;
        set { _minimum = value; SyncRangeBounds(); NormalizeCurrent(); }
    }

    public int Maximum
    {
        get => _maximum;
        set { _maximum = value; SyncRangeBounds(); NormalizeCurrent(); }
    }

    public int SmallChange
    {
        get => _smallChange;
        set { _smallChange = Math.Max(1, value); _range.SmallChange = _smallChange; }
    }

    public int LargeChange
    {
        get => _largeChange;
        set { _largeChange = Math.Max(1, value); _range.LargeChange = _largeChange; }
    }

    /// <summary>Current value in milliseconds; always clamped to Minimum/Maximum and snapped to SmallChange.</summary>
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
            // Read back from the native range: if it refused an extreme value the visual and the setting stay in step.
            _value = Normalize(_range.Value);
            UpdateLabels();
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        _surface = surface;
        BackColor = surface;
        UpdateLabelColors();
        PositionLabels();
        Invalidate();
    }

    private void UpdateLabelColors()
    {
        var palette = _palette;
        if (palette is null) return;
        _valueLabel.ForeColor = Enabled ? palette.TextPrimary : palette.DisabledText;
        _rangeLabel.ForeColor = Enabled ? palette.TextSecondary : palette.DisabledText;
    }

    private void SyncRangeBounds()
    {
        _range.Minimum = _minimum;
        _range.Maximum = _maximum;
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
        UpdateLabels();
        Invalidate();
    }

    private int Normalize(int value)
    {
        var low = Math.Min(_minimum, _maximum);
        var high = Math.Max(_minimum, _maximum);
        var clamped = Math.Clamp(value, low, high);
        if (_smallChange <= 0) return clamped;
        var steps = (int)Math.Round((clamped - low) / (double)_smallChange, MidpointRounding.AwayFromZero);
        return Math.Clamp(low + (steps * _smallChange), low, high);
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
        if (normalized == _value)
        {
            UpdateLabels();
            Invalidate();
            return;
        }
        _value = normalized;
        UpdateLabels();
        Invalidate();
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateLabels()
    {
        var valueText = FormatValue(_value);
        if (!string.Equals(_valueLabel.Text, valueText, StringComparison.Ordinal)) _valueLabel.Text = valueText;
        var rangeText = FormatValue(Minimum) + " - " + FormatValue(Maximum);
        if (!string.Equals(_rangeLabel.Text, rangeText, StringComparison.Ordinal)) _rangeLabel.Text = rangeText;
        _range.AccessibleDescription = "Silence grace " + valueText + ". Range " + rangeText + ".";
        PositionLabels();
    }

    private static string FormatValue(int milliseconds) =>
        (milliseconds / 1000.0).ToString("0.##", CultureInfo.InvariantCulture) + " s";

    private void PositionLabels()
    {
        var valueSize = _valueLabel.PreferredSize;
        _valueLabel.Location = new Point(Math.Max(0, Width - valueSize.Width - 2), 0);
        _rangeLabel.Location = new Point(2, Math.Max(0, Height - _rangeLabel.PreferredSize.Height - 1));
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        PositionLabels();
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        _range.Enabled = Enabled;
        UpdateLabelColors();
        Invalidate();
    }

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
        var raw = Minimum + (int)Math.Round(fraction * (Maximum - Minimum));
        Value = raw;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // Normally the native range bar owns the keyboard; keep the control usable if focus lands on the surface.
        switch (e.KeyCode)
        {
            case Keys.Left: Value = _value - SmallChange; e.Handled = true; return;
            case Keys.Right: Value = _value + SmallChange; e.Handled = true; return;
            case Keys.PageUp: Value = _value - LargeChange; e.Handled = true; return;
            case Keys.PageDown: Value = _value + LargeChange; e.Handled = true; return;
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
        if (Width < 40 || Height < 50) return;

        var trackLeft = (float)TrackInset;
        var trackRight = Math.Max(trackLeft + 1f, Width - TrackInset);
        var centerY = (float)TrackCenterY;
        var trackRect = new RectangleF(trackLeft, centerY - (TrackHeight / 2f), trackRight - trackLeft, TrackHeight);
        var trackRadius = TrackHeight / 2f;
        var focused = _range.Focused && ShowFocusCues;
        var trackColor = !Enabled
            ? UiDrawing.Blend(palette.SwitchOff, _surface, 0.55)
            : _hover || _dragging ? UiDrawing.Blend(palette.SwitchOff, palette.TextSecondary, 0.18) : palette.SwitchOff;
        UiDrawing.FillRounded(g, trackRect, trackColor, trackRadius);
        UiDrawing.DrawRounded(g, trackRect, UiDrawing.Blend(trackColor, palette.TextPrimary, palette.IsDark ? 0.08 : 0.05), trackRadius, 1f);

        var fraction = _maximum > _minimum ? Math.Clamp((_value - _minimum) / (double)(_maximum - _minimum), 0d, 1d) : 0d;
        var thumbRadius = ThumbSize / 2f;
        var thumbCenterX = Math.Clamp(trackLeft + (float)(fraction * (trackRight - trackLeft)), trackLeft, trackRight);
        var fillWidth = Math.Max(0f, thumbCenterX - trackLeft);
        if (fillWidth > 0.5f)
        {
            var fillRect = new RectangleF(trackLeft, trackRect.Y, fillWidth, trackRect.Height);
            var fillColor = Enabled ? palette.Accent : UiDrawing.Blend(palette.Accent, _surface, 0.5);
            UiDrawing.FillRounded(g, fillRect, fillColor, trackRadius);
        }

        var thumbRect = new RectangleF(thumbCenterX - thumbRadius, centerY - thumbRadius, ThumbSize, ThumbSize);
        if (Enabled && (focused || _hover || _dragging))
        {
            var halo = RectangleF.Inflate(thumbRect, 5f, 5f);
            using var haloBrush = new SolidBrush(Color.FromArgb(focused ? 66 : 40, palette.Accent));
            g.FillEllipse(haloBrush, halo);
        }

        var thumbColor = Enabled ? palette.AccentText : UiDrawing.Blend(palette.AccentText, _surface, 0.5);
        using (var thumbBrush = new SolidBrush(thumbColor)) g.FillEllipse(thumbBrush, thumbRect);
        using (var thumbPen = new Pen(UiDrawing.Blend(palette.Accent, palette.AccentText, 0.22), 1.6f))
            g.DrawEllipse(thumbPen, thumbRect);

        // Small accent dot in the middle of the thumb keeps it readable on every palette.
        using (var dotBrush = new SolidBrush(Enabled ? palette.Accent : UiDrawing.Blend(palette.Accent, _surface, 0.5)))
            g.FillEllipse(dotBrush, thumbCenterX - 3f, centerY - 3f, 6f, 6f);

        if (focused)
        {
            var ring = new RectangleF(2f, centerY - 19f, Math.Max(8f, Width - 4f), 38f);
            UiDrawing.DrawRounded(g, ring, UiDrawing.Blend(_surface, palette.Accent, 0.92), 19f, 1.6f);
        }
    }

    /// <summary>
    /// Native scroll bar used only as the keyboard + UIA range carrier. Left/Right = SmallChange, PageUp/PageDown =
    /// LargeChange and Home/End reach exact Minimum/Maximum (a stock scroll bar's End stops a LargeChange short).
    /// </summary>
    private sealed class RangeBar : HScrollBar
    {
        private const int WmKeyDown = 0x0100;
        private const int WmKeyUp = 0x0101;

        private static bool IsSliderKey(Keys key) =>
            key is Keys.Left or Keys.Right or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End;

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
            var target = key switch
            {
                Keys.Home => Minimum,
                Keys.End => Maximum,
                Keys.Left => Value - SmallChange,
                Keys.Right => Value + SmallChange,
                Keys.PageUp => Value - LargeChange,
                Keys.PageDown => Value + LargeChange,
                _ => Value,
            };
            target = Math.Clamp(target, Minimum, Maximum);
            if (Value != target) Value = target;
            else Invalidate();
        }
    }
}
