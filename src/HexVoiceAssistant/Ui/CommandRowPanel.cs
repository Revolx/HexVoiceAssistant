using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// One inline row in the Commands page list: a leading glyph tile, the phrase, a compact target summary and
/// the Edit / Remove pill actions. Rows are created once per loaded command set and reused by the search
/// filter (only Visible changes), so typing never rebuilds controls or re-reads the command file.
/// </summary>
internal sealed class CommandRowPanel : Control, IThemedControl
{
    internal const int RowHeight = 72;
    private const int TileSize = 40;
    private const int TileLeft = 14;
    private const int TextLeft = 68;
    private const int ActionGap = 8;
    private const int RightPadding = 14;
    private const int EditWidth = 64;
    private const int RemoveWidth = 84;
    private const int ActionHeight = 32;

    private const float AppIconSize = 30f;

    private static readonly Font GlyphFont = new("Segoe UI", 12.5F, FontStyle.Bold, GraphicsUnit.Point);
    private static readonly Font SymbolFont = new("Segoe MDL2 Assets", 16.5F, FontStyle.Regular, GraphicsUnit.Point);

    private readonly Label _nameLabel;
    private readonly Label _detailLabel;
    private readonly ModernButton _editButton;
    private readonly ModernButton _removeButton;
    private readonly ICommandIconProvider? _icons;
    private CommandIconVisual? _iconVisual;
    private bool _iconResolved;
    private ThemePalette? _palette;
    private Color _surface = SystemColors.Control;
    private bool _hovered;
    private bool _showSeparator = true;

    public CommandRowPanel(CommandMapping mapping, ThemePalette palette, Action<CommandMapping> edit, Action<CommandMapping> remove, ICommandIconProvider? icons = null)
    {
        Mapping = mapping;
        _icons = icons;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        DoubleBuffered = true;
        Height = RowHeight;
        Width = 420;
        Dock = DockStyle.Fill;
        Margin = new Padding(0);
        TabStop = false;

        _nameLabel = new Label
        {
            Text = mapping.Name,
            AutoSize = false,
            AutoEllipsis = true,
            UseMnemonic = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 10F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = palette.TextPrimary,
            BackColor = palette.CardBackground,
        };
        _nameLabel.AccessibleName = "Command " + mapping.Name;

        _detailLabel = new Label
        {
            Text = Describe(mapping),
            AutoSize = false,
            AutoEllipsis = true,
            UseMnemonic = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = palette.TextSecondary,
            BackColor = palette.CardBackground,
            Tag = "muted",
        };
        _detailLabel.AccessibleName = "Command details " + mapping.Name;

        _editButton = new ModernButton
        {
            Text = "Edit",
            Kind = ButtonKind.Secondary,
            Size = new Size(EditWidth, ActionHeight),
            Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point),
            TabIndex = 0,
        };
        _editButton.AccessibleName = "Edit command " + mapping.Name;
        _editButton.Click += (_, _) => edit(mapping);

        _removeButton = new ModernButton
        {
            Text = "Remove",
            Kind = ButtonKind.DangerSubtle,
            Size = new Size(RemoveWidth, ActionHeight),
            Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point),
            TabIndex = 1,
        };
        _removeButton.AccessibleName = "Remove command " + mapping.Name;
        _removeButton.Click += (_, _) => remove(mapping);

        Controls.Add(_nameLabel);
        Controls.Add(_detailLabel);
        Controls.Add(_editButton);
        Controls.Add(_removeButton);
        ApplyTheme(palette, palette.CardBackground);

        AttachHover(_nameLabel);
        AttachHover(_detailLabel);
        AttachHover(_editButton);
        AttachHover(_removeButton);

        // Without an icon provider (unit tests) resolve the pure glyph/initial choice immediately. With the real
        // cache, resolution waits until the row is actually shown so the Commands page scan never delays startup.
        // 0.55: even this constructor decision is guarded - a malformed mapping must not fail row creation.
        if (icons is null)
        {
            _iconVisual = SafeFallbackVisual("constructor");
            _iconResolved = true;
        }
    }

    public CommandMapping Mapping { get; }

    /// <summary>Resolved icon for this row (app bitmap, semantic glyph, or initial). Resolving happens at most once.</summary>
    internal CommandIconVisual IconVisual
    {
        get
        {
            EnsureIconResolved();
            return _iconVisual ??= CommandIconVisual.ForInitial("?");
        }
    }

    public Label NameLabel => _nameLabel;

    public Label DetailLabel => _detailLabel;

    public ModernButton EditButton => _editButton;

    public ModernButton RemoveButton => _removeButton;

    /// <summary>Hairline under the row; cleared for the last visible row so a filtered list ends cleanly.</summary>
    public bool ShowSeparator
    {
        get => _showSeparator;
        set
        {
            if (_showSeparator == value) return;
            _showSeparator = value;
            Invalidate();
        }
    }

    /// <summary>"Opens / Also / Close" summary with quiet separators instead of a long dot sentence.</summary>
    public static string Describe(CommandMapping mapping)
    {
        var text = "Opens  " + mapping.Target;
        if (mapping.Aliases.Count > 0) text += "   ·   Also  " + string.Join(", ", mapping.Aliases);
        if (mapping.ProcessNames.Count > 0) text += "   ·   Close  " + string.Join(", ", mapping.ProcessNames);
        return text;
    }

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        _surface = surface;
        _hovered = false;
        BackColor = surface;
        _nameLabel.ForeColor = palette.TextPrimary;
        _detailLabel.ForeColor = palette.TextSecondary;
        _nameLabel.BackColor = surface;
        _detailLabel.BackColor = surface;
        _editButton.ApplyTheme(palette, surface);
        _removeButton.ApplyTheme(palette, surface);
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        // Setting Height in the constructor raises OnLayout before the child fields below are assigned.
        if (_removeButton is null || _editButton is null || _nameLabel is null || _detailLabel is null) return;
        var width = ClientSize.Width;
        var height = ClientSize.Height;
        var removeLeft = Math.Max(TextLeft + 48, width - RightPadding - RemoveWidth);
        var editLeft = removeLeft - ActionGap - EditWidth;
        var buttonTop = Math.Max(0, (height - ActionHeight) / 2);
        _removeButton.SetBounds(removeLeft, buttonTop, RemoveWidth, ActionHeight);
        _editButton.SetBounds(editLeft, buttonTop, EditWidth, ActionHeight);
        var textWidth = Math.Max(48, editLeft - 12 - TextLeft);
        _nameLabel.SetBounds(TextLeft, 12, textWidth, 24);
        _detailLabel.SetBounds(TextLeft, 37, textWidth, 22);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var palette = _palette;
        if (palette is null)
        {
            base.OnPaint(e);
            return;
        }

        // 0.55: a row paint exception used to escape into the message loop (a paint error can look like the page or
        // the app itself failing). Contain it, log it, and at least clear the row so the rest of the page stays usable.
        try
        {
            PaintRow(e.Graphics, palette);
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            AppLog.Warn("COMMAND_ROW_PAINT_FAILED: " + UiResilience.Describe(ex));
            try { e.Graphics.Clear(_surface); }
            catch (Exception clearEx) when (UiResilience.IsNonFatal(clearEx)) { }
        }
    }

    private void PaintRow(Graphics graphics, ThemePalette palette)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(_surface);

        var hovered = _hovered && Enabled;
        if (hovered)
            UiDrawing.FillRounded(graphics, new RectangleF(0, 2, Width, Height - 4), palette.HoverBackground, 12f);

        if (_showSeparator)
        {
            using var separator = new Pen(palette.Divider, 1f);
            graphics.DrawLine(separator, TextLeft, Height - 1, Math.Max(TextLeft, Width - RightPadding), Height - 1);
        }

        var tile = new RectangleF(TileLeft, (Height - TileSize) / 2f, TileSize, TileSize);
        var icon = IconVisual;

        if (icon.Kind == CommandIconKind.Application && icon.Image is not null)
        {
            // A real app icon sits in a quiet, theme-tinted rounded tile so colourful icons stay aligned and readable
            // on both dark and light surfaces without competing with the accent-tinted glyph tiles.
            var iconTileFill = UiDrawing.Blend(_surface, palette.TextPrimary, palette.IsDark ? (hovered ? 0.115 : 0.065) : (hovered ? 0.085 : 0.045));
            UiDrawing.FillRounded(graphics, tile, iconTileFill, 12f);
            UiDrawing.DrawRounded(graphics, new RectangleF(tile.X + 0.5f, tile.Y + 0.5f, tile.Width - 1f, tile.Height - 1f),
                UiDrawing.Blend(iconTileFill, palette.TextPrimary, palette.IsDark ? 0.13 : 0.09), 11.5f, 1f);
            var iconRect = new RectangleF(tile.X + (tile.Width - AppIconSize) / 2f, tile.Y + (tile.Height - AppIconSize) / 2f, AppIconSize, AppIconSize);
            var previousInterpolation = graphics.InterpolationMode;
            var previousPixelOffset = graphics.PixelOffsetMode;
            var previousCompositing = graphics.CompositingQuality;
            var painted = false;
            try
            {
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.CompositingQuality = CompositingQuality.HighQuality;
                graphics.DrawImage(icon.Image, iconRect);
                painted = true;
            }
            catch (Exception ex) when (UiResilience.IsNonFatal(ex))
            {
                // An application bitmap that became unusable (for example the shared cache was disposed mid-paint):
                // log type only and redraw the row with the semantic glyph/initial instead of failing the paint.
                AppLog.Warn("COMMAND_ICON_FALLBACK: stage=paint; type=" + UiResilience.TypeName(ex));
                icon = _iconVisual = SafeFallbackVisual("paint-fallback");
            }
            finally
            {
                graphics.InterpolationMode = previousInterpolation;
                graphics.PixelOffsetMode = previousPixelOffset;
                graphics.CompositingQuality = previousCompositing;
            }
            if (painted) return;
        }

        var tileFill = UiDrawing.Blend(_surface, palette.Accent, palette.IsDark ? (hovered ? 0.28 : 0.18) : (hovered ? 0.19 : 0.11));
        UiDrawing.FillRounded(graphics, tile, tileFill, 12f);
        UiDrawing.DrawRounded(graphics, new RectangleF(tile.X + 0.5f, tile.Y + 0.5f, tile.Width - 1f, tile.Height - 1f), UiDrawing.Blend(tileFill, palette.Accent, palette.IsDark ? 0.42 : 0.34), 11.5f, 1f);

        if (icon.Kind == CommandIconKind.Glyph)
        {
            // Built-in actions get a semantic Segoe MDL2 Assets glyph instead of an arbitrary initial.
            TextRenderer.DrawText(
                graphics,
                AppIconResolver.GlyphCharacter(icon.Glyph).ToString(),
                SymbolFont,
                Rectangle.Round(tile),
                palette.Accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            return;
        }

        var initial = string.IsNullOrEmpty(icon.Initial) ? SafeInitial() : icon.Initial;
        TextRenderer.DrawText(
            graphics,
            initial,
            GlyphFont,
            Rectangle.Round(tile),
            palette.Accent,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }

    /// <summary>
    /// 0.55: resolves this row's icon at most once. Every non-fatal failure from the injected provider/resolver is
    /// caught and logged as COMMAND_ICON_FALLBACK (exception type only, no paths) and replaced by the semantic glyph or
    /// initial tile - the row stays visible and the page switch/OnVisibleChanged is never interrupted.
    /// </summary>
    private void EnsureIconResolved()
    {
        if (_iconResolved) return;
        _iconResolved = true;
        try
        {
            _iconVisual = _icons is not null
                ? _icons.Resolve(Mapping)
                : CommandIconVisual.FromChoice(AppIconResolver.Resolve(Mapping, null));
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            AppLog.Warn("COMMAND_ICON_FALLBACK: stage=row; type=" + UiResilience.TypeName(ex));
            _iconVisual = SafeFallbackVisual("row-fallback");
        }
        _iconVisual ??= SafeFallbackVisual("row-fallback");
    }

    /// <summary>Glyph/initial fallback that can never throw (the shared cache fallback handles its own failures).</summary>
    private CommandIconVisual SafeFallbackVisual(string stage)
    {
        try
        {
            return AppIconCache.FallbackVisual(Mapping);
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            AppLog.Warn("COMMAND_ICON_FALLBACK: stage=" + stage + "; type=" + UiResilience.TypeName(ex));
            return CommandIconVisual.ForInitial("?");
        }
    }

    private string SafeInitial()
    {
        try { return AppIconResolver.InitialFor(Mapping); }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            AppLog.Warn("COMMAND_ICON_FALLBACK: stage=paint-initial; type=" + UiResilience.TypeName(ex));
            return "?";
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        SetHovered(true);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        SetHovered(false);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (IsDisposed) return;
        if (Visible)
        {
            // 0.55: rows become visible in the middle of the page swap (page.Visible = true), so nothing here may
            // throw: EnsureIconResolved already contains provider failures; this outer guard catches anything else
            // (theme/visibility plumbing) and still keeps a fallback visual instead of aborting the page switch.
            try
            {
                // Rows are built while the Commands page is hidden; resolve icons only once the page is actually shown
                // (the app-index scan and shell icon loads stay off the startup path and still happen just once per row).
                EnsureIconResolved();
                Invalidate();
            }
            catch (Exception ex) when (UiResilience.IsNonFatal(ex))
            {
                AppLog.Warn("COMMAND_ICON_FALLBACK: stage=visible; type=" + UiResilience.TypeName(ex));
                _iconVisual ??= CommandIconVisual.ForInitial("?");
                try { Invalidate(); }
                catch (Exception invalidateEx) when (UiResilience.IsNonFatal(invalidateEx)) { }
            }
        }
        else
        {
            try { SetHovered(false); }
            catch (Exception ex) when (UiResilience.IsNonFatal(ex)) { AppLog.Warn("COMMAND_ROW_HOVER_FAILED: " + UiResilience.Describe(ex)); }
        }
    }

    private void AttachHover(Control child)
    {
        child.MouseEnter += (_, _) => SetHovered(true);
        child.MouseLeave += (_, _) => SetHovered(false);
    }

    private void SetHovered(bool hovered)
    {
        if (_palette is null || _hovered == hovered) return;
        _hovered = hovered;
        var background = hovered ? _palette.HoverBackground : _surface;
        _nameLabel.BackColor = background;
        _detailLabel.BackColor = background;
        _editButton.ApplyTheme(_palette, background);
        _removeButton.ApplyTheme(_palette, background);
        Invalidate();
    }
}
