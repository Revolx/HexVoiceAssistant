using System.Text.RegularExpressions;

namespace HexVoiceAssistant;

/// <summary>One editable command mapping: phrase(s) that launch a target, optionally closing processes too.</summary>
public sealed record CommandMapping(string Name, string Target, IReadOnlyList<string> Aliases, IReadOnlyList<string> ProcessNames);

/// <summary>
/// In-app command editing over applications.json. Everything the editor writes is normalized, checked for
/// duplicates, validated by the same catalog loader the assistant uses, and atomically replaced on disk.
/// </summary>
public static class CommandMappings
{
    public const int MaxPhraseLength = 80;
    public const int MaxTargetLength = 1024;
    public const int MaxProcessLength = 80;
    public const int MaxAliases = 20;
    public const int MaxProcesses = 20;

    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex LeadingAction = new(@"^(?:open\s+up|open|launch|start|run|bring\s+up|fire\s+up|load|close|quit|exit|shut\s+down)(?:\s+|$)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly string[] ActionOnlyPhrases = { "open", "open up", "launch", "start", "run", "bring up", "fire up", "load", "close", "quit", "exit", "shut down" };
    private static readonly string[] ScriptExtensions = { ".ps1", ".bat", ".cmd" };

    /// <summary>Lists the current mappings in file order. Throws InvalidDataException when the file is invalid.</summary>
    public static IReadOnlyList<CommandMapping> List() => FromConfig(LoadValidatedConfig());

    /// <summary>
    /// Lists the mappings the tier may use, in file order: the first 20 configured applications on free, every saved
    /// entry on Pro. 0.44: this is what the Commands page lists and counts; the remaining saved entries stay in the
    /// file untouched and become visible when Pro is unlocked. Throws InvalidDataException when the file is invalid.
    /// </summary>
    public static IReadOnlyList<CommandMapping> ListForTier(bool isPro) =>
        FreeTierPolicy.EffectiveApplications(List(), isPro);

    /// <summary>Builds a normalized, field-validated draft from raw editor text.</summary>
    public static CommandMapping CreateDraft(string? phrase, string? aliasesText, string? target, string? processesText) =>
        NormalizeDraft(phrase, SplitList(aliasesText), target, SplitList(processesText));

    /// <summary>Normalizes and field-validates a draft without checking conflicts or saving.</summary>
    public static CommandMapping NormalizeDraft(string? phrase, IEnumerable<string>? aliases, string? target, IEnumerable<string>? processes)
    {
        var name = NormalizePhrase(phrase);
        if (name.Length == 0) throw new InvalidDataException("Enter a phrase for this command, for example \"open Brave\" or \"my browser\".");
        if (IsActionOnly(name)) throw new InvalidDataException("Add the app or thing after the action word, for example \"Brave\" rather than just \"open\".");
        if (name.Length > MaxPhraseLength) throw new InvalidDataException($"Keep the phrase under {MaxPhraseLength} characters.");

        var cleanTarget = (target ?? string.Empty).Trim();
        if (cleanTarget.Length == 0) throw new InvalidDataException("Choose an app or enter what the command should open.");
        if (cleanTarget.Length > MaxTargetLength) throw new InvalidDataException($"Keep what to open under {MaxTargetLength} characters.");
        if (HasControlCharacters(cleanTarget)) throw new InvalidDataException("What to open contains characters that are not allowed.");
        EnsureTargetIsAllowed(name, cleanTarget);

        var cleanAliases = new List<string>();
        var seenAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in aliases ?? Array.Empty<string>())
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var alias = NormalizePhrase(raw);
            if (alias.Length == 0 || IsActionOnly(alias))
                throw new InvalidDataException("Each extra phrase needs the app or thing after the action word, for example \"my browser\".");
            if (alias.Length > MaxPhraseLength) throw new InvalidDataException($"Keep each extra phrase under {MaxPhraseLength} characters.");
            if (string.Equals(alias, name, StringComparison.OrdinalIgnoreCase)) continue;
            if (!seenAliases.Add(alias)) continue;
            cleanAliases.Add(alias);
            if (cleanAliases.Count > MaxAliases) throw new InvalidDataException($"Use at most {MaxAliases} extra phrases per command.");
        }

        var cleanProcesses = new List<string>();
        var seenProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in processes ?? Array.Empty<string>())
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var process = NormalizeProcessName(raw);
            if (process.Length == 0) continue;
            if (process.Length > MaxProcessLength) throw new InvalidDataException($"Keep each process name under {MaxProcessLength} characters.");
            if (HasControlCharacters(process)) throw new InvalidDataException("A process name contains characters that are not allowed.");
            if (!seenProcesses.Add(process)) continue;
            cleanProcesses.Add(process);
            if (cleanProcesses.Count > MaxProcesses) throw new InvalidDataException($"Use at most {MaxProcesses} process names per command.");
        }

        return new CommandMapping(name, cleanTarget, cleanAliases, cleanProcesses);
    }

    /// <summary>Filters commands by any token appearing in the name, target, aliases, or close process names.</summary>
    public static IReadOnlyList<CommandMapping> Filter(IEnumerable<CommandMapping> mappings, string? query)
    {
        var items = mappings.ToArray();
        var text = (query ?? string.Empty).Trim();
        if (text.Length == 0) return items;
        var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return items.Where(mapping => tokens.All(token =>
                new[] { mapping.Name, mapping.Target }.Concat(mapping.Aliases).Concat(mapping.ProcessNames)
                    .Any(value => value.Contains(token, StringComparison.OrdinalIgnoreCase))))
            .ToArray();
    }

    /// <summary>Adds a command, rejecting duplicate phrases and invalid targets before writing.</summary>
    public static CommandMapping Add(CommandMapping draft)
    {
        var mappings = List().ToList();
        // 0.44 defense in depth: the free 20-application cap is enforced here too, not only by the Add command
        // button. A hand-edited file with more than 20 entries cannot grow further until Pro is unlocked.
        if (!FreeTierPolicy.CanAddApplication(mappings.Count, ProEntitlement.IsPro))
            throw new InvalidDataException(FreeTierPolicy.ApplicationLimitDialogMessage(mappings.Count));
        var normalized = NormalizeDraft(draft.Name, draft.Aliases, draft.Target, draft.ProcessNames);
        EnsureNoConflicts(normalized, mappings, ignoreIndex: null);
        mappings.Add(normalized);
        ConfigStore.SaveConfig(BuildConfig(mappings));
        return normalized;
    }

    /// <summary>Replaces an existing command (optionally renaming it) without reordering the rest.</summary>
    public static CommandMapping Update(string originalName, CommandMapping draft)
    {
        var mappings = List().ToList();
        var index = FindIndex(mappings, originalName);
        if (index < 0) throw new InvalidDataException("That command no longer exists. Close this dialog and refresh the list.");
        var normalized = NormalizeDraft(draft.Name, draft.Aliases, draft.Target, draft.ProcessNames);
        EnsureNoConflicts(normalized, mappings, ignoreIndex: index);
        mappings[index] = normalized;
        ConfigStore.SaveConfig(BuildConfig(mappings));
        return normalized;
    }

    /// <summary>Removes a command. The last command is kept so applications.json always stays loadable.</summary>
    public static void Delete(string name)
    {
        var mappings = List().ToList();
        var index = FindIndex(mappings, name);
        if (index < 0) throw new InvalidDataException("That command no longer exists. Refresh the list and try again.");
        if (mappings.Count <= 1) throw new InvalidDataException("Keep at least one command. Add another before removing the last one.");
        mappings.RemoveAt(index);
        ConfigStore.SaveConfig(BuildConfig(mappings));
    }

    /// <summary>Replaces the user command file with the shipped defaults (also recovers a hand-corrupted file).</summary>
    public static void ResetToDefaults()
    {
        var defaults = ConfigStore.ParseConfig(ConfigStore.GetEmbeddedJson());
        ConfigStore.SaveConfig(defaults);
    }

    /// <summary>Strips launch/close action words and normalizes whitespace, keeping the app/thing the user says.</summary>
    public static string NormalizePhrase(string? phrase)
    {
        var text = Whitespace.Replace((phrase ?? string.Empty).Trim(), " ");
        // "open up Brave" and "open Brave" both store "Brave"; matching strips these action words too.
        for (var i = 0; i < 3; i++)
        {
            var match = LeadingAction.Match(text);
            if (!match.Success) break;
            var rest = text[match.Length..].Trim();
            if (rest.Length == 0) break;
            text = rest;
        }
        return text.Trim();
    }

    /// <summary>Splits comma/semicolon/newline separated editor text into trimmed non-empty items.</summary>
    public static IReadOnlyList<string> SplitList(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Array.Empty<string>();
        return text.Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(item => item.Length > 0)
            .ToArray();
    }

    public static string NormalizeProcessName(string? value)
    {
        var process = (value ?? string.Empty).Trim().Trim('"');
        if (process.Length == 0) return string.Empty;
        try
        {
            process = Path.GetFileName(process);
        }
        catch (ArgumentException)
        {
            // Leave unusual input as typed; validation reports control characters.
        }
        if (process.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) process = process[..^4];
        return process.Trim();
    }

    internal static IReadOnlyList<CommandMapping> FromConfig(AppConfig config)
    {
        var mappings = new List<CommandMapping>();
        foreach (var pair in config.Applications ?? new Dictionary<string, string>())
        {
            var name = (pair.Key ?? string.Empty).Trim();
            var target = (pair.Value ?? string.Empty).Trim();
            var aliases = config.Aliases is not null && config.Aliases.TryGetValue(pair.Key ?? string.Empty, out var configuredAliases)
                ? configuredAliases.Where(alias => !string.IsNullOrWhiteSpace(alias)).Select(alias => alias.Trim()).ToArray()
                : Array.Empty<string>();
            var processes = config.Processes is not null && config.Processes.TryGetValue(pair.Key ?? string.Empty, out var configuredProcesses)
                ? configuredProcesses.Where(process => !string.IsNullOrWhiteSpace(process)).Select(process => process.Trim()).ToArray()
                : Array.Empty<string>();
            mappings.Add(new CommandMapping(name, target, aliases, processes));
        }
        return mappings;
    }

    internal static AppConfig BuildConfig(IReadOnlyList<CommandMapping> mappings)
    {
        var config = new AppConfig();
        foreach (var mapping in mappings)
        {
            config.Applications[mapping.Name] = mapping.Target;
            if (mapping.Aliases.Count > 0) config.Aliases[mapping.Name] = mapping.Aliases.ToList();
            if (mapping.ProcessNames.Count > 0) config.Processes[mapping.Name] = mapping.ProcessNames.ToList();
        }
        return config;
    }

    private static AppConfig LoadValidatedConfig()
    {
        var config = ConfigStore.LoadConfig();
        _ = new AppCatalog(config);
        return config;
    }

    private static int FindIndex(IReadOnlyList<CommandMapping> mappings, string name)
    {
        for (var i = 0; i < mappings.Count; i++)
        {
            if (string.Equals(mappings[i].Name, (name ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase)) return i;
        }
        return -1;
    }

    private static void EnsureNoConflicts(CommandMapping candidate, IReadOnlyList<CommandMapping> existing, int? ignoreIndex)
    {
        var candidatePhrases = new[] { candidate.Name }.Concat(candidate.Aliases).Select(VoiceCommandText.Normalize).Where(text => text.Length > 0).ToArray();
        for (var i = 0; i < existing.Count; i++)
        {
            if (ignoreIndex is not null && i == ignoreIndex.Value) continue;
            var other = existing[i];
            var otherPhrases = new[] { other.Name }.Concat(other.Aliases).Select(VoiceCommandText.Normalize).Where(text => text.Length > 0).ToArray();
            if (candidatePhrases.Any(phrase => otherPhrases.Contains(phrase)))
                throw new InvalidDataException($"That phrase is already used by \"{other.Name}\". Pick another phrase, or edit \"{other.Name}\" instead.");
        }
    }

    private static bool IsActionOnly(string phrase) => ActionOnlyPhrases.Contains(phrase, StringComparer.OrdinalIgnoreCase);

    private static bool HasControlCharacters(string text) => text.Any(char.IsControl);

    private static void EnsureTargetIsAllowed(string appName, string target)
    {
        var isShellTarget = target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                            target.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                            target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) ||
                            target.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase);
        if (isShellTarget) return;
        string extension;
        try { extension = Path.GetExtension(target); }
        catch (ArgumentException) { return; }
        if (ScriptExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException($"For safety, commands can open apps, shortcuts, folders, URLs, and shell targets, not script files ({extension}).");
    }
}
