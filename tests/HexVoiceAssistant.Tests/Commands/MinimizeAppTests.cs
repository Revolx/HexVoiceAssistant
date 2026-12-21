using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class MinimizeAppTests
{
    private static VoiceAction Parse(string? transcript) => VoiceCommandParser.Parse(transcript, TestSupport.Catalog);

    private static RunningAppWindow Window(string display, string process, string? title = null, long hwnd = 100, int pid = 1000,
        string? className = null, bool visible = true, int width = 800, int height = 600) =>
        new(display, process, title ?? display + " - Window", null, hwnd, pid, display, display, className, visible, width, height);

    // ----- parser: named minimize/hide vs existing built-ins -----

    [Theory]
    [InlineData("minimize Discord", "discord", "Discord")]
    [InlineData("minimise Discord", "discord", "Discord")]
    [InlineData("hide Discord", "discord", "Discord")]
    [InlineData("Minimize Discord.", "discord", "Discord")]
    [InlineData("minimise Chrome", "chrome", "Chrome")]
    [InlineData("hide Chrome", "chrome", "Chrome")]
    [InlineData("minimize google chrome", "google chrome", "Chrome")]
    [InlineData("Hey Computer, minimize Discord please", "discord", "Discord")]
    [InlineData("Can you hide Calculator?", "calculator", "Calculator")]
    public void Parse_MappedAppMinimize_ReturnsMinimizeApplicationWithCatalogApp(string transcript, string target, string appName)
    {
        var action = Parse(transcript);
        Assert.Equal(VoiceActionKind.MinimizeApplication, action.Kind);
        Assert.Equal(target, action.Target);
        Assert.Equal(appName, action.App?.Name);
    }

    [Theory]
    [InlineData("minimize Spotify", "spotify")]
    [InlineData("minimise Spotify", "spotify")]
    [InlineData("hide Notepad", "notepad")]
    [InlineData("minimize Fake Note", "fake note")]
    [InlineData("hide Discord", "discord")]
    public void Parse_UnmappedOrMappedMinimize_AlwaysCarriesTarget(string transcript, string target)
    {
        var action = Parse(transcript);
        Assert.Equal(VoiceActionKind.MinimizeApplication, action.Kind);
        Assert.Equal(target, action.Target);
    }

    [Theory]
    [InlineData("minimize all")]
    [InlineData("minimize all windows")]
    [InlineData("minimize all apps")]
    [InlineData("minimise all the apps")]
    [InlineData("minimize everything")]
    [InlineData("minimise everything")]
    [InlineData("Can you minimize all apps please?")]
    public void Parse_MinimizeAll_StillMeansMinimizeAll(string transcript)
    {
        var action = Parse(transcript);
        Assert.Equal(VoiceActionKind.MinimizeAll, action.Kind);
        Assert.Null(action.Target);
        Assert.Null(action.App);
    }

    [Theory]
    [InlineData("minimize this window")]
    [InlineData("minimise current window")]
    [InlineData("minimize active window")]
    [InlineData("hide this window")]
    [InlineData("hide current window")]
    [InlineData("hide active window")]
    [InlineData("Can you minimize this window please?")]
    [InlineData("Hey Computer, hide active window.")]
    public void Parse_MinimizeActiveWindow_StillMeansActiveWindow(string transcript)
    {
        var action = Parse(transcript);
        Assert.Equal(VoiceActionKind.MinimizeActiveWindow, action.Kind);
        Assert.Null(action.Target);
        Assert.Null(action.App);
    }

    [Theory]
    [InlineData("hide all windows", VoiceActionKind.ShowDesktop)]
    [InlineData("close Discord", VoiceActionKind.CloseApplication)]
    [InlineData("open Discord", VoiceActionKind.OpenApplication)]
    [InlineData("lock pc", VoiceActionKind.LockComputer)]
    [InlineData("show desktop", VoiceActionKind.ShowDesktop)]
    public void Parse_ExistingBuiltIns_KeepTheirKinds(string transcript, VoiceActionKind expected) =>
        Assert.Equal(expected, Parse(transcript).Kind);

    [Theory]
    [InlineData("minimize")]
    [InlineData("minimise")]
    [InlineData("hide")]
    [InlineData("minimize ")]
    public void Parse_BareMinimizeOrHide_IsNotAnAppAction(string transcript)
    {
        var action = Parse(transcript);
        Assert.Equal(VoiceActionKind.Unmatched, action.Kind);
        Assert.Null(action.Target);
    }

    [Fact]
    public void GetFallbackOpenTarget_DoesNotTreatMinimizeHideAsOpen()
    {
        Assert.Null(VoiceCommandParser.GetFallbackOpenTarget("minimize Discord"));
        Assert.Null(VoiceCommandParser.GetFallbackOpenTarget("hide Spotify"));
        Assert.Null(VoiceCommandParser.GetFallbackOpenTarget("hide this window"));
        Assert.Equal("discord", VoiceCommandParser.GetFallbackOpenTarget("open Discord"));
    }

    // ----- catalog: resolve + minimize via injected window op -----

    [Fact]
    public void MinimizeForRequests_Match_MinimizesBestWindowAndReportsDisplay()
    {
        var windows = new[]
        {
            Window("Calculator", "CalculatorApp", "Calculator", hwnd: 5, pid: 500),
            Window("Spotify", "Spotify", "Spotify Free", hwnd: 10, pid: 1001),
        };
        var minimized = new List<long>();
        var result = RunningAppCatalog.MinimizeForRequests(windows, new[] { "spotify" }, hwnd => { minimized.Add(hwnd); return true; });

        Assert.Equal(RunningAppCatalog.RunningAppMinimizeOutcome.Minimized, result.Outcome);
        Assert.Equal("Spotify", result.App!.DisplayName);
        Assert.Equal(10, result.BestWindow!.Hwnd);
        Assert.Equal(new[] { 10L }, minimized);
        Assert.Contains("hwnd=10", result.Detail);
    }

    [Fact]
    public void MinimizeForRequests_MappedNameAliasAndProcessNames_ResolveRunningWindow()
    {
        var windows = new[] { Window("Spotify", "Spotify", "Spotify", hwnd: 11, pid: 1002) };
        var minimized = new List<long>();

        // Request "my music" is not a match, but the mapped app name is.
        var byMappedName = RunningAppCatalog.MinimizeForRequests(windows, new[] { "my music", "Spotify" }, hwnd => { minimized.Add(hwnd); return true; });
        Assert.Equal(RunningAppCatalog.RunningAppMinimizeOutcome.Minimized, byMappedName.Outcome);
        Assert.Equal(new[] { 11L }, minimized);

        // Process-name candidate ("Spotify") resolves a differently titled/displayed window.
        var processWindow = new[] { Window("Music Player", "Spotify", "Now Playing", hwnd: 12, pid: 1003) };
        var byProcess = RunningAppCatalog.MinimizeForRequests(processWindow, new[] { "music", "Spotify" }, _ => true);
        Assert.Equal(RunningAppCatalog.RunningAppMinimizeOutcome.Minimized, byProcess.Outcome);
        Assert.Equal(12, byProcess.BestWindow!.Hwnd);
    }

    [Fact]
    public void MinimizeForRequests_UsesTheBestWindowForTheRequest()
    {
        var windows = new[]
        {
            Window("Notes", "notes", "Budget - Notes", hwnd: 21, pid: 2001, width: 1200, height: 900),
            Window("Notes", "notes", "Meeting notes - Notes", hwnd: 22, pid: 2001, width: 600, height: 400),
        };
        var minimized = new List<long>();
        var result = RunningAppCatalog.MinimizeForRequests(windows, new[] { "meeting" }, hwnd => { minimized.Add(hwnd); return true; });
        Assert.Equal(RunningAppCatalog.RunningAppMinimizeOutcome.Minimized, result.Outcome);
        Assert.Equal(22, result.BestWindow!.Hwnd);
        Assert.Equal(new[] { 22L }, minimized);
    }

    [Fact]
    public void MinimizeForRequests_AmbiguousTie_DoesNotAct()
    {
        var windows = new[]
        {
            Window("Brave Beta", "BraveBeta", "Brave Beta", hwnd: 31, pid: 3001),
            Window("Brave Nightly", "BraveNightly", "Brave Nightly", hwnd: 32, pid: 3002),
        };
        var minimized = new List<long>();
        var result = RunningAppCatalog.MinimizeForRequests(windows, new[] { "brave" }, hwnd => { minimized.Add(hwnd); return true; });
        Assert.Equal(RunningAppCatalog.RunningAppMinimizeOutcome.Ambiguous, result.Outcome);
        Assert.Empty(minimized);
        Assert.Equal(2, result.Candidates!.Count);
        Assert.Equal(new[] { "Brave Beta", "Brave Nightly" }, result.Candidates.OrderBy(c => c).ToArray());
    }

    [Fact]
    public void MinimizeForRequests_NotRunning_DoesNotAct()
    {
        var windows = new[] { Window("Calculator", "CalculatorApp", "Calculator", hwnd: 41, pid: 4001) };
        var minimized = new List<long>();
        var result = RunningAppCatalog.MinimizeForRequests(windows, new[] { "spotify" }, hwnd => { minimized.Add(hwnd); return true; });
        Assert.Equal(RunningAppCatalog.RunningAppMinimizeOutcome.NotRunning, result.Outcome);
        Assert.Empty(minimized);
        Assert.Null(result.App);

        var empty = RunningAppCatalog.MinimizeForRequests(Array.Empty<RunningAppWindow>(), new[] { "spotify" }, _ => { minimized.Add(999); return true; });
        Assert.Equal(RunningAppCatalog.RunningAppMinimizeOutcome.NotRunning, empty.Outcome);
        Assert.Empty(minimized);
    }

    [Fact]
    public void MinimizeForRequests_ExcludesShellSystemOwnAppAndUnusableWindows()
    {
        var windows = new[]
        {
            Window("File Explorer", "explorer", "Downloads", hwnd: 51, pid: 5001, className: "CabinetWClass"),
            Window("Settings", "ApplicationFrameHost", "Settings", hwnd: 52, pid: 5002, className: "ApplicationFrameWindow"),
            Window("Program Manager", "explorer", "Program Manager", hwnd: 53, pid: 5003, className: "Progman"),
            Window("Search", "SearchHost", "Search", hwnd: 54, pid: 5004, className: "Windows.UI.Core.CoreWindow"),
            Window("Hex Voice Assistant", "HexVoiceAssistant", "Hex Voice Assistant", hwnd: 55, pid: 5005),
            Window("Hidden App", "hiddenapp", "Hidden App", hwnd: 56, pid: 5006, visible: false),
            Window("Zero Size", "zerosize", "Zero Size", hwnd: 57, pid: 5007, width: 0, height: 0),
            Window("Spotify", "Spotify", "Spotify", hwnd: 58, pid: 5008),
        };
        var minimized = new List<long>();
        foreach (var excluded in new[] { "explorer", "settings", "program manager", "search", "hex voice assistant", "hidden app", "zero size" })
        {
            var result = RunningAppCatalog.MinimizeForRequests(windows, new[] { excluded }, hwnd => { minimized.Add(hwnd); return true; });
            Assert.Equal(RunningAppCatalog.RunningAppMinimizeOutcome.NotRunning, result.Outcome);
        }
        Assert.Empty(minimized);

        var spotify = RunningAppCatalog.MinimizeForRequests(windows, new[] { "spotify" }, hwnd => { minimized.Add(hwnd); return true; });
        Assert.Equal(RunningAppCatalog.RunningAppMinimizeOutcome.Minimized, spotify.Outcome);
        Assert.Equal(new[] { 58L }, minimized);
    }

    [Fact]
    public void MinimizeForRequests_WindowOpFailure_IsReportedAsFailed()
    {
        var windows = new[] { Window("Spotify", "Spotify", "Spotify", hwnd: 61, pid: 6001) };
        var result = RunningAppCatalog.MinimizeForRequests(windows, new[] { "spotify" }, _ => false);
        Assert.Equal(RunningAppCatalog.RunningAppMinimizeOutcome.Failed, result.Outcome);
        Assert.Equal("Spotify", result.App!.DisplayName);
        Assert.NotNull(result.Detail);
    }

    [Fact]
    public void TryMinimize_CallsInjectedWindowOpOnlyForAnActionableMatch()
    {
        var windows = new[] { Window("Spotify", "Spotify", "Spotify", hwnd: 71, pid: 7001) };
        var match = RunningAppCatalog.Find(windows, "spotify");
        long called = 0;
        Assert.True(RunningAppCatalog.TryMinimize(match, hwnd => { called = hwnd; return true; }));
        Assert.Equal(71, called);

        called = 0;
        Assert.False(RunningAppCatalog.TryMinimize(RunningAppMatch.NoMatch, hwnd => { called = hwnd; return true; }));
        Assert.Equal(0, called);
        var ambiguous = RunningAppCatalog.Find(new[]
        {
            Window("Brave Beta", "BraveBeta", "Brave Beta", hwnd: 72, pid: 7002),
            Window("Brave Nightly", "BraveNightly", "Brave Nightly", hwnd: 73, pid: 7003),
        }, "brave");
        Assert.False(RunningAppCatalog.TryMinimize(ambiguous, hwnd => { called = hwnd; return true; }));
        Assert.Equal(0, called);
    }

    [Fact]
    public void MinimizeWindow_InvalidHandles_FailWithoutTouchingAWindow()
    {
        Assert.False(RunningAppCatalog.MinimizeWindow(0));
        Assert.False(RunningAppCatalog.MinimizeWindow(0x7FFFFFF0));
    }
}
