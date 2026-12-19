using System.ComponentModel;
using System.Runtime.InteropServices;

namespace HexVoiceAssistant;

/// <summary>An installed app choice for the command editor, discovered from the Start Menu and the shell AppsFolder.</summary>
public sealed record InstalledAppChoice(string Name, string Target, string Source, IReadOnlyList<string> Aliases, string? ShortcutPath);

/// <summary>
/// Searches installed applications (Start Menu shortcuts and Store/MSIX apps registered in the shell AppsFolder)
/// for the in-app command editor. The list is only a picker: a Start Menu choice stores its shortcut path, a Store
/// app stores its <c>shell:AppsFolder\...</c> AUMID target, and no fuzzy matching happens when a command runs.
/// </summary>
public static class InstalledAppSearch
{
    public static IReadOnlyList<InstalledAppChoice> Discover()
    {
        var defaults = ConfigStore.LoadEmbeddedCatalog().Entries;
        var defaultByPhrase = new Dictionary<string, AppEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in defaults)
        {
            AddDefaultPhrase(defaultByPhrase, entry.Name, entry);
            foreach (var alias in entry.Aliases) AddDefaultPhrase(defaultByPhrase, alias, entry);
        }

        var choices = new List<InstalledAppChoice>();
        var seenNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var shortcut in AppLauncher.ListStartMenuApplications())
        {
            var normalizedName = VoiceCommandText.Normalize(shortcut.Name);
            if (normalizedName.Length == 0 || !seenNames.Add(normalizedName)) continue;
            choices.Add(new InstalledAppChoice(shortcut.Name, shortcut.ShortcutPath, "Start Menu", AliasesFor(shortcut.Name, defaultByPhrase), shortcut.ShortcutPath));
        }

        foreach (var storeApp in AppLauncher.ListStoreApplications())
        {
            // Start Menu shortcuts were added first, so a Store app with the same normalized name is skipped and
            // the shortcut stays the launch target. Store apps have no shortcut to launch: Target is the AUMID
            // shell:AppsFolder\... target that AppLauncher.TryOpen passes to ShellExecute.
            var normalizedName = VoiceCommandText.Normalize(storeApp.Name);
            if (normalizedName.Length == 0 || !seenNames.Add(normalizedName)) continue;
            choices.Add(new InstalledAppChoice(storeApp.Name, storeApp.Target, "Store app", AliasesFor(storeApp.Name, defaultByPhrase), null));
        }
        return choices.OrderBy(choice => choice.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static IReadOnlyList<InstalledAppChoice> Search(string? query, int limit = 60) => Search(Discover(), query, limit);

    /// <summary>
    /// Filters a pre-discovered list, so typing in the editor does not re-scan installed apps. An empty query returns
    /// every app (the picker list scrolls) regardless of <paramref name="limit"/>; a non-empty query returns at most
    /// <paramref name="limit"/> ranked matches.
    /// </summary>
    public static IReadOnlyList<InstalledAppChoice> Search(IReadOnlyList<InstalledAppChoice> all, string? query, int limit = 60)
    {
        var normalized = VoiceCommandText.Normalize(query);
        if (normalized.Length == 0) return all.ToArray();
        limit = Math.Clamp(limit, 1, 200);
        var words = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        var ranked = new List<(InstalledAppChoice Choice, int Rank)>();
        foreach (var choice in all)
        {
            var rank = Rank(choice, normalized, words);
            if (rank is not null) ranked.Add((choice, rank.Value));
        }
        return ranked
            .OrderBy(item => item.Rank)
            .ThenBy(item => item.Choice.Name, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .Select(item => item.Choice)
            .ToArray();
    }

    /// <summary>Suggests a process name for "close &lt;phrase&gt;" from the chosen app or target; null when unsure.</summary>
    public static string? SuggestProcessName(InstalledAppChoice choice)
    {
        if (!string.IsNullOrWhiteSpace(choice.ShortcutPath))
        {
            var resolved = TryResolveShortcutTarget(choice.ShortcutPath);
            var fromShortcut = SuggestProcessNameForTarget(resolved);
            if (!string.IsNullOrEmpty(fromShortcut)) return fromShortcut;
        }
        return SuggestProcessNameForTarget(choice.Target);
    }

    /// <summary>Derives a process name from an EXE path or single executable name; clears URLs, folders, and shell targets.</summary>
    public static string? SuggestProcessNameForTarget(string? target)
    {
        var text = (target ?? string.Empty).Trim().Trim('"');
        if (text.Length == 0) return null;
        if (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase)) return null;
        try { text = Environment.ExpandEnvironmentVariables(text); } catch (ArgumentException) { }
        if (Directory.Exists(text)) return null;
        var extension = Path.GetExtension(text);
        if (extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || extension.Equals(".url", StringComparison.OrdinalIgnoreCase)) return null;
        if (extension.Length > 0 && !extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        var name = Path.GetFileNameWithoutExtension(text);
        if (string.IsNullOrWhiteSpace(name)) return null;
        if (string.Equals(name, "explorer", StringComparison.OrdinalIgnoreCase)) return null;
        if (name.IndexOfAny(new[] { ' ', '\t', '\r', '\n' }) >= 0 && extension.Length == 0) return null;
        return name.Trim();
    }

    private static int? Rank(InstalledAppChoice choice, string query, string[] words)
    {
        var name = VoiceCommandText.Normalize(choice.Name);
        if (name == query) return 0;
        if (name.StartsWith(query, StringComparison.Ordinal)) return 1;
        var nameWords = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 0 && words.All(word => nameWords.Contains(word))) return 2;
        if (name.Contains(query, StringComparison.Ordinal)) return 3;
        var bestAlias = int.MaxValue;
        foreach (var alias in choice.Aliases)
        {
            var normalizedAlias = VoiceCommandText.Normalize(alias);
            if (normalizedAlias.Length == 0) continue;
            if (normalizedAlias == query) bestAlias = Math.Min(bestAlias, 4);
            else if (normalizedAlias.StartsWith(query, StringComparison.Ordinal)) bestAlias = Math.Min(bestAlias, 5);
            else if (normalizedAlias.Contains(query, StringComparison.Ordinal)) bestAlias = Math.Min(bestAlias, 6);
            else
            {
                var aliasWords = normalizedAlias.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (words.Length > 0 && words.All(word => aliasWords.Contains(word))) bestAlias = Math.Min(bestAlias, 6);
            }
        }
        return bestAlias == int.MaxValue ? null : bestAlias;
    }

    private static string[] AliasesFor(string name, Dictionary<string, AppEntry> defaultByPhrase)
    {
        var aliases = new List<string>();
        if (defaultByPhrase.TryGetValue(VoiceCommandText.Normalize(name), out var matchedDefault))
        {
            if (!string.Equals(matchedDefault.Name, name, StringComparison.OrdinalIgnoreCase)) aliases.Add(matchedDefault.Name);
            foreach (var alias in matchedDefault.Aliases) aliases.Add(alias);
        }
        return aliases
            .Where(alias => !string.IsNullOrWhiteSpace(alias))
            .Select(alias => alias.Trim())
            .Where(alias => !string.Equals(alias, name, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static void AddDefaultPhrase(Dictionary<string, AppEntry> map, string phrase, AppEntry entry)
    {
        var key = VoiceCommandText.Normalize(phrase);
        if (key.Length > 0 && !map.ContainsKey(key)) map[key] = entry;
    }

    private static string? TryResolveShortcutTarget(string shortcutPath)
    {
        try
        {
            if (!File.Exists(shortcutPath) || !shortcutPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return null;
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null) return null;
            dynamic? shell = Activator.CreateInstance(shellType);
            if (shell is null) return null;
            dynamic shortcut = shell.CreateShortcut(shortcutPath);
            string target = (shortcut.TargetPath as string) ?? string.Empty;
            return target.Trim().Length == 0 ? null : target;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or MissingMethodException or NotSupportedException or UnauthorizedAccessException or IOException or ArgumentException)
        {
            return null;
        }
    }
}
