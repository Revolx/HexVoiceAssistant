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