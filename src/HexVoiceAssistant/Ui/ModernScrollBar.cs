using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>Hides the native non-client scrollbars; the app draws its own themed ModernScrollBar instead.</summary>
internal static class NativeScrollBars
{
    private const int SbHorz = 0;
    private const int SbVert = 1;

    [DllImport("user32.dll")]
    private static extern bool ShowScrollBar(IntPtr hWnd, int wBar, bool bShow);

    public static void Hide(Control control)
    {
        if (control.IsDisposed || !control.IsHandleCreated) return;
        try
        {
            ShowScrollBar(control.Handle, SbHorz, false);
            ShowScrollBar(control.Handle, SbVert, false);
        }
        catch
        {
            // Best-effort; a missing native scrollbar is harmless.
        }
    }

    /// <summary>
    /// Hides the native scrollbars, then immediately repaints the control and its children. Without this the
    /// strip a just-hidden scrollbar occupied can stay white until some unrelated repaint happens.
    /// </summary>
    public static void HideAndRepaint(Control control)
    {
        if (control.IsDisposed || !control.IsHandleCreated) return;
        Hide(control);
        try
        {
            control.Invalidate(true);
            control.Update();
        }
        catch
        {
            // Best-effort; painting will still happen on the next normal invalidation.
        }
    }
}

/// <summary>
/// Slim themed scrollbar (rounded accent thumb on a faint track, no arrows) used for pages, the command list,
/// and the installed-apps list. Callers own the scroll offset and sync this control through SetRange/SetValue and
/// the ValueChanged event.
/// </summary>
internal sealed class ModernScrollBar : Control, IThemedControl
{
    private ThemePalette _palette = ThemeCatalog.Resolve("Dark", true);
    private int _contentSize;
    private int _viewportSize;
    private int _value;
    private bool _dragging;
    private bool _hover;
    private int _dragOffset;

    public event EventHandler? ValueChanged;

    public ModernScrollBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Width = 16;
        Text = "Scroll";
        AccessibleRole = AccessibleRole.ScrollBar;
        AccessibleName = "Scroll";
        Cursor = Cursors.Default;
    }

    public int Value => _value;
    public int Maximum => Math.Max(0, _contentSize - _viewportSize);
    public bool Scrollable => _viewportSize > 0 && _contentSize > _viewportSize + 1;

    private float S => Math.Max(1f, DeviceDpi / 96f);

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        BackColor = surface;
        Invalidate();
    }

    /// <summary>Updates the content/viewport sizes without raising ValueChanged; callers then set the value.</summary>
    public void SetRange(int contentSize, int viewportSize)
    {
        _contentSize = Math.Max(0, contentSize);
        _viewportSize = Math.Max(0, viewportSize);
        _value = Math.Clamp(_value, 0, Maximum);
        if (!Scrollable) _dragging = false;
        Invalidate();
    }

    /// <summary>Sets the thumb position silently (no ValueChanged); used when the owner scrolled on its own.</summary>
    public void SetValue(int value)
    {
        var clamped = Math.Clamp(value, 0, Maximum);
        if (clamped == _value) return;
        _value = clamped;
        Invalidate();
    }

    private void ScrollTo(int value)
    {
        var clamped = Math.Clamp(value, 0, Maximum);
        if (clamped == _value) return;
        _value = clamped;
        Invalidate();
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    private (RectangleF Track, RectangleF Thumb) Geometry()
    {
        var s = S;
        var trackTop = 3f * s;
        var trackHeight = Math.Max(1f, Height - (6f * s));
        var trackWidth = 4f * s;
        var track = new RectangleF((Width - trackWidth) / 2f, trackTop, trackWidth, trackHeight);
        var max = Maximum;
        var ratio = _contentSize > 0 ? _viewportSize / (float)_contentSize : 1f;
        var thumbHeight = Math.Min(trackHeight, Math.Max(32f * s, trackHeight * ratio));
        var thumbTop = trackTop + ((trackHeight - thumbHeight) * (max > 0 ? _value / (float)max : 0f));
        var thumbWidth = 6f * s;
        var thumb = new RectangleF((Width - thumbWidth) / 2f, thumbTop, thumbWidth, thumbHeight);
        return (track, thumb);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!Scrollable) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var (trackRect, thumbRect) = Geometry();
        using (var trackBrush = new SolidBrush(Color.FromArgb(_palette.IsDark ? 36 : 26, _palette.TextSecondary)))
        using (var trackPath = UiDrawing.RoundedRect(trackRect, trackRect.Width / 2f))
            g.FillPath(trackBrush, trackPath);
        var alpha = _dragging ? 235 : _hover || Focused ? 205 : 165;
        using var thumbBrush = new SolidBrush(Color.FromArgb(alpha, _palette.Accent));
        using var thumbPath = UiDrawing.RoundedRect(thumbRect, thumbRect.Width / 2f);
        g.FillPath(thumbBrush, thumbPath);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Scrollable) return;
        Focus();
        var (_, thumb) = Geometry();
        if (e.Y >= thumb.Top && e.Y <= thumb.Bottom)
        {
            _dragging = true;
            _dragOffset = e.Y - (int)MathF.Round(thumb.Top);
            Capture = true;
        }
        else
        {
            var direction = e.Y < thumb.Top ? -1 : 1;
            ScrollTo(_value + (direction * (int)Math.Max(24, _viewportSize * 0.9)));
        }
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragging || !Scrollable) return;
        var (track, thumb) = Geometry();
        var usable = Math.Max(1f, track.Height - thumb.Height);
        var top = Math.Clamp(e.Y - _dragOffset, track.Top, track.Top + usable);
        var ratio = (top - track.Top) / usable;
        ScrollTo((int)MathF.Round(ratio * Maximum));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        _dragging = false;
        Capture = false;
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
        if (!Scrollable) return;
        var step = Math.Max(24, _viewportSize / 6);
        ScrollTo(_value - (Math.Sign(e.Delta) * step));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Scrollable) return;
        var page = Math.Max(24, (int)(_viewportSize * 0.9));
        switch (e.KeyCode)
        {
            case Keys.Up: ScrollTo(_value - 32); e.Handled = true; break;
            case Keys.Down: ScrollTo(_value + 32); e.Handled = true; break;
            case Keys.PageUp: ScrollTo(_value - page); e.Handled = true; break;
            case Keys.PageDown: ScrollTo(_value + page); e.Handled = true; break;
            case Keys.Home: ScrollTo(0); e.Handled = true; break;
            case Keys.End: ScrollTo(Maximum); e.Handled = true; break;
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }
}
