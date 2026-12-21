using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HexVoiceAssistant;

/// <summary>One visible top-level window with the metadata that identifies its running app.</summary>
public sealed record RunningAppWindow(
    string DisplayName,
    string ProcessName,
    string WindowTitle,
    string? ExecutablePath,
    long Hwnd,
    int Pid,
    string? FileDescription = null,
    string? ProductName = null,
    string? ClassName = null,
    bool Visible = true,
    int Width = 800,
    int Height = 600);

/// <summary>The running app an utterance resolved to (all its top-level windows/process ids).</summary>
public sealed record RunningApp(
    string DisplayName,
    string ProcessName,
    string? ExecutablePath,
    IReadOnlyList<RunningAppWindow> Windows)
{
    public IReadOnlyList<int> ProcessIds => Windows.Select(window => window.Pid).Where(pid => pid > 0).Distinct().ToArray();
}

public enum RunningAppMatchKind
{
    None,
    Match,
    Ambiguous,
}

public sealed record RunningAppMatch(
    RunningAppMatchKind Kind,
    RunningApp? App = null,
    RunningAppWindow? BestWindow = null,
    int Score = 0,
    IReadOnlyList<RunningApp>? Candidates = null)
{
    public static readonly RunningAppMatch NoMatch = new(RunningAppMatchKind.None);
}

/// <summary>
/// Pure/injectable catalog of currently running desktop apps. Real enumeration reads visible top-level windows and
/// their process metadata; unit tests and quiet harnesses inject a fixture via <see cref="RunningAppsFixtureVariable"/>.
/// Real enumeration is disabled in UiTestMode.Quiet unless the fixture seam is set, so tests never read the desktop.
/// </summary>
public static class RunningAppCatalog
{
    /// <summary>Harness/unit-test fixture: a JSON array of window entries. When set (even empty) the real desktop is never read.</summary>
    public const string RunningAppsFixtureVariable = "HEXVOICE_E2E_RUNNING_APPS";

    /// <summary>Harness-only: "1" makes focus a deterministic dry run (returns success without touching a window).</summary>
    public const string FocusDryRunVariable = "HEXVOICE_E2E_RUNNING_APP_FOCUS_DRY_RUN";

    public const int MinimumScore = 70;

    private static readonly string[] FillerWords =
    {
        "the", "a", "an", "app", "application", "program", "please", "window", "running", "browser", "client", "launcher",
    };

    private static readonly HashSet<string> ExcludedProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "applicationframehost", "textinputhost", "startmenuexperiencehost", "searchhost", "searchapp",
        "searchui", "start", "search", "shellexperiencehost", "shellhost", "lockapp", "systemsettings", "dwm",
        "winlogon", "wininit", "csrss", "smss", "services", "lsass", "fontdrvhost", "sihost", "taskhostw",
        "ctfmon", "runtimebroker", "widgets", "widgetservice", "msedgewebview2", "hexvoiceassistant",
    };

    private static readonly HashSet<string> ExcludedWindowClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow",
        "ApplicationFrameWindow", "MultitaskingViewFrame", "ForegroundStaging", "TaskListThumbnailWnd",
        "Shell_InputSwitchTopLevelWindow", "NotifyIconOverflowWindow", "XamlExplorerHostIslandWindow",
    };

    private static readonly HashSet<string> ExcludedTitles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Program Manager", "Windows Input Experience", "Start", "Search", "Taskbar",
    };

    /// <summary>Enumerates running-app windows: fixture seam first, then none in quiet mode, then the real desktop.</summary>
    public static IReadOnlyList<RunningAppWindow> Enumerate()
    {
        var fixture = Environment.GetEnvironmentVariable(RunningAppsFixtureVariable);
        if (fixture is not null) return ParseFixture(fixture);
        if (UiTestMode.Quiet) return Array.Empty<RunningAppWindow>();
        return EnumerateReal();
    }

    /// <summary>
    /// Resolves a spoken request against the running windows. Exact display/process/title matches beat prefix matches,
    /// which beat whole-word matches. Low scores and ties between distinct apps produce no actionable match.
    /// </summary>
    public static RunningAppMatch Find(IReadOnlyList<RunningAppWindow> windows, string? request)
    {
        var wanted = NormalizeCore(request);
        if (wanted.Length < 2) return RunningAppMatch.NoMatch;

        var grouped = new Dictionary<string, List<RunningAppWindow>>(StringComparer.Ordinal);
        foreach (var window in windows)
        {
            if (!IsUsableWindow(window)) continue;
            var key = CleanProcessName(window.ProcessName);
            if (key.Length == 0) key = VoiceCommandText.Normalize(window.DisplayName);
            if (key.Length == 0) continue;
            if (!grouped.TryGetValue(key, out var list)) grouped[key] = list = new List<RunningAppWindow>();
            list.Add(window);
        }

        var scored = new List<(RunningApp App, RunningAppWindow BestWindow, int Score)>();
        foreach (var pair in grouped)
        {
            var bestScore = 0;
            RunningAppWindow? bestWindow = null;
            foreach (var window in pair.Value)
            {
                var score = ScoreWindow(window, wanted);
                if (score > bestScore || (score == bestScore && bestWindow is not null && Area(window) > Area(bestWindow)))
                {
                    bestScore = score;
                    bestWindow = window;
                }
            }
            if (bestWindow is null || bestScore < MinimumScore) continue;
            var display = string.IsNullOrWhiteSpace(bestWindow.DisplayName)
                ? FirstNonEmpty(bestWindow.ProductName, bestWindow.FileDescription, CleanProcessName(bestWindow.ProcessName)) ?? "Running app"
                : bestWindow.DisplayName.Trim();
            var app = new RunningApp(
                display,
                bestWindow.ProcessName,
                pair.Value.Select(w => w.ExecutablePath).FirstOrDefault(p => !string.IsNullOrWhiteSpace(p)),
                pair.Value);
            scored.Add((app, bestWindow, bestScore));
        }

        if (scored.Count == 0) return RunningAppMatch.NoMatch;
        var top = scored.Max(item => item.Score);
        var leaders = scored.Where(item => item.Score == top).ToList();
        if (leaders.Count > 1)
        {
            return new RunningAppMatch(
                RunningAppMatchKind.Ambiguous,
                Candidates: leaders.Select(item => item.App).ToArray(),
                Score: top);
        }
        var winner = leaders[0];
        return new RunningAppMatch(RunningAppMatchKind.Match, winner.App, winner.BestWindow, top);
    }

    /// <summary>
    /// Tries each requested name (voice target, mapped name, aliases, process names) in order and returns the first
    /// unambiguous match; an ambiguity seen for an earlier name is kept if no later name resolves uniquely.
    /// </summary>
    public static RunningAppMatch FindFirstMatch(IReadOnlyList<RunningAppWindow> windows, IEnumerable<string?> requestedNames)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        RunningAppMatch? ambiguous = null;
        foreach (var name in requestedNames)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            if (!seen.Add(VoiceCommandText.Normalize(name))) continue;
            var match = Find(windows, name);
            if (match.Kind == RunningAppMatchKind.Match) return match;
            if (match.Kind == RunningAppMatchKind.Ambiguous) ambiguous ??= match;
        }
        return ambiguous ?? RunningAppMatch.NoMatch;
    }

    /// <summary>Focuses a matched running window; injectable for tests/smoke seams, otherwise the real Win32 path.</summary>
    public static bool TryFocus(RunningAppMatch match, Func<long, bool>? focusWindow = null)
    {
        if (match.Kind != RunningAppMatchKind.Match || match.BestWindow is null) return false;
        if (string.Equals(Environment.GetEnvironmentVariable(FocusDryRunVariable), "1", StringComparison.Ordinal))
            return true;
        var focus = focusWindow ?? FocusWindow;
        try
        {
            return focus(match.BestWindow.Hwnd);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    /// <summary>
    /// Restores a minimized window and switches to it. Attaches to the foreground thread (the usual
    /// SetForegroundWindow restriction workaround), then verifies the foreground really became this app's window.
    /// </summary>
    public static bool FocusWindow(long hwnd)
    {
        var handle = new IntPtr(hwnd);
        if (hwnd == 0 || !NativeMethods.IsWindow(handle)) return false;

        if (NativeMethods.IsIconic(handle)) NativeMethods.ShowWindow(handle, NativeMethods.SwRestore);
        else NativeMethods.ShowWindow(handle, NativeMethods.SwShow);

        var current = NativeMethods.GetCurrentThreadId();
        var foreground = NativeMethods.GetForegroundWindow();
        var foregroundThread = foreground != IntPtr.Zero ? NativeMethods.GetWindowThreadProcessId(foreground, out _) : 0;
        var targetThread = NativeMethods.GetWindowThreadProcessId(handle, out var targetPid);
        var attachedForeground = false;
        var attachedTarget = false;
        try
        {
            if (foregroundThread != 0 && foregroundThread != current)
                attachedForeground = NativeMethods.AttachThreadInput(current, foregroundThread, true);
            if (targetThread != 0 && targetThread != current)
                attachedTarget = NativeMethods.AttachThreadInput(current, targetThread, true);

            NativeMethods.BringWindowToTop(handle);
            NativeMethods.SetForegroundWindow(handle);
            if (NativeMethods.IsIconic(handle)) NativeMethods.ShowWindow(handle, NativeMethods.SwRestore);
            if (IsForegroundFor(handle, targetPid)) return true;

            // Second attempt: ShowWindowAsync can satisfy apps that ignore the synchronous restore request.
            NativeMethods.ShowWindowAsync(handle, NativeMethods.SwShow);
            NativeMethods.BringWindowToTop(handle);
            NativeMethods.SetForegroundWindow(handle);
            return IsForegroundFor(handle, targetPid);
        }
        finally
        {
            if (attachedTarget) NativeMethods.AttachThreadInput(current, targetThread, false);
            if (attachedForeground) NativeMethods.AttachThreadInput(current, foregroundThread, false);
        }
    }

    private static bool IsForegroundFor(IntPtr handle, uint targetPid)
    {
        var foreground = NativeMethods.GetForegroundWindow();
        if (foreground == handle) return true;
        if (foreground == IntPtr.Zero) return false;
        NativeMethods.GetWindowThreadProcessId(foreground, out var foregroundPid);
        return targetPid != 0 && foregroundPid == targetPid;
    }

    /// <summary>Outcome of a "minimize/hide &lt;app&gt;" lookup + window minimize.</summary>
    public enum RunningAppMinimizeOutcome
    {
        Minimized,
        Failed,
        Ambiguous,
        NotRunning,
    }

    public sealed record RunningAppMinimizeResult(
        RunningAppMinimizeOutcome Outcome,
        RunningApp? App = null,
        RunningAppWindow? BestWindow = null,
        string? Detail = null,
        IReadOnlyList<string>? Candidates = null);

    /// <summary>
    /// Resolves "minimize/hide &lt;app&gt;" against the running windows (request, then mapped name/aliases/process
    /// names) and minimizes the best matching visible top-level window. No launch, no confirmation. Ambiguous
    /// matches do nothing; shell/system/own-app windows are already excluded by Find. The window operation is
    /// injectable so tests never touch real windows.
    /// </summary>
    public static RunningAppMinimizeResult MinimizeForRequests(
        IReadOnlyList<RunningAppWindow> windows,
        IEnumerable<string?> requestedNames,
        Func<long, bool>? minimizeWindow = null)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        RunningAppMatch? ambiguous = null;
        foreach (var name in requestedNames)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            if (!seen.Add(VoiceCommandText.Normalize(name))) continue;
            var match = Find(windows, name);
            if (match.Kind == RunningAppMatchKind.Match)
            {
                var ok = TryMinimize(match, minimizeWindow);
                var detail = match.App is null || match.BestWindow is null
                    ? null
                    : "pid=" + string.Join(",", match.App.ProcessIds) + "; hwnd=" + match.BestWindow.Hwnd;
                return new RunningAppMinimizeResult(
                    ok ? RunningAppMinimizeOutcome.Minimized : RunningAppMinimizeOutcome.Failed,
                    match.App,
                    match.BestWindow,
                    ok ? detail : "Windows did not minimize the window.");
            }
            if (match.Kind == RunningAppMatchKind.Ambiguous) ambiguous ??= match;
        }
        if (ambiguous is not null)
        {
            return new RunningAppMinimizeResult(
                RunningAppMinimizeOutcome.Ambiguous,
                Candidates: (ambiguous.Candidates ?? Array.Empty<RunningApp>()).Select(app => app.DisplayName).ToArray());
        }
        return new RunningAppMinimizeResult(RunningAppMinimizeOutcome.NotRunning);
    }

    /// <summary>Minimizes a matched window; injectable window op for tests, otherwise the real ShowWindow path.</summary>
    public static bool TryMinimize(RunningAppMatch match, Func<long, bool>? minimizeWindow = null)
    {
        if (match.Kind != RunningAppMatchKind.Match || match.BestWindow is null) return false;
        var minimize = minimizeWindow ?? MinimizeWindow;
        try
        {
            return minimize(match.BestWindow.Hwnd);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    /// <summary>
    /// Minimizes a visible top-level window (SW_MINIMIZE) and verifies IsIconic. Already-minimized counts as
    /// success. Falls back to ShowWindowAsync if the synchronous call did not make the window iconic.
    /// </summary>
    public static bool MinimizeWindow(long hwnd)
    {
        var handle = new IntPtr(hwnd);
        if (hwnd == 0 || !NativeMethods.IsWindow(handle)) return false;
        if (NativeMethods.IsIconic(handle)) return true;
        try
        {
            NativeMethods.ShowWindow(handle, NativeMethods.SwMinimize);
            for (var attempt = 0; attempt < 20; attempt++)
            {
                if (NativeMethods.IsIconic(handle)) return true;
                if (attempt == 3) NativeMethods.ShowWindowAsync(handle, NativeMethods.SwMinimize);
                Thread.Sleep(20);
            }
            return NativeMethods.IsIconic(handle);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    /// <summary>
    /// Closes only the matched app's process ids (never the shell/system or this app). With an injected kill/metadata
    /// delegate this is pure/testable; by default it re-reads the process name before killing to avoid PID reuse.
    /// </summary>
    public static int Close(RunningApp? app, Func<int, bool>? killPid = null, Func<int, string?>? processNameOf = null)
    {
        if (app is null) return 0;
        var expected = CleanProcessName(app.ProcessName);
        if (expected.Length == 0 || IsExcludedProcessName(expected)) return 0;
        var closed = 0;
        foreach (var pid in app.ProcessIds.Distinct())
        {
            if (pid <= 0 || pid == Environment.ProcessId) continue;
            var actual = processNameOf is not null ? processNameOf(pid) : TryGetProcessName(pid);
            if (string.IsNullOrWhiteSpace(actual) || !CleanProcessName(actual).Equals(expected, StringComparison.OrdinalIgnoreCase))
                continue; // vanished, or the PID now belongs to another process
            bool killed;
            if (killPid is not null)
            {
                try { killed = killPid(pid); } catch { killed = false; }
            }
            else
            {
                try
                {
                    using var process = Process.GetProcessById(pid);
                    if (process.Id == Environment.ProcessId) continue;
                    process.Kill();
                    killed = true;
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception or NotSupportedException)
                {
                    killed = false;
                }
            }
            if (killed) closed++;
        }
        return closed;
    }

    // ----- fixture parsing (unit tests + quiet harness seam) -----

    private sealed class FixtureEntry
    {
        [JsonPropertyName("display")] public string? Display { get; set; }
        [JsonPropertyName("process")] public string? Process { get; set; }
        [JsonPropertyName("title")] public string? Title { get; set; }
        [JsonPropertyName("exe")] public string? Exe { get; set; }
        [JsonPropertyName("hwnd")] public long Hwnd { get; set; }
        [JsonPropertyName("pid")] public int Pid { get; set; }
        [JsonPropertyName("description")] public string? Description { get; set; }
        [JsonPropertyName("product")] public string? Product { get; set; }
        [JsonPropertyName("class")] public string? Class { get; set; }
        [JsonPropertyName("visible")] public bool? Visible { get; set; }
        [JsonPropertyName("width")] public int? Width { get; set; }
        [JsonPropertyName("height")] public int? Height { get; set; }
    }

    /// <summary>Parses the JSON fixture array ("display", "process", "title", "exe", "hwnd", "pid", ...). Invalid JSON is empty.</summary>
    internal static IReadOnlyList<RunningAppWindow> ParseFixture(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<RunningAppWindow>();
        try
        {
            var entries = JsonSerializer.Deserialize<List<FixtureEntry>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (entries is null) return Array.Empty<RunningAppWindow>();
            var result = new List<RunningAppWindow>();
            foreach (var entry in entries)
            {
                if (entry is null) continue;
                var display = FirstNonEmpty(entry.Display, entry.Product, entry.Description, entry.Process);
                var process = (entry.Process ?? string.Empty).Trim();
                var title = (entry.Title ?? display ?? string.Empty).Trim();
                result.Add(new RunningAppWindow(
                    display ?? string.Empty,
                    process,
                    title,
                    string.IsNullOrWhiteSpace(entry.Exe) ? null : entry.Exe.Trim(),
                    entry.Hwnd,
                    entry.Pid,
                    entry.Description,
                    entry.Product,
                    entry.Class,
                    entry.Visible ?? true,
                    entry.Width ?? 800,
                    entry.Height ?? 600));
            }
            return result;
        }
        catch (JsonException)
        {
            return Array.Empty<RunningAppWindow>();
        }
    }

    // ----- real enumeration -----

    private static IReadOnlyList<RunningAppWindow> EnumerateReal()
    {
        var list = new List<RunningAppWindow>();
        var ownPid = Environment.ProcessId;
        var ownName = CleanProcessName(Process.GetCurrentProcess().ProcessName);
        try
        {
            NativeMethods.EnumWindows((hWnd, _) =>
            {
                try
                {
                    var window = DescribeWindow(hWnd, ownPid, ownName);
                    if (window is not null) list.Add(window);
                }
                catch (Exception)
                {
                    // One broken/privileged window must not stop the enumeration.
                }
                return true;
            }, IntPtr.Zero);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            // Best effort: no enumeration means "no running app match" and the normal launch path applies.
        }
        return list;
    }

    private static RunningAppWindow? DescribeWindow(IntPtr hWnd, int ownPid, string ownName)
    {
        if (!NativeMethods.IsWindowVisible(hWnd)) return null;
        var length = NativeMethods.GetWindowTextLength(hWnd);
        if (length <= 0) return null;
        var titleBuilder = new StringBuilder(length + 2);
        if (NativeMethods.GetWindowText(hWnd, titleBuilder, titleBuilder.Capacity) <= 0) return null;
        var title = titleBuilder.ToString().Trim();
        if (title.Length == 0) return null;
        if (!NativeMethods.GetWindowRect(hWnd, out var rect)) return null;
        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0) return null;

        NativeMethods.GetWindowThreadProcessId(hWnd, out var pid);
        if (pid == 0 || (int)pid == ownPid) return null;

        var classBuilder = new StringBuilder(256);
        var classLength = NativeMethods.GetClassName(hWnd, classBuilder, classBuilder.Capacity);
        var className = classLength > 0 ? classBuilder.ToString() : null;
        if (IsExcludedWindowClass(className) || IsExcludedTitle(title)) return null;

        Process process;
        try { process = Process.GetProcessById((int)pid); }
        catch (ArgumentException) { return null; }
        catch (InvalidOperationException) { return null; }
        using (process)
        {
            var processName = process.ProcessName;
            if (IsExcludedProcessName(processName) || CleanProcessName(processName).Equals(ownName, StringComparison.OrdinalIgnoreCase))
                return null;
            string? executable = null;
            try { executable = process.MainModule?.FileName; }
            catch (Exception) { }
            string? description = null;
            string? product = null;
            try
            {
                var info = executable is not null && File.Exists(executable)
                    ? FileVersionInfo.GetVersionInfo(executable)
                    : process.MainModule?.FileVersionInfo;
                if (info is not null)
                {
                    description = NullIfWhite(info.FileDescription);
                    product = NullIfWhite(info.ProductName);
                }
            }
            catch (Exception) { }

            var display = FirstNonEmpty(product, description, CleanProcessName(processName))
                ?? CleanProcessName(processName);
            return new RunningAppWindow(
                display,
                processName,
                title,
                executable,
                hWnd.ToInt64(),
                (int)pid,
                description,
                product,
                className,
                true,
                width,
                height);
        }
    }

    // ----- matching/scoring -----

    private static bool IsUsableWindow(RunningAppWindow window)
    {
        if (window is null || !window.Visible || window.Width <= 0 || window.Height <= 0) return false;
        if (string.IsNullOrWhiteSpace(window.WindowTitle)) return false;
        if (window.Pid == Environment.ProcessId) return false;
        if (IsExcludedProcessName(window.ProcessName)) return false;
        if (IsExcludedWindowClass(window.ClassName) || IsExcludedTitle(window.WindowTitle)) return false;
        return CleanProcessName(window.ProcessName) != "hexvoiceassistant";
    }

    private static int ScoreWindow(RunningAppWindow window, string wanted)
    {
        var best = 0;
        best = Math.Max(best, ScoreField(window.DisplayName, wanted));
        best = Math.Max(best, ScoreField(CleanProcessName(window.ProcessName), wanted));
        best = Math.Max(best, ScoreField(window.FileDescription, wanted));
        best = Math.Max(best, ScoreField(window.ProductName, wanted));
        var titleScore = ScoreField(window.WindowTitle, wanted);
        if (titleScore > 0) best = Math.Max(best, titleScore - 4); // a name match outranks the same class of title match
        return best;
    }

    /// <summary>Exact (100) &gt; prefix word (86) &gt; prefix (82) &gt; whole-word (76); 0 otherwise.</summary>
    private static int ScoreField(string? candidate, string wanted)
    {
        var name = NormalizeCore(candidate);
        if (name.Length == 0) return 0;
        if (name.Equals(wanted, StringComparison.Ordinal)) return 100;
        if (wanted.Length < 3) return 0; // a 1-2 character prefix is too weak to act on; exact still works
        if (name.StartsWith(wanted + " ", StringComparison.Ordinal)) return 86;
        if (name.StartsWith(wanted, StringComparison.Ordinal)) return 82;
        if ((" " + name + " ").Contains(" " + wanted + " ", StringComparison.Ordinal)) return 76;
        return 0;
    }

    internal static int ScoreForTests(string? candidate, string? request)
    {
        var wanted = NormalizeCore(request);
        return wanted.Length == 0 ? 0 : ScoreField(candidate, wanted);
    }

    private static string NormalizeCore(string? value)
    {
        var normalized = VoiceCommandText.Normalize(value);
        if (normalized.Length == 0) return string.Empty;
        var words = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(word => !FillerWords.Contains(word, StringComparer.Ordinal));
        return string.Join(' ', words);
    }

    internal static string CleanProcessName(string? processName)
    {
        var name = (processName ?? string.Empty).Trim();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        return name.Trim();
    }

    internal static bool IsExcludedProcessName(string? processName) =>
        ExcludedProcessNames.Contains(CleanProcessName(processName));

    internal static bool IsExcludedWindowClass(string? className) =>
        !string.IsNullOrWhiteSpace(className) && ExcludedWindowClasses.Contains(className.Trim());

    internal static bool IsExcludedTitle(string? title) =>
        !string.IsNullOrWhiteSpace(title) && ExcludedTitles.Contains(title.Trim());

    private static string? TryGetProcessName(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception or NotSupportedException)
        {
            return null;
        }
    }

    private static int Area(RunningAppWindow window) => Math.Max(0, window.Width) * Math.Max(0, window.Height);

    private static string? FirstNonEmpty(params string?[] values) =>
        values.Select(value => value?.Trim()).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    private static string? NullIfWhite(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
