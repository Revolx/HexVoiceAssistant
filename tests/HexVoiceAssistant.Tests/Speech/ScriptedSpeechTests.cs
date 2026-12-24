using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.Channels;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// Covers the test-only scripted local speech seam end to end: script parsing, the scripted
/// <see cref="IHexDictationSession"/> event timeline, the real <see cref="HandsFreePolicy"/> through
/// <see cref="HandsFreeRunner"/>, and scripted push-to-talk. No microphone and no Whisper model is used.
/// </summary>
[Collection(SettingsStoreCollection.Name)]
public class ScriptedSpeechTests : IDisposable
{
    private const string WakeScript = """
        {
          "final": "hey computer open notepad",
          "steps": [
            { "atMs": 0, "rmsDb": -90, "peakDb": -90 },
            { "atMs": 250, "rmsDb": -28, "peakDb": -14, "partial": "hey computer" },
            { "atMs": 800, "partial": "hey computer open notepad" },
            { "atMs": 1400, "rmsDb": -95, "peakDb": -95 }
          ]
        }
        """;

    private const string StopPhraseScript = """
        {
          "final": "hey computer open notepad",
          "steps": [
            { "atMs": 0, "rmsDb": -90, "peakDb": -90 },
            { "atMs": 250, "rmsDb": -28, "peakDb": -14, "partial": "hey computer open notepad" },
            { "atMs": 650, "partial": "hey computer open notepad stop listening" },
            { "atMs": 4000, "rmsDb": -90, "peakDb": -90 }
          ]
        }
        """;

    private const string NoWakeThenWakeScript = """
        {
          "sessions": [
            {
              "final": "",
              "steps": [
                { "atMs": 0, "rmsDb": -90, "peakDb": -90 },
                { "atMs": 200, "rmsDb": -28, "peakDb": -14, "partial": "hello there" },
                { "atMs": 600, "rmsDb": -90, "peakDb": -90 }
              ]
            },
            {
              "final": "hey computer open notepad",
              "steps": [
                { "atMs": 0, "rmsDb": -90, "peakDb": -90 },
                { "atMs": 250, "rmsDb": -28, "peakDb": -14, "partial": "hey computer" },
                { "atMs": 700, "partial": "hey computer open notepad" },
                { "atMs": 1300, "rmsDb": -90, "peakDb": -90 }
              ]
            }
          ]
        }
        """;

    private readonly DataRoot _data = new();

    public void Dispose() => _data.Dispose();

    // ---------------------------------------------------------------- script parsing

    [Fact]
    public void Parse_ShorthandSession_InheritsLevels_AndReadsPartialShorthand()
    {
        var script = LocalSpeechScript.Parse(WakeScript);
        var session = Assert.Single(script.Sessions);

        Assert.Equal("hey computer open notepad", session.FinalText);
        Assert.Equal(0, session.FinalDelayMilliseconds);
        Assert.Equal(4, session.Steps.Count);

        Assert.Equal(0, session.Steps[0].AtMs);
        Assert.Equal(-90, session.Steps[0].RmsDb);
        Assert.Equal(-90, session.Steps[0].PeakDb);
        Assert.False(session.Steps[0].HasPartial);

        var first = session.Steps[1];
        Assert.Equal(250, first.AtMs);
        Assert.Equal(-28, first.RmsDb);
        Assert.Equal(-14, first.PeakDb);
        Assert.True(first.HasPartial);
        Assert.Equal(string.Empty, first.Stable);
        Assert.Equal("hey computer", first.Tentative);

        // Step 2 omits rmsDb/peakDb: they inherit the previous step's levels.
        Assert.Equal(800, session.Steps[2].AtMs);
        Assert.Equal(-28, session.Steps[2].RmsDb);
        Assert.Equal(-14, session.Steps[2].PeakDb);
        Assert.Equal("hey computer open notepad", session.Steps[2].Tentative);

        Assert.False(session.Steps[3].HasPartial);
        Assert.Equal(-95, session.Steps[3].RmsDb);
    }

    [Fact]
    public void Parse_SupportsSessionsArray_BareArray_StableTentative_AndOutOfOrderSteps()
    {
        var withSessions = LocalSpeechScript.Parse("""
            { "sessions": [
                { "final": "one", "steps": [] },
                { "final": "two", "steps": [
                    { "atMs": 200, "rmsDb": -20, "stable": "hey", "tentative": "computer" },
                    { "atMs": 100, "rmsDb": -90, "peakDb": -90, "tentative": "hey" },
                    { "atMs": 300, "finalDelayMs": 5, "stable": "done" }
                  ] }
              ] }
            """);
        Assert.Equal(2, withSessions.Sessions.Count);
        Assert.Equal("one", withSessions.Sessions[0].FinalText);
        var steps = withSessions.Sessions[1].Steps;
        Assert.Equal(new long[] { 100, 200, 300 }, steps.Select(step => step.AtMs).ToArray());
        Assert.True(steps[0].HasPartial);
        Assert.Equal(string.Empty, steps[0].Stable);
        Assert.Equal("hey", steps[0].Tentative);
        Assert.Equal(-90, steps[0].RmsDb); // inherited by the later step's omitted peakDb too
        Assert.True(steps[1].HasPartial);
        Assert.Equal("hey", steps[1].Stable);
        Assert.Equal("computer", steps[1].Tentative);
        Assert.True(steps[2].HasPartial);
        Assert.Equal("done", steps[2].Stable);
        Assert.Equal(string.Empty, steps[2].Tentative);

        var bare = LocalSpeechScript.Parse("[ { \"final\": \"a\" }, { \"final\": \"b\", \"finalDelayMs\": 25 } ]");
        Assert.Equal(2, bare.Sessions.Count);
        Assert.Equal("b", bare.Sessions[1].FinalText);
        Assert.Equal(25, bare.Sessions[1].FinalDelayMilliseconds);
        Assert.Empty(bare.Sessions[0].Steps);
    }

    [Fact]
    public void Parse_RejectsMalformedScripts_WithReadableFormatErrors()
    {
        var bad = new[]
        {
            "",
            "   ",
            "{ not json",
            "null",
            "42",
            "{ \"steps\": \"nope\" }",
            "{ \"steps\": [ 5 ] }",
            "{ \"steps\": [ { \"atMs\": -1 } ] }",
            "{ \"steps\": [ { \"atMs\": 1.5 } ] }",
            "{ \"steps\": [ { \"partial\": 5 } ] }",
            "{ \"steps\": [ { \"rmsDb\": \"loud\" } ] }",
            "{ \"final\": 5 }",
            "{ \"finalDelayMs\": -5 }",
            "{ \"sessions\": {} }",
        };
        foreach (var json in bad)
        {
            var error = Assert.Throws<FormatException>(() => LocalSpeechScript.Parse(json));
            Assert.False(string.IsNullOrWhiteSpace(error.Message));
        }
    }

    [Fact]
    public void Load_ReadsInlineJsonOrAFile_AndFailsClearlyForAMissingFile()
    {
        Assert.Equal("inline", LocalSpeechScript.Load("{ \"final\": \"inline\" }").Sessions[0].FinalText);
        var path = Path.Combine(Path.GetTempPath(), "hexvoice-script-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, "{ \"final\": \"from file\" }");
            Assert.Equal("from file", LocalSpeechScript.Load(path).Sessions[0].FinalText);
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }
        Assert.Throws<FileNotFoundException>(() => LocalSpeechScript.Load(Path.Combine(Path.GetTempPath(), "hexvoice-missing-" + Guid.NewGuid().ToString("N") + ".json")));
    }

    // ---------------------------------------------------------------- scripted session event contract

    [Fact]
    public async Task ScriptedSession_EmitsLevelsBeforePartials_ReturnsBaseFinal_AndEndsCleanly()
    {
        using var client = new LocalDictationClient(LocalSpeechOptions.Default with { ScriptedHandsFreeScript = WakeScript });
        var capabilities = await client.GetCapabilitiesAsync(default);
        Assert.True(capabilities.ServiceCapture);
        Assert.True(capabilities.DictationPartials);
        Assert.True(capabilities.Streams);
        Assert.True(capabilities.Control);

        await using var session = await client.StartDictationAsync("HexVoiceAssistant", default);
        Assert.True(session.Id > 0);

        var first = await ReadUntilAsync(session, ev => ev is HexPartialEvent, 8000);
        var firstPartial = Assert.IsType<HexPartialEvent>(first[^1]);
        Assert.Equal(string.Empty, firstPartial.Stable);
        Assert.Equal("hey computer", firstPartial.Tentative);
        Assert.Contains(first.Take(first.Count - 1), ev => ev is HexLevelEvent);
        var firstLevel = Assert.IsType<HexLevelEvent>(first[0]);
        Assert.True(firstLevel.RmsDb < -50);

        var second = await ReadUntilAsync(session, ev => ev is HexPartialEvent, 8000);
        var secondPartial = Assert.IsType<HexPartialEvent>(second[^1]);
        Assert.Equal("hey computer open notepad", secondPartial.Tentative);

        var final = await session.FinishAsync(default);
        Assert.Equal("hey computer open notepad", final);
        Assert.Equal(final, await session.FinishAsync(default)); // shared result

        var tail = await DrainAsync(session);
        var ended = Assert.Single(tail.OfType<HexSessionEndedEvent>());
        Assert.Null(ended.ErrorCode);
        Assert.Empty(tail.OfType<HexPartialEvent>());
    }

    [Fact]
    public async Task ScriptedSession_CancelDiscards_TheSessionAndEmitsCancelledEnd()
    {
        using var client = new LocalDictationClient(LocalSpeechOptions.Default with { ScriptedHandsFreeScript = WakeScript });
        await using var session = await client.StartDictationAsync("HexVoiceAssistant", default);
        var first = await ReadUntilAsync(session, ev => ev is HexPartialEvent, 8000);
        Assert.Contains(first, ev => ev is HexPartialEvent);

        await session.CancelAsync(default);
        await session.CancelAsync(default); // no-op
        Assert.Equal(string.Empty, await session.FinishAsync(default));

        var tail = await DrainAsync(session);
        Assert.Contains(tail, ev => ev is HexSessionEndedEvent { ErrorCode: "cancelled" });
        Assert.Empty(tail.OfType<HexPartialEvent>());
    }

    [Fact]
    public async Task ScriptedClient_InvalidScript_ThrowsHexLocalApiException_WithStableCode()
    {
        using var client = new LocalDictationClient(LocalSpeechOptions.Default with { ScriptedHandsFreeScript = "{ not json" });
        Assert.True((await client.GetCapabilitiesAsync(default)).ServiceCapture);

        var error = await Assert.ThrowsAsync<HexLocalApiException>(() => client.StartDictationAsync("HexVoiceAssistant", default));
        Assert.Equal("e2e-script-invalid", error.Code);
        Assert.Contains("HANDSFREE_SCRIPT_INVALID", _data.LogText);
    }

    [Fact]
    public async Task ScriptedSessions_AfterTheScript_StaySilentInsteadOfReplayingCommands()
    {
        var script = "{ \"final\": \"should not repeat\", \"steps\": [ { \"atMs\": 0, \"rmsDb\": -90, \"peakDb\": -90 }, { \"atMs\": 100, \"rmsDb\": -28, \"peakDb\": -14, \"partial\": \"hey computer open notepad\" } ] }";
        using var client = new LocalDictationClient(LocalSpeechOptions.Default with { ScriptedHandsFreeScript = script });

        await using (var firstSession = await client.StartDictationAsync("HexVoiceAssistant", default))
        {
            var seen = await ReadUntilAsync(firstSession, ev => ev is HexPartialEvent, 8000);
            Assert.Contains(seen, ev => ev is HexPartialEvent);
            await firstSession.CancelAsync(default);
        }

        await using var secondSession = await client.StartDictationAsync("HexVoiceAssistant", default);
        var silent = new List<HexDictationEvent>();
        for (var i = 0; i < 5; i++) silent.Add(await ReadEventAsync(secondSession, 5000));
        Assert.All(silent, ev => Assert.IsType<HexLevelEvent>(ev));
        Assert.All(silent.Cast<HexLevelEvent>(), level =>
        {
            Assert.True(level.RmsDb < -50);
            Assert.True(level.PeakDb < -40);
        });
        Assert.Equal(string.Empty, await secondSession.FinishAsync(default));
    }

    [Fact]
    public async Task ScriptedSession_LastStepSilence_EmitsSilenceForThePolicyToFinish()
    {
        using var client = new LocalDictationClient(LocalSpeechOptions.Default with { ScriptedHandsFreeScript = WakeScript });
        await using var session = await client.StartDictationAsync("HexVoiceAssistant", default);
        // Wait until the scripted timeline reaches the final (silent) step at 1400 ms.
        var stopwatch = Stopwatch.StartNew();
        HexLevelEvent? last = null;
        while (stopwatch.ElapsedMilliseconds < 6000)
        {
            var ev = await ReadEventAsync(session, 3000);
            if (ev is HexLevelEvent level) last = level;
            if (stopwatch.ElapsedMilliseconds >= 1700 && last is { RmsDb: < -50, PeakDb: < -40 }) break;
        }
        Assert.NotNull(last);
        Assert.True(last!.RmsDb < -50);
        Assert.True(last.PeakDb < -40);
        await session.CancelAsync(default);
    }

    // ---------------------------------------------------------------- scripted push-to-talk

    [Fact]
    public async Task ScriptedPushToTalk_ReturnsConfiguredText_WithoutOpeningAMicrophone()
    {
        using var engine = new LocalSpeechEngine(LocalSpeechOptions.Default with { ScriptedPushToTalkText = "  open notepad  " });
        var session = engine.StartPushToTalk();
        try
        {
            Assert.True(session.IsRecording);
            Assert.Equal("open notepad", await session.StopAndTranscribeAsync(default));
            Assert.False(session.IsRecording);
            Assert.Equal("open notepad", await session.StopAndTranscribeAsync(default)); // shared result
        }
        finally
        {
            await session.DisposeAsync();
        }
    }

    [Fact]
    public async Task ScriptedPushToTalk_BlankTextIsSilence_AndCancelDiscards()
    {
        using var engine = new LocalSpeechEngine(LocalSpeechOptions.Default with { ScriptedPushToTalkText = "   " });
        var silent = engine.StartPushToTalk();
        Assert.Null(await silent.StopAndTranscribeAsync(default));
        await silent.DisposeAsync();

        using var engine2 = new LocalSpeechEngine(LocalSpeechOptions.Default with { ScriptedPushToTalkText = "open notepad" });
        var cancelled = engine2.StartPushToTalk();
        await cancelled.CancelAsync(default);
        Assert.Null(await cancelled.StopAndTranscribeAsync(default));
        await cancelled.DisposeAsync();
    }

    [Fact]
    public async Task PushToTalkSession_PublicCtor_RequiresStart_AndWorksWithScriptedText()
    {
        var options = LocalSpeechOptions.Default with { ScriptedPushToTalkText = "take a screenshot" };
        await using var session = new LocalPushToTalkSession(options);
        Assert.False(session.IsRecording);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.StopAndTranscribeAsync(default));
        await session.StartAsync();
        Assert.True(session.IsRecording);
        Assert.Equal("take a screenshot", await session.StopAndTranscribeAsync(default));
    }

    // ---------------------------------------------------------------- environment seams

    [Fact]
    public void OptionsFromEnvironment_IsInertWhenNothingIsSet()
    {
        var oldPtt = Environment.GetEnvironmentVariable(LocalSpeechOptions.PttTextEnvironmentVariable);
        var oldScript = Environment.GetEnvironmentVariable(LocalSpeechOptions.HandsFreeScriptEnvironmentVariable);
        try
        {
            Environment.SetEnvironmentVariable(LocalSpeechOptions.PttTextEnvironmentVariable, null);
            Environment.SetEnvironmentVariable(LocalSpeechOptions.HandsFreeScriptEnvironmentVariable, null);
            var options = LocalSpeechOptions.FromEnvironment();
            Assert.Null(options.ScriptedPushToTalkText);
            Assert.Null(options.ScriptedHandsFreeScript);
            // 0.45 near-instant partial defaults: 200 ms interval / 3 s window / 250 ms voiced minimum / 600 ms tail.
            Assert.Equal(200, options.PartialIntervalMilliseconds);
            Assert.Equal(3, options.PartialWindowSeconds);
            Assert.Equal(250, options.PartialMinimumMilliseconds);
            Assert.Equal(600, options.PartialTailMilliseconds);
            Assert.Equal(-50, options.VoiceRmsDb);
            Assert.Equal(-40, options.VoicePeakDb);
            Assert.Equal(30, options.MaxUtteranceSeconds);
        }
        finally
        {
            Environment.SetEnvironmentVariable(LocalSpeechOptions.PttTextEnvironmentVariable, oldPtt);
            Environment.SetEnvironmentVariable(LocalSpeechOptions.HandsFreeScriptEnvironmentVariable, oldScript);
        }
    }

    [Fact]
    public async Task EnvironmentSeams_DriveEngineAndClient_WithoutAnyAudioHardware()
    {
        var oldPtt = Environment.GetEnvironmentVariable(LocalSpeechOptions.PttTextEnvironmentVariable);
        var oldScript = Environment.GetEnvironmentVariable(LocalSpeechOptions.HandsFreeScriptEnvironmentVariable);
        try
        {
            Environment.SetEnvironmentVariable(LocalSpeechOptions.PttTextEnvironmentVariable, "open notepad");
            Environment.SetEnvironmentVariable(LocalSpeechOptions.HandsFreeScriptEnvironmentVariable, WakeScript);

            using (var engine = new LocalSpeechEngine())
            {
                var ptt = engine.StartPushToTalk();
                Assert.Equal("open notepad", await ptt.StopAndTranscribeAsync(default));
                await ptt.DisposeAsync();
            }

            using var client = new LocalDictationClient();
            var flags = await client.GetCapabilitiesAsync(default);
            Assert.Equal(new HexApiCapabilities(true, true, true, true), flags);
            await using var session = await client.StartDictationAsync("HexVoiceAssistant", default);
            var seen = await ReadUntilAsync(session, ev => ev is HexPartialEvent, 8000);
            Assert.Equal("hey computer", Assert.IsType<HexPartialEvent>(seen[^1]).Tentative);
            await session.CancelAsync(default);
        }
        finally
        {
            Environment.SetEnvironmentVariable(LocalSpeechOptions.PttTextEnvironmentVariable, oldPtt);
            Environment.SetEnvironmentVariable(LocalSpeechOptions.HandsFreeScriptEnvironmentVariable, oldScript);
        }
    }

    // ---------------------------------------------------------------- real HandsFreeRunner + HandsFreePolicy

    [Fact]
    public async Task HandsFreeRunner_ScriptedLocalSpeech_WakesOnPartial_AndExecutesPostWakeCommand()
    {
        Assert.Equal("open notepad", await RunHandsFreeCommandAsync(WakeScript));
    }

    [Fact]
    public async Task HandsFreeRunner_ScriptedLocalSpeech_StopPhraseFinishesBeforeSilence()
    {
        Assert.Equal("open notepad", await RunHandsFreeCommandAsync(StopPhraseScript));
    }

    [Fact]
    public async Task HandsFreeRunner_ScriptedLocalSpeech_NoWakeIsDiscarded_AndTheNextSessionCanWake()
    {
        Assert.Equal("open notepad", await RunHandsFreeCommandAsync(NoWakeThenWakeScript, timeoutSeconds: 25));
    }

    [Fact]
    public async Task HandsFreeRunner_ScriptedLocalSpeech_SilenceOnlyNeverFinishesOrExecutes()
    {
        const string silenceOnly = "{ \"final\": \"must not be used\", \"steps\": [ { \"atMs\": 0, \"rmsDb\": -90, \"peakDb\": -90 }, { \"atMs\": 200, \"rmsDb\": -92, \"peakDb\": -92 } ] }";
        using var client = new LocalDictationClient(LocalSpeechOptions.Default with { ScriptedHandsFreeScript = silenceOnly });
        var options = HandsFreeRunner.OptionsFromSettings(new AppSettings { WakePhrase = "hey computer", StopPhrase = "stop listening", SilenceGraceMilliseconds = 300 });
        var executed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var notifications = new ConcurrentQueue<string>();
        using var cts = new CancellationTokenSource();
        var runner = new HandsFreeRunner(options, client, (_, _) => { }, (text, _) => { executed.TrySetResult(text); return Task.CompletedTask; }, message => notifications.Enqueue(message));
        var run = runner.RunAsync(cts.Token);
        try
        {
            await Task.Delay(1200);
            Assert.False(executed.Task.IsCompleted, "silence must never finish a hands-free session; notifications: " + string.Join(" | ", notifications));
        }
        finally
        {
            cts.Cancel();
            try { await run.WaitAsync(TimeSpan.FromSeconds(10)); } catch { }
        }
    }

    // ---------------------------------------------------------------- helpers

    private async Task<string> RunHandsFreeCommandAsync(string script, int timeoutSeconds = 20)
    {
        using var client = new LocalDictationClient(LocalSpeechOptions.Default with { ScriptedHandsFreeScript = script });
        var options = HandsFreeRunner.OptionsFromSettings(new AppSettings
        {
            WakePhrase = "hey computer",
            StopPhrase = "stop listening",
            SilenceGraceMilliseconds = 300,
        });
        var command = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var notifications = new ConcurrentQueue<string>();
        using var cts = new CancellationTokenSource();
        var runner = new HandsFreeRunner(
            options,
            client,
            (_, _) => { },
            (text, _) => { command.TrySetResult(text); return Task.CompletedTask; },
            message => notifications.Enqueue(message));
        var run = runner.RunAsync(cts.Token);
        try
        {
            return await command.Task.WaitAsync(TimeSpan.FromSeconds(timeoutSeconds));
        }
        catch (TimeoutException)
        {
            throw new TimeoutException("Hands-free runner did not execute a command within " + timeoutSeconds + " s. Notifications: " + string.Join(" | ", notifications));
        }
        finally
        {
            cts.Cancel();
            try { await run.WaitAsync(TimeSpan.FromSeconds(10)); } catch { }
        }
    }

    private static async Task<HexDictationEvent> ReadEventAsync(IHexDictationSession session, int timeoutMs = 5000)
    {
        return await session.Events.ReadAsync().AsTask().WaitAsync(TimeSpan.FromMilliseconds(timeoutMs));
    }

    private static async Task<List<HexDictationEvent>> ReadUntilAsync(IHexDictationSession session, Func<HexDictationEvent, bool> predicate, int timeoutMs)
    {
        var seen = new List<HexDictationEvent>();
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.ElapsedMilliseconds < timeoutMs)
        {
            var ev = await ReadEventAsync(session, Math.Max(1, timeoutMs - (int)stopwatch.ElapsedMilliseconds));
            seen.Add(ev);
            if (predicate(ev)) return seen;
        }
        throw new TimeoutException("Timed out waiting for the scripted event; saw " + seen.Count + " events.");
    }

    private static async Task<List<HexDictationEvent>> DrainAsync(IHexDictationSession session)
    {
        var drained = new List<HexDictationEvent>();
        while (await session.Events.WaitToReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)))
        {
            while (session.Events.TryRead(out var ev)) drained.Add(ev);
        }
        return drained;
    }

    private sealed class DataRoot : IDisposable
    {
        private readonly string? _previous;

        public DataRoot()
        {
            Root = Path.Combine(Path.GetTempPath(), "hexvoice-scripted-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
            _previous = Environment.GetEnvironmentVariable("HEXVOICE_DATA_ROOT");
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", Root);
        }

        public string Root { get; }

        public string LogText
        {
            get
            {
                var path = Path.Combine(Root, "logs", "activity.log");
                return File.Exists(path) ? File.ReadAllText(path) : string.Empty;
            }
        }

        public void Dispose()
        {
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", _previous);
            try { Directory.Delete(Root, recursive: true); } catch { }
        }
    }
}
