using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Themed owner-drawn list for the command editor's installed apps. It mirrors ModernListBox (same 30px row rhythm,
/// selection accent bar and custom-scrollbar events) and adds a small real app icon — or a glyph/initial tile when no
/// icon is available — before each app name.
/// </summary>
internal sealed class CommandAppListBox : ListBox, IThemedControl
{
    private const int IconSize = 20;
    private const int TextIndent = 38;
    private static readonly Font InitialFont = new("Segoe UI", 8F, FontStyle.Bold, GraphicsUnit.Point);
    private static readonly Font GlyphFont = new("Segoe MDL2 Assets", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
    private ThemePalette? _palette;
    private AppIconCache? _icons;

    /// <summary>Raised after wheel/keyboard/click/mouse scrolling so a custom scrollbar can mirror TopIndex.</summary>
    public event EventHandler? ScrollChanged;

    public CommandAppListBox()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        BorderStyle = BorderStyle.None;
        IntegralHeight = false;
        ItemHeight = 30;
        Font = new Font("Segoe UI", 9.25F, FontStyle.Regular, GraphicsUnit.Point);
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    public void SetIconProvider(AppIconCache? icons)
    {
        _icons = icons;
        Invalidate();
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

        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var iconRect = new RectangleF(e.Bounds.X + 14, e.Bounds.Y + (e.Bounds.Height - IconSize) / 2f, IconSize, IconSize);
        var icon = ResolveIcon(e.Index);
        if (icon is { Kind: CommandIconKind.Application, Image: not null })
        {
            var previousInterpolation = e.Graphics.InterpolationMode;
            var previousOffset = e.Graphics.PixelOffsetMode;
            try
            {
                e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                e.Graphics.DrawImage(icon.Image, iconRect);
            }
            finally
            {
                e.Graphics.InterpolationMode = previousInterpolation;
                e.Graphics.PixelOffsetMode = previousOffset;
            }
        }
        else
        {
            var tileFill = UiDrawing.Blend(palette.CardBackground, palette.Accent, palette.IsDark ? 0.18 : 0.11);
            UiDrawing.FillRounded(e.Graphics, iconRect, tileFill, 5.5f);
            if (icon is { Kind: CommandIconKind.Glyph })
            {
                TextRenderer.DrawText(e.Graphics, AppIconResolver.GlyphCharacter(icon.Glyph).ToString(), GlyphFont, Rectangle.Round(iconRect), palette.Accent,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
            else if (icon is { Kind: CommandIconKind.Initial })
            {
                TextRenderer.DrawText(e.Graphics, icon.Initial ?? "?", InitialFont, Rectangle.Round(iconRect), palette.Accent,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }

        var text = GetItemText(Items[e.Index]);
        var color = disabled ? palette.DisabledText : palette.TextPrimary;
        TextRenderer.DrawText(e.Graphics, text, Font, new Rectangle(e.Bounds.X + TextIndent, e.Bounds.Y, Math.Max(0, e.Bounds.Width - TextIndent - 8), e.Bounds.Height), color,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }

    private CommandIconVisual? ResolveIcon(int index)
    {
        if (index < 0 || index >= Items.Count) return null;
        if (Items[index] is not InstalledAppChoice choice) return null;
        var mapping = new CommandMapping(choice.Name, choice.Target, choice.Aliases, Array.Empty<string>());
        if (_icons is null) return CommandIconVisual.FromChoice(AppIconResolver.Resolve(mapping, null));
        try
        {
            return _icons.ResolveInstalledApp(choice);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.Runtime.InteropServices.ExternalException)
        {
            return null;
        }
    }
}
