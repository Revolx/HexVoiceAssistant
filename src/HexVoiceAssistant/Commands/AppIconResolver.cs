using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace HexVoiceAssistant;

/// <summary>Which kind of visual a Commands row should show for a command.</summary>
internal enum CommandIconKind
{
    Application,
    Glyph,
    Initial,
}

/// <summary>Semantic symbols used for built-in actions and as app-icon fallbacks (Segoe MDL2 Assets code points).</summary>
internal enum CommandGlyph
{
    None,
    ShowDesktop,
    Lock,
    Minimize,
    Restore,
    Downloads,
    Folder,
    TaskManager,
    Settings,
    Close,
}

/// <summary>The outcome of <see cref="AppIconResolver.Resolve"/>: an app icon key, a semantic glyph, or an initial.</summary>
internal sealed record CommandIconChoice
{
    private CommandIconChoice(CommandIconKind kind, string? key, CommandGlyph glyph, string? initial)
    {
        Kind = kind;
        Key = key;
        Glyph = glyph;
        Initial = initial;
    }

    public CommandIconKind Kind { get; }

    /// <summary>Icon key for an application: an EXE/shortcut path, a folder path, or a <c>shell:AppsFolder\...</c> target.</summary>
    public string? Key { get; }

    public CommandGlyph Glyph { get; }

    public string? Initial { get; }

    public static CommandIconChoice Application(string key) => new(CommandIconKind.Application, key, CommandGlyph.None, null);

    public static CommandIconChoice Symbol(CommandGlyph glyph) => new(CommandIconKind.Glyph, null, glyph, null);

    public static CommandIconChoice Letter(string initial) => new(CommandIconKind.Initial, null, CommandGlyph.None, initial);
}

/// <summary>
/// Finds the key for a command's real application icon. This is the only seam the icon/glyph resolver needs:
/// unit tests supply a fake source, while the app uses <see cref="SystemAppIconSource"/> (read-only discovery).
/// </summary>
internal interface IAppIconSource
{
    string? FindApplicationIconKey(CommandMapping mapping);
}

/// <summary>A glyph match plus whether the phrase is an action that should outrank a resolved app icon.</summary>
internal readonly record struct GlyphMatch(CommandGlyph Glyph, bool PreferOverApplication);

/// <summary>
/// Machine-independent icon decision rules for Commands rows. Real app icons win for ordinary app phrases; built-in
/// action phrases (show desktop, lock, minimize/restore, downloads, close, settings) get a semantic vector glyph;
/// Task Manager and File Explorer prefer their real app icon and fall back to a glyph; anything else falls back to
/// the initial tile. Application discovery itself lives behind <see cref="IAppIconSource"/>.
/// </summary>
internal static class AppIconResolver
{
    private static readonly Regex ClosePhrase = new(@"^(?:close|quit|exit|shut down|shutdown)(?:\s+.*)?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex LaunchLead = new(@"^(?:open(?:\s+up)?|launch|start|run|bring\s+up|fire\s+up|load)\s+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex ShowDesktopPhrase = new(@"^(?:(?:show|go to|display|show me) (?:the )?desktop|hide all windows)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex LockPhrase = new(@"^lock(?: (?:my )?(?:computer|pc|windows))?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex MinimizeAllPhrase = new(@"^(?:minimise|minimize) all(?: the)?(?: apps| windows)?$|^(?:minimise|minimize) everything$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex RestoreAllPhrase = new(@"^restore all(?: the)?(?: apps| windows)?$|^undo show desktop$|^bring all windows back$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex MinimizeActivePhrase = new(@"^(?:minimise|minimize|hide) (?:(?:this|current|active)(?: (?:this|current|active))? )?(?:window|app)$|^(?:minimise|minimize|hide) (?:this|current|active)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex DownloadsPhrase = new(@"^(?:the )?(?:my )?downloads(?: folder)?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex ExplorerPhrase = new(@"^(?:file explorer|explorer|my files|file manager)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex TaskManagerPhrase = new(@"^(?:task manager|taskmanager)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex SettingsPhrase = new(@"^(?:settings|windows settings|system settings)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex[] LaunchPrefixes = { LaunchLead };

    /// <summary>Resolves the icon visual for a command without touching the machine beyond the supplied app source.</summary>
    public static CommandIconChoice Resolve(CommandMapping mapping, IAppIconSource? apps = null)
    {
        var glyph = FindGlyph(mapping);
        if (glyph is { PreferOverApplication: true }) return CommandIconChoice.Symbol(glyph.Value.Glyph);

        var key = apps?.FindApplicationIconKey(mapping);
        if (!string.IsNullOrWhiteSpace(key)) return CommandIconChoice.Application(key!);

        if (glyph is not null) return CommandIconChoice.Symbol(glyph.Value.Glyph);
        return CommandIconChoice.Letter(InitialFor(mapping));
    }

    /// <summary>Finds a semantic glyph by command phrase (name, then aliases) or by a well-known target (ms-settings:, Downloads).</summary>
    public static GlyphMatch? FindGlyph(CommandMapping mapping)
    {
        var nameMatch = ClassifyPhrase(mapping.Name);
        if (nameMatch is not null) return nameMatch;
        foreach (var alias in mapping.Aliases)
        {
            var aliasMatch = ClassifyPhrase(alias);
            if (aliasMatch is not null) return aliasMatch;
        }
        return ClassifyTarget(mapping.Target);
    }

    public static GlyphMatch? ClassifyPhrase(string? phrase)
    {
        var text = VoiceCommandText.Normalize(phrase);
        if (text.Length == 0) return null;
        if (ClosePhrase.IsMatch(text)) return new GlyphMatch(CommandGlyph.Close, PreferOverApplication: true);

        // Strip launch words the same way the command catalog does, so "Open Downloads" and "Downloads" agree.
        foreach (var prefix in LaunchPrefixes)
        {
            var match = prefix.Match(text);
            if (match.Success && match.Length < text.Length) text = text[match.Length..].Trim();
        }
        if (text.Length == 0) return null;

        if (ShowDesktopPhrase.IsMatch(text)) return new GlyphMatch(CommandGlyph.ShowDesktop, PreferOverApplication: true);
        if (LockPhrase.IsMatch(text)) return new GlyphMatch(CommandGlyph.Lock, PreferOverApplication: true);
        if (MinimizeAllPhrase.IsMatch(text)) return new GlyphMatch(CommandGlyph.Minimize, PreferOverApplication: true);
        if (RestoreAllPhrase.IsMatch(text)) return new GlyphMatch(CommandGlyph.Restore, PreferOverApplication: true);
        if (MinimizeActivePhrase.IsMatch(text)) return new GlyphMatch(CommandGlyph.Minimize, PreferOverApplication: true);
        if (DownloadsPhrase.IsMatch(text)) return new GlyphMatch(CommandGlyph.Downloads, PreferOverApplication: true);
        // File Explorer and Task Manager are real apps too: use their real icon when one is found, else a glyph.
        if (ExplorerPhrase.IsMatch(text)) return new GlyphMatch(CommandGlyph.Folder, PreferOverApplication: false);
        if (TaskManagerPhrase.IsMatch(text)) return new GlyphMatch(CommandGlyph.TaskManager, PreferOverApplication: false);
        if (SettingsPhrase.IsMatch(text)) return new GlyphMatch(CommandGlyph.Settings, PreferOverApplication: true);
        return null;
    }

    private static GlyphMatch? ClassifyTarget(string? target)
    {
        var raw = (target ?? string.Empty).Trim().Trim('"').Trim();
        if (raw.Length == 0) return null;
        if (raw.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase)) return new GlyphMatch(CommandGlyph.Settings, PreferOverApplication: true);
        if (raw.Equals("shell:Downloads", StringComparison.OrdinalIgnoreCase) ||
            raw.Equals("shell:Downloads\\", StringComparison.OrdinalIgnoreCase)) return new GlyphMatch(CommandGlyph.Downloads, PreferOverApplication: true);

        // A folder mapping that points at the user's Downloads folder reads better as the download glyph than a plain folder.
        var trimmed = raw.TrimEnd('\\', '/');
        var separator = trimmed.LastIndexOfAny(new[] { '\\', '/' });
        if (separator >= 0 && trimmed[(separator + 1)..].Equals("Downloads", StringComparison.OrdinalIgnoreCase) &&
            trimmed.Length >= 2 && (trimmed[1] == ':' || trimmed.StartsWith("\\\\", StringComparison.Ordinal)))
            return new GlyphMatch(CommandGlyph.Downloads, PreferOverApplication: true);
        return null;
    }

    /// <summary>The Segoe MDL2 Assets code point for a semantic glyph.</summary>
    public static char GlyphCharacter(CommandGlyph glyph) => glyph switch
    {
        CommandGlyph.ShowDesktop => '\uE7F4',
        CommandGlyph.Lock => '\uE72E',
        CommandGlyph.Minimize => '\uE921',
        CommandGlyph.Restore => '\uE923',
        CommandGlyph.Downloads => '\uE896',
        CommandGlyph.Folder => '\uE8B7',
        CommandGlyph.TaskManager => '\uE9D9',
        CommandGlyph.Settings => '\uE713',
        CommandGlyph.Close => '\uE8BB',
        _ => '\uE7C3',
    };

    public static string GlyphName(CommandGlyph glyph) => glyph switch
    {
        CommandGlyph.ShowDesktop => "Show desktop",
        CommandGlyph.Lock => "Lock",
        CommandGlyph.Minimize => "Minimize",
        CommandGlyph.Restore => "Restore",
        CommandGlyph.Downloads => "Downloads",
        CommandGlyph.Folder => "Folder",
        CommandGlyph.TaskManager => "Task Manager",
        CommandGlyph.Settings => "Settings",
        CommandGlyph.Close => "Close",
        _ => "Glyph",
    };

    /// <summary>The fallback letter used when no app icon or semantic glyph applies (matches the old tile).</summary>
    public static string InitialFor(CommandMapping mapping)
    {
        var name = (mapping.Name ?? string.Empty).Trim();
        return name.Length > 0 ? char.ToUpperInvariant(name[0]).ToString() : "?";
    }

    /// <summary>
    /// Ordered lookup names for matching an installed app: phrase, aliases, a bare target / its EXE stem, and close
    /// process names. Normalized the same way as <see cref="VoiceCommandText.Normalize"/> and deduplicated.
    /// </summary>
    public static IReadOnlyList<string> CandidateNames(CommandMapping mapping)
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Add(string? raw)
        {
            var normalized = VoiceCommandText.Normalize(raw);
            if (normalized.Length > 0 && seen.Add(normalized)) names.Add(normalized);
        }

        Add(mapping.Name);
        foreach (var alias in mapping.Aliases) Add(alias);
        var target = (mapping.Target ?? string.Empty).Trim().Trim('"').Trim();
        if (target.Length > 0)
        {
            // Bare targets such as "discord" or "msedge" can match an app name; full paths and URLs cannot.
            var isPath = target.IndexOfAny(new[] { '\\', '/', ':' }) >= 0;
            if (!isPath && !target.Contains("://", StringComparison.Ordinal)) Add(target);
            if (target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || target.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                try { Add(Path.GetFileNameWithoutExtension(target)); }
                catch (ArgumentException) { }
            }
        }
        foreach (var process in mapping.ProcessNames) Add(process);
        return names;
    }
}
/// <summary>
/// Read-only discovery of real application icon keys from Start Menu shortcuts, the shell AppsFolder (including
/// Store/MSIX apps and Win32 apps registered there), App Paths, PATH, and common install locations. Results are
/// cached per instance so the Commands page never rescans while repainting; nothing is ever launched.
/// </summary>
internal sealed class SystemAppIconSource : IAppIconSource
{
    private const string AppsFolderPrefix = "shell:AppsFolder\\";
    private static readonly string[] IconFileExtensions = { ".exe", ".lnk", ".ico", ".url", ".appref-ms", ".msc" };
    private static readonly HashSet<string> FuzzyExcludedWords = new(StringComparer.Ordinal) { "support", "uninstall", "readme", "help", "website", "documentation", "docs", "manual" };
    private readonly object _gate = new();
    private List<InstalledAppIconEntry>? _installedApps;

    private sealed record InstalledAppIconEntry(string NormalizedName, string Name, string Key);

    private sealed record AppsFolderItem(string Name, string Path);

    public string? FindApplicationIconKey(CommandMapping mapping)
    {
        if (mapping is null) return null;
        var target = NormalizeTarget(mapping.Target);
        if (target is null) return null;

        var direct = TryDirectTarget(target);
        if (direct is not null) return direct;
        if (IsNonApplicationTarget(target)) return null;

        var apps = GetInstalledApps();
        var candidates = AppIconResolver.CandidateNames(mapping);
        var exact = MatchExact(apps, candidates);
        if (exact is not null) return exact;

        var exe = TryResolveExecutable(target, mapping.ProcessNames);
        if (exe is not null) return exe;

        return MatchFuzzy(apps, candidates);
    }

    private static string? NormalizeTarget(string? target)
    {
        var text = (target ?? string.Empty).Trim().Trim('"').Trim();
        if (text.Length == 0) return null;
        try
        {
            text = Environment.ExpandEnvironmentVariables(text).Trim().Trim('"').Trim();
        }
        catch (ArgumentException)
        {
        }
        return text.Length == 0 ? null : text;
    }

    private static string? TryDirectTarget(string target)
    {
        if (target.StartsWith(AppsFolderPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var rest = target[AppsFolderPrefix.Length..].Trim();
            return rest.Length == 0 ? null : AppsFolderPrefix + rest;
        }
        if (IsNonApplicationTarget(target)) return null;
        try
        {
            if (File.Exists(target))
            {
                var extension = Path.GetExtension(target);
                foreach (var allowed in IconFileExtensions)
                {
                    if (extension.Equals(allowed, StringComparison.OrdinalIgnoreCase)) return target;
                }
                return null;
            }
            if (Directory.Exists(target)) return target;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
        {
        }
        return null;
    }

    private static bool IsNonApplicationTarget(string target) =>
        target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
        target.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
        target.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase) ||
        target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) ||
        target.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ||
        target.StartsWith("tel:", StringComparison.OrdinalIgnoreCase) ||
        target.StartsWith("www.", StringComparison.OrdinalIgnoreCase);

    private static string? TryResolveExecutable(string target, IReadOnlyList<string> processNames)
    {
        var names = new List<string>();
        var stem = BareExecutableStem(target);
        if (stem is not null) names.Add(stem);
        foreach (var process in processNames)
        {
            var processStem = BareExecutableStem(process);
            if (processStem is not null && !names.Contains(processStem, StringComparer.OrdinalIgnoreCase)) names.Add(processStem);
        }
        foreach (var name in names)
        {
            var exe = ResolveExecutableName(name);
            if (exe is not null) return exe;
        }
        return null;
    }

    private static string? BareExecutableStem(string? value)
    {
        var text = (value ?? string.Empty).Trim().Trim('"').Trim();
        if (text.Length == 0 || text.Length > 128) return null;
        if (text.IndexOfAny(new[] { '\\', '/', ':' }) >= 0) return null;
        if (text.Contains("://", StringComparison.Ordinal)) return null;
        if (text.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) text = text[..^4].Trim();
        return text.Length == 0 ? null : text;
    }

    private static string? ResolveExecutableName(string name)
    {
        var fileName = name + ".exe";

        // PATH first: system tools such as notepad, calc and taskmgr live there.
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var entry in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var directory = entry.Trim('"');
            if (directory.Length == 0) continue;
            var candidate = SafeCombine(directory, fileName);
            if (candidate is not null && File.Exists(candidate)) return candidate;
        }

        // Per-user / machine App Paths registrations: Chrome, Edge, VS Code and Store Notepad advertise their EXE here.
        foreach (var candidate in ReadAppPaths(fileName))
        {
            if (File.Exists(candidate)) return candidate;
        }

        foreach (var candidate in KnownExecutableLocations(name))
        {
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    private static string? SafeCombine(string directory, string relative)
    {
        try
        {
            return Path.Combine(directory, relative);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static IEnumerable<string> ReadAppPaths(string fileName)
    {
        var subKeys = new[]
        {
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + fileName,
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths\" + fileName,
        };
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            foreach (var subKey in subKeys)
            {
                string? value = null;
                try
                {
                    using var key = hive.OpenSubKey(subKey);
                    if (key?.GetValue(null) is string raw && !string.IsNullOrWhiteSpace(raw)) value = raw.Trim().Trim('"');
                }
                catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException or ArgumentException)
                {
                }
                if (!string.IsNullOrEmpty(value)) yield return value!;
            }
        }
    }

    private static IEnumerable<string> KnownExecutableLocations(string name)
    {
        var key = name.ToLowerInvariant();
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var candidates = new List<string>();
        void TryAdd(string directory, string relative)
        {
            if (string.IsNullOrWhiteSpace(directory)) return;
            var full = SafeCombine(directory, relative);
            if (full is not null) candidates.Add(full);
        }
        switch (key)
        {
            case "discord":
                candidates.AddRange(FindDiscordExecutables(local));
                break;
            case "steam":
                TryAdd(programFilesX86, @"Steam\steam.exe");
                TryAdd(programFiles, @"Steam\steam.exe");
                TryAdd(local, @"Programs\Steam\steam.exe");
                break;
            case "chrome":
            case "google chrome":
                TryAdd(programFiles, @"Google\Chrome\Application\chrome.exe");
                TryAdd(programFilesX86, @"Google\Chrome\Application\chrome.exe");
                TryAdd(local, @"Google\Chrome\Application\chrome.exe");
                break;
            case "msedge":
            case "edge":
            case "microsoft edge":
                TryAdd(programFilesX86, @"Microsoft\Edge\Application\msedge.exe");
                TryAdd(programFiles, @"Microsoft\Edge\Application\msedge.exe");
                TryAdd(local, @"Microsoft\Edge\Application\msedge.exe");
                break;
            case "code":
            case "vscode":
            case "vs code":
                TryAdd(local, @"Programs\Microsoft VS Code\Code.exe");
                TryAdd(programFiles, @"Microsoft VS Code\Code.exe");
                TryAdd(programFilesX86, @"Microsoft VS Code\Code.exe");
                break;
            case "notepad":
                TryAdd(windows, @"System32\notepad.exe");
                TryAdd(windows, @"notepad.exe");
                break;
            case "calc":
            case "calculator":
                TryAdd(windows, @"System32\calc.exe");
                break;
            case "taskmgr":
            case "task manager":
                TryAdd(windows, @"System32\Taskmgr.exe");
                break;
            case "explorer":
            case "file explorer":
                TryAdd(windows, "explorer.exe");
                break;
            case "op auto clicker":
            case "op autoclicker":
            case "autoclicker":
            case "auto clicker":
                TryAdd(roaming, @"OP Auto Clicker\AutoClicker.exe");
                TryAdd(local, @"Programs\OP Auto Clicker\AutoClicker.exe");
                break;
            case "spotify":
                TryAdd(roaming, @"Spotify\Spotify.exe");
                break;
            case "firefox":
                TryAdd(programFiles, @"Mozilla Firefox\firefox.exe");
                TryAdd(programFilesX86, @"Mozilla Firefox\firefox.exe");
                break;
            case "brave":
            case "brave browser":
                TryAdd(local, @"BraveSoftware\Brave-Browser\Application\brave.exe");
                TryAdd(programFiles, @"BraveSoftware\Brave-Browser\Application\brave.exe");
                TryAdd(programFilesX86, @"BraveSoftware\Brave-Browser\Application\brave.exe");
                break;
            case "opera":
                TryAdd(local, @"Programs\Opera\opera.exe");
                TryAdd(roaming, @"Opera Software\Opera Stable\opera.exe");
                break;
        }

        // Generic per-user / per-machine folder layout, e.g. "%LOCALAPPDATA%\Programs\<App>\<App>.exe".
        if (key.Length >= 3 && key.IndexOfAny(new[] { ' ', '\t' }) < 0)
        {
            var fileName = name + ".exe";
            TryAdd(local, @"Programs\" + name + "\\" + fileName);
            TryAdd(programFiles, name + "\\" + fileName);
            TryAdd(programFilesX86, name + "\\" + fileName);
        }
        return candidates;
    }

    private static List<string> FindDiscordExecutables(string local)
    {
        var found = new List<string>();
        if (string.IsNullOrWhiteSpace(local)) return found;
        var root = SafeCombine(local, "Discord");
        if (root is null || !Directory.Exists(root)) return found;
        try
        {
            foreach (var directory in Directory.EnumerateDirectories(root, "app-*").OrderByDescending(directory => directory, StringComparer.OrdinalIgnoreCase))
            {
                var exe = SafeCombine(directory, "Discord.exe");
                if (exe is not null && File.Exists(exe))
                {
                    found.Add(exe);
                    break;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
        }
        var plain = SafeCombine(root, "Discord.exe");
        if (plain is not null && File.Exists(plain)) found.Add(plain);
        return found;
    }

    private List<InstalledAppIconEntry> GetInstalledApps()
    {
        lock (_gate)
        {
            return _installedApps ??= LoadInstalledApps();
        }
    }

    private static List<InstalledAppIconEntry> LoadInstalledApps()
    {
        var entries = new List<InstalledAppIconEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Add(string? name, string? key)
        {
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(key)) return;
            var normalized = VoiceCommandText.Normalize(name);
            if (normalized.Length == 0 || !seen.Add(normalized)) return;
            entries.Add(new InstalledAppIconEntry(normalized, name.Trim(), key!));
        }

        try
        {
            foreach (var shortcut in AppLauncher.ListStartMenuApplications())
                Add(shortcut.Name, shortcut.ShortcutPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException or ArgumentException)
        {
        }

        foreach (var item in EnumerateAppsFolder())
        {
            var key = AppsFolderIconKey(item.Path);
            if (key is not null) Add(item.Name, key);
        }
        return entries;
    }

    private static string? AppsFolderIconKey(string? path)
    {
        var value = (path ?? string.Empty).Trim();
        if (value.Length == 0 || value.Contains("://", StringComparison.Ordinal)) return null;
        if (value.StartsWith(AppsFolderPrefix, StringComparison.OrdinalIgnoreCase)) return value;
        if (value.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) || value.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase)) return null;
        bool rooted;
        try { rooted = Path.IsPathRooted(value); }
        catch (ArgumentException) { rooted = false; }
        if (rooted) return File.Exists(value) ? value : null;
        return AppsFolderPrefix + value;
    }

    private static List<AppsFolderItem> EnumerateAppsFolder()
    {
        var entries = new List<AppsFolderItem>();
        object? shell = null;
        object? folder = null;
        object? items = null;
        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType is null) return entries;
            shell = Activator.CreateInstance(shellType);
            if (shell is null) return entries;
            dynamic shellApplication = shell;
            folder = shellApplication.Namespace("shell:AppsFolder");
            if (folder is null) return entries;
            dynamic appsFolder = folder;
            items = appsFolder.Items();
            if (items is null) return entries;
            foreach (object? item in (System.Collections.IEnumerable)items)
            {
                try
                {
                    if (item is null) continue;
                    dynamic folderItem = item;
                    var name = ((folderItem.Name as string) ?? string.Empty).Trim();
                    var path = ((folderItem.Path as string) ?? string.Empty).Trim();
                    if (name.Length > 0 && path.Length > 0) entries.Add(new AppsFolderItem(name, path));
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
        catch (Exception)
        {
            // Best effort: an unavailable shell AppsFolder falls back to Start Menu / EXE discovery.
        }
        finally
        {
            ReleaseComObject(items);
            ReleaseComObject(folder);
            ReleaseComObject(shell);
        }
        return entries;
    }

    private static void ReleaseComObject(object? value)
    {
        if (value is null || !System.Runtime.InteropServices.Marshal.IsComObject(value)) return;
        try { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(value); }
        catch (Exception) { }
    }

    private static string? MatchExact(IReadOnlyList<InstalledAppIconEntry> apps, IReadOnlyList<string> candidates)
    {
        foreach (var candidate in candidates)
        {
            foreach (var app in apps)
            {
                if (string.Equals(app.NormalizedName, candidate, StringComparison.Ordinal)) return app.Key;
            }
        }
        return null;
    }

    private static string? MatchFuzzy(IReadOnlyList<InstalledAppIconEntry> apps, IReadOnlyList<string> candidates)
    {
        foreach (var candidate in candidates)
        {
            if (candidate.Length < 4) continue;
            var words = candidate.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) continue;
            InstalledAppIconEntry? best = null;
            foreach (var app in apps)
            {
                var appWords = app.NormalizedName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var excluded = false;
                foreach (var word in appWords)
                {
                    if (FuzzyExcludedWords.Contains(word)) { excluded = true; break; }
                }
                if (excluded || !ContainsSequence(appWords, words)) continue;
                if (best is null || app.NormalizedName.Length < best.NormalizedName.Length) best = app;
            }
            if (best is not null) return best.Key;
        }
        return null;
    }

    private static bool ContainsSequence(string[] haystack, string[] needle)
    {
        if (needle.Length == 0 || needle.Length > haystack.Length) return false;
        for (var start = 0; start <= haystack.Length - needle.Length; start++)
        {
            var matches = true;
            for (var offset = 0; offset < needle.Length; offset++)
            {
                if (!string.Equals(haystack[start + offset], needle[offset], StringComparison.Ordinal))
                {
                    matches = false;
                    break;
                }
            }
            if (matches) return true;
        }
        return false;
    }
}

