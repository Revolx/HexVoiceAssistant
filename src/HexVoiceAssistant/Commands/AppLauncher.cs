using System.ComponentModel;
using System.Diagnostics;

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

    /// <summary>A Start Menu shortcut discovered for an "open ..." request that was not in applications.json.</summary>
    public sealed record StartMenuApplication(string Name, string ShortcutPath);

    /// <summary>
    /// Finds an installed app by an exact Start Menu shortcut name. Filler words such as "browser" or "app" are
    /// ignored, so "Brave Browser" resolves the "Brave" shortcut and "Discord Canary" resolves its own shortcut.
    /// This is deliberately not a fuzzy search: unmatched requests must not launch an arbitrary installed app.
    /// </summary>
    public static StartMenuApplication? FindStartMenuApplication(string? requested)
    {
        var wanted = VoiceCommandText.Normalize(requested);
        var wantedCore = StartMenuCoreWords(wanted);
        if (wanted.Length == 0 || wantedCore.Count == 0) return null;

        StartMenuApplication? coreMatch = null;
        foreach (var shortcut in EnumerateStartMenuShortcuts())
        {
            var shortcutName = Path.GetFileNameWithoutExtension(shortcut);
            var normalized = VoiceCommandText.Normalize(shortcutName);
            if (normalized.Length == 0) continue;
            if (normalized == wanted) return new StartMenuApplication(shortcutName, shortcut);

            var shortcutCore = StartMenuCoreWords(normalized);
            if (coreMatch is null && shortcutCore.Count > 0 && shortcutCore.SequenceEqual(wantedCore))
                coreMatch = new StartMenuApplication(shortcutName, shortcut);
        }
        return coreMatch;
    }

    /// <summary>Opens an installed app by exact Start Menu name. Returns false with no error when nothing matched.</summary>
    public static bool TryOpenStartMenuApp(string? requested, out string matchedName, out string? error)
    {
        error = null;
        matchedName = string.Empty;
        var match = FindStartMenuApplication(requested);
        if (match is null) return false;
        matchedName = match.Name;
        try
        {
            StartWithShell(match.ShortcutPath);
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
            if (wanted.Contains(shortcutName)) return file;
        }
        return null;
    }

    private static List<string> StartMenuCoreWords(string normalized) =>
        normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(word => !StartMenuFillerWords.Contains(word)).ToList();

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
