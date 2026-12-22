using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Read-only "Voice controls" reference card for the Commands page. It lists the built-in media, volume, power, app,
/// window, screenshot, system, PC info, brightness, utility and timer phrases — which are not editable command mappings — as accessible pill chips in ten labelled groups. The
/// card is purely presentational: nothing here executes a command, and the Commands search never filters it.
/// </summary>
internal static class ControlsReferenceCard
{
    internal const string MediaGlyph = "\uE768";
    internal const string VolumeGlyph = "\uE767";
    internal const string PowerGlyph = "\uE7E8";
    internal const string AppsGlyph = "\uE8A9";
    internal const string WindowsGlyph = "\uE7F4";
    internal const string SystemGlyph = "\uE713";
    internal const string ScreenshotsGlyph = "\uE722";
    internal const string PcInfoGlyph = "\uE946";
    internal const string DisplayGlyph = "\uE706";
    internal const string UtilitiesGlyph = "\uE8EF";

    internal const string MediaNote = "Play, pause, skip, stop. No song search.";
    internal const string VolumeNote = "10% steps or an exact level; add \"on all monitors\" for brightness.";
    internal const string PowerNote = "Power actions confirm first; Lock is immediate.";
    internal const string AppsNote = "Running apps by name; Close asks first.";
    internal const string WindowsNote = "Same words with \"this window\" work on the active window.";
    internal const string SystemNote = "Settings pages, folders, GPU/process/drive info and timers. Values are never logged.";
    internal const string ScreenshotsNote = "Take a screenshot asks what to capture; ShareX is offered when installed.";
    internal const string UtilitiesNote = "Calculator (+ - x / and %). Google/YouTube opens your browser.";
    internal const string Description = "Built in: no local AI model, no setup. Say these out loud — they are not editable commands. Nothing here is clickable.";

    internal static readonly string[] MediaPhrases = { "Play / Pause", "Next song", "Skip song", "Previous song", "Stop music", "Play Spotify" };
    internal static readonly string[] VolumePhrases = { "Volume up", "Volume down", "Mute", "Unmute", "Set volume to 40%", "Brightness up", "Brightness down", "Set brightness to 50%", "What's my brightness?", "Turn off the screen" };
    internal static readonly string[] PowerPhrases = { "Lock", "Sleep", "Sign out", "Restart", "Shut down", "Cancel shutdown", "Hibernate", "Shut down in 30 minutes", "Restart in 1 hour" };
    internal static readonly string[] AppsPhrases = { "Switch to <app>", "Focus <app>", "Go to <app>", "Minimize <app>", "Hide <app>", "Close <app>", "Open <app>" };
    internal static readonly string[] WindowsPhrases = { "Maximize <app>", "Restore <app>", "Snap <app> left", "Snap <app> right", "Center <app>", "Pin <app> on top", "Unpin <app>", "Move <app> to the next monitor" };
    internal static readonly string[] SystemPhrases = { "Open Bluetooth settings", "Open display settings", "Open Documents", "Open Recycle Bin", "Empty Recycle Bin", "What time is it?", "How much disk space is left?", "System status", "Set a timer for 5 minutes", "Cancel timer", "What's my GPU?", "GPU usage", "What's using my CPU?", "How many processes are running?", "List my drives", "How much RAM do I have?" };
    internal static readonly string[] ScreenshotsPhrases = { "Take a screenshot", "Screenshot in 5 seconds", "Screenshot all monitors", "Copy screenshot to clipboard", "Cancel screenshot", "ShareX screenshot" };
    internal static readonly string[] UtilitiesPhrases = { "What is 12 times 8?", "What's 20% of 80?", "Calculate (12 + 8) * 3", "Google <query>", "YouTube <query>", "Open PowerShell", "Open Notepad", "Open Task Scheduler", "Open Terminal" };

    internal static CardPanel Build(ThemePalette palette)
    {
        var card = new CardPanel
        {
            Height = 420,
            Padding = new Padding(24, 22, 24, 24),
            Margin = new Padding(0, 0, 0, 16),
            AccessibleName = "Voice controls",
            AccessibleRole = AccessibleRole.Grouping,
            // No fixed maximum width: like every other Commands card this fills the content width, and the groups
            // inside reflow responsively (2 / 3 / 4 balanced columns - see ReferenceGroupsHost).
        };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 0, Margin = new Padding(0), Padding = new Padding(0), BackColor = palette.CardBackground };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.Controls.Add(layout);

        // Heading + a quiet "BUILT IN" badge on the right.
        var titleRow = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 2), Padding = new Padding(0), BackColor = palette.CardBackground };
        titleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        titleRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        titleRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var heading = new Label { Text = "Voice controls", AutoSize = true, Font = new Font("Segoe UI", 11.5F, FontStyle.Bold, GraphicsUnit.Point), ForeColor = palette.TextPrimary, BackColor = Color.Transparent, UseMnemonic = false, Margin = new Padding(0, 3, 8, 0) };
        titleRow.Controls.Add(heading, 0, 0);
        titleRow.Controls.Add(new ReferenceChip(palette, "BUILT IN", accent: true) { Margin = new Padding(0, 0, 0, 2) }, 1, 0);
        AddRow(layout, titleRow);

        var description = new Label
        {
            Text = Description,
            AutoSize = false,
            Dock = DockStyle.Fill,
            Height = 38,
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = palette.TextSecondary,
            BackColor = Color.Transparent,
            Tag = "muted",
            UseMnemonic = false,
            Margin = new Padding(0, 0, 0, 10),
        };
        AddRow(layout, description);
        AddRow(layout, new Panel { Height = 1, Dock = DockStyle.Fill, BackColor = palette.Divider, Tag = "divider", Margin = new Padding(0, 0, 0, 12) });

        // Eight compact groups in balanced vertical columns: 2 columns at 980-1299 window widths, 3 at ~1300-1699,
        // 4 at 1700+ (the host rebuilds its columns when its width bucket changes). Columns stretch evenly, every
        // group fills its column, and no grid cell is stretched to the tallest row (no tall row gaps / empty cells).
        var groupsHost = new ReferenceGroupsHost();
        groupsHost.AddGroup(BuildGroup(palette, "Media", MediaGlyph, MediaPhrases, MediaNote, 34, new Padding(0, 0, 0, 10)), MediaPhrases.Length);
        groupsHost.AddGroup(BuildGroup(palette, "Volume & display", VolumeGlyph, VolumePhrases, VolumeNote, 34, new Padding(0, 0, 0, 10)), VolumePhrases.Length);
        groupsHost.AddGroup(BuildGroup(palette, "Power", PowerGlyph, PowerPhrases, PowerNote, 34, new Padding(0, 0, 0, 10)), PowerPhrases.Length);
        groupsHost.AddGroup(BuildGroup(palette, "Apps", AppsGlyph, AppsPhrases, AppsNote, 34, new Padding(0, 0, 0, 10)), AppsPhrases.Length);
        groupsHost.AddGroup(BuildGroup(palette, "Windows", WindowsGlyph, WindowsPhrases, WindowsNote, 34, new Padding(0, 0, 0, 10)), WindowsPhrases.Length);
        groupsHost.AddGroup(BuildGroup(palette, "System & info", SystemGlyph, SystemPhrases, SystemNote, 34, new Padding(0, 0, 0, 10)), SystemPhrases.Length);
        groupsHost.AddGroup(BuildGroup(palette, "Screenshots", ScreenshotsGlyph, ScreenshotsPhrases, ScreenshotsNote, 34, new Padding(0, 0, 0, 10)), ScreenshotsPhrases.Length);
        groupsHost.AddGroup(BuildGroup(palette, "Utilities", UtilitiesGlyph, UtilitiesPhrases, UtilitiesNote, 34, new Padding(0, 0, 0, 10)), UtilitiesPhrases.Length);
        AddRow(layout, groupsHost);

        return card;
    }

    private static TableLayoutPanel BuildGroup(ThemePalette palette, string title, string glyph, string[] phrases, string note, int noteHeight, Padding margin)
    {
        var group = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 0, Margin = margin, Padding = new Padding(0), BackColor = palette.CardBackground };
        group.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var header = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 4), Padding = new Padding(0), BackColor = palette.CardBackground };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.Controls.Add(new ReferenceGlyphTile(palette, glyph) { Margin = new Padding(0, 0, 8, 0) }, 0, 0);
        var heading = new Label { Text = title, AutoSize = true, Font = new Font("Segoe UI", 9.75F, FontStyle.Bold, GraphicsUnit.Point), ForeColor = palette.TextPrimary, BackColor = Color.Transparent, UseMnemonic = false, Margin = new Padding(0, 3, 0, 0) };
        header.Controls.Add(heading, 1, 0);
        AddRow(group, header);

        var chipRow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, FlowDirection = FlowDirection.LeftToRight, Dock = DockStyle.Top, Margin = new Padding(0, 2, 0, 2), Padding = new Padding(0), BackColor = palette.CardBackground };
        foreach (var phrase in phrases) chipRow.Controls.Add(new ReferenceChip(palette, phrase));
        AddRow(group, chipRow);

        var noteLabel = new Label
        {
            Text = note,
            AutoSize = false,
            // Anchor rather than Dock: a Dock=Fill label in an AutoSize row inflates the row to fill the group TLP.
            Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top,
            Width = 300,
            Height = noteHeight,
            Font = new Font("Segoe UI", 8.25F, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = palette.TextSecondary,
            BackColor = Color.Transparent,
            Tag = "muted",
            UseMnemonic = false,
            Margin = new Padding(0, 2, 0, 0),
        };
        AddRow(group, noteLabel);
        return group;
    }

    private static void AddRow(TableLayoutPanel table, Control control)
    {
        var row = table.RowCount;
        table.RowCount = row + 1;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(control, 0, row);
    }

    /// <summary>
    /// Lays the eight reference groups out as balanced vertical columns inside the full-width card: 2 columns at
    /// 980-1299 window widths, 3 at ~1300-1699, 4 at 1700+ (thresholds on the host's own content width, which is
    /// the page width minus paddings). A brute-force assignment (8 groups, at most 4 columns) picks the grouping
    /// that minimises the tallest column (then the sum of squares), so the card stays compact with no stretched
    /// row cells; columns are ordered left-to-right by their first group in the original reading order.
    /// </summary>
    internal sealed class ReferenceGroupsHost : TableLayoutPanel
    {
        private readonly List<(TableLayoutPanel Group, int Weight)> _groups = new();
        private int _columns;
        private bool _rebuilding;

        public ReferenceGroupsHost()
        {
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Dock = DockStyle.Fill;
            Margin = new Padding(0);
            Padding = new Padding(0);
            ColumnCount = 1;
            RowCount = 1;
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        public void AddGroup(TableLayoutPanel group, int weight) => _groups.Add((group, weight));

        /// <summary>
        /// Column bucket from the host's own content width (window width minus the sidebar/header/scrollbar and the
        /// card padding: content = window - 358, or window - 342 when maximized). Window 980-1299 -> 2 columns,
        /// 1300-1699 -> 3, 1700+ (incl. 1920/2560 full screen) -> 4. Boundaries: 942 and 1342.
        /// </summary>
        internal static int ColumnsForWidth(int width) => width >= 1342 ? 4 : (width >= 942 ? 3 : 2);

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            EnsureColumns();
        }

        private void EnsureColumns()
        {
            if (_rebuilding || _groups.Count == 0) return;
            var w = ClientSize.Width;
            if (w <= 0) w = Width;
            if (w <= 0) return;
            var cols = ColumnsForWidth(w);
            if (cols == _columns) return;
            _columns = cols;
            var assignment = BalancedAssignment(_groups.Select(g => g.Weight).ToArray(), cols);
            var columnOrder = Enumerable.Range(0, cols)
                .OrderBy(c => Enumerable.Range(0, _groups.Count).Where(i => assignment[i] == c).DefaultIfEmpty(int.MaxValue).Min())
                .ToArray();
            _rebuilding = true;
            SuspendLayout();
            try
            {
                Controls.Clear();
                ColumnStyles.Clear();
                RowStyles.Clear();
                ColumnCount = cols;
                RowCount = 1;
                for (var c = 0; c < cols; c++) ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / cols));
                RowStyles.Add(new RowStyle(SizeType.AutoSize));
                for (var oi = 0; oi < cols; oi++)
                {
                    var c = columnOrder[oi];
                    var column = new TableLayoutPanel
                    {
                        AutoSize = true,
                        AutoSizeMode = AutoSizeMode.GrowAndShrink,
                        Dock = DockStyle.Fill,
                        Margin = new Padding(0, 0, oi < cols - 1 ? 18 : 0, 0),
                        Padding = new Padding(0),
                        ColumnCount = 1,
                        RowCount = 0,
                    };
                    column.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                    for (var i = 0; i < _groups.Count; i++)
                    {
                        if (assignment[i] != c) continue;
                        var row = column.RowCount;
                        column.RowCount = row + 1;
                        column.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                        column.Controls.Add(_groups[i].Group, 0, row);
                    }
                    Controls.Add(column, oi, 0);
                }
            }
            finally
            {
                ResumeLayout(true);
                _rebuilding = false;
            }
        }

        /// <summary>Exhaustive search (8 groups, at most 4 columns = 65536 cases): minimise the tallest column,
        /// then the sum of squares. Deterministic, runs once per column-count change (a few ms at most).</summary>
        internal static int[] BalancedAssignment(int[] weights, int cols)
        {
            var n = weights.Length;
            var best = new int[n];
            var attempt = new int[n];
            var sums = new int[cols];
            var bestScore = long.MaxValue;
            void Search(int i)
            {
                if (i == n)
                {
                    long max = 0, sq = 0;
                    for (var c = 0; c < cols; c++)
                    {
                        if (sums[c] > max) max = sums[c];
                        sq += (long)sums[c] * sums[c];
                    }
                    var score = max * 1000000L + sq * 1000L;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        Array.Copy(attempt, best, n);
                    }
                    return;
                }
                for (var c = 0; c < cols; c++)
                {
                    attempt[i] = c;
                    sums[c] += weights[i];
                    Search(i + 1);
                    sums[c] -= weights[i];
                }
            }
            Search(0);
            return best;
        }
    }

    /// <summary>One read-only phrase pill. A real Label (so accessibility sees its text), painted as a rounded chip.</summary>
    /// <summary>Plain inline phrase text (deliberately not pill/button styled: the reference is read-only).</summary>
    private sealed class ReferenceChip : Label, IThemedControl
    {
        private const int HeightValue = 21;
        private readonly bool _accent;
        private ThemePalette _palette;
        private Color _surface;

        public ReferenceChip(ThemePalette palette, string text, bool accent = false)
        {
            _palette = palette;
            _surface = palette.CardBackground;
            _accent = accent;
            AutoSize = false;
            UseMnemonic = false;
            TabStop = false;
            Cursor = Cursors.Default;
            Text = text;
            AccessibleName = text;
            AccessibleDescription = "Built-in voice command - reference text only, not a button.";
            Font = new Font("Segoe UI", 8.75F, accent ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            var width = TextRenderer.MeasureText(text, Font).Width + 18;
            Size = new Size(Math.Max(24, width), HeightValue);
            Margin = new Padding(0, 0, 10, 2);
            BackColor = palette.CardBackground;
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
            var palette = _palette;
            var graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(_surface);
            var fore = _accent ? palette.Accent : palette.TextPrimary;
            if (!_accent)
            {
                using var brush = new SolidBrush(UiDrawing.Blend(palette.CardBackground, palette.Accent, palette.IsDark ? 0.8 : 0.7));
                graphics.FillEllipse(brush, 3f, (Height - 4f) / 2f, 4f, 4f);
            }
            TextRenderer.DrawText(graphics, Text, Font, new Rectangle(_accent ? 0 : 12, 0, Width - (_accent ? 0 : 12), Height), fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }


    /// <summary>Small accent-tinted rounded tile with an MDL2 glyph that anchors each group heading.</summary>
    private sealed class ReferenceGlyphTile : Control, IThemedControl
    {
        private const int TileSize = 24;
        private readonly string _glyph;
        private ThemePalette _palette;
        private Color _surface;

        public ReferenceGlyphTile(ThemePalette palette, string glyph)
        {
            _palette = palette;
            _surface = palette.CardBackground;
            _glyph = glyph;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(TileSize, TileSize);
            TabStop = false;
            AccessibleRole = AccessibleRole.Graphic;
            AccessibleName = string.Empty;
            Font = new Font("Segoe MDL2 Assets", 10.5F, FontStyle.Regular, GraphicsUnit.Point);
            BackColor = palette.CardBackground;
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
            var palette = _palette;
            var graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(_surface);
            var fill = UiDrawing.Blend(_surface, palette.Accent, palette.IsDark ? 0.18 : 0.11);
            UiDrawing.FillRounded(graphics, new RectangleF(0, 0, Width, Height), fill, 7f);
            TextRenderer.DrawText(graphics, _glyph, Font, new Rectangle(0, 0, Width, Height), palette.Accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }
}
