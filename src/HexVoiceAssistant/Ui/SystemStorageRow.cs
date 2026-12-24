using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>Result of one Open-drive request (pure, unit-testable: no UI, launcher is injected).</summary>
internal sealed record DriveOpenResult(bool Success, string Root, string? LogLine, bool DryRun, string? Error);

/// <summary>
/// Drive-root opening for the Storage card. The only path ever passed to explorer.exe is the fixed root
/// ("X:\\") derived from the DriveInfo snapshot's drive letter — never arbitrary text, a sub-folder or a
/// command line from the snapshot. HEXVOICE_E2E_OPEN_DRIVE_DRY_RUN=1 (and the quiet UI harness) only log
/// OPEN_DRIVE_DRY_RUN path=... and launch nothing. The launcher is injectable for unit tests.
/// </summary>
internal static class SystemStorageActions
{
    internal const string OpenDriveDryRunEnv = "HEXVOICE_E2E_OPEN_DRIVE_DRY_RUN";

    /// <summary>Windows-Storage-style natural name: "Windows (C:)" (volume label) or "Local Disk (C:)".</summary>
    internal static string DisplayName(DriveSnapshot drive)
    {
        var name = (drive.Name ?? string.Empty).Trim();
        var letter = name.Length >= 1 ? char.ToUpperInvariant(name[0]) + ":" : "Drive";
        var label = (drive.VolumeLabel ?? string.Empty).Trim();
        if (label.Length == 0) return "Local Disk (" + letter + ")";
        if (label.Length > 26) label = label[..25].TrimEnd() + "…";
        return label + " (" + letter + ")";
    }

    /// <summary>Accepts only a snapshot drive name like "C:" or "C" and returns the fixed root "C:\\".</summary>
    internal static bool TryGetRoot(DriveSnapshot drive, out string root)
    {
        root = string.Empty;
        var name = (drive.Name ?? string.Empty).Trim();
        if (name.Length is < 2 or > 3) return false;
        var letter = name[0];
        if (!((letter >= 'A' && letter <= 'Z') || (letter >= 'a' && letter <= 'z'))) return false;
        if (name[1] != ':') return false;
        if (name.Length == 3 && name[2] != '\\') return false;
        root = char.ToUpperInvariant(letter) + ":\\";
        return true;
    }

    /// <summary>Plain-language accessible description for the Open button, e.g. "Open Windows (C:) in File Explorer."</summary>
    internal static string OpenAccessibleName(DriveSnapshot drive)
    {
        var letter = (drive.Name ?? string.Empty).Trim();
        if (letter.Length >= 1) letter = char.ToUpperInvariant(letter[0]) + ":";
        return "Open " + letter + " in File Explorer";
    }

    /// <summary>
    /// Opens the drive root with explorer.exe. dryRun (or the env seam) logs OPEN_DRIVE_DRY_RUN path=... without
    /// launching anything; launch is invoked with the fixed root only (default real explorer.exe).
    /// </summary>
    internal static DriveOpenResult OpenDrive(DriveSnapshot drive, Func<string, bool>? launch = null, bool dryRun = false)
    {
        if (!TryGetRoot(drive, out var root))
            return new DriveOpenResult(false, string.Empty, "OPEN_DRIVE_FAILED path=<invalid>", dryRun, "invalid_root");
        if (dryRun)
            return new DriveOpenResult(true, root, "OPEN_DRIVE_DRY_RUN path=" + root, true, null);
        try
        {
            var launched = (launch ?? LaunchExplorer)(root);
            return launched
                ? new DriveOpenResult(true, root, "OPEN_DRIVE path=" + root, false, null)
                : new DriveOpenResult(false, root, "OPEN_DRIVE_FAILED path=" + root + " error=launch_failed", false, "launch_failed");
        }
        catch (Exception ex)
        {
            return new DriveOpenResult(false, root, "OPEN_DRIVE_FAILED path=" + root + " error=" + ex.GetType().Name, false, ex.GetType().Name);
        }
    }

    /// <summary>Real launcher: explorer.exe with the quoted fixed drive root, shell-executed (no shell verbs beyond open).</summary>
    private static bool LaunchExplorer(string root)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = "\"" + root + "\"",
            UseShellExecute = true,
        };
        using var process = Process.Start(psi);
        return process is not null;
    }

    internal static bool DryRunEnabled() =>
        string.Equals(Environment.GetEnvironmentVariable(OpenDriveDryRunEnv), "1", StringComparison.Ordinal) || UiTestMode.Quiet;

    /// <summary>"148 GB used of 500 GB" (clamped; total unknown shows a readable fallback).</summary>
    internal static string UsedOfText(DriveSnapshot drive)
    {
        if (!drive.Ready || drive.TotalBytes <= 0) return "Not ready";
        var free = Math.Clamp(drive.FreeBytes, 0, drive.TotalBytes);
        var used = drive.TotalBytes - free;
        return SystemMetrics.FormatBytes(used) + " used of " + SystemMetrics.FormatBytes(drive.TotalBytes);
    }

    internal static int UsedPercent(DriveSnapshot drive)
    {
        if (!drive.Ready || drive.TotalBytes <= 0) return 0;
        return SystemMetrics.DriveUsedPercent(drive.FreeBytes, drive.TotalBytes) ?? 0;
    }
}

/// <summary>
/// Thick rounded Storage usage bar. The percentage is painted inside the bar (right aligned), so the reading is
/// part of the bar itself; >= 90% uses the danger tone. Accessible name stays "C: usage 92 percent"
/// (ProgressBar role, Text mirrored so WinForms surfaces the custom control to UIA).
/// </summary>
internal sealed class SystemDriveBar : Control, IThemedControl
{
    private ThemePalette? _palette;
    private Color _surface = SystemColors.Control;
    private int _percent;
    private string _driveName = "drive";
    private string _detail = string.Empty;

    public SystemDriveBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        Height = 20;
        Margin = new Padding(0);
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.ProgressBar;
        AccessibleDescription = "Drive usage bar.";
        Font = new Font("Segoe UI", 8F, FontStyle.Bold, GraphicsUnit.Point);
    }

    public int Percent => _percent;

    public void SetValue(int percent, string driveName, string detail)
    {
        var clamped = Math.Clamp(percent, 0, 100);
        _driveName = string.IsNullOrWhiteSpace(driveName) ? "drive" : driveName.Trim();
        _detail = detail ?? string.Empty;
        var prefix = _driveName.EndsWith(":", StringComparison.Ordinal) ? _driveName + " usage " : _driveName + ": usage ";
        AccessibleName = prefix + clamped.ToString(CultureInfo.InvariantCulture) + " percent";
        Text = AccessibleName;
        AccessibleDescription = string.IsNullOrWhiteSpace(_detail)
            ? "Disk usage " + clamped.ToString(CultureInfo.InvariantCulture) + " percent used."
            : _detail;
        if (_percent != clamped) { _percent = clamped; Invalidate(); }
    }

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        _surface = surface;
        BackColor = surface;
        Invalidate();
    }

    public override Size GetPreferredSize(Size proposedSize) => new(proposedSize.Width > 0 ? proposedSize.Width : 320, Height);

    protected override AccessibleObject CreateAccessibilityInstance() => new BarAccessibleObject(this);

    private sealed class BarAccessibleObject : ControlAccessibleObject
    {
        private readonly SystemDriveBar _owner;
        public BarAccessibleObject(SystemDriveBar owner) : base(owner) { _owner = owner; }
        public override string? Name { get => _owner.AccessibleName; set { } }
        public override string? Description => _owner.AccessibleDescription;
        public override AccessibleRole Role => AccessibleRole.ProgressBar;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var palette = _palette ?? ThemeCatalog.Resolve("Dark", true);
        var w = Width;
        var h = Height;
        if (w <= 2 || h <= 2) return;
        var track = UiDrawing.Blend(_surface, palette.CardBorder, 0.9);
        var radius = h / 2f;
        UiDrawing.FillRounded(g, new RectangleF(0, 0, w, h), track, radius);
        var fillWidth = _percent <= 0 ? 0f : Math.Max(h, w * Math.Clamp(_percent, 0, 100) / 100f);
        fillWidth = Math.Min(w, fillWidth);
        var fillColor = _percent >= 90 ? palette.Danger : palette.Accent;
        if (fillWidth > 0) UiDrawing.FillRounded(g, new RectangleF(0, 0, fillWidth, h), fillColor, radius);

        // Percentage integrated inside the bar, right aligned: over the fill once the reading is high enough.
        var label = _percent.ToString(CultureInfo.InvariantCulture) + "% used";
        var textWidth = TextRenderer.MeasureText(g, label, Font, new Size(int.MaxValue, h), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
        var textLeft = Math.Max(0, w - textWidth - 10);
        var overFill = _percent > 0 && fillWidth > textLeft + textWidth * 0.4f;
        Color textColor;
        if (overFill)
        {
            var luminance = (0.2126 * fillColor.R + 0.7152 * fillColor.G + 0.0722 * fillColor.B) / 255.0;
            textColor = luminance > 0.58 ? Color.FromArgb(16, 20, 28) : Color.White;
        }
        else textColor = palette.TextSecondary;
        TextRenderer.DrawText(g, label, Font, new Rectangle(textLeft, 0, textWidth, h), textColor,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

/// <summary>
/// One Windows-Storage-style drive row: folder glyph + natural name ("Windows (C:)") as a focusable link button
/// (accessible name "Open C: in File Explorer"), bold used %, "X used of Y", and a thick rounded bar with the
/// percentage painted inside it. Clicking the row, its labels or the bar also opens the drive root (dry-run seam
/// logs OPEN_DRIVE_DRY_RUN). Hover shows a hand cursor and a subtle row wash.
/// </summary>
internal sealed class SystemDriveRow : Panel, IThemedControl
{
    private static readonly Font NameFont = new("Segoe UI", 9.75F, FontStyle.Bold, GraphicsUnit.Point);
    private static readonly Font UsedFont = new("Segoe UI", 8.25F, FontStyle.Regular, GraphicsUnit.Point);
    private static readonly Font MediaFont = new("Segoe UI", 8.25F, FontStyle.Bold, GraphicsUnit.Point);
    private static readonly Font PercentFont = new("Segoe UI", 10.5F, FontStyle.Bold, GraphicsUnit.Point);
    private static readonly Font GlyphFont = new("Segoe MDL2 Assets", 12.5F, FontStyle.Regular, GraphicsUnit.Point);
    private readonly ModernButton _nameButton;
    private readonly Label _usedLabel;
    private readonly Label _percentLabel;
    // 0.46: SSD / HDD / Unknown media-type label shown next to the drive name.
    private readonly Label _mediaLabel;
    private readonly SystemDriveBar _bar;
    private ThemePalette? _palette;
    private Color _surface = SystemColors.Control;
    private bool _hovered;
    private string _displayName = "Drive";
    private string _usedText = string.Empty;
    private string _mediaText = string.Empty;
    private bool _initialized;
    private int _percent;
    private bool _danger;

    public SystemDriveRow(DriveSnapshot drive)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Margin = new Padding(0, 0, 0, 7);
        Padding = new Padding(0);
        Height = 50;
        MinimumSize = new Size(0, 50);
        Cursor = Cursors.Hand;
        TabStop = false;
        _nameButton = new ModernButton
        {
            Kind = ButtonKind.Link,
            Height = 26,
            Font = NameFont,
            TabStop = true,
            Cursor = Cursors.Hand,
        };
        _usedLabel = new Label { AutoSize = true, Font = UsedFont, UseMnemonic = false, Cursor = Cursors.Hand, Margin = new Padding(0) };
        _percentLabel = new Label { AutoSize = true, Font = PercentFont, UseMnemonic = false, Cursor = Cursors.Hand, Margin = new Padding(0) };
        _mediaLabel = new Label { AutoSize = true, Font = MediaFont, UseMnemonic = false, Cursor = Cursors.Hand, Margin = new Padding(0) };
        _bar = new SystemDriveBar { Height = 20 };
        Controls.Add(_nameButton);
        Controls.Add(_usedLabel);
        Controls.Add(_percentLabel);
        Controls.Add(_mediaLabel);
        Controls.Add(_bar);
        _nameButton.Click += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);
        _usedLabel.Click += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);
        _percentLabel.Click += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);
        _mediaLabel.Click += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);
        _bar.Click += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);
        Click += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);
        UpdateDrive(drive);
    }

    public event EventHandler? OpenRequested;
    public DriveSnapshot Drive { get; private set; } = null!;
    public ModernButton NameButton => _nameButton;
    public SystemDriveBar Bar => _bar;

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_palette is null) return;
        // Decorative folder/drive glyph painted into the row itself (not a separate control, so screen readers only
        // hear the name button "Open C: in File Explorer" once). Clicking the glyph clicks the row -> opens the root.
        TextRenderer.DrawText(e.Graphics, "\uE8B7", GlyphFont, new Rectangle(0, 1, 24, 24), _palette.Accent,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; BackColor = RowColor(); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; BackColor = RowColor(); Invalidate(); }

    private Color RowColor()
    {
        if (_palette is null) return _surface;
        return _hovered ? UiDrawing.Blend(_surface, _palette.Accent, 0.07) : _surface;
    }

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        _surface = surface;
        BackColor = RowColor();
        _usedLabel.BackColor = _surface;
        _usedLabel.ForeColor = palette.TextSecondary;
        _percentLabel.BackColor = _surface;
        _percentLabel.ForeColor = _danger ? palette.Danger : palette.TextPrimary;
        _mediaLabel.BackColor = _surface;
        _mediaLabel.ForeColor = palette.TextSecondary;
        _bar.ApplyTheme(palette, _surface);
        Invalidate();
    }

    /// <summary>
    /// Updates this row from the latest drive snapshot. Cheap when nothing visible changed: 2 Hz ticks usually see
    /// identical drive figures (free space moves slowly), so unchanged rows return before touching labels, the
    /// bar's accessible text or the layout — keeping the 2 Hz tick apply cost low.
    /// </summary>
    public void UpdateDrive(DriveSnapshot drive)
    {
        Drive = drive;
        var display = SystemStorageActions.DisplayName(drive);
        var used = SystemStorageActions.UsedOfText(drive);
        var percent = SystemStorageActions.UsedPercent(drive);
        var media = DriveMediaType.Normalize(drive.MediaType);
        var nameChanged = !_initialized || !string.Equals(display, _displayName, StringComparison.Ordinal);
        var usedChanged = !_initialized || !string.Equals(used, _usedText, StringComparison.Ordinal);
        var percentChanged = !_initialized || percent != _percent;
        var mediaChanged = !_initialized || !string.Equals(media, _mediaText, StringComparison.Ordinal);
        if (!nameChanged && !usedChanged && !percentChanged && !mediaChanged) return;
        _displayName = display;
        _usedText = used;
        _percent = percent;
        _danger = percent >= 90;
        _initialized = true;
        if (nameChanged)
        {
            _nameButton.Text = _displayName;
            _nameButton.AccessibleName = SystemStorageActions.OpenAccessibleName(drive);
            _nameButton.AccessibleDescription = "Open " + _displayName + " in File Explorer.";
        }
        if (usedChanged) _usedLabel.Text = _usedText;
        if (mediaChanged)
        {
            _mediaText = media;
            _mediaLabel.Text = _mediaText;
            _mediaLabel.AccessibleDescription = media == DriveMediaType.Unknown
                ? "Drive type could not be detected."
                : media == DriveMediaType.Ssd ? "This drive is an SSD." : "This drive is a hard disk drive (HDD).";
            if (_palette is not null) _mediaLabel.ForeColor = _palette.TextSecondary;
            PerformLayout();
        }
        if (percentChanged || usedChanged || mediaChanged)
        {
            _percentLabel.Text = _percent.ToString(CultureInfo.InvariantCulture) + "%";
            var letter = (drive.Name ?? string.Empty).Trim();
            var detail = _displayName + (drive.IsSystem ? " (system drive)" : "") + " \u2014 " + _mediaText + " \u2014 " + _usedText + " (" + _percent + "% used). Opens in File Explorer.";
            _bar.SetValue(_percent, letter, detail);
            if (_palette is not null) _percentLabel.ForeColor = _danger ? _palette.Danger : _palette.TextPrimary;
            PerformLayout();
        }
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_nameButton is null || _usedLabel is null || _percentLabel is null || _bar is null) return;
        var w = ClientSize.Width;
        if (w <= 0) return;
        var usedW = TextRenderer.MeasureText(_usedLabel.Text ?? string.Empty, _usedLabel.Font).Width;
        var pctW = TextRenderer.MeasureText(_percentLabel.Text ?? string.Empty, _percentLabel.Font).Width;
        var nameWidth = Math.Min(230, Math.Max(96, TextRenderer.MeasureText(_displayName, NameFont).Width + 26));
        var mediaW = TextRenderer.MeasureText(_mediaLabel.Text ?? string.Empty, MediaFont).Width;
        var mediaLeft = 26 + nameWidth + 6;
        _nameButton.SetBounds(26, 0, nameWidth, 26);
        _mediaLabel.Location = new Point(mediaLeft, 4);
        // 0.46: the SSD/HDD/Unknown label sits right after the drive name; the used-of line starts after it.
        var usedLeft = Math.Max(mediaLeft + mediaW + 10, w - pctW - usedW - 14);
        _usedLabel.Location = new Point(Math.Max(0, usedLeft), 5);
        _percentLabel.Location = new Point(Math.Max(0, w - pctW), 2);
        _bar.SetBounds(0, 29, Math.Max(1, w), 20);
    }
}
