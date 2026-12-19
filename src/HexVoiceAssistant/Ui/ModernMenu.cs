using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>Themes the tray context menu so its dropdown matches the app instead of the default system menu.</summary>
internal sealed class ModernMenuRenderer : ToolStripProfessionalRenderer
{
    private const float MenuRadius = 11f;
    private readonly ThemePalette _palette;

    public ModernMenuRenderer(ThemePalette palette) : base(new ModernColorTable(palette))
    {
        _palette = palette;
        RoundedEdges = false;
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        using var brush = new SolidBrush(_palette.CardBackground);
        e.Graphics.FillRectangle(brush, e.AffectedBounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        var strip = e.ToolStrip;
        if (strip.Width <= 0 || strip.Height <= 0) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        UiDrawing.DrawRounded(e.Graphics, new RectangleF(0.5f, 0.5f, strip.Width - 1f, strip.Height - 1f), _palette.CardBorder, MenuRadius, 1f);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected && !e.Item.Pressed) return;
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new RectangleF(4f, 1.5f, Math.Max(1f, e.Item.Width - 8f), Math.Max(1f, e.Item.Height - 3f));
        var radius = Math.Min(Math.Max(2f, bounds.Height / 2f), 10f);
        if (e.Item.Pressed)
        {
            UiDrawing.FillRoundedGradient(graphics, bounds,
                UiDrawing.Blend(_palette.Accent, Color.White, _palette.IsDark ? 0.12 : 0.05), _palette.Accent, radius);
        }
        else
        {
            // Soft tinted selection, matching the sidebar pills; a hairline rim keeps it crisp on any card surface.
            UiDrawing.FillRounded(graphics, bounds, _palette.SelectedBackground, radius);
            UiDrawing.DrawRounded(graphics, new RectangleF(bounds.X + 0.5f, bounds.Y + 0.5f, bounds.Width - 1f, bounds.Height - 1f),
                UiDrawing.Blend(_palette.SelectedBackground, _palette.Accent, 0.28), Math.Max(0f, radius - 0.5f), 1f);
        }
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = !e.Item.Enabled ? _palette.DisabledText : e.Item.Pressed ? _palette.AccentText : _palette.TextPrimary;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        var y = e.Item.Height / 2;
        using var pen = new Pen(_palette.Divider, 1f);
        e.Graphics.DrawLine(pen, 14, y, Math.Max(14, e.Item.Width - 14), y);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = (e.Item?.Enabled ?? true) ? _palette.TextSecondary : _palette.DisabledText;
        base.OnRenderArrow(e);
    }
}

internal sealed class ModernColorTable : ProfessionalColorTable
{
    private readonly ThemePalette _palette;

    public ModernColorTable(ThemePalette palette)
    {
        _palette = palette;
        UseSystemColors = false;
    }

    public override Color ToolStripDropDownBackground => _palette.CardBackground;
    public override Color ImageMarginGradientBegin => _palette.CardBackground;
    public override Color ImageMarginGradientMiddle => _palette.CardBackground;
    public override Color ImageMarginGradientEnd => _palette.CardBackground;
    public override Color MenuBorder => _palette.CardBorder;
    public override Color MenuItemBorder => _palette.SelectedBackground;
    public override Color MenuItemSelected => _palette.SelectedBackground;
    public override Color MenuItemSelectedGradientBegin => _palette.SelectedBackground;
    public override Color MenuItemSelectedGradientEnd => _palette.SelectedBackground;
    public override Color MenuItemPressedGradientBegin => _palette.Accent;
    public override Color MenuItemPressedGradientEnd => _palette.Accent;
    public override Color SeparatorDark => _palette.Divider;
    public override Color SeparatorLight => _palette.Divider;
}
