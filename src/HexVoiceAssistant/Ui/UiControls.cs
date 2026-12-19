using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal interface IThemedControl
{
    void ApplyTheme(ThemePalette palette, Color surface);
}

internal enum ButtonKind
{
    Primary,
    Secondary,
    Ghost,
    Link,
    DangerSubtle,
    Danger,
}

internal sealed class ModernButton : Button, IThemedControl
{
    private ThemePalette? _palette;
    private Color _surface = SystemColors.Control;
    private bool _hovered;
    private bool _pressed;

    public ButtonKind Kind { get; set; } = ButtonKind.Secondary;

    public ModernButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
        TabStop = true;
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

        Color fill;
        Color text;
        Color? border = null;
        if (!Enabled)
        {
            fill = Kind is ButtonKind.Ghost or ButtonKind.Link or ButtonKind.DangerSubtle ? _surface : palette.SecondaryButtonBackground;
            text = palette.DisabledText;
        }
        else
        {
            switch (Kind)
            {
                case ButtonKind.Primary:
                    fill = _pressed ? palette.AccentPressed : _hovered ? palette.AccentHover : palette.Accent;
                    text = palette.AccentText;
                    break;
                case ButtonKind.Ghost:
                    fill = _pressed ? palette.SelectedBackground : _hovered ? palette.HoverBackground : _surface;
                    text = palette.TextPrimary;
                    break;
                case ButtonKind.Link:
                    fill = _pressed ? palette.SelectedBackground : _hovered ? palette.HoverBackground : _surface;
                    text = palette.Accent;
                    break;
                case ButtonKind.DangerSubtle:
                    fill = _pressed ? UiDrawing.Blend(_surface, palette.Danger, 0.26) :
                        _hovered ? UiDrawing.Blend(_surface, palette.Danger, 0.16) : _surface;
                    text = palette.Danger;
                    border = UiDrawing.Blend(_surface, palette.Danger, 0.55);
                    break;
                case ButtonKind.Danger:
                    fill = _pressed ? UiDrawing.Blend(palette.Danger, Color.Black, 0.25) :
                        _hovered ? UiDrawing.Blend(palette.Danger, Color.Black, 0.12) : palette.Danger;
                    text = Color.White;
                    break;
                default:
                    fill = _pressed ? UiDrawing.Blend(palette.SecondaryButtonHover, palette.TextPrimary, palette.IsDark ? 0.10 : 0.06) :
                        _hovered ? palette.SecondaryButtonHover : palette.SecondaryButtonBackground;
                    text = palette.SecondaryButtonText;
                    break;
            }
        }

        var bounds = new RectangleF(0, 0, Width, Height);
        UiDrawing.FillRounded(graphics, bounds, fill, 10f);
        if (border is not null) UiDrawing.DrawRounded(graphics, new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), border.Value, 10f, 1f);

        var textBounds = new Rectangle(10, 0, Math.Max(0, Width - 20), Height);
        TextRenderer.DrawText(
            graphics,
            Text,
            Font,
            textBounds,
            text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

        if (Focused && ShowFocusCues)
        {
            var focusColor = Kind == ButtonKind.Primary ? palette.AccentText : Kind == ButtonKind.Danger ? Color.White : palette.Accent;
            UiDrawing.DrawRounded(graphics, new RectangleF(2f, 2f, Width - 4f, Height - 4f), UiDrawing.Blend(_surface, focusColor, 0.7), 8f, 1.5f);
        }
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; _pressed = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _pressed = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
}

internal sealed class NavButton : Button, IThemedControl
{
    private static readonly Font GlyphFont = new("Segoe MDL2 Assets", 13.5F, FontStyle.Regular, GraphicsUnit.Point);
    private ThemePalette? _palette;
    private Color _surface = SystemColors.Control;
    private bool _hovered;
    private bool _pressed;
    private bool _selected;
    private bool _showBadge;

    public string Glyph { get; set; } = string.Empty;

    public bool Selected
    {
        get => _selected;
        set { if (_selected != value) { _selected = value; Invalidate(); } }
    }

    public bool ShowBadge
    {
        get => _showBadge;
        set { if (_showBadge != value) { _showBadge = value; Invalidate(); } }
    }

    public NavButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
        TabStop = true;
        Font = new Font("Segoe UI", 10F, FontStyle.Regular, GraphicsUnit.Point);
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

        var fill = _selected ? palette.SelectedBackground : _pressed ? palette.SelectedBackground : _hovered ? palette.HoverBackground : _surface;
        if (fill != _surface) UiDrawing.FillRounded(graphics, new RectangleF(0, 0, Width, Height), fill, 12f);

        var glyphBounds = new Rectangle(14, 0, 24, Height);
        TextRenderer.DrawText(
            graphics,
            Glyph,
            GlyphFont,
            glyphBounds,
            _selected ? palette.Accent : palette.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

        var labelBounds = new Rectangle(46, 0, Math.Max(0, Width - (ShowBadge ? 74 : 58)), Height);
        TextRenderer.DrawText(
            graphics,
            Text,
            Font,
            labelBounds,
            _selected ? palette.TextPrimary : palette.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

        if (ShowBadge)
        {
            using var brush = new SolidBrush(palette.Accent);
            graphics.FillEllipse(brush, Width - 18f, (Height / 2f) - 4f, 8f, 8f);
        }

        if (Focused && ShowFocusCues)
        {
            UiDrawing.DrawRounded(graphics, new RectangleF(2f, 2f, Width - 4f, Height - 4f), UiDrawing.Blend(_surface, palette.Accent, 0.75), 10f, 1.5f);
        }
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; _pressed = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _pressed = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
}

internal sealed class ToggleSwitch : CheckBox, IThemedControl
{
    private ThemePalette? _palette;
    private Color _surface = SystemColors.Control;

    public ToggleSwitch()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoSize = false;
        Size = new Size(46, 26);
        Text = string.Empty;
        Appearance = Appearance.Normal;
        FlatStyle = FlatStyle.Flat;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
        TabStop = true;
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

        var track = new RectangleF(2f, 3f, Width - 4f, Height - 6f);
        var trackColor = Checked && Enabled ? palette.Accent : palette.SwitchOff;
        UiDrawing.FillRounded(graphics, track, trackColor, track.Height / 2f);

        var thumbSize = track.Height - 4f;
        var thumbX = Checked ? track.Right - thumbSize - 2f : track.X + 2f;
        var thumbY = track.Y + 2f;
        var thumbColor = !Enabled ? palette.DisabledText : Checked ? palette.AccentText : palette.CardBackground;
        using (var brush = new SolidBrush(thumbColor))
        {
            graphics.FillEllipse(brush, thumbX, thumbY, thumbSize, thumbSize);
        }

        if (Focused && ShowFocusCues)
        {
            UiDrawing.DrawRounded(graphics, new RectangleF(0.5f, 1.5f, Width - 1f, Height - 3f), UiDrawing.Blend(_surface, palette.Accent, 0.75), (Height - 3f) / 2f, 1.5f);
        }
    }

    protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
}

internal sealed class ThemeCard : Button, IThemedControl
{
    private static readonly Font NameFont = new("Segoe UI", 10F, FontStyle.Bold, GraphicsUnit.Point);
    private static readonly Font DescriptionFont = new("Segoe UI", 8.25F, FontStyle.Regular, GraphicsUnit.Point);
    private static readonly Font GlyphFont = new("Segoe MDL2 Assets", 8.5F, FontStyle.Regular, GraphicsUnit.Point);
    private readonly ThemeInfo _info;
    private ThemePalette? _palette;
    private Color _surface = SystemColors.Control;
    private bool _hovered;
    private bool _selected;

    public ThemeCard(ThemeInfo info)
    {
        _info = info;
        Text = info.Name;
        AccessibleName = info.Name + " theme";
        AccessibleDescription = info.Description;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
        TabStop = true;
    }

    public string ThemeName => _info.Name;

    public bool IsSelected
    {
        get => _selected;
        set { if (_selected != value) { _selected = value; Invalidate(); } }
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

        var outer = new RectangleF(0, 0, Width - 1f, Height - 1f);
        var selectedFill = UiDrawing.Blend(_surface, palette.Accent, palette.IsDark ? 0.10 : 0.05);
        if (_selected) UiDrawing.FillRounded(graphics, outer, selectedFill, 16f);
        var borderColor = _selected ? palette.Accent : _hovered ? UiDrawing.Blend(_surface, palette.TextSecondary, 0.55) : palette.CardBorder;
        UiDrawing.DrawRounded(graphics, outer, borderColor, 16f, _selected ? 2f : 1f);

        var previewRect = new RectangleF(11f, 11f, Width - 22f, 60f);
        var state = graphics.Save();
        using (var clip = UiDrawing.RoundedRect(previewRect, 11f))
        {
            graphics.SetClip(clip, CombineMode.Intersect);
            if (_info.IsSystem)
            {
                var left = new RectangleF(previewRect.X, previewRect.Y, previewRect.Width / 2f, previewRect.Height);
                var right = new RectangleF(previewRect.X + (previewRect.Width / 2f), previewRect.Y, previewRect.Width / 2f, previewRect.Height);
                DrawPreview(graphics, left, ThemeCatalog.Resolve("Light", false));
                DrawPreview(graphics, right, ThemeCatalog.Resolve("Dark", true));
            }
            else
            {
                DrawPreview(graphics, previewRect, ThemeCatalog.Resolve(_info.Name, false));
            }
        }
        graphics.Restore(state);
        UiDrawing.DrawRounded(graphics, previewRect, palette.CardBorder, 11f, 1f);

        var nameBounds = new Rectangle(14, 77, Math.Max(0, Width - 28), 20);
        TextRenderer.DrawText(
            graphics, _info.Name, NameFont, nameBounds, palette.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

        var descriptionBounds = new Rectangle(14, 96, Math.Max(0, Width - 28), 17);
        TextRenderer.DrawText(
            graphics, _info.Description, DescriptionFont, descriptionBounds, palette.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

        if (_selected)
        {
            var badge = new RectangleF(Width - 33f, 18f, 18f, 18f);
            using var badgeBrush = new SolidBrush(palette.Accent);
            graphics.FillEllipse(badgeBrush, badge);
            TextRenderer.DrawText(
                graphics, "\uE73E", GlyphFont, Rectangle.Round(badge), palette.AccentText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        if (Focused && ShowFocusCues)
        {
            UiDrawing.DrawRounded(graphics, new RectangleF(3f, 3f, Width - 7f, Height - 7f), UiDrawing.Blend(_surface, palette.Accent, 0.7), 13f, 1.5f);
        }
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    private static void DrawPreview(Graphics graphics, RectangleF rect, ThemePalette palette)
    {
        using (var brush = new SolidBrush(palette.WindowBackground)) graphics.FillRectangle(brush, rect);
        var card = new RectangleF(rect.X + 7f, rect.Y + 6f, rect.Width - 14f, rect.Height - 12f);
        UiDrawing.FillRounded(graphics, card, palette.CardBackground, 7f);

        var dotRect = new RectangleF(card.X + 8f, card.Y + 8f, 8f, 8f);
        using (var dot = new SolidBrush(palette.Accent)) graphics.FillEllipse(dot, dotRect);

        var topBar = new RectangleF(card.X + 21f, card.Y + 9f, Math.Max(8f, card.Width - 30f), 5f);
        UiDrawing.FillRounded(graphics, topBar, palette.TextPrimary, 2.5f);
        var line1 = new RectangleF(card.X + 8f, card.Y + 23f, Math.Max(8f, card.Width - 17f), 4f);
        UiDrawing.FillRounded(graphics, line1, palette.TextSecondary, 2f);
        var line2 = new RectangleF(card.X + 8f, card.Y + 31f, Math.Max(8f, card.Width - 23f), 4f);
        UiDrawing.FillRounded(graphics, line2, palette.Divider, 2f);
    }
}

internal sealed class CardPanel : Panel, IThemedControl
{
    private ThemePalette? _palette;
    private int _cornerRadius = 18;

    public bool IsHero { get; set; }

    /// <summary>When true (default), LayoutPage fits the card height to its content so buttons never clip.</summary>
    public bool AutoFitHeight { get; set; } = true;

    public Color SurfaceColor { get; private set; } = Color.White;

    public int CornerRadius
    {
        get => _cornerRadius;
        set { _cornerRadius = Math.Max(0, value); UpdateRegion(); Invalidate(); }
    }

    public CardPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        DoubleBuffered = true;
    }

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        SurfaceColor = IsHero ? palette.HeroBackground : palette.CardBackground;
        BackColor = SurfaceColor;
        Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateRegion();
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        UpdateRegion();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_palette is null) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var borderColor = IsHero ? _palette.HeroBorder : _palette.CardBorder;
        UiDrawing.DrawRounded(e.Graphics, new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), borderColor, _cornerRadius, 1f);
    }

    private void UpdateRegion()
    {
        if (Width <= 0 || Height <= 0) return;
        using var path = UiDrawing.RoundedRect(new RectangleF(0, 0, Width, Height), _cornerRadius);
        var previous = Region;
        Region = new Region(path);
        previous?.Dispose();
    }
}
