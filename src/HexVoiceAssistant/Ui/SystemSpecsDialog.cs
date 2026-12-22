using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Read-only "System specs" modal dialog for the System page. Shows the full hardware/software snapshot as grouped
/// cards (This PC, Processor, Memory, Graphics, Storage, Motherboard &amp; BIOS, Software &amp; display), with Close
/// (Esc) and an optional Copy details button that puts the same plain-text sheet on the clipboard. Purely
/// presentational: it reads the supplied snapshot, never captures, writes settings or logs values.
/// </summary>
internal static class SystemSpecsDialog
{
    internal const string TitleText = "System specs";
    internal const string WindowTitle = "System specs - " + AppInfo.Name;
    internal const string CloseAccessibleName = "Close";
    internal const string CopyAccessibleName = "Copy details";

    /// <summary>Shows the themed modal specs dialog. owner may be null (or a hidden/minimized form); in quiet harness mode the window is off-screen and non-activating like the other dialogs.</summary>
    public static void Show(IWin32Window? owner, ThemePalette palette, SystemPageSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(palette);
        ArgumentNullException.ThrowIfNull(snapshot);
        var host = owner as Form;
        var useOwner = host is not null && !host.IsDisposed && host.IsHandleCreated && host.Visible && host.WindowState != FormWindowState.Minimized;
        using var dialog = new SpecsDialog(palette, snapshot);
        if (useOwner)
        {
            dialog.StartPosition = FormStartPosition.CenterParent;
            dialog.ShowDialog(host);
        }
        else
        {
            if (!UiTestMode.Quiet) dialog.StartPosition = FormStartPosition.CenterScreen;
            dialog.ShowDialog();
        }
    }

    /// <summary>
    /// Plain-text spec sheet used by Copy details and the unit tests. One block per section; every captured value
    /// appears, and missing/unknown values fall back to readable wording instead of throwing. Deterministic
    /// (invariant date/number formatting) and newline-only so clipboard text reads the same everywhere.
    /// </summary>
    internal static string BuildPlainText(SystemPageSnapshot snapshot)
    {
        if (snapshot is null)
            return "System specs" + "\n" + "============" + "\n\nSystem information unavailable.\n";

        var builder = new StringBuilder();
        builder.Append(TitleText).Append('\n');
        builder.Append("============").Append('\n');
        foreach (var section in BuildSections(snapshot))
        {
            builder.Append('\n').Append(section.Title).Append('\n');
            foreach (var row in section.Rows)
            {
                builder.Append("  ").Append(row.Label);
                builder.Append(row.Label.EndsWith(":", StringComparison.Ordinal) ? " " : ": ");
                builder.Append(row.Value).Append('\n');
            }
        }
        builder.Append('\n').Append(ReadOnlyNote).Append('\n');
        return builder.ToString();
    }

    internal const string ReadOnlyNote = "Read-only snapshot; values are shown here only and are never written to the activity log.";

    private static string CapturedText(DateTimeOffset atLocal) =>
        atLocal == default
            ? "Unknown"
            : SystemMetrics.FormatLocalDate(atLocal) + " at " + SystemMetrics.FormatLocalTime(atLocal);

    private static string Clean(string? value) => string.IsNullOrWhiteSpace(value) ? string.Empty : value!.Trim();

    private static string Or(string? value, string fallback)
    {
        var clean = Clean(value);
        return clean.Length == 0 ? fallback : clean;
    }

    private static string FormatDriveDetail(DriveSnapshot drive)
    {
        var parts = new List<string>(5);
        if (drive.IsSystem) parts.Add("system");
        var label = Clean(drive.VolumeLabel);
        if (label.Length > 0) parts.Add(label);
        var kind = Clean(drive.Kind);
        if (kind.Length > 0) parts.Add(kind);
        if (!drive.Ready || drive.TotalBytes <= 0)
        {
            parts.Add("not ready");
            return string.Join(" · ", parts);
        }
        var free = Math.Clamp(drive.FreeBytes, 0, drive.TotalBytes);
        var percent = SystemMetrics.DriveUsedPercent(free, drive.TotalBytes) ?? 0;
        parts.Add(SystemMetrics.FormatBytes(free) + " free of " + SystemMetrics.FormatBytes(drive.TotalBytes) +
                  " (" + percent.ToString(CultureInfo.InvariantCulture) + "% used)");
        return string.Join(" · ", parts);
    }

    private static string DriveRowLabel(DriveSnapshot drive) =>
        string.IsNullOrWhiteSpace(drive.Name) ? "Drive" : drive.Name.Trim();

    private sealed record SpecSection(string Title, string Glyph, IReadOnlyList<(string Label, string Value)> Rows);

    /// <summary>Builds the ordered section/row model shared by the dialog cards and BuildPlainText.</summary>
    private static IReadOnlyList<SpecSection> BuildSections(SystemPageSnapshot snapshot)
    {
        var sections = new List<SpecSection>(7);

        // ----- This PC -----
        var thisPc = new List<(string Label, string Value)>
        {
            ("Computer name", Or(snapshot.ComputerName, "Not reported")),
            ("Windows", Or(snapshot.WindowsEdition, Or(snapshot.OperatingSystem, "Windows information unavailable"))),
            ("Operating system", Or(snapshot.OperatingSystem, "Not reported")),
            ("Architecture", Or(snapshot.Architecture, "Not reported")),
            ("Uptime", SystemMetrics.FormatUptime(snapshot.Uptime)),
        };
        sections.Add(new SpecSection("This PC", "\uE7F4", thisPc));

        // ----- Processor -----
        var processor = new List<(string Label, string Value)>
        {
            ("Processor", SystemMetrics.FormatCpuName(snapshot.CpuName)),
            ("Cores & threads", SystemMetrics.FormatCpuDetails(snapshot.CpuCores, snapshot.CpuThreads, snapshot.CpuBaseMhz)),
        };
        if (snapshot.CpuAvailable && snapshot.CpuUsagePercent is int cpuUsage)
            processor.Add(("Current usage", Math.Clamp(cpuUsage, 0, 100).ToString(CultureInfo.InvariantCulture) + "%"));
        sections.Add(new SpecSection("Processor", "\uE950", processor));

        // ----- Memory -----
        var memory = new List<(string Label, string Value)>();
        if (snapshot.MemoryTotalBytes > 0)
        {
            var used = Math.Clamp(snapshot.MemoryUsedBytes, 0, snapshot.MemoryTotalBytes);
            var percent = SystemMetrics.MemoryPercent(used, snapshot.MemoryTotalBytes) ?? 0;
            memory.Add(("Installed", SystemMetrics.FormatBytes(snapshot.MemoryTotalBytes)));
            memory.Add(("In use", SystemMetrics.FormatBytes(used) + " (" + percent.ToString(CultureInfo.InvariantCulture) + "%)"));
        }
        else
        {
            memory.Add(("Installed", "Memory information unavailable"));
            memory.Add(("In use", "Unavailable"));
        }
        sections.Add(new SpecSection("Memory", "\uE964", memory));

        // ----- Graphics -----
        var graphics = new List<(string Label, string Value)>();
        if (snapshot.Gpus is null || snapshot.Gpus.Count == 0)
        {
            graphics.Add(("Adapter", "GPU information unavailable"));
        }
        else
        {
            long totalDedicated = 0;
            for (var i = 0; i < snapshot.Gpus.Count; i++)
            {
                var gpu = snapshot.Gpus[i];
                if (gpu is null) continue;
                var n = (graphics.Count == 0 && i == 0 ? 1 : i + 1).ToString(CultureInfo.InvariantCulture);
                var name = Clean(gpu.Name);
                graphics.Add(("GPU " + n, name.Length > 0 ? name : "Graphics adapter " + n));
                graphics.Add(("GPU " + n + " driver", Or(gpu.DriverVersion, "Not reported")));
                var vram = Math.Max(0, gpu.DedicatedMemoryBytes);
                graphics.Add(("GPU " + n + " VRAM", vram > 0 ? SystemMetrics.FormatBytes(vram) : "Not reported"));
                totalDedicated += vram;
            }
            if (totalDedicated > 0) graphics.Add(("Total VRAM", SystemMetrics.FormatBytes(totalDedicated)));
        }
        sections.Add(new SpecSection("Graphics", "\uE7F8", graphics));

        // ----- Storage -----
        var storage = new List<(string Label, string Value)>();
        if (snapshot.Drives is not null && snapshot.Drives.Count > 0)
        {
            long free = 0, total = 0;
            var readyCount = 0;
            foreach (var drive in snapshot.Drives)
            {
                if (drive is null || !drive.Ready || drive.TotalBytes <= 0) continue;
                readyCount++;
                total += drive.TotalBytes;
                free += Math.Clamp(drive.FreeBytes, 0, drive.TotalBytes);
            }
            var summary = readyCount == 0
                ? "No ready drives captured"
                : readyCount.ToString(CultureInfo.InvariantCulture) + (readyCount == 1 ? " drive" : " drives") + " · " +
                  SystemMetrics.FormatBytes(free) + " free of " + SystemMetrics.FormatBytes(total) + " total";
            storage.Add(("Summary", summary));
            foreach (var drive in snapshot.Drives)
            {
                if (drive is null) continue;
                storage.Add((DriveRowLabel(drive), FormatDriveDetail(drive)));
            }
        }
        else if (snapshot.DriveTotalBytes > 0)
        {
            var single = new DriveSnapshot(
                string.IsNullOrWhiteSpace(snapshot.DriveName) ? "Drive" : snapshot.DriveName.Trim(),
                string.Empty, string.Empty, true, snapshot.DriveReady, snapshot.DriveFreeBytes, snapshot.DriveTotalBytes);
            storage.Add(("Summary", single.Ready
                ? "1 drive · " + SystemMetrics.FormatBytes(Math.Clamp(single.FreeBytes, 0, single.TotalBytes)) + " free of " +
                  SystemMetrics.FormatBytes(single.TotalBytes) + " total"
                : "No ready drives captured"));
            storage.Add((DriveRowLabel(single), FormatDriveDetail(single)));
        }
        else
        {
            storage.Add(("Drives", "No drives captured"));
        }
        sections.Add(new SpecSection("Storage", "\uE8B7", storage));

        // ----- Motherboard & BIOS -----
        sections.Add(new SpecSection("Motherboard & BIOS", "\uE713", new List<(string Label, string Value)>
        {
            ("Motherboard", Or(snapshot.Motherboard, "Motherboard information unavailable")),
            ("BIOS", Or(snapshot.Bios, "BIOS information unavailable")),
        }));

        // ----- Software & display -----
        sections.Add(new SpecSection("Software & display", "\uE706", new List<(string Label, string Value)>
        {
            (".NET runtime", Or(snapshot.RuntimeVersion, "Runtime information unavailable")),
            ("App version", Or(snapshot.AppVersion, "Version information unavailable")),
            ("Display", SystemMetrics.FormatDisplay(snapshot.MonitorCount, snapshot.PrimaryDisplay)),
            ("Captured", CapturedText(snapshot.CapturedAtLocal)),
        }));

        return sections;
    }

    private static GraphicsPath RoundedPath(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        var diameter = Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height));
        if (diameter <= 0f)
        {
            path.AddRectangle(bounds);
            return path;
        }
        var arc = new RectangleF(bounds.X, bounds.Y, diameter, diameter);
        path.AddArc(arc, 180, 90);
        arc.X = bounds.Right - diameter;
        path.AddArc(arc, 270, 90);
        arc.Y = bounds.Bottom - diameter;
        path.AddArc(arc, 0, 90);
        arc.X = bounds.X;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>One rounded themed card: accent glyph + heading, then label/value rows that wrap within the card.</summary>
    private sealed class SpecCard : TableLayoutPanel
    {
        private static readonly Font HeadingFont = new("Segoe UI", 11F, FontStyle.Bold, GraphicsUnit.Point);
        private static readonly Font GlyphFont = new("Segoe MDL2 Assets", 12F, FontStyle.Regular, GraphicsUnit.Point);
        private static readonly Font LabelFont = new("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        private static readonly Font ValueFont = new("Segoe UI", 9.25F, FontStyle.Regular, GraphicsUnit.Point);

        private readonly ThemePalette _palette;

        public SpecCard(ThemePalette palette, SpecSection section)
        {
            _palette = palette;
            SuspendLayout();
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Dock = DockStyle.Fill;
            Margin = new Padding(0, 0, 0, 12);
            Padding = new Padding(18, 14, 18, 16);
            BackColor = palette.WindowBackground;
            DoubleBuffered = true;
            ColumnCount = 2;
            ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 132));
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            RowCount = 0;

            // Heading: small accent glyph tile + section title.
            var head = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 8),
                Padding = new Padding(0),
                ColumnCount = 2,
                RowCount = 1,
                BackColor = palette.CardBackground,
            };
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 30));
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            head.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var icon = new Label
            {
                Text = section.Glyph,
                Font = GlyphFont,
                ForeColor = palette.Accent,
                BackColor = palette.CardBackground,
                AutoSize = true,
                UseMnemonic = false,
                Margin = new Padding(0, 1, 0, 0),
                AccessibleName = section.Title + " icon",
            };
            var title = new Label
            {
                Text = section.Title,
                Font = HeadingFont,
                ForeColor = palette.TextPrimary,
                BackColor = palette.CardBackground,
                AutoSize = true,
                UseMnemonic = false,
                Margin = new Padding(0, 0, 0, 0),
            };
            head.Controls.Add(icon, 0, 0);
            head.Controls.Add(title, 1, 0);
            RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(head, 0, 0);
            SetColumnSpan(head, 2);
            RowCount = 1;

            foreach (var row in section.Rows)
            {
                var label = new Label
                {
                    Text = row.Label,
                    Font = LabelFont,
                    ForeColor = palette.TextSecondary,
                    BackColor = palette.CardBackground,
                    AutoSize = true,
                    UseMnemonic = false,
                    Anchor = AnchorStyles.Left | AnchorStyles.Top,
                    Margin = new Padding(0, 5, 12, 5),
                };
                var value = new Label
                {
                    Text = row.Value,
                    Font = ValueFont,
                    ForeColor = palette.TextPrimary,
                    BackColor = palette.CardBackground,
                    AutoSize = true,
                    UseMnemonic = false,
                    Anchor = AnchorStyles.Left | AnchorStyles.Right,
                    Margin = new Padding(0, 4, 0, 4),
                };
                RowStyles.Add(new RowStyle(SizeType.AutoSize));
                Controls.Add(label, 0, RowCount);
                Controls.Add(value, 1, RowCount);
                RowCount++;
            }
            ResumeLayout(true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Rounded card on the window background: fill the card body and a hairline border, then let the
            // layout children paint their own card-coloured labels on top.
            var parentColor = Parent?.BackColor ?? _palette.WindowBackground;
            e.Graphics.Clear(parentColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1.5f), Math.Max(1f, Height - 1.5f));
            using var path = RoundedPath(bounds, 12f);
            using var fill = new SolidBrush(_palette.CardBackground);
            using var border = new Pen(_palette.CardBorder);
            e.Graphics.FillPath(fill, path);
            e.Graphics.DrawPath(border, path);
        }
    }

    private sealed class SpecsDialog : Form
    {
        private readonly ThemePalette _palette;
        private readonly SystemPageSnapshot _snapshot;
        private readonly ModernButton _closeButton;
        private readonly ModernButton _copyButton;
        private readonly Label _statusLabel;
        private readonly Panel _header;
        private readonly Panel _footer;
        private readonly Panel _scrollHost;
        private readonly Panel _scroll;
        private readonly TableLayoutPanel _grid;
        private readonly ModernScrollBar _scrollBar;
        private bool _syncingScroll;

        public SpecsDialog(ThemePalette palette, SystemPageSnapshot snapshot)
        {
            _palette = palette;
            _snapshot = snapshot;
            Text = WindowTitle;
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            AutoScaleMode = AutoScaleMode.Font;
            StartPosition = FormStartPosition.Manual;
            BackColor = palette.WindowBackground;
            ForeColor = palette.TextPrimary;
            TopMost = true;
            ShowInTaskbar = false;
            ShowIcon = false;
            MinimizeBox = false;
            MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            KeyPreview = true;
            ClientSize = new Size(820, 640);
            if (UiTestMode.Quiet)
            {
                Location = UiTestMode.Offscreen;
                ShowInTaskbar = false;
            }

            _header = new Panel { Dock = DockStyle.Top, Height = 78, BackColor = palette.WindowBackground };
            var heading = new Label
            {
                Text = TitleText,
                Font = new Font("Segoe UI", 16F, FontStyle.Bold, GraphicsUnit.Point),
                ForeColor = palette.TextPrimary,
                BackColor = palette.WindowBackground,
                AutoSize = true,
                UseMnemonic = false,
                Location = new Point(24, 16),
            };
            var subtitle = new Label
            {
                Text = "This PC's hardware and software at a glance",
                Font = new Font("Segoe UI", 9.25F, FontStyle.Regular, GraphicsUnit.Point),
                ForeColor = palette.TextSecondary,
                BackColor = palette.WindowBackground,
                AutoSize = true,
                UseMnemonic = false,
                Location = new Point(26, 50),
            };
            var badge = new Label
            {
                Text = "READ-ONLY",
                Font = new Font("Segoe UI", 8F, FontStyle.Bold, GraphicsUnit.Point),
                ForeColor = palette.Accent,
                BackColor = palette.SelectedBackground,
                AutoSize = true,
                UseMnemonic = false,
                Padding = new Padding(8, 4, 8, 4),
                Location = new Point(ClientSize.Width - 24 - 88, 24),
            };
            _header.Controls.Add(heading);
            _header.Controls.Add(subtitle);
            _header.Controls.Add(badge);
            _header.Paint += (_, e) =>
            {
                using var pen = new Pen(palette.Divider);
                e.Graphics.DrawLine(pen, 0, _header.Height - 1, _header.Width, _header.Height - 1);
            };

            // AutoScroll does the wheel/keyboard scrolling, but its white native scrollbar does not fit the theme:
            // hide it (the same trick the main pages and app picker use) and mirror the offset on a slim themed bar.
            _scroll = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = palette.WindowBackground,
                Padding = new Padding(0),
            };
            _grid = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top,
                BackColor = palette.WindowBackground,
                ColumnCount = 1,
                RowCount = 0,
                Padding = new Padding(20, 12, 20, 6),
            };
            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (var section in BuildSections(snapshot))
            {
                _grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                var card = new SpecCard(palette, section) { Dock = DockStyle.Fill };
                _grid.Controls.Add(card, 0, _grid.RowCount);
                _grid.RowCount++;
            }
            _scroll.Controls.Add(_grid);
            _grid.SizeChanged += (_, _) => SyncSpecsScrollBar();
            _scroll.HandleCreated += (_, _) => { NativeScrollBars.HideAndRepaint(_scroll); SyncSpecsScrollBar(); };
            _scroll.Scroll += (_, _) => { NativeScrollBars.HideAndRepaint(_scroll); SyncSpecsScrollBar(); };
            _scroll.Resize += (_, _) => { NativeScrollBars.Hide(_scroll); SyncSpecsScrollBar(); };
            _scroll.Layout += (_, _) => SyncSpecsScrollBar();
            _scrollBar = new ModernScrollBar
            {
                Dock = DockStyle.Right,
                Width = 16,
                TabStop = false,
                Text = "Specs scroll",
                AccessibleName = "Specs scroll",
            };
            _scrollBar.ApplyTheme(palette, palette.WindowBackground);
            _scrollBar.ValueChanged += (_, _) => ScrollSpecsFromBar();
            _scrollHost = new Panel { Dock = DockStyle.Fill, BackColor = palette.WindowBackground, Padding = new Padding(0) };
            _scrollHost.Controls.Add(_scroll);
            _scrollHost.Controls.Add(_scrollBar);

            _footer = new Panel { Dock = DockStyle.Bottom, Height = 72, BackColor = palette.WindowBackground };
            var captured = new Label
            {
                Text = "Captured " + CapturedText(snapshot.CapturedAtLocal),
                Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point),
                ForeColor = palette.TextSecondary,
                BackColor = palette.WindowBackground,
                AutoSize = true,
                UseMnemonic = false,
                Location = new Point(24, 12),
            };
            var note = new Label
            {
                Text = "Read-only snapshot · values are never written to the activity log.",
                Font = new Font("Segoe UI", 8.75F, FontStyle.Regular, GraphicsUnit.Point),
                ForeColor = palette.TextSecondary,
                BackColor = palette.WindowBackground,
                AutoSize = true,
                UseMnemonic = false,
                Location = new Point(24, 30),
            };
            _statusLabel = new Label
            {
                Text = string.Empty,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
                ForeColor = palette.Success,
                BackColor = palette.WindowBackground,
                AutoSize = true,
                UseMnemonic = false,
                Location = new Point(24, 48),
            };
            _copyButton = new ModernButton
            {
                Text = CopyAccessibleName,
                AccessibleName = CopyAccessibleName,
                Kind = ButtonKind.Secondary,
                Size = new Size(122, 36),
                Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
                TabIndex = 0,
            };
            _closeButton = new ModernButton
            {
                Text = CloseAccessibleName,
                AccessibleName = CloseAccessibleName,
                Kind = ButtonKind.Primary,
                Size = new Size(96, 36),
                Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
                DialogResult = DialogResult.Cancel,
                TabIndex = 1,
            };
            _copyButton.ApplyTheme(palette, palette.WindowBackground);
            _closeButton.ApplyTheme(palette, palette.WindowBackground);
            _closeButton.Click += (_, _) => { };
            _copyButton.Click += (_, _) => CopyDetails();
            var right = ClientSize.Width - 24;
            _closeButton.Location = new Point(right - _closeButton.Width, 18);
            _copyButton.Location = new Point(_closeButton.Left - 10 - _copyButton.Width, 18);

            _footer.Controls.Add(captured);
            _footer.Controls.Add(note);
            _footer.Controls.Add(_statusLabel);
            _footer.Controls.Add(_copyButton);
            _footer.Controls.Add(_closeButton);
            _footer.Paint += (_, e) =>
            {
                using var pen = new Pen(palette.Divider);
                e.Graphics.DrawLine(pen, 0, 0, _footer.Width, 0);
            };

            // Fill first, then the docked header/footer so the fill panel gets the remaining middle area.
            Controls.Add(_scrollHost);
            Controls.Add(_header);
            Controls.Add(_footer);
            CancelButton = _closeButton;
            ActiveControl = _closeButton;
        }

        private void CopyDetails()
        {
            try
            {
                Clipboard.SetText(BuildPlainText(_snapshot));
                _statusLabel.Text = "Copied.";
                _statusLabel.ForeColor = _palette.Success;
            }
            catch (Exception)
            {
                _statusLabel.Text = "Couldn't copy details.";
                _statusLabel.ForeColor = _palette.Danger;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if ((keyData & Keys.KeyCode) == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            WindowChrome.Apply(Handle, _palette);
        }

        protected override bool ShowWithoutActivation => UiTestMode.Quiet || base.ShowWithoutActivation;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                return UiTestMode.ApplyNoActivate(cp);
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            SyncSpecsScrollBar();
            if (IsHandleCreated) BeginInvoke(new Action(SyncSpecsScrollBar));
            if (!UiTestMode.Quiet) _closeButton.Focus();
        }

        private void SyncSpecsScrollBar()
        {
            if (_syncingScroll || _scrollBar.IsDisposed || _scroll.IsDisposed || _grid.IsDisposed) return;
            var viewport = Math.Max(0, _scroll.ClientSize.Height);
            if (viewport <= 0) return;
            var contentHeight = Math.Max(0, _grid.Height);
            var maxScroll = Math.Max(0, contentHeight - viewport);
            var offset = Math.Clamp(-_scroll.AutoScrollPosition.Y, 0, maxScroll);
            _syncingScroll = true;
            try
            {
                _scrollBar.SetRange(contentHeight, viewport);
                _scrollBar.SetValue(offset);
            }
            finally
            {
                _syncingScroll = false;
            }
        }

        private void ScrollSpecsFromBar()
        {
            if (_syncingScroll || _scrollBar.IsDisposed || _scroll.IsDisposed) return;
            _syncingScroll = true;
            try
            {
                _scroll.AutoScrollPosition = new Point(0, _scrollBar.Value);
            }
            finally
            {
                _syncingScroll = false;
            }
            SyncSpecsScrollBar();
        }
    }
}
