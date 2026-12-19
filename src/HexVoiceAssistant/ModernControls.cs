using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Themed drop-down list that keeps the native ComboBox keyboard/accessibility behavior while painting its
/// field, border, chevron, and popup rows to match the app (rounded card surface, accent focus, consistent text).
/// </summary>
internal sealed class ModernComboBox : ComboBox, IThemedControl
{
    private const int WmPaint = 0x000F;
    private static readonly Font GlyphFont = new("Segoe MDL2 Assets", 8.5F, FontStyle.Regular, GraphicsUnit.Point);
    private ThemePalette? _palette;
    private Color _surface = SystemColors.Control;
    private bool _hovered;
    private bool _pressed;

    public ModernComboBox()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawFixed;
        FlatStyle = FlatStyle.Flat;
        IntegralHeight = false;
        MaxDropDownItems = 10;
        Font = new Font("Segoe UI", 9.25F, FontStyle.Regular, GraphicsUnit.Point);
        ItemHeight = 28;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint, true);
    }

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        _surface = surface;
        BackColor = palette.CardBackground;
        ForeColor = palette.TextPrimary;
        Invalidate();
    }

    private float UiScale => Math.Max(1f, DeviceDpi / 96f);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ItemHeight = Math.Max(24, (int)Math.Round(28 * UiScale));
        ApplyRoundedRegion();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ApplyRoundedRegion();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; _pressed = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _pressed = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override void OnDropDown(EventArgs e) { base.OnDropDown(e); Invalidate(); }
    protected override void OnDropDownClosed(EventArgs e) { base.OnDropDownClosed(e); _pressed = false; Invalidate(); }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == WmPaint && IsHandleCreated && Visible) PaintField();
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) return;
        var palette = _palette ?? ThemeCatalog.Resolve("Dark", true);
        var selected = (e.State & DrawItemState.Selected) == 0 ? false : true;
        var disabled = (e.State & DrawItemState.Disabled) != 0;
        using (var background = new SolidBrush(selected ? palette.SelectedBackground : palette.CardBackground))
            e.Graphics.FillRectangle(background, e.Bounds);
        if (selected)
        {
            using var accent = new SolidBrush(palette.Accent);
            e.Graphics.FillRectangle(accent, e.Bounds.X, e.Bounds.Y + 5, 3, Math.Max(1, e.Bounds.Height - 10));
        }
        var text = GetItemText(Items[e.Index]);
        var color = disabled ? palette.DisabledText : palette.TextPrimary;
        TextRenderer.DrawText(e.Graphics, text, Font, new Rectangle(e.Bounds.X + 12, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 20), e.Bounds.Height), color,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }

    private void PaintField()
    {
        var palette = _palette;
        if (palette is null || Width <= 0 || Height <= 0) return;
        var s = UiScale;
        using var graphics = Graphics.FromHwnd(Handle);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var radius = Math.Min(9f * s, Height / 2f);
        var bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        var fill = !Enabled ? palette.CardBackground
            : DroppedDown || _pressed ? palette.HoverBackground
            : _hovered ? UiDrawing.Blend(palette.CardBackground, palette.HoverBackground, 0.7)
            : palette.CardBackground;
        var border = !Enabled ? palette.CardBorder
            : DroppedDown || Focused ? palette.Accent
            : _hovered ? UiDrawing.Blend(palette.CardBorder, palette.Accent, 0.45)
            : palette.CardBorder;
        using (var path = UiDrawing.RoundedRect(bounds, radius))
        {
            using var brush = new SolidBrush(fill);
            graphics.FillPath(brush, path);
            using var pen = new Pen(border, (DroppedDown || Focused) ? 1.5f : 1f);
            graphics.DrawPath(pen, path);
        }
        var textColor = Enabled ? palette.TextPrimary : palette.DisabledText;
        var textRect = new Rectangle((int)Math.Round(12 * s), 0, Math.Max(0, Width - (int)Math.Round(42 * s)), Height);
        TextRenderer.DrawText(graphics, Text ?? string.Empty, Font, textRect, textColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        var arrowColor = Enabled ? palette.TextSecondary : palette.DisabledText;
        var arrowRect = new Rectangle(Width - (int)Math.Round(30 * s), 0, (int)Math.Round(20 * s), Height);
        TextRenderer.DrawText(graphics, "\uE70D", GlyphFont, arrowRect, arrowColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }

    private void ApplyRoundedRegion()
    {
        if (Width <= 0 || Height <= 0) return;
        var radius = Math.Min(9f * UiScale, Height / 2f);
        using var path = UiDrawing.RoundedRect(new RectangleF(0, 0, Width, Height), radius);
        var old = Region;
        Region = new Region(path);
        old?.Dispose();
    }
}

/// <summary>Themed owner-drawn list used by the command editor; pairs with a rounded host panel.</summary>
internal sealed class ModernListBox : ListBox, IThemedControl
{
    private ThemePalette? _palette;

    /// <summary>Raised after wheel/keyboard/click/mouse scrolling so a custom scrollbar can mirror TopIndex.</summary>
    public event EventHandler? ScrollChanged;

    public ModernListBox()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        BorderStyle = BorderStyle.None;
        IntegralHeight = false;
        ItemHeight = 30;
        Font = new Font("Segoe UI", 9.25F, FontStyle.Regular, GraphicsUnit.Point);
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        BackColor = palette.CardBackground;
        ForeColor = palette.TextPrimary;
        Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ItemHeight = Math.Max(24, (int)Math.Round(30 * Math.Max(1f, DeviceDpi / 96f)));
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg is 0x0115 or 0x020A or 0x0100 or 0x0104 or 0x0201 or 0x0202 or 0x0005 or 0x0007)
            ScrollChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) return;
        var palette = _palette ?? ThemeCatalog.Resolve("Dark", true);
        var selected = (e.State & DrawItemState.Selected) != 0;
        var disabled = (e.State & DrawItemState.Disabled) != 0;
        using (var background = new SolidBrush(selected ? palette.SelectedBackground : palette.CardBackground))
            e.Graphics.FillRectangle(background, e.Bounds);
        if (selected)
        {
            using var accent = new SolidBrush(palette.Accent);
            e.Graphics.FillRectangle(accent, e.Bounds.X, e.Bounds.Y + 5, 3, Math.Max(1, e.Bounds.Height - 10));
        }
        var text = GetItemText(Items[e.Index]);
        var color = disabled ? palette.DisabledText : palette.TextPrimary;
        TextRenderer.DrawText(e.Graphics, text, Font, new Rectangle(e.Bounds.X + 12, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 20), e.Bounds.Height), color,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }
}