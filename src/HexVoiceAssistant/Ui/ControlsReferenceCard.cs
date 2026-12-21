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

    internal const string MediaNote = "Play Spotify switches to Spotify and presses play; \"play <app>\" works for other apps. There is no song search.";
    internal const string VolumeNote = "Up/down step by 10%; ask for any exact level from 0 to 100.";
    internal const string PowerNote = "Sleep, sign out, restart, shut down, hibernate and scheduled shut down/restart always ask for confirmation first.\nRestart and shut down: 5-second countdown; scheduled ones use the delay you say. \"cancel shutdown\" aborts.\nLock happens immediately.";
    internal const string AppsNote = "Switch to, focus and go to jump to an app that's already running.\nMinimize or hide it without a prompt. Close asks first.\nOpen starts any app, or switches to it if already open.";
    internal const string WindowsNote = "For the window you are using: Maximize this window, Restore this window, Snap this window left/right, Center this window, Pin this window on top or Unpin this window, and move it to another monitor.\nOr name an app: Maximize Spotify, Snap Chrome left, Center Discord, Pin Spotify on top, Move Spotify to the next monitor.\nFull screen means maximize; Restore also brings back a minimized app.";
    internal const string SystemNote = "Open Windows settings pages and common folders; answers appear in the tray balloon and Home history.\nEmpty Recycle Bin and Hibernate always confirm first. Timers are session-only and can run while the assistant is stopped.";
    internal const string ScreenshotsNote = "Screenshot in 5 seconds waits, then saves the active monitor; Screenshot all monitors makes one wide image.\nCopy screenshot puts the image on the clipboard instead of a file. Cancel screenshot cancels a pending delay.";
    internal const string PcInfoNote = "Answers appear in the tray notification and Home history; local only, and values are never logged.\nDisk space asks about the system drive unless you name another drive letter.";
    internal const string DisplayNote = "Brightness up/down steps the active monitor by 10%; add \"on all monitors\" to change every supported display.\nTurn off the screen has no confirmation; any key or mouse click wakes it.";
    internal const string UtilitiesNote = "Calculator works offline: + - x /, parentheses, decimals and percent-of.\nGoogle and YouTube open results in your default browser; the query is not logged.\nMore Windows tools are built in: Terminal, PowerShell, Command Prompt, Notepad, Paint, Task Scheduler and more.";
    internal const string Description = "Media, volume, power, app, window, screenshot, system, PC info, brightness, utility and timer controls are built in: no local AI model is needed and no setup is required. Say these phrases out loud — they are not editable commands.";

    internal static readonly string[] MediaPhrases = { "Play / Pause", "Next song", "Skip song", "Previous song", "Stop music", "Play Spotify" };
    internal static readonly string[] VolumePhrases = { "Volume up", "Volume down", "Mute", "Unmute", "Set volume to 40%" };
    internal static readonly string[] PowerPhrases = { "Lock", "Sleep", "Sign out", "Restart", "Shut down", "Cancel shutdown", "Hibernate", "Shut down in 30 minutes", "Restart in 1 hour" };
    internal static readonly string[] AppsPhrases = { "Switch to <app>", "Focus <app>", "Go to <app>", "Close <app>", "Open <app>", "Minimize <app>", "Hide <app>" };
    internal static readonly string[] WindowsPhrases = { "Maximize <app>", "Restore <app>", "Snap <app> left", "Snap <app> right", "Center <app>", "Pin <app> on top", "Unpin <app>", "Move <app> to the next monitor", "Maximize this window", "Snap this window left", "Center this window", "Pin this window on top", "Unpin this window", "Move this window to the next monitor" };
    internal static readonly string[] SystemPhrases = { "Open Bluetooth settings", "Open display settings", "Open Documents", "Open Recycle Bin", "Empty Recycle Bin", "What time is it?", "How much disk space is left?", "System status", "Set a timer for 5 minutes", "Cancel timer" };
    internal static readonly string[] ScreenshotsPhrases = { "Take a screenshot", "Screenshot in 5 seconds", "Screenshot all monitors", "Copy screenshot to clipboard", "Cancel screenshot" };
    internal static readonly string[] PcInfoPhrases = { "What CPU do I have?", "CPU usage", "What version of Windows?", "What's my computer name?", "How much disk space is left on D:?", "What's my screen resolution?" };
    internal static readonly string[] DisplayPhrases = { "Brightness up", "Brightness down", "Set brightness to 50%", "What's my brightness?", "Brightness up on all monitors", "Turn off the screen" };
    internal static readonly string[] UtilitiesPhrases = { "What is 12 times 8?", "What's 20% of 80?", "Calculate (12 + 8) * 3", "Google <query>", "YouTube <query>", "Open PowerShell", "Open Notepad", "Open Task Scheduler", "Open Terminal", "Open Disk Cleanup" };

    internal static CardPanel Build(ThemePalette palette)
    {
        var card = new CardPanel
        {
            Height = 420,
            Padding = new Padding(24, 22, 24, 24),
            Margin = new Padding(0, 0, 0, 16),
            AccessibleName = "Voice controls",
            AccessibleRole = AccessibleRole.Grouping,
            // Keep the reference card at a comfortable reading width on very wide windows; spanning 1500+ px also
            // inflates the nested group table rows (large blank gaps between groups) on WinForms.
            MaximumSize = new Size(780, 0),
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

        // Ten labelled groups: 2 x 5 at normal widths, which also stays compact on full-screen pages.
        var groups = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 5, Margin = new Padding(0), Padding = new Padding(0), BackColor = palette.CardBackground };
        groups.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        groups.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        groups.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        groups.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        groups.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        groups.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        groups.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        groups.Controls.Add(BuildGroup(palette, "Media", MediaGlyph, MediaPhrases, MediaNote, 38, new Padding(0, 0, 16, 14)), 0, 0);
        groups.Controls.Add(BuildGroup(palette, "Volume", VolumeGlyph, VolumePhrases, VolumeNote, 26, new Padding(0, 0, 0, 14)), 1, 0);
        groups.Controls.Add(BuildGroup(palette, "Power", PowerGlyph, PowerPhrases, PowerNote, 80, new Padding(0, 0, 16, 14)), 0, 1);
        groups.Controls.Add(BuildGroup(palette, "Apps", AppsGlyph, AppsPhrases, AppsNote, 56, new Padding(0, 0, 0, 14)), 1, 1);
        // Row 2: window management and system/timer controls.
        groups.Controls.Add(BuildGroup(palette, "Windows", WindowsGlyph, WindowsPhrases, WindowsNote, 112, new Padding(0, 0, 16, 14)), 0, 2);
        groups.Controls.Add(BuildGroup(palette, "System", SystemGlyph, SystemPhrases, SystemNote, 56, new Padding(0, 0, 0, 14)), 1, 2);
        // Row 3: screenshot tools and extra PC info readouts.
        groups.Controls.Add(BuildGroup(palette, "Screenshots", ScreenshotsGlyph, ScreenshotsPhrases, ScreenshotsNote, 56, new Padding(0, 0, 16, 14)), 0, 3);
        groups.Controls.Add(BuildGroup(palette, "PC info", PcInfoGlyph, PcInfoPhrases, PcInfoNote, 62, new Padding(0, 0, 0, 14)), 1, 3);
        // Row 4: brightness/display and utilities (calculator, web search, more Windows tools).
        groups.Controls.Add(BuildGroup(palette, "Display", DisplayGlyph, DisplayPhrases, DisplayNote, 60, new Padding(0, 0, 16, 0)), 0, 4);
        groups.Controls.Add(BuildGroup(palette, "Utilities", UtilitiesGlyph, UtilitiesPhrases, UtilitiesNote, 88, new Padding(0, 0, 0, 0)), 1, 4);
        AddRow(layout, groups);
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

    /// <summary>One read-only phrase pill. A real Label (so accessibility sees its text), painted as a rounded chip.</summary>
    private sealed class ReferenceChip : Label, IThemedControl
    {
        private const int HeightValue = 27;
        private const int HorizontalPadding = 20;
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
            Text = text;
            AccessibleName = text;
            AccessibleDescription = "Built-in voice command";
            Font = new Font("Segoe UI", 8.75F, accent ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            var width = TextRenderer.MeasureText(text, Font).Width + HorizontalPadding;
            Size = new Size(Math.Max(32, width), HeightValue);
            Margin = new Padding(0, 0, 6, 6);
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
            var bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Color fill;
            Color border;
            Color fore;
            if (_accent)
            {
                fill = UiDrawing.Blend(_surface, palette.Accent, palette.IsDark ? 0.22 : 0.12);
                border = UiDrawing.Blend(fill, palette.Accent, 0.5);
                fore = palette.Accent;
            }
            else
            {
                fill = UiDrawing.Blend(_surface, palette.TextPrimary, palette.IsDark ? 0.055 : 0.03);
                border = UiDrawing.Blend(fill, palette.CardBorder, 0.9);
                fore = palette.TextPrimary;
            }
            UiDrawing.FillRounded(graphics, bounds, fill, Height / 2f);
            UiDrawing.DrawRounded(graphics, bounds, border, Height / 2f - 0.5f, 1f);
            TextRenderer.DrawText(graphics, Text, Font, new Rectangle(0, 0, Width, Height), fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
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
