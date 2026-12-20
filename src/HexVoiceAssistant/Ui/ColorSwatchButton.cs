using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Pill-shaped swatch button used by the custom accent editor. It paints the current colour (or a two-colour
/// gradient) behind the hex label, shows a focus ring, and opens the colour picker when clicked.
/// </summary>
internal sealed class ColorSwatchButton : Button, IThemedControl
{
    private ThemePalette? _palette;
    private Color _surface = SystemColors.Control;
    private Color _color = Color.White;
    private Color _gradientEnd = Color.Empty;
    private bool _showGradient;
    private bool _hovered;
    private bool _pressed;

    public ColorSwatchButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
        TabStop = true;
        Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point);
    }

    /// <summary>The primary (or only) colour shown in the swatch.</summary>
    public Color SwatchColor
    {
        get => _color;
        set { if (_color.ToArgb() != value.ToArgb()) { _color = value; Invalidate(); } }
    }

    /// <summary>Second colour, painted only when <see cref="ShowGradient"/> is true and it is not empty.</summary>
    public Color GradientEndColor
    {
        get => _gradientEnd;
        set { if (_gradientEnd.ToArgb() != value.ToArgb()) { _gradientEnd = value; Invalidate(); } }
    }

    public bool ShowGradient
    {
        get => _showGradient;
        set { if (_showGradient != value) { _showGradient = value; Invalidate(); } }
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
        if (_palette is null)
        {
            base.OnPaint(e);
            return;
        }

        var palette = _palette;
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(_surface);

        var bounds = new RectangleF(0.5f, 0.5f, Math.Max(0f, Width - 1f), Math.Max(0f, Height - 1f));
        var radius = UiDrawing.PillRadius(Math.Max(0f, Height - 1f));
        var first = _color;
        var second = _showGradient && !_gradientEnd.IsEmpty ? _gradientEnd : _color;
        if (!Enabled)
        {
            first = UiDrawing.Blend(first, _surface, 0.5);
            second = UiDrawing.Blend(second, _surface, 0.5);
        }
        if (_showGradient && !_gradientEnd.IsEmpty && Enabled)
            UiDrawing.FillRoundedGradient(graphics, bounds, first, second, radius, LinearGradientMode.Horizontal);
        else
            UiDrawing.FillRounded(graphics, bounds, first, radius);

        var border = Enabled
            ? UiDrawing.Blend(palette.CardBorder, palette.TextPrimary, _hovered || _pressed ? 0.55 : 0.22)
            : UiDrawing.Blend(palette.CardBorder, _surface, 0.35);
        UiDrawing.DrawRounded(graphics, bounds, border, radius, _hovered ? 1.5f : 1f);

        // The hex label uses whichever ink reads on the swatch (both ends when it is a gradient).
        var ink = ThemeColor.ChooseInk(first, second);
        var textBounds = new Rectangle(10, 0, Math.Max(0, Width - 20), Height);
        TextRenderer.DrawText(
            graphics, Text, Font, textBounds, ink,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

        if (Focused && ShowFocusCues)
        {
            var focus = Enabled ? palette.Accent : palette.DisabledText;
            UiDrawing.DrawRounded(
                graphics,
                new RectangleF(2f, 2f, Math.Max(0f, Width - 4f), Math.Max(0f, Height - 4f)),
                UiDrawing.Blend(_surface, focus, 0.85),
                Math.Max(2f, radius - 2f),
                1.5f);
        }
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; _pressed = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _pressed = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
}
