using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>Branded first-run install window with a progress bar and loading spinner.</summary>
internal sealed class InstallProgressDialog : Form
{
    private const double MinVisibleMs = 1050;
    private readonly ThemePalette _palette;
    private readonly string _destination;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 30 };
    private readonly Stopwatch _clock = new();
    private readonly Image? _brand;
    private Func<Action<int, string>, string?>? _work;
    private float _shownPercent;
    private int _targetPercent;
    private string _status = "Preparing...";
    private string? _warning;
    private string? _errorMessage;
    private float _spinnerAngle;
    private bool _done;

    public bool Succeeded { get; private set; }
    public string? ErrorMessage => _errorMessage;

    public InstallProgressDialog(ThemePalette palette, string destination)
    {
        _palette = palette;
        _destination = destination;
        _brand = BrandAssets.LoadBrandImage();
        Text = "Installing " + AppInfo.Name;
        Icon = BrandAssets.LoadAppIcon() ?? SystemIcons.Application;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ControlBox = false;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;
        if (UiTestMode.Quiet)
        {
            StartPosition = FormStartPosition.Manual;
            Location = UiTestMode.Offscreen;
            ShowInTaskbar = false;
        }
        AutoScaleMode = AutoScaleMode.Font;
        BackColor = palette.WindowBackground;
        ForeColor = palette.TextPrimary;
        ClientSize = new Size(580, 332);
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AccessibleName = "Installing " + AppInfo.Name;
        AccessibleDescription = "Installing Hex Voice Assistant for this Windows user.";
        _timer.Tick += (_, _) => Animate();
    }

    private float S => Math.Max(1f, DeviceDpi / 96f);

    /// <summary>Shows the window, runs the install work on the UI thread while pumping paint/timers, and returns any non-fatal warning.</summary>
    public string? Run(Func<Action<int, string>, string?> work)
    {
        _work = work;
        Succeeded = false;
        _errorMessage = null;
        _warning = null;
        DialogResult = DialogResult.Cancel;
        ShowDialog();
        return _warning;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowChrome.Apply(Handle, _palette);
        var s = S;
        if (s > 1.05f) ClientSize = new Size((int)Math.Round(580 * s), (int)Math.Round(332 * s));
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
        _clock.Restart();
        _timer.Start();
        RunWork();
    }

    private void RunWork()
    {
        try
        {
            _targetPercent = 6;
            _status = "Preparing install folder...";
            Application.DoEvents();
            _warning = _work?.Invoke(Report);
            _targetPercent = 100;
            _status = "Installed";
            _done = true;
            while (_clock.ElapsedMilliseconds < MinVisibleMs)
            {
                Application.DoEvents();
                Thread.Sleep(20);
            }
            // Let the bar reach 100% and show the finished state briefly.
            for (var i = 0; i < 12; i++)
            {
                _shownPercent = Math.Min(100f, _shownPercent + (100f - _shownPercent) * 0.35f + 1.5f);
                Application.DoEvents();
                Thread.Sleep(22);
            }
            Succeeded = true;
            _timer.Stop();
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            _errorMessage = ex.Message;
            _timer.Stop();
            Succeeded = false;
            DialogResult = DialogResult.Cancel;
            Close();
        }
    }

    private void Report(int percent, string status)
    {
        if (IsDisposed) return;
        _targetPercent = Math.Clamp(percent, 0, 100);
        _status = status;
        // Brief pause between stages so the install window and loading animation are visible even when the copy is fast.
        for (var i = 0; i < 3; i++)
        {
            Application.DoEvents();
            Thread.Sleep(22);
        }
    }

    private void Animate()
    {
        if (IsDisposed) return;
        var target = _done ? 100f : _targetPercent;
        if (_shownPercent < target) _shownPercent = Math.Min(target, _shownPercent + Math.Max(1.1f, (target - _shownPercent) * 0.30f));
        _spinnerAngle = (_spinnerAngle + 14f) % 360f;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var s = S;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(_palette.WindowBackground);

        var left = 36f * s;
        var right = Width - 36f * s;
        if (_brand is not null) g.DrawImage(_brand, new RectangleF(left, 30f * s, 58f * s, 58f * s));

        using var eyebrowFont = new Font("Segoe UI", 8.25F, FontStyle.Bold, GraphicsUnit.Point);
        using var titleFont = new Font("Segoe UI", 17F, FontStyle.Bold, GraphicsUnit.Point);
        using var subtitleFont = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        using var smallFont = new Font("Segoe UI", 8.25F, FontStyle.Regular, GraphicsUnit.Point);
        using var pathFont = new Font("Segoe UI", 8.75F, FontStyle.Regular, GraphicsUnit.Point);
        using var statusFont = new Font("Segoe UI", 10.5F, FontStyle.Bold, GraphicsUnit.Point);
        using var percentFont = new Font("Segoe UI", 9.5F, FontStyle.Bold, GraphicsUnit.Point);
        using var primaryBrush = new SolidBrush(_palette.TextPrimary);
        using var mutedBrush = new SolidBrush(_palette.TextSecondary);
        using var accentBrush = new SolidBrush(_palette.Accent);
        using var successBrush = new SolidBrush(_palette.Success);
        using var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center };
        using var rightFormat = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };

        g.DrawString("INSTALLING  \u00B7  VERSION " + AppInfo.VersionText, eyebrowFont, accentBrush, new RectangleF(110f * s, 26f * s, right - 110f * s, 18f * s), format);
        g.DrawString("Setting up " + AppInfo.Name, titleFont, primaryBrush, new RectangleF(110f * s, 43f * s, right - 110f * s, 34f * s), format);
        g.DrawString("For this Windows user. No administrator rights needed.", subtitleFont, mutedBrush, new RectangleF(110f * s, 80f * s, right - 110f * s, 20f * s), format);

        using (var divider = new Pen(_palette.Divider, 1f * s))
            g.DrawLine(divider, left, 116f * s, right, 116f * s);

        g.DrawString("Installing to", smallFont, mutedBrush, new RectangleF(left, 128f * s, right - left, 18f * s), format);
        g.DrawString(_destination, pathFont, primaryBrush, new RectangleF(left, 146f * s, right - left - 70f * s, 20f * s), format);
        g.DrawString(Math.Clamp((int)Math.Round(_shownPercent), 0, 100) + "%", percentFont, accentBrush, new RectangleF(right - 68f * s, 146f * s, 68f * s, 20f * s), rightFormat);

        var track = new RectangleF(left, 182f * s, right - left, 12f * s);
        UiDrawing.FillRounded(g, track, _palette.SecondaryButtonBackground, 6f * s);
        var fraction = Math.Clamp(_shownPercent, 0f, 100f) / 100f;
        if (fraction > 0.001f)
        {
            var fillWidth = Math.Max(10f * s, track.Width * fraction);
            UiDrawing.FillRounded(g, new RectangleF(track.X, track.Y, Math.Min(track.Width, fillWidth), track.Height), _done ? _palette.Success : _palette.Accent, 6f * s);
        }
        g.DrawString(_status, statusFont, primaryBrush, new RectangleF(left, 206f * s, right - left, 24f * s), format);

        var spinnerX = left + 9f * s;
        var spinnerY = 277f * s;
        var radius = 8f * s;
        if (_done)
        {
            using var checkPen = new Pen(_palette.Success, 2.6f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(checkPen, new[]
            {
                new PointF(spinnerX - 6f * s, spinnerY),
                new PointF(spinnerX - 1.5f * s, spinnerY + 4.5f * s),
                new PointF(spinnerX + 7f * s, spinnerY - 5f * s),
            });
        }
        else
        {
            using var arcPen = new Pen(_palette.Accent, 2.6f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(arcPen, spinnerX - radius, spinnerY - radius, radius * 2f, radius * 2f, _spinnerAngle, 120f);
        }
        g.DrawString(_done ? "Ready. Launching " + AppInfo.Name + "..." : "This usually takes only a few seconds.", smallFont, mutedBrush, new RectangleF(left + 26f * s, 266f * s, right - left - 26f * s, 22f * s), format);
    }
}