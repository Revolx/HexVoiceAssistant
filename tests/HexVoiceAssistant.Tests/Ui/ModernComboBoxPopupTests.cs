using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.46 microphone picker real-click regression. The quiet UI harnesses post mouse messages straight to the popup, so
/// they never exercise the activation step a real click performs. WinForms' default Form handler answers
/// WM_MOUSEACTIVATE with MA_ACTIVATE; the popup must decline it so the owning field keeps focus and the row click
/// can commit. These tests cover that WndProc contract and the popup's row-hit commit without showing a window.
/// </summary>
public class ModernComboBoxPopupTests
{
    private const int WmMouseActivate = 0x0021;
    private const int WmLButtonDown = 0x0201;
    private const int MaNoActivate = 3;

    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    private static ModernDropDownForm NewPopup(params string[] labels)
    {
        var palette = ThemeCatalog.Resolve("Dark", true);
        using var font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        return new ModernDropDownForm(palette, labels.ToList(), 0, 0, Math.Max(1, Math.Min(labels.Length, 8)), 36, 6, font);
    }

    [Fact]
    public void DropDownForm_DeclinesMouseActivation_SoARealRowClickKeepsFocusOnTheField()
    {
        using var popup = NewPopup("System default", "Studio USB Mic", "Headset Mic");
        var result = SendMessage(popup.Handle, WmMouseActivate, popup.Handle, (IntPtr)((WmLButtonDown << 16) | 1));
        // MA_ACTIVATE (1) is what WinForms' default Form WndProc returns; it would activate this popup and fire the
        // owner combo's OnLostFocus/WatchPopup close before the click is handled.
        Assert.Equal((IntPtr)MaNoActivate, result);
    }

    [Fact]
    public void DropDownForm_MouseDownOnARow_CommitsThatRowsIndex()
    {
        using var popup = NewPopup("System default", "Studio USB Mic", "Headset Mic");
        var activated = -1;
        popup.ItemActivated += index => activated = index;
        // Row 1 (Studio USB Mic): pad 6 + one rowHeight 36 + half a row 18 = client y 60.
        var lParam = (IntPtr)((60 << 16) | 20);
        SendMessage(popup.Handle, WmLButtonDown, (IntPtr)1, lParam);
        Assert.Equal(1, activated);
    }

    [Fact]
    public void DropDownForm_MouseDownInThePadding_DoesNotCommitAnything()
    {
        using var popup = NewPopup("System default", "Studio USB Mic");
        var activated = -1;
        popup.ItemActivated += index => activated = index;
        SendMessage(popup.Handle, WmLButtonDown, (IntPtr)1, (IntPtr)((2 << 16) | 10)); // y=2 is above the first row
        Assert.Equal(-1, activated);
    }
}
