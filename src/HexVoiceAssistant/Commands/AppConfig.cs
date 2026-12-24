using System.Text.Json.Serialization;

namespace HexVoiceAssistant;

public sealed class AppConfig
{
    [JsonPropertyName("applications")] public Dictionary<string, string> Applications { get; set; } = new();
    [JsonPropertyName("aliases")] public Dictionary<string, List<string>> Aliases { get; set; } = new();
    [JsonPropertyName("processes")] public Dictionary<string, List<string>> Processes { get; set; } = new();
}

public sealed record AppEntry(string Name, string Target, IReadOnlyList<string> Aliases, IReadOnlyList<string> ProcessNames);

public sealed class AppCatalog
{
    private const double FuzzyMatchThreshold = 0.66;

    private static readonly HashSet<string> NoiseWords = new(StringComparer.Ordinal)
    {
        "the",
        "app",
        "application",
        "program",
        "please",
    };

    private static readonly string[] ScriptExtensions = { ".ps1", ".bat", ".cmd" };
    private readonly List<AppEntry> _entries;

    /// <summary>
    /// Builds a catalog from the configured applications. Every saved entry is validated, but only the first
    /// <paramref name="maxEntries"/> entries become usable when a limit is supplied (0.44: free tier = 20).
    /// The parameterless constructor keeps the full catalog for validation and Pro callers.
    /// </summary>
    public AppCatalog(AppConfig config, int? maxEntries = null)
    {
        var applications = config.Applications ?? throw new InvalidDataException("The applications section is missing.");
        if (applications.Count == 0) throw new InvalidDataException("The applications section is empty.");

        var limit = maxEntries is null ? int.MaxValue : Math.Max(0, maxEntries.Value);
        _entries = new List<AppEntry>();
        foreach (var pair in applications)
        {
            if (string.IsNullOrWhiteSpace(pair.Key)) throw new InvalidDataException("An application has an empty name.");
            if (string.IsNullOrWhiteSpace(pair.Value)) throw new InvalidDataException($"Application '{pair.Key}' has no target.");

            var target = pair.Value.Trim();
            EnsureTargetIsAllowed(pair.Key, target);
            // Validate every saved entry, but beyond the tier limit only validate: the entry is not selectable,
            // not visible in Commands, and not reachable by voice on the free tier.
            if (_entries.Count >= limit) continue;

            var aliases = config.Aliases is not null && config.Aliases.TryGetValue(pair.Key, out var configuredAliases)
                ? configuredAliases.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()).ToArray()
                : Array.Empty<string>();
            var processNames = config.Processes is not null && config.Processes.TryGetValue(pair.Key, out var configuredProcesses)
                ? configuredProcesses.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToArray()
                : Array.Empty<string>();

            _entries.Add(new AppEntry(pair.Key.Trim(), target, aliases, processNames));
        }
    }

    public IReadOnlyList<AppEntry> Entries => _entries;

    public AppEntry? Resolve(string? requested)
    {
        var wanted = VoiceCommandText.Normalize(requested);
        if (wanted.Length == 0) return null;

        foreach (var entry in _entries)
        {
            if (VoiceCommandText.Normalize(entry.Name) == wanted) return entry;
            foreach (var alias in entry.Aliases)
            {
                if (VoiceCommandText.Normalize(alias) == wanted) return entry;
            }
        }

        var wantedWords = CoreWords(wanted);
        if (wantedWords.Count == 0) return null;

        AppEntry? best = null;
        var bestScore = 0d;
        foreach (var entry in _entries)
        {
            foreach (var candidateName in new[] { entry.Name }.Concat(entry.Aliases))
            {
                var candidateWords = CoreWords(VoiceCommandText.Normalize(candidateName));
                if (candidateWords.Count == 0) continue;
                var common = wantedWords.Count(word => candidateWords.Contains(word));
                var score = (double)common / Math.Max(wantedWords.Count, candidateWords.Count);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = entry;
                }
            }
        }

        return bestScore >= FuzzyMatchThreshold ? best : null;
    }

    private static List<string> CoreWords(string normalized) =>
        normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(word => !NoiseWords.Contains(word)).ToList();

    private static void EnsureTargetIsAllowed(string appName, string target)
    {
        var isShellTarget = target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                            target.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                            target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) ||
                            target.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase);
        if (isShellTarget) return;

        var extension = Path.GetExtension(target);
        if (ScriptExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Application '{appName}' points to a script ({extension}). Only executables, shortcuts, and shell targets are allowed.");
        }
    }
}
