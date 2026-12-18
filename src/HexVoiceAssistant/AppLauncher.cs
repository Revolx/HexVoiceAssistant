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

    private static string? FindStartMenuShortcut(IEnumerable<string> names)
    {
        var wanted = names
            .Select(VoiceCommandText.Normalize)
            .Where(name => name.Length > 0)
            .ToHashSet(StringComparer.Ordinal);
        if (wanted.Count == 0) return null;

        foreach (var folder in new[] { Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.CommonStartMenu })
        {
            var root = Environment.GetFolderPath(folder);
            if (string.IsNullOrEmpty(root)) continue;
            var programs = Path.Combine(root, "Programs");
            if (!Directory.Exists(programs)) continue;

            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                MatchCasing = MatchCasing.CaseInsensitive,
            };
            try
            {
                foreach (var file in Directory.EnumerateFiles(programs, "*", options))
                {
                    var extension = Path.GetExtension(file);
                    if (!extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase) &&
                        !extension.Equals(".url", StringComparison.OrdinalIgnoreCase)) continue;
                    var shortcutName = VoiceCommandText.Normalize(Path.GetFileNameWithoutExtension(file));
                    if (wanted.Contains(shortcutName)) return file;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Keep searching the other Start Menu location.
            }
        }
        return null;
    }
}
