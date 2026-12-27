using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Non-app group header row inserted into the app list when "All" is grouped by category. It exposes a <see cref="Name"/>
/// so the list's DisplayMember/UIA name for the row reads as the category label.
/// </summary>
internal sealed class AppCategoryHeader
{
    public AppCategoryHeader(AppCategory category, int count)
    {
        Category = category;
        Count = count;
    }

    public AppCategory Category { get; }

    public int Count { get; }

    public string Name => AppCategories.Label(Category);

    public override string ToString() => Name;
}

/// <summary>
/// Themed owner-drawn list for the command editor's installed apps. It mirrors ModernListBox (same 30px row rhythm,
/// selection accent bar and custom-scrollbar events) and adds a small real app icon — or a glyph/initial tile when no
/// icon is available — before each app name. In "All" view, <see cref="AppCategoryHeader"/> rows label each section.
/// </summary>
internal sealed class CommandAppListBox : ListBox, IThemedControl
{
    private const int IconSize = 20;
    private const int TextIndent = 38;
    private static readonly Font InitialFont = new("Segoe UI", 8F, FontStyle.Bold, GraphicsUnit.Point);
    private static readonly Font GlyphFont = new("Segoe MDL2 Assets", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
    private static readonly Font HeaderFont = new("Segoe UI", 7.75F, FontStyle.Bold, GraphicsUnit.Point);
    private static readonly Font CountFont = new("Segoe UI", 8F, FontStyle.Regular, GraphicsUnit.Point);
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
        var item = Items[e.Index];
        if (item is AppCategoryHeader header)
        {
            PaintCategoryHeader(e.Graphics, e.Bounds, palette, header);
            return;
        }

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

    private static void PaintCategoryHeader(Graphics graphics, Rectangle bounds, ThemePalette palette, AppCategoryHeader header)
    {
        using (var background = new SolidBrush(palette.CardBackground))
            graphics.FillRectangle(background, bounds);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var accent = new RectangleF(bounds.X + 14, bounds.Y + (bounds.Height - 10) / 2f, 3f, 10f);
        UiDrawing.FillRounded(graphics, accent, palette.Accent, 1.5f);
        var label = AppCategories.Label(header.Category).ToUpperInvariant();
        TextRenderer.DrawText(graphics, label, HeaderFont, new Rectangle(bounds.X + 24, bounds.Y, Math.Max(0, bounds.Width - 100), bounds.Height), palette.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        var countText = header.Count == 1 ? "1 app" : header.Count + " apps";
        TextRenderer.DrawText(graphics, countText, CountFont, new Rectangle(bounds.Right - 80, bounds.Y, 66, bounds.Height), palette.TextSecondary,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }

    private CommandIconVisual? ResolveIcon(int index)
    {
        if (index < 0 || index >= Items.Count) return null;
        if (Items[index] is not InstalledAppChoice choice) return null;
        var mapping = new CommandMapping(choice.Name, choice.Target, choice.Aliases, Array.Empty<string>());
        try
        {
            if (_icons is null) return CommandIconVisual.FromChoice(AppIconResolver.Resolve(mapping, null));
            return _icons.ResolveInstalledApp(choice);
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            // 0.55: icon fallback for the editor picker; type only (no paths/messages).
            AppLog.Warn("COMMAND_ICON_FALLBACK: stage=editor-picker; type=" + UiResilience.TypeName(ex));
            return null;
        }
    }
}

/// <summary>
/// Dense, owner-drawn tile grid for the command editor's "Compact" app-picker view. Each app is a child control with the
/// ListItem accessible role and the app name as its accessible name, so assistive tech and UI tests see the same names as
/// the list view. The grid paints category headers, supports mouse-wheel + arrow-key navigation and works with the
/// editor's shared custom scrollbar instead of a native one.
/// </summary>
internal sealed class CommandAppTileGrid : Panel, IThemedControl
{
    private const int TileHeight = 38;
    private const int TileGap = 6;
    private const int MinTileWidth = 112;
    private const int MaxColumns = 4;
    private const int ContentPadding = 10;
    private const int HeaderHeight = 26;
    private const int IconSize = 22;
    private static readonly Font TileFont = new("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
    private static readonly Font InitialFont = new("Segoe UI", 8.5F, FontStyle.Bold, GraphicsUnit.Point);
    private static readonly Font GlyphFont = new("Segoe MDL2 Assets", 10F, FontStyle.Regular, GraphicsUnit.Point);
    private static readonly Font HeaderFont = new("Segoe UI", 7.75F, FontStyle.Bold, GraphicsUnit.Point);
    private static readonly Font CountFont = new("Segoe UI", 8F, FontStyle.Regular, GraphicsUnit.Point);

    private readonly List<Section> _sections = new();
    private readonly List<AppTile> _tiles = new();
    private readonly List<CategoryBand> _bands = new();
    private ThemePalette? _palette;
    private AppIconCache? _icons;
    private ToolTip? _toolTip;
    private bool _grouped;
    private int _columns = 1;
    private int _scrollOffset;
    private int _contentHeight;
    private int _selectedTile = -1;

    private sealed record Section(AppCategory Category, IReadOnlyList<InstalledAppChoice> Apps);
    private readonly record struct CategoryBand(RectangleF Bounds, AppCategory Category, int Count);

    /// <summary>Raised when the scroll offset changes (wheel, keyboard reveal, or programmatic).</summary>
    public event EventHandler? ScrollChanged;

    /// <summary>Raised when the selected app changes via click or keyboard (arg is the new <see cref="InstalledAppChoice"/>).</summary>
    public event EventHandler<InstalledAppChoice>? SelectedAppChanged;

    public CommandAppTileGrid()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        DoubleBuffered = true;
        TabStop = true;
        AccessibleRole = AccessibleRole.List;
        AccessibleName = "Installed apps";
        BackColor = SystemColors.Control;
    }

    public int ItemCount => _tiles.Count;

    public int ContentHeight => Math.Max(0, _contentHeight);

    public InstalledAppChoice? SelectedItem => _selectedTile >= 0 && _selectedTile < _tiles.Count ? _tiles[_selectedTile].Choice : null;

    public int ScrollOffset
    {
        get => _scrollOffset;
        set => SetScrollOffset(value, raiseEvent: true);
    }

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        BackColor = palette.CardBackground;
        foreach (var tile in _tiles) tile.ApplyTheme(palette);
        Invalidate();
    }

    public void SetIconProvider(AppIconCache? icons)
    {
        _icons = icons;
        foreach (var tile in _tiles) tile.RefreshIcon();
        Invalidate();
    }

    public void SetToolTip(ToolTip? toolTip)
    {
        _toolTip = toolTip;
        if (_toolTip is null) return;
        foreach (var tile in _tiles) _toolTip.SetToolTip(tile, tile.Choice.Name);
    }

    /// <summary>
    /// Replaces the visible apps. When <paramref name="grouped"/> is true (the "All" view with no search text), apps are
    /// grouped under category header bands; otherwise they are laid out in the given order with no headers.
    /// </summary>
    public void SetItems(IReadOnlyList<InstalledAppChoice> apps, bool grouped)
    {
        ArgumentNullException.ThrowIfNull(apps);
        _grouped = grouped;
        _sections.Clear();
        if (grouped)
        {
            foreach (var group in AppCategories.Group(apps)) _sections.Add(new Section(group.Category, group.Apps));
        }
        else if (apps.Count > 0)
        {
            _sections.Add(new Section(AppCategory.Other, apps));
        }
        RebuildTiles();
    }

    /// <summary>Moves keyboard selection to an app and keeps it in view (does not raise <see cref="SelectedAppChanged"/>).</summary>
    public bool SelectChoice(InstalledAppChoice choice)
    {
        for (var i = 0; i < _tiles.Count; i++)
        {
            if (!ReferenceEquals(_tiles[i].Choice, choice)) continue;
            SetSelected(i, ensureVisible: true);
            return true;
        }
        return false;
    }

    public void ClearSelection() => SetSelected(-1, ensureVisible: false);

    private void RebuildTiles()
    {
        SuspendLayout();
        try
        {
            foreach (var tile in _tiles) tile.Dispose();
            _tiles.Clear();
            _selectedTile = -1;
            _scrollOffset = 0;
            var palette = _palette ?? ThemeCatalog.Resolve("Dark", true);
            foreach (var section in _sections)
            {
                foreach (var app in section.Apps)
                {
                    var tile = new AppTile(this, app);
                    tile.ApplyTheme(palette);
                    if (_toolTip is not null) _toolTip.SetToolTip(tile, app.Name);
                    _tiles.Add(tile);
                    Controls.Add(tile);
                }
            }
        }
        finally
        {
            ResumeLayout(false);
        }
        LayoutTiles();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        LayoutTiles();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (IsHandleCreated) LayoutTiles();
    }

    private void LayoutTiles()
    {
        if (_tiles.Count == 0 && _sections.Count == 0)
        {
            _bands.Clear();
            _contentHeight = 0;
            return;
        }
        var width = Math.Max(0, ClientSize.Width);
        var available = Math.Max(60, width - ContentPadding * 2);
        _columns = Math.Clamp((available + TileGap) / (MinTileWidth + TileGap), 1, MaxColumns);
        var tileWidth = Math.Max(60, (available - TileGap * (_columns - 1)) / _columns);
        _bands.Clear();
        var y = ContentPadding;
        var tileIndex = 0;
        foreach (var section in _sections)
        {
            if (_grouped)
            {
                _bands.Add(new CategoryBand(new RectangleF(ContentPadding, y, available, HeaderHeight), section.Category, section.Apps.Count));
                y += HeaderHeight;
            }
            var count = 0;
            foreach (var app in section.Apps)
            {
                if (tileIndex >= _tiles.Count) break;
                var column = count % _columns;
                var row = count / _columns;
                var tile = _tiles[tileIndex++];
                tile.BaseTop = y + row * (TileHeight + TileGap);
                tile.SetBounds(ContentPadding + column * (tileWidth + TileGap), tile.BaseTop - _scrollOffset, tileWidth, TileHeight);
                count++;
            }
            var rows = (section.Apps.Count + _columns - 1) / _columns;
            y += rows * (TileHeight + TileGap);
            if (_grouped) y += 2;
        }
        _contentHeight = Math.Max(0, y - TileGap + ContentPadding);
        var clamped = ClampOffset(_scrollOffset);
        if (clamped != _scrollOffset)
        {
            _scrollOffset = clamped;
            RepositionTiles();
        }
        Invalidate();
        ScrollChanged?.Invoke(this, EventArgs.Empty);
    }

    private int ClampOffset(int value)
    {
        var max = Math.Max(0, _contentHeight - Math.Max(1, ClientSize.Height));
        return Math.Clamp(value, 0, max);
    }

    private void SetScrollOffset(int value, bool raiseEvent)
    {
        var clamped = ClampOffset(value);
        if (clamped == _scrollOffset) return;
        _scrollOffset = clamped;
        RepositionTiles();
        if (raiseEvent) ScrollChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RepositionTiles()
    {
        foreach (var tile in _tiles) tile.Top = tile.BaseTop - _scrollOffset;
        Invalidate();
    }

    private void SetSelected(int index, bool ensureVisible)
    {
        if (index < 0 || index >= _tiles.Count) index = -1;
        if (_selectedTile == index) return;
        if (_selectedTile >= 0 && _selectedTile < _tiles.Count) _tiles[_selectedTile].SetSelected(false);
        _selectedTile = index;
        if (index >= 0)
        {
            _tiles[index].SetSelected(true);
            if (ensureVisible) EnsureVisible(index);
        }
    }

    private void EnsureVisible(int index)
    {
        var tile = _tiles[index];
        var top = tile.BaseTop;
        var bottom = top + TileHeight;
        var viewport = Math.Max(1, ClientSize.Height);
        var target = _scrollOffset;
        if (top - 4 < target) target = top - 4;
        else if (bottom + 4 > target + viewport) target = bottom + 4 - viewport;
        SetScrollOffset(target, raiseEvent: true);
    }

    private void SelectTile(AppTile tile)
    {
        var index = _tiles.IndexOf(tile);
        if (index < 0) return;
        Focus();
        if (_selectedTile == index)
        {
            SelectedAppChanged?.Invoke(this, tile.Choice);
            return;
        }
        SetSelected(index, ensureVisible: false);
        SelectedAppChanged?.Invoke(this, tile.Choice);
    }

    internal void ScrollByWheel(int delta)
    {
        if (delta == 0) return;
        var step = (TileHeight + TileGap) * 2;
        var amount = (int)Math.Round(delta / 120d * step);
        if (amount == 0) amount = Math.Sign(delta) * step;
        SetScrollOffset(_scrollOffset - amount, raiseEvent: true);
    }

    internal CommandIconVisual? ResolveIcon(InstalledAppChoice choice)
    {
        var mapping = new CommandMapping(choice.Name, choice.Target, choice.Aliases, Array.Empty<string>());
        try
        {
            if (_icons is null) return CommandIconVisual.FromChoice(AppIconResolver.Resolve(mapping, null));
            return _icons.ResolveInstalledApp(choice);
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            // 0.55: icon fallback for the editor picker; type only (no paths/messages).
            AppLog.Warn("COMMAND_ICON_FALLBACK: stage=editor-picker; type=" + UiResilience.TypeName(ex));
            return null;
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        ScrollByWheel(e.Delta);
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter or Keys.Space || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_tiles.Count == 0)
        {
            base.OnKeyDown(e);
            return;
        }
        var index = _selectedTile;
        switch (e.KeyCode)
        {
            case Keys.Left:
                index = index < 0 ? 0 : Math.Max(0, index - 1);
                break;
            case Keys.Right:
                index = index < 0 ? 0 : Math.Min(_tiles.Count - 1, index + 1);
                break;
            case Keys.Up:
                index = index < 0 ? 0 : Math.Max(0, index - _columns);
                break;
            case Keys.Down:
                index = index < 0 ? 0 : Math.Min(_tiles.Count - 1, index + _columns);
                break;
            case Keys.Home:
                index = 0;
                break;
            case Keys.End:
                index = _tiles.Count - 1;
                break;
            case Keys.Enter:
            case Keys.Space:
                if (_selectedTile >= 0) SelectedAppChanged?.Invoke(this, _tiles[_selectedTile].Choice);
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            default:
                base.OnKeyDown(e);
                return;
        }
        SetSelected(index, ensureVisible: true);
        if (_selectedTile >= 0) SelectedAppChanged?.Invoke(this, _tiles[_selectedTile].Choice);
        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var palette = _palette ?? ThemeCatalog.Resolve("Dark", true);
        var graphics = e.Graphics;
        graphics.Clear(BackColor);
        if (!_grouped) return;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        foreach (var band in _bands)
        {
            var top = band.Bounds.Y - _scrollOffset;
            if (top + band.Bounds.Height < 0 || top > ClientSize.Height) continue;
            var accent = new RectangleF(band.Bounds.X + 2, top + (band.Bounds.Height - 10) / 2f, 3f, 10f);
            UiDrawing.FillRounded(graphics, accent, palette.Accent, 1.5f);
            var labelRect = new Rectangle((int)band.Bounds.X + 12, (int)top, Math.Max(0, (int)band.Bounds.Width - 92), (int)band.Bounds.Height);
            var label = AppCategories.Label(band.Category).ToUpperInvariant();
            TextRenderer.DrawText(graphics, label, HeaderFont, labelRect, palette.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            var countText = band.Count == 1 ? "1 app" : band.Count + " apps";
            var countRect = new Rectangle((int)(band.Bounds.Right - 76), (int)top, 70, (int)band.Bounds.Height);
            TextRenderer.DrawText(graphics, countText, CountFont, countRect, palette.TextSecondary,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    /// <summary>One app tile: ListItem accessible role, app name as accessible name, icon + truncated name, selected/hover states.</summary>
    private sealed class AppTile : Panel
    {
        private readonly CommandAppTileGrid _grid;
        private ThemePalette? _palette;
        private CommandIconVisual? _visual;
        private bool _visualResolved;
        private bool _selected;
        private bool _hovered;

        public AppTile(CommandAppTileGrid grid, InstalledAppChoice choice)
        {
            _grid = grid;
            Choice = choice;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = false;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.ListItem;
            AccessibleName = choice.Name;
            AccessibleDescription = "App in " + AppCategories.Label(AppCategories.Classify(choice));
            BackColor = SystemColors.Control;
        }

        public InstalledAppChoice Choice { get; }

        public int BaseTop { get; set; }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette;
            BackColor = palette.CardBackground;
            Invalidate();
        }

        public void SetSelected(bool selected)
        {
            if (_selected == selected) return;
            _selected = selected;
            Invalidate();
        }

        public void RefreshIcon()
        {
            _visualResolved = false;
            _visual = null;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hovered = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            _grid.Focus();
            base.OnMouseDown(e);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            _grid.SelectTile(this);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            _grid.ScrollByWheel(e.Delta);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var palette = _palette ?? ThemeCatalog.Resolve("Dark", true);
            var graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(BackColor);
            var bounds = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 1f));
            Color fill;
            Color border;
            if (_selected)
            {
                fill = palette.SelectedBackground;
                border = UiDrawing.Blend(palette.SelectedBackground, palette.Accent, 0.55);
            }
            else if (_hovered)
            {
                fill = palette.HoverBackground;
                border = palette.CardBorder;
            }
            else
            {
                fill = UiDrawing.Blend(palette.CardBackground, palette.TextPrimary, palette.IsDark ? 0.035 : 0.025);
                border = palette.CardBorder;
            }
            UiDrawing.FillRounded(graphics, bounds, fill, 9f);
            UiDrawing.DrawRounded(graphics, bounds, border, 8.5f, 1f);

            var iconRect = new RectangleF(8f, (Height - IconSize) / 2f, IconSize, IconSize);
            if (!_visualResolved)
            {
                _visualResolved = true;
                _visual = _grid.ResolveIcon(Choice);
            }
            var icon = _visual;
            if (icon is { Kind: CommandIconKind.Application, Image: not null })
            {
                var previousInterpolation = graphics.InterpolationMode;
                var previousOffset = graphics.PixelOffsetMode;
                try
                {
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    graphics.DrawImage(icon.Image, iconRect);
                }
                finally
                {
                    graphics.InterpolationMode = previousInterpolation;
                    graphics.PixelOffsetMode = previousOffset;
                }
            }
            else
            {
                var tileFill = UiDrawing.Blend(palette.CardBackground, palette.Accent, palette.IsDark ? 0.18 : 0.11);
                UiDrawing.FillRounded(graphics, iconRect, tileFill, 6f);
                if (icon is { Kind: CommandIconKind.Glyph })
                {
                    TextRenderer.DrawText(graphics, AppIconResolver.GlyphCharacter(icon.Glyph).ToString(), GlyphFont, Rectangle.Round(iconRect), palette.Accent,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                }
                else
                {
                    var initial = icon is { Kind: CommandIconKind.Initial } ? icon.Initial ?? "?" : AppIconResolver.InitialFor(new CommandMapping(Choice.Name, Choice.Target, Choice.Aliases, Array.Empty<string>()));
                    TextRenderer.DrawText(graphics, initial, InitialFont, Rectangle.Round(iconRect), palette.Accent,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                }
            }

            var textRect = new Rectangle(36, 0, Math.Max(0, Width - 36 - 8), Height);
            TextRenderer.DrawText(graphics, Choice.Name, TileFont, textRect, palette.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            if (Focused && _selected) ControlPaint.DrawFocusRectangle(graphics, new Rectangle(2, 2, Math.Max(1, Width - 5), Math.Max(1, Height - 5)), palette.TextPrimary, fill);
        }
    }
}
