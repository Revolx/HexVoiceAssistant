using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Compact, click-through, always-on-top volume pill shown while voice detection/capture is active when the
/// "Compact volume bubble" option is on. It replaces the larger status/live-caption bubble with five animated
/// level bars and contains no text. Hands-free levels come from Hex's local API; push-to-talk uses a gentle
/// synthetic motion because Hex's CLI does not expose live levels.
/// </summary>
internal sealed class VolumeBubble : Form
{
    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExTransparent = 0x00000020;
    private const int WsExTopMost = 0x00000008;
    private const int BarCount = 5;

    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 33 };
    private readonly Stopwatch _clock = new();
    private double _targetLevel;
    private double _shownLevel;
    private Color _accent = HandsFreeBubble.ListeningAccent;
    private string _position = OverlayPosition.Default;
    private bool _synthetic;

    public VolumeBubble()
    {
        Text = "Voice activity";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(88, 40);
        BackColor = Color.FromArgb(22, 25, 35);
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AccessibleName = "Voice volume";
        AccessibleRole = AccessibleRole.StatusBar;
        _timer.Tick += (_, _) => Animate();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WsExNoActivate | WsExToolWindow | WsExTransparent | WsExTopMost;
            return cp;
        }
    }

    private float PixelScale => Math.Max(1f, DeviceDpi / 96f);

    /// <summary>Shows/updates the pill. Caller must be on the UI thread.</summary>
    /// <param name="level">0..1 input level (ignored while <paramref name="synthetic"/> is true).</param>
    /// <param name="accent">Listening teal or capturing violet.</param>
    /// <param name="synthetic">True for push-to-talk, which has no live level stream.</param>
    public void ShowLevel(double level, Color accent, bool synthetic)
    {
        _targetLevel = Math.Clamp(level, 0d, 1d);
        _accent = accent;
        _synthetic = synthetic;
        var s = PixelScale;
        var width = (int)Math.Round(88 * s);
        var height = (int)Math.Round(40 * s);
        if (ClientSize.Width != width || ClientSize.Height != height)
        {
            ClientSize = new Size(width, height);
            ApplyRegion();
        }
        PositionOnScreen(s);
        AccessibleDescription = synthetic ? "Push-to-talk microphone activity" : "Microphone level while listening";
        if (!Visible)
        {
            _clock.Restart();
            Show();
        }
        else
        {
            TopMost = true;
        }
        if (!_timer.Enabled) _timer.Start();
        Invalidate();
    }

    /// <summary>Updates the target level without changing visibility (used for live hands-free levels).</summary>
    public void SetLevel(double level, Color accent)
    {
        _targetLevel = Math.Clamp(level, 0d, 1d);
        _accent = accent;
    }

    public void HideBubble()
    {
        _timer.Stop();
        if (Visible) Hide();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ApplyRegion();
        PositionOnScreen(PixelScale);
        Invalidate();
    }

    private void Animate()
    {
        if (_synthetic)
        {
            var t = _clock.Elapsed.TotalSeconds;
            _targetLevel = Math.Clamp(0.24 + (0.44 * (0.5 + (0.5 * Math.Sin(t * 6.2)))) + (0.12 * Math.Sin(t * 2.4 + 0.8)), 0.14, 0.9);
        }
        _shownLevel += (_targetLevel - _shownLevel) * 0.38;
        if (Math.Abs(_targetLevel - _shownLevel) < 0.004) _shownLevel = _targetLevel;
        Invalidate();
    }

    /// <summary>Updates the preferred screen position (safe while hidden or visible).</summary>
    public void SetPosition(string? position)
    {
        _position = OverlayPosition.Normalize(position);
        if (IsHandleCreated) PositionOnScreen(PixelScale);
    }

    private void PositionOnScreen(float s)
    {
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        Location = OverlayPosition.Compute(area, Size, s, _position);
    }

    private void ApplyRegion()
    {
        if (Width <= 0 || Height <= 0) return;
        var radius = Height / 2f;
        using var path = UiDrawing.RoundedRect(new RectangleF(0, 0, Width, Height), radius);
        var old = Region;
        Region = new Region(path);
        old?.Dispose();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var s = PixelScale;
        using (var background = new SolidBrush(Color.FromArgb(22, 25, 35)))
        using (var path = UiDrawing.RoundedRect(new RectangleF(0, 0, Width, Height), Height / 2f))
            g.FillPath(background, path);
        using (var border = new Pen(Color.FromArgb(150, _accent), 1.4f * s))
        using (var path = UiDrawing.RoundedRect(new RectangleF(0.7f * s, 0.7f * s, Width - 1.4f * s, Height - 1.4f * s), (Height - 1.4f * s) / 2f))
            g.DrawPath(border, path);

        var t = _clock.Elapsed.TotalSeconds;
        var barWidth = 3.2f * s;
        var gap = 5.6f * s;
        var totalWidth = (BarCount * barWidth) + ((BarCount - 1) * gap);
        var startX = (Width - totalWidth) / 2f;
        var centerY = Height / 2f;
        using var barBrush = new SolidBrush(_accent);
        for (var i = 0; i < BarCount; i++)
        {
            // Center bars react most; a moving phase makes the pill feel alive even at low levels.
            var centerWeight = 1.0 - (Math.Abs(i - ((BarCount - 1) / 2.0)) / ((BarCount - 1) / 2.0)) * 0.35;
            var wave = 0.55 + (0.45 * Math.Sin((t * 7.2) + (i * 0.95)));
            var maxHeight = 21f * s;
            var minHeight = 4.5f * s;
            var height = (float)Math.Clamp(minHeight + (maxHeight * _shownLevel * centerWeight * wave), minHeight, maxHeight);
            var x = startX + (i * (barWidth + gap));
            var rect = new RectangleF(x, centerY - (height / 2f), barWidth, height);
            UiDrawing.FillRounded(g, rect, _accent, barWidth / 2f);
        }
    }
}