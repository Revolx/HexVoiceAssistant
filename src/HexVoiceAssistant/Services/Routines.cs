using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HexVoiceAssistant;

/// <summary>
/// A named chain of existing voice commands, triggered by one or more exact phrases and/or (0.46) an optional local
/// schedule. Persisted in <c>routines.json</c> under <see cref="AppPaths.DataRoot"/> by <see cref="RoutineStore"/>.
/// Trigger phrases may be empty when <see cref="Schedule"/> is present; a routine needs at least one of the two.
/// </summary>
public sealed record VoiceRoutine(string Name, IReadOnlyList<string> Phrases, IReadOnlyList<string> Steps, RoutineSchedule? Schedule = null);

/// <summary>0.46 schedule shape: a one-off local date+time, or a local time repeated every day.</summary>
public enum RoutineScheduleKind
{
    Once,
    Daily,
}

/// <summary>
/// Optional local-time schedule for a routine. Once needs <see cref="Date"/> (yyyy-MM-dd) and <see cref="Time"/> (HH:mm);
/// Daily needs only Time. <see cref="LastRunKey"/> is the occurrence key (<c>yyyy-MM-ddTHH:mm</c>) of the most recent
/// scheduled fire and is persisted in routines.json; it is what stops a one-off rerunning after a restart and a daily
/// schedule running more than once per day. Voice-triggered runs do not touch it.
/// </summary>
public sealed record RoutineSchedule
{
    public RoutineScheduleKind Kind { get; init; }
    public DateOnly? Date { get; init; }
    public TimeOnly? Time { get; init; }
    public string? LastRunKey { get; init; }

    public static RoutineSchedule Once(DateOnly date, TimeOnly time) => new() { Kind = RoutineScheduleKind.Once, Date = date, Time = time };
    public static RoutineSchedule Daily(TimeOnly time) => new() { Kind = RoutineScheduleKind.Daily, Time = time };
}

/// <summary>
/// Pure schedule math used by the validator, the dialog, the store and <see cref="RoutineScheduler"/>.
/// Occurrence keys are local <c>yyyy-MM-ddTHH:mm</c> (the scheduled occurrence, not the moment the tick happened).
/// A routine is due when its occurrence has been reached and that occurrence key differs from the persisted LastRunKey,
/// so a missed occurrence catches up once on the next tick while the app is open and never fires twice.
/// </summary>
public static class RoutineSchedules
{
    private const string DateFormat = "yyyy-MM-dd";
    private const string TimeFormat = "HH:mm";

    /// <summary>Occurrence key for a local date + time, for example <c>2026-12-25T07:30</c>.</summary>
    public static string OccurrenceKey(DateOnly date, TimeOnly time) =>
        date.ToString(DateFormat, CultureInfo.InvariantCulture) + "T" + time.ToString(TimeFormat, CultureInfo.InvariantCulture);

    /// <summary>
    /// Returns the occurrence key to record when this schedule is due at <paramref name="now"/>, or null when it is not
    /// due (before the occurrence, already recorded as run, or the schedule is incomplete). Once: now is at/after the
    /// date+time. Daily: now is at/after today's time. Empty/malformed schedules never fire.
    /// </summary>
    public static string? DueKey(RoutineSchedule? schedule, DateTime now)
    {
        if (schedule?.Time is not { } time) return null;
        if (schedule.Kind == RoutineScheduleKind.Once)
        {
            if (schedule.Date is not { } date) return null;
            var key = OccurrenceKey(date, time);
            return now >= date.ToDateTime(time) && !string.Equals(schedule.LastRunKey, key, StringComparison.Ordinal) ? key : null;
        }
        if (schedule.Kind == RoutineScheduleKind.Daily)
        {
            var key = OccurrenceKey(DateOnly.FromDateTime(now), time);
            return now.TimeOfDay >= time.ToTimeSpan() && !string.Equals(schedule.LastRunKey, key, StringComparison.Ordinal) ? key : null;
        }
        return null;
    }

    /// <summary>True when the two schedules describe the same kind/date/time, ignoring any persisted LastRunKey.</summary>
    public static bool SameSpec(RoutineSchedule? left, RoutineSchedule? right)
    {
        if (left is null || right is null) return left is null && right is null;
        if (left.Kind != right.Kind || left.Time != right.Time) return false;
        if (left.Kind == RoutineScheduleKind.Daily) return true;
        return left.Date == right.Date;
    }

    /// <summary>
    /// Reconciles an editor draft with the routine being edited before saving.
    /// Unchanged schedules keep their LastRunKey (so editing a name or step never re-arms a completed one-off).
    /// A changed/new schedule starts with no LastRunKey, except a Daily schedule whose time has already passed today:
    /// that records today's occurrence so the routine starts tomorrow instead of firing immediately on save.
    /// A new Once schedule is already validated to be in the future, so it has no key and fires at its due time.
    /// </summary>
    public static RoutineSchedule? ForSavedDraft(RoutineSchedule? draft, RoutineSchedule? existing, DateTime now)
    {
        if (draft is null) return null;
        var normalizedDraft = draft.Kind == RoutineScheduleKind.Daily ? draft with { Date = null } : draft;
        if (existing is not null && SameSpec(normalizedDraft, existing))
            return normalizedDraft with { LastRunKey = existing.LastRunKey };

        if (normalizedDraft.Kind == RoutineScheduleKind.Daily && normalizedDraft.Time is { } time)
        {
            var today = DateOnly.FromDateTime(now);
            return normalizedDraft with
            {
                LastRunKey = now.TimeOfDay >= time.ToTimeSpan() ? OccurrenceKey(today, time) : null,
                Date = null,
            };
        }
        return normalizedDraft with { LastRunKey = null };
    }

    /// <summary>Short human label for the routine list: <c>Once on 2026-12-25 at 09:00</c> or <c>Daily at 09:00</c>.</summary>
    public static string Describe(RoutineSchedule? schedule)
    {
        if (schedule is null) return string.Empty;
        if (schedule.Kind == RoutineScheduleKind.Daily && schedule.Time is { } dailyTime)
            return "Daily at " + TimeText(dailyTime);
        if (schedule.Kind == RoutineScheduleKind.Once && schedule.Date is { } date && schedule.Time is { } onceTime)
            return "Once on " + DateText(date) + " at " + TimeText(onceTime);
        return "Scheduled";
    }

    internal static string DateText(DateOnly date) => date.ToString(DateFormat, CultureInfo.InvariantCulture);
    internal static string TimeText(TimeOnly time) => time.ToString(TimeFormat, CultureInfo.InvariantCulture);

    internal static bool TryParseDate(string? text, out DateOnly date) =>
        DateOnly.TryParseExact((text ?? string.Empty).Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    internal static bool TryParseTime(string? text, out TimeOnly time) =>
        TimeOnly.TryParseExact((text ?? string.Empty).Trim(), TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
}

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
    /// <summary>Trims the name, every phrase and every step, and tidies the optional schedule. Does not validate limits.</summary>
    public static VoiceRoutine Normalize(VoiceRoutine? routine)
    {
        if (routine is null)
            return new VoiceRoutine(string.Empty, Array.Empty<string>(), Array.Empty<string>());
        var schedule = routine.Schedule is null
            ? null
            : routine.Schedule with
            {
                // Daily has no date; drop any stale value so equality/round-trips stay canonical.
                Date = routine.Schedule.Kind == RoutineScheduleKind.Daily ? null : routine.Schedule.Date,
                LastRunKey = string.IsNullOrWhiteSpace(routine.Schedule.LastRunKey) ? null : routine.Schedule.LastRunKey.Trim(),
            };
        return new VoiceRoutine(
            (routine.Name ?? string.Empty).Trim(),
            (routine.Phrases ?? Array.Empty<string>()).Select(phrase => (phrase ?? string.Empty).Trim()).ToArray(),
            (routine.Steps ?? Array.Empty<string>()).Select(step => (step ?? string.Empty).Trim()).ToArray(),
            schedule);
    }

    /// <summary>
    /// Validates a schedule's shape: a known kind, a whole-minute HH:mm time, and a date for Once. When <paramref name="now"/> is
    /// supplied a Once schedule must also be in the future of that local time. Pass null for structural validation (the
    /// store uses that so a Once schedule stays loadable once its time has passed; the editor's TryCreateDraft checks
    /// the future for new/changed Once schedules instead).
    /// </summary>
    public static bool TryValidateSchedule(RoutineSchedule? schedule, DateTime? now, out string error)
    {
        error = string.Empty;
        if (schedule is null) return true;
        if (schedule.Kind is not (RoutineScheduleKind.Once or RoutineScheduleKind.Daily))
        {
            error = "Choose Once or Daily for the schedule.";
            return false;
        }
        if (schedule.Time is not { } time)
        {
            error = "Enter a time for the schedule as HH:mm, for example 09:30.";
            return false;
        }
        if (time.Ticks % TimeSpan.TicksPerMinute != 0)
        {
            error = "Schedule time must use whole minutes (HH:mm).";
            return false;
        }
        if (schedule.Kind == RoutineScheduleKind.Once)
        {
            if (schedule.Date is not { } date)
            {
                error = "Enter a date for the once schedule as YYYY-MM-DD, for example 2026-12-25.";
                return false;
            }
            if (now is { } current && date.ToDateTime(time) <= current)
            {
                error = "Choose a date and time in the future for the once schedule.";
                return false;
            }
        }
        return true;
    }

    /// <summary>Validates one free-text custom step (used by the action picker; the step list uses indexed messages).</summary>
    public static bool TryValidateStep(string? step, out string error)
    {
        error = string.Empty;
        var trimmed = (step ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            error = "Type a voice command to add.";
            return false;
        }
        if (trimmed.Length > RoutineLimits.MaxStepLength)
        {
            error = $"A step must be {RoutineLimits.MaxStepLength} characters or fewer.";
            return false;
        }
        if (VoiceCommandText.Normalize(trimmed).Length == 0)
        {
            error = "The command must contain at least one letter or number.";
            return false;
        }
        return true;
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

        // Structural schedule check only: a past Once schedule is still a valid stored/runnable routine, and the
        // scheduler marks it with LastRunKey after it fires. TryCreateDraft enforces "future" for new/changed Once.
        if (!TryValidateSchedule(routine.Schedule, now: null, out error)) return false;

        var phrases = routine.Phrases ?? Array.Empty<string>();
        // 0.46: trigger phrases are optional when a schedule exists ("at least one trigger OR schedule").
        if (routine.Schedule is null && phrases.Count < RoutineLimits.MinPhrases)
        {
            error = "Add at least one trigger phrase, or set a schedule.";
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
    /// Pass <paramref name="optional"/> true for a scheduled routine, where an empty field is allowed.
    /// </summary>
    public static bool TryParsePhrases(string? text, out IReadOnlyList<string> phrases, out string error, bool optional = false)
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
            if (optional)
            {
                phrases = Array.Empty<string>();
                return true;
            }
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
    /// Legacy voice-only draft: the same as the schedule-aware overload with no schedule. Trigger phrases are
    /// required and the routine has no Once/Daily schedule.
    /// </summary>
    public static bool TryCreateDraft(string? name, string? phrasesText, string? stepsText, out VoiceRoutine? routine, out string error)
    {
        routine = null;
        error = string.Empty;
        return TryCreateDraft(name, phrasesText, stepsText, scheduleKind: null, scheduleDateText: null, scheduleTimeText: null, DateTime.Now, out routine, out error);
    }

    /// <summary>
    /// Parses the editor's fields into a trimmed, validated draft. <paramref name="scheduleKind"/> null means no
    /// schedule (trigger phrases required); Once needs a valid YYYY-MM-DD date and an HH:mm time in the future of
    /// <paramref name="now"/>; Daily needs an HH:mm time. With a schedule, trigger phrases may be empty. Pass the
    /// routine's current schedule as <paramref name="existingSchedule"/> when editing so an unchanged Once schedule
    /// that has already passed can still be re-saved (only a new/changed Once schedule must be in the future).
    /// Does not touch the store; cross-routine duplicate triggers are checked when saving via TryValidate.
    /// </summary>
    public static bool TryCreateDraft(
        string? name, string? phrasesText, string? stepsText,
        RoutineScheduleKind? scheduleKind, string? scheduleDateText, string? scheduleTimeText,
        DateTime now, out VoiceRoutine? routine, out string error, RoutineSchedule? existingSchedule = null)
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

        RoutineSchedule? schedule = null;
        if (scheduleKind is { } kind)
        {
            if (kind is not (RoutineScheduleKind.Once or RoutineScheduleKind.Daily))
            {
                error = "Choose Once or Daily for the schedule.";
                return false;
            }
            if (!RoutineSchedules.TryParseTime(scheduleTimeText, out var time))
            {
                error = "Enter the schedule time as HH:mm (24-hour), for example 09:30.";
                return false;
            }
            if (kind == RoutineScheduleKind.Once)
            {
                if (!RoutineSchedules.TryParseDate(scheduleDateText, out var date))
                {
                    error = "Enter the schedule date as YYYY-MM-DD, for example 2026-12-25.";
                    return false;
                }
                var candidate = RoutineSchedule.Once(date, time);
                var unchanged = existingSchedule is not null && RoutineSchedules.SameSpec(candidate, existingSchedule);
                if (!unchanged && date.ToDateTime(time) <= now)
                {
                    error = "Choose a date and time in the future for the once schedule.";
                    return false;
                }
                schedule = candidate;
            }
            else
            {
                schedule = RoutineSchedule.Daily(time);
            }
            if (!TryValidateSchedule(schedule, now: null, out error)) return false;
        }

        if (!TryParsePhrases(phrasesText, out var phrases, out error, optional: schedule is not null)) return false;
        if (!TryParseSteps(stepsText, out var steps, out error)) return false;

        var draft = new VoiceRoutine(trimmedName, phrases, steps, schedule);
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
/// { "schemaVersion": 1, "routines": [ { "name": "...", "phrases": ["..."], "steps": ["..."],
///   "schedule": { "kind": "once"|"daily", "date": "yyyy-MM-dd", "time": "HH:mm", "lastRunKey": "yyyy-MM-ddTHH:mm" } } ] }.
/// The schedule is optional (absent/omitted for legacy voice-only routines); schedule fields that are null are omitted.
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
        // Legacy routines stay byte-shape identical (no "schedule": null / "lastRunKey": null noise).
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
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
                RoutineSchedule? schedule = null;
                if (entry.Schedule is not null)
                {
                    schedule = ParseSchedule(entry.Schedule, out var scheduleError);
                    if (schedule is null)
                        throw Corrupt($"routine {i + 1} has an invalid schedule: {scheduleError}");
                }
                var candidate = new VoiceRoutine(
                    entry.Name ?? string.Empty,
                    (entry.Phrases ?? new List<string>()).Select(phrase => (phrase ?? string.Empty).Trim()).ToArray(),
                    (entry.Steps ?? new List<string>()).Select(step => (step ?? string.Empty).Trim()).ToArray(),
                    schedule);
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
                Schedule = routine.Schedule is null ? null : new RoutineScheduleDto
                {
                    Kind = routine.Schedule.Kind == RoutineScheduleKind.Once ? "once" : "daily",
                    Date = routine.Schedule.Kind == RoutineScheduleKind.Once && routine.Schedule.Date is { } date ? RoutineSchedules.DateText(date) : null,
                    Time = routine.Schedule.Time is { } time ? RoutineSchedules.TimeText(time) : null,
                    LastRunKey = routine.Schedule.LastRunKey,
                },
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

    private static RoutineSchedule? ParseSchedule(RoutineScheduleDto dto, out string error)
    {
        error = string.Empty;
        var kindText = (dto.Kind ?? string.Empty).Trim();
        RoutineScheduleKind kind;
        if (string.Equals(kindText, "once", StringComparison.OrdinalIgnoreCase)) kind = RoutineScheduleKind.Once;
        else if (string.Equals(kindText, "daily", StringComparison.OrdinalIgnoreCase)) kind = RoutineScheduleKind.Daily;
        else
        {
            error = "the schedule kind must be \"once\" or \"daily\".";
            return null;
        }
        if (!RoutineSchedules.TryParseTime(dto.Time, out var time))
        {
            error = "the schedule time must use HH:mm (24-hour).";
            return null;
        }
        DateOnly? date = null;
        if (kind == RoutineScheduleKind.Once)
        {
            if (!RoutineSchedules.TryParseDate(dto.Date, out var parsedDate))
            {
                error = "the once schedule needs a date in YYYY-MM-DD format.";
                return null;
            }
            date = parsedDate;
        }
        var lastRunKey = string.IsNullOrWhiteSpace(dto.LastRunKey) ? null : dto.LastRunKey.Trim();
        return new RoutineSchedule { Kind = kind, Date = date, Time = time, LastRunKey = lastRunKey };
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
        public RoutineScheduleDto? Schedule { get; set; }
    }

    private sealed class RoutineScheduleDto
    {
        public string? Kind { get; set; }
        public string? Date { get; set; }
        public string? Time { get; set; }
        public string? LastRunKey { get; set; }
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

/// <summary>One curated action in the routine action picker: a display label and the command phrase it inserts.</summary>
public sealed record RoutineActionPreset(string Category, string Label, string Phrase);

/// <summary>
/// 0.46 routine action catalog. Every preset phrase is an existing voice command that the normal command pipeline
/// already recognises (verified in tests against the built-in parsers); the picker inserts it as a routine step.
/// "Open application" is dynamic: the picker lists the configured Commands apps and inserts <c>launch &lt;app name&gt;</c>.
/// The <c>launch</c> form matters: a plain <c>open &lt;name&gt;</c> can be captured by an earlier built-in parser (for
/// example a configured app called Notepad or Settings), while <c>launch &lt;name&gt;</c> is only handled by
/// VoiceCommandParser and resolves the exact configured app entry. Custom commands are typed by the user and are not
/// promised to do anything beyond what the app already understands.
/// </summary>
public static class RoutineActions
{
    public const string OpenApplicationPrefix = "launch ";

    /// <summary>Command phrase that reliably opens the configured app with this name through VoiceCommandParser.</summary>
    public static string OpenApplicationPhrase(string? appName) => OpenApplicationPrefix + (appName ?? string.Empty).Trim();

    private static readonly RoutineActionPreset[] All =
    {
        // Power and session.
        new("Power", "Lock computer", "lock computer"),
        new("Power", "Sleep", "sleep"),
        new("Power", "Hibernate", "hibernate"),
        new("Power", "Sign out", "sign out"),
        new("Power", "Restart computer", "restart computer"),
        new("Power", "Shut down computer", "shut down computer"),
        new("Power", "Turn off the screen", "turn off the screen"),
        // Media playback.
        new("Media", "Play media", "play"),
        new("Media", "Pause media", "pause"),
        new("Media", "Next track", "next track"),
        new("Media", "Previous track", "previous track"),
        new("Media", "Stop music", "stop music"),
        // Volume.
        new("Volume", "Volume up", "volume up"),
        new("Volume", "Volume down", "volume down"),
        new("Volume", "Mute", "mute"),
        new("Volume", "Unmute", "unmute"),
        new("Volume", "Set volume to 30%", "set volume to 30"),
        // Common folders.
        new("Folders", "Open Downloads", "open downloads"),
        new("Folders", "Open Documents", "open documents"),
        new("Folders", "Open Pictures", "open pictures"),
        new("Folders", "Open Desktop", "open desktop"),
        new("Folders", "Open File Explorer", "open file explorer"),
        new("Folders", "Open Recycle Bin", "open recycle bin"),
        // Windows tools.
        new("Tools", "Open Task Manager", "open task manager"),
        new("Tools", "Open Control Panel", "open control panel"),
        new("Tools", "Open Device Manager", "open device manager"),
        new("Tools", "Open Windows Terminal", "open windows terminal"),
        new("Tools", "Open PowerShell", "open powershell"),
        new("Tools", "Open Command Prompt", "open command prompt"),
        new("Tools", "Open Task Scheduler", "open task scheduler"),
        new("Tools", "Open Notepad", "open notepad"),
        new("Tools", "Open Calculator", "open calculator"),
        new("Tools", "Open Paint", "open paint"),
        // Windows Settings pages.
        new("Settings", "Open Windows Settings", "open windows settings"),
        new("Settings", "Open Bluetooth Settings", "open bluetooth settings"),
        new("Settings", "Open Wi-Fi Settings", "open wi-fi settings"),
        new("Settings", "Open Display Settings", "open display settings"),
        new("Settings", "Open Sound Settings", "open sound settings"),
        new("Settings", "Open Keyboard Settings", "open keyboard settings"),
        new("Settings", "Open Taskbar Settings", "open taskbar settings"),
        // Screenshots (Pro built-ins; a Pro routine is allowed to use them).
        new("Screenshots", "Take a screenshot", "take a screenshot"),
        new("Screenshots", "Take a screenshot of all monitors", "take a screenshot of all monitors"),
        new("Screenshots", "Copy a screenshot to the clipboard", "copy a screenshot to the clipboard"),
        new("Screenshots", "Take a ShareX screenshot", "take a sharex screenshot"),
        // Pro voice window controls.
        new("Windows", "Show desktop", "show desktop"),
        new("Windows", "Minimize all windows", "minimize all windows"),
        new("Windows", "Restore all windows", "restore all windows"),
        new("Windows", "Minimize this window", "minimize this window"),
        new("Windows", "Maximize window", "maximize window"),
        new("Windows", "Snap window left", "snap window left"),
        new("Windows", "Snap window right", "snap window right"),
        new("Windows", "Center window", "center window"),
        // Monitor brightness (DDC/CI; needs a supported display).
        new("Display", "Brightness up", "brightness up"),
        new("Display", "Brightness down", "brightness down"),
        new("Display", "Set brightness to 50%", "set brightness to 50"),
        // System housekeeping.
        new("System", "Empty recycle bin", "empty recycle bin"),
    };

    /// <summary>Curated common actions, grouped in display order. All phrases are recognised by the built-in parsers.</summary>
    public static IReadOnlyList<RoutineActionPreset> Presets { get; } = Array.AsReadOnly(All);

    /// <summary>Display label used by the picker: <c>Category: Label</c>.</summary>
    public static string PickerLabel(RoutineActionPreset preset) => preset.Category + ": " + preset.Label;
}
