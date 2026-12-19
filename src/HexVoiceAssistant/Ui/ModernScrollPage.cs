using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// A top-down page that scrolls by moving its cards instead of using WinForms AutoScroll.
///
/// AutoScroll adds native non-client scrollbars for a moment whenever a page is shown, a card height
/// changes or the scroll range is recalculated. Even after ShowScrollBar hides them, the vacated strip
/// can paint white over the dark theme for a frame. The app draws its own themed scrollbar, so this
/// panel keeps AutoScroll off and translates the children directly: no native scrollbar can ever appear.
///
/// Scrolling is eased over a short animation (~190 ms, ~60 fps) and wheel events are routed to the page
/// from anywhere over its content (including child controls), so the page feels fluid like a modern desktop app.
/// </summary>
internal sealed class ModernScrollPage : FlowLayoutPanel, IMessageFilter
{
    private const int WmMouseWheel = 0x020A;
    private const int ScrollAnimationIntervalMs = 15;
    private const int ScrollAnimationDurationMs = 190;

    private readonly System.Windows.Forms.Timer _scrollTimer;
    private bool _shifting;
    private int _scrollOffset;
    private bool _filterInstalled;
    private bool _animating;
    private int _animationFrom;
    private int _animationTo;
    private long _animationStart;
    private long _animationLastTick;
    private int _animationTicks;
    private double _animationMaxGapMs;
    private int _animationStartOffset;
    private int _animationTarget;
    private bool _animationLogged;

    public ModernScrollPage()
    {
        AutoScroll = false;
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        _scrollTimer = new System.Windows.Forms.Timer { Interval = ScrollAnimationIntervalMs };
        _scrollTimer.Tick += (_, _) => StepScrollAnimation(null);
    }

    /// <summary>Current vertical scroll offset in pixels (0 = top).</summary>
    public int ScrollOffset => _scrollOffset;

    /// <summary>Total content height measured by the page layout pass.</summary>
    public int ContentHeight { get; set; }

    /// <summary>True while an eased scroll animation is in flight.</summary>
    public bool IsScrollAnimating => _animating;

    /// <summary>The offset the running animation is heading to (or the current offset when idle).</summary>
    public int ScrollTarget => _animating ? _animationTo : _scrollOffset;

    /// <summary>Test hook: run the eased timeline without a native window or message pump.</summary>
    internal bool AnimateForTests { get; set; }

    /// <summary>Raised when the offset changes (wheel, scrollbar, or layout clamping).</summary>
    public event EventHandler? Scrolled;

    public void SetScrollOffset(int value)
    {
        if (IsDisposed) return;
        StopScrollAnimation();
        ApplyScrollOffset(value);
    }

    public void ScrollBy(int delta) => SetScrollOffset(_scrollOffset + delta);

    /// <summary>Clamps and applies an offset immediately. Does not stop an animation: animation ticks use this.</summary>
    private void ApplyScrollOffset(int value)
    {
        if (IsDisposed) return;
        var maxScroll = Math.Max(0, ContentHeight - ClientSize.Height);
        var clamped = Math.Max(0, Math.Min(value, maxScroll));
        var delta = clamped - _scrollOffset;
        if (delta == 0) return;
        _scrollOffset = clamped;
        ShiftChildren(-delta);
        // Cards keep their own painted windows; moving them lets Windows carry their pixels and only the
        // page background underneath needs repainting. Invalidating the whole child tree every frame repainted
        // every card (and every command row) for each wheel notch, which is what made scrolling feel heavy.
        Invalidate();
        Scrolled?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Scrolls by <paramref name="delta"/> pixels using a short eased animation.</summary>
    public void ScrollBySmooth(int delta)
    {
        if (delta == 0 || IsDisposed) return;
        var basis = _animating ? _animationTo : _scrollOffset;
        AnimateScrollTo(basis + delta);
    }

    /// <summary>Animates to <paramref name="target"/> (clamped); repeated calls retarget from the current offset.</summary>
    public void AnimateScrollTo(int target)
    {
        if (IsDisposed) return;
        var maxScroll = Math.Max(0, ContentHeight - ClientSize.Height);
        target = Math.Max(0, Math.Min(target, maxScroll));
        if (!AnimateForTests && (!IsHandleCreated || !Visible))
        {
            SetScrollOffset(target);
            return;
        }
        if (target == _scrollOffset)
        {
            StopScrollAnimation();
            return;
        }
        if (_animating && target == _animationTo) return;
        var restarting = !_animating;
        _animationFrom = _scrollOffset;
        _animationTo = target;
        _animationTarget = target;
        _animating = true;
        if (restarting)
        {
            _animationStart = Stopwatch.GetTimestamp();
            _animationLastTick = _animationStart;
            _animationTicks = 0;
            _animationMaxGapMs = 0;
            _animationStartOffset = _scrollOffset;
            _animationLogged = false;
            if (!AnimateForTests) _scrollTimer.Start();
        }
    }

    /// <summary>Cancels any eased scroll animation, leaving the page at its current offset.</summary>
    public void StopScrollAnimation()
    {
        if (!_animating) return;
        _animating = false;
        _scrollTimer.Stop();
    }

    /// <summary>Test hook: advance the eased timeline by <paramref name="elapsedMs"/> without waiting for the timer.</summary>
    internal void AdvanceScrollAnimationForTest(double elapsedMs)
    {
        if (!_animating || !AnimateForTests) return;
        StepScrollAnimation(elapsedMs);
    }

    private void StepScrollAnimation(double? elapsedMsOverride)
    {
        if (!_animating) return;
        if (!elapsedMsOverride.HasValue)
        {
            var now = Stopwatch.GetTimestamp();
            if (_animationTicks > 0)
            {
                var gap = (now - _animationLastTick) * 1000.0 / Stopwatch.Frequency;
                if (gap > _animationMaxGapMs) _animationMaxGapMs = gap;
            }
            _animationLastTick = now;
        }
        _animationTicks++;
        var elapsedMs = elapsedMsOverride ?? (Stopwatch.GetTimestamp() - _animationStart) * 1000.0 / Stopwatch.Frequency;
        var t = Math.Clamp(elapsedMs / ScrollAnimationDurationMs, 0.0, 1.0);
        var eased = UiMotion.EaseOutCubic(t);
        var value = _animationFrom + (int)Math.Round((_animationTo - _animationFrom) * eased, MidpointRounding.AwayFromZero);
        var finished = t >= 1.0;
        if (finished)
        {
            value = _animationTo;
            _animating = false;
            _scrollTimer.Stop();
        }
        ApplyScrollOffset(value);
        if (finished && !_animationLogged)
        {
            _animationLogged = true;
            UiTiming.Log("scroll page=" + Name + " from=" + _animationStartOffset + " to=" + _animationTarget + " ticks=" + _animationTicks + " durationMs=" + ScrollAnimationDurationMs + " maxGapMs=" + _animationMaxGapMs.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) StopScrollAnimation();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!_filterInstalled)
        {
            Application.AddMessageFilter(this);
            _filterInstalled = true;
        }
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (_filterInstalled)
        {
            Application.RemoveMessageFilter(this);
            _filterInstalled = false;
        }
        base.OnHandleDestroyed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _scrollTimer.Stop();
            _scrollTimer.Dispose();
            if (_filterInstalled)
            {
                Application.RemoveMessageFilter(this);
                _filterInstalled = false;
            }
        }
        base.Dispose(disposing);
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        if (_shifting) return;
        _shifting = true;
        try
        {
            // FlowLayoutPanel places the cards from the top; then shift them by the current offset.
            base.OnLayout(levent);
            ApplyOffset();
        }
        finally
        {
            _shifting = false;
        }
    }

    private void ApplyOffset()
    {
        if (_scrollOffset == 0) return;
        ShiftChildren(-_scrollOffset);
    }

    private void ShiftChildren(int dy)
    {
        if (dy == 0) return;
        var wasShifting = _shifting;
        _shifting = true;
        try
        {
            foreach (Control child in Controls)
            {
                if (child.Visible) child.Top += dy;
            }
        }
        finally
        {
            _shifting = wasShifting;
        }
    }

    /// <summary>Pixels for one wheel message; shared by the page and its scrollbar so both feel the same.</summary>
    internal static int WheelStepFor(int delta, int scrollLines)
    {
        if (delta == 0) return 0;
        var step = scrollLines <= 0 ? 60 : Math.Max(24, scrollLines * 20);
        var notches = Math.Max(1, (Math.Abs(delta) + 119) / 120);
        return step * notches;
    }

    private void HandleWheelDelta(int delta)
    {
        if (delta == 0) return;
        var step = WheelStepFor(delta, SystemInformation.MouseWheelScrollLines);
        ScrollBySmooth(-Math.Sign(delta) * step);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (e.Delta == 0) return;
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
        HandleWheelDelta(e.Delta);
    }

    /// <summary>
    /// Application message filter: Windows delivers wheel messages to whichever control has focus (or is under the
    /// cursor on modern Windows). Intercept them whenever the pointer is over this page or any of its children so
    /// wheel scrolling works from labels, text boxes, toggles and buttons, not only after clicking blank page space.
    /// </summary>
    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg != WmMouseWheel || IsDisposed || !Visible || !IsHandleCreated) return false;
        var delta = (short)((long)m.WParam >> 16);
        if (delta == 0) return false;
        // An open microphone-select popup owns the wheel: scrolling should dismiss it, not move the menu or scroll
        // the page underneath. Swallow this wheel message so nothing moves.
        if (ModernComboBox.OpenInstance is { IsOpen: true } openSelect)
        {
            openSelect.CloseDropDown();
            return true;
        }
        var target = ResolveWheelTarget(m.HWnd, m.LParam);
        if (target is null || !IsWithinPage(target)) return false;

        // A nested scrollable list (the Commands rows) keeps its own wheel scrolling while it can move in
        // that direction; at either end the wheel chains into the page.
        var nested = FindNestedAutoScroll(target);
        if (nested is not null && TryScrollNested(nested, delta)) return true;

        HandleWheelDelta(delta);
        return true;
    }

    private Control? ResolveWheelTarget(IntPtr messageWindow, IntPtr lParam)
    {
        Control? target = null;
        try
        {
            var x = (short)((long)lParam & 0xFFFF);
            var y = (short)(((long)lParam >> 16) & 0xFFFF);
            var under = WindowFromPoint(new Point(x, y));
            if (under != IntPtr.Zero) target = Control.FromHandle(under);
        }
        catch
        {
            target = null;
        }
        // Quiet test windows live off-screen where WindowFromPoint resolves nothing; fall back to the window the
        // wheel message was addressed to (a child control handle posted by the harness).
        return target ?? Control.FromHandle(messageWindow);
    }

    private bool IsWithinPage(Control? control)
    {
        for (var c = control; c is not null; c = c.Parent)
        {
            if (ReferenceEquals(c, this)) return true;
        }
        return false;
    }

    private ScrollableControl? FindNestedAutoScroll(Control? control)
    {
        for (var c = control; c is not null && !ReferenceEquals(c, this); c = c.Parent)
        {
            if (c is ScrollableControl { AutoScroll: true } scrollable) return scrollable;
        }
        return null;
    }

    private static bool TryScrollNested(ScrollableControl nested, int delta)
    {
        if (nested.IsDisposed || !nested.IsHandleCreated) return false;
        var max = Math.Max(0, nested.DisplayRectangle.Height - nested.ClientSize.Height);
        if (max <= 0) return false;
        var current = Math.Clamp(-nested.AutoScrollPosition.Y, 0, max);
        var step = WheelStepFor(delta, SystemInformation.MouseWheelScrollLines);
        var next = Math.Clamp(current - Math.Sign(delta) * step, 0, max);
        if (next == current) return false;
        nested.AutoScrollPosition = new Point(0, next);
        return true;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Point point);
}

/// <summary>Small, pure motion helpers shared by the custom scrolling controls.</summary>
internal static class UiMotion
{
    /// <summary>Cubic ease-out: quick to start, gently settling at the end.</summary>
    public static double EaseOutCubic(double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        var inverse = 1.0 - t;
        return 1.0 - (inverse * inverse * inverse);
    }
}

/// <summary>
/// Opt-in (HEXVOICE_E2E_TIMING=1) stopwatch instrumentation for page switching and scroll animation.
/// Kept quiet by default so normal activity logs are unchanged.
/// </summary>
internal static class UiTiming
{
    public static readonly bool Enabled = string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_E2E_TIMING"), "1", StringComparison.Ordinal);

    public static void Log(string message)
    {
        if (Enabled) AppLog.Info("UI_TIMING " + message);
    }
}