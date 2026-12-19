using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>Themes the tray context menu so its dropdown matches the app instead of the default system menu.</summary>
internal sealed class ModernMenuRenderer : ToolStripProfessionalRenderer
{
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
        UiDrawing.DrawRounded(e.Graphics, new RectangleF(0.5f, 0.5f, strip.Width - 1f, strip.Height - 1f), _palette.CardBorder, 11f, 1f);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected && !e.Item.Pressed) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new RectangleF(4f, 1.5f, Math.Max(1f, e.Item.Width - 8f), Math.Max(1f, e.Item.Height - 3f));
        var fill = e.Item.Pressed ? _palette.Accent : _palette.SelectedBackground;
        UiDrawing.FillRounded(e.Graphics, bounds, fill, 8f);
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
        e.Graphics.DrawLine(pen, 12, y, Math.Max(12, e.Item.Width - 12), y);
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
