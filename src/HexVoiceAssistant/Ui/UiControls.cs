using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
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

    /// <summary>Horizontal text inset used by the custom painter; narrow icon buttons use a 2 px inset so the glyph is never clipped.</summary>
    internal static int TextInsetForWidth(int width) => width < 44 ? 2 : 10;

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
        PaintBackdrop(graphics, palette);

        Color fill;
        Color text;
        Color? border = null;
        Color? gradientTop = null;
        Color? gradientBottom = null;
        var gradientMode = LinearGradientMode.Vertical;
        if (!Enabled)
        {
            if (Kind == ButtonKind.Primary)
            {
                // A disabled primary keeps the pill silhouette but drops back to a quiet neutral surface.
                fill = UiDrawing.Blend(palette.SecondaryButtonBackground, _surface, 0.45);
                text = palette.DisabledText;
                border = UiDrawing.Blend(_surface, palette.CardBorder, 0.65);
            }
            else if (Kind is ButtonKind.Ghost or ButtonKind.Link or ButtonKind.DangerSubtle)
            {
                fill = _surface;
                text = palette.DisabledText;
            }
            else
            {
                fill = palette.SecondaryButtonBackground;
                text = palette.DisabledText;
                border = UiDrawing.Blend(palette.SecondaryButtonBackground, palette.TextPrimary, palette.IsDark ? 0.08 : 0.06);
            }
        }
        else
        {
            switch (Kind)
            {
                case ButtonKind.Primary:
                    if (palette.HasAccentGradient)
                    {
                        // Custom gradient accent: a horizontal blend from the start colour into the chosen end colour.
                        gradientTop = _pressed ? palette.AccentPressed : _hovered ? palette.AccentHover : palette.Accent;
                        gradientBottom = _pressed ? palette.AccentGradientPressed : _hovered ? palette.AccentGradientHover : palette.AccentGradient;
                        gradientMode = LinearGradientMode.Horizontal;
                        fill = gradientBottom.Value;
                        text = palette.AccentText;
                        break;
                    }
                    // Airy blue wash: lighter at the top, settling into the base accent. No neon, just a soft glassy lift.
                    gradientTop = _pressed
                        ? UiDrawing.Blend(palette.AccentPressed, Color.White, palette.IsDark ? 0.06 : 0.04)
                        : _hovered
                            ? UiDrawing.Blend(palette.AccentHover, Color.White, palette.IsDark ? 0.10 : 0.04)
                            : UiDrawing.Blend(palette.Accent, Color.White, palette.IsDark ? 0.16 : 0.06);
                    gradientBottom = _pressed
                        ? UiDrawing.Blend(palette.AccentPressed, Color.Black, 0.07)
                        : _hovered ? palette.AccentHover : palette.Accent;
                    fill = gradientBottom.Value;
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
                    fill = _pressed ? UiDrawing.Blend(_surface, palette.Danger, 0.26)
                        : _hovered ? UiDrawing.Blend(_surface, palette.Danger, 0.15)
                        : UiDrawing.Blend(_surface, palette.Danger, 0.08);
                    text = palette.Danger;
                    border = UiDrawing.Blend(_surface, palette.Danger, _hovered || _pressed ? 0.5 : 0.3);
                    break;
                case ButtonKind.Danger:
                    gradientTop = _pressed ? UiDrawing.Blend(palette.Danger, Color.Black, 0.24)
                        : _hovered ? UiDrawing.Blend(palette.Danger, Color.Black, 0.09)
                        : UiDrawing.Blend(palette.Danger, Color.White, 0.08);
                    gradientBottom = _pressed ? UiDrawing.Blend(palette.Danger, Color.Black, 0.30)
                        : _hovered ? UiDrawing.Blend(palette.Danger, Color.Black, 0.13)
                        : palette.Danger;
                    fill = gradientBottom.Value;
                    text = Color.White;
                    break;
                default:
                    // Secondary is a quiet neutral pill with a hairline outline so it separates from any card without shouting.
                    fill = _pressed
                        ? UiDrawing.Blend(palette.SecondaryButtonHover, palette.TextPrimary, palette.IsDark ? 0.12 : 0.07)
                        : _hovered ? palette.SecondaryButtonHover : palette.SecondaryButtonBackground;
                    text = palette.SecondaryButtonText;
                    border = _pressed
                        ? UiDrawing.Blend(palette.SecondaryButtonHover, palette.TextPrimary, palette.IsDark ? 0.18 : 0.10)
                        : _hovered
                            ? UiDrawing.Blend(palette.SecondaryButtonHover, palette.TextPrimary, palette.IsDark ? 0.14 : 0.08)
                            : UiDrawing.Blend(palette.SecondaryButtonBackground, palette.TextPrimary, palette.IsDark ? 0.11 : 0.07);
                    break;
            }
        }

        // Every button kind is a pill: radius tracks the fixed heights used in the app (26-44px).
        var radius = UiDrawing.PillRadius(Height);
        var bounds = new RectangleF(0, 0, Width, Height);
        if (gradientTop is not null && gradientBottom is not null)
        {
            UiDrawing.FillRoundedGradient(graphics, bounds, gradientTop.Value, gradientBottom.Value, radius, gradientMode);
        }
        else
        {
            UiDrawing.FillRounded(graphics, bounds, fill, radius);
        }

        if (border is not null)
        {
            UiDrawing.DrawRounded(graphics, new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), border.Value, Math.Max(0f, radius - 0.5f), 1f);
        }

        // Compact icon buttons (e.g. the System specs row copy glyph) need a much smaller inset: 10 px each side
        // left only 6 px of text area on a 26 px button, clipping the glyph into a half-drawn sliver.
        var textInset = TextInsetForWidth(Width);
        var textBounds = new Rectangle(textInset, 0, Math.Max(0, Width - (textInset * 2)), Height);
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
            UiDrawing.DrawRounded(graphics, new RectangleF(2.5f, 2.5f, Width - 5f, Height - 5f), UiDrawing.Blend(_surface, focusColor, 0.72), Math.Max(2f, radius - 3f), 1.5f);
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

    /// <summary>
    /// Clears the control to the surface behind it. On the Home hero that surface is a full-card gradient, so the
    /// exact hero wash is re-painted at the button's offset instead of an opaque flat rectangle (which would leave
    /// a visible box around the pill). Elsewhere it is simply the themed surface colour.
    /// </summary>
    private void PaintBackdrop(Graphics graphics, ThemePalette palette)
    {
        var hero = FindHeroAncestor(this);
        if (hero is null || hero.Width <= 0 || hero.Height <= 0)
        {
            graphics.Clear(_surface);
            return;
        }

        var offset = OffsetFromAncestor(this, hero);
        var state = graphics.Save();
        try
        {
            graphics.TranslateTransform(-offset.X, -offset.Y);
            UiDrawing.FillHeroSurface(graphics, new RectangleF(0, 0, hero.Width, hero.Height), palette, hero.CornerRadius);
        }
        finally
        {
            graphics.Restore(state);
        }
    }

    private static CardPanel? FindHeroAncestor(Control control)
    {
        for (var parent = control.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is CardPanel { IsHero: true } hero) return hero;
        }
        return null;
    }

    private static Point OffsetFromAncestor(Control control, Control ancestor)
    {
        var x = 0;
        var y = 0;
        for (var current = control; current is not null && !ReferenceEquals(current, ancestor); current = current.Parent)
        {
            x += current.Left;
            y += current.Top;
        }
        return new Point(x, y);
    }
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
        set
        {
            if (_showBadge == value) return;
            _showBadge = value;
            // Expose the visual dot to UI Automation and screen readers. WinForms' AccessibleDescription is not
            // surfaced as UIA HelpText, so the badge is part of the accessible name while visible.
            AccessibleName = value ? Text + " - update available" : null;
            Invalidate();
        }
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

        var radius = UiDrawing.PillRadius(Height);
        var fill = _selected
            ? (_hovered ? UiDrawing.Blend(palette.SelectedBackground, palette.Accent, 0.05) : palette.SelectedBackground)
            : _pressed ? palette.SelectedBackground : _hovered ? palette.HoverBackground : _surface;
        if (fill != _surface)
        {
            if (_selected)
            {
                // A barely-there top wash keeps the soft tint from reading as a flat slab.
                UiDrawing.FillRoundedGradient(graphics, new RectangleF(0, 0, Width, Height),
                    UiDrawing.Blend(fill, palette.Accent, 0.07), fill, radius);
            }
            else
            {
                UiDrawing.FillRounded(graphics, new RectangleF(0, 0, Width, Height), fill, radius);
            }
        }

        if (_selected)
        {
            // Accent-tinted hairline rim: enough definition on near-black without a second solid accent block.
            UiDrawing.DrawRounded(graphics, new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f),
                UiDrawing.Blend(palette.SelectedBackground, palette.Accent, 0.34), Math.Max(0f, radius - 0.5f), 1f);
        }

        var active = _selected || _hovered || _pressed;
        var glyphBounds = new Rectangle(14, 0, 24, Height);
        TextRenderer.DrawText(
            graphics,
            Glyph,
            GlyphFont,
            glyphBounds,
            _selected ? palette.Accent : active ? palette.TextPrimary : palette.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

        var labelBounds = new Rectangle(46, 0, Math.Max(0, Width - (ShowBadge ? 74 : 58)), Height);
        TextRenderer.DrawText(
            graphics,
            Text,
            Font,
            labelBounds,
            active ? palette.TextPrimary : palette.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

        if (ShowBadge)
        {
            using var halo = new SolidBrush(UiDrawing.Blend(palette.SidebarBackground, palette.Accent, 0.22));
            graphics.FillEllipse(halo, Width - 20f, (Height / 2f) - 6f, 12f, 12f);
            using var brush = new SolidBrush(palette.Accent);
            graphics.FillEllipse(brush, Width - 18f, (Height / 2f) - 4f, 8f, 8f);
        }

        if (Focused && ShowFocusCues)
        {
            UiDrawing.DrawRounded(graphics, new RectangleF(2.5f, 2.5f, Width - 5f, Height - 5f), UiDrawing.Blend(_surface, palette.Accent, 0.78), Math.Max(2f, radius - 3f), 1.5f);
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
    private bool _hovered;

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
        var trackRadius = track.Height / 2f;
        Color trackColor;
        if (Checked)
        {
            trackColor = !Enabled
                ? UiDrawing.Blend(palette.SwitchOff, _surface, 0.25)
                : _hovered ? palette.AccentHover : palette.Accent;
        }
        else
        {
            trackColor = !Enabled
                ? UiDrawing.Blend(palette.SwitchOff, _surface, 0.45)
                : _hovered ? UiDrawing.Blend(palette.SwitchOff, palette.TextSecondary, 0.16) : palette.SwitchOff;
        }

        UiDrawing.FillRounded(graphics, track, trackColor, trackRadius);
        // A quiet rim keeps the capsule defined against both elevated cards and flat page surfaces.
        UiDrawing.DrawRounded(graphics, track, UiDrawing.Blend(trackColor, palette.TextPrimary, palette.IsDark ? 0.10 : 0.05), trackRadius, 1f);

        var thumbSize = track.Height - 4f;
        var thumbX = Checked ? track.Right - thumbSize - 2f : track.X + 2f;
        var thumbY = track.Y + 2f;
        var thumbColor = !Enabled
            ? UiDrawing.Blend(trackColor, palette.TextSecondary, 0.55)
            : Checked
                ? palette.AccentText
                : palette.IsDark ? UiDrawing.Blend(palette.SwitchOff, palette.TextPrimary, 0.86) : Color.White;

        // A soft contact shadow lifts the knob off the track without drawing a hard outline.
        using (var shadow = new SolidBrush(UiDrawing.Blend(trackColor, Color.Black, palette.IsDark ? 0.30 : 0.16)))
            graphics.FillEllipse(shadow, thumbX, thumbY + 0.8f, thumbSize, thumbSize);
        using (var brush = new SolidBrush(thumbColor))
            graphics.FillEllipse(brush, thumbX, thumbY, thumbSize, thumbSize);

        if (Focused && ShowFocusCues)
        {
            UiDrawing.DrawRounded(graphics, new RectangleF(0.5f, 1.5f, Width - 1f, Height - 3f), UiDrawing.Blend(_surface, palette.Accent, 0.85), (Height - 3f) / 2f, 1.5f);
        }
    }

    protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }
}

internal sealed class ThemeCard : Button, IThemedControl
{
    private static readonly Font NameFont = new("Segoe UI", 10.25F, FontStyle.Bold, GraphicsUnit.Point);
    private static readonly Font DescriptionFont = new("Segoe UI", 8.25F, FontStyle.Regular, GraphicsUnit.Point);
    private static readonly Font GlyphFont = new("Segoe MDL2 Assets", 8.5F, FontStyle.Regular, GraphicsUnit.Point);
    private static readonly Font ProFont = new("Segoe UI", 6.75F, FontStyle.Bold, GraphicsUnit.Point);
    private readonly ThemeInfo _info;
    private ThemePalette? _palette;
    private Color _surface = SystemColors.Control;
    private bool _hovered;
    private bool _selected;
    private bool _locked;
    private ThemePalette? _customPreview;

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

    /// <summary>
    /// 0.46: marks the Custom tile as Pro-locked (painted PRO pill, accessible description). The card stays enabled so
    /// clicking it can take a free user to the Pro page; selecting it is refused in MainForm.SelectTheme.
    /// </summary>
    public void SetLocked(bool locked)
    {
        if (_locked == locked) return;
        _locked = locked;
        // WinForms does not project Control.AccessibleDescription to UIA for this custom Button, so the lock is also in
        // the accessible name ("Custom theme (Pro)") and painted as a PRO pill; the description still serves MSAA readers.
        AccessibleName = _info.Name + " theme" + (locked ? " (Pro)" : string.Empty);
        AccessibleDescription = _info.Description + (locked ? " Pro feature. Unlock Pro to use custom colours." : string.Empty);
        Invalidate();
    }

    /// <summary>Live preview palette for the Custom tile, kept in sync with the custom accent settings.</summary>
    public void SetCustomPreview(ThemePalette palette)
    {
        _customPreview = palette;
        Invalidate();
    }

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

        const float radius = 18f;
        var outer = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        // Theme cards are real elevated cards now (not bare outlines on the page), matching the rest of the surface stack.
        var cardBase = palette.CardBackground;
        var fill = _selected
            ? UiDrawing.Blend(cardBase, palette.Accent, palette.IsDark ? 0.11 : 0.055)
            : _hovered ? UiDrawing.Blend(cardBase, palette.HoverBackground, palette.IsDark ? 0.85 : 0.7) : cardBase;
        if (_selected)
        {
            UiDrawing.FillRoundedGradient(graphics, outer, UiDrawing.Blend(fill, palette.Accent, 0.065), fill, radius);
        }
        else
        {
            UiDrawing.FillRounded(graphics, outer, fill, radius);
        }

        var borderColor = _selected ? palette.Accent
            : _hovered ? UiDrawing.Blend(palette.CardBorder, palette.TextSecondary, 0.55)
            : palette.CardBorder;
        UiDrawing.DrawRounded(graphics, outer, borderColor, radius, _selected ? 1.5f : 1f);

        var previewRect = new RectangleF(11f, 11f, Width - 22f, 60f);
        var state = graphics.Save();
        try
        {
            using var clip = UiDrawing.RoundedRect(previewRect, 12f);
            graphics.SetClip(clip, CombineMode.Intersect);
            if (_info.IsSystem)
            {
                var half = previewRect.Width / 2f;
                var left = new RectangleF(previewRect.X, previewRect.Y, half, previewRect.Height);
                var right = new RectangleF(previewRect.X + half, previewRect.Y, half, previewRect.Height);
                DrawPreview(graphics, left, ThemeCatalog.Resolve("Light", false));
                DrawPreview(graphics, right, ThemeCatalog.Resolve("Dark", true));
            }
            else
            {
                var preview = _info.IsCustom
                    ? _customPreview ?? ThemeCatalog.Resolve(_info.Name, false)
                    : ThemeCatalog.Resolve(_info.Name, false);
                DrawPreview(graphics, previewRect, preview);
            }
        }
        finally
        {
            graphics.Restore(state);
        }
        UiDrawing.DrawRounded(graphics, previewRect, UiDrawing.Blend(palette.CardBorder, palette.TextSecondary, 0.14), 12f, 1f);

        var nameBounds = new Rectangle(14, 76, Math.Max(0, Width - 28), 21);
        TextRenderer.DrawText(
            graphics, _info.Name, NameFont, nameBounds, palette.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

        var descriptionBounds = new Rectangle(14, 96, Math.Max(0, Width - 28), 17);
        TextRenderer.DrawText(
            graphics, _info.Description, DescriptionFont, descriptionBounds, palette.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

        if (_locked)
        {
            // 0.46: a PRO pill marks the locked Custom tile; it sits where the selected pip would be, so the two never clash.
            var pill = new RectangleF(Width - 48f, 14f, 38f, 18f);
            var pillFill = UiDrawing.Blend(palette.CardBackground, palette.Accent, palette.IsDark ? 0.28 : 0.16);
            UiDrawing.FillRounded(graphics, pill, pillFill, 9f);
            UiDrawing.DrawRounded(graphics, pill, UiDrawing.Blend(palette.CardBorder, palette.Accent, 0.5f), 9f, 1f);
            TextRenderer.DrawText(
                graphics, "PRO", ProFont, Rectangle.Round(pill), ThemeColor.EnsureContrast(palette.Accent, pillFill, 4.0),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        if (_selected)
        {
            // The selected badge sits in a 2px cut-out of the card fill, like a floating accent pip.
            using (var cutout = new SolidBrush(fill))
                graphics.FillEllipse(cutout, Width - 35f, 16f, 22f, 22f);
            var badge = new RectangleF(Width - 33f, 18f, 18f, 18f);
            using (var badgeBrush = new SolidBrush(palette.Accent))
                graphics.FillEllipse(badgeBrush, badge);
            TextRenderer.DrawText(
                graphics, "\uE73E", GlyphFont, Rectangle.Round(badge), palette.AccentText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        if (Focused && ShowFocusCues)
        {
            UiDrawing.DrawRounded(graphics, new RectangleF(3.5f, 3.5f, Width - 8f, Height - 8f), UiDrawing.Blend(fill, palette.Accent, 0.82), 14.5f, 1.5f);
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
        UiDrawing.FillRounded(graphics, card, palette.CardBackground, 8f);
        UiDrawing.DrawRounded(graphics, card, UiDrawing.Blend(palette.CardBorder, palette.WindowBackground, 0.2), 8f, 1f);

        var dotRect = new RectangleF(card.X + 8f, card.Y + 8f, 7f, 7f);
        using (var dot = new SolidBrush(palette.Accent)) graphics.FillEllipse(dot, dotRect);

        var topBar = new RectangleF(card.X + 20f, card.Y + 9.5f, Math.Max(8f, card.Width - 28f), 4.5f);
        UiDrawing.FillRounded(graphics, topBar, palette.TextPrimary, 2.25f);
        var line1 = new RectangleF(card.X + 8f, card.Y + 22.5f, Math.Max(8f, card.Width - 17f), 4f);
        UiDrawing.FillRounded(graphics, line1, palette.TextSecondary, 2f);
        var line2 = new RectangleF(card.X + 8f, card.Y + 30.5f, Math.Max(8f, card.Width - 25f), 4f);
        UiDrawing.FillRounded(graphics, line2, palette.Divider, 2f);

        // A tiny accent pill hints at the primary action, echoing the real pill buttons.
        var pill = new RectangleF(card.Right - 23f, card.Bottom - 10f, 15f, 4.5f);
        if (palette.HasAccentGradient)
            UiDrawing.FillRoundedGradient(graphics, pill, palette.Accent, palette.AccentGradient, 2.25f, LinearGradientMode.Horizontal);
        else
            UiDrawing.FillRounded(graphics, pill, palette.Accent, 2.25f);
    }
}

internal sealed class CardPanel : Panel, IThemedControl
{
    /// <summary>0.55: length of the short accent highlight shown on a Live-overview jump target (about one second).</summary>
    public const int AccentHighlightDurationMs = 1050;
    private const int AccentHighlightTickMs = 30;
    // One shared timer paints whichever card is currently highlighted; a new highlight always clears the previous card.
    private static CardPanel? _accentHighlighted;
    private static System.Windows.Forms.Timer? _accentHighlightTimer;
    private static long _accentHighlightStartedTicks;
    private static int _accentHighlightDurationMs = AccentHighlightDurationMs;

    private ThemePalette? _palette;
    private int _cornerRadius = 20;
    private readonly HashSet<Control> _heroHooked = new();
    private bool _heroTransparencyGuard;

    public bool IsHero { get; set; }

    /// <summary>True while this card is showing the short 0.55 accent highlight pulse (target of a Live overview jump).</summary>
    public bool IsAccentHighlightActive { get; private set; }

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
        if (IsHero) HookHeroDescendants(this);
        Invalidate();
    }

    protected override void OnControlAdded(ControlEventArgs e)
    {
        base.OnControlAdded(e);
        if (IsHero && e.Control is not null) HookHeroDescendants(e.Control);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateRegion();
    }

    /// <summary>
    /// The hero paints a full-card gradient/glow, so its layout panels must be transparent instead of carrying an
    /// opaque themed fill. MainForm re-applies surface colours on every theme switch; this keeps the hero layout
    /// transparent then too (and leaves every other card exactly as before).
    /// </summary>
    private void HookHeroDescendants(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (child is Panel && _heroHooked.Add(child))
            {
                child.BackColorChanged += OnHeroChildBackColorChanged;
                child.ControlAdded += OnHeroChildControlAdded;
            }
            HookHeroDescendants(child);
        }
        if (parent is Panel panel && !ReferenceEquals(parent, this)) MakeHeroPanelTransparent(panel);
    }

    private void OnHeroChildControlAdded(object? sender, ControlEventArgs e)
    {
        if (IsHero && e.Control is not null) HookHeroDescendants(e.Control);
    }

    private void OnHeroChildBackColorChanged(object? sender, EventArgs e)
    {
        if (IsHero && sender is Panel panel) MakeHeroPanelTransparent(panel);
    }

    private void MakeHeroPanelTransparent(Panel panel)
    {
        if (_heroTransparencyGuard || panel.BackColor == Color.Transparent) return;
        _heroTransparencyGuard = true;
        try
        {
            panel.BackColor = Color.Transparent;
        }
        catch (ArgumentException)
        {
            // A panel type that does not support transparent backgrounds simply keeps its themed fill.
        }
        finally
        {
            _heroTransparencyGuard = false;
        }
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        UpdateRegion();
    }

    /// <summary>Starts (or restarts) the short accent highlight on this card; any earlier highlighted card is cleared.</summary>
    public void HighlightAccent(int durationMs = AccentHighlightDurationMs)
    {
        if (IsDisposed) return;
        var previous = _accentHighlighted;
        if (previous is not null && !ReferenceEquals(previous, this)) previous.ClearAccentHighlight();
        _accentHighlighted = this;
        _accentHighlightStartedTicks = Stopwatch.GetTimestamp();
        _accentHighlightDurationMs = Math.Clamp(durationMs, 1, 5000);
        IsAccentHighlightActive = true;
        EnsureAccentHighlightTimer();
        _accentHighlightTimer!.Start();
        Invalidate();
    }

    /// <summary>Ends this card's accent highlight (no-op when it is not the highlighted card).</summary>
    public void ClearAccentHighlight()
    {
        if (!IsAccentHighlightActive) return;
        IsAccentHighlightActive = false;
        if (ReferenceEquals(_accentHighlighted, this))
        {
            _accentHighlighted = null;
            _accentHighlightTimer?.Stop();
        }
        if (!IsDisposed) Invalidate();
    }

    private static void EnsureAccentHighlightTimer()
    {
        if (_accentHighlightTimer is not null) return;
        _accentHighlightTimer = new System.Windows.Forms.Timer { Interval = AccentHighlightTickMs };
        _accentHighlightTimer.Tick += (_, _) => OnAccentHighlightTick();
    }

    private static void OnAccentHighlightTick()
    {
        var card = _accentHighlighted;
        if (card is null || card.IsDisposed)
        {
            if (card is not null) card.IsAccentHighlightActive = false;
            _accentHighlighted = null;
            _accentHighlightTimer?.Stop();
            return;
        }
        var elapsedMs = (Stopwatch.GetTimestamp() - _accentHighlightStartedTicks) * 1000.0 / Stopwatch.Frequency;
        if (elapsedMs >= _accentHighlightDurationMs)
        {
            card.ClearAccentHighlight();
            return;
        }
        card.Invalidate();
    }

    /// <summary>Opacity curve for the accent highlight: full for the first ~35% of the pulse, then a smooth fade to zero.</summary>
    internal static double AccentHighlightOpacity(double elapsedMs, double durationMs)
    {
        if (durationMs <= 0) return 0;
        if (elapsedMs <= 0) return 1;
        if (elapsedMs >= durationMs) return 0;
        var hold = durationMs * 0.35;
        if (elapsedMs <= hold) return 1;
        var t = (elapsedMs - hold) / (durationMs - hold);
        return 1 - (t * t * (3 - (2 * t)));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_palette is null) return;
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        if (IsHero)
        {
            // The Home hero gets the only real glow in the app: a soft blue wash plus a restrained corner bloom.
            UiDrawing.FillHeroSurface(graphics, new RectangleF(0, 0, Width, Height), _palette, _cornerRadius);
        }
        var borderColor = IsHero
            ? UiDrawing.Blend(_palette.HeroBorder, _palette.Accent, _palette.IsDark ? 0.12 : 0.05)
            : _palette.CardBorder;
        UiDrawing.DrawRounded(graphics, new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), borderColor, _cornerRadius, 1f);
        // 0.55 jump target highlight: a soft accent wash + bright accent hairline that fades out over ~1 s.
        if (IsAccentHighlightActive && _palette is not null)
        {
            var elapsedMs = (Stopwatch.GetTimestamp() - _accentHighlightStartedTicks) * 1000.0 / Stopwatch.Frequency;
            var opacity = AccentHighlightOpacity(elapsedMs, _accentHighlightDurationMs);
            if (opacity > 0.01)
            {
                var glowBounds = new RectangleF(1.5f, 1.5f, Width - 3f, Height - 3f);
                var accent = _palette.Accent;
                var radius = Math.Max(0f, _cornerRadius - 2f);
                UiDrawing.FillRounded(graphics, glowBounds, Color.FromArgb((int)Math.Round(26 * opacity), accent), radius);
                UiDrawing.DrawRounded(graphics, glowBounds, Color.FromArgb((int)Math.Round(235 * opacity), accent), radius, 2.4f);
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && ReferenceEquals(_accentHighlighted, this))
        {
            IsAccentHighlightActive = false;
            _accentHighlighted = null;
            _accentHighlightTimer?.Stop();
        }
        base.Dispose(disposing);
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
