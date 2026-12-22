using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>One System dashboard card: the panel plus its column spans in the 12-column wide and 6-column medium grids.</summary>
internal sealed record SystemDashboardCard(CardPanel Card, int WideSpan, int MediumSpan);

/// <summary>
/// The System page's responsive dashboard grid (0.34 redesign): 12 columns at >= 1500 px, 6 columns at >= 1100 px and
/// one column below, with per-card spans (hero 12, CPU 12, memory/GPU/disk 4 each, processes 8 + storage 4,
/// GPU details/timers/quick actions 4 each, specs 12). Cards keep the shared 16 px gap and centred content cap, and
/// are measured with the same auto-fit pass as every other page (<c>MainForm.MeasureAutoFitCard</c>).
/// </summary>
internal sealed class SystemDashboardPanel : Panel
{
    internal const int WideBreakpoint = 1500;
    internal const int MediumBreakpoint = 1100;
    internal const int WideColumns = 12;
    internal const int MediumColumns = 6;
    private readonly List<SystemDashboardCard> _cards = new();
    private readonly List<SystemDashboardCard> _allCards = new();

    internal SystemDashboardPanel()
    {
        Margin = new Padding(0);
        Padding = new Padding(0);
        Tag = "page";
    }

    internal int Columns { get; private set; } = 1;
    internal int RowCount { get; private set; }
    internal IReadOnlyList<SystemDashboardCard> Cards => _cards;

    /// <summary>Adds a card in reading order with its wide (12-col) and medium (6-col) spans.</summary>
    internal void AddCard(CardPanel card, int wideSpan, int mediumSpan = 0)
    {
        card.Margin = new Padding(0);
        var medium = mediumSpan > 0 ? mediumSpan : Math.Max(1, wideSpan / 2);
        var entry = new SystemDashboardCard(card, Math.Max(1, wideSpan), Math.Max(1, medium));
        _cards.Add(entry);
        _allCards.Add(entry);
        Controls.Add(card);
        card.Visible = true;
    }

    /// <summary>
    /// Switches the dashboard between its views (Detailed = all cards; Basic = hero, CPU, memory, processes, storage,
    /// specs) with per-view column spans. Cards not in <paramref name="cards"/> are hidden but kept alive so all
    /// their state and handlers survive a toggle; the next layout packs only the chosen cards.
    /// </summary>
    internal void SetView(IReadOnlyList<SystemDashboardCard> cards)
    {
        var wanted = new HashSet<CardPanel>(cards.Select(c => c.Card));
        foreach (var existing in _allCards) existing.Card.Visible = wanted.Contains(existing.Card);
        _cards.Clear();
        _cards.AddRange(cards);
    }

    internal IReadOnlyList<SystemDashboardCard> AllCards => _allCards;

    /// <summary>Measures every card at its span width, gives each row the tallest card and positions the cards.</summary>
    internal int FitToWidth(int width, Func<CardPanel, int, int> measureCard)
    {
        var count = _cards.Count;
        if (count == 0) { Height = 0; RowCount = 0; Columns = 1; return 0; }
        var columns = width >= WideBreakpoint ? WideColumns : (width >= MediumBreakpoint ? MediumColumns : 1);
        Columns = columns;
        var gap = HandsFreeLayout.CardGap;
        var gridWidth = HandsFreeLayout.GridWidthFor(width);
        var side = HandsFreeLayout.SideMarginFor(width);
        var margin = new Padding(side, 0, side, 0);
        if (Margin != margin) Margin = margin;
        if (Width != gridWidth) Width = gridWidth;
        var unit = (gridWidth - gap * (columns - 1)) / (double)columns;

        var rows = new List<List<(SystemDashboardCard Card, int Col, int Span)>>();
        var current = new List<(SystemDashboardCard Card, int Col, int Span)>();
        var used = 0;
        foreach (var card in _cards)
        {
            var span = columns == 1 ? 1 : (columns == WideColumns ? card.WideSpan : card.MediumSpan);
            span = Math.Clamp(span, 1, columns);
            if (used + span > columns && current.Count > 0)
            {
                rows.Add(current);
                current = new List<(SystemDashboardCard, int, int)>();
                used = 0;
            }
            current.Add((card, used, span));
            used += span;
        }
        if (current.Count > 0) rows.Add(current);
        RowCount = rows.Count;

        var rowHeights = new int[rows.Count];
        for (var r = 0; r < rows.Count; r++)
        {
            foreach (var item in rows[r])
            {
                var w = SpanWidth(unit, gap, item.Span);
                if (item.Card.Card.Width != w) item.Card.Card.Width = w;
                var measured = measureCard(item.Card.Card, w);
                if (measured > rowHeights[r]) rowHeights[r] = measured;
            }
        }
        var top = 0;
        for (var r = 0; r < rows.Count; r++)
        {
            foreach (var item in rows[r])
            {
                var left = (int)Math.Round(item.Col * (unit + gap));
                var w = SpanWidth(unit, gap, item.Span);
                item.Card.Card.SetBounds(left, top, w, rowHeights[r]);
            }
            top += rowHeights[r] + gap;
        }
        var height = Math.Max(0, top - gap);
        if (Height != height) Height = height;
        return height;
    }

    internal static int SpanWidth(double unit, int gap, int span) =>
        Math.Max(120, (int)Math.Round(unit * span + gap * (span - 1)));
}

/// <summary>
/// Hosts the four live KPI tiles (CPU, Memory, GPU, Disk): 4 across on wide cards, 2x2 on narrower cards, 1 column
/// on tiny widths. Tiles are SystemKpiTile controls from SystemLiveVisuals (they paint their own rounded surface).
/// </summary>
internal sealed class SystemKpiRow : Panel
{
    internal const int Gap = 10;
    internal const int TileHeight = 112;
    private readonly List<Control> _tiles = new();
    private bool _adjusting;

    internal SystemKpiRow()
    {
        Margin = new Padding(0);
        Padding = new Padding(0);
        Tag = "kpirow";
        DoubleBuffered = true;
    }

    internal void AddTile(Control tile)
    {
        tile.Margin = new Padding(0);
        _tiles.Add(tile);
        Controls.Add(tile);
    }

    internal static int ColumnsForWidth(int width) => width >= 660 ? 4 : (width >= 360 ? 2 : 1);

    internal int HeightForWidth(int width)
    {
        var cols = ColumnsForWidth(Math.Max(1, width));
        var rows = Math.Max(1, (_tiles.Count + cols - 1) / cols);
        return rows * TileHeight + Math.Max(0, rows - 1) * Gap;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var w = proposedSize.Width > 0 && proposedSize.Width < int.MaxValue ? proposedSize.Width : (Width > 0 ? Width : 640);
        return new Size(w, HeightForWidth(w));
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var w = Math.Max(1, ClientSize.Width);
        var want = HeightForWidth(w);
        if (!_adjusting && Height != want)
        {
            _adjusting = true;
            try { Height = want; } finally { _adjusting = false; }
        }
        var cols = ColumnsForWidth(w);
        var tileW = Math.Max(120, (w - Gap * (cols - 1)) / cols);
        for (var i = 0; i < _tiles.Count; i++)
        {
            var col = i % cols;
            var row = i / cols;
            _tiles[i].SetBounds(col * (tileW + Gap), row * (TileHeight + Gap), tileW, TileHeight);
        }
    }
}

/// <summary>
/// 0.36: the two System view plans as data, so unit tests can assert that Basic really is the small essentials-only
/// set (Live overview + CPU total + System specs — all full width) and that Detailed keeps every card.
/// </summary>
internal static class SystemViewLayoutPlan
{
    public const string BasicHint = "Basic view — the essentials at a glance. Switch to Detailed for per-core CPU, processes, storage, GPU & disk, timers and quick actions.";

    public static readonly (string Name, int Wide, int Medium)[] Basic =
    {
        ("Live overview", 12, 6),
        ("CPU", 12, 6),
        ("System specs", 12, 6),
    };

    public static readonly (string Name, int Wide, int Medium)[] Detailed =
    {
        ("Live overview", 12, 6),
        ("CPU", 12, 6),
        ("Memory", 4, 2),
        ("GPU", 4, 2),
        ("Disk", 4, 2),
        ("Processes", 8, 4),
        ("Storage", 4, 2),
        ("GPU details", 4, 2),
        ("Timers", 4, 2),
        ("Quick actions", 4, 2),
        ("System specs", 12, 6),
    };
}
