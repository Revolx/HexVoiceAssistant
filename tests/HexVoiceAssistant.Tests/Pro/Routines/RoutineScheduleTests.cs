using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class RoutineScheduleTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 9, 30, 0, DateTimeKind.Unspecified);
    private static readonly TimeOnly SevenThirty = new(7, 30);

    private static VoiceRoutine Scheduled(string name, RoutineSchedule schedule, params string[] steps) =>
        new(name, Array.Empty<string>(), steps.Length == 0 ? new[] { "lock computer" } : steps, schedule);

    [Fact]
    public void TryValidateSchedule_NoSchedule_IsValid()
    {
        Assert.True(RoutineValidator.TryValidateSchedule(null, Now, out var error), error);
        Assert.Equal(string.Empty, error);
    }

    [Fact]
    public void TryValidateSchedule_Once_MustBeAValidFutureDateAndTime()
    {
        var future = RoutineSchedule.Once(new DateOnly(2026, 12, 25), new TimeOnly(9, 0));
        Assert.True(RoutineValidator.TryValidateSchedule(future, Now, out var ok), ok);

        // Structural validation (now: null) accepts a past Once so stored/scheduled routines stay loadable.
        var past = RoutineSchedule.Once(new DateOnly(2026, 12, 24), new TimeOnly(9, 0));
        Assert.True(RoutineValidator.TryValidateSchedule(past, null, out var structural), structural);

        // With a clock, now or the past is rejected: a new/changed Once schedule must be in the future.
        Assert.False(RoutineValidator.TryValidateSchedule(past, Now, out var pastError));
        Assert.Contains("future", pastError);
        var equal = RoutineSchedule.Once(new DateOnly(2026, 12, 24), new TimeOnly(9, 30));
        Assert.False(RoutineValidator.TryValidateSchedule(equal, Now, out var equalError));
        Assert.Contains("future", equalError);
        var pastDateFutureTime = RoutineSchedule.Once(new DateOnly(2026, 12, 23), new TimeOnly(23, 59));
        Assert.False(RoutineValidator.TryValidateSchedule(pastDateFutureTime, Now, out var dateError));
        Assert.Contains("future", dateError);
    }

    [Fact]
    public void TryValidateSchedule_Daily_OnlyNeedsATime()
    {
        Assert.True(RoutineValidator.TryValidateSchedule(RoutineSchedule.Daily(SevenThirty), Now, out var ok), ok);
        Assert.True(RoutineValidator.TryValidateSchedule(RoutineSchedule.Daily(new TimeOnly(23, 59)), Now, out var late), late);
        var missingTime = new RoutineSchedule { Kind = RoutineScheduleKind.Daily };
        Assert.False(RoutineValidator.TryValidateSchedule(missingTime, Now, out var timeError));
        Assert.Contains("time", timeError);
        var missingDate = new RoutineSchedule { Kind = RoutineScheduleKind.Once, Time = SevenThirty };
        Assert.False(RoutineValidator.TryValidateSchedule(missingDate, Now, out var dateError));
        Assert.Contains("date", dateError);
    }

    [Fact]
    public void TryValidateSchedule_RejectsUnknownKindAndSubMinuteTimes()
    {
        var badKind = new RoutineSchedule { Kind = (RoutineScheduleKind)99, Time = SevenThirty };
        Assert.False(RoutineValidator.TryValidateSchedule(badKind, Now, out var kindError));
        Assert.Contains("Once or Daily", kindError);

        var seconds = new RoutineSchedule { Kind = RoutineScheduleKind.Daily, Time = new TimeOnly(7, 30, 15) };
        Assert.False(RoutineValidator.TryValidateSchedule(seconds, Now, out var precisionError));
        Assert.Contains("whole minutes", precisionError);
    }

    [Fact]
    public void TryValidate_AtLeastOneTriggerOrSchedule_IsRequired()
    {
        var voiceOnly = RoutineFixtures.Valid();
        Assert.True(RoutineValidator.TryValidate(voiceOnly, out var voiceOk), voiceOk);

        var scheduledOnly = Scheduled("Morning", RoutineSchedule.Daily(SevenThirty));
        Assert.True(RoutineValidator.TryValidate(scheduledOnly, out var scheduledOk), scheduledOk);

        var noTriggerNoSchedule = RoutineFixtures.Valid(phrases: Array.Empty<string>());
        Assert.False(RoutineValidator.TryValidate(noTriggerNoSchedule, out var noTriggerError));
        Assert.Contains("at least one trigger phrase", noTriggerError);
        Assert.Contains("schedule", noTriggerError);

        // A schedule with no triggers still has to be structurally valid.
        var invalidSchedule = Scheduled("Broken", new RoutineSchedule { Kind = RoutineScheduleKind.Once, Time = SevenThirty });
        Assert.False(RoutineValidator.TryValidate(invalidSchedule, out var scheduleError));
        Assert.Contains("date", scheduleError);
    }

    [Fact]
    public void TryValidate_StoredPastOnce_StillValid_AndLastRunKeyIsIgnoredByValidation()
    {
        var fired = RoutineSchedule.Once(new DateOnly(2020, 1, 1), new TimeOnly(8, 0)) with { LastRunKey = "2020-01-01T08:00" };
        Assert.True(RoutineValidator.TryValidate(Scheduled("Old one-off", fired), out var error), error);
    }

    [Fact]
    public void TryValidate_ScheduledRoutine_StillEnforcesLimitsAndDuplicateTriggers()
    {
        var schedule = RoutineSchedule.Daily(SevenThirty);
        Assert.False(RoutineValidator.TryValidate(new VoiceRoutine("Too many", RoutineFixtures.Phrases(11), new[] { "lock" }, schedule), out var manyError));
        Assert.Contains("at most 10 trigger phrases", manyError);
        Assert.False(RoutineValidator.TryValidate(new VoiceRoutine("Duplicates", new[] { "focus mode", "Focus, Mode!" }, new[] { "lock" }, schedule), out var duplicateError));
        Assert.Contains("repeats another trigger phrase", duplicateError);
        Assert.False(RoutineValidator.TryValidate(new VoiceRoutine("No steps", Array.Empty<string>(), Array.Empty<string>(), schedule), out var stepError));
        Assert.Equal("Add at least one step.", stepError);
    }

    [Fact]
    public void TryCreateDraft_Daily_AllowsEmptyTriggers_AndBuildsTheSchedule()
    {
        var ok = RoutineValidator.TryCreateDraft("Morning", "  ", "lock computer\nshow desktop", RoutineScheduleKind.Daily, null, "07:30", Now, out var draft, out var error);
        Assert.True(ok, error);
        Assert.NotNull(draft);
        Assert.Empty(draft!.Phrases);
        Assert.Equal(new[] { "lock computer", "show desktop" }, draft.Steps.ToArray());
        Assert.NotNull(draft.Schedule);
        Assert.Equal(RoutineScheduleKind.Daily, draft.Schedule!.Kind);
        Assert.Equal(SevenThirty, draft.Schedule.Time);
        Assert.Null(draft.Schedule.Date);
        Assert.Null(draft.Schedule.LastRunKey);
    }

    [Fact]
    public void TryCreateDraft_Daily_WithTriggers_KeepsThemOptionalAndValidated()
    {
        var ok = RoutineValidator.TryCreateDraft("Morning", "start work, deep work", "lock computer", RoutineScheduleKind.Daily, "ignored-date", "07:30", Now, out var draft, out var error);
        Assert.True(ok, error);
        Assert.Equal(new[] { "start work", "deep work" }, draft!.Phrases.ToArray());
        Assert.Equal(RoutineScheduleKind.Daily, draft.Schedule!.Kind);
        Assert.Null(draft.Schedule.Date);
    }

    [Fact]
    public void TryCreateDraft_Once_ValidatesDateFormatTimeFormatAndFuture()
    {
        Assert.False(RoutineValidator.TryCreateDraft("One-off", "", "lock computer", RoutineScheduleKind.Once, "", "09:00", Now, out var noDate, out var noDateError));
        Assert.Null(noDate);
        Assert.Contains("date", noDateError);

        Assert.False(RoutineValidator.TryCreateDraft("One-off", "", "lock computer", RoutineScheduleKind.Once, "2026-13-01", "09:00", Now, out _, out var badDateError));
        Assert.Contains("date", badDateError);

        Assert.False(RoutineValidator.TryCreateDraft("One-off", "", "lock computer", RoutineScheduleKind.Once, "2026-12-25", "9:00", Now, out _, out var badTimeError));
        Assert.Contains("HH:mm", badTimeError);

        Assert.False(RoutineValidator.TryCreateDraft("One-off", "", "lock computer", RoutineScheduleKind.Once, "2026-12-24", "09:00", Now, out _, out var pastError));
        Assert.Contains("future", pastError);

        // The scheduled routine can still fail its step validation; the schedule itself is not a shortcut.
        Assert.False(RoutineValidator.TryCreateDraft("One-off", "", "", RoutineScheduleKind.Once, "2026-12-25", "09:00", Now, out _, out var stepError));
        Assert.Contains("at least one step", stepError);

        var ok = RoutineValidator.TryCreateDraft("One-off", "", "lock computer", RoutineScheduleKind.Once, "2026-12-25", "09:00", Now, out var draft, out var error);
        Assert.True(ok, error);
        Assert.Equal(RoutineScheduleKind.Once, draft!.Schedule!.Kind);
        Assert.Equal(new DateOnly(2026, 12, 25), draft.Schedule.Date);
        Assert.Equal(new TimeOnly(9, 0), draft.Schedule.Time);
        Assert.Empty(draft.Phrases);
    }

    [Fact]
    public void TryCreateDraft_EditingAPastOnce_IsAllowedOnlyWhenTheScheduleIsUnchanged()
    {
        var existing = RoutineSchedule.Once(new DateOnly(2026, 12, 24), new TimeOnly(8, 0)) with { LastRunKey = "2026-12-24T08:00" };

        var same = RoutineValidator.TryCreateDraft("Old one-off", "", "show desktop", RoutineScheduleKind.Once, "2026-12-24", "08:00", Now, out var draft, out var sameError, existing);
        Assert.True(same, sameError);
        Assert.Equal(new DateOnly(2026, 12, 24), draft!.Schedule!.Date);
        Assert.Null(draft.Schedule.LastRunKey); // the dialog's save reconciliation preserves the stored LastRunKey

        // Changing the Once time to another past time is a new schedule and must be rejected.
        Assert.False(RoutineValidator.TryCreateDraft("Old one-off", "", "show desktop", RoutineScheduleKind.Once, "2026-12-24", "08:30", Now, out _, out var changedPastError, existing));
        Assert.Contains("future", changedPastError);

        // A new future time for the same routine is allowed.
        Assert.True(RoutineValidator.TryCreateDraft("Old one-off", "", "show desktop", RoutineScheduleKind.Once, "2026-12-24", "10:00", Now, out var moved, out var movedError, existing), movedError);
        Assert.Equal(new TimeOnly(10, 0), moved!.Schedule!.Time);
    }

    [Fact]
    public void TryCreateDraft_NoSchedule_StillRequiresTriggers()
    {
        Assert.False(RoutineValidator.TryCreateDraft("Voice only", "  ", "lock computer", null, null, null, Now, out _, out var error));
        Assert.Contains("at least one trigger phrase", error);
        Assert.True(RoutineValidator.TryCreateDraft("Voice only", "focus mode", "lock computer", null, null, null, Now, out var draft, out var okError), okError);
        Assert.Null(draft!.Schedule);
    }

    [Fact]
    public void TryParsePhrases_OptionalEmptyField_IsAllowed_ButInvalidContentIsStillRejected()
    {
        Assert.True(RoutineValidator.TryParsePhrases("  , ; \n ", out var empty, out var okError, optional: true), okError);
        Assert.Empty(empty);
        Assert.False(RoutineValidator.TryParsePhrases("", out _, out var requiredError));
        Assert.Contains("at least one trigger phrase", requiredError);
        Assert.False(RoutineValidator.TryParsePhrases("focus mode, Focus Mode!", out _, out var duplicateError, optional: true));
        Assert.Contains("repeats another trigger phrase", duplicateError);
    }

    [Fact]
    public void TryValidateStep_ValidatesCustomPickerInput()
    {
        Assert.True(RoutineValidator.TryValidateStep("  set volume to 30  ", out var ok), ok);
        Assert.False(RoutineValidator.TryValidateStep("   ", out var emptyError));
        Assert.Equal("Type a voice command to add.", emptyError);
        Assert.False(RoutineValidator.TryValidateStep("!!!", out var punctuationError));
        Assert.Contains("letter or number", punctuationError);
        Assert.False(RoutineValidator.TryValidateStep(new string('s', 121), out var longError));
        Assert.Contains("120", longError);
    }

    [Fact]
    public void OccurrenceKey_And_Describe_UseTheScheduledOccurrence()
    {
        Assert.Equal("2026-12-25T07:30", RoutineSchedules.OccurrenceKey(new DateOnly(2026, 12, 25), SevenThirty));
        Assert.Equal("Once on 2026-12-25 at 07:30", RoutineSchedules.Describe(RoutineSchedule.Once(new DateOnly(2026, 12, 25), SevenThirty)));
        Assert.Equal("Daily at 07:30", RoutineSchedules.Describe(RoutineSchedule.Daily(SevenThirty)));
        Assert.Equal(string.Empty, RoutineSchedules.Describe(null));
    }

    [Fact]
    public void DueKey_Once_FiresAtAndAfterItsDateAndTime_UntilLastRunKeyMatches()
    {
        var schedule = RoutineSchedule.Once(new DateOnly(2026, 12, 25), SevenThirty);
        Assert.Null(RoutineSchedules.DueKey(schedule, new DateTime(2026, 12, 25, 7, 29, 59)));
        Assert.Equal("2026-12-25T07:30", RoutineSchedules.DueKey(schedule, new DateTime(2026, 12, 25, 7, 30, 0)));
        Assert.Equal("2026-12-25T07:30", RoutineSchedules.DueKey(schedule, new DateTime(2026, 12, 26, 12, 0, 0)));

        var fired = schedule with { LastRunKey = "2026-12-25T07:30" };
        Assert.Null(RoutineSchedules.DueKey(fired, new DateTime(2026, 12, 25, 7, 30, 0)));
        Assert.Null(RoutineSchedules.DueKey(fired, new DateTime(2026, 12, 26, 12, 0, 0)));

        var otherKey = schedule with { LastRunKey = "2020-01-01T00:00" };
        Assert.Equal("2026-12-25T07:30", RoutineSchedules.DueKey(otherKey, new DateTime(2026, 12, 25, 8, 0, 0)));

        // Incomplete schedules never fire.
        Assert.Null(RoutineSchedules.DueKey(new RoutineSchedule { Kind = RoutineScheduleKind.Once, Time = SevenThirty }, Now));
        Assert.Null(RoutineSchedules.DueKey(new RoutineSchedule { Kind = RoutineScheduleKind.Once }, Now));
    }

    [Fact]
    public void DueKey_Daily_FiresOncePerDayAtOrAfterItsTime()
    {
        var schedule = RoutineSchedule.Daily(SevenThirty);
        Assert.Null(RoutineSchedules.DueKey(schedule, new DateTime(2026, 12, 24, 7, 29, 0)));
        Assert.Equal("2026-12-24T07:30", RoutineSchedules.DueKey(schedule, new DateTime(2026, 12, 24, 7, 30, 0)));
        Assert.Equal("2026-12-24T07:30", RoutineSchedules.DueKey(schedule, new DateTime(2026, 12, 24, 23, 59, 0)));

        var ranToday = schedule with { LastRunKey = "2026-12-24T07:30" };
        Assert.Null(RoutineSchedules.DueKey(ranToday, new DateTime(2026, 12, 24, 9, 0, 0)));
        Assert.Null(RoutineSchedules.DueKey(ranToday, new DateTime(2026, 12, 25, 7, 29, 0)));
        Assert.Equal("2026-12-25T07:30", RoutineSchedules.DueKey(ranToday, new DateTime(2026, 12, 25, 7, 30, 0)));

        var ranYesterday = schedule with { LastRunKey = "2026-12-23T07:30" };
        Assert.Equal("2026-12-24T07:30", RoutineSchedules.DueKey(ranYesterday, new DateTime(2026, 12, 24, 12, 0, 0)));
    }

    [Fact]
    public void SameSpec_IgnoresLastRunKey_ButSeesKindDateAndTimeChanges()
    {
        var daily = RoutineSchedule.Daily(SevenThirty);
        Assert.True(RoutineSchedules.SameSpec(daily, daily with { LastRunKey = "2026-12-24T07:30" }));
        Assert.True(RoutineSchedules.SameSpec(null, null));
        Assert.False(RoutineSchedules.SameSpec(daily, null));
        Assert.False(RoutineSchedules.SameSpec(daily, RoutineSchedule.Daily(new TimeOnly(7, 31))));
        var once = RoutineSchedule.Once(new DateOnly(2026, 12, 25), SevenThirty);
        Assert.True(RoutineSchedules.SameSpec(once, once with { LastRunKey = "x" }));
        Assert.False(RoutineSchedules.SameSpec(once, RoutineSchedule.Once(new DateOnly(2026, 12, 26), SevenThirty)));
        Assert.False(RoutineSchedules.SameSpec(once, RoutineSchedule.Daily(SevenThirty)));
    }

    [Fact]
    public void ForSavedDraft_UnchangedSchedule_KeepsItsLastRunKey()
    {
        var existing = RoutineSchedule.Daily(SevenThirty) with { LastRunKey = "2026-12-24T07:30" };
        var saved = RoutineSchedules.ForSavedDraft(RoutineSchedule.Daily(SevenThirty), existing, Now);
        Assert.NotNull(saved);
        Assert.Equal("2026-12-24T07:30", saved!.LastRunKey);

        var existingOnce = RoutineSchedule.Once(new DateOnly(2026, 12, 24), new TimeOnly(8, 0)) with { LastRunKey = "2026-12-24T08:00" };
        var savedOnce = RoutineSchedules.ForSavedDraft(RoutineSchedule.Once(new DateOnly(2026, 12, 24), new TimeOnly(8, 0)), existingOnce, Now);
        Assert.Equal("2026-12-24T08:00", savedOnce!.LastRunKey);
    }

    [Fact]
    public void ForSavedDraft_NewOrChangedDaily_StartsTomorrowWhenItsTimeHasAlreadyPassedToday()
    {
        // New daily at 07:30 when it is already 09:30: today's occurrence is recorded as handled, so it first runs tomorrow.
        var past = RoutineSchedules.ForSavedDraft(RoutineSchedule.Daily(SevenThirty), existing: null, Now);
        Assert.Equal("2026-12-24T07:30", past!.LastRunKey);
        Assert.Null(RoutineSchedules.DueKey(past, Now));
        Assert.Equal("2026-12-25T07:30", RoutineSchedules.DueKey(past, new DateTime(2026, 12, 25, 7, 30, 0)));

        // A daily time still ahead today gets no key and fires later today.
        var future = RoutineSchedules.ForSavedDraft(RoutineSchedule.Daily(new TimeOnly(18, 0)), existing: null, Now);
        Assert.Null(future!.LastRunKey);
        Assert.Equal("2026-12-24T18:00", RoutineSchedules.DueKey(future, new DateTime(2026, 12, 24, 18, 0, 0)));

        // Changing an already-run 07:30 daily to a new 08:00 time (already passed too) re-arms for tomorrow only.
        var existing = RoutineSchedule.Daily(SevenThirty) with { LastRunKey = "2026-12-24T07:30" };
        var retimedPast = RoutineSchedules.ForSavedDraft(RoutineSchedule.Daily(new TimeOnly(8, 0)), existing, Now);
        Assert.Equal("2026-12-24T08:00", retimedPast!.LastRunKey);
        Assert.Null(RoutineSchedules.DueKey(retimedPast, Now));

        // Changing to a time later today re-arms for that time.
        var retimedFuture = RoutineSchedules.ForSavedDraft(RoutineSchedule.Daily(new TimeOnly(10, 0)), existing, Now);
        Assert.Null(retimedFuture!.LastRunKey);
        Assert.Equal("2026-12-24T10:00", RoutineSchedules.DueKey(retimedFuture, new DateTime(2026, 12, 24, 10, 0, 0)));
    }

    [Fact]
    public void ForSavedDraft_NewOrChangedOnce_HasNoLastRunKey_AndDailyDropsAnyDate()
    {
        var once = RoutineSchedules.ForSavedDraft(RoutineSchedule.Once(new DateOnly(2026, 12, 25), new TimeOnly(9, 0)), existing: null, Now);
        Assert.Null(once!.LastRunKey);
        Assert.Null(RoutineSchedules.ForSavedDraft(null, RoutineSchedule.Daily(SevenThirty), Now));

        var withDate = new RoutineSchedule { Kind = RoutineScheduleKind.Daily, Date = new DateOnly(2026, 12, 25), Time = SevenThirty };
        var normalized = RoutineSchedules.ForSavedDraft(withDate, existing: null, Now);
        Assert.Null(normalized!.Date);
    }
}
