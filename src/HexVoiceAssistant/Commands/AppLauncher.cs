using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace HexVoiceAssistant;

public static class AppLauncher
{
    public static bool TryOpen(AppEntry entry, out string? error)
    {
        error = null;
        try
        {
            var names = new List<string> { entry.Name };
            names.AddRange(entry.Aliases);
            var shortcut = FindStartMenuShortcut(names);
            if (shortcut is not null)
            {
                StartWithShell(shortcut);
                return true;
            }

            var target = Environment.ExpandEnvironmentVariables(entry.Target.Trim());
            if (IsShellTarget(target))
            {
                StartWithShell(target);
                return true;
            }
            if (File.Exists(target))
            {
                StartWithShell(target);
                return true;
            }

            StartWithShell(ResolveOnPath(target) ?? target);
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            error = ex.Message;
            return false;
        }
    }

    public static bool TryOpenShellTarget(string target, out string? error)
    {
        error = null;
        try
        {
            StartWithShell(Environment.ExpandEnvironmentVariables(target));
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            error = ex.Message;
            return false;
        }
    }

    public static int CloseProcesses(IEnumerable<string> processNames)
    {
        var closed = 0;
        foreach (var configuredName in processNames.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var processName = Path.GetFileNameWithoutExtension(configuredName.Trim());
            if (string.IsNullOrWhiteSpace(processName)) continue;

            Process[] processes;
            try
            {
                processes = Process.GetProcessesByName(processName);
            }
            catch (InvalidOperationException)
            {
                continue;
            }

            foreach (var process in processes)
            {
                using (process)
                {
                    if (process.Id == Environment.ProcessId) continue;
                    try
                    {
                        process.Kill();
                        closed++;
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
                    {
                        // The process may have exited already or belong to another user.
                    }
                }
            }
        }
        return closed;
    }

    private static void StartWithShell(string fileName)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = true,
        });
    }

    private static bool IsShellTarget(string target) =>
        target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
        target.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
        target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) ||
        target.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase);

    private static string? ResolveOnPath(string target)
    {
        if (target.IndexOfAny(new[] { '\\', '/' }) >= 0) return null;

        var hasExtension = !string.IsNullOrEmpty(Path.GetExtension(target));
        var extensions = hasExtension ? new[] { string.Empty } : new[] { ".exe", ".com" };
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var entry in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var directory = entry.Trim('"');
            if (directory.Length == 0) continue;
            foreach (var extension in extensions)
            {
                string candidate;
                try
                {
                    candidate = Path.Combine(directory, target + extension);
                }
                catch (ArgumentException)
                {
                    continue;
                }
                if (File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }

    private static readonly HashSet<string> StartMenuFillerWords = new(StringComparer.Ordinal)
    {
        "the", "a", "an", "app", "application", "program", "please", "browser", "client", "launcher",
    };

    /// <summary>An installed app discovered for an "open ..." request that was not in applications.json.</summary>
    /// <param name="Name">Display name as shown in the Start Menu or shell AppsFolder.</param>
    /// <param name="ShortcutPath">Shortcut path to launch, or the <c>shell:AppsFolder\...</c> target for a Store app.</param>
    /// <param name="IsStoreApp">True when the app came from the shell AppsFolder (Microsoft Store / MSIX) instead of a shortcut.</param>
    public sealed record StartMenuApplication(string Name, string ShortcutPath, bool IsStoreApp = false)
    {
        /// <summary>The path or shell target to pass to ShellExecute; the same value as <see cref="ShortcutPath"/>.</summary>
        public string Target => ShortcutPath;
    }

    /// <summary>
    /// A Microsoft Store / MSIX app registered in the shell AppsFolder. It has no Start Menu shortcut to launch;
    /// the shell launches it through its Application User Model ID (AUMID), for example
    /// <c>shell:AppsFolder\SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify</c>.
    /// </summary>
    public sealed record StoreApplication(string Name, string Aumid)
    {
        public string Target => "shell:AppsFolder\\" + Aumid;
    }

    /// <summary>
    /// Finds an installed app by exact name. Start Menu shortcut names are matched first (filler words such as
    /// "browser" or "app" are ignored, so "Brave Browser" resolves the "Brave" shortcut), then Store apps from the
    /// shell AppsFolder (for example "spotify" resolves the Store Spotify app, which has no Start Menu shortcut).
    /// This is deliberately not a fuzzy search: unmatched requests must not launch an arbitrary installed app.
    /// </summary>
    public static StartMenuApplication? FindStartMenuApplication(string? requested)
    {
        var wanted = VoiceCommandText.Normalize(requested);
        var wantedCore = StartMenuCoreWords(wanted);
        if (wanted.Length == 0 || wantedCore.Count == 0) return null;

        var startMenuNames = new HashSet<string>(StringComparer.Ordinal);
        var invalidStartMenuNames = new HashSet<string>(StringComparer.Ordinal);
        var coreCandidates = new List<(string Name, string Shortcut)>();
        var prefixCandidates = new List<(string Name, string Shortcut, string Normalized)>();
        StartMenuApplication? exactMatch = null;
        var hadInvalidExact = false;
        foreach (var shortcut in EnumerateStartMenuShortcuts())
        {
            var shortcutName = Path.GetFileNameWithoutExtension(shortcut);
            var normalized = VoiceCommandText.Normalize(shortcutName);
            if (normalized.Length == 0) continue;
            startMenuNames.Add(normalized);
            if (normalized == wanted)
            {
                // Candidate-aware: a stale .lnk whose target is missing must not shadow a valid match. Keep exact-name
                // preference among valid candidates; only when every exact candidate is invalid fall back to a valid
                // prefix candidate such as "Roblox Player" for an invalid "Roblox" link.
                if (IsShortcutCandidateValid(shortcut))
                {
                    exactMatch ??= new StartMenuApplication(shortcutName, shortcut);
                }
                else
                {
                    hadInvalidExact = true;
                    invalidStartMenuNames.Add(normalized);
                }
                continue;
            }

            var shortcutCore = StartMenuCoreWords(normalized);
            if (shortcutCore.Count > 0 && shortcutCore.SequenceEqual(wantedCore))
                coreCandidates.Add((shortcutName, shortcut));
            if (normalized.StartsWith(wanted + " ", StringComparison.Ordinal))
                prefixCandidates.Add((shortcutName, shortcut, normalized));
        }
        if (exactMatch is not null) return exactMatch;

        // Store/MSIX apps are listed in the shell AppsFolder instead of the Start Menu, so the open fallback also
        // looks there. Exact Start Menu names return above and win over a Store app with the same name; an exact
        // Store name beats a Start Menu core-word match, and a Start Menu core-word match beats a Store core-word
        // match. A Store name that duplicates a valid Start Menu shortcut is skipped.
        StartMenuApplication? storeExact = null;
        StartMenuApplication? storeCoreMatch = null;
        foreach (var storeApp in EnumerateStoreApplications())
        {
            var normalized = VoiceCommandText.Normalize(storeApp.Name);
            if (normalized.Length == 0 || (startMenuNames.Contains(normalized) && !invalidStartMenuNames.Contains(normalized))) continue;
            if (normalized == wanted) storeExact ??= new StartMenuApplication(storeApp.Name, storeApp.Target, IsStoreApp: true);

            var storeCore = StartMenuCoreWords(normalized);
            if (storeCoreMatch is null && storeCore.Count > 0 && storeCore.SequenceEqual(wantedCore))
                storeCoreMatch = new StartMenuApplication(storeApp.Name, storeApp.Target, IsStoreApp: true);
        }
        if (storeExact is not null) return storeExact;

        foreach (var core in coreCandidates)
        {
            if (IsShortcutCandidateValid(core.Shortcut)) return new StartMenuApplication(core.Name, core.Shortcut);
        }
        if (storeCoreMatch is not null) return storeCoreMatch;

        if (hadInvalidExact && prefixCandidates.Count > 0)
        {
            // All exact-name shortcuts were stale: prefer the closest valid Start Menu candidate sharing the request
            // as a whole-word prefix (shortest name first, then enumeration order).
            var valid = prefixCandidates.Where(candidate => IsShortcutCandidateValid(candidate.Shortcut))
                .OrderBy(candidate => candidate.Normalized.Length)
                .ThenBy(candidate => candidate.Normalized, StringComparer.Ordinal)
                .FirstOrDefault();
            if (valid.Name is not null) return new StartMenuApplication(valid.Name, valid.Shortcut);
        }
        return null;
    }

    /// <summary>
    /// Opens an installed app by exact name: a Start Menu shortcut when one matches, otherwise a Store app through
    /// its <c>shell:AppsFolder\...</c> AUMID target. Returns false with no error when nothing matched.
    /// </summary>
    public static bool TryOpenStartMenuApp(string? requested, out string matchedName, out string? error) =>
        TryOpenStartMenuApp(requested, out matchedName, out _, out error);

    /// <summary>Like the three-argument overload, and reports whether the matched app is a Store/AppsFolder app.</summary>
    public static bool TryOpenStartMenuApp(string? requested, out string matchedName, out bool isStoreApp, out string? error) =>
        TryOpenStartMenuApp(requested, StartWithShell, out matchedName, out isStoreApp, out error);

    /// <summary>Testable core of TryOpenStartMenuApp with an injectable launcher.</summary>
    internal static bool TryOpenStartMenuApp(string? requested, Action<string> launch, out string matchedName, out string? error) =>
        TryOpenStartMenuApp(requested, launch, out matchedName, out _, out error);

    internal static bool TryOpenStartMenuApp(string? requested, Action<string> launch, out string matchedName, out bool isStoreApp, out string? error)
    {
        error = null;
        matchedName = string.Empty;
        isStoreApp = false;
        var match = FindStartMenuApplication(requested);
        if (match is null) return false;
        matchedName = match.Name;
        isStoreApp = match.IsStoreApp;
        try
        {
            launch(match.Target);
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>All Start Menu shortcuts as launch choices for the in-app command editor (sorted by name, deduplicated).</summary>
    internal static IReadOnlyList<StartMenuApplication> ListStartMenuApplications()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var applications = new List<StartMenuApplication>();
        foreach (var shortcut in EnumerateStartMenuShortcuts())
        {
            var name = Path.GetFileNameWithoutExtension(shortcut);
            if (string.IsNullOrWhiteSpace(name) || !seen.Add(name)) continue;
            applications.Add(new StartMenuApplication(name, shortcut));
        }
        return applications.OrderBy(application => application.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    internal const string AppsFolderEntriesOverrideVariable = "HEXVOICE_APPS_FOLDER_ENTRIES";

    /// <summary>
    /// Microsoft Store / MSIX apps registered in the shell AppsFolder as launch choices for the command editor and
    /// the "open ..." fallback. Sorted by name and deduplicated by normalized name. Start Menu shortcuts are not
    /// included here; callers merge them first so an existing shortcut is preferred for launch.
    /// </summary>
    internal static IReadOnlyList<StoreApplication> ListStoreApplications()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var applications = new List<StoreApplication>();
        foreach (var application in EnumerateStoreApplications())
        {
            var normalized = VoiceCommandText.Normalize(application.Name);
            if (normalized.Length == 0 || !seen.Add(normalized)) continue;
            applications.Add(application);
        }
        return applications.OrderBy(application => application.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static IEnumerable<StoreApplication> EnumerateStoreApplications()
    {
        // Test-only override: "Name=AUMID" pairs separated by ';' or newlines, or "-" for no Store apps. When it is
        // set the real AppsFolder is never touched, so tests never depend on the machine's installed Store apps.
        var overridden = Environment.GetEnvironmentVariable(AppsFolderEntriesOverrideVariable);
        if (overridden is not null) return ParseAppsFolderEntries(overridden);

        try
        {
            return ReadAppsFolderStoreApplications();
        }
        catch (Exception)
        {
            // Best effort: if the shell AppsFolder is unavailable, Start Menu discovery and launching still work.
            return Array.Empty<StoreApplication>();
        }
    }

    /// <summary>Parses the test seam value ("Name=AUMID" entries separated by ';' or newlines; "-" means none).</summary>
    internal static IReadOnlyList<StoreApplication> ParseAppsFolderEntries(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length == 0 || text == "-") return Array.Empty<StoreApplication>();
        var applications = new List<StoreApplication>();
        foreach (var entry in text.Split(new[] { ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = entry.LastIndexOf('=');
            if (separator <= 0 || separator >= entry.Length - 1) continue;
            var name = entry[..separator].Trim();
            var aumid = entry[(separator + 1)..].Trim();
            if (name.Length == 0 || !IsPackageAumid(aumid)) continue;
            applications.Add(new StoreApplication(name, aumid));
        }
        return applications;
    }

    /// <summary>True for a packaged-app AUMID such as "Name_PublisherId!AppId" (not a file path or Win32 app id).</summary>
    internal static bool IsPackageAumid(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length == 0 || text.IndexOfAny(new[] { '\\', '/', ':', ' ', '\t', '\r', '\n' }) >= 0) return false;
        var separator = text.IndexOf('!');
        if (separator <= 0 || separator == text.Length - 1 || text.IndexOf('!', separator + 1) >= 0) return false;
        return text[..separator].Contains('_');
    }

    private static List<StoreApplication> ReadAppsFolderStoreApplications()
    {
        var applications = new List<StoreApplication>();
        object? shell = null;
        object? folder = null;
        object? items = null;
        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType is null) return applications;
            shell = Activator.CreateInstance(shellType);
            if (shell is null) return applications;

            dynamic shellApplication = shell;
            folder = shellApplication.Namespace("shell:AppsFolder");
            if (folder is null) return applications;
            dynamic appsFolder = folder;
            items = appsFolder.Items();
            if (items is null) return applications;

            // Iterate FolderItems instead of calling Item(index) per entry: the enumerator is several times faster
            // than an indexed COM lookup for each item, which matters for the "open ..." fallback.
            foreach (object? item in (System.Collections.IEnumerable)items)
            {
                try
                {
                    if (item is null) continue;
                    dynamic folderItem = item;
                    var name = ((folderItem.Name as string) ?? string.Empty).Trim();
                    var aumid = ((folderItem.Path as string) ?? string.Empty).Trim();
                    if (name.Length == 0 || !IsPackageAumid(aumid)) continue;
                    applications.Add(new StoreApplication(name, aumid));
                }
                catch (Exception)
                {
                    // Skip a single broken shell item; keep the rest of the AppsFolder.
                }
                finally
                {
                    ReleaseComObject(item);
                }
            }
        }
        finally
        {
            ReleaseComObject(items);
            ReleaseComObject(folder);
            ReleaseComObject(shell);
        }
        return applications;
    }

    private static void ReleaseComObject(object? value)
    {
        if (value is null || !Marshal.IsComObject(value)) return;
        try { Marshal.FinalReleaseComObject(value); }
        catch (Exception) { }
    }

    private static string? FindStartMenuShortcut(IEnumerable<string> names)
    {
        var wanted = names
            .Select(VoiceCommandText.Normalize)
            .Where(name => name.Length > 0)
            .ToHashSet(StringComparer.Ordinal);
        if (wanted.Count == 0) return null;

        foreach (var file in EnumerateStartMenuShortcuts())
        {
            var shortcutName = VoiceCommandText.Normalize(Path.GetFileNameWithoutExtension(file));
            if (!wanted.Contains(shortcutName)) continue;
            if (IsShortcutCandidateValid(file)) return file; // skip a stale shortcut and keep looking
        }
        return null;
    }

    private static List<string> StartMenuCoreWords(string normalized) =>
        normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(word => !StartMenuFillerWords.Contains(word)).ToList();

    internal const string StartMenuShortcutTargetsVariable = "HEXVOICE_START_MENU_SHORTCUT_TARGETS";

    /// <summary>
    /// Candidate-aware shortcut validity: a .lnk whose resolved target path no longer exists (a stale version
    /// folder, for example) is skipped so it cannot shadow a valid match. Unresolvable stub/unreadable shortcuts
    /// keep the legacy behaviour (treated as valid). Tests inject targets with the env fixture.
    /// </summary>
    internal static bool IsShortcutCandidateValid(string shortcutPath)
    {
        if (!shortcutPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return true;
        var fixture = Environment.GetEnvironmentVariable(StartMenuShortcutTargetsVariable);
        string? target;
        if (fixture is not null)
        {
            target = LookupShortcutTargetFixture(fixture, shortcutPath);
            if (target is null) return true; // fixture does not speak for this shortcut: keep it valid
        }
        else
        {
            target = TryResolveShortcutTarget(shortcutPath);
            if (string.IsNullOrWhiteSpace(target)) return true; // unresolved (stub file, unreadable link): do not invalidate
        }
        return IsShortcutTargetPresent(target);
    }

    internal static bool IsShortcutTargetPresent(string? target)
    {
        var text = (target ?? string.Empty).Trim().Trim('"');
        if (text.Length == 0) return true;
        try { text = Environment.ExpandEnvironmentVariables(text); } catch (ArgumentException) { }
        if (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase)) return true;
        if (Directory.Exists(text) || File.Exists(text)) return true;
        var looksLikePath = text.Contains('\\') || text.Contains('/') || text.Contains('%') || Path.IsPathRooted(text);
        return !looksLikePath;
    }

    private static string? LookupShortcutTargetFixture(string fixture, string shortcutPath)
    {
        var fileName = Path.GetFileName(shortcutPath);
        foreach (var entry in fixture.Split(new[] { ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = entry.IndexOf('=');
            if (separator <= 0 || separator >= entry.Length - 1) continue;
            var key = entry[..separator].Trim();
            var value = entry[(separator + 1)..].Trim();
            if (key.Equals(fileName, StringComparison.OrdinalIgnoreCase) ||
                key.Equals(shortcutPath, StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileName(key).Equals(fileName, StringComparison.OrdinalIgnoreCase))
                return value;
        }
        return null;
    }

    private static string? TryResolveShortcutTarget(string shortcutPath)
    {
        try
        {
            if (!File.Exists(shortcutPath)) return null;
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null) return null;
            dynamic? shell = Activator.CreateInstance(shellType);
            if (shell is null) return null;
            dynamic shortcut = shell.CreateShortcut(shortcutPath);
            var target = (shortcut.TargetPath as string) ?? string.Empty;
            return target.Trim().Length == 0 ? null : target.Trim();
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or MissingMethodException or NotSupportedException or UnauthorizedAccessException or IOException or ArgumentException)
        {
            return null;
        }
    }

    private static IEnumerable<string> EnumerateStartMenuShortcuts()
    {
        foreach (var programs in StartMenuProgramsDirectories())
        {
            if (!Directory.Exists(programs)) continue;
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                MatchCasing = MatchCasing.CaseInsensitive,
            };
            List<string> files;
            try
            {
                files = Directory.EnumerateFiles(programs, "*", options)
                    .Where(file =>
                    {
                        var extension = Path.GetExtension(file);
                        return extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
                               extension.Equals(".url", StringComparison.OrdinalIgnoreCase);
                    })
                    .OrderBy(file => file, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Keep searching the other Start Menu location.
                continue;
            }
            foreach (var file in files) yield return file;
        }
    }

    internal static IReadOnlyList<string> StartMenuProgramsDirectories()
    {
        // Test-only override: semicolon-separated Programs-like folders to search instead of the real Start Menu.
        var overridden = Environment.GetEnvironmentVariable("HEXVOICE_START_MENU_SEARCH_DIRS");
        if (!string.IsNullOrWhiteSpace(overridden))
        {
            return overridden.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(directory => Path.GetFullPath(directory))
                .ToArray();
        }

        var folders = new List<string>();
        foreach (var special in new[] { Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.CommonStartMenu })
        {
            var root = Environment.GetFolderPath(special);
            if (string.IsNullOrEmpty(root)) continue;
            folders.Add(Path.Combine(root, "Programs"));
        }
        return folders;
    }
}
