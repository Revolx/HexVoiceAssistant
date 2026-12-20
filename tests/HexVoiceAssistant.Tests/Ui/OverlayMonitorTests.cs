using System.Drawing;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// Pure tests for choosing the floating overlays' monitor and placing them on its working area. The screen data
/// mirrors the reported multi-monitor layout: a 2560x1440 primary on the LEFT at (0,0) and a 2560x1440 secondary on
/// the RIGHT at (2560,-5) (negative Top), while the main app window lives at (3300,311)-(4380,1071) on the right.
/// </summary>
public class OverlayMonitorTests
{
    private static readonly OverlayScreen Left = new(
        new Rectangle(0, 0, 2560, 1440),
        new Rectangle(0, 0, 2560, 1400),
        IsPrimary: true);

    private static readonly OverlayScreen Right = new(
        new Rectangle(2560, -5, 2560, 1440),
        new Rectangle(2560, -5, 2560, 1400),
        IsPrimary: false);

    private static readonly Rectangle RightWindow = new(3300, 311, 1080, 760);
    private static readonly Rectangle LeftWindow = new(300, 200, 900, 700);
    private static readonly Size BubbleSize = new(460, 46);

    private static OverlayScreen[] Dual() => new[] { Left, Right };

    [Fact]
    public void Choose_SingleMonitor_AlwaysUsesIt()
    {
        var screens = new[] { Left };

        Assert.Equal(Left, OverlayMonitor.Choose(screens, RightWindow, new Point(3000, 300), RightWindow));
        Assert.Equal(Left, OverlayMonitor.Choose(screens, null, new Point(3000, 300), null));
        Assert.Equal(Left, OverlayMonitor.Choose(screens, null, null, null));
    }

    [Fact]
    public void RootCause_RightMonitorForegroundWindow_PlacesBubbleOnTheRightMonitorNotThePrimary()
    {
        // The reported layout: the main app window is on the RIGHT monitor and is the foreground window; the user's
        // pointer happened to be left on the primary. The old code always used Screen.PrimaryScreen (LEFT), so the
        // bubble appeared at (24,24)-(484,70) on the other monitor. It must now land inside the right working area.
        var screens = Dual();
        var screen = OverlayMonitor.Choose(screens, RightWindow, new Point(100, 100), RightWindow);

        Assert.Equal(Right, screen);
        var location = OverlayPosition.Compute(screen.WorkingArea, BubbleSize, 1f, OverlayPosition.BottomRight);
        Assert.Equal(new Point(4636, 1325), location);
        Assert.True(Right.Bounds.Contains(location));
        Assert.False(Left.Bounds.Contains(location));
    }

    [Fact]
    public void Choose_ForegroundWindowWinsOverCursorAndFallback()
    {
        var screens = Dual();

        // Foreground on the right even though the cursor and the owner are on the left.
        Assert.Equal(Right, OverlayMonitor.Choose(screens, RightWindow, new Point(100, 100), LeftWindow));
        // Foreground on the left even though the cursor and the owner are on the right.
        Assert.Equal(Left, OverlayMonitor.Choose(screens, LeftWindow, new Point(3000, 300), RightWindow));
    }

    [Fact]
    public void Choose_FallsBackToCursor_WhenForegroundIsMissingOrInvalid()
    {
        var screens = Dual();
        var cursorOnRight = new Point(3000, 500);

        // Missing foreground (also what the live selector passes for desktop/taskbar/shell windows).
        Assert.Equal(Right, OverlayMonitor.Choose(screens, null, cursorOnRight, LeftWindow));
        // Empty or zero-sized foreground rectangles are not usable.
        Assert.Equal(Right, OverlayMonitor.Choose(screens, Rectangle.Empty, cursorOnRight, LeftWindow));
        Assert.Equal(Right, OverlayMonitor.Choose(screens, new Rectangle(3300, 311, 0, 0), cursorOnRight, LeftWindow));
        Assert.Equal(Right, OverlayMonitor.Choose(screens, new Rectangle(3300, 311, 1080, 0), cursorOnRight, LeftWindow));
        // A foreground rectangle outside every screen also falls through to the cursor.
        Assert.Equal(Right, OverlayMonitor.Choose(screens, new Rectangle(9000, 9000, 200, 200), cursorOnRight, LeftWindow));
        // Cursor on the primary: that is where it points, so the primary is chosen.
        Assert.Equal(Left, OverlayMonitor.Choose(screens, null, new Point(100, 100), RightWindow));
        Assert.Equal(Left, OverlayMonitor.Choose(screens, Rectangle.Empty, new Point(100, 100), RightWindow));
    }

    [Theory]
    [InlineData("Progman", true)]
    [InlineData("WorkerW", true)]
    [InlineData("Shell_TrayWnd", true)]
    [InlineData("Shell_SecondaryTrayWnd", true)]
    [InlineData("Windows.UI.Core.CoreWindow", true)]
    [InlineData("  Shell_TrayWnd  ", true)]
    [InlineData("Notepad", false)]
    [InlineData("ApplicationFrameWindow", false)]
    [InlineData("Chrome_WidgetWin_1", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void IsShellClass_RecognisesDesktopTaskbarAndStartWindows(string? className, bool expected)
    {
        Assert.Equal(expected, OverlayMonitor.IsShellClass(className));
    }

    [Fact]
    public void ShellForeground_IsFilteredOut_SoTheCursorDecides()
    {
        // TryForegroundWindowRect() turns shell/desktop/taskbar foreground windows into null (covered by
        // IsShellClass); the pure chooser then follows the cursor, which is the monitor the user is working on.
        Assert.True(OverlayMonitor.IsShellClass("Shell_TrayWnd"));
        var chosenWithShellForeground = OverlayMonitor.Choose(Dual(), foregroundWindow: null, cursor: new Point(3000, 700), fallbackWindow: LeftWindow);
        Assert.Equal(Right, chosenWithShellForeground);
    }

    [Fact]
    public void Choose_CursorFallback_RespectsNegativeTopAndBoundaries()
    {
        var screens = Dual();

        // Inside the right monitor, whose bounds start at y = -5: the cursor can legitimately be at y = -2.
        Assert.Equal(Right, OverlayMonitor.Choose(screens, null, new Point(3000, -2), null));
        Assert.Equal(Right, OverlayMonitor.Choose(screens, null, new Point(2560, -5), null));
        Assert.Equal(Right, OverlayMonitor.Choose(screens, null, new Point(5119, 1434), null));
        // Just above the right monitor / just past its right edge: not on any screen, so the fallback applies.
        Assert.Equal(Left, OverlayMonitor.Choose(screens, null, new Point(3000, -6), LeftWindow));
        Assert.Equal(Left, OverlayMonitor.Choose(screens, null, new Point(5120, 100), LeftWindow));
    }

    [Fact]
    public void Choose_FallsBackToMainWindow_WhenCursorIsUnavailableOrOutsideEveryScreen()
    {
        var screens = Dual();

        Assert.Equal(Right, OverlayMonitor.Choose(screens, null, null, RightWindow));
        Assert.Equal(Right, OverlayMonitor.Choose(screens, null, new Point(-9000, -9000), RightWindow));
        Assert.Equal(Left, OverlayMonitor.Choose(screens, null, null, LeftWindow));
    }

    [Fact]
    public void Choose_FallsBackToPrimary_WhenNothingElseIsUsable()
    {
        Assert.Equal(Left, OverlayMonitor.Choose(Dual(), null, null, null));
        Assert.Equal(Left, OverlayMonitor.Choose(Dual(), Rectangle.Empty, new Point(-9000, -9000), Rectangle.Empty));
        // The primary flag is honoured even when the primary is not first in the list.
        var reversed = new[] { Right, Left };
        Assert.Equal(Left, OverlayMonitor.Choose(reversed, null, null, null));
    }

    [Fact]
    public void Choose_WithoutAnyScreens_ReturnsASafeDefault()
    {
        var screen = OverlayMonitor.Choose(Array.Empty<OverlayScreen>(), RightWindow, new Point(3000, 300), RightWindow);

        Assert.True(screen.IsPrimary);
        Assert.Equal(new Rectangle(0, 0, 1280, 720), screen.Bounds);
        Assert.Equal(screen.Bounds, screen.WorkingArea);
    }

    [Fact]
    public void FindScreenForRect_PicksTheLargestOverlap()
    {
        var screens = Dual();

        Assert.Equal(Right, OverlayMonitor.FindScreenForRect(screens, RightWindow));
        Assert.Equal(Left, OverlayMonitor.FindScreenForRect(screens, LeftWindow));
        // Straddling the seam: whichever monitor holds most of the window wins.
        Assert.Equal(Left, OverlayMonitor.FindScreenForRect(screens, new Rectangle(2000, 100, 1000, 500)));
        Assert.Equal(Right, OverlayMonitor.FindScreenForRect(screens, new Rectangle(2400, 100, 1000, 500)));
        // Completely outside every monitor (e.g. a minimised window's -32000 rectangle).
        Assert.Null(OverlayMonitor.FindScreenForRect(screens, new Rectangle(-32000, -32000, 160, 30)));
        Assert.Null(OverlayMonitor.FindScreenForRect(screens, Rectangle.Empty));
    }

    [Fact]
    public void FindScreenForPoint_HandlesNegativeTopAndEdges()
    {
        var screens = Dual();

        Assert.Equal(Right, OverlayMonitor.FindScreenForPoint(screens, new Point(3000, -2)));
        Assert.Equal(Right, OverlayMonitor.FindScreenForPoint(screens, new Point(2560, -5)));
        Assert.Equal(Right, OverlayMonitor.FindScreenForPoint(screens, new Point(5119, 1434)));
        Assert.Equal(Left, OverlayMonitor.FindScreenForPoint(screens, new Point(0, 0)));
        Assert.Null(OverlayMonitor.FindScreenForPoint(screens, new Point(3000, -6)));
        Assert.Null(OverlayMonitor.FindScreenForPoint(screens, new Point(5120, 100)));
        Assert.Null(OverlayMonitor.FindScreenForPoint(screens, new Point(3000, 1435)));
    }

    [Fact]
    public void RightMonitor_CornersAreRelativeToItsWorkingAreaWithNegativeTopAnd24pxMargin()
    {
        var area = Right.WorkingArea;
        var size = BubbleSize;

        Assert.Equal(new Point(2584, 19), OverlayPosition.Compute(area, size, 1f, OverlayPosition.TopLeft));
        Assert.Equal(new Point(3610, 19), OverlayPosition.Compute(area, size, 1f, OverlayPosition.TopMiddle));
        Assert.Equal(new Point(4636, 19), OverlayPosition.Compute(area, size, 1f, OverlayPosition.TopRight));
        Assert.Equal(new Point(2584, 1325), OverlayPosition.Compute(area, size, 1f, OverlayPosition.BottomLeft));
        Assert.Equal(new Point(3610, 1325), OverlayPosition.Compute(area, size, 1f, OverlayPosition.BottomMiddle));
        Assert.Equal(new Point(4636, 1325), OverlayPosition.Compute(area, size, 1f, OverlayPosition.BottomRight));

        // Every corner stays inside the right monitor's working area (negative Top included).
        foreach (var position in OverlayPosition.All)
        {
            var point = OverlayPosition.Compute(area, size, 1f, position);
            Assert.True(area.Contains(new Rectangle(point, size)), position + " landed at " + point);
            Assert.True(Right.Bounds.Contains(point));
            Assert.False(Left.Bounds.Contains(point));
        }
    }

    [Fact]
    public void RightMonitor_ClampsAnOverlayIntoAWorkingAreaSmallerThanTheBubble()
    {
        var small = new Rectangle(2560, -5, 300, 100);

        // The right edge candidate would be x = 2376 / y = 25; x clamps to the negative-Top working area's left edge.
        Assert.Equal(new Point(2560, 19), OverlayPosition.Compute(small, BubbleSize, 1f, OverlayPosition.TopLeft));
        Assert.Equal(new Point(2560, 19), OverlayPosition.Compute(small, BubbleSize, 1f, OverlayPosition.TopRight));
        Assert.Equal(new Point(2560, 25), OverlayPosition.Compute(small, BubbleSize, 1f, OverlayPosition.BottomRight));
        Assert.Equal(new Point(2560, 25), OverlayPosition.Compute(small, BubbleSize, 1f, OverlayPosition.BottomLeft));
        foreach (var position in OverlayPosition.All)
        {
            var point = OverlayPosition.Compute(small, BubbleSize, 1f, position);
            Assert.InRange(point.X, small.Left, small.Right);
            Assert.InRange(point.Y, small.Top, small.Bottom);
        }
    }

    [Fact]
    public void MonitorLeftOfPrimary_WithNegativeLeftAndTop_Works()
    {
        var leftOfPrimary = new OverlayScreen(
            new Rectangle(-1920, -200, 1920, 1080),
            new Rectangle(-1920, -200, 1920, 1040),
            IsPrimary: false);
        var screens = new[] { Left, leftOfPrimary };
        var windowOnLeftOfPrimary = new Rectangle(-1200, 100, 800, 600);

        var chosen = OverlayMonitor.Choose(screens, windowOnLeftOfPrimary, new Point(100, 100), null);
        Assert.Equal(leftOfPrimary, chosen);
        Assert.Equal(new Point(-1896, -176), OverlayPosition.Compute(chosen.WorkingArea, BubbleSize, 1f, OverlayPosition.TopLeft));
        Assert.Equal(new Point(-484, 770), OverlayPosition.Compute(chosen.WorkingArea, BubbleSize, 1f, OverlayPosition.BottomRight));
    }

    [Fact]
    public void DpiScaling_ScalesMarginAndBubbleSizeForTheChosenMonitor()
    {
        Assert.Equal(1f, OverlayMonitor.ScaleForDpi(96));
        Assert.Equal(1.25f, OverlayMonitor.ScaleForDpi(120));
        Assert.Equal(1.5f, OverlayMonitor.ScaleForDpi(144));
        Assert.Equal(1f, OverlayMonitor.ScaleForDpi(72));
        Assert.Equal(1f, OverlayMonitor.ScaleForDpi(0));

        Assert.Equal(new Size(460, 46), OverlayMonitor.ScaleSize(BubbleSize, 96));
        Assert.Equal(new Size(575, 58), OverlayMonitor.ScaleSize(BubbleSize, 120));
        Assert.Equal(new Size(690, 69), OverlayMonitor.ScaleSize(BubbleSize, 144));

        // 125% on the right monitor: 30 px margin, 575x58 bubble.
        Assert.Equal(new Point(2590, 25), OverlayMonitor.ComputeForScreen(Right, new Size(575, 58), 120, OverlayPosition.TopLeft));
        Assert.Equal(new Point(4515, 1307), OverlayMonitor.ComputeForScreen(Right, new Size(575, 58), 120, OverlayPosition.BottomRight));

        // 150% on the right monitor: 36 px margin, 690x69 bubble; still inside the negative-Top working area.
        var bottomRight = OverlayMonitor.ComputeForScreen(Right, new Size(690, 69), 144, OverlayPosition.BottomRight);
        Assert.Equal(new Point(4394, 1290), bottomRight);
        Assert.True(Right.WorkingArea.Contains(new Rectangle(bottomRight, new Size(690, 69))));
        Assert.Equal(new Point(2596, 31), OverlayMonitor.ComputeForScreen(Right, new Size(690, 69), 144, OverlayPosition.TopLeft));
    }

    [Fact]
    public void IsUsableRect_HandlesZeroAndNegativeOriginRectangles()
    {
        Assert.True(OverlayMonitor.IsUsableRect(new Rectangle(2560, -5, 2560, 1440)));
        Assert.True(OverlayMonitor.IsUsableRect(new Rectangle(-1920, -200, 1920, 1080)));
        Assert.False(OverlayMonitor.IsUsableRect(Rectangle.Empty));
        Assert.False(OverlayMonitor.IsUsableRect(new Rectangle(3300, 311, 0, 760)));
        Assert.False(OverlayMonitor.IsUsableRect(new Rectangle(3300, 311, 1080, 0)));
        Assert.False(OverlayMonitor.IsUsableRect(new Rectangle(3300, 311, -10, 760)));
    }

    [Fact]
    public void EndToEndPlacement_UsesTheChosenScreenForTheDefaultBottomRightCorner()
    {
        // Mimics what the bubbles do: ActiveScreen -> its WorkingArea -> Compute(size, PixelScale, BottomRight).
        foreach (var (screens, foreground, cursor, fallback, expectedScreen, expectedPoint) in new[]
        {
            (Dual(), (Rectangle?)RightWindow, (Point?)new Point(100, 100), (Rectangle?)RightWindow, Right, new Point(4636, 1325)),
            (Dual(), (Rectangle?)LeftWindow, (Point?)new Point(3000, 300), (Rectangle?)RightWindow, Left, new Point(2076, 1330)),
            (Dual(), (Rectangle?)null, (Point?)new Point(3000, 500), (Rectangle?)LeftWindow, Right, new Point(4636, 1325)),
            (Dual(), (Rectangle?)null, (Point?)null, (Rectangle?)LeftWindow, Left, new Point(2076, 1330)),
        })
        {
            var screen = OverlayMonitor.Choose(screens, foreground, cursor, fallback);
            Assert.Equal(expectedScreen, screen);
            Assert.Equal(expectedPoint, OverlayPosition.Compute(screen.WorkingArea, BubbleSize, 1f, OverlayPosition.BottomRight));
        }
    }

    // ----- 0.26.0 live rule: main app window's monitor first, then foreground → cursor → primary -----

    [Fact]
    public void ChoosePreferred_VisibleMainWindowOnRight_WinsOverForegroundOnLeft()
    {
        // Live probe finding: a full-screen Chrome window on the LEFT primary can hold the OS foreground while the
        // main app window (and cursor) are on the RIGHT; the bubble belongs with the app window the user opened.
        var chromeLeft = new Rectangle(-8, -8, 2576, 1408);
        Assert.Equal(Right, OverlayMonitor.ChoosePreferred(Dual(), RightWindow, chromeLeft, new Point(3000, 300)));
        Assert.Equal(Right, OverlayMonitor.ChoosePreferred(Dual(), RightWindow, LeftWindow, new Point(300, 300)));
    }

    [Fact]
    public void ChoosePreferred_NoVisibleMainWindow_UsesForegroundThenCursor()
    {
        Assert.Equal(Left, OverlayMonitor.ChoosePreferred(Dual(), null, LeftWindow, new Point(3000, 300)));
        Assert.Equal(Right, OverlayMonitor.ChoosePreferred(Dual(), null, null, new Point(3000, 300)));
        Assert.Equal(Left, OverlayMonitor.ChoosePreferred(Dual(), null, null, new Point(300, 300)));
    }

    [Fact]
    public void ChoosePreferred_InvalidMainWindowOrSingleMonitor_FallsBackSafely()
    {
        var zero = new Rectangle(0, 0, 0, 0);
        var offScreen = new Rectangle(-9000, 100, 500, 500);
        Assert.Equal(Left, OverlayMonitor.ChoosePreferred(Dual(), zero, LeftWindow, new Point(3000, 300)));
        Assert.Equal(Left, OverlayMonitor.ChoosePreferred(Dual(), offScreen, LeftWindow, new Point(3000, 300)));
        Assert.Equal(Left, OverlayMonitor.ChoosePreferred(new[] { Left }, RightWindow, null, null));
        Assert.Equal(OverlayMonitor.ChoosePreferred(null, RightWindow, LeftWindow, null).Bounds, OverlayMonitor.ChoosePreferred(Array.Empty<OverlayScreen>(), null, null, null).Bounds);
    }

    // ----- light runtime smoke tests for the Win32 wrappers (never assert which monitor is active) -----

    [Fact]
    public void ActiveScreen_AlwaysReturnsAUsableWorkingArea()
    {
        var screen = OverlayMonitor.ActiveScreen();

        Assert.True(OverlayMonitor.IsUsableRect(screen.Bounds));
        Assert.True(OverlayMonitor.IsUsableRect(screen.WorkingArea));
        Assert.True(screen.WorkingArea.Width <= screen.Bounds.Width);
        Assert.True(screen.WorkingArea.Height <= screen.Bounds.Height);
    }

    [Fact]
    public void WindowRectHelpers_HandleNullHandlesSafely()
    {
        Assert.Null(OverlayMonitor.TryWindowRect(IntPtr.Zero));
        Assert.Null(OverlayMonitor.GetWindowClassName(IntPtr.Zero));

        // Whatever happens to be foreground while the tests run, the selector only ever returns a usable rectangle.
        var foreground = OverlayMonitor.TryForegroundWindowRect();
        if (foreground is { } rect) Assert.True(OverlayMonitor.IsUsableRect(rect));
    }

    [Fact]
    public void ReassertTopMost_AndShowNoActivate_IgnoreNullHandles()
    {
        OverlayMonitor.ReassertTopMost(IntPtr.Zero);
        OverlayMonitor.ShowNoActivate(IntPtr.Zero);
    }
}

