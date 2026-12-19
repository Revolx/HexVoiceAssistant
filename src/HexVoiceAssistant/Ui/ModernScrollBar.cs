using System.Diagnostics;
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
    private readonly System.Windows.Forms.Timer _animTimer;
    private bool _animating;
    private int _animFrom;
    private int _animTo;
    private long _animStart;
    private long _animLastTick;
    private int _animTicks;
    private double _animMaxGapMs;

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
        _animTimer = new System.Windows.Forms.Timer { Interval = 15 };
        _animTimer.Tick += (_, _) => StepAnimation(null);
    }

    public int Value => _value;
    public int Maximum => Math.Max(0, _contentSize - _viewportSize);
    public bool Scrollable => _viewportSize > 0 && _contentSize > _viewportSize + 1;

    /// <summary>When set, track clicks, wheel and keyboard moves ease to their target instead of jumping.</summary>
    public bool SmoothUserScroll { get; set; }

    /// <summary>True while an eased scroll request is in flight.</summary>
    public bool IsAnimating => _animating;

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
        var newContent = Math.Max(0, contentSize);
        var newViewport = Math.Max(0, viewportSize);
        if (newContent == _contentSize && newViewport == _viewportSize) return;
        _contentSize = newContent;
        _viewportSize = newViewport;
        _value = Math.Clamp(_value, 0, Maximum);
        if (!Scrollable)
        {
            _dragging = false;
            CancelAnimation();
        }
        Invalidate();
    }

    /// <summary>Sets the thumb position silently (no ValueChanged); used when the owner scrolled on its own.</summary>
    public void SetValue(int value)
    {
        // An owner syncing its own offset wins over an in-flight track-click/wheel animation.
        if (_animating) CancelAnimation();
        var clamped = Math.Clamp(value, 0, Maximum);
        if (clamped == _value) return;
        _value = clamped;
        Invalidate();
    }

    private void ScrollTo(int value)
    {
        if (_animating) CancelAnimation();
        var clamped = Math.Clamp(value, 0, Maximum);
        if (clamped == _value) return;
        _value = clamped;
        Invalidate();
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Whether a user scroll request should ease (opt-in per bar so legacy jumps stay unchanged).</summary>
    private bool Eases => SmoothUserScroll && IsHandleCreated && Visible;

    private void RequestScroll(int value)
    {
        if (!Eases)
        {
            ScrollTo(value);
            return;
        }
        AnimateTo(value);
    }

    /// <summary>Eases the thumb (and, via ValueChanged, whatever this bar scrolls) to <paramref name="value"/>.</summary>
    public void AnimateTo(int value)
    {
        if (IsDisposed) return;
        var clamped = Math.Clamp(value, 0, Maximum);
        if (!Eases)
        {
            ScrollTo(clamped);
            return;
        }
        if (clamped == _value)
        {
            CancelAnimation();
            return;
        }
        if (_animating && clamped == _animTo) return;
        var restarting = !_animating;
        _animFrom = _value;
        _animTo = clamped;
        _animating = true;
        if (restarting)
        {
            _animStart = Stopwatch.GetTimestamp();
            _animLastTick = _animStart;
            _animTicks = 0;
            _animMaxGapMs = 0;
            _animTimer.Start();
        }
    }

    /// <summary>Stops an eased scroll request where it is (used when the owner takes over, e.g. drag or page wheel).</summary>
    public void CancelAnimation()
    {
        if (!_animating) return;
        _animating = false;
        _animTimer.Stop();
    }

    private void StepAnimation(double? elapsedOverrideMs)
    {
        if (!_animating) return;
        if (!elapsedOverrideMs.HasValue)
        {
            var now = Stopwatch.GetTimestamp();
            if (_animTicks > 0)
            {
                var gap = (now - _animLastTick) * 1000.0 / Stopwatch.Frequency;
                if (gap > _animMaxGapMs) _animMaxGapMs = gap;
            }
            _animLastTick = now;
        }
        _animTicks++;
        var elapsed = elapsedOverrideMs ?? (Stopwatch.GetTimestamp() - _animStart) * 1000.0 / Stopwatch.Frequency;
        var t = Math.Clamp(elapsed / 190.0, 0.0, 1.0);
        var eased = UiMotion.EaseOutCubic(t);
        var value = _animFrom + (int)Math.Round((_animTo - _animFrom) * eased);
        var finished = t >= 1.0;
        if (finished)
        {
            value = _animTo;
            _animating = false;
            _animTimer.Stop();
            UiTiming.Log("barscroll from=" + _animFrom + " to=" + _animTo + " ticks=" + _animTicks + " maxGapMs=" + _animMaxGapMs.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
        }
        if (value == _value) return;
        _value = value;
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
        CancelAnimation();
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
            RequestScroll(_value + (direction * (int)Math.Max(24, _viewportSize * 0.9)));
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
        RequestScroll(_value - (Math.Sign(e.Delta) * step));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Scrollable) return;
        var page = Math.Max(24, (int)(_viewportSize * 0.9));
        switch (e.KeyCode)
        {
            case Keys.Up: RequestScroll(_value - 32); e.Handled = true; break;
            case Keys.Down: RequestScroll(_value + 32); e.Handled = true; break;
            case Keys.PageUp: RequestScroll(_value - page); e.Handled = true; break;
            case Keys.PageDown: RequestScroll(_value + page); e.Handled = true; break;
            case Keys.Home: RequestScroll(0); e.Handled = true; break;
            case Keys.End: RequestScroll(Maximum); e.Handled = true; break;
        }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) CancelAnimation();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _animTimer.Stop();
            _animTimer.Dispose();
        }
        base.Dispose(disposing);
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
