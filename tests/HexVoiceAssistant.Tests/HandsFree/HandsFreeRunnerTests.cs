using System.Globalization;
using System.Threading.Channels;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// In-process HandsFreeRunner tests with fake Hex dictation sessions. They cover the production
/// wake/final mismatch: live partial snapshots wake the policy, then Hex's FinishAsync transcript
/// does not repeat the wake phrase (or is empty). AppLog is isolated with HEXVOICE_DATA_ROOT in the
/// non-parallel settings collection, like the other tests that touch data-root paths.
/// </summary>
[Collection(SettingsStoreCollection.Name)]
public class HandsFreeRunnerTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    // 0.49 visible paused status while the speaker guard suppresses wake detection (wake phrase "bot").
    private const string PausedBotMessage = "Speaker audio playing - wake paused. Say \"bot\" after it stops.";
    private const string ListeningBotMessage = "Hands-free listening - microphone on. Say \"bot\" to start.";

    private static HandsFreeOptions Options(double silenceSeconds = 0.25, double resetSeconds = 0.25, double maxSeconds = 30, string wake = "hey pc") =>
        new(
            wake,
            "stop listening",
            TimeSpan.FromSeconds(silenceSeconds),
            TimeSpan.FromSeconds(resetSeconds),
            MaxUtterance: TimeSpan.FromSeconds(maxSeconds));

    // 0.49: production-like guard options (Strict + guard on) used by the hardening tests below.
    private static HandsFreeOptions GuardOptions(double silenceSeconds = 0.25, double resetSeconds = 0.25, string wake = "bot") =>
        Options(wake: wake, silenceSeconds: silenceSeconds, resetSeconds: resetSeconds) with
        {
            WakeSensitivity = HandsFreeSettings.WakeSensitivityStrict,
            IgnoreSpeakerAudio = true,
        };

    // ------------------------------------------------------------------ OptionsFromSettings (auto-endpoint in ms)

    [Fact]
    public void OptionsFromSettings_Default_UsesTheAutomatic1250MillisecondEndpoint()
    {
        var options = HandsFreeRunner.OptionsFromSettings(new AppSettings());

        // 0.47.0: default silence grace 500 -> 1250 ms.
        Assert.Equal(TimeSpan.FromMilliseconds(1250), options.SilenceGrace);
        Assert.Equal("hey computer", options.WakePhrase);
        Assert.Equal("stop listening", options.StopPhrase);
        // 0.45: faster partials (200 ms interval / 3 s window / 250 ms voiced minimum / 600 ms tail), tiny
        // pre-warm and mismatch recovery bring the passive reset grace back down from 2.5 s to 1.5 s.
        Assert.Equal(TimeSpan.FromMilliseconds(1500), options.ResetGrace);
        Assert.Equal(TimeSpan.FromSeconds(30), options.MaxUtterance);
    }

    [Theory]
    [InlineData(250, 250)]
    [InlineData(500, 500)]
    [InlineData(750, 750)]
    [InlineData(7000, 7000)]
    [InlineData(10000, 10000)]
    public void OptionsFromSettings_MapsSilenceGraceMillisecondsToThePolicyGrace(int configuredMs, int expectedMs)
    {
        var options = HandsFreeRunner.OptionsFromSettings(new AppSettings { SilenceGraceMilliseconds = configuredMs });

        Assert.Equal(TimeSpan.FromMilliseconds(expectedMs), options.SilenceGrace);
    }

    [Fact]
    public void OptionsFromSettings_NormalizesOutOfRangeAndSnapsSilenceGraceMilliseconds()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(250), HandsFreeRunner.OptionsFromSettings(new AppSettings { SilenceGraceMilliseconds = 0 }).SilenceGrace);
        Assert.Equal(TimeSpan.FromMilliseconds(10000), HandsFreeRunner.OptionsFromSettings(new AppSettings { SilenceGraceMilliseconds = 99999 }).SilenceGrace);
        Assert.Equal(TimeSpan.FromMilliseconds(750), HandsFreeRunner.OptionsFromSettings(new AppSettings { SilenceGraceMilliseconds = 760 }).SilenceGrace);
    }

    [Fact]
    public void OptionsFromSettings_IgnoresTheLegacySecondsField_WhenLoadedFromOldJson()
    {
        var json = "{\"SilenceGraceSeconds\": 9, \"ActivationMode\": \"OpenMic\"}";
        var settings = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(json, new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

        var options = HandsFreeRunner.OptionsFromSettings(settings);

        Assert.Equal(TimeSpan.FromMilliseconds(1250), options.SilenceGrace);
        Assert.Equal(1250, settings.SilenceGraceMilliseconds);
    }

    [Fact]
    public void OptionsFromSettings_Uses1250Ms_AfterTheLegacy750DefaultIsMigrated()
    {
        var settings = new AppSettings { LastRunVersion = "0.24.1", SilenceGraceMilliseconds = 750 };
        Assert.True(SettingsStore.MigrateSilenceGraceDefault(settings));

        var options = HandsFreeRunner.OptionsFromSettings(settings);

        // 0.47.0: a 0.24 profile chains 750 -> 500 -> 1250.
        Assert.Equal(TimeSpan.FromMilliseconds(1250), options.SilenceGrace);
    }

    // ------------------------------------------------------------------ 0.48 wake sensitivity + speaker guard

    [Fact]
    public void OptionsFromSettings_MapsWakeSensitivity_StrictByDefault_AndSpeakerGuardOnByDefault()
    {
        var defaults = HandsFreeRunner.OptionsFromSettings(new AppSettings { WakePhrase = "bot" });
        Assert.Equal("strict", defaults.WakeSensitivity);
        Assert.True(defaults.IgnoreSpeakerAudio);

        Assert.Equal("balanced", HandsFreeRunner.OptionsFromSettings(new AppSettings { WakeSensitivity = "balanced" }).WakeSensitivity);
        Assert.Equal("broad", HandsFreeRunner.OptionsFromSettings(new AppSettings { WakeSensitivity = "broad" }).WakeSensitivity);
        Assert.Equal("strict", HandsFreeRunner.OptionsFromSettings(new AppSettings { WakeSensitivity = "bogus" }).WakeSensitivity);
        Assert.False(HandsFreeRunner.OptionsFromSettings(new AppSettings { IgnoreSpeakerAudio = false }).IgnoreSpeakerAudio);
    }

    [Fact]
    public async Task RunAsync_Local_StrictDefault_RejectsBoth_AndWakesOnExactBot()
    {
        await using var scope = new RunnerScope();
        var rejected = scope.Client.Enqueue("both open chrome");
        rejected.EmitPartial("both open chrome");
        var accepted = scope.Client.Enqueue("open chrome");
        accepted.EmitPartial("bot open chrome");
        scope.Start(Options(wake: "bot") with { WakeSensitivity = HandsFreeSettings.WakeSensitivityStrict }, legacyHex: false);

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open chrome", command);
        Assert.Equal(new[] { "open chrome" }, scope.Recorder.Commands);
        var log = scope.Log;
        Assert.Contains("HANDSFREE_DISCARDED: reason=no-wake; detail=base-no-wake", log);
        Assert.Contains("WAKE_MATCH: source=partial; fuzzy=no; leadin=no; family=no; recovered=no", log);
        Assert.Contains("; sensitivity=strict", log);
        Assert.DoesNotContain("both", log); // never logs transcript text
        Assert.DoesNotContain("fuzzy=yes", log);
    }

    [Fact]
    public async Task RunAsync_Local_StrictBaseFinal_BlocksBoth_AndAcceptsBotWithSensitivityMetadata()
    {
        await using var scope = new RunnerScope();
        // No partials: voice activity alone reaches the local base-final passive check.
        var rejected = scope.Client.Enqueue("both open chrome");
        rejected.EmitLevel(-20, -10);
        var accepted = scope.Client.Enqueue("bot open chrome");
        accepted.EmitLevel(-20, -10);
        scope.Start(Options(wake: "bot") with { WakeSensitivity = HandsFreeSettings.WakeSensitivityStrict }, legacyHex: false);

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open chrome", command);
        Assert.Equal(new[] { "open chrome" }, scope.Recorder.Commands);
        var log = scope.Log;
        Assert.Contains("HANDSFREE_DISCARDED: reason=no-wake; detail=base-no-wake", log);
        Assert.Contains("WAKE_MATCH: source=base-final; fuzzy=no; leadin=no; family=no; sensitivity=strict", log);
        Assert.DoesNotContain("fuzzy=yes", log);
    }

    [Fact]
    public async Task RunAsync_Local_BalancedWake_AcceptsBoth_AndLogsSensitivity()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("open chrome");
        session.EmitPartial("both open chrome");
        scope.Start(Options(wake: "bot") with { WakeSensitivity = HandsFreeSettings.WakeSensitivityBalanced }, legacyHex: false);

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open chrome", command);
        Assert.Contains("WAKE_MATCH: source=partial; fuzzy=yes; leadin=no; family=no; recovered=no", scope.Log);
        Assert.Contains("; sensitivity=balanced", scope.Log);
    }

    [Fact]
    public async Task RunAsync_Local_Strict_CloseSpellingDoesNotEmitTheNoWakeNearMissNotice()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("both open calculator");
        session.EmitPartial("both open calculator");
        scope.Start(Options(wake: "bot") with { WakeSensitivity = HandsFreeSettings.WakeSensitivityStrict }, legacyHex: false);

        await WaitForLogAsync(scope, "HANDSFREE_DISCARDED: reason=no-wake; detail=base-no-wake");
        await Task.Delay(150);

        Assert.Empty(scope.Recorder.Commands);
        Assert.DoesNotContain("WAKE_MATCH", scope.Log);
        Assert.Empty(scope.Diagnostics); // Strict: "both" is not treated as a plausible wake attempt.
    }

    [Fact]
    public async Task RunAsync_SpeakerGuard_SuppressesPassiveWake_ThenWakesAfterClear()
    {
        await using var scope = new RunnerScope();
        double? peak = 0.4;
        var session = scope.Client.Enqueue("open chrome");
        scope.Start(
            Options(wake: "bot", silenceSeconds: 0.25, resetSeconds: 0.25) with
            {
                WakeSensitivity = HandsFreeSettings.WakeSensitivityStrict,
                IgnoreSpeakerAudio = true,
            },
            legacyHex: false,
            speakerPeak: () => peak);

        await WaitForLogAsync(scope, "SPEAKER_GUARD: state=active; peak=0.4; action=suppress-wake; sensitivity=strict");
        await WaitForLogAsync(scope, "WAKE_SUPPRESSED: reason=speaker-audio");
        // 0.49: the pause is visible as a Listening status message while the guard suppresses wake detection.
        Assert.Contains(scope.Reports, r => r.State == AssistantState.Listening && r.Message == PausedBotMessage);

        // The exact wake phrase arrives while the speaker peak is high: it must never wake or run a command.
        session.EmitPartial("bot open chrome");
        await Task.Delay(450);
        Assert.Empty(scope.Recorder.Commands);
        Assert.DoesNotContain("WAKE_MATCH", scope.Log);
        Assert.DoesNotContain("HANDSFREE_FINISHED", scope.Log);

        // Speaker audio stops: the gate holds ~600 ms, then clears and normal wake matching resumes.
        peak = 0.0;
        await WaitForLogAsync(scope, "SPEAKER_GUARD: state=clear");
        // 0.49: clearing the gate restores the normal Listening message before the next wake.
        Assert.Contains(scope.Reports, r => r.State == AssistantState.Listening && r.Message == ListeningBotMessage);
        var reportMessages = scope.Reports.Select(r => r.Message).ToArray();
        Assert.True(Array.IndexOf(reportMessages, PausedBotMessage) < Array.LastIndexOf(reportMessages, ListeningBotMessage));
        session.EmitLevel(-28, -14);
        session.EmitPartial("bot open chrome");

        var command = await scope.Recorder.First.WaitAsync(Wait);
        Assert.Equal("open chrome", command);
        var log = scope.Log;
        Assert.Contains("WAKE_MATCH: source=partial; fuzzy=no; leadin=no; family=no; recovered=no", log);
        Assert.Contains("; sensitivity=strict", log);
        Assert.Equal(1, log.Split("WAKE_SUPPRESSED: reason=speaker-audio", StringSplitOptions.None).Length - 1);
        Assert.Equal(1, log.Split("SPEAKER_GUARD: state=active", StringSplitOptions.None).Length - 1);
        Assert.DoesNotContain("bot open chrome", log); // metadata only, never transcript text
    }

    [Fact]
    public async Task RunAsync_LegacyHex_SpeakerGuard_SuppressesWakeWhilePeakHigh()
    {
        await using var scope = new RunnerScope();
        double? peak = 0.4;
        var session = scope.Client.Enqueue("");
        scope.Start(
            Options(wake: "bot", silenceSeconds: 0.25, resetSeconds: 0.25) with
            {
                WakeSensitivity = HandsFreeSettings.WakeSensitivityStrict,
                IgnoreSpeakerAudio = true,
            },
            legacyHex: true,
            speakerPeak: () => peak);

        await WaitForLogAsync(scope, "SPEAKER_GUARD: state=active; peak=0.4; action=suppress-wake; sensitivity=strict");
        session.EmitPartial("bot open calculator");
        await Task.Delay(450);

        // Legacy Hex hands-free uses the same runner guard: the partial never reaches the policy, so there is no
        // wake, no discard/cancel and no command while speaker audio is audible.
        Assert.Empty(scope.Recorder.Commands);
        Assert.DoesNotContain("WAKE_MATCH", scope.Log);
        Assert.DoesNotContain("HANDSFREE_DISCARDED", scope.Log);
        Assert.DoesNotContain("HANDSFREE_BASE_FINAL", scope.Log);
    }

    [Fact]
    public async Task RunAsync_SpeakerGuard_DoesNotSuppressAnAwakeCommand()
    {
        await using var scope = new RunnerScope();
        double? peak = 0.0;
        var session = scope.Client.Enqueue("");
        scope.Start(
            Options(wake: "bot", silenceSeconds: 1.0, resetSeconds: 0.25) with
            {
                WakeSensitivity = HandsFreeSettings.WakeSensitivityStrict,
                IgnoreSpeakerAudio = true,
            },
            legacyHex: false,
            speakerPeak: () => peak);

        await Task.Delay(150); // let the initial polls settle while quiet
        session.EmitPartial("bot open chrome");
        await WaitForLogAsync(scope, "WAKE_MATCH: source=partial");
        await Task.Delay(150); // let the Recording/Hearing report from the awake caption land

        // 0.49: awake-keep only applies when the caption is already non-empty (a command is being spoken).
        Assert.Contains(scope.Reports, r => r.State == AssistantState.Recording && r.Message == "Hearing: open chrome");

        // Speaker audio becomes audible only after the command is already awake: the command must still complete.
        peak = 0.4;
        await WaitForLogAsync(scope, "SPEAKER_GUARD: state=active; peak=0.4; action=awake-keep");
        session.EmitPartial("bot open chrome now");

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open chrome now", command);
        Assert.DoesNotContain("WAKE_SUPPRESSED", scope.Log);
        Assert.Contains("action=awake-keep", scope.Log);
        Assert.DoesNotContain(scope.Reports, r => r.Message == PausedBotMessage);
    }

    [Fact]
    public async Task RunAsync_SpeakerGuard_Unavailable_LogsOnce_AndFallsBackToStrictMatching()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("open chrome");
        scope.Start(
            Options(wake: "bot", silenceSeconds: 0.25, resetSeconds: 0.25) with
            {
                WakeSensitivity = HandsFreeSettings.WakeSensitivityStrict,
                IgnoreSpeakerAudio = true,
            },
            legacyHex: false,
            speakerPeak: () => null);
        await WaitForLogAsync(scope, "SPEAKER_GUARD: unavailable");
        session.EmitPartial("bot open chrome");

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open chrome", command);
        var log = scope.Log;
        Assert.Equal(1, log.Split("SPEAKER_GUARD: unavailable; reason=no-meter; action=listen-without-guard", StringSplitOptions.None).Length - 1);
        Assert.DoesNotContain("WAKE_SUPPRESSED", log);
        Assert.Contains("WAKE_MATCH: source=partial; fuzzy=no; leadin=no", log);
        Assert.Contains("; sensitivity=strict", log);
    }

    [Fact]
    public async Task RunAsync_SpeakerGuardDisabled_DoesNotReadTheMeter_AndWakeStillWorks()
    {
        await using var scope = new RunnerScope();
        var calls = 0;
        Func<double?> provider = () => { Interlocked.Increment(ref calls); return 0.4; };
        var session = scope.Client.Enqueue("open chrome");
        session.EmitPartial("bot open chrome");
        scope.Start(
            Options(wake: "bot", silenceSeconds: 0.25, resetSeconds: 0.25) with
            {
                WakeSensitivity = HandsFreeSettings.WakeSensitivityStrict,
                IgnoreSpeakerAudio = false,
            },
            legacyHex: false,
            speakerPeak: provider);

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open chrome", command);
        Assert.Equal(0, Volatile.Read(ref calls));
        Assert.DoesNotContain("SPEAKER_GUARD", scope.Log);
        Assert.DoesNotContain("WAKE_SUPPRESSED", scope.Log);
    }

    // ------------------------------------------------------------------ 0.49 speaker-guard hardening (F1 onset race, awake-empty, paused status, meter grace)

    [Fact]
    public async Task RunAsync_SpeakerGuard_SingleAudibleSample_SuppressesUntilHoldClears()
    {
        await using var scope = new RunnerScope();
        var calls = 0;
        // One audible sample only (0.49: any above-threshold sample opens the gate immediately, no 100 ms attack).
        Func<double?> provider = () => Interlocked.Increment(ref calls) == 1 ? 0.4 : 0d;
        var session = scope.Client.Enqueue("open chrome");
        session.EmitPartial("bot open chrome");
        scope.Start(GuardOptions(), legacyHex: false, speakerPeak: provider);

        await WaitForLogAsync(scope, "SPEAKER_GUARD: state=active; peak=0.4; action=suppress-wake; sensitivity=strict");
        await Task.Delay(200);
        Assert.Empty(scope.Recorder.Commands);
        Assert.DoesNotContain("WAKE_MATCH", scope.Log);
        Assert.Contains(scope.Reports, r => r.State == AssistantState.Listening && r.Message == PausedBotMessage);

        // The one-sample burst holds the gate for 600 ms; after that normal wake matching resumes.
        await WaitForLogAsync(scope, "SPEAKER_GUARD: state=clear; peak=0; action=resume-wake");
        session.EmitPartial("bot open chrome");
        Assert.Equal("open chrome", await scope.Recorder.First.WaitAsync(Wait));
        Assert.Contains("WAKE_MATCH: source=partial; fuzzy=no; leadin=no", scope.Log);
        Assert.Equal(1, scope.Log.Split("SPEAKER_GUARD: state=active", StringSplitOptions.None).Length - 1);
    }

    [Fact]
    public async Task RunAsync_SpeakerGuard_AudioOnsetAtWakeMoment_SuppressesBeforeWaking()
    {
        await using var scope = new RunnerScope();
        var calls = 0;
        var high = 1;
        // 0.49 F1 deterministic onset race: session-start refresh and the loop-top poll read quiet (calls 1-2); the
        // peak is audible exactly when the forced poll before the passive partial runs (call 3+). The gate opens
        // immediately, so OnPartial must never wake from this speaker-audio partial.
        Func<double?> provider = () =>
        {
            var c = Interlocked.Increment(ref calls);
            return c <= 2 ? 0d : (Volatile.Read(ref high) != 0 ? 0.4 : 0d);
        };
        var session = scope.Client.Enqueue("open chrome");
        session.EmitPartial("bot open chrome"); // queued before start: the first handled partial is the wake candidate
        scope.Start(GuardOptions(), legacyHex: false, speakerPeak: provider);

        await WaitForLogAsync(scope, "SPEAKER_GUARD: state=active; peak=0.4; action=suppress-wake; sensitivity=strict");
        await Task.Delay(200);
        Assert.Empty(scope.Recorder.Commands);
        Assert.DoesNotContain("WAKE_MATCH", scope.Log);
        Assert.Contains(scope.Reports, r => r.Message == PausedBotMessage);

        Volatile.Write(ref high, 0);
        await WaitForLogAsync(scope, "SPEAKER_GUARD: state=clear");
        session.EmitPartial("bot open chrome");
        Assert.Equal("open chrome", await scope.Recorder.First.WaitAsync(Wait));
        Assert.Contains("WAKE_MATCH: source=partial; fuzzy=no; leadin=no", scope.Log);
    }

    [Fact]
    public async Task RunAsync_SpeakerGuard_MidListeningOnset_SuppressesAtOnce()
    {
        await using var scope = new RunnerScope();
        var high = 0;
        Func<double?> provider = () => Volatile.Read(ref high) != 0 ? 0.4 : 0d;
        var session = scope.Client.Enqueue("open chrome");
        scope.Start(GuardOptions(), legacyHex: false, speakerPeak: provider);
        await WaitForLogAsync(scope, "HANDSFREE_STARTED");
        await Task.Delay(150); // initial polls are quiet; the gate is inactive

        // Audio starts in the middle of passive listening and the wake partial arrives right away.
        Volatile.Write(ref high, 1);
        session.EmitPartial("bot open chrome");
        await WaitForLogAsync(scope, "SPEAKER_GUARD: state=active; peak=0.4; action=suppress-wake; sensitivity=strict");
        await Task.Delay(200);
        Assert.Empty(scope.Recorder.Commands);
        Assert.DoesNotContain("WAKE_MATCH", scope.Log);
        Assert.Contains(scope.Reports, r => r.Message == PausedBotMessage);

        Volatile.Write(ref high, 0);
        await WaitForLogAsync(scope, "SPEAKER_GUARD: state=clear");
        session.EmitPartial("bot open chrome");
        Assert.Equal("open chrome", await scope.Recorder.First.WaitAsync(Wait));
    }

    [Fact]
    public async Task RunAsync_SpeakerGuard_SuppressesAwakeWithEmptyCaption_AfterPartialWake()
    {
        await using var scope = new RunnerScope();
        var high = 0;
        Func<double?> provider = () => Volatile.Read(ref high) != 0 ? 0.4 : 0d;
        var session = scope.Client.Enqueue("open chrome");
        scope.Start(GuardOptions(), legacyHex: false, speakerPeak: provider);
        await WaitForLogAsync(scope, "HANDSFREE_STARTED");
        session.EmitPartial("bot");
        await WaitForLogAsync(scope, "WAKE_MATCH: source=partial");

        // Awake after the wake phrase, but no command text yet (empty caption): 0.49 must suppress/reset, not keep.
        Volatile.Write(ref high, 1);
        await WaitForLogAsync(scope, "SPEAKER_GUARD: state=active; peak=0.4; action=suppress-wake; sensitivity=strict");
        await WaitForLogAsync(scope, "WAKE_SUPPRESSED: reason=speaker-audio");
        Assert.DoesNotContain("action=awake-keep", scope.Log);

        // Speaker audio that would have become the command must be ignored while the gate is active.
        session.EmitPartial("open chrome");
        await Task.Delay(250);
        Assert.Empty(scope.Recorder.Commands);
        Assert.DoesNotContain("HANDSFREE_FINISHED", scope.Log);
        Assert.Contains(scope.Reports, r => r.State == AssistantState.Listening && r.Message == PausedBotMessage);

        Volatile.Write(ref high, 0);
        await WaitForLogAsync(scope, "SPEAKER_GUARD: state=clear");
        Assert.Contains(scope.Reports, r => r.State == AssistantState.Listening && r.Message == ListeningBotMessage);
        session.EmitPartial("bot open chrome");
        Assert.Equal("open chrome", await scope.Recorder.First.WaitAsync(Wait));
    }

    [Fact]
    public async Task RunAsync_SpeakerGuard_WakeOnlyPrimedNextSession_DoesNotStartAwakeDuringAudio()
    {
        await using var scope = new RunnerScope();
        var high = 0;
        Func<double?> provider = () => Volatile.Read(ref high) != 0 ? 0.4 : 0d;
        var wakeOnly = scope.Client.Enqueue("bot"); // base-final wake-only -> would prime the next session awake
        var second = scope.Client.Enqueue("open chrome");
        // Audio becomes audible right before the next session starts (0.49: never prime WakeWithoutText awake when gated).
        scope.Client.BeforeStartAsync = index => { if (index == 1) Volatile.Write(ref high, 1); return Task.CompletedTask; };
        scope.Start(GuardOptions(), legacyHex: false, speakerPeak: provider);
        wakeOnly.EmitLevel(-20, -10);

        await WaitForLogAsync(scope, "HANDSFREE_FINISHED: reason=base-final; wake=yes; result=empty");
        await WaitForLogAsync(scope, "HANDSFREE_PRIMED_AWAKE_SUPPRESSED: reason=speaker-audio");
        Assert.DoesNotContain(scope.Reports, r => r.State == AssistantState.Recording && r.Message == "Listening...");
        Assert.Contains(scope.Reports, r => r.State == AssistantState.Listening && r.Message == PausedBotMessage);
        Assert.Contains("SPEAKER_GUARD: state=active; peak=0.4; action=suppress-wake; sensitivity=strict", scope.Log);
        Assert.Contains("WAKE_SUPPRESSED: reason=speaker-audio", scope.Log);

        second.EmitPartial("bot open chrome");
        await Task.Delay(250);
        Assert.Empty(scope.Recorder.Commands);
        Assert.DoesNotContain("WAKE_MATCH: source=partial", scope.Log);
        Assert.DoesNotContain("action=awake-keep", scope.Log);

        Volatile.Write(ref high, 0);
        await WaitForLogAsync(scope, "SPEAKER_GUARD: state=clear");
        Assert.Contains(scope.Reports, r => r.State == AssistantState.Listening && r.Message == ListeningBotMessage);
        second.EmitPartial("bot open chrome");
        Assert.Equal("open chrome", await scope.Recorder.First.WaitAsync(Wait));
        Assert.Contains("WAKE_MATCH: source=partial; fuzzy=no; leadin=no", scope.Log);
    }

    [Fact]
    public async Task RunAsync_SpeakerGuard_TransientMeterNull_KeepsSuppressionThroughGrace()
    {
        await using var scope = new RunnerScope();
        var meterNull = 0;
        var high = 1;
        Func<double?> provider = () => Volatile.Read(ref meterNull) != 0 ? null : (Volatile.Read(ref high) != 0 ? 0.4 : 0d);
        var session = scope.Client.Enqueue("open chrome");
        session.EmitPartial("bot open chrome");
        scope.Start(GuardOptions(), legacyHex: false, speakerPeak: provider);
        await WaitForLogAsync(scope, "SPEAKER_GUARD: state=active; peak=0.4; action=suppress-wake; sensitivity=strict");

        // A transient null reading (COM hiccup / device switch) must not fail open: suppression stays through grace.
        Volatile.Write(ref meterNull, 1);
        session.EmitPartial("bot open chrome");
        await Task.Delay(250);
        Assert.Empty(scope.Recorder.Commands);
        Assert.DoesNotContain("WAKE_MATCH", scope.Log);
        Assert.DoesNotContain("SPEAKER_GUARD: unavailable", scope.Log);

        Volatile.Write(ref meterNull, 0);
        Volatile.Write(ref high, 0);
        await WaitForLogAsync(scope, "SPEAKER_GUARD: state=clear");
        session.EmitPartial("bot open chrome");
        Assert.Equal("open chrome", await scope.Recorder.First.WaitAsync(Wait));
        Assert.DoesNotContain("SPEAKER_GUARD: unavailable", scope.Log);
    }

    [Fact]
    public async Task RunAsync_SpeakerGuard_MeterLostWhileAudible_HoldsThroughGraceThenFallsBack()
    {
        await using var scope = new RunnerScope();
        var meterNull = 0;
        Func<double?> provider = () => Volatile.Read(ref meterNull) != 0 ? null : 0.4;
        var session = scope.Client.Enqueue("open chrome");
        scope.Start(GuardOptions(), legacyHex: false, speakerPeak: provider);
        await WaitForLogAsync(scope, "SPEAKER_GUARD: state=active; peak=0.4; action=suppress-wake; sensitivity=strict");

        Volatile.Write(ref meterNull, 1); // meter stays unavailable from now on
        await Task.Delay(150);
        session.EmitPartial("bot open chrome");
        await Task.Delay(300);
        Assert.Empty(scope.Recorder.Commands);
        Assert.DoesNotContain("WAKE_MATCH", scope.Log);

        // After the ~1 s retry grace the guard logs unavailable once, clears, restores the Listening message and
        // strict wake matching continues without the meter.
        await WaitForLogAsync(scope, "SPEAKER_GUARD: unavailable; reason=no-meter; action=listen-without-guard");
        await WaitForLogAsync(scope, "SPEAKER_GUARD: state=clear; peak=n/a; action=resume-wake");
        Assert.Contains(scope.Reports, r => r.State == AssistantState.Listening && r.Message == PausedBotMessage);
        Assert.Contains(scope.Reports, r => r.State == AssistantState.Listening && r.Message == ListeningBotMessage);
        session.EmitPartial("bot open chrome");
        Assert.Equal("open chrome", await scope.Recorder.First.WaitAsync(Wait));
        Assert.Contains("WAKE_MATCH: source=partial; fuzzy=no; leadin=no", scope.Log);
        Assert.Equal(1, scope.Log.Split("SPEAKER_GUARD: unavailable; reason=no-meter; action=listen-without-guard", StringSplitOptions.None).Length - 1);
    }

    // ------------------------------------------------------------------ fakes and helpers

    private sealed class DataRoot : IDisposable
    {
        private readonly string? _previous;

        public DataRoot()
        {
            Root = Path.Combine(Path.GetTempPath(), "hexvoice-handsfree-" + Guid.NewGuid().ToString("N"));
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
                if (!File.Exists(path)) return string.Empty;
                try
                {
                    // AppLog appends with FileShare.Read; a plain File.ReadAllText would hold the file without write
                    // sharing and make AppLog silently drop a line that races with this poll. Share ReadWrite so
                    // WaitForLogAsync never causes a dropped log line.
                    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var reader = new StreamReader(stream);
                    return reader.ReadToEnd();
                }
                catch (IOException)
                {
                    return string.Empty;
                }
            }
        }

        public void Dispose()
        {
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", _previous);
            try { Directory.Delete(Root, recursive: true); } catch { }
        }
    }

    private sealed class Recorder
    {
        private readonly object _gate = new();
        private readonly List<string> _commands = new();
        private readonly TaskCompletionSource<string> _first = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<string> First => _first.Task;

        public string[] Commands
        {
            get { lock (_gate) return _commands.ToArray(); }
        }

        public void Add(string command)
        {
            lock (_gate) _commands.Add(command);
            _first.TrySetResult(command);
        }
    }

    private sealed class FakeDictationSession : IHexDictationSession
    {
        private readonly Channel<HexDictationEvent> _events = Channel.CreateUnbounded<HexDictationEvent>();
        private readonly TaskCompletionSource _cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public FakeDictationSession(long id, string finishTranscript)
        {
            Id = id;
            FinishTranscript = finishTranscript;
        }

        public long Id { get; }

        public string FinishTranscript { get; set; }

        public ChannelReader<HexDictationEvent> Events => _events.Reader;

        public int FinishCount;
        public int CancelCount;

        public Task Cancelled => _cancelled.Task;

        public Task Finished => _finished.Task;

    public void EmitPartial(string stable, string tentative = "") =>
        _events.Writer.TryWrite(new HexPartialEvent(stable, tentative));

    public void EmitLevel(double rmsDb, double peakDb) =>
        _events.Writer.TryWrite(new HexLevelEvent(rmsDb, peakDb));

        public Task<string> FinishAsync(CancellationToken ct)
        {
            Interlocked.Increment(ref FinishCount);
            _finished.TrySetResult();
            _events.Writer.TryComplete();
            return Task.FromResult(FinishTranscript);
        }

        public Task CancelAsync(CancellationToken ct)
        {
            Interlocked.Increment(ref CancelCount);
            _cancelled.TrySetResult();
            _events.Writer.TryComplete();
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            _events.Writer.TryComplete();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeDictationClient : IHexDictationClient
    {
        private readonly Queue<FakeDictationSession> _sessions = new();

        public List<FakeDictationSession> Created { get; } = new();

        private int _startCalls;

        /// <summary>0.49 test hook: called (awaited) before each scripted session is handed to the runner.</summary>
        public Func<int, Task>? BeforeStartAsync { get; set; }

        public FakeDictationSession Enqueue(string finishTranscript)
        {
            var session = new FakeDictationSession(Created.Count + 1, finishTranscript);
            _sessions.Enqueue(session);
            Created.Add(session);
            return session;
        }

        public Task<HexApiCapabilities> GetCapabilitiesAsync(CancellationToken ct) =>
            Task.FromResult(new HexApiCapabilities(ServiceCapture: true, DictationPartials: true, Streams: false, Control: false));

        public async Task<IHexDictationSession> StartDictationAsync(string source, CancellationToken ct)
        {
            var startIndex = Interlocked.Increment(ref _startCalls) - 1;
            if (BeforeStartAsync is not null) await BeforeStartAsync(startIndex).ConfigureAwait(false);
            if (_sessions.Count > 0) return _sessions.Dequeue();

            // No more scripted sessions: idle until the test cancels the run, like a user stopping the assistant.
            var idle = new TaskCompletionSource<IHexDictationSession>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = ct.Register(() => idle.TrySetCanceled(ct));
            return await idle.Task.ConfigureAwait(false);
        }
    }

    private sealed class RunnerScope : IAsyncDisposable
    {
        private readonly List<(AssistantState State, string Message)> _reports = new();
        private readonly List<HandsFreeWakeDiagnostic> _diagnostics = new();
        private readonly List<string> _notifications = new();
        private CancellationTokenSource? _cts;
        private Task<HandsFreeRunOutcome> _runTask = Task.FromResult(HandsFreeRunOutcome.Completed);

        public DataRoot Root { get; } = new();

        public FakeDictationClient Client { get; } = new();

        public Recorder Recorder { get; } = new();

        public string Log => Root.LogText;

        /// <summary>The runner task, so a test can await (and assert) the run outcome.</summary>
        public Task<HandsFreeRunOutcome> RunTask => _runTask;

        public (AssistantState State, string Message)[] Reports
        {
            get { lock (_reports) return _reports.ToArray(); }
        }

        public HandsFreeWakeDiagnostic[] Diagnostics
        {
            get { lock (_diagnostics) return _diagnostics.ToArray(); }
        }

        public string[] Notifications
        {
            get { lock (_notifications) return _notifications.ToArray(); }
        }

        public void Start(HandsFreeOptions options, bool legacyHex = true, Func<double?>? speakerPeak = null,
            bool allowLocalFallbackOnNoPartials = false)
        {
            _cts = new CancellationTokenSource();
            var runner = new HandsFreeRunner(
                options,
                Client,
                (state, message) => { lock (_reports) _reports.Add((state, message)); },
                (command, _) => { Recorder.Add(command); return Task.CompletedTask; },
                notification => { lock (_notifications) _notifications.Add(notification); },
                wakeDiagnostic: diagnostic => { lock (_diagnostics) _diagnostics.Add(diagnostic); },
                legacyHex: legacyHex,
                speakerPeak: speakerPeak,
                allowLocalFallbackOnNoPartials: allowLocalFallbackOnNoPartials);
            _runTask = runner.RunAsync(_cts.Token);
        }

        public async ValueTask DisposeAsync()
        {
            try { _cts?.Cancel(); } catch (ObjectDisposedException) { }
            try { await _runTask.WaitAsync(Wait).ConfigureAwait(false); } catch (TimeoutException) { }
            _cts?.Dispose();
            Root.Dispose();
        }
    }

    private static async Task WaitForLogAsync(RunnerScope scope, string expected)
    {
        var deadline = DateTime.UtcNow + Wait;
        while (DateTime.UtcNow < deadline)
        {
            if (scope.Log.Contains(expected, StringComparison.Ordinal)) return;
            await Task.Delay(25);
        }

        Assert.Fail("Timed out waiting for activity log text: " + expected + "\n--- activity.log ---\n" + scope.Log);
    }

    // ------------------------------------------------------------------ wake/final salvage

    [Fact]
    public async Task RunAsync_AwakeFromPartials_WakeLessFinal_ExecutesFinalTranscript()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("open example app");
        session.EmitPartial("hey pc open example app");
        scope.Start(Options());

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open example app", command);
        Assert.Equal(1, session.FinishCount);
        Assert.Equal(0, session.CancelCount);
        var log = scope.Log;
        Assert.Contains("HANDSFREE_STARTED", log);
        Assert.Contains("HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok", log);
        Assert.DoesNotContain("HANDSFREE_DISCARDED", log);
        // Privacy: neither the wake phrase nor the command/transcript text reaches activity.log.
        Assert.DoesNotContain("hey pc", log);
        Assert.DoesNotContain("example app", log);
        Assert.DoesNotContain("open example", log);
        Assert.Contains(scope.Reports, r => r.State == AssistantState.Processing && r.Message == "Command: open example app");
    }

    [Fact]
    public async Task RunAsync_TolerantPcWakeSpelling_ThenWakeLessFinal_ExecutesCommand()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("open example app");
        session.EmitPartial("hey p");
        session.EmitPartial("Hey, P.C. open example app");
        scope.Start(Options());

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open example app", command);
        Assert.Equal(1, session.FinishCount);
        Assert.Contains("HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok", scope.Log);
        Assert.DoesNotContain("example app", scope.Log);
    }

    [Fact]
    public async Task RunAsync_EmptyFinal_FallsBackToLastAwakeCaption()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("   ");
        session.EmitPartial("hey pc open example app");
        scope.Start(Options());

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open example app", command);
        Assert.Contains("HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok", scope.Log);
        Assert.DoesNotContain("example app", scope.Log);
    }

    [Fact]
    public async Task RunAsync_WakeOnlyPartials_CommandOnlyInFinal_ExecutesFinalCommand()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("open example app");
        session.EmitPartial("hey pc");
        scope.Start(Options());

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open example app", command);
        Assert.Contains("HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok", scope.Log);
    }

    [Fact]
    public async Task RunAsync_AmbientWithoutWake_IsCancelledAndNeverExecutesFinalTranscript()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("hey pc open example app");
        session.EmitPartial("hello there open example app");
        // 0.45: a snapshot that STARTS with the wake recovers from the mismatch; this one still leads with
        // the ambient prefix, so it stays rejected and is cancelled at the reset grace.
        session.EmitPartial("hello there open example app again");
        scope.Start(Options());

        await session.Cancelled.WaitAsync(Wait);
        await Task.Delay(150);

        Assert.Equal(0, session.FinishCount);
        Assert.Equal(1, session.CancelCount);
        Assert.Empty(scope.Recorder.Commands);
        var log = scope.Log;
        Assert.Contains("HANDSFREE_DISCARDED: reason=no-wake", log);
        Assert.DoesNotContain("HANDSFREE_FINISHED", log);
        Assert.DoesNotContain("example app", log);
        Assert.DoesNotContain("hello there", log);
    }

    // ------------------------------------------------------------------ wake diagnostics (privacy-safe)

    [Fact]
    public async Task RunAsync_NoWakeNearMiss_EmitsPrivacySafeDiagnostic_WithTimestampOnly()
    {
        await using var scope = new RunnerScope();
        // "hey there ..." starts with the wake word "hey" but does not match "hey pc": a plausible wake attempt.
        var session = scope.Client.Enqueue("hey there open example app");
        session.EmitPartial("hey there open example app");
        scope.Start(Options());

        await session.Cancelled.WaitAsync(Wait);
        await Task.Delay(200);

        var diagnostic = Assert.Single(scope.Diagnostics);
        Assert.Equal(HandsFreeWakeDiagnosticKind.NoWake, diagnostic.Kind);
        Assert.Equal("hey pc", diagnostic.WakePhrase);
        Assert.Equal(
            "Heard speech, but it did not start with the wake phrase \"hey pc\". Say it first, then your command. (" +
            diagnostic.AtLocal.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + ")",
            diagnostic.Message);
        Assert.Matches(@"^Heard speech, but it did not start with the wake phrase .* \(\d{2}:\d{2}:\d{2}\)$", diagnostic.Message);
        // Privacy: the pre-wake transcript is never part of the diagnostic or the activity log.
        Assert.DoesNotContain("hey there", diagnostic.Message);
        Assert.DoesNotContain("example app", diagnostic.Message);
        Assert.DoesNotContain("hey there", scope.Log);
        Assert.DoesNotContain("example app", scope.Log);
        Assert.Contains("HANDSFREE_DISCARDED: reason=no-wake", scope.Log);
    }

    [Fact]
    public async Task RunAsync_AmbientNoWake_EmitsNoDiagnostic_AndOnlyLogsTheDiscard()
    {
        await using var scope = new RunnerScope();
        // Unrelated ambient speech: discarded and logged as usual, but it must not surface a UI diagnostic.
        var session = scope.Client.Enqueue("hello there open example app");
        session.EmitPartial("hello there open example app");
        scope.Start(Options());

        await session.Cancelled.WaitAsync(Wait);
        await Task.Delay(300);

        Assert.Empty(scope.Diagnostics);
        Assert.Contains("HANDSFREE_DISCARDED: reason=no-wake", scope.Log);
        // Metadata only: the pre-wake transcript is never written to the activity log.
        Assert.DoesNotContain("hello there", scope.Log);
        Assert.DoesNotContain("example app", scope.Log);
        Assert.Empty(scope.Recorder.Commands);
        Assert.Equal(1, session.CancelCount);
    }

    [Fact]
    public async Task RunAsync_ShortWakeWordNearMiss_EmitsNoWakeDiagnostic_WithNoTranscript()
    {
        await using var scope = new RunnerScope();
        // Wake phrase "rev": "ref ..." is now a one-edit wake variant (fuzzy wake), so use a near miss that
        // still does not match: "revelation" just starts with the wake word but is not within tolerance.
        var session = scope.Client.Enqueue("revelation open spotify");
        session.EmitPartial("revelation open spotify");
        scope.Start(Options(wake: "rev"));

        await session.Cancelled.WaitAsync(Wait);
        await Task.Delay(200);

        var diagnostic = Assert.Single(scope.Diagnostics);
        Assert.Equal(HandsFreeWakeDiagnosticKind.NoWake, diagnostic.Kind);
        Assert.Equal("rev", diagnostic.WakePhrase);
        Assert.Contains("did not start with the wake phrase \"rev\"", diagnostic.Message);
        Assert.Matches(@"\(\d{2}:\d{2}:\d{2}\)$", diagnostic.Message);
        Assert.DoesNotContain("revelation", diagnostic.Message);
        Assert.DoesNotContain("spotify", diagnostic.Message);
        Assert.DoesNotContain("revelation open spotify", scope.Log);
        Assert.DoesNotContain("spotify", scope.Log);
        Assert.Contains("HANDSFREE_DISCARDED: reason=no-wake; detail=mismatch", scope.Log);
    }

    [Fact]
    public async Task RunAsync_NoWakeThenWake_SurfacesBothDiagnosticsInOrder_AndNeverLeaksPreWakeText()
    {
        await using var scope = new RunnerScope();
        var first = scope.Client.Enqueue("hey there");
        first.EmitPartial("hey there");
        var second = scope.Client.Enqueue("open example app");
        second.EmitPartial("hey pc open example app");
        scope.Start(Options());

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open example app", command);
        var diagnostics = scope.Diagnostics;
        Assert.Collection(diagnostics,
            d => Assert.Equal(HandsFreeWakeDiagnosticKind.NoWake, d.Kind),
            d => Assert.Equal(HandsFreeWakeDiagnosticKind.WakeHeard, d.Kind));
        Assert.StartsWith("Wake phrase heard at ", diagnostics[1].Message);
        Assert.Matches(@"^Wake phrase heard at \d{2}:\d{2}:\d{2}\.$", diagnostics[1].Message);
        var all = string.Join(" | ", diagnostics.Select(d => d.Message));
        Assert.DoesNotContain("hey there", all);
        Assert.DoesNotContain("example app", all);
        Assert.DoesNotContain("hey there", scope.Log);
        Assert.DoesNotContain("example app", scope.Log);
    }

    [Fact]
    public async Task RunAsync_WakeHeard_EmitsPositiveDiagnosticThatCarriesNoTranscript()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("open example app");
        session.EmitPartial("hey pc open example app");
        scope.Start(Options());

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open example app", command);
        var diagnostic = Assert.Single(scope.Diagnostics);
        Assert.Equal(HandsFreeWakeDiagnosticKind.WakeHeard, diagnostic.Kind);
        Assert.Matches(@"^Wake phrase heard at \d{2}:\d{2}:\d{2}\.$", diagnostic.Message);
        Assert.DoesNotContain("example app", diagnostic.Message);
    }

    [Fact]
    public async Task RunAsync_StopPhrasePartial_WakeLessFinal_RespectsStopAndExecutesPreStopCommand()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("open example app stop listening");
        session.EmitPartial("Hey, P.C. open example app stop listening");
        scope.Start(Options());

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open example app", command);
        Assert.Contains("HANDSFREE_FINISHED: reason=stop-phrase; wake=yes; result=ok", scope.Log);
        Assert.DoesNotContain("stop listening", scope.Log);
    }

    [Fact]
    public async Task RunAsync_MaxDuration_EmptyFinal_FallsBackToCaption()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("");
        session.EmitPartial("hey pc open example app");
        scope.Start(Options(silenceSeconds: 5, maxSeconds: 0.3));

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open example app", command);
        Assert.Contains("HANDSFREE_FINISHED: reason=max-duration; wake=yes; result=ok", scope.Log);
    }

    [Fact]
    public async Task RunAsync_WakeOnlySessionAndFinal_LogsEmptyAndDoesNotExecute()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("hey pc");
        session.EmitPartial("hey pc");
        scope.Start(Options());

        await WaitForLogAsync(scope, "HANDSFREE_FINISHED: reason=silence; wake=yes; result=empty");
        await Task.Delay(150);

        Assert.Equal(1, session.FinishCount);
        Assert.Empty(scope.Recorder.Commands);
        Assert.DoesNotContain("HANDSFREE_DISCARDED", scope.Log);
    }

    [Fact]
    public async Task RunAsync_FinalWithWake_IsPreferredOverLiveCaption()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("Hey, P.C. open example app now");
        session.EmitPartial("hey pc open example app");
        scope.Start(Options());

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open example app now", command);
        Assert.Contains("HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok", scope.Log);
    }

    [Fact]
    public async Task RunAsync_AfterExecutedCommand_NextAmbientSessionIsStillDiscarded()
    {
        await using var scope = new RunnerScope();
        var first = scope.Client.Enqueue("open example app");
        first.EmitPartial("hey pc open example app");
        var second = scope.Client.Enqueue("hey pc open example app");
        second.EmitPartial("hello there");
        scope.Start(Options());

        var command = await scope.Recorder.First.WaitAsync(Wait);
        Assert.Equal("open example app", command);

        await second.Cancelled.WaitAsync(Wait);
        await Task.Delay(150);

        Assert.Equal(1, first.FinishCount);
        Assert.Equal(0, second.FinishCount);
        Assert.Equal(1, second.CancelCount);
        Assert.Single(scope.Recorder.Commands);
        Assert.Contains("HANDSFREE_DISCARDED: reason=no-wake", scope.Log);
        Assert.DoesNotContain("hello there", scope.Log);
    }

    // ------------------------------------------------------------------ local hands-free: base-final fallback & wake metadata

    [Fact]
    public async Task RunAsync_Local_FuzzyWakeFromLivePartial_ExecutesAndLogsMatchMetadata()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("open example app");
        session.EmitPartial("Red open example app");
        scope.Start(Options(wake: "rev"), legacyHex: false);

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open example app", command);
        Assert.Equal(1, session.FinishCount);
        Assert.Contains("HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok", scope.Log);
        Assert.Contains("WAKE_MATCH: source=partial; fuzzy=yes; leadin=no", scope.Log);
        Assert.DoesNotContain("HANDSFREE_BASE_FINAL", scope.Log);
        Assert.DoesNotContain("HANDSFREE_DISCARDED", scope.Log);
        Assert.Equal(HandsFreeWakeDiagnosticKind.WakeHeard, Assert.Single(scope.Diagnostics).Kind);
        // A real wake-triggered command still gets the normal "Transcribing..." bubble while the final runs.
        Assert.Contains(scope.Reports, r => r.State == AssistantState.Transcribing && r.Message == "Transcribing...");
    }

    [Fact]
    public async Task RunAsync_Local_LeadInWakeFromLivePartial_ExecutesAndLogsMatchMetadata()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("open example app");
        session.EmitPartial("Hey rev open example app");
        scope.Start(Options(wake: "rev"), legacyHex: false);

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open example app", command);
        Assert.Contains("WAKE_MATCH: source=partial; fuzzy=no; leadin=yes", scope.Log);
        Assert.Contains("HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok", scope.Log);
        Assert.DoesNotContain("HANDSFREE_BASE_FINAL", scope.Log);
    }

    [Fact]
    public async Task RunAsync_Local_BaseFinalRescuesWakeMissedByTiny()
    {
        await using var scope = new RunnerScope();
        // tiny partial heard only the command; the base final contains the fuzzy wake.
        var session = scope.Client.Enqueue("Red, open example app");
        session.EmitPartial("open example app");
        scope.Start(Options(wake: "rev"), legacyHex: false);

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open example app", command);
        Assert.Equal(1, session.FinishCount);
        Assert.Equal(0, session.CancelCount);
        var log = scope.Log;
        Assert.Contains("HANDSFREE_BASE_FINAL: partials=seen", log);
        Assert.Contains("WAKE_MATCH: source=base-final; fuzzy=yes; leadin=no", log);
        Assert.Contains("HANDSFREE_FINISHED: reason=base-final; wake=yes; result=ok", log);
        Assert.DoesNotContain("HANDSFREE_DISCARDED", log);
        Assert.Equal(HandsFreeWakeDiagnosticKind.WakeHeard, Assert.Single(scope.Diagnostics).Kind);
        // 0.57.1: the passive base-final check must stay visually silent; only the matched wake starts the bubble.
        Assert.DoesNotContain(scope.Reports, r => r.State == AssistantState.Transcribing || r.Message == "Transcribing...");
        Assert.Contains(scope.Reports, r => r.State == AssistantState.Processing);
        // Privacy: the pre-wake and final transcript text never reaches the activity log.
        Assert.DoesNotContain("Red, open", log);
        Assert.DoesNotContain("example app", log);
    }

    [Fact]
    public async Task RunAsync_Local_BaseFinalLeadInWake_ExecutesCommand()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("Hey Rev, open example app");
        session.EmitPartial("open example app");
        scope.Start(Options(wake: "rev"), legacyHex: false);

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open example app", command);
        Assert.Contains("WAKE_MATCH: source=base-final; fuzzy=no; leadin=yes", scope.Log);
        Assert.Contains("HANDSFREE_FINISHED: reason=base-final; wake=yes; result=ok", scope.Log);
        Assert.DoesNotContain("example app", scope.Log);
    }

    [Fact]
    public async Task RunAsync_Local_BaseFinalNoWake_DiscardsWithBaseNoWakeDetail()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("hello there open example app");
        session.EmitPartial("hello there open example app");
        scope.Start(Options(wake: "rev"), legacyHex: false);

        await session.Finished.WaitAsync(Wait);
        await Task.Delay(200);

        Assert.Equal(1, session.FinishCount);
        Assert.Equal(0, session.CancelCount);
        Assert.Empty(scope.Recorder.Commands);
        var log = scope.Log;
        Assert.Contains("HANDSFREE_BASE_FINAL: partials=seen", log);
        Assert.Contains("HANDSFREE_DISCARDED: reason=no-wake; detail=base-no-wake", log);
        Assert.DoesNotContain("HANDSFREE_FINISHED", log);
        Assert.Empty(scope.Diagnostics); // unrelated ambient speech stays log-only
        Assert.DoesNotContain("hello there", log);
        Assert.DoesNotContain("example app", log);
        // 0.57.1 regression: unrelated speech checked by the passive base final must not flash any
        // Recording/Transcribing/Processing bubble state — waiting for the wake phrase stays completely quiet.
        Assert.DoesNotContain(scope.Reports, r => r.State is AssistantState.Recording or AssistantState.Transcribing or AssistantState.Processing);
        Assert.DoesNotContain(scope.Reports, r => r.Message.Contains("Transcribing", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RunAsync_Local_BaseFinalNearMiss_DiscardsAndSurfacesNoWakeDiagnostic()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("revelation open spotify");
        session.EmitPartial("revelation open spotify");
        scope.Start(Options(wake: "rev"), legacyHex: false);

        await session.Finished.WaitAsync(Wait);
        await Task.Delay(200);

        Assert.Equal(1, session.FinishCount);
        Assert.Empty(scope.Recorder.Commands);
        var diagnostic = Assert.Single(scope.Diagnostics);
        Assert.Equal(HandsFreeWakeDiagnosticKind.NoWake, diagnostic.Kind);
        Assert.DoesNotContain("revelation", diagnostic.Message);
        Assert.DoesNotContain("spotify", diagnostic.Message);
        Assert.Contains("HANDSFREE_DISCARDED: reason=no-wake; detail=base-no-wake", scope.Log);
        Assert.DoesNotContain("revelation", scope.Log);
        Assert.DoesNotContain("spotify", scope.Log);
    }

    [Fact]
    public async Task RunAsync_Local_VoiceLevelsOnly_BaseFinalStillSalvagesWake()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("Rev open example app");
        session.EmitLevel(-22, -8);
        scope.Start(Options(wake: "rev"), legacyHex: false);

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open example app", command);
        Assert.Contains("HANDSFREE_BASE_FINAL: partials=none", scope.Log);
        Assert.Contains("HANDSFREE_FINISHED: reason=base-final; wake=yes; result=ok", scope.Log);
        Assert.DoesNotContain("example app", scope.Log);
    }

    [Fact]
    public async Task RunAsync_Local_BaseFinalWakeOnly_NextSessionStartsAwakeForTheCommand()
    {
        await using var scope = new RunnerScope();
        var first = scope.Client.Enqueue("Rev.");
        first.EmitPartial("hello there");
        var second = scope.Client.Enqueue("open example app");
        second.EmitPartial("open example app");
        scope.Start(Options(wake: "rev", resetSeconds: 0.5), legacyHex: false);

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open example app", command);
        Assert.Equal(1, first.FinishCount);
        Assert.Equal(1, second.FinishCount);
        var log = scope.Log;
        Assert.Contains("HANDSFREE_FINISHED: reason=base-final; wake=yes; result=empty", log);
        Assert.Contains("HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok", log);
        Assert.DoesNotContain("HANDSFREE_DISCARDED", log);
        Assert.Equal(HandsFreeWakeDiagnosticKind.WakeHeard, Assert.Single(scope.Diagnostics).Kind);
        Assert.DoesNotContain("Rev.", log);
        Assert.DoesNotContain("example app", log);
        // The primed second session reports the awake "Listening..." state, not passive wake-idle.
        Assert.Contains(scope.Reports, r => r.State == AssistantState.Recording && r.Message == "Listening...");
        // The base-final wake-only check itself must not show the Transcribing bubble before the next session is awake.
        var firstAwake = Array.FindIndex(scope.Reports, r => r.State == AssistantState.Recording && r.Message == "Listening...");
        var firstTranscribing = Array.FindIndex(scope.Reports, r => r.State == AssistantState.Transcribing || r.Message == "Transcribing...");
        Assert.True(firstAwake >= 0);
        Assert.True(firstTranscribing > firstAwake, "No passive Transcribing report may occur before the primed awake session.");
    }

    [Fact]
    public async Task RunAsync_Local_FirstPartialAfterModelLoadDelay_IsNotDiscarded()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("open example app");
        session.EmitLevel(-25, -10);
        scope.Start(Options(resetSeconds: 2.5), legacyHex: false);
        await Task.Delay(900);
        session.EmitPartial("hey pc open example app");

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open example app", command);
        Assert.Contains("HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok", scope.Log);
        Assert.DoesNotContain("HANDSFREE_BASE_FINAL", scope.Log);
        Assert.DoesNotContain("HANDSFREE_DISCARDED", scope.Log);
    }

    [Fact]
    public async Task RunAsync_LegacyHex_DoesNotUseBaseFinalFallback()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("Red, open example app");
        session.EmitPartial("open example app");
        scope.Start(Options(wake: "rev")); // legacy Hex path (default)

        await session.Cancelled.WaitAsync(Wait);
        await Task.Delay(150);

        Assert.Equal(0, session.FinishCount);
        Assert.Equal(1, session.CancelCount);
        Assert.Empty(scope.Recorder.Commands);
        Assert.Contains("HANDSFREE_DISCARDED: reason=no-wake; detail=mismatch", scope.Log);
        Assert.DoesNotContain("HANDSFREE_BASE_FINAL", scope.Log);
    }

    // ------------------------------------------------------------------ 0.45: mismatch recovery, prefix family, retry boundaries

    [Fact]
    public async Task RunAsync_LegacyHex_MismatchThenWakeStartSnapshot_RecoversAndExecutes()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("hey pc open example app");
        session.EmitPartial("hello there");
        session.EmitPartial("hey pc open example app");
        scope.Start(Options()); // legacy Hex path

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open example app", command);
        Assert.Contains("HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok", scope.Log);
        Assert.Contains("WAKE_MATCH: source=partial; fuzzy=no; leadin=no; family=no; recovered=yes", scope.Log);
        Assert.DoesNotContain("HANDSFREE_DISCARDED", scope.Log);
        Assert.DoesNotContain("example app", scope.Log);
        Assert.DoesNotContain("hello there", scope.Log);
    }

    [Fact]
    public async Task RunAsync_Local_GarbageFirstPartialThenCleanWakeSnapshot_Recovers()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("open example app");
        // tiny.en often emits a junk first fragment (here "Right.") before it hears the short wake word; the
        // old policy latched that mismatch until reset. 0.45 recovers when a later snapshot starts with "rev".
        session.EmitPartial("Right.");
        session.EmitPartial("Rev open example app");
        scope.Start(Options(wake: "rev"), legacyHex: false);

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open example app", command);
        var log = scope.Log;
        Assert.Contains("WAKE_MATCH: source=partial; fuzzy=no; leadin=no; family=no; recovered=yes", log);
        Assert.Contains("HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok", log);
        Assert.DoesNotContain("HANDSFREE_BASE_FINAL", log);
        Assert.DoesNotContain("HANDSFREE_DISCARDED", log);
        Assert.DoesNotContain("Right", log);
        Assert.DoesNotContain("example app", log);
    }

    [Fact]
    public async Task RunAsync_Local_PrefixFamilyWakeFromLivePartial_WakesAndLogsFamily()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("open example app");
        // "Reverend" for "rev": the common tiny.en prefix-family completion of a short wake word.
        session.EmitPartial("Reverend open example app");
        scope.Start(Options(wake: "rev"), legacyHex: false);

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open example app", command);
        var log = scope.Log;
        Assert.Contains("WAKE_MATCH: source=partial; fuzzy=yes; leadin=no; family=yes; recovered=no", log);
        Assert.Contains("HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok", log);
        Assert.DoesNotContain("HANDSFREE_BASE_FINAL", log);
        Assert.DoesNotContain("Reverend", log);
        Assert.DoesNotContain("example app", log);
    }

    [Fact]
    public async Task RunAsync_Local_BaseFinalPrefixFamilyWake_ExecutesCommand()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("Revrent, open example app");
        session.EmitPartial("open example app");
        scope.Start(Options(wake: "rev"), legacyHex: false);

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open example app", command);
        Assert.Contains("WAKE_MATCH: source=base-final; fuzzy=yes; leadin=no; family=yes", scope.Log);
        Assert.Contains("HANDSFREE_FINISHED: reason=base-final; wake=yes; result=ok", scope.Log);
    }

    [Fact]
    public async Task RunAsync_Local_RepeatedWakeRetryBoundary_ExecutesCommandAfterLastWake()
    {
        await using var scope = new RunnerScope();
        // The user repeated the wake after the first attempt; the base final contains both attempts. Only the
        // text after the last wake ("play spotify") is the command (the old policy sent "play spotify rev play
        // spotify" to the executor, which produced MEDIA_APP_NOT_FOUND spotify rev play spotify in the log).
        var session = scope.Client.Enqueue("Rev. Play Spotify. Rev. Play Spotify.");
        session.EmitPartial("Rev. Play Spotify. Rev. Play Spotify.");
        scope.Start(Options(wake: "rev"), legacyHex: false);

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("play spotify", command);
        Assert.Contains("WAKE_MATCH: source=partial; fuzzy=no; leadin=no; family=no; recovered=no", scope.Log);
        Assert.Contains("HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok", scope.Log);
        Assert.DoesNotContain("spotify", scope.Log);
    }

    [Fact]
    public async Task RunAsync_Local_LeadingRepeatedWakeWords_AreStrippedFromCommand()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue("Rev. Rev. Open example app.");
        session.EmitPartial("Rev. Rev. Open example app.");
        scope.Start(Options(wake: "rev"), legacyHex: false);

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("open example app", command);
        Assert.Contains("HANDSFREE_FINISHED: reason=silence; wake=yes; result=ok", scope.Log);
    }

    [Fact]
    public async Task RunAsync_Local_BaseFinalRepeatedWakeRetryBoundary_StripsRetry()
    {
        await using var scope = new RunnerScope();
        // tiny only hears the repeated part; the base final starts with "Rev" plus a retry boundary.
        var session = scope.Client.Enqueue("Rev play spotify rev play spotify");
        session.EmitPartial("play spotify rev play spotify");
        scope.Start(Options(wake: "rev", resetSeconds: 0.5), legacyHex: false);

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("play spotify", command);
        Assert.Contains("WAKE_MATCH: source=base-final; fuzzy=no; leadin=no; family=no", scope.Log);
        Assert.Contains("HANDSFREE_FINISHED: reason=base-final; wake=yes; result=ok", scope.Log);
        Assert.DoesNotContain("spotify", scope.Log);
    }

    [Fact]
    public async Task RunAsync_Local_ExactWakeThenReverseCamera_KeepsCommandWord()
    {
        await using var scope = new RunnerScope();
        // After an exact "rev" wake, "reverse" is command text, not a repeated prefix-family wake. (The base
        // final repeats the wake here; a final that drops the wake entirely is ambiguous and the family rules
        // treat a leading "reverse..." as the wake spelling - documented tradeoff.)
        var session = scope.Client.Enqueue("Rev reverse camera");
        session.EmitPartial("rev reverse camera");
        scope.Start(Options(wake: "rev"), legacyHex: false);

        var command = await scope.Recorder.First.WaitAsync(Wait);

        Assert.Equal("reverse camera", command);
    }

    // ------------------------------------------------------------------ 0.55 no-partials watchdog -> local fallback

    [Fact]
    public void DecideNoPartialsAction_OnlyLegacyHexWithALocalFallbackTargetHandsOff()
    {
        Assert.Equal(HandsFreeNoPartialsAction.FallbackToLocal, HandsFreeRunner.DecideNoPartialsAction(legacyHex: true, localFallbackAvailable: true));
        Assert.Equal(HandsFreeNoPartialsAction.ReportError, HandsFreeRunner.DecideNoPartialsAction(legacyHex: true, localFallbackAvailable: false));
        Assert.Equal(HandsFreeNoPartialsAction.ReportError, HandsFreeRunner.DecideNoPartialsAction(legacyHex: false, localFallbackAvailable: true));
        Assert.Equal(HandsFreeNoPartialsAction.ReportError, HandsFreeRunner.DecideNoPartialsAction(legacyHex: false, localFallbackAvailable: false));
    }

    [Fact]
    public async Task RunAsync_LegacyHex_NoPartials_WithFallback_ReturnsFallbackOutcome_WithoutError()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue(string.Empty);
        scope.Start(Options(), legacyHex: true, allowLocalFallbackOnNoPartials: true);

        await EmitVoiceLevelsAsync(session, TimeSpan.FromSeconds(7.5));
        var outcome = await scope.RunTask.WaitAsync(Wait);

        Assert.Equal(HandsFreeRunOutcome.FallbackToLocalOnNoPartials, outcome);
        Assert.Equal(0, session.FinishCount);
        Assert.Equal(0, session.CancelCount); // the session is disposed (the host's client disposal cancels it) - never finished
        Assert.DoesNotContain(scope.Reports, report => report.State == AssistantState.Error);
        Assert.DoesNotContain(scope.Notifications, notification => notification.Contains("Live text is not available", StringComparison.Ordinal));
        Assert.DoesNotContain("HANDSFREE_ERROR", scope.Log);
        Assert.DoesNotContain("[ERROR]", scope.Log);
        Assert.DoesNotContain("Live text is not available", scope.Log);
        Assert.Contains("HANDSFREE_NO_PARTIALS: legacy=hex; action=local-fallback", scope.Log);
    }

    [Fact]
    public async Task RunAsync_Local_NoPartials_StillReportsTheExistingLocalError()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue(string.Empty);
        // Even with the fallback flag set, the local engine must keep its existing local no-partials error.
        scope.Start(Options(), legacyHex: false, allowLocalFallbackOnNoPartials: true);

        await EmitVoiceLevelsAsync(session, TimeSpan.FromSeconds(7.5));
        var outcome = await scope.RunTask.WaitAsync(Wait);

        Assert.Equal(HandsFreeRunOutcome.Completed, outcome);
        Assert.Contains(scope.Reports, report => report.State == AssistantState.Error
            && report.Message.Contains("Live captions are not keeping up with the local speech engine", StringComparison.Ordinal));
        Assert.Contains(scope.Notifications, notification => notification.Contains("Live captions are not keeping up with the local speech engine", StringComparison.Ordinal));
        Assert.Contains("HANDSFREE_ERROR: no-partials", scope.Log);
        Assert.DoesNotContain("HANDSFREE_NO_PARTIALS", scope.Log);
    }

    [Fact]
    public async Task RunAsync_LegacyHex_NoPartials_WithoutFallbackTarget_KeepsTheExistingHexError()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue(string.Empty);
        scope.Start(Options(), legacyHex: true);

        await EmitVoiceLevelsAsync(session, TimeSpan.FromSeconds(7.5));
        var outcome = await scope.RunTask.WaitAsync(Wait);

        Assert.Equal(HandsFreeRunOutcome.Completed, outcome);
        Assert.Contains("HANDSFREE_ERROR: no-partials", scope.Log);
        Assert.Contains(scope.Reports, report => report.State == AssistantState.Error
            && report.Message.Contains("Live text is not available for the current Hex speech model", StringComparison.Ordinal));
        Assert.DoesNotContain("HANDSFREE_NO_PARTIALS", scope.Log);
    }

    [Fact]
    public async Task RunAsync_LegacyHex_PartialProgress_SuppressesTheNoPartialsFallback()
    {
        await using var scope = new RunnerScope();
        var session = scope.Client.Enqueue(string.Empty);
        scope.Start(Options(), legacyHex: true, allowLocalFallbackOnNoPartials: true);

        // A non-empty partial marks progress for this voice bout, so a long bout is NOT the no-partials condition.
        session.EmitLevel(-22, -8);
        session.EmitPartial("hello there");
        await EmitVoiceLevelsAsync(session, TimeSpan.FromSeconds(7.5));

        Assert.False(scope.RunTask.IsCompleted);
        Assert.Contains("HANDSFREE_FIRST_PARTIAL", scope.Log);
        Assert.DoesNotContain("HANDSFREE_NO_PARTIALS", scope.Log);
        Assert.DoesNotContain("HANDSFREE_ERROR", scope.Log);
        Assert.DoesNotContain(scope.Reports, report => report.State == AssistantState.Error);
    }

    /// <summary>Emits voiced level frames every 200 ms (no partials) for at least the 6 s watchdog.</summary>
    private static async Task EmitVoiceLevelsAsync(FakeDictationSession session, TimeSpan duration)
    {
        var started = DateTime.UtcNow;
        while (DateTime.UtcNow - started < duration)
        {
            session.EmitLevel(-22, -8);
            await Task.Delay(200);
        }
    }
}
