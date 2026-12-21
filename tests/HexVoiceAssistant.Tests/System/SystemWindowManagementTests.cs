using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SystemWindowManagementTests
{
    internal sealed class FakeWindow
    {
        public long Hwnd;
        public WindowBounds Bounds = new(100, 100, 800, 600);
        public bool Visible = true;
        public bool Iconic;
        public bool Zoomed;
        public bool Topmost;
        public string ClassName = "FakeClass";
        public string Title = "Fake Window";
        public uint Pid = 1234;
    }

    internal sealed class FakePlatform : IWindowPlatform
    {
        public readonly Dictionary<long, FakeWindow> Windows = new();
        public long Foreground;
        public List<MonitorInfo> Monitors = new()
        {
            new MonitorInfo(0, 0, 1920, 1040, true),
            new MonitorInfo(1920, 0, 1280, 960, false),
        };
        public readonly List<string> Calls = new();
        public Func<WindowBounds, WindowBounds>? AdjustBounds;
        public bool MaximizeWorks = true;

        public long GetForegroundWindow() => Foreground;
        public bool IsWindow(long hwnd) => Windows.ContainsKey(hwnd);
        public bool IsWindowVisible(long hwnd) => Windows.TryGetValue(hwnd, out var w) && w.Visible;
        public bool IsIconic(long hwnd) => Windows.TryGetValue(hwnd, out var w) && w.Iconic;
        public bool IsZoomed(long hwnd) => Windows.TryGetValue(hwnd, out var w) && w.Zoomed;
        public WindowBounds GetWindowRect(long hwnd) => Windows[hwnd].Bounds;
        public string GetClassName(long hwnd) => Windows[hwnd].ClassName;
        public string GetWindowTitle(long hwnd) => Windows[hwnd].Title;
        public uint GetWindowProcessId(long hwnd) => Windows[hwnd].Pid;
        public string? GetProcessName(uint pid) => "fake";
        public IReadOnlyList<MonitorInfo> GetMonitors() => Monitors;

        public bool ShowWindow(long hwnd, int command)
        {
            Calls.Add("show:" + hwnd + ":" + command);
            if (!Windows.TryGetValue(hwnd, out var w)) return false;
            if (command == NativeMethods.SwMaximize)
            {
                if (MaximizeWorks) { w.Zoomed = true; w.Iconic = false; }
            }
            else if (command == NativeMethods.SwRestore) { w.Zoomed = false; w.Iconic = false; }
            else if (command == NativeMethods.SwMinimize) { w.Iconic = true; w.Zoomed = false; }
            return true;
        }

        public bool SetWindowPos(long hwnd, WindowBounds bounds)
        {
            Calls.Add("setpos:" + hwnd + ":" + bounds.Left + "," + bounds.Top + "," + bounds.Width + "," + bounds.Height);
            if (!Windows.TryGetValue(hwnd, out var w)) return false;
            w.Bounds = AdjustBounds is null ? bounds : AdjustBounds(bounds);
            return true;
        }

        public bool SetForegroundWindow(long hwnd) { Calls.Add("foreground:" + hwnd); return true; }
        public bool BringWindowToTop(long hwnd) { Calls.Add("top:" + hwnd); return true; }
        public bool TopmostWorks = true;
        public bool IsTopmost(long hwnd) => Windows.TryGetValue(hwnd, out var w) && w.Topmost;
        public bool SetTopmost(long hwnd, bool topmost)
        {
            Calls.Add("topmost:" + hwnd + ":" + topmost);
            if (!Windows.TryGetValue(hwnd, out var w)) return false;
            if (TopmostWorks) w.Topmost = topmost;
            return true;
        }

        public FakeWindow Add(long hwnd, WindowBounds? bounds = null, bool zoomed = false, bool iconic = false)
        {
            var w = new FakeWindow { Hwnd = hwnd, Bounds = bounds ?? new WindowBounds(100, 100, 800, 600), Zoomed = zoomed, Iconic = iconic };
            Windows[hwnd] = w;
            return w;
        }
    }

    // ----- geometry -----

    [Fact]
    public void SnapRect_UsesExactWorkingAreaHalves_IncludingOddWidths()
    {
        var even = new MonitorInfo(0, 0, 1920, 1040, true);
        Assert.Equal(new WindowBounds(0, 0, 960, 1040), WindowLayoutMath.SnapRect(even, left: true));
        Assert.Equal(new WindowBounds(960, 0, 960, 1040), WindowLayoutMath.SnapRect(even, left: false));

        var odd = new MonitorInfo(100, 50, 1001, 700, false);
        Assert.Equal(new WindowBounds(100, 50, 500, 700), WindowLayoutMath.SnapRect(odd, left: true));
        Assert.Equal(new WindowBounds(600, 50, 501, 700), WindowLayoutMath.SnapRect(odd, left: false));
    }

    [Theory]
    [InlineData(0, 2, 1, 1)]
    [InlineData(1, 2, 1, 0)]   // wraps next
    [InlineData(0, 2, -1, 1)]  // wraps previous
    [InlineData(1, 2, -1, 0)]
    [InlineData(0, 1, 1, 0)]   // single monitor wraps to itself
    [InlineData(0, 0, 1, -1)]
    [InlineData(2, 3, 1, 0)]
    [InlineData(0, 3, -1, 2)]
    public void NextPreviousMonitorIndex_Wraps(int current, int count, int direction, int expected) =>
        Assert.Equal(expected, WindowLayoutMath.NextMonitorIndex(current, count, direction));

    [Fact]
    public void CenteredClamped_ClampsOversizeAndCentresNormalWindow()
    {
        var target = new MonitorInfo(1920, 0, 1280, 960, false);
        Assert.Equal(new WindowBounds(1920, 0, 1280, 960), WindowLayoutMath.CenteredClamped(new WindowBounds(100, 100, 3000, 2000), target));
        Assert.Equal(new WindowBounds(2160, 180, 800, 600), WindowLayoutMath.CenteredClamped(new WindowBounds(100, 100, 800, 600), target));
        Assert.Equal(new WindowBounds(1920, 30, 1280, 900), WindowLayoutMath.CenteredClamped(new WindowBounds(100, 100, 1600, 900), target));

        // Small target: clamp down and stay at its origin.
        var small = new MonitorInfo(50, 60, 400, 300, false);
        Assert.Equal(new WindowBounds(50, 60, 400, 300), WindowLayoutMath.CenteredClamped(new WindowBounds(0, 0, 1000, 1000), small));
    }

    [Fact]
    public void MonitorIndexForRect_UsesLargestIntersectionThenNearestCentre()
    {
        var monitors = new List<MonitorInfo> { new(0, 0, 1920, 1040, true), new(1920, 0, 1280, 960, false) };
        Assert.Equal(0, WindowLayoutMath.MonitorIndexForRect(monitors, new WindowBounds(1500, 100, 800, 600))); // 420 wide overlap on primary
        Assert.Equal(1, WindowLayoutMath.MonitorIndexForRect(monitors, new WindowBounds(2000, 100, 400, 400)));
        Assert.Equal(1, WindowLayoutMath.MonitorIndexForRect(monitors, new WindowBounds(5000, 5000, 200, 200))); // offscreen: nearest centre
        Assert.Equal(0, WindowLayoutMath.MonitorIndexForRect(monitors, new WindowBounds(0, 0, 1920, 1040)));
        Assert.Equal(-1, WindowLayoutMath.MonitorIndexForRect(Array.Empty<MonitorInfo>(), new WindowBounds(0, 0, 10, 10)));
    }

    [Fact]
    public void CenterInside_And_BoundsMatch_ValidatePlacement()
    {
        var monitor = new MonitorInfo(1920, 0, 1280, 960, false);
        Assert.True(WindowLayoutMath.CenterInside(new WindowBounds(1920, 0, 1280, 960), monitor));
        Assert.False(WindowLayoutMath.CenterInside(new WindowBounds(0, 0, 800, 600), monitor));
        Assert.True(WindowLayoutMath.BoundsMatch(new WindowBounds(100, 100, 960, 1040), new WindowBounds(101, 99, 960, 1041)));
        Assert.False(WindowLayoutMath.BoundsMatch(new WindowBounds(100, 100, 960, 1040), new WindowBounds(110, 100, 960, 1040)));
    }

    // ----- SystemWindowManager with fake platform -----

    [Fact]
    public void MaximizeNamed_ShowsMaximized_AndVerifiesIsZoomed()
    {
        var platform = new FakePlatform();
        platform.Add(10);
        var manager = new SystemWindowManager(platform);
        var result = manager.MaximizeNamed(10, "Fake Window");
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Success, result.Outcome);
        Assert.True(platform.Windows[10].Zoomed);
        Assert.Contains("show:10:3", platform.Calls);
        Assert.Equal("Fake Window", result.DisplayName);
    }

    [Fact]
    public void MaximizeNamed_FailureIsReportedWithoutClaimingSuccess()
    {
        var platform = new FakePlatform { MaximizeWorks = false };
        platform.Add(11);
        var manager = new SystemWindowManager(platform);
        var result = manager.MaximizeNamed(11, "Fake Window");
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Failed, result.Outcome);
        Assert.Contains("did not maximize", result.Detail);
    }

    [Fact]
    public void RestoreNamed_UnmaximizesAndBringsToFront()
    {
        var platform = new FakePlatform();
        platform.Add(12, zoomed: true);
        var manager = new SystemWindowManager(platform);
        var result = manager.RestoreNamed(12, "Fake Window");
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Success, result.Outcome);
        Assert.False(platform.Windows[12].Zoomed);
        Assert.Contains("show:12:9", platform.Calls);
        Assert.Contains("top:12", platform.Calls);
        Assert.Contains("foreground:12", platform.Calls);
    }

    [Fact]
    public void SnapNamed_FromMaximized_RestoresThenSetsExactWorkAreaHalf()
    {
        var platform = new FakePlatform();
        platform.Add(13, zoomed: true);
        var manager = new SystemWindowManager(platform);

        var left = manager.SnapNamed(13, "Fake Window", left: true);
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Success, left.Outcome);
        Assert.Equal(new WindowBounds(0, 0, 960, 1040), platform.Windows[13].Bounds);
        Assert.False(platform.Windows[13].Zoomed);
        Assert.Contains("show:13:9", platform.Calls);
        Assert.Contains("setpos:13:0,0,960,1040", platform.Calls);

        var right = manager.SnapNamed(13, "Fake Window", left: false);
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Success, right.Outcome);
        Assert.Equal(new WindowBounds(960, 0, 960, 1040), platform.Windows[13].Bounds);
    }

    [Fact]
    public void SnapNamed_WhenWindowsDoesNotHonorTheBounds_ReportsFailure()
    {
        var platform = new FakePlatform { AdjustBounds = _ => new WindowBounds(0, 0, 100, 100) };
        platform.Add(14);
        var manager = new SystemWindowManager(platform);
        var result = manager.SnapNamed(14, "Fake Window", left: true);
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Failed, result.Outcome);
        Assert.Contains("did not land", result.Detail);
    }

    [Fact]
    public void MoveNamed_NextWrapsAndCentresClampedSizeOnTargetMonitor()
    {
        var platform = new FakePlatform();
        platform.Add(15, new WindowBounds(100, 100, 1600, 900));
        var manager = new SystemWindowManager(platform);

        var next = manager.MoveNamed(15, "Fake Window", null, 1);
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Success, next.Outcome);
        Assert.Equal(2, next.MonitorNumber);
        Assert.Equal(2, next.MonitorCount);
        Assert.Equal(new WindowBounds(1920, 30, 1280, 900), platform.Windows[15].Bounds);

        var nextAgain = manager.MoveNamed(15, "Fake Window", null, 1); // second monitor -> wraps to primary
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Success, nextAgain.Outcome);
        Assert.Equal(1, nextAgain.MonitorNumber);
        Assert.Equal(new WindowBounds(320, 70, 1280, 900), platform.Windows[15].Bounds);

        var previous = manager.MoveNamed(15, "Fake Window", null, -1); // primary -> wraps to second
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Success, previous.Outcome);
        Assert.Equal(2, previous.MonitorNumber);
    }

    [Fact]
    public void MoveNamed_MonitorNumber_IsOneBased_AndInvalidNumberDoesNotAct()
    {
        var platform = new FakePlatform();
        platform.Add(16);
        var manager = new SystemWindowManager(platform);
        var second = manager.MoveNamed(16, "Fake Window", 2, 1);
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Success, second.Outcome);
        Assert.Equal(2, second.MonitorNumber);
        Assert.Equal(2160, platform.Windows[16].Bounds.Left); // 800-wide window centred on the 1280-wide second monitor

        var callsBefore = platform.Calls.Count;
        var invalid = manager.MoveNamed(16, "Fake Window", 5, 1);
        Assert.Equal(SystemWindowManager.WindowOpOutcome.MonitorNotFound, invalid.Outcome);
        Assert.Contains("no monitor 5", invalid.Detail);
        Assert.Equal(2, invalid.MonitorCount);
        Assert.Equal(callsBefore, platform.Calls.Count); // no SetWindowPos/show for invalid monitor
    }

    [Fact]
    public void MoveNamed_ClampsHugeWindowToTargetWorkArea()
    {
        var platform = new FakePlatform();
        platform.Add(17, new WindowBounds(10, 10, 3000, 2000));
        var manager = new SystemWindowManager(platform);
        var result = manager.MoveNamed(17, "Fake Window", 2, 1);
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Success, result.Outcome);
        Assert.Equal(new WindowBounds(1920, 0, 1280, 960), platform.Windows[17].Bounds);
    }

    [Fact]
    public void ActiveWindow_NoForeground_OrShellDesktopTaskbar_IsRejected()
    {
        var platform = new FakePlatform();
        var manager = new SystemWindowManager(platform);
        var none = manager.MaximizeActive();
        Assert.Equal(SystemWindowManager.WindowOpOutcome.NoTarget, none.Outcome);

        platform.Add(20);
        platform.Windows[20].ClassName = "Shell_TrayWnd";
        platform.Windows[20].Title = "Taskbar";
        platform.Foreground = 20;
        var taskbar = manager.MaximizeActive();
        Assert.Equal(SystemWindowManager.WindowOpOutcome.ShellTarget, taskbar.Outcome);
        Assert.False(platform.Windows[20].Zoomed);

        platform.Add(21);
        platform.Windows[21].ClassName = "Progman";
        platform.Windows[21].Title = "Program Manager";
        platform.Foreground = 21;
        Assert.Equal(SystemWindowManager.WindowOpOutcome.ShellTarget, manager.MaximizeActive().Outcome);
    }

    [Fact]
    public void ActiveWindow_AllowsOwnWindowAndNormalForegroundApp()
    {
        var platform = new FakePlatform();
        platform.Add(30);
        platform.Windows[30].ClassName = "WindowsForms10.Window.8.app";
        platform.Windows[30].Title = "Hex Voice Assistant";
        platform.Foreground = 30;
        var manager = new SystemWindowManager(platform);
        var own = manager.MaximizeActive();
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Success, own.Outcome);
        Assert.True(platform.Windows[30].Zoomed);

        platform.Add(31);
        platform.Windows[31].ClassName = "Notepad";
        platform.Windows[31].Title = "Untitled - Notepad";
        platform.Foreground = 31;
        var app = manager.SnapActive(left: true);
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Success, app.Outcome);
        Assert.Equal("Untitled - Notepad", app.DisplayName);
        Assert.Equal(new WindowBounds(0, 0, 960, 1040), platform.Windows[31].Bounds);
    }

    [Fact]
    public void MissingWindow_FailsGracefully()
    {
        var platform = new FakePlatform();
        var manager = new SystemWindowManager(platform);
        var result = manager.RestoreNamed(999, "Gone App");
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Failed, result.Outcome);
        Assert.Contains("no longer open", result.Detail);
    }

    // ----- 0.30: center + always-on-top -----

    [Fact]
    public void CenterNamed_CentresOnCurrentMonitorWorkingArea_KeepingSize()
    {
        var platform = new FakePlatform();
        platform.Add(40, new WindowBounds(100, 100, 800, 600));
        var manager = new SystemWindowManager(platform);
        var result = manager.CenterNamed(40, "Fake Window");
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Success, result.Outcome);
        Assert.Equal(new WindowBounds(560, 220, 800, 600), platform.Windows[40].Bounds); // (1920-800)/2, (1040-600)/2
        Assert.Contains("setpos:40:560,220,800,600", platform.Calls);
    }

    [Fact]
    public void CenterNamed_RestoresMaximizedFirst_ThenCentresNormalSize()
    {
        var platform = new FakePlatform();
        platform.Add(41, new WindowBounds(100, 100, 800, 600), zoomed: true);
        var manager = new SystemWindowManager(platform);
        var result = manager.CenterNamed(41, "Fake Window");
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Success, result.Outcome);
        Assert.False(platform.Windows[41].Zoomed);
        Assert.Contains("show:41:9", platform.Calls);
        Assert.Equal(new WindowBounds(560, 220, 800, 600), platform.Windows[41].Bounds);
    }

    [Fact]
    public void CenterNamed_ClampsOversizeWindowToWorkingArea()
    {
        var platform = new FakePlatform();
        platform.Add(42, new WindowBounds(0, 0, 3000, 2000));
        var manager = new SystemWindowManager(platform);
        var result = manager.CenterNamed(42, "Fake Window");
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Success, result.Outcome);
        Assert.Equal(new WindowBounds(0, 0, 1920, 1040), platform.Windows[42].Bounds);
    }

    [Fact]
    public void CenterNamed_WhenBoundsAreNotHonored_ReportsFailure()
    {
        var platform = new FakePlatform { AdjustBounds = _ => new WindowBounds(0, 0, 100, 100) };
        platform.Add(43, new WindowBounds(100, 100, 800, 600));
        var manager = new SystemWindowManager(platform);
        var result = manager.CenterNamed(43, "Fake Window");
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Failed, result.Outcome);
        Assert.Contains("did not centre", result.Detail);
    }

    [Fact]
    public void TopmostNamed_OnThenOff_UsesExtendedStyleAndVerifies()
    {
        var platform = new FakePlatform();
        platform.Add(50);
        var manager = new SystemWindowManager(platform);
        var on = manager.TopmostNamed(50, "Fake Window", on: true);
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Success, on.Outcome);
        Assert.True(platform.Windows[50].Topmost);
        Assert.Contains("topmost:50:True", platform.Calls);

        var again = manager.TopmostNamed(50, "Fake Window", on: true); // already on top: no extra call
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Success, again.Outcome);
        Assert.Equal(1, platform.Calls.Count(c => c == "topmost:50:True"));

        var off = manager.TopmostNamed(50, "Fake Window", on: false);
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Success, off.Outcome);
        Assert.False(platform.Windows[50].Topmost);
        Assert.Contains("topmost:50:False", platform.Calls);
    }

    [Fact]
    public void TopmostActive_AllowsForeground_RejectsShell()
    {
        var platform = new FakePlatform();
        platform.Add(51, new WindowBounds(100, 100, 800, 600));
        platform.Foreground = 51;
        var manager = new SystemWindowManager(platform);
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Success, manager.TopmostActive(true).Outcome);
        Assert.True(platform.Windows[51].Topmost);

        platform.Add(52);
        platform.Windows[52].ClassName = "Shell_TrayWnd";
        platform.Windows[52].Title = "Taskbar";
        platform.Foreground = 52;
        Assert.Equal(SystemWindowManager.WindowOpOutcome.ShellTarget, manager.TopmostActive(false).Outcome);
    }

    [Fact]
    public void TopmostNamed_WhenWindowsDoesNotHonorIt_ReportsFailure()
    {
        var platform = new FakePlatform { TopmostWorks = false };
        platform.Add(53);
        var manager = new SystemWindowManager(platform);
        var result = manager.TopmostNamed(53, "Fake Window", on: true);
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Failed, result.Outcome);
        Assert.Contains("did not stay on top", result.Detail);
    }

    [Fact]
    public void CenterActive_UsesForegroundWindow()
    {
        var platform = new FakePlatform();
        platform.Add(60, new WindowBounds(10, 20, 800, 600));
        platform.Foreground = 60;
        var manager = new SystemWindowManager(platform);
        var result = manager.CenterActive();
        Assert.Equal(SystemWindowManager.WindowOpOutcome.Success, result.Outcome);
        Assert.Equal(new WindowBounds(560, 220, 800, 600), platform.Windows[60].Bounds);
        Assert.Equal("Fake Window", result.DisplayName);
    }
}
