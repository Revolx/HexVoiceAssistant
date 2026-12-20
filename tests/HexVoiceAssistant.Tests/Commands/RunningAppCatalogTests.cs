using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

[Collection(SettingsStoreCollection.Name)]
public class RunningAppCatalogTests
{
    private static RunningAppWindow Window(
        string display,
        string process,
        string? title = null,
        long hwnd = 100,
        int pid = 1000,
        bool visible = true,
        int width = 800,
        int height = 600,
        string? className = null,
        string? exe = null,
        string? description = null,
        string? product = null) =>
        new(display, process, title ?? display + " - Window", exe, hwnd, pid, description, product, className, visible, width, height);

    private static void WithEnvironment(string name, string? value, Action body)
    {
        var previous = Environment.GetEnvironmentVariable(name);
        try
        {
            Environment.SetEnvironmentVariable(name, value);
            body();
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, previous);
        }
    }

    [Fact]
    public void Find_ExactBeatsPrefix_AndDisplayBeatsTitle()
    {
        var windows = new[]
        {
            Window("Notepad Classic", "notepad-classic", "new 1 - Notepad Classic", hwnd: 20, pid: 2002),
            Window("Notepad", "notepad", "Untitled - Notepad", hwnd: 10, pid: 1001),
        };

        var match = RunningAppCatalog.Find(windows, "notepad");
        Assert.Equal(RunningAppMatchKind.Match, match.Kind);
        Assert.Equal("Notepad", match.App!.DisplayName);
        Assert.Equal(100, match.Score);
        Assert.Equal(10, match.BestWindow!.Hwnd);
    }

    [Fact]
    public void Find_ProcessNamePrefix_AndTitleMatches()
    {
        var roblox = new[] { Window("Roblox", "RobloxPlayerBeta", "Roblox", hwnd: 42, pid: 2104, description: "Roblox Player", product: "Roblox") };
        Assert.Equal(RunningAppMatchKind.Match, RunningAppCatalog.Find(roblox, "robloxplayer").Kind);
        Assert.Equal(RunningAppMatchKind.Match, RunningAppCatalog.Find(roblox, "roblox").Kind);

        // No display/process name match: a whole-word window-title match still resolves the app.
        var notes = new[]
        {
            Window("Text Editor", "editor", "Document1 - Notepad", hwnd: 55, pid: 3001),
            Window("Calculator", "calculator", "Calculator", hwnd: 56, pid: 3002),
        };
        var titleMatch = RunningAppCatalog.Find(notes, "notepad");
        Assert.Equal(RunningAppMatchKind.Match, titleMatch.Kind);
        Assert.Equal("Text Editor", titleMatch.App!.DisplayName);
        Assert.Equal(55, titleMatch.BestWindow!.Hwnd);

        // Exact title still wins over a prefix from another app of a different class? Exact beats prefix generally.
        var exactTitle = RunningAppCatalog.Find(notes, "calculator");
        Assert.Equal(RunningAppMatchKind.Match, exactTitle.Kind);
        Assert.Equal("Calculator", exactTitle.App!.DisplayName);
    }

    [Fact]
    public void Find_BestWindowForTheRequest_IsChosenForFocus()
    {
        var windows = new[]
        {
            Window("Notes", "notes", "Budget - Notes", hwnd: 71, pid: 4001, width: 1200, height: 900),
            Window("Notes", "notes", "Meeting notes - Notes", hwnd: 72, pid: 4001, width: 600, height: 400),
        };
        var match = RunningAppCatalog.Find(windows, "meeting");
        Assert.Equal(RunningAppMatchKind.Match, match.Kind);
        Assert.Equal(72, match.BestWindow!.Hwnd);
        Assert.Equal(new[] { 4001 }, match.App!.ProcessIds);
        Assert.Equal(2, match.App.Windows.Count);
    }

    [Fact]
    public void Find_TieBetweenDistinctApps_IsAmbiguous_AndDoesNotAct()
    {
        var windows = new[]
        {
            Window("Brave Beta", "bravebeta", "Brave Beta", hwnd: 81, pid: 5001),
            Window("Brave Nightly", "bravenightly", "Brave Nightly", hwnd: 82, pid: 5002),
        };
        var match = RunningAppCatalog.Find(windows, "brave");
        Assert.Equal(RunningAppMatchKind.Ambiguous, match.Kind);
        Assert.Null(match.App);
        Assert.Equal(2, match.Candidates!.Count);
        Assert.False(RunningAppCatalog.TryFocus(match, _ => { throw new InvalidOperationException("must not focus an ambiguous match"); }));
    }

    [Fact]
    public void Find_MultipleWindowsOfTheSameProcess_AreOneApp_NotAmbiguous()
    {
        var windows = new[]
        {
            Window("Notepad", "notepad", "First - Notepad", hwnd: 91, pid: 6001),
            Window("Notepad", "notepad", "Second - Notepad", hwnd: 92, pid: 6002),
        };
        var match = RunningAppCatalog.Find(windows, "notepad");
        Assert.Equal(RunningAppMatchKind.Match, match.Kind);
        Assert.Equal(2, match.App!.Windows.Count);
        Assert.Equal(new[] { 6001, 6002 }, match.App.ProcessIds);
    }

    [Fact]
    public void Find_LowScoresAndShortPrefixes_DoNotAct()
    {
        var windows = new[] { Window("Spotify", "spotify", "Spotify Free", hwnd: 101, pid: 7001) };
        Assert.Equal(RunningAppMatchKind.Match, RunningAppCatalog.Find(windows, "spot").Kind); // prefix tier is valid
        Assert.Equal(RunningAppMatchKind.None, RunningAppCatalog.Find(windows, "sp").Kind); // 2-char prefix is too weak
        Assert.Equal(RunningAppMatchKind.None, RunningAppCatalog.Find(windows, "potify").Kind);
        Assert.Equal(RunningAppMatchKind.None, RunningAppCatalog.Find(windows, "the").Kind);
        Assert.Equal(RunningAppMatchKind.None, RunningAppCatalog.Find(windows, "").Kind);
        Assert.Equal(RunningAppMatchKind.None, RunningAppCatalog.Find(windows, "the app").Kind);
        Assert.Equal(RunningAppMatchKind.None, RunningAppCatalog.Find(windows, "unrelated").Kind);
    }

    [Fact]
    public void Find_NormalizesCasePunctuationAndFillerWords()
    {
        var windows = new[] { Window("Visual Studio Code", "Code", "main.cs - Visual Studio Code", hwnd: 111, pid: 8001) };
        Assert.Equal(RunningAppMatchKind.Match, RunningAppCatalog.Find(windows, "VISUAL STUDIO CODE.").Kind);
        Assert.Equal(RunningAppMatchKind.Match, RunningAppCatalog.Find(windows, "the visual studio code app").Kind);
        Assert.Equal("Visual Studio Code", RunningAppCatalog.Find(windows, "visual studio code")!.App!.DisplayName);

        var amp = new[] { Window("Ben & Jerry's", "benjerry", "Ben & Jerry's", hwnd: 112, pid: 8002) };
        Assert.Equal(RunningAppMatchKind.Match, RunningAppCatalog.Find(amp, "ben and jerry").Kind);
        Assert.Equal(RunningAppMatchKind.Match, RunningAppCatalog.Find(amp, "ben & jerry's").Kind);
    }

    [Fact]
    public void Find_ExcludesShellSystemOwnAppInvisibleAndZeroSizeWindows()
    {
        var windows = new[]
        {
            Window("File Explorer", "explorer", "Downloads", hwnd: 121, pid: 9001, className: "CabinetWClass"),
            Window("Settings", "ApplicationFrameHost", "Settings", hwnd: 122, pid: 9002, className: "ApplicationFrameWindow"),
            Window("Program Manager", "explorer", "Program Manager", hwnd: 123, pid: 9003, className: "Progman"),
            Window("Search", "SearchHost", "Search", hwnd: 124, pid: 9004, className: "Windows.UI.Core.CoreWindow"),
            Window("Hex Voice Assistant", "HexVoiceAssistant", "Hex Voice Assistant", hwnd: 125, pid: 9005),
            Window("Hidden App", "hiddenapp", "Hidden App", hwnd: 126, pid: 9006, visible: false),
            Window("Zero Size", "zerosize", "Zero Size", hwnd: 127, pid: 9007, width: 0, height: 0),
            Window("", "notitle", "", hwnd: 128, pid: 9008),
            Window("Spotify", "spotify", "Spotify Free", hwnd: 129, pid: 9009),
        };

        Assert.Equal(RunningAppMatchKind.None, RunningAppCatalog.Find(windows, "explorer").Kind);
        Assert.Equal(RunningAppMatchKind.None, RunningAppCatalog.Find(windows, "settings").Kind);
        Assert.Equal(RunningAppMatchKind.None, RunningAppCatalog.Find(windows, "program manager").Kind);
        Assert.Equal(RunningAppMatchKind.None, RunningAppCatalog.Find(windows, "search").Kind);
        Assert.Equal(RunningAppMatchKind.None, RunningAppCatalog.Find(windows, "hex voice assistant").Kind);
        Assert.Equal(RunningAppMatchKind.None, RunningAppCatalog.Find(windows, "hidden app").Kind);
        Assert.Equal(RunningAppMatchKind.None, RunningAppCatalog.Find(windows, "zero size").Kind);
        Assert.Equal(RunningAppMatchKind.None, RunningAppCatalog.Find(windows, "notitle").Kind);
        Assert.Equal(RunningAppMatchKind.Match, RunningAppCatalog.Find(windows, "spotify").Kind);
    }

    [Fact]
    public void ScoreForTests_OrdersExactAbovePrefixAboveWholeWord()
    {
        Assert.Equal(100, RunningAppCatalog.ScoreForTests("Spotify", "spotify"));
        Assert.Equal(86, RunningAppCatalog.ScoreForTests("Spotify Free", "spotify"));
        Assert.Equal(82, RunningAppCatalog.ScoreForTests("SpotifyFree", "spotify"));
        Assert.Equal(76, RunningAppCatalog.ScoreForTests("My Spotify", "spotify"));
        Assert.Equal(0, RunningAppCatalog.ScoreForTests("Spotif", "spotify"));
        Assert.True(RunningAppCatalog.ScoreForTests("Spotify", "spotify") > RunningAppCatalog.ScoreForTests("Spotify Free", "spotify"));
        Assert.True(RunningAppCatalog.ScoreForTests("Spotify Free", "spotify") > RunningAppCatalog.ScoreForTests("My Spotify", "spotify"));
        Assert.True(RunningAppCatalog.ScoreForTests("My Spotify", "spotify") >= RunningAppCatalog.MinimumScore);
    }

    [Fact]
    public void TryFocus_UsesBestWindowAndInjectedFocus()
    {
        var windows = new[]
        {
            Window("Fake Note", "FakeNote", "Fake Note - Untitled", hwnd: 131, pid: 10001),
            Window("Fake Note", "FakeNote", "Fake Note - Settings", hwnd: 132, pid: 10001, width: 300, height: 200),
        };
        var match = RunningAppCatalog.Find(windows, "fake note");
        long focused = 0;
        Assert.True(RunningAppCatalog.TryFocus(match, hwnd => { focused = hwnd; return true; }));
        Assert.Equal(131, focused);

        Assert.False(RunningAppCatalog.TryFocus(match, _ => false));
        var failedMatch = new RunningAppMatch(RunningAppMatchKind.Match, match.App, match.BestWindow, 100);
        Assert.False(RunningAppCatalog.TryFocus(failedMatch, _ => throw new InvalidOperationException("focus failure must not throw")));
        Assert.False(RunningAppCatalog.TryFocus(RunningAppMatch.NoMatch));
    }

    [Fact]
    public void TryFocus_DryRunSeam_DoesNotCallFocusDelegate()
    {
        var match = RunningAppCatalog.Find(new[] { Window("Fake Note", "FakeNote", "Fake Note", hwnd: 141, pid: 10001) }, "fake note");
        WithEnvironment(RunningAppCatalog.FocusDryRunVariable, "1", () =>
        {
            Assert.True(RunningAppCatalog.TryFocus(match, _ => throw new InvalidOperationException("dry run must not focus a real window")));
        });
    }

    [Fact]
    public void Close_KillsOnlyMatchedPids_WhoseProcessNameStillMatches()
    {
        var windows = new[]
        {
            Window("Fake Note", "FakeNote", "Fake Note", hwnd: 151, pid: 11001),
            Window("Fake Note", "FakeNote", "Fake Note - 2", hwnd: 152, pid: 11002),
            Window("Fake Note", "FakeNote", "Fake Note - 3", hwnd: 153, pid: 11003),
        };
        var app = RunningAppCatalog.Find(windows, "fake note").App!;
        var killed = new List<int>();
        var closed = RunningAppCatalog.Close(
            app,
            pid => { killed.Add(pid); return true; },
            pid => pid switch { 11001 => "FakeNote", 11002 => "OtherApp", _ => null });
        Assert.Equal(1, closed);
        Assert.Equal(new[] { 11001 }, killed);
    }

    [Fact]
    public void Close_NeverClosesShellSystemOrOwnProcess()
    {
        var explorer = new RunningApp("File Explorer", "explorer", null, new[] { Window("File Explorer", "explorer", "Downloads", hwnd: 161, pid: 12001) });
        var killed = new List<int>();
        Assert.Equal(0, RunningAppCatalog.Close(explorer, pid => { killed.Add(pid); return true; }, _ => "explorer"));
        Assert.Empty(killed);

        var own = new RunningApp("Fake Note", "FakeNote", null, new[]
        {
            Window("Fake Note", "FakeNote", "Fake Note", hwnd: 162, pid: Environment.ProcessId),
            Window("Fake Note", "FakeNote", "Fake Note 2", hwnd: 163, pid: 12002),
        });
        Assert.Equal(1, RunningAppCatalog.Close(own, pid => { killed.Add(pid); return true; }, _ => "FakeNote"));
        Assert.Equal(new[] { 12002 }, killed);
        Assert.Equal(0, RunningAppCatalog.Close(null));
    }

    [Fact]
    public void FixtureParser_ReadsAllFields_AndEnumerateUsesFixtureInsteadOfDesktop()
    {
        const string json = """
            [
              {"display":"Fake Note","process":"FakeNote.exe","title":"Fake Note - Untitled","exe":"C:\\Fake\\FakeNote.exe","hwnd":211,"pid":13001,"description":"Fake Note","product":"Fake Note Product","class":"FakeClass","visible":true,"width":1024,"height":768},
              {"display":"Hidden","process":"Hidden","title":"Hidden","hwnd":212,"pid":13002,"visible":false}
            ]
            """;
        WithEnvironment(RunningAppCatalog.RunningAppsFixtureVariable, json, () =>
        {
            var windows = RunningAppCatalog.Enumerate();
            Assert.Equal(2, windows.Count);
            var first = windows[0];
            Assert.Equal("Fake Note", first.DisplayName);
            Assert.Equal("FakeNote.exe", first.ProcessName);
            Assert.Equal("Fake Note - Untitled", first.WindowTitle);
            Assert.Equal(@"C:\Fake\FakeNote.exe", first.ExecutablePath);
            Assert.Equal(211, first.Hwnd);
            Assert.Equal(13001, first.Pid);
            Assert.Equal("Fake Note", first.FileDescription);
            Assert.Equal("Fake Note Product", first.ProductName);
            Assert.Equal("FakeClass", first.ClassName);
            Assert.True(first.Visible);
            Assert.Equal(1024, first.Width);
            Assert.Equal(768, first.Height);
            Assert.False(windows[1].Visible);
            Assert.Equal(800, windows[1].Width); // defaults

            var match = RunningAppCatalog.Find(windows, "fake note");
            Assert.Equal(RunningAppMatchKind.Match, match.Kind);
            Assert.Equal("Fake Note", match.App!.DisplayName);
            Assert.Equal("FakeNote", RunningAppCatalog.CleanProcessName(match.App.ProcessName));
        });

        WithEnvironment(RunningAppCatalog.RunningAppsFixtureVariable, "not json", () =>
            Assert.Empty(RunningAppCatalog.Enumerate()));
        WithEnvironment(RunningAppCatalog.RunningAppsFixtureVariable, "[]", () =>
            Assert.Empty(RunningAppCatalog.Enumerate()));
    }

    [Fact]
    public void ParseResult_ExposesSwitchAliasesAndCloseTarget()
    {
        Assert.Equal("spotify", VoiceCommandParser.GetFallbackOpenTarget("switch to Spotify"));
        Assert.Equal("fake note", VoiceCommandParser.GetFallbackOpenTarget("focus on Fake Note"));
        Assert.Equal("fake note", VoiceCommandParser.GetFallbackOpenTarget("go to fake note."));
        Assert.Null(VoiceCommandParser.GetFallbackOpenTarget("close fake note"));
        Assert.Equal("fake note", VoiceCommandParser.GetCloseTarget("close Fake Note please"));
        Assert.Null(VoiceCommandParser.GetCloseTarget("open fake note"));
        Assert.Null(VoiceCommandParser.GetCloseTarget(""));
    }
}
