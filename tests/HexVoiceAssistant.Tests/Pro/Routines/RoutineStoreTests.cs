using System.Collections.Concurrent;
using System.Text.Json;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

// RoutineStore resolves AppPaths.DataRoot from the process-wide HEXVOICE_DATA_ROOT override, so these tests share
// the non-parallel settings-store collection with the other environment-variable tests.
[Collection(SettingsStoreCollection.Name)]
public class RoutineStoreTests
{
    [Fact]
    public void FilePath_IsRoutinesJsonUnderTheDataRoot()
    {
        using var data = new RoutineTempData();
        Assert.Equal(Path.Combine(data.Root, "routines.json"), RoutineStore.FilePath);
        Assert.Equal("routines.json", Path.GetFileName(RoutineStore.FilePath));
        Assert.Equal(data.FilePath, RoutineStore.FilePath);
    }

    [Fact]
    public void Load_MissingFile_ReturnsEmptyListWithoutCreatingOne()
    {
        using var data = new RoutineTempData();
        Assert.Empty(RoutineStore.Load());
        Assert.False(File.Exists(data.FilePath));
        Assert.False(Directory.Exists(data.Root));
    }

    [Fact]
    public void SaveThenLoad_RoundTripsOrderPhrasesAndSteps()
    {
        using var data = new RoutineTempData();
        var routines = RoutineFixtures.Sample();
        RoutineStore.Save(routines);

        var loaded = RoutineStore.Load();
        Assert.Equal(routines.Length, loaded.Count);
        for (var i = 0; i < routines.Length; i++)
        {
            Assert.Equal(routines[i].Name, loaded[i].Name);
            Assert.Equal(routines[i].Phrases.ToArray(), loaded[i].Phrases.ToArray());
            Assert.Equal(routines[i].Steps.ToArray(), loaded[i].Steps.ToArray());
        }
    }

    [Fact]
    public void Save_WritesReadableVersionedCamelCaseJson()
    {
        using var data = new RoutineTempData();
        RoutineStore.Save(RoutineFixtures.Sample());

        var json = File.ReadAllText(data.FilePath);
        Assert.Contains("\n", json);
        Assert.Contains("\"schemaVersion\": 1", json);
        Assert.Contains("\"routines\": [", json);
        Assert.Contains("\"name\": \"Focus mode\"", json);
        Assert.DoesNotContain("SchemaVersion", json);

        using var document = JsonDocument.Parse(json);
        Assert.Equal(1, document.RootElement.GetProperty("schemaVersion").GetInt32());
        var entries = document.RootElement.GetProperty("routines");
        Assert.Equal(JsonValueKind.Array, entries.ValueKind);
        Assert.Equal(2, entries.GetArrayLength());
        var first = entries[0];
        Assert.Equal("Focus mode", first.GetProperty("name").GetString());
        Assert.Equal("focus mode", first.GetProperty("phrases")[0].GetString());
        Assert.Equal("deep work", first.GetProperty("phrases")[1].GetString());
        Assert.Equal("set volume to 30", first.GetProperty("steps")[0].GetString());
        Assert.Equal("lock", first.GetProperty("steps")[2].GetString());

        var bytes = File.ReadAllBytes(data.FilePath);
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "routines.json should be UTF-8 without a BOM");
    }

    [Fact]
    public void Save_TrimsFieldsBeforeWriting()
    {
        using var data = new RoutineTempData();
        RoutineStore.Save(new[]
        {
            new VoiceRoutine("  Focus mode  ", new[] { " focus mode ", "  Deep Work  " }, new[] { " lock ", "  open notepad " }),
        });

        var loaded = RoutineStore.Load();
        Assert.Single(loaded);
        Assert.Equal("Focus mode", loaded[0].Name);
        Assert.Equal(new[] { "focus mode", "Deep Work" }, loaded[0].Phrases.ToArray());
        Assert.Equal(new[] { "lock", "open notepad" }, loaded[0].Steps.ToArray());

        using var document = JsonDocument.Parse(File.ReadAllText(data.FilePath));
        Assert.Equal("Focus mode", document.RootElement.GetProperty("routines")[0].GetProperty("name").GetString());
    }

    [Fact]
    public void Save_ReplacesTheWholeDocumentAndAcceptsAnEmptySet()
    {
        using var data = new RoutineTempData();
        RoutineStore.Save(RoutineFixtures.Sample());
        Assert.Equal(2, RoutineStore.Load().Count);

        RoutineStore.Save(new[] { RoutineFixtures.Focus() });
        var single = RoutineStore.Load();
        Assert.Single(single);
        Assert.Equal("Focus mode", single[0].Name);

        RoutineStore.Save(Array.Empty<VoiceRoutine>());
        Assert.Empty(RoutineStore.Load());
        Assert.True(File.Exists(data.FilePath));
        using var document = JsonDocument.Parse(File.ReadAllText(data.FilePath));
        Assert.Equal(1, document.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(0, document.RootElement.GetProperty("routines").GetArrayLength());
    }

    [Theory]
    [InlineData("{ this is not json")]
    [InlineData("{\"schemaVersion\":1,\"routines\":[")]
    public void Load_CorruptJson_ThrowsFriendlyInvalidDataException(string json)
    {
        using var data = new RoutineTempData();
        Directory.CreateDirectory(data.Root);
        File.WriteAllText(data.FilePath, json);

        var error = Assert.Throws<InvalidDataException>(() => RoutineStore.Load());
        Assert.Contains("Routines could not be loaded", error.Message);
        Assert.DoesNotContain("routines.json", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not valid routines JSON", error.Message);
        Assert.Contains("Reset the saved routines and try again", error.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \r\n\t ")]
    public void Load_EmptyOrWhitespaceFile_ThrowsFriendlyInvalidDataException(string json)
    {
        using var data = new RoutineTempData();
        Directory.CreateDirectory(data.Root);
        File.WriteAllText(data.FilePath, json);

        var error = Assert.Throws<InvalidDataException>(() => RoutineStore.Load());
        Assert.Contains("the saved routines are empty", error.Message);
        Assert.DoesNotContain("routines.json", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Load_NonObjectOrNullDocument_ThrowsInvalidDataException()
    {
        using var data = new RoutineTempData();
        Directory.CreateDirectory(data.Root);

        File.WriteAllText(data.FilePath, "[]");
        var arrayError = Assert.Throws<InvalidDataException>(() => RoutineStore.Load());
        Assert.Contains("not valid routines JSON", arrayError.Message);

        File.WriteAllText(data.FilePath, "null");
        var nullError = Assert.Throws<InvalidDataException>(() => RoutineStore.Load());
        Assert.Contains("do not contain a routines document", nullError.Message);
    }

    [Theory]
    [InlineData("{\"schemaVersion\":2,\"routines\":[]}", "2")]
    [InlineData("{\"routines\":[]}", "0")]
    public void Load_UnsupportedOrMissingSchemaVersion_ThrowsInvalidDataException(string json, string found)
    {
        using var data = new RoutineTempData();
        Directory.CreateDirectory(data.Root);
        File.WriteAllText(data.FilePath, json);

        var error = Assert.Throws<InvalidDataException>(() => RoutineStore.Load());
        Assert.Contains("unsupported schemaVersion " + found, error.Message);
        Assert.Contains("expected 1", error.Message);
    }

    [Theory]
    [InlineData("{\"schemaVersion\":1,\"routines\":[{\"name\":\"First\",\"phrases\":[\"focus mode\"],\"steps\":[\"lock\"]},{\"name\":\"Second\",\"phrases\":[\"Focus, Mode!\"],\"steps\":[\"lock\"]}]}", "routine 2", "already used by routine")]
    [InlineData("{\"schemaVersion\":1,\"routines\":[{\"name\":\"  \",\"phrases\":[\"focus mode\"],\"steps\":[\"lock\"]}]}", "routine 1", "Enter a routine name.")]
    [InlineData("{\"schemaVersion\":1,\"routines\":[{\"name\":\"No steps\",\"phrases\":[\"focus mode\"],\"steps\":[]}]}", "routine 1", "Add at least one step.")]
    public void Load_InvalidRoutineContent_ThrowsFriendlyInvalidDataException(string json, string routineLabel, string reason)
    {
        using var data = new RoutineTempData();
        Directory.CreateDirectory(data.Root);
        File.WriteAllText(data.FilePath, json);

        var error = Assert.Throws<InvalidDataException>(() => RoutineStore.Load());
        Assert.Contains("Routines could not be loaded", error.Message);
        Assert.DoesNotContain("routines.json", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(routineLabel, error.Message);
        Assert.Contains(reason, error.Message);
        Assert.Contains("Reset the saved routines and try again", error.Message);
    }

    [Fact]
    public void Load_TrimsValuesAndAcceptsPascalCaseCommentsAndTrailingCommas()
    {
        using var data = new RoutineTempData();
        Directory.CreateDirectory(data.Root);
        var json = "{\n  // hand-edited routines file\n  \"SchemaVersion\": 1,\n  \"Routines\": [\n    { \"Name\": \" Focus mode \", \"Phrases\": [\" focus mode \", \" deep work \",], \"Steps\": [\" lock \",], },\n  ],\n}";
        File.WriteAllText(data.FilePath, json);

        var loaded = RoutineStore.Load();
        Assert.Single(loaded);
        Assert.Equal("Focus mode", loaded[0].Name);
        Assert.Equal(new[] { "focus mode", "deep work" }, loaded[0].Phrases.ToArray());
        Assert.Equal(new[] { "lock" }, loaded[0].Steps.ToArray());
    }

    [Fact]
    public void Load_MissingRoutinesArray_IsEmpty()
    {
        using var data = new RoutineTempData();
        Directory.CreateDirectory(data.Root);
        File.WriteAllText(data.FilePath, "{\"schemaVersion\":1}");
        Assert.Empty(RoutineStore.Load());
        File.WriteAllText(data.FilePath, "{\"schemaVersion\":1,\"routines\":[]}");
        Assert.Empty(RoutineStore.Load());
    }

    [Fact]
    public void Save_InvalidRoutine_ThrowsWithoutTouchingDisk()
    {
        using var data = new RoutineTempData();

        // Invalid input with no existing document: nothing is created.
        var noFile = Assert.Throws<ArgumentException>(() => RoutineStore.Save(new[] { RoutineFixtures.Valid(name: new string('x', 61)) }));
        Assert.Contains("60", noFile.Message);
        Assert.False(File.Exists(data.FilePath));
        Assert.False(Directory.Exists(data.Root) && Directory.GetFiles(data.Root).Length > 0);

        // Invalid input with an existing document: the previous file stays byte-for-byte intact and no temp remains.
        RoutineStore.Save(RoutineFixtures.Sample());
        var before = File.ReadAllBytes(data.FilePath);
        var duplicate = new[]
        {
            RoutineFixtures.Valid("One", new[] { "go" }),
            RoutineFixtures.Valid("Two", new[] { "GO!" }),
        };
        var duplicateError = Assert.Throws<ArgumentException>(() => RoutineStore.Save(duplicate));
        Assert.Contains("already used by routine \"One\"", duplicateError.Message);
        Assert.Equal(before, File.ReadAllBytes(data.FilePath));
        Assert.Equal(2, RoutineStore.Load().Count);
        Assert.Empty(Directory.GetFiles(data.Root, "*.tmp"));
    }

    [Fact]
    public void Save_LeavesOnlyRoutinesJsonBehind()
    {
        using var data = new RoutineTempData();
        RoutineStore.Save(RoutineFixtures.Sample());
        RoutineStore.Save(new[] { RoutineFixtures.Focus() });
        RoutineStore.Save(Array.Empty<VoiceRoutine>());

        Assert.Equal(new[] { data.FilePath }, Directory.GetFiles(data.Root));
        Assert.Empty(Directory.GetFiles(data.Root, "*.tmp"));
    }

    [Fact]
    public void SaveAndLoad_UnicodeTextIsReadableAndRoundTrips()
    {
        using var data = new RoutineTempData();
        var routines = new[]
        {
            new VoiceRoutine("Café mode", new[] { "café mode", "mode détente" }, new[] { "lock" }),
        };
        RoutineStore.Save(routines);

        var raw = File.ReadAllText(data.FilePath);
        Assert.Contains("Café mode", raw);
        Assert.Contains("café mode", raw);

        var loaded = RoutineStore.Load();
        Assert.Single(loaded);
        Assert.Equal("Café mode", loaded[0].Name);
        Assert.Equal(new[] { "café mode", "mode détente" }, loaded[0].Phrases.ToArray());
    }

    [Fact]
    public async Task SaveAndLoad_ConcurrentReadersAndWriters_NeverObserveCorruption()
    {
        using var data = new RoutineTempData();
        RoutineStore.Save(RoutineFixtures.Sample());

        var stop = 0;
        var readerErrors = new ConcurrentQueue<Exception>();
        var reader = Task.Run(() =>
        {
            while (Volatile.Read(ref stop) == 0)
            {
                try
                {
                    var loaded = RoutineStore.Load();
                    if (loaded.Count == 0) readerErrors.Enqueue(new InvalidOperationException("Unexpected empty routines list"));
                }
                catch (Exception ex)
                {
                    readerErrors.Enqueue(ex);
                }
                Thread.Sleep(1);
            }
        });

        try
        {
            Parallel.For(0, 24, i =>
            {
                if (i % 2 == 0) RoutineStore.Save(RoutineFixtures.Sample());
                else RoutineStore.Save(new[] { RoutineFixtures.Focus() });
            });
        }
        finally
        {
            Volatile.Write(ref stop, 1);
            await reader.WaitAsync(TimeSpan.FromSeconds(10));
        }

        Assert.Empty(readerErrors);
        var final = RoutineStore.Load();
        Assert.InRange(final.Count, 1, 2);
        Assert.Empty(Directory.GetFiles(data.Root, "*.tmp"));
    }

    [Fact]
    public void SaveThenLoad_RoundTripsSchedulesLastRunKeysAndLegacyRoutines()
    {
        using var data = new RoutineTempData();
        var routines = new[]
        {
            new VoiceRoutine("Morning", Array.Empty<string>(), new[] { "lock computer" }, RoutineSchedule.Daily(new TimeOnly(7, 30)) with { LastRunKey = "2026-12-24T07:30" }),
            new VoiceRoutine("One-off", new[] { "one off" }, new[] { "show desktop" }, RoutineSchedule.Once(new DateOnly(2030, 1, 2), new TimeOnly(9, 5))),
            RoutineFixtures.Focus(),
        };
        RoutineStore.Save(routines);

        var loaded = RoutineStore.Load();
        Assert.Equal(3, loaded.Count);
        Assert.Equal("Morning", loaded[0].Name);
        Assert.Empty(loaded[0].Phrases);
        var morning = loaded[0].Schedule!;
        Assert.Equal(RoutineScheduleKind.Daily, morning.Kind);
        Assert.Equal(new TimeOnly(7, 30), morning.Time);
        Assert.Null(morning.Date);
        Assert.Equal("2026-12-24T07:30", morning.LastRunKey);

        var oneOff = loaded[1].Schedule!;
        Assert.Equal(RoutineScheduleKind.Once, oneOff.Kind);
        Assert.Equal(new DateOnly(2030, 1, 2), oneOff.Date);
        Assert.Equal(new TimeOnly(9, 5), oneOff.Time);
        Assert.Null(oneOff.LastRunKey);
        Assert.Equal(new[] { "one off" }, loaded[1].Phrases.ToArray());

        Assert.Null(loaded[2].Schedule);
        Assert.Equal(new[] { "focus mode", "deep work" }, loaded[2].Phrases.ToArray());
    }

    [Fact]
    public void Save_WritesCompactScheduleJson_AndOmitsNullsForLegacyRows()
    {
        using var data = new RoutineTempData();
        RoutineStore.Save(new[]
        {
            new VoiceRoutine("Morning", Array.Empty<string>(), new[] { "lock computer" }, RoutineSchedule.Daily(new TimeOnly(7, 30)) with { LastRunKey = "2026-12-24T07:30" }),
            new VoiceRoutine("One-off", Array.Empty<string>(), new[] { "show desktop" }, RoutineSchedule.Once(new DateOnly(2030, 1, 2), new TimeOnly(9, 5))),
            RoutineFixtures.Focus(),
        });

        var json = File.ReadAllText(data.FilePath);
        Assert.Contains("\"schedule\": {", json);
        Assert.DoesNotContain("\"date\": null", json);
        using var document = JsonDocument.Parse(json);
        var entries = document.RootElement.GetProperty("routines");

        var daily = entries[0].GetProperty("schedule");
        Assert.Equal("daily", daily.GetProperty("kind").GetString());
        Assert.Equal("07:30", daily.GetProperty("time").GetString());
        Assert.Equal("2026-12-24T07:30", daily.GetProperty("lastRunKey").GetString());
        Assert.False(daily.TryGetProperty("date", out _), "a daily schedule should not write a date");

        var once = entries[1].GetProperty("schedule");
        Assert.Equal("once", once.GetProperty("kind").GetString());
        Assert.Equal("2030-01-02", once.GetProperty("date").GetString());
        Assert.Equal("09:05", once.GetProperty("time").GetString());
        Assert.False(once.TryGetProperty("lastRunKey", out _), "a fresh once schedule should not write a lastRunKey");

        Assert.False(entries[2].TryGetProperty("schedule", out _), "legacy/voice-only rows should not write a schedule");
    }

    [Fact]
    public void Load_LegacyRoutineWithoutSchedule_HasNullSchedule()
    {
        using var data = new RoutineTempData();
        Directory.CreateDirectory(data.Root);
        File.WriteAllText(data.FilePath, "{\"schemaVersion\":1,\"routines\":[{\"name\":\"Focus mode\",\"phrases\":[\"focus mode\"],\"steps\":[\"lock computer\"]}]}");

        var loaded = RoutineStore.Load();
        Assert.Single(loaded);
        Assert.Null(loaded[0].Schedule);
        Assert.Equal(new[] { "focus mode" }, loaded[0].Phrases.ToArray());
    }

    [Fact]
    public void Load_PastOnceSchedule_IsLoadableWithItsLastRunKey()
    {
        using var data = new RoutineTempData();
        Directory.CreateDirectory(data.Root);
        File.WriteAllText(data.FilePath, "{\"schemaVersion\":1,\"routines\":[{\"name\":\"Old one-off\",\"phrases\":[],\"steps\":[\"lock computer\"],\"schedule\":{\"kind\":\"once\",\"date\":\"2020-01-01\",\"time\":\"08:00\",\"lastRunKey\":\"2020-01-01T08:00\"}}]}");

        var loaded = RoutineStore.Load();
        Assert.Single(loaded);
        Assert.Empty(loaded[0].Phrases);
        var pastOnce = loaded[0].Schedule!;
        Assert.Equal(RoutineScheduleKind.Once, pastOnce.Kind);
        Assert.Equal(new DateOnly(2020, 1, 1), pastOnce.Date);
        Assert.Equal("2020-01-01T08:00", pastOnce.LastRunKey);
    }

    [Theory]
    [InlineData("{\"kind\":\"weekly\",\"time\":\"07:30\"}", "kind")]
    [InlineData("{\"kind\":\"daily\",\"time\":\"7:30\"}", "HH:mm")]
    [InlineData("{\"kind\":\"daily\",\"time\":\"25:99\"}", "HH:mm")]
    [InlineData("{\"kind\":\"once\",\"time\":\"07:30\"}", "date")]
    [InlineData("{\"kind\":\"once\",\"date\":\"2026-13-99\",\"time\":\"07:30\"}", "date")]
    public void Load_InvalidSchedule_ThrowsFriendlyInvalidDataException(string scheduleJson, string expected)
    {
        using var data = new RoutineTempData();
        Directory.CreateDirectory(data.Root);
        var json = "{\"schemaVersion\":1,\"routines\":[{\"name\":\"Bad\",\"phrases\":[\"bad\"],\"steps\":[\"lock computer\"],\"schedule\":" + scheduleJson + "}]}";
        File.WriteAllText(data.FilePath, json);

        var error = Assert.Throws<InvalidDataException>(() => RoutineStore.Load());
        Assert.Contains("routine 1 has an invalid schedule", error.Message);
        Assert.Contains(expected, error.Message);
        Assert.Contains("Reset the saved routines and try again", error.Message);
    }

    [Fact]
    public void Save_InvalidSchedule_ThrowsArgumentExceptionWithoutWriting()
    {
        using var data = new RoutineTempData();
        var invalid = new VoiceRoutine("Bad", new[] { "bad" }, new[] { "lock computer" }, new RoutineSchedule { Kind = RoutineScheduleKind.Once, Time = new TimeOnly(7, 30) });
        var error = Assert.Throws<ArgumentException>(() => RoutineStore.Save(new[] { invalid }));
        Assert.Contains("date", error.Message);
        Assert.False(File.Exists(data.FilePath));
    }
}
