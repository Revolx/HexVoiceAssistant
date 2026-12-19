using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Small always-on-top, click-through status bubble shown while hands-free mode is active.
/// It never activates or takes focus. Pre-wake text never reaches this type; callers only pass
/// post-wake captions or command text.
/// </summary>
internal sealed class HandsFreeBubble : Form
{
    public static readonly Color ListeningAccent = Color.FromArgb(45, 212, 191);
    public static readonly Color CapturingAccent = Color.FromArgb(167, 139, 250);

    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExTransparent = 0x00000020;
    private const int WsExTopMost = 0x00000008;

    private string _title = string.Empty;
    private string _detail = string.Empty;
    private string? _caption;
    private Color _accent = ListeningAccent;
    private string _position = OverlayPosition.Default;

    public HandsFreeBubble()
    {
        Text = "Hands-free status";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(460, 92);
        BackColor = Color.FromArgb(22, 25, 35);
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AccessibleName = "Hands-free status";
        AccessibleRole = AccessibleRole.StatusBar;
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

    /// <summary>Updates and shows the bubble. The caller must be on the UI thread.</summary>
    public void ShowState(string title, string detail, string? caption, Color accent)
    {
        _title = title;
        _detail = detail;
        _caption = caption;
        _accent = accent;
        var s = PixelScale;
        var width = (int)Math.Round(460 * s);
        var height = (int)Math.Round((string.IsNullOrWhiteSpace(caption) ? 92 : 128) * s);
        if (ClientSize.Width != width || ClientSize.Height != height)
        {
            ClientSize = new Size(width, height);
            ApplyRegion();
        }
        PositionOnScreen(s);
        AccessibleDescription = title + ". " + detail + (string.IsNullOrWhiteSpace(caption) ? string.Empty : ". " + caption);
        if (!Visible) Show();
        else
        {
            TopMost = true;
            Invalidate();
        }
    }

    public void HideBubble()
    {
        if (Visible) Hide();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ApplyRegion();
        PositionOnScreen(PixelScale);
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
        // Quiet tests must not put a topmost bubble on the user's desktop; keep it with the off-screen test window.
        if (UiTestMode.Quiet)
        {
            Location = UiTestMode.Offscreen;
            return;
        }
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        Location = OverlayPosition.Compute(area, Size, s, _position);
    }

    private void ApplyRegion()
    {
        if (Width <= 0 || Height <= 0) return;
        var radius = (int)Math.Round(16 * PixelScale);
        using var path = RoundedPath(new RectangleF(0, 0, Width, Height), radius);
        var old = Region;
        Region = new Region(path);
        old?.Dispose();
    }

    private static GraphicsPath RoundedPath(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        var r = Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2f);
        path.AddArc(rect.X, rect.Y, r * 2f, r * 2f, 180f, 90f);
        path.AddArc(rect.Right - r * 2f, rect.Y, r * 2f, r * 2f, 270f, 90f);
        path.AddArc(rect.Right - r * 2f, rect.Bottom - r * 2f, r * 2f, r * 2f, 0f, 90f);
        path.AddArc(rect.X, rect.Bottom - r * 2f, r * 2f, r * 2f, 90f, 90f);
        path.CloseFigure();
        return path;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var s = PixelScale;
        float left = 18f * s;
        float right = Width - 18f * s;

        using (var background = new SolidBrush(Color.FromArgb(22, 25, 35)))
            g.FillRectangle(background, ClientRectangle);
        using (var borderPath = RoundedPath(new RectangleF(0.75f * s, 0.75f * s, Width - 1.5f * s, Height - 1.5f * s), 16f * s))
        using (var border = new Pen(Color.FromArgb(155, _accent), 1.5f * s))
            g.DrawPath(border, borderPath);

        using var headerFont = new Font("Segoe UI", 8.25F, FontStyle.Bold, GraphicsUnit.Point);
        using var titleFont = new Font("Segoe UI", 11.5F, FontStyle.Bold, GraphicsUnit.Point);
        using var detailFont = new Font("Segoe UI", 8.75F, FontStyle.Regular, GraphicsUnit.Point);
        using var captionFont = new Font("Segoe UI", 10.25F, FontStyle.Regular, GraphicsUnit.Point);
        using var titleBrush = new SolidBrush(Color.FromArgb(248, 250, 252));
        using var mutedBrush = new SolidBrush(Color.FromArgb(203, 213, 225));
        using var accentBrush = new SolidBrush(_accent);
        using var headerFormat = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center };

        g.FillEllipse(accentBrush, left, 16f * s, 9f * s, 9f * s);
        g.DrawString("HANDS-FREE", headerFont, accentBrush, left + 16f * s, 12.5f * s, headerFormat);
        g.DrawString(_title, titleFont, titleBrush, new RectangleF(left, 29f * s, right - left, 25f * s), headerFormat);
        g.DrawString(_detail, detailFont, mutedBrush, new RectangleF(left, 56f * s, right - left, 18f * s), headerFormat);

        if (!string.IsNullOrWhiteSpace(_caption))
        {
            g.FillRectangle(accentBrush, left, 86f * s, 2.5f * s, 18f * s);
            g.DrawString(_caption, captionFont, accentBrush, new RectangleF(left + 10f * s, 83f * s, right - left - 10f * s, 24f * s), headerFormat);
        }
    }
}