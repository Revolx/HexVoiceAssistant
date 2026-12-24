using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Read-only "System specs" modal dialog for the System page. Shows the full hardware/software snapshot as grouped
/// cards (This PC, Processor, Memory, Graphics, Storage, Motherboard &amp; BIOS, Software &amp; display, Drivers &amp; BIOS),
/// with a themed custom scrollbar, click-to-copy values, Copy details, an optional manual BIOS update guide and a
/// read-only Windows Update driver check. Purely presentational: it never installs drivers, flashes a BIOS or writes
/// settings. Values stay in the dialog/Clipboard; the activity log only records metadata (OPEN_URL_DRY_RUN url=... in
/// dry-run mode).
/// </summary>
internal static class SystemSpecsDialog
{
    internal const string TitleText = "System specs";
    internal const string WindowTitle = "System specs - " + AppInfo.Name;
    internal const string CloseAccessibleName = "Close";
    internal const string CopyAccessibleName = "Copy details";
    internal const string CopyBiosStepsAccessibleName = "Copy BIOS steps";
    internal const string CheckDriversAccessibleName = "Check for driver updates";
    internal const string OpenWindowsUpdateAccessibleName = "Open Windows Update";
    internal const string ScrollAccessibleName = "Specs scroll";
    internal const string DriverUpdateRowLabel = "Windows Update";
    internal const string DriverNotCheckedText = "Not checked yet.";
    internal const string DriverCheckingText = "Checking Windows Update\u2026";
    internal const string CopyGlyph = "\uE8C8";
    internal const string ReadOnlyNote = "Read-only snapshot; values are shown here only and are never written to the activity log.";
    private const string FooterReadOnlyNote = "Read-only snapshot \u00B7 click any value to copy it \u00B7 values are never written to the activity log.";
    internal const string CopyHint = "Click to copy";
    // A 34 px wide icon button gives the copy glyph room even at 125–150% text scaling; the old 26 px button
    // left only a 6 px text area in ModernButton (10 px inset each side) and clipped the glyph to a half-drawn sliver.
    internal const int RowCopyButtonWidth = 34;
    internal const int RowCopyButtonHeight = 28;
    internal const int RowCopyColumnWidth = 38;

    /// <summary>Shows the themed modal specs dialog. owner may be null (or a hidden/minimized form); in quiet harness mode the window is off-screen and non-activating like the other dialogs.</summary>
    public static void Show(IWin32Window? owner, ThemePalette palette, SystemPageSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(palette);
        ArgumentNullException.ThrowIfNull(snapshot);
        var host = owner as Form;
        var useOwner = host is not null && !host.IsDisposed && host.IsHandleCreated && host.Visible && host.WindowState != FormWindowState.Minimized;
        using var dialog = new SpecsDialog(palette, snapshot);
        // Build and lay out every control (and create their handles) while the form is still invisible, so the very
        // first visible frame is already the complete, correctly sized spec sheet (no blank/partial dialog frames).
        dialog.PrepareForShow();
        if (!UiTestMode.Quiet)
        {
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Location = CenterLocation(dialog.Size, useOwner ? host!.Bounds : (Rectangle?)null);
        }
        if (useOwner) dialog.ShowDialog(host);
        else dialog.ShowDialog();
    }

    private static Point CenterLocation(Size dialogSize, Rectangle? ownerBounds)
    {
        var screen = ownerBounds is Rectangle b && b.Width > 0
            ? Screen.FromRectangle(b).WorkingArea
            : Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        var x = screen.Left + (screen.Width - dialogSize.Width) / 2;
        var y = screen.Top + (screen.Height - dialogSize.Height) / 2;
        if (ownerBounds is Rectangle owner && owner.Width > 0 && owner.Height > 0)
        {
            x = owner.Left + (owner.Width - dialogSize.Width) / 2;
            y = owner.Top + (owner.Height - dialogSize.Height) / 2;
        }
        x = Math.Max(screen.Left, Math.Min(x, screen.Right - dialogSize.Width));
        y = Math.Max(screen.Top, Math.Min(y, screen.Bottom - dialogSize.Height));
        return new Point(x, y);
    }

    /// <summary>Clipboard text for one value row: "Label: value", or "C: value" for drive labels that already end with a colon.</summary>
    internal static string FormatRowCopyText(string label, string value)
    {
        var l = (label ?? string.Empty).Trim();
        var v = (value ?? string.Empty).Trim();
        if (l.Length == 0) return v;
        return l.EndsWith(":", StringComparison.Ordinal) ? l + " " + v : l + ": " + v;
    }

    /// <summary>Accessible name for a row's copy button: "Copy <label>: <value>" with newlines collapsed (so screen readers announce what will be copied).</summary>
    internal static string AccessibleNameForRow(string label, string value)
    {
        var flat = (value ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
        while (flat.Contains("  ", StringComparison.Ordinal)) flat = flat.Replace("  ", " ");
        return "Copy " + FormatRowCopyText(label, flat);
    }

    /// <summary>Short status wording after a row copy: "Copied: Computer name" / "Copied: C" (trailing drive colon trimmed).</summary>
    internal static string CopiedStatusFor(string label)
    {
        var l = (label ?? string.Empty).Trim().TrimEnd(':');
        return "Copied: " + (l.Length == 0 ? "value" : l);
    }

    /// <summary>
    /// Plain-text spec sheet used by Copy details and the unit tests. One block per section; every captured value
    /// appears, and missing/unknown values fall back to readable wording instead of throwing. Deterministic
    /// (invariant date/number formatting) and newline-only so clipboard text reads the same everywhere. The optional
    /// driverUpdates result appends the last Windows Update check (null = "Not checked yet.").
    /// </summary>
    internal static string BuildPlainText(SystemPageSnapshot snapshot, DriverUpdateCheckResult? driverUpdates = null)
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
        AppendDriversBiosExtras(builder, snapshot, driverUpdates);
        builder.Append('\n').Append(ReadOnlyNote).Append('\n');
        return builder.ToString();
    }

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
            return string.Join(" \u00B7 ", parts);
        }
        var free = Math.Clamp(drive.FreeBytes, 0, drive.TotalBytes);
        var percent = SystemMetrics.DriveUsedPercent(free, drive.TotalBytes) ?? 0;
        parts.Add(SystemMetrics.FormatBytes(free) + " free of " + SystemMetrics.FormatBytes(drive.TotalBytes) +
                  " (" + percent.ToString(CultureInfo.InvariantCulture) + "% used)");
        return string.Join(" \u00B7 ", parts);
    }

    private static string DriveRowLabel(DriveSnapshot drive) =>
        string.IsNullOrWhiteSpace(drive.Name) ? "Drive" : drive.Name.Trim();

    private sealed record SpecSection(string Title, string Glyph, IReadOnlyList<(string Label, string Value)> Rows);

    /// <summary>Builds the ordered section/row model shared by the dialog cards and BuildPlainText.</summary>
    private static IReadOnlyList<SpecSection> BuildSections(SystemPageSnapshot snapshot)
    {
        var sections = new List<SpecSection>(8);

        // ----- This PC -----
        sections.Add(new SpecSection("This PC", "\uE7F4", new List<(string Label, string Value)>
        {
            ("Computer name", Or(snapshot.ComputerName, "Not reported")),
            ("Windows", Or(snapshot.WindowsEdition, Or(snapshot.OperatingSystem, "Windows information unavailable"))),
            ("Operating system", Or(snapshot.OperatingSystem, "Not reported")),
            ("Architecture", Or(snapshot.Architecture, "Not reported")),
            ("Uptime", SystemMetrics.FormatUptime(snapshot.Uptime)),
        }));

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
                var n = (i + 1).ToString(CultureInfo.InvariantCulture);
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
                : readyCount.ToString(CultureInfo.InvariantCulture) + (readyCount == 1 ? " drive" : " drives") + " \u00B7 " +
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
                ? "1 drive \u00B7 " + SystemMetrics.FormatBytes(Math.Clamp(single.FreeBytes, 0, single.TotalBytes)) + " free of " +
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

        // ----- Drivers & BIOS (0.35) -----
        sections.Add(new SpecSection("Drivers & BIOS", "\uE895", BuildDriversBiosRows(snapshot)));
        return sections;
    }

    private static IReadOnlyList<(string Label, string Value)> BuildDriversBiosRows(SystemPageSnapshot snapshot)
    {
        var rows = new List<(string Label, string Value)>();
        var drivers = SystemHardwareDetails.ResolveGpuDrivers(snapshot.Gpus, snapshot.GpuDrivers);
        if (drivers.Count == 0)
        {
            rows.Add(("GPU drivers", "GPU driver information unavailable"));
        }
        else
        {
            for (var i = 0; i < drivers.Count; i++)
                rows.Add(("GPU driver " + (i + 1).ToString(CultureInfo.InvariantCulture), SystemHardwareDetails.FormatGpuDriverRow(drivers[i])));
        }
        rows.Add(("CPU microcode", SystemHardwareDetails.FormatMicrocode(snapshot.CpuMicrocode)));
        rows.Add(("CPU / chipset drivers", SystemHardwareDetails.CpuChipsetNote));
        rows.Add(("BIOS age", SystemHardwareDetails.FormatBiosAge(
            SystemHardwareDetails.ParseBiosReleaseDate(snapshot.Bios), snapshot.CapturedAtLocal.DateTime)));
        return rows;
    }

    private sealed record DriverLink(string Name, string Url);

    private static IReadOnlyList<DriverLink> BuildDriverLinks(SystemPageSnapshot snapshot)
    {
        var links = new List<DriverLink>();
        var seenVendors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var driver in SystemHardwareDetails.ResolveGpuDrivers(snapshot.Gpus, snapshot.GpuDrivers))
        {
            var vendor = driver.Vendor;
            if (vendor is null || !seenVendors.Add(vendor.Key)) continue;
            links.Add(new DriverLink(SystemSpecsLinks.GpuDriverPageName(vendor), vendor.Url));
        }
        var board = SystemSpecsLinks.BoardVendorFor(snapshot.Motherboard);
        links.Add(new DriverLink(SystemSpecsLinks.BoardSupportLinkName(board), board.Url));
        return links;
    }

    private static void AppendDriversBiosExtras(StringBuilder builder, SystemPageSnapshot snapshot, DriverUpdateCheckResult? driverUpdates)
    {
        var capturedAt = snapshot.CapturedAtLocal.DateTime;
        var biosDate = SystemHardwareDetails.ParseBiosReleaseDate(snapshot.Bios);
        builder.Append('\n').Append("BIOS update").Append('\n');
        builder.Append("  ").Append(SystemHardwareDetails.BuildBiosAgeNote(biosDate, capturedAt)).Append('\n');
        builder.Append("  ").Append(SystemHardwareDetails.CurrentBiosManualNote).Append('\n');
        builder.Append('\n').Append("Manual BIOS update steps").Append('\n');
        var board = SystemSpecsLinks.BoardVendorFor(snapshot.Motherboard);
        foreach (var step in SystemHardwareDetails.BuildBiosSteps(snapshot.Motherboard, board))
            builder.Append("  ").Append(step).Append('\n');
        builder.Append('\n').Append("Driver links").Append('\n');
        foreach (var link in BuildDriverLinks(snapshot))
            builder.Append("  ").Append(link.Name).Append(": ").Append(link.Url).Append('\n');
        builder.Append('\n').Append("Windows Update driver check").Append('\n');
        foreach (var line in DriverUpdateService.FormatResultText(driverUpdates).Split('\n'))
            builder.Append("  ").Append(line).Append('\n');
        builder.Append("  ").Append(SystemHardwareDetails.DriverUpdateNote).Append('\n');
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

    /// <summary>State of one clickable value row (used for clipboard text, feedback highlight and dynamic updates).</summary>
    private sealed class CopyRow
    {
        public string Label = string.Empty;
        public string Value = string.Empty;
        public Label ValueLabel = null!;
        public ModernButton CopyButton = null!;
    }

    /// <summary>One rounded themed card: accent glyph + heading, click-to-copy label/value rows, notes, steps and actions.</summary>
    private sealed class SpecCard : TableLayoutPanel
    {
        private static readonly Font HeadingFont = new("Segoe UI", 11F, FontStyle.Bold, GraphicsUnit.Point);
        private static readonly Font GlyphFont = new("Segoe MDL2 Assets", 12F, FontStyle.Regular, GraphicsUnit.Point);
        private static readonly Font LabelFont = new("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        private static readonly Font ValueFont = new("Segoe UI", 9.25F, FontStyle.Regular, GraphicsUnit.Point);
        private static readonly Font CopyGlyphFont = new("Segoe MDL2 Assets", 11F, FontStyle.Regular, GraphicsUnit.Point);

        private readonly ThemePalette _palette;
        private readonly Action<CopyRow> _onCopy;
        private readonly ToolTip _toolTip;

        public List<ModernButton> FocusableButtons { get; } = new();
        public List<CopyRow> Rows { get; } = new();

        public SpecCard(ThemePalette palette, SpecSection section, Action<CopyRow> onCopy, ToolTip toolTip)
        {
            _palette = palette;
            _onCopy = onCopy;
            _toolTip = toolTip;
            SuspendLayout();
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Dock = DockStyle.Fill;
            Margin = new Padding(0, 0, 0, 12);
            Padding = new Padding(18, 14, 18, 16);
            BackColor = palette.WindowBackground;
            DoubleBuffered = true;
            ColumnCount = 3;
            ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 132));
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, RowCopyColumnWidth));
            RowCount = 0;

            // Heading: small accent glyph + section title (+ section title as a Text element for harnesses/readers).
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
            SetColumnSpan(head, 3);
            RowCount = 1;

            foreach (var row in section.Rows)
                AddRow(row.Label, row.Value);
            ResumeLayout(false);
        }

        /// <summary>Adds a clickable label/value row: the value stays a Text element (readable/screen-reader friendly); the value label and a small copy glyph both copy the row and are reachable by keyboard (copy button Tab + Enter/Space).</summary>
        public CopyRow AddRow(string labelText, string valueText)
        {
            var row = new CopyRow { Label = labelText, Value = valueText };
            var label = new Label
            {
                Text = labelText,
                Font = LabelFont,
                ForeColor = _palette.TextSecondary,
                BackColor = _palette.CardBackground,
                AutoSize = true,
                UseMnemonic = false,
                Anchor = AnchorStyles.Left | AnchorStyles.Top,
                Margin = new Padding(0, 5, 12, 5),
            };
            var valueLabel = new Label
            {
                Text = valueText,
                Font = ValueFont,
                ForeColor = _palette.TextPrimary,
                BackColor = _palette.CardBackground,
                AutoSize = true,
                UseMnemonic = false,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = new Padding(0, 4, 2, 4),
                Cursor = Cursors.Hand,
                AccessibleDescription = "Click to copy " + labelText,
            };
            var copyButton = new ModernButton
            {
                Text = CopyGlyph,
                Font = CopyGlyphFont,
                Kind = ButtonKind.Ghost,
                Size = new Size(RowCopyButtonWidth, RowCopyButtonHeight),
                AccessibleName = AccessibleNameForRow(labelText, valueText),
                AccessibleDescription = "Click to copy " + labelText + ": " + valueText,
                TabStop = true,
                TabIndex = 0,
                Margin = new Padding(2, 2, 0, 2),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
            };
            copyButton.ApplyTheme(_palette, _palette.CardBackground);
            row.ValueLabel = valueLabel;
            row.CopyButton = copyButton;
            copyButton.Click += (_, _) => _onCopy(row);
            try
            {
                _toolTip.SetToolTip(valueLabel, CopyHint);
                _toolTip.SetToolTip(copyButton, CopyHint);
            }
            catch { }
            RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(label, 0, RowCount);
            Controls.Add(valueLabel, 1, RowCount);
            Controls.Add(copyButton, 2, RowCount);
            RowCount++;
            FocusableButtons.Add(copyButton);
            Rows.Add(row);
            return row;
        }

        /// <summary>Adds a control spanning both columns (note, steps label, action button row).</summary>
        public void AddWide(Control control)
        {
            RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(control, 0, RowCount);
            SetColumnSpan(control, 3);
            RowCount++;
        }

        public Label AddNote(string text, Color? color = null, float size = 8.75F, bool bold = false, Padding? margin = null)
        {
            var label = new Label
            {
                Text = text,
                Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point),
                ForeColor = color ?? _palette.TextSecondary,
                BackColor = _palette.CardBackground,
                AutoSize = true,
                UseMnemonic = false,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = margin ?? new Padding(0, 4, 0, 2),
            };
            AddWide(label);
            return label;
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

    /// <summary>
    /// Custom scroll host: the content panel is translated manually (no WinForms AutoScroll / native white scrollbar at
    /// all). The dialog pairs it with a slim ModernScrollBar ("Specs scroll"), routes the mouse wheel from anywhere in
    /// the dialog, and supports PageUp/PageDown/Home/End/arrows and focus-following.
    /// </summary>
    private sealed class SpecsScrollView : Panel
    {
        private readonly TableLayoutPanel _content;
        private int _offset;

        public event EventHandler? OffsetChanged;
        public event EventHandler? MetricsChanged;

        public SpecsScrollView(ThemePalette palette, TableLayoutPanel content)
        {
            _content = content;
            DoubleBuffered = true;
            AutoScroll = false;
            BackColor = palette.WindowBackground;
            Margin = new Padding(0);
            Padding = new Padding(0);
            AccessibleName = "System specs content";
            AccessibleRole = AccessibleRole.Pane;
            TabStop = false;
            Controls.Add(_content);
            _content.Location = new Point(0, 0);
            _content.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            _content.SizeChanged += (_, _) =>
            {
                ClampOffset();
                MetricsChanged?.Invoke(this, EventArgs.Empty);
            };
        }

        public int Offset => _offset;
        public int ContentHeight => _content.Height;
        public int ViewportHeight => ClientSize.Height;
        public int MaxOffset => Math.Max(0, ContentHeight - ViewportHeight);

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            SyncWidth();
            ClampOffset();
            MetricsChanged?.Invoke(this, EventArgs.Empty);
        }

        public void SyncWidth()
        {
            var width = Math.Max(200, ClientSize.Width);
            if (_content.MinimumSize.Width != width || _content.MaximumSize.Width != width)
            {
                _content.MinimumSize = new Size(width, 0);
                _content.MaximumSize = new Size(width, 0);
            }
        }

        public void RefreshLayout()
        {
            SyncWidth();
            _content.PerformLayout();
            ClampOffset();
            MetricsChanged?.Invoke(this, EventArgs.Empty);
        }

        private void ClampOffset()
        {
            var clamped = Math.Clamp(_offset, 0, MaxOffset);
            if (clamped == _offset) return;
            _offset = clamped;
            _content.Location = new Point(0, -_offset);
            OffsetChanged?.Invoke(this, EventArgs.Empty);
        }

        public void SetOffset(int value)
        {
            var clamped = Math.Clamp(value, 0, MaxOffset);
            if (clamped == _offset) return;
            _offset = clamped;
            _content.Location = new Point(0, -_offset);
            OffsetChanged?.Invoke(this, EventArgs.Empty);
        }

        public void ScrollBy(int delta) => SetOffset(_offset + delta);

        /// <summary>Scrolls just far enough to show a focused control (Tab / programmatic focus).</summary>
        public void EnsureVisible(Control control)
        {
            if (control.IsDisposed || !control.IsHandleCreated || !IsHandleCreated) return;
            try
            {
                var point = PointToClient(control.PointToScreen(Point.Empty));
                const int pad = 10;
                if (point.Y < pad) SetOffset(_offset + point.Y - pad);
                else if (point.Y + control.Height > ClientSize.Height - pad)
                    SetOffset(_offset + point.Y + control.Height - (ClientSize.Height - pad));
            }
            catch { }
        }
    }

    private sealed class SpecsDialog : Form, IMessageFilter
    {
        private const int WmMouseWheel = 0x020A;
        private const int WmVScroll = 0x0115;
        private const int WmKeyDown = 0x0100;

        private readonly ThemePalette _palette;
        private readonly SystemPageSnapshot _snapshot;
        private readonly DateTime _capturedAtLocal;
        private readonly DateTime? _biosDate;
        private readonly BoardVendorInfo _boardVendor;
        private readonly ModernButton _closeButton;
        private readonly ModernButton _copyButton;
        private readonly ModernButton _checkDriversButton;
        private readonly ModernButton _openWindowsUpdateButton;
        private readonly ModernButton _copyBiosButton;
        private readonly Label _statusLabel;
        private readonly Panel _header;
        private readonly Panel _footer;
        private readonly SpecsScrollView _view;
        private readonly ModernScrollBar _scrollBar;
        private readonly TableLayoutPanel _grid;
        private readonly ToolTip _toolTip;
        private readonly System.Windows.Forms.Timer _feedbackTimer;
        private readonly IDriverUpdateChecker _driverChecker;
        private readonly CopyRow _driverResultRow;
        private readonly Dictionary<Label, CopyRow> _copyTargets = new();
        private CopyRow? _highlightedRow;
        private Image? _logoImage;
        private bool _syncingScroll;
        private bool _driverChecking;
        private DriverUpdateCheckResult? _driverCheckResult;
        private CancellationTokenSource? _driverCheckCts;

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Point point);

        public SpecsDialog(ThemePalette palette, SystemPageSnapshot snapshot)
        {
            SuspendLayout();
            _palette = palette;
            _snapshot = snapshot;
            _capturedAtLocal = snapshot.CapturedAtLocal.DateTime;
            _biosDate = SystemHardwareDetails.ParseBiosReleaseDate(snapshot.Bios);
            _boardVendor = SystemSpecsLinks.BoardVendorFor(snapshot.Motherboard);
            _driverChecker = DriverUpdateService.CreateFromEnvironment();
            _toolTip = new ToolTip { AutoPopDelay = 5000, InitialDelay = 300, ReshowDelay = 150, ShowAlways = true };

            Text = WindowTitle;
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            // Layout is pre-computed with measured fonts in PrepareForShow; AutoScale.Font would re-run the whole tree.
            AutoScaleMode = AutoScaleMode.None;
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
            ClientSize = new Size(860, 650);
            if (UiTestMode.Quiet)
            {
                Location = UiTestMode.Offscreen;
                ShowInTaskbar = false;
            }
            try
            {
                var appIcon = BrandAssets.LoadAppIcon();
                if (appIcon is not null)
                {
                    Icon = appIcon;
                    ShowIcon = true;
                }
            }
            catch { }

            // ----- header: logo, heading, subtitle, READ-ONLY badge -----
            _header = new Panel { Dock = DockStyle.Top, Height = 88, BackColor = palette.WindowBackground };
            var logo = BrandAssets.LoadBrandImage();
            if (logo is not null)
            {
                _logoImage = logo;
                var logoBox = new PictureBox
                {
                    Image = logo,
                    SizeMode = PictureBoxSizeMode.Zoom,
                    Size = new Size(42, 42),
                    Location = new Point(24, 22),
                    BackColor = palette.WindowBackground,
                    AccessibleName = "Hex Voice Assistant logo",
                };
                _header.Controls.Add(logoBox);
            }
            var heading = new Label
            {
                Text = TitleText,
                Font = new Font("Segoe UI", 16F, FontStyle.Bold, GraphicsUnit.Point),
                ForeColor = palette.TextPrimary,
                BackColor = palette.WindowBackground,
                AutoSize = true,
                UseMnemonic = false,
                Location = new Point(80, 18),
            };
            var subtitle = new Label
            {
                Text = "This PC's hardware and software at a glance",
                Font = new Font("Segoe UI", 9.25F, FontStyle.Regular, GraphicsUnit.Point),
                ForeColor = palette.TextSecondary,
                BackColor = palette.WindowBackground,
                AutoSize = true,
                UseMnemonic = false,
                Location = new Point(82, 52),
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
                Location = new Point(ClientSize.Width - 24 - 88, 26),
            };
            _header.Controls.Add(heading);
            _header.Controls.Add(subtitle);
            _header.Controls.Add(badge);
            _header.Resize += (_, _) => badge.Location = new Point(Math.Max(0, _header.ClientSize.Width - 24 - badge.Width), 26);
            _header.Paint += (_, e) =>
            {
                using var pen = new Pen(palette.Divider);
                e.Graphics.DrawLine(pen, 0, _header.Height - 1, _header.Width, _header.Height - 1);
            };

            // ----- scrollable content: custom host + themed scrollbar (no native scrollbar at all) -----
            _grid = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = palette.WindowBackground,
                ColumnCount = 1,
                RowCount = 0,
                Padding = new Padding(20, 12, 22, 14),
            };
            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _grid.SuspendLayout();
            var driverCard = (SpecCard?)null;
            foreach (var section in BuildSections(snapshot))
            {
                _grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                var card = new SpecCard(palette, section, OnCopyRow, _toolTip) { Dock = DockStyle.Fill };
                _grid.Controls.Add(card, 0, _grid.RowCount);
                _grid.RowCount++;
                if (section.Title == "Drivers & BIOS") driverCard = card;
            }
            _view = new SpecsScrollView(palette, _grid) { Dock = DockStyle.Fill };
            _scrollBar = new ModernScrollBar
            {
                Dock = DockStyle.Right,
                Width = 16,
                TabStop = false,
                Text = ScrollAccessibleName,
                AccessibleName = ScrollAccessibleName,
                AccessibleDescription = "Scroll the System specs content",
            };
            _scrollBar.ApplyTheme(palette, palette.WindowBackground);
            _view.OffsetChanged += (_, _) => SyncScrollBar();
            _view.MetricsChanged += (_, _) => SyncScrollBar();
            _scrollBar.ValueChanged += (_, _) =>
            {
                if (_syncingScroll) return;
                _view.SetOffset(_scrollBar.Value);
            };

            // ----- Drivers & BIOS extras: BIOS note, numbered manual steps, vendor links and update actions -----
            if (driverCard is not null)
            {
                var biosNote = SystemHardwareDetails.BuildBiosAgeNote(_biosDate, _capturedAtLocal);
                var biosOld = SystemHardwareDetails.IsBiosProbablyOutOfDate(SystemHardwareDetails.BiosAgeYears(_biosDate, _capturedAtLocal));
                driverCard.AddNote(biosNote, biosOld ? palette.Warning : palette.TextSecondary, biosOld ? 9.5F : 8.75F, biosOld, new Padding(0, 6, 0, 2));
                driverCard.AddNote(SystemHardwareDetails.CurrentBiosManualNote, palette.TextSecondary, 8.75F, false, new Padding(0, 2, 0, 2));
                driverCard.AddNote("Manual BIOS update steps", palette.TextPrimary, 9.25F, true, new Padding(0, 10, 0, 2));
                var stepNumber = 0;
                foreach (var step in SystemHardwareDetails.BuildBiosSteps(snapshot.Motherboard, _boardVendor))
                {
                    stepNumber++;
                    driverCard.AddNote(step, palette.TextSecondary, 8.75F, false, new Padding(0, 1, 0, 1));
                }
                driverCard.AddNote(SystemHardwareDetails.DriverUpdateNote, palette.TextSecondary, 8.75F, false, new Padding(0, 10, 0, 2));

                var actions = new FlowLayoutPanel
                {
                    AutoSize = true,
                    AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    WrapContents = true,
                    FlowDirection = FlowDirection.LeftToRight,
                    BackColor = palette.CardBackground,
                    Margin = new Padding(0, 6, 0, 6),
                    Padding = new Padding(0),
                    MaximumSize = new Size(760, 0),
                };
                _checkDriversButton = MakeButton(CheckDriversAccessibleName, ButtonKind.Primary);
                _checkDriversButton.Click += async (_, _) => await CheckDriversAsync();
                _openWindowsUpdateButton = MakeButton(OpenWindowsUpdateAccessibleName, ButtonKind.Secondary);
                _openWindowsUpdateButton.Click += (_, _) => OpenTarget(SystemSpecsLinks.WindowsUpdateUri, "Windows Update");
                _copyBiosButton = MakeButton(CopyBiosStepsAccessibleName, ButtonKind.Secondary);
                _copyBiosButton.Click += (_, _) => CopyBiosSteps();
                actions.Controls.Add(_checkDriversButton);
                actions.Controls.Add(_openWindowsUpdateButton);
                actions.Controls.Add(_copyBiosButton);
                foreach (var link in BuildDriverLinks(snapshot))
                {
                    var target = link.Url;
                    var what = link.Name;
                    var button = MakeButton(link.Name, ButtonKind.Link);
                    button.Click += (_, _) => OpenTarget(target, what);
                    actions.Controls.Add(button);
                }
                driverCard.AddWide(actions);
                foreach (Control control in actions.Controls)
                {
                    var capturedControl = control;
                    capturedControl.Enter += (_, _) => _view.EnsureVisible(capturedControl);
                }
                _driverResultRow = driverCard.AddRow(DriverUpdateRowLabel, DriverNotCheckedText);
                _driverResultRow.ValueLabel.Font = new Font("Segoe UI", 8.75F, FontStyle.Regular, GraphicsUnit.Point);
            }
            else
            {
                _checkDriversButton = MakeButton(CheckDriversAccessibleName, ButtonKind.Primary);
                _openWindowsUpdateButton = MakeButton(OpenWindowsUpdateAccessibleName, ButtonKind.Secondary);
                _copyBiosButton = MakeButton(CopyBiosStepsAccessibleName, ButtonKind.Secondary);
                _driverResultRow = new CopyRow { Label = DriverUpdateRowLabel, Value = DriverNotCheckedText };
            }
            // Tab into a copy glyph: bring its row into view. Also map each value label to its copy row (the dialog's
            // message filter turns a left-button release over the text into the same copy as the glyph button).
            foreach (SpecCard card in _grid.Controls.OfType<SpecCard>())
            {
                foreach (var row in card.Rows) _copyTargets[row.ValueLabel] = row;
                foreach (var button in card.FocusableButtons)
                {
                    var capturedButton = button;
                    capturedButton.Enter += (_, _) => _view.EnsureVisible(capturedButton);
                }
            }
            _grid.ResumeLayout(false);

            // ----- footer: captured time, read-only note, copy status and the pinned actions -----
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
                Text = FooterReadOnlyNote,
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
                AutoSize = false,
                AutoEllipsis = true,
                Size = new Size(540, 20),
                UseMnemonic = false,
                Location = new Point(24, 49),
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
            _copyButton.Click += (_, _) => CopyAll();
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

            _feedbackTimer = new System.Windows.Forms.Timer { Interval = 1500 };
            _feedbackTimer.Tick += (_, _) => RestoreHighlight();

            // Dock order: fill first, then the right scrollbar and the top/bottom fixed bars.
            Controls.Add(_view);
            Controls.Add(_scrollBar);
            Controls.Add(_header);
            Controls.Add(_footer);
            CancelButton = _closeButton;
            ActiveControl = _closeButton;
            ResumeLayout(false);
        }

        private ModernButton MakeButton(string text, ButtonKind kind)
        {
            var font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point);
            var width = Math.Max(96, TextRenderer.MeasureText(text, font).Width + 26);
            var button = new ModernButton
            {
                Text = text,
                AccessibleName = text,
                Kind = kind,
                Size = new Size(width, 32),
                Font = font,
                Margin = new Padding(0, 0, 8, 6),
                TabIndex = 0,
            };
            button.ApplyTheme(_palette, _palette.CardBackground);
            return button;
        }

        // ----- clipboard -----
        private static bool TrySetClipboard(string text)
        {
            try
            {
                Clipboard.SetText(text ?? string.Empty);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void ShowStatus(string text, Color color)
        {
            _statusLabel.Text = text;
            _statusLabel.ForeColor = color;
        }

        private void OnCopyRow(CopyRow row)
        {
            if (!TrySetClipboard(FormatRowCopyText(row.Label, row.Value)))
            {
                ShowStatus("Couldn't copy " + row.Label.TrimEnd(':') + ".", _palette.Danger);
                return;
            }
            HighlightRow(row);
            ShowStatus(CopiedStatusFor(row.Label), _palette.Success);
        }

        private void HighlightRow(CopyRow row)
        {
            RestoreHighlight();
            try
            {
                row.ValueLabel.BackColor = _palette.SelectedBackground;
                row.CopyButton.ApplyTheme(_palette, _palette.SelectedBackground);
                _highlightedRow = row;
                _feedbackTimer.Stop();
                _feedbackTimer.Start();
            }
            catch { }
        }

        private void RestoreHighlight()
        {
            _feedbackTimer.Stop();
            var row = _highlightedRow;
            _highlightedRow = null;
            if (row is null) return;
            try
            {
                if (!row.ValueLabel.IsDisposed) row.ValueLabel.BackColor = _palette.CardBackground;
                if (!row.CopyButton.IsDisposed) row.CopyButton.ApplyTheme(_palette, _palette.CardBackground);
            }
            catch { }
        }

        private void CopyAll()
        {
            var text = BuildPlainText(_snapshot, _driverCheckResult);
            if (TrySetClipboard(text)) ShowStatus("Copied details.", _palette.Success);
            else ShowStatus("Couldn't copy details.", _palette.Danger);
        }

        private void CopyBiosSteps()
        {
            var text = SystemHardwareDetails.BuildBiosStepsText(_snapshot.Motherboard, _boardVendor, _biosDate, _capturedAtLocal);
            if (TrySetClipboard(text)) ShowStatus("Copied BIOS steps.", _palette.Success);
            else ShowStatus("Couldn't copy BIOS steps.", _palette.Danger);
        }

        private void OpenTarget(string target, string what)
        {
            if (SystemSpecsLinks.TryOpen(target, out var error))
                ShowStatus("Opening " + what + "\u2026", _palette.TextSecondary);
            else
                ShowStatus(error, _palette.Danger);
        }

        // ----- Windows Update driver check (read-only; async; cached for the dialog lifetime) -----
        private async Task CheckDriversAsync()
        {
            if (_driverChecking || IsDisposed) return;
            if (_driverCheckResult is not null)
            {
                ShowStatus("Already checked \u00B7 " + _driverCheckResult.StatusText, _palette.TextSecondary);
                return;
            }
            _driverChecking = true;
            _driverCheckCts?.Dispose();
            _driverCheckCts = new CancellationTokenSource();
            var token = _driverCheckCts.Token;
            SetDriverRow(DriverCheckingText, _palette.TextSecondary);
            _checkDriversButton.Enabled = false;
            _checkDriversButton.Text = DriverCheckingText;
            try
            {
                var result = await _driverChecker.CheckAsync(token).ConfigureAwait(true);
                if (IsDisposed || !IsHandleCreated || token.IsCancellationRequested) return;
                if (result.Success) _driverCheckResult = result;
                SetDriverRow(DriverUpdateService.FormatResultText(result), result.Success ? _palette.TextPrimary : _palette.Danger);
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed && IsHandleCreated) SetDriverRow(DriverNotCheckedText, _palette.TextSecondary);
            }
            catch (Exception ex)
            {
                if (!IsDisposed && IsHandleCreated)
                    SetDriverRow(DriverUpdateService.FormatResultText(DriverUpdateService.Failed(ex.Message)), _palette.Danger);
            }
            finally
            {
                _driverChecking = false;
                if (!IsDisposed && IsHandleCreated)
                {
                    _checkDriversButton.Enabled = true;
                    _checkDriversButton.Text = CheckDriversAccessibleName;
                }
            }
        }

        private void SetDriverRow(string text, Color color)
        {
            _driverResultRow.Value = text;
            if (_driverResultRow.ValueLabel is null || _driverResultRow.ValueLabel.IsDisposed) return;
            _driverResultRow.ValueLabel.Text = text;
            _driverResultRow.ValueLabel.ForeColor = color;
            _driverResultRow.CopyButton.AccessibleName = AccessibleNameForRow(_driverResultRow.Label, text);
            _driverResultRow.CopyButton.AccessibleDescription = "Click to copy " + _driverResultRow.Label + ": " + text;
            _driverResultRow.ValueLabel.AccessibleDescription = "Click to copy " + _driverResultRow.Label;
            _view.RefreshLayout();
            SyncScrollBar();
        }

        // ----- scrolling -----
        private void SyncScrollBar()
        {
            if (_syncingScroll || _scrollBar is null || _scrollBar.IsDisposed || _view is null || _view.IsDisposed) return;
            var viewport = Math.Max(0, _view.ViewportHeight);
            if (viewport <= 0) return;
            var content = Math.Max(0, _view.ContentHeight);
            var maxScroll = Math.Max(0, content - viewport);
            var offset = Math.Clamp(_view.Offset, 0, maxScroll);
            _syncingScroll = true;
            try
            {
                _scrollBar.SetRange(content, viewport);
                _scrollBar.SetValue(offset);
            }
            finally
            {
                _syncingScroll = false;
            }
        }

        private void HandleWheelDelta(int delta)
        {
            if (delta == 0) return;
            var step = ModernScrollPage.WheelStepFor(delta, SystemInformation.MouseWheelScrollLines);
            if (step == 0) step = 48;
            _view.ScrollBy(-Math.Sign(delta) * step);
            SyncScrollBar();
        }

        private void ScrollPageBy(int direction)
        {
            var page = Math.Max(80, _view.ViewportHeight - 56);
            _view.ScrollBy(direction * page);
            SyncScrollBar();
        }

        public bool PreFilterMessage(ref Message m)
        {
            if (IsDisposed || !IsHandleCreated) return false;
            if (m.Msg == 0x0202) // WM_LBUTTONUP: click on a value's text copies that row
            {
                var control = Control.FromHandle(m.HWnd);
                if (control is Label label && _copyTargets.TryGetValue(label, out var row))
                {
                    var l = (long)m.LParam;
                    var x = (short)(l & 0xFFFF);
                    var y = (short)((l >> 16) & 0xFFFF);
                    if (x >= 0 && y >= 0 && x < label.ClientSize.Width && y < label.ClientSize.Height) OnCopyRow(row);
                }
                return false;
            }
            if (m.Msg != WmMouseWheel || !Visible) return false;
            var delta = (short)((long)m.WParam >> 16);
            if (delta == 0) return false;
            Control? target = null;
            try
            {
                var x = (short)((long)m.LParam & 0xFFFF);
                var y = (short)(((long)m.LParam >> 16) & 0xFFFF);
                var under = WindowFromPoint(new Point(x, y));
                if (under != IntPtr.Zero) target = Control.FromHandle(under);
            }
            catch { target = null; }
            target ??= Control.FromHandle(m.HWnd);
            var inside = false;
            for (var c = target; c is not null; c = c.Parent)
            {
                if (ReferenceEquals(c, this)) { inside = true; break; }
            }
            if (!inside) return false;
            HandleWheelDelta(delta);
            return true;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmMouseWheel)
            {
                var delta = (short)((long)m.WParam >> 16);
                if (delta != 0)
                {
                    HandleWheelDelta(delta);
                    return;
                }
            }
            else if (m.Msg == WmVScroll)
            {
                var code = (int)((long)m.WParam & 0xFFFF);
                switch (code)
                {
                    case 0: _view.ScrollBy(-40); break;              // SB_LINEUP
                    case 1: _view.ScrollBy(40); break;               // SB_LINEDOWN
                    case 2: ScrollPageBy(-1); break;                 // SB_PAGEUP
                    case 3: ScrollPageBy(1); break;                  // SB_PAGEDOWN
                    case 6: _view.SetOffset(0); break;               // SB_TOP
                    case 7: _view.SetOffset(_view.MaxOffset); break; // SB_BOTTOM
                    default: base.WndProc(ref m); return;
                }
                SyncScrollBar();
                return;
            }
            else if (m.Msg == WmKeyDown)
            {
                // Posted/harness keyboard shortcuts also arrive here (ProcessCmdKey normally handles real key input).
                var key = (int)(long)m.WParam;
                if (key == 0x21 || key == 0x22 || key == 0x24 || key == 0x23 || key == 0x26 || key == 0x28)
                {
                    if (HandleScrollKey(key)) return;
                }
            }
            base.WndProc(ref m);
        }

        private bool HandleScrollKey(int virtualKey)
        {
            switch (virtualKey)
            {
                case 0x21: ScrollPageBy(-1); SyncScrollBar(); return true;  // PageUp
                case 0x22: ScrollPageBy(1); SyncScrollBar(); return true;   // PageDown
                case 0x24: _view.SetOffset(0); SyncScrollBar(); return true; // Home
                case 0x23: _view.SetOffset(_view.MaxOffset); SyncScrollBar(); return true; // End
                case 0x26: _view.ScrollBy(-40); SyncScrollBar(); return true; // Up
                case 0x28: _view.ScrollBy(40); SyncScrollBar(); return true;  // Down
                default: return false;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            var key = (int)(keyData & Keys.KeyCode);
            if (key == (int)Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                return true;
            }
            if ((keyData & (Keys.Control | Keys.Alt | Keys.Shift)) == 0 && HandleScrollKey(key)) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>
        /// Pre-show pass: create the form + child handles and perform the expensive first layout while the form is still
        /// invisible (CreateControl() alone is a no-op for hidden forms, so the handles are forced explicitly).
        /// ShowDialog then only makes the already-laid-out window visible, so UIA/content are ready on the first frame.
        /// </summary>
        internal void PrepareForShow()
        {
            if (IsDisposed) return;
            try
            {
                var _ = Handle;
                ForceChildHandles(this);
                PerformLayout();
                PerformLayout(); // second pass settles nested AutoSize rows whose heights depend on wrapped text
                SyncScrollBar();
            }
            catch { }
        }

        private static void ForceChildHandles(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                try { var _ = child.Handle; } catch { }
                ForceChildHandles(child);
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { Application.AddMessageFilter(this); } catch { }
            _view.SyncWidth();
            SyncScrollBar();
            if (IsHandleCreated) BeginInvoke(new Action(() => { _view.RefreshLayout(); SyncScrollBar(); }));
            if (!UiTestMode.Quiet) _closeButton.Focus();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { Application.RemoveMessageFilter(this); } catch { }
            try { _driverCheckCts?.Cancel(); } catch { }
            try { _feedbackTimer.Stop(); _feedbackTimer.Dispose(); } catch { }
            try { _toolTip.Dispose(); } catch { }
            try { _logoImage?.Dispose(); } catch { }
            base.OnFormClosed(e);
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
    }
}
