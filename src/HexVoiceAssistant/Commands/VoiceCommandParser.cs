using System.Text.RegularExpressions;

namespace HexVoiceAssistant;

public enum VoiceActionKind
{
    Empty,
    Cancel,
    ShowDesktop,
    MinimizeAll,
    RestoreAll,
    MinimizeActiveWindow,
    MinimizeApplication,
    LockComputer,
    OpenDownloads,
    OpenFileExplorer,
    OpenTaskManager,
    OpenSettings,
    OpenApplication,
    CloseApplication,
    Unmatched,
}

public sealed record VoiceAction(VoiceActionKind Kind, AppEntry? App = null, string? Target = null);

public static class VoiceCommandParser
{
    private static readonly Regex CancelRegex = new(@"^(?:cancel|never mind|nevermind|stop|cancel that|forget it)$", RegexOptions.Compiled);
    private static readonly Regex ShowDesktopRegex = new(@"^(?:show desktop|go to desktop|display desktop|hide all windows|show me the desktop)$", RegexOptions.Compiled);
    private static readonly Regex MinimizeAllRegex = new(@"^(?:(?:minimise|minimize) all(?: the)?(?: apps| windows)?|(?:minimise|minimize) everything)$", RegexOptions.Compiled);
    private static readonly Regex RestoreAllRegex = new(@"^(?:restore all(?: the)? (?:apps|windows)|undo show desktop|bring all windows back)$", RegexOptions.Compiled);
    private static readonly Regex MinimizeActiveRegex = new(@"^(?:minimise|minimize|hide) (?:this window|current window|active window)$", RegexOptions.Compiled);
    private static readonly Regex MinimizeAppRegex = new(@"^(?:minimise|minimize|hide)\s+(.+)$", RegexOptions.Compiled);
    private static readonly Regex LockRegex = new(@"^(?:lock (?:my )?(?:computer|pc)|lock windows)$", RegexOptions.Compiled);
    private static readonly Regex DownloadsRegex = new(@"^(?:open )?(?:the )?(?:my )?downloads(?: folder)?$", RegexOptions.Compiled);
    private static readonly Regex ExplorerRegex = new(@"^(?:open )?(?:file explorer|explorer|my files)$", RegexOptions.Compiled);
    private static readonly Regex TaskManagerRegex = new(@"^(?:open )?(?:task manager|taskmanager)$", RegexOptions.Compiled);
    private static readonly Regex SettingsRegex = new(@"^(?:open )?(?:settings|windows settings)$", RegexOptions.Compiled);
    private static readonly Regex CloseRegex = new(@"^(?:close|quit|exit|shut down)\s+(.+)$", RegexOptions.Compiled);
    private static readonly Regex LaunchRegex = new(@"^(?:open(?:\s+up)?|launch|start|run|bring up|fire up|load|switch to|focus on|focus|go to)\s+(.+)$", RegexOptions.Compiled);

    /// <summary>
    /// Returns the app name from an "open ..." (or bare app-name) request, for the Start Menu fallback used when
    /// the configured catalog did not match. Returns null for close requests and empty text so a close or a
    /// non-launch utterance can never fall through to launching an app.
    /// </summary>
    public static string? GetFallbackOpenTarget(string? transcript)
    {
        var text = VoiceCommandText.PrepareCommandText(transcript);
        if (text.Length == 0 || CloseRegex.IsMatch(text) || MinimizeAppRegex.IsMatch(text)) return null;
        var match = LaunchRegex.Match(text);
        var requested = match.Success
            ? VoiceCommandText.CleanRequestedTarget(match.Groups[1].Value)
            : VoiceCommandText.CleanRequestedTarget(text);
        return requested.Length == 0 ? null : requested;
    }

    /// <summary>
    /// Returns the app name from a "close ..." request (null when the transcript is not a close request). Used for
    /// the running-app fallback when no configured close mapping matches (or the mapping has no process names).
    /// </summary>
    public static string? GetCloseTarget(string? transcript)
    {
        var text = VoiceCommandText.PrepareCommandText(transcript);
        if (text.Length == 0) return null;
        var match = CloseRegex.Match(text);
        if (!match.Success) return null;
        var target = VoiceCommandText.CleanRequestedTarget(match.Groups[1].Value);
        return target.Length == 0 ? null : target;
    }

    public static VoiceAction Parse(string? transcript, AppCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);

        var text = VoiceCommandText.PrepareCommandText(transcript);
        if (text.Length == 0) return new VoiceAction(VoiceActionKind.Empty);

        if (CancelRegex.IsMatch(text)) return new VoiceAction(VoiceActionKind.Cancel);
        if (ShowDesktopRegex.IsMatch(text)) return new VoiceAction(VoiceActionKind.ShowDesktop);
        if (MinimizeAllRegex.IsMatch(text)) return new VoiceAction(VoiceActionKind.MinimizeAll);
        if (RestoreAllRegex.IsMatch(text)) return new VoiceAction(VoiceActionKind.RestoreAll);
        if (MinimizeActiveRegex.IsMatch(text)) return new VoiceAction(VoiceActionKind.MinimizeActiveWindow);
        if (LockRegex.IsMatch(text)) return new VoiceAction(VoiceActionKind.LockComputer);
        if (DownloadsRegex.IsMatch(text)) return new VoiceAction(VoiceActionKind.OpenDownloads);
        if (ExplorerRegex.IsMatch(text)) return new VoiceAction(VoiceActionKind.OpenFileExplorer);
        if (TaskManagerRegex.IsMatch(text)) return new VoiceAction(VoiceActionKind.OpenTaskManager);
        if (SettingsRegex.IsMatch(text)) return new VoiceAction(VoiceActionKind.OpenSettings);

        // "minimize <app>" / "minimise <app>" / "hide <app>": a named running app (not "minimize all", "minimize
        // this/current/active window" or "hide all windows", which the built-ins above already handled). The app
        // may be catalog-mapped or only running; the service resolves/focuses nothing and never launches.
        var minimizeMatch = MinimizeAppRegex.Match(text);
        if (minimizeMatch.Success)
        {
            var minimizeTarget = VoiceCommandText.CleanRequestedTarget(minimizeMatch.Groups[1].Value);
            if (minimizeTarget.Length > 0)
                return new VoiceAction(VoiceActionKind.MinimizeApplication, catalog.Resolve(minimizeTarget), minimizeTarget);
        }

        // Closing is handled before launching. Otherwise "close vs code" resolves to
        // the VS Code app and would open it instead of asking to close it.
        var closeMatch = CloseRegex.Match(text);
        if (closeMatch.Success)
        {
            var target = VoiceCommandText.CleanRequestedTarget(closeMatch.Groups[1].Value);
            var appToClose = catalog.Resolve(target);
            return appToClose is null
                ? new VoiceAction(VoiceActionKind.Unmatched)
                : new VoiceAction(VoiceActionKind.CloseApplication, appToClose);
        }

        string requested;
        var launchMatch = LaunchRegex.Match(text);
        if (launchMatch.Success)
            requested = VoiceCommandText.CleanRequestedTarget(launchMatch.Groups[1].Value);
        else
            requested = VoiceCommandText.CleanRequestedTarget(text);

        var app = catalog.Resolve(requested);
        return app is null
            ? new VoiceAction(VoiceActionKind.Unmatched)
            : new VoiceAction(VoiceActionKind.OpenApplication, app);
    }
}
