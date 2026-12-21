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
    /// <summary>Accessible description on the gradient-end swatch while the gradient is off (second colour disabled).</summary>
    internal const string GradientOffDescription = "Gradient is off; turn on Gradient (two colours) to choose the second colour.";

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
        var textBounds = new Rectangle(10, 0, Math.Max(0, Width - 20), Height);
        const TextFormatFlags labelFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        if (!Enabled)
        {
            // Unmistakably off: a neutral grey pill (no colour or gradient), muted grey label and low-contrast grey border.
            // The owner sets Text to "Off" while disabled so it can never be mistaken for an enabled colour swatch.
            var greyFill = NeutralGrey(UiDrawing.Blend(_surface, palette.TextPrimary, 0.18));
            UiDrawing.FillRounded(graphics, bounds, greyFill, radius);
            UiDrawing.DrawRounded(graphics, bounds, NeutralGrey(UiDrawing.Blend(palette.CardBorder, _surface, 0.25)), radius, 1f);
            var disabledInk = NeutralGrey(UiDrawing.Blend(palette.DisabledText, greyFill, 0.10));
            TextRenderer.DrawText(graphics, Text, Font, textBounds, disabledInk, labelFlags);
            if (Focused && ShowFocusCues)
            {
                UiDrawing.DrawRounded(
                    graphics,
                    new RectangleF(2f, 2f, Math.Max(0f, Width - 4f), Math.Max(0f, Height - 4f)),
                    UiDrawing.Blend(_surface, palette.DisabledText, 0.85),
                    Math.Max(2f, radius - 2f),
                    1.5f);
            }
            return;
        }

        var first = _color;
        var second = _showGradient && !_gradientEnd.IsEmpty ? _gradientEnd : _color;
        if (_showGradient && !_gradientEnd.IsEmpty)
            UiDrawing.FillRoundedGradient(graphics, bounds, first, second, radius, LinearGradientMode.Horizontal);
        else
            UiDrawing.FillRounded(graphics, bounds, first, radius);

        var border = UiDrawing.Blend(palette.CardBorder, palette.TextPrimary, _hovered || _pressed ? 0.55 : 0.22);
        UiDrawing.DrawRounded(graphics, bounds, border, radius, _hovered ? 1.5f : 1f);

        // The hex label uses whichever ink reads on the swatch (both ends when it is a gradient).
        var ink = ThemeColor.ChooseInk(first, second);
        TextRenderer.DrawText(graphics, Text, Font, textBounds, ink, labelFlags);

        if (Focused && ShowFocusCues)
        {
            UiDrawing.DrawRounded(
                graphics,
                new RectangleF(2f, 2f, Math.Max(0f, Width - 4f), Math.Max(0f, Height - 4f)),
                UiDrawing.Blend(_surface, palette.Accent, 0.85),
                Math.Max(2f, radius - 2f),
                1.5f);
        }
    }

    /// <summary>Fully desaturates a colour to a neutral grey (same luminance) for the unmistakable disabled swatch.</summary>
    internal static Color NeutralGrey(Color colour)
    {
        var level = Math.Clamp((int)Math.Round((0.299 * colour.R) + (0.587 * colour.G) + (0.114 * colour.B)), 0, 255);
        return Color.FromArgb(colour.A, level, level, level);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; _pressed = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _pressed = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
}
