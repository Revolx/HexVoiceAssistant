using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Themed startup view painted immediately when the main window appears, while the rest of the workspace is built.
/// It replaces the half-painted first frame (unthemed text boxes and scrollbars) with a calm brand screen.
/// </summary>
internal sealed class LoadingView : Control, IThemedControl
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 33 };
    private readonly Stopwatch _clock = new();
    private readonly Image? _icon;
    private readonly Font _titleFont = new("Segoe UI", 18F, FontStyle.Bold, GraphicsUnit.Point);
    private readonly Font _subtitleFont = new("Segoe UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
    private ThemePalette _palette = ThemeCatalog.Resolve("Dark", true);

    public LoadingView(Image? icon)
    {
        _icon = icon;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Fill;
        TabStop = false;
        Text = "Loading Hex Voice Assistant";
        AccessibleName = "Loading Hex Voice Assistant";
        AccessibleRole = AccessibleRole.Indicator;
        _timer.Tick += (_, _) => Invalidate();
    }

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        BackColor = palette.WindowBackground;
        Invalidate();
    }

    public void StartAnimation()
    {
        _clock.Restart();
        _timer.Start();
    }

    public void StopAnimation()
    {
        _timer.Stop();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var background = new SolidBrush(_palette.WindowBackground)) g.FillRectangle(background, ClientRectangle);
        var s = Math.Max(1f, DeviceDpi / 96f);
        var centerX = Width / 2f;
        var centerY = Height / 2f;
        var iconSize = 76f * s;
        var iconTop = centerY - (150f * s);
        if (_icon is not null)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(_icon, new RectangleF(centerX - (iconSize / 2f), iconTop, iconSize, iconSize));
        }
        var t = _clock.Elapsed.TotalSeconds;
        var titleRect = new RectangleF(0, iconTop + iconSize + (22f * s), Width, 34f * s);
        TextRenderer.DrawText(g, AppInfo.Name, _titleFont, Rectangle.Round(titleRect), _palette.TextPrimary,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        var dots = (int)(t * 2.4) % 4;
        var subtitle = "Getting things ready" + new string('.', dots);
        var subtitleRect = new RectangleF(0, iconTop + iconSize + (58f * s), Width, 24f * s);
        TextRenderer.DrawText(g, subtitle, _subtitleFont, Rectangle.Round(subtitleRect), _palette.TextSecondary,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        // Slim indeterminate bar under the caption.
        var barWidth = Math.Min(260f * s, Math.Max(140f * s, Width * 0.28f));
        var barHeight = 4f * s;
        var bar = new RectangleF(centerX - (barWidth / 2f), subtitleRect.Bottom + (18f * s), barWidth, barHeight);
        using (var trackBrush = new SolidBrush(UiDrawing.Blend(_palette.WindowBackground, _palette.TextSecondary, 0.18f)))
        using (var trackPath = UiDrawing.RoundedRect(bar, barHeight / 2f))
            g.FillPath(trackBrush, trackPath);
        var segmentWidth = barWidth * 0.34f;
        var phase = (float)((t * 0.7) % 1.0);
        var segmentX = bar.X + ((bar.Width - segmentWidth) * phase);
        var segment = new RectangleF(segmentX, bar.Y, segmentWidth, bar.Height);
        using (var segmentBrush = new SolidBrush(_palette.Accent))
        using (var segmentPath = UiDrawing.RoundedRect(segment, barHeight / 2f))
            g.FillPath(segmentBrush, segmentPath);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _titleFont.Dispose();
            _subtitleFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
