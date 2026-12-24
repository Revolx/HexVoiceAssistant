using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace HexVoiceAssistant;

/// <summary>
/// A named chain of existing voice commands, triggered by one or more exact phrases. Persisted in
/// <c>routines.json</c> under <see cref="AppPaths.DataRoot"/> by <see cref="RoutineStore"/>.
/// </summary>
public sealed record VoiceRoutine(string Name, IReadOnlyList<string> Phrases, IReadOnlyList<string> Steps);

/// <summary>Limits enforced by <see cref="RoutineValidator"/> and the routine editor.</summary>
public static class RoutineLimits
{
    public const int MinNameLength = 1;
    public const int MaxNameLength = 60;
    public const int MinPhrases = 1;
    public const int MaxPhrases = 10;
    public const int MinSteps = 1;
    public const int MaxSteps = 15;
    public const int MaxPhraseLength = 120;
    public const int MaxStepLength = 120;
}

/// <summary>
/// Validation and trimming for routine drafts. Add/Edit uses <see cref="TryCreateDraft"/> before anything is
/// written, so bad input never reaches <see cref="RoutineStore.Save"/>. Steps are only checked structurally here;
/// they are executed later through the app's existing voice command pipeline (built-ins, catalog, custom phrases).
/// </summary>
public static class RoutineValidator
{
    /// <summary>Trims the name, every phrase and every step. Does not validate limits.</summary>
    public static VoiceRoutine Normalize(VoiceRoutine? routine)
    {
        if (routine is null)
            return new VoiceRoutine(string.Empty, Array.Empty<string>(), Array.Empty<string>());
        return new VoiceRoutine(
            (routine.Name ?? string.Empty).Trim(),
            (routine.Phrases ?? Array.Empty<string>()).Select(phrase => (phrase ?? string.Empty).Trim()).ToArray(),
            (routine.Steps ?? Array.Empty<string>()).Select(step => (step ?? string.Empty).Trim()).ToArray());
    }

    /// <summary>Validates one routine's name, triggers and steps (including duplicate triggers within it).</summary>
    public static bool TryValidate(VoiceRoutine? routine, out string error) =>
        TryValidate(routine, existing: null, out error, ignoreIndex: -1);

    /// <summary>
    /// Validates one routine, optionally against the other routines that are already stored. Trigger phrases must be
    /// unique after the app's case/whitespace/punctuation normalization, both within the routine and across the list.
    /// Pass <paramref name="ignoreIndex"/> when editing so the routine keeps its own phrases.
    /// </summary>
    public static bool TryValidate(VoiceRoutine? routine, IReadOnlyList<VoiceRoutine>? existing, out string error, int ignoreIndex = -1)
    {
        error = string.Empty;
        if (routine is null)
        {
            error = "A routine is required.";
            return false;
        }

        var name = (routine.Name ?? string.Empty).Trim();
        if (name.Length < RoutineLimits.MinNameLength)
        {
            error = "Enter a routine name.";
            return false;
        }
        if (name.Length > RoutineLimits.MaxNameLength)
        {
            error = $"Routine name must be {RoutineLimits.MaxNameLength} characters or fewer.";
            return false;
        }
        if (name.IndexOfAny(new[] { '\r', '\n' }) >= 0)
        {
            error = "Routine name must be a single line.";
            return false;
        }

        var phrases = routine.Phrases ?? Array.Empty<string>();
        if (phrases.Count < RoutineLimits.MinPhrases)
        {
            error = "Add at least one trigger phrase.";
            return false;
        }
        if (phrases.Count > RoutineLimits.MaxPhrases)
        {
            error = $"A routine can have at most {RoutineLimits.MaxPhrases} trigger phrases.";
            return false;
        }

        var seenPhrases = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < phrases.Count; i++)
        {
            var trimmed = (phrases[i] ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                error = $"Trigger phrase {i + 1} is empty.";
                return false;
            }
            if (trimmed.Length > RoutineLimits.MaxPhraseLength)
            {
                error = $"Trigger phrase {i + 1} must be {RoutineLimits.MaxPhraseLength} characters or fewer.";
                return false;
            }
            var normalized = VoiceCommandText.Normalize(trimmed);
            if (normalized.Length == 0)
            {
                error = $"Trigger phrase {i + 1} must contain at least one letter or number.";
                return false;
            }
            if (!seenPhrases.Add(normalized))
            {
                error = $"Trigger phrase {i + 1} repeats another trigger phrase in this routine (\"{trimmed}\").";
                return false;
            }

            if (existing is null) continue;
            for (var e = 0; e < existing.Count; e++)
            {
                if (e == ignoreIndex) continue;
                var other = existing[e];
                if (other is null) continue;
                var otherPhrases = other.Phrases ?? Array.Empty<string>();
                for (var p = 0; p < otherPhrases.Count; p++)
                {
                    var otherPhrase = otherPhrases[p] ?? string.Empty;
                    if (!string.Equals(VoiceCommandText.Normalize(otherPhrase), normalized, StringComparison.Ordinal)) continue;
                    var otherName = (other.Name ?? string.Empty).Trim();
                    error = $"Trigger phrase \"{trimmed}\" is already used by routine \"{otherName}\".";
                    return false;
                }
            }
        }

        var steps = routine.Steps ?? Array.Empty<string>();
        if (steps.Count < RoutineLimits.MinSteps)
        {
            error = "Add at least one step.";
            return false;
        }
        if (steps.Count > RoutineLimits.MaxSteps)
        {
            error = $"A routine can have at most {RoutineLimits.MaxSteps} steps.";
            return false;
        }

        for (var i = 0; i < steps.Count; i++)
        {
            var trimmed = (steps[i] ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                error = $"Step {i + 1} is empty.";
                return false;
            }
            if (trimmed.Length > RoutineLimits.MaxStepLength)
            {
                error = $"Step {i + 1} must be {RoutineLimits.MaxStepLength} characters or fewer.";
                return false;
            }
            if (VoiceCommandText.Normalize(trimmed).Length == 0)
            {
                error = $"Step {i + 1} must contain at least one letter or number.";
                return false;
            }
        }

        return true;
    }

    /// <summary>Validates an ordered set of routines, including duplicate trigger phrases between routines.</summary>
    public static bool TryValidateAll(IEnumerable<VoiceRoutine>? routines, out string error)
    {
        error = string.Empty;
        if (routines is null)
        {
            error = "No routines were provided.";
            return false;
        }

        var earlier = new List<VoiceRoutine>();
        foreach (var routine in routines)
        {
            if (!TryValidate(routine, earlier, out error)) return false;
            earlier.Add(routine);
        }
        return true;
    }

    /// <summary>
    /// Parses the trigger-phrase field: phrases may be separated by commas, semicolons or new lines. Blank pieces
    /// are ignored; each remaining phrase is trimmed and checked for length, uniqueness and a normalizable value.
    /// </summary>
    public static bool TryParsePhrases(string? text, out IReadOnlyList<string> phrases, out string error)
    {
        error = string.Empty;
        phrases = Array.Empty<string>();
        var pieces = (text ?? string.Empty).Split(new[] { ',', ';', '\r', '\n' }, StringSplitOptions.None);
        var parsed = new List<string>();
        foreach (var piece in pieces)
        {
            var trimmed = piece.Trim();
            if (trimmed.Length > 0) parsed.Add(trimmed);
        }

        if (parsed.Count < RoutineLimits.MinPhrases)
        {
            error = "Add at least one trigger phrase. Separate phrases with commas or new lines.";
            return false;
        }
        if (parsed.Count > RoutineLimits.MaxPhrases)
        {
            error = $"A routine can have at most {RoutineLimits.MaxPhrases} trigger phrases (found {parsed.Count}).";
            return false;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < parsed.Count; i++)
        {
            var phrase = parsed[i];
            if (phrase.Length > RoutineLimits.MaxPhraseLength)
            {
                error = $"Trigger phrase {i + 1} must be {RoutineLimits.MaxPhraseLength} characters or fewer.";
                return false;
            }
            var normalized = VoiceCommandText.Normalize(phrase);
            if (normalized.Length == 0)
            {
                error = $"Trigger phrase {i + 1} must contain at least one letter or number.";
                return false;
            }
            if (!seen.Add(normalized))
            {
                error = $"Trigger phrase {i + 1} repeats another trigger phrase in this routine (\"{phrase}\").";
                return false;
            }
        }

        phrases = parsed.AsReadOnly();
        return true;
    }

    /// <summary>
    /// Parses the steps field: exactly one voice command per line, in order. Blank lines are ignored; commas and
    /// semicolons stay part of the step. Repeating a step is allowed (for example two identical volume steps).
    /// </summary>
    public static bool TryParseSteps(string? text, out IReadOnlyList<string> steps, out string error)
    {
        error = string.Empty;
        steps = Array.Empty<string>();
        var lines = (text ?? string.Empty).Split(new[] { '\r', '\n' }, StringSplitOptions.None);
        var parsed = new List<string>();
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (trimmed.Length > 0) parsed.Add(trimmed);
        }

        if (parsed.Count < RoutineLimits.MinSteps)
        {
            error = "Add at least one step. Put one voice command on each line.";
            return false;
        }
        if (parsed.Count > RoutineLimits.MaxSteps)
        {
            error = $"A routine can have at most {RoutineLimits.MaxSteps} steps (found {parsed.Count}).";
            return false;
        }

        for (var i = 0; i < parsed.Count; i++)
        {
            var step = parsed[i];
            if (step.Length > RoutineLimits.MaxStepLength)
            {
                error = $"Step {i + 1} must be {RoutineLimits.MaxStepLength} characters or fewer.";
                return false;
            }
            if (VoiceCommandText.Normalize(step).Length == 0)
            {
                error = $"Step {i + 1} must contain at least one letter or number.";
                return false;
            }
        }

        steps = parsed.AsReadOnly();
        return true;
    }

    /// <summary>
    /// Parses the editor's three fields into a trimmed, validated draft. Does not touch the store; the dialog passes
    /// the result to its save callback only when this returns true. Cross-routine duplicate triggers are checked by
    /// <see cref="TryValidate(VoiceRoutine?, IReadOnlyList{VoiceRoutine}?, out string, int)"/> when saving.
    /// </summary>
    public static bool TryCreateDraft(string? name, string? phrasesText, string? stepsText, out VoiceRoutine? routine, out string error)
    {
        routine = null;
        error = string.Empty;
        var trimmedName = (name ?? string.Empty).Trim();
        if (trimmedName.Length < RoutineLimits.MinNameLength)
        {
            error = "Enter a routine name.";
            return false;
        }
        if (trimmedName.Length > RoutineLimits.MaxNameLength)
        {
            error = $"Routine name must be {RoutineLimits.MaxNameLength} characters or fewer.";
            return false;
        }
        if (trimmedName.IndexOfAny(new[] { '\r', '\n' }) >= 0)
        {
            error = "Routine name must be a single line.";
            return false;
        }
        if (!TryParsePhrases(phrasesText, out var phrases, out error)) return false;
        if (!TryParseSteps(stepsText, out var steps, out error)) return false;

        var draft = new VoiceRoutine(trimmedName, phrases, steps);
        if (!TryValidate(draft, out error)) return false;
        routine = draft;
        return true;
    }
}

/// <summary>
/// Owns <c>routines.json</c> under <see cref="AppPaths.DataRoot"/>. Load never creates a file and throws a friendly
/// <see cref="InvalidDataException"/> for a corrupt or invalid document (callers log it); Save validates first, then
/// writes the complete JSON to a sibling temp file and replaces the target, so a failed save leaves the previous
/// file intact. The on-disk schema (schemaVersion 1) is:
/// { "schemaVersion": 1, "routines": [ { "name": "...", "phrases": ["..."], "steps": ["..."] } ] }.
/// </summary>
public static class RoutineStore
{
    public const int SchemaVersion = 1;
    public const string FileName = "routines.json";
    private const int SaveAttempts = 5;
    private static readonly object Gate = new();
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Full path of the routines document: <c>%LOCALAPPDATA%\HexVoiceAssistant\routines.json</c> by default, or <c>HEXVOICE_DATA_ROOT\routines.json</c> when overridden.</summary>
    public static string FilePath => Path.Combine(AppPaths.DataRoot, FileName);

    /// <summary>
    /// Loads the stored routines in display order. A missing file is an empty list. Corrupt JSON, an unsupported
    /// schemaVersion or invalid routine content throws <see cref="InvalidDataException"/> with a friendly message
    /// and a suggested next step. 0.44: messages stay plain and never include local file names or paths.
    /// </summary>
    public static IReadOnlyList<VoiceRoutine> Load()
    {
        lock (Gate)
        {
            var path = FilePath;
            if (!File.Exists(path)) return Array.Empty<VoiceRoutine>();

            var json = File.ReadAllText(path, Utf8NoBom);
            if (json.Trim().Length == 0) throw Corrupt("the saved routines are empty.");

            RoutineFile? document;
            try
            {
                document = JsonSerializer.Deserialize<RoutineFile>(json, JsonOptions);
            }
            catch (JsonException)
            {
                throw Corrupt("the saved routines are not valid routines JSON.");
            }
            catch (NotSupportedException)
            {
                throw Corrupt("the saved routines are not valid routines JSON.");
            }

            if (document is null) throw Corrupt("the saved routines do not contain a routines document.");
            if (document.SchemaVersion != SchemaVersion)
                throw Corrupt($"unsupported schemaVersion {document.SchemaVersion}; expected {SchemaVersion}.");

            var entries = document.Routines ?? new List<RoutineDto>();
            var loaded = new List<VoiceRoutine>(entries.Count);
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry is null)
                    throw Corrupt($"routine {i + 1} is empty.");
                var candidate = new VoiceRoutine(
                    entry.Name ?? string.Empty,
                    (entry.Phrases ?? new List<string>()).Select(phrase => (phrase ?? string.Empty).Trim()).ToArray(),
                    (entry.Steps ?? new List<string>()).Select(step => (step ?? string.Empty).Trim()).ToArray());
                var normalized = RoutineValidator.Normalize(candidate);
                if (!RoutineValidator.TryValidate(normalized, loaded, out var validationError))
                    throw Corrupt($"routine {i + 1} is invalid: {validationError}");
                loaded.Add(normalized);
            }
            return loaded.AsReadOnly();
        }
    }

    /// <summary>
    /// Validates, trims and persists the complete set of routines (replacing the whole document atomically). Throws
    /// <see cref="ArgumentException"/> for invalid routine content without touching disk; IO failures propagate after
    /// the temp file is cleaned up and the previous document is kept.
    /// </summary>
    public static void Save(IEnumerable<VoiceRoutine> routines)
    {
        ArgumentNullException.ThrowIfNull(routines);
        var normalized = new List<VoiceRoutine>();
        foreach (var routine in routines)
        {
            if (routine is null) throw new ArgumentException("A routine cannot be null.", nameof(routines));
            normalized.Add(RoutineValidator.Normalize(routine));
        }
        if (!RoutineValidator.TryValidateAll(normalized, out var validationError))
            throw new ArgumentException(validationError, nameof(routines));

        var document = new RoutineFile
        {
            SchemaVersion = SchemaVersion,
            Routines = normalized.Select(routine => new RoutineDto
            {
                Name = routine.Name,
                Phrases = routine.Phrases.ToList(),
                Steps = routine.Steps.ToList(),
            }).ToList(),
        };
        var json = JsonSerializer.Serialize(document, JsonOptions);
        var path = FilePath;
        var directory = Path.GetDirectoryName(path) ?? throw new InvalidOperationException("The routines file path has no directory: " + path);
        Directory.CreateDirectory(directory);

        lock (Gate)
        {
            for (var attempt = 0; ; attempt++)
            {
                var temp = Path.Combine(directory, FileName + "." + Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    File.WriteAllText(temp, json, Utf8NoBom);
                    File.Move(temp, path, overwrite: true);
                    return;
                }
                catch (Exception ex) when (attempt < SaveAttempts - 1 && ex is IOException or UnauthorizedAccessException)
                {
                    TryDelete(temp);
                    Thread.Sleep(30 * (attempt + 1));
                }
                catch
                {
                    TryDelete(temp);
                    throw;
                }
            }
        }
    }

    private static InvalidDataException Corrupt(string reason) =>
        new("Routines could not be loaded: " + reason + " Reset the saved routines and try again.");

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort cleanup of the sibling temp file; the target document was never modified.
        }
    }

    private sealed class RoutineFile
    {
        public int SchemaVersion { get; set; }
        public List<RoutineDto>? Routines { get; set; }
    }

    private sealed class RoutineDto
    {
        public string? Name { get; set; }
        public List<string>? Phrases { get; set; }
        public List<string>? Steps { get; set; }
    }
}

/// <summary>
/// Maps a final transcript to a stored routine. Both sides go through <see cref="VoiceCommandText.Normalize"/>
/// (lower-case, punctuation to spaces, whitespace collapsed, &amp; to "and"); the normalized transcript must equal
/// a phrase exactly. There is no prefix, suffix, fuzzy, wake-word or politeness stripping here. The first routine
/// in list order with a matching phrase wins; an empty (or punctuation-only) transcript never matches.
/// </summary>
public static class RoutineMatcher
{
    public static bool TryMatch(IReadOnlyList<VoiceRoutine> routines, string transcript, out VoiceRoutine? routine)
    {
        ArgumentNullException.ThrowIfNull(routines);
        routine = null;
        var normalizedTranscript = VoiceCommandText.Normalize(transcript);
        if (normalizedTranscript.Length == 0) return false;

        for (var i = 0; i < routines.Count; i++)
        {
            var candidate = routines[i];
            if (candidate is null) continue;
            var phrases = candidate.Phrases;
            if (phrases is null) continue;
            for (var p = 0; p < phrases.Count; p++)
            {
                var normalizedPhrase = VoiceCommandText.Normalize(phrases[p]);
                if (normalizedPhrase.Length == 0) continue;
                if (string.Equals(normalizedPhrase, normalizedTranscript, StringComparison.Ordinal))
                {
                    routine = candidate;
                    return true;
                }
            }
        }
        return false;
    }
}
