using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// A top-down page that scrolls by moving its cards instead of using WinForms AutoScroll.
///
/// AutoScroll adds native non-client scrollbars for a moment whenever a page is shown, a card height
/// changes or the scroll range is recalculated. Even after ShowScrollBar hides them, the vacated strip
/// can paint white over the dark theme for a frame. The app draws its own themed scrollbar, so this
/// panel keeps AutoScroll off and translates the children directly: no native scrollbar can ever appear.
/// </summary>
internal sealed class ModernScrollPage : FlowLayoutPanel
{
    private bool _shifting;
    private int _scrollOffset;

    public ModernScrollPage()
    {
        AutoScroll = false;
    }

    /// <summary>Current vertical scroll offset in pixels (0 = top).</summary>
    public int ScrollOffset => _scrollOffset;

    /// <summary>Total content height measured by the page layout pass.</summary>
    public int ContentHeight { get; set; }

    /// <summary>Raised when the offset changes (wheel, scrollbar, or layout clamping).</summary>
    public event EventHandler? Scrolled;

    public void SetScrollOffset(int value)
    {
        if (IsDisposed) return;
        var maxScroll = Math.Max(0, ContentHeight - ClientSize.Height);
        var clamped = Math.Max(0, Math.Min(value, maxScroll));
        var delta = clamped - _scrollOffset;
        if (delta == 0) return;
        _scrollOffset = clamped;
        ShiftChildren(-delta);
        Invalidate(true);
        Scrolled?.Invoke(this, EventArgs.Empty);
    }

    public void ScrollBy(int delta) => SetScrollOffset(_scrollOffset + delta);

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

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (e.Delta == 0) return;
        var lines = SystemInformation.MouseWheelScrollLines;
        var step = lines <= 0 ? 60 : Math.Max(24, lines * 20);
        ScrollBy(-Math.Sign(e.Delta) * Math.Max(24, step * Math.Abs(e.Delta) / 120));
    }
}
