using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class HandsFreePolicyTests
{
    private const string Wake = "hey computer";
    private const string Stop = "stop listening";

    private static readonly DateTimeOffset T0 = new(2026, 12, 18, 5, 0, 0, TimeSpan.Zero);

    private static DateTimeOffset At(double seconds) => T0.AddSeconds(seconds);

    private static DateTimeOffset Ms(double milliseconds) => T0.AddMilliseconds(milliseconds);

    private static HandsFreeOptions Options(
        string wake = Wake,
        string stop = Stop,
        double silenceSeconds = 3,
        double resetSeconds = 10,
        double rmsDb = -50,
        double peakDb = -40,
        double maxUtteranceSeconds = 30) =>
        new(
            wake,
            stop,
            TimeSpan.FromSeconds(silenceSeconds),
            TimeSpan.FromSeconds(resetSeconds),
            rmsDb,
            peakDb,
            TimeSpan.FromSeconds(maxUtteranceSeconds));

    private static HandsFreeAction NoAction() => new(HandsFreeActionKind.None);

    private static HandsFreeAction FinishAction(string reason, string command, string caption) =>
        new(HandsFreeActionKind.Finish, reason, command, caption);

    private static HandsFreeAction CancelAction() => new(HandsFreeActionKind.CancelAndRestart, "no-wake");

    private static HandsFreePolicy Create(HandsFreeOptions? options = null) => new(options ?? Options());

    private static HandsFreePolicy CreateAwake(
        HandsFreeOptions? options = null,
        string snapshot = "hey computer open chrome",
        DateTimeOffset? at = null)
    {
        var policy = new HandsFreePolicy(options ?? Options());
        var action = policy.OnPartial(snapshot, "", at ?? T0);
        Assert.Equal(HandsFreeActionKind.None, action.Kind);
        Assert.True(policy.IsAwake);
        return policy;
    }

    // ---------------------------------------------------------------- options and validation

    [Fact]
    public void Options_Defaults_MatchDocumentedValues()
    {
        var options = new HandsFreeOptions(Wake, Stop, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10));

        Assert.Equal(Wake, options.WakePhrase);
        Assert.Equal(Stop, options.StopPhrase);
        Assert.Equal(TimeSpan.FromSeconds(5), options.SilenceGrace);
        Assert.Equal(TimeSpan.FromSeconds(10), options.ResetGrace);
        Assert.Equal(-50, options.VoiceRmsDb);
        Assert.Equal(-40, options.VoicePeakDb);
        Assert.Equal(TimeSpan.FromSeconds(30), options.MaxUtterance);
        Assert.Equal(TimeSpan.FromSeconds(30), HandsFreeOptions.DefaultMaxUtterance);
    }

    [Fact]
    public void Options_AllExplicitValues_ArePreserved()
    {
        var options = new HandsFreeOptions("wake", "stop", TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(9), -45, -35, TimeSpan.FromSeconds(12));

        Assert.Equal("wake", options.WakePhrase);
        Assert.Equal("stop", options.StopPhrase);
        Assert.Equal(TimeSpan.FromSeconds(4), options.SilenceGrace);
        Assert.Equal(TimeSpan.FromSeconds(9), options.ResetGrace);
        Assert.Equal(-45, options.VoiceRmsDb);
        Assert.Equal(-35, options.VoicePeakDb);
        Assert.Equal(TimeSpan.FromSeconds(12), options.MaxUtterance);
    }

    [Fact]
    public void Options_OmittedOrZeroMaxUtterance_SelectsThirtySecondDefault()
    {
        var omitted = new HandsFreeOptions(Wake, Stop, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(10));
        var zero = new HandsFreeOptions(Wake, Stop, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(10), MaxUtterance: TimeSpan.Zero);

        Assert.Equal(TimeSpan.FromSeconds(30), omitted.MaxUtterance);
        Assert.Equal(TimeSpan.FromSeconds(30), zero.MaxUtterance);
        Assert.False(new HandsFreePolicy(zero).IsAwake);
    }

    [Fact]
    public void Policy_NullOptions_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new HandsFreePolicy(null!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!!")]
    [InlineData("... ?!")]
    [InlineData(null)]
    public void Policy_WakePhraseWithoutLettersOrDigits_ThrowsArgumentException(string? wake)
    {
        Assert.Throws<ArgumentException>(() => new HandsFreePolicy(Options(wake: wake!)));
    }

    [Fact]
    public void Policy_WakePhraseIsNormalized_FromOptions()
    {
        var options = Options(wake: "  Hey,   COMPUTER! ");
        var policy = Create(options);

        var action = policy.OnPartial("hey computer open chrome", "", T0);

        Assert.True(policy.IsAwake);
        Assert.Equal("open chrome", policy.Caption);
        Assert.Equal("open chrome", action.Caption);
        Assert.Equal(new HandsFreeCommandResult(true, "open chrome", "ok"), policy.ExtractFinal("Hey Computer, open Chrome!"));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(-1, 10)]
    [InlineData(3, 0)]
    [InlineData(3, -1)]
    public void Policy_NonPositiveGracePeriods_ThrowArgumentOutOfRangeException(double silenceSeconds, double resetSeconds)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new HandsFreePolicy(Options(silenceSeconds: silenceSeconds, resetSeconds: resetSeconds)));
    }

    [Fact]
    public void Policy_NegativeMaxUtterance_ThrowsArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new HandsFreePolicy(Options(maxUtteranceSeconds: -1)));
    }

    [Fact]
    public void Policy_NonFiniteVoiceThresholds_ThrowArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new HandsFreePolicy(Options(rmsDb: double.NaN)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HandsFreePolicy(Options(rmsDb: double.PositiveInfinity)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HandsFreePolicy(Options(peakDb: double.NaN)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HandsFreePolicy(Options(peakDb: double.NegativeInfinity)));
    }

    [Fact]
    public void Policy_ValidOptions_StartPassiveAndEmpty()
    {
        var policy = Create();

        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
    }

    // ---------------------------------------------------------------- passive wake matching

    [Fact]
    public void OnPartial_WakeAtStart_BecomesAwakeWithRemainderCaption()
    {
        var policy = Create();

        var action = policy.OnPartial("hey computer open chrome", "", T0);

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None, "", null, "open chrome"), action);
        Assert.True(policy.IsAwake);
        Assert.Equal("open chrome", policy.Caption);
    }

    [Fact]
    public void OnPartial_WakeOnly_BecomesAwakeWithEmptyCaption()
    {
        var policy = Create();

        var action = policy.OnPartial("hey computer", "", T0);

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None, "", null, ""), action);
        Assert.True(policy.IsAwake);
        Assert.Equal("", policy.Caption);
    }

    [Theory]
    [InlineData("Hey Computer, open Chrome!", "open chrome")]
    [InlineData("HEY COMPUTER open chrome", "open chrome")]
    [InlineData("  hey   computer  open   chrome  ", "open chrome")]
    [InlineData("Hey Computer! Open Chrome?", "open chrome")]
    [InlineData("hey computer: open chrome.", "open chrome")]
    [InlineData("Hey, Computer: open Chrome", "open chrome")]
    [InlineData(", ,, hey computer open chrome", "open chrome")]
    [InlineData("hey computer open Chrome!!", "open chrome")]
    public void OnPartial_WakeCasePunctuationAndWhitespace_IsNormalized(string transcript, string expectedCaption)
    {
        var policy = Create();

        var action = policy.OnPartial(transcript, "", T0);

        Assert.True(policy.IsAwake);
        Assert.Equal(expectedCaption, policy.Caption);
        Assert.Equal(HandsFreeActionKind.None, action.Kind);
        Assert.Equal(expectedCaption, action.Caption);
        Assert.Null(action.Command);
    }

    [Fact]
    public void OnPartial_StableAndTentativeSegments_AreCombined()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnPartial("", "hey comp", T0));
        Assert.False(policy.IsAwake);

        var action = policy.OnPartial("hey", "computer open chrome", At(0.5));

        Assert.True(policy.IsAwake);
        Assert.Equal("open chrome", policy.Caption);
        Assert.Equal("open chrome", action.Caption);
    }

    [Fact]
    public void OnPartial_PrefixOfWake_WaitsWithoutWaking()
    {
        var policy = Create();
        var prefixes = new[] { "h", "he", "hey", "hey ", "hey c", "hey comp", "hey compute" };
        var seconds = 0.0;

        foreach (var prefix in prefixes)
        {
            var action = policy.OnPartial(prefix, "", At(seconds));
            Assert.Equal(NoAction(), action);
            Assert.False(policy.IsAwake);
            Assert.Equal("", policy.Caption);
            seconds += 0.1;
        }

        var wake = policy.OnPartial("hey computer", "", At(1));

        Assert.True(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None, "", null, ""), wake);
    }

    [Theory]
    // A longer word that merely starts with the wake ("hey computeropen") must not wake. One extra letter
    // ("hey computerx") is a fuzzy near miss and is covered by HandsFreePolicyWakeRobustnessTests.
    [InlineData("hey computeropen")]
    [InlineData("hey computeropen chrome")]
    public void OnPartial_WakePrefixMustEndAtWordBoundary(string transcript)
    {
        var policy = Create();

        var action = policy.OnPartial(transcript, "", T0);

        Assert.Equal(NoAction(), action);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
    }

    [Fact]
    public void OnPartial_SingleWordWake_RequiresWholeWordBoundary()
    {
        var options = Options(wake: "hey");

        var rejected = Create(options);
        Assert.Equal(NoAction(), rejected.OnPartial("heycomputer open chrome", "", T0));
        Assert.False(rejected.IsAwake);

        var accepted = Create(options);
        var action = accepted.OnPartial("hey computer", "", T0);
        Assert.True(accepted.IsAwake);
        Assert.Equal("computer", accepted.Caption);
        Assert.Equal("computer", action.Caption);
    }

    [Theory]
    // "hello, hey computer ..." is accepted through the attention lead-in rule and "xhey computer ..." is a
    // one-letter fuzzy near miss; both are covered in HandsFreePolicyWakeRobustnessTests. Everything else
    // with text before the wake phrase (or a delayed wake) still stays rejected.
    [InlineData("please hey computer open chrome")]
    [InlineData("open chrome hey computer")]
    [InlineData("the hey computer open chrome")]
    [InlineData("hey there hey computer open chrome")]
    [InlineData("computer open chrome")]
    public void OnPartial_MidSentenceOrDelayedWake_IsRejected(string transcript)
    {
        var policy = Create();

        var action = policy.OnPartial(transcript, "", T0);

        Assert.Equal(NoAction(), action);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Null(action.Command);
        Assert.Null(action.Caption);
    }

    [Fact]
    public void OnPartial_PrefixThenWake_BecomesAwake()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnPartial("hey", "", T0));
        var action = policy.OnPartial("hey computer open chrome", "", At(0.2));

        Assert.True(policy.IsAwake);
        Assert.Equal("open chrome", policy.Caption);
        Assert.Equal("open chrome", action.Caption);
    }

    [Fact]
    public void OnPartial_PrefixThenMismatch_LatchesMismatchUntilReset()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnPartial("hey", "", T0));
        Assert.Equal(NoAction(), policy.OnPartial("hey there", "", At(0.2)));
        // 0.45: a later snapshot that STARTS with the wake would recover (see
        // HandsFreePolicyWakeRobustnessTests.OnPartial_MismatchThenWakeStartSnapshot_Recovers). A snapshot
        // that still does not start with the wake stays rejected and the attempt is cancelled after the grace.
        Assert.Equal(NoAction(), policy.OnPartial("hey there again", "", At(0.4)));

        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Equal(CancelAction(), policy.Tick(Ms(10400)));
    }

    [Fact]
    public void OnPartial_SpeechBeforeWake_IsLatchedUntilResetAndCancelledAfterResetGrace()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnPartial("hello there", "", T0));
        // 0.45: a later snapshot that starts with the wake recovers; one that still leads with ambient speech
        // does not wake and cancels after the reset grace.
        Assert.Equal(NoAction(), policy.OnPartial("hello there again", "", At(0.5)));
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);

        Assert.Equal(NoAction(), policy.Tick(Ms(10499)));
        Assert.Equal(CancelAction(), policy.Tick(Ms(10500)));

        policy.Reset();
        var action = policy.OnPartial("hey computer open chrome", "", At(11));

        Assert.True(policy.IsAwake);
        Assert.Equal("open chrome", policy.Caption);
        Assert.Equal("open chrome", action.Caption);
    }

    [Fact]
    public void OnPartial_PrefixThenClearThenWake_BecomesAwake()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnPartial("hey", "", T0));
        Assert.Equal(NoAction(), policy.OnPartial("", "", At(0.5)));
        Assert.False(policy.IsAwake);

        Assert.Equal(HandsFreeActionKind.None, policy.OnPartial("hey computer open chrome", "", At(1)).Kind);
        Assert.True(policy.IsAwake);
        Assert.Equal("open chrome", policy.Caption);
    }

    [Fact]
    public void OnPartial_WakeRemainder_DoesNotIncludeWakeText()
    {
        var policy = Create();

        policy.OnPartial("hey computer computer open chrome", "", T0);

        Assert.True(policy.IsAwake);
        Assert.Equal("computer open chrome", policy.Caption);
    }

    [Fact]
    public void PreWakeAmbientSpeech_NeverAppearsInCaptionActionsOrResults()
    {
        var policy = Create();
        const string ambient = "super secret ambient chatter";

        Assert.Equal(NoAction(), policy.OnPartial(ambient, "", T0));
        // Ambient speech before the wake keeps the snapshot start non-wake; a wake-start snapshot would
        // recover at the start only (the ambient prefix never becomes caption or command).
        Assert.Equal(NoAction(), policy.OnPartial(ambient + " hey computer open chrome", "", At(1)));
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);

        var cancel = policy.Tick(At(11));

        Assert.Equal(CancelAction(), cancel);
        Assert.Null(cancel.Command);
        Assert.Null(cancel.Caption);
        Assert.DoesNotContain("secret", cancel.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("", policy.Caption);
        Assert.Equal(new HandsFreeCommandResult(false, "", "no-wake"), policy.ExtractFinal(ambient));
    }

    [Fact]
    public void OnPartial_SingleSnapshotWithAmbientBeforeWake_IsRejected()
    {
        var policy = Create();

        var action = policy.OnPartial("ambient chatter hey computer open chrome", "", T0);

        Assert.Equal(NoAction(), action);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Null(action.Caption);
        Assert.Equal(new HandsFreeCommandResult(false, "", "no-wake"), policy.ExtractFinal("ambient chatter hey computer open chrome"));
    }

    // ---------------------------------------------------------------- voice activity

    [Theory]
    [InlineData(-50, -40, true)]
    [InlineData(-49.9, -40.1, true)]
    [InlineData(-50.1, -39.9, true)]
    [InlineData(-50, -40.1, true)]
    [InlineData(-50.1, -40, true)]
    [InlineData(-50.001, -40.001, false)]
    [InlineData(-60, -50, false)]
    public void OnLevel_VoiceThreshold_IsInclusiveAndUsesEitherValue(double rmsDb, double peakDb, bool isVoice)
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnLevel(rmsDb, peakDb, T0));
        Assert.Equal(NoAction(), policy.Tick(Ms(9999)));

        if (isVoice)
        {
            Assert.Equal(CancelAction(), policy.Tick(Ms(10000)));
        }
        else
        {
            Assert.Equal(NoAction(), policy.Tick(Ms(10000)));
            Assert.Equal(NoAction(), policy.Tick(At(60)));
            Assert.False(policy.IsAwake);
            Assert.Equal("", policy.Caption);
        }
    }

    [Fact]
    public void OnLevel_NonVoiceFrames_DoNotStartPassiveAttempt()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnLevel(-60, -50, T0));
        Assert.Equal(NoAction(), policy.Tick(Ms(10000)));
        Assert.Equal(NoAction(), policy.Tick(At(3600)));
        Assert.Equal(NoAction(), policy.Tick(At(86400)));
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
    }

    [Fact]
    public void OnLevel_NaNLevels_AreNotVoice()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnLevel(double.NaN, double.NaN, T0));
        Assert.Equal(NoAction(), policy.Tick(Ms(10000)));
        Assert.Equal(NoAction(), policy.Tick(At(60)));
    }

    [Fact]
    public void OnLevel_VoiceInPassive_StartsActivityAndCancelsAtResetGrace()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnLevel(-50, -40, T0));
        Assert.Equal(NoAction(), policy.Tick(Ms(9999)));

        var cancel = policy.Tick(Ms(10000));

        Assert.Equal(CancelAction(), cancel);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Equal(NoAction(), policy.Tick(Ms(10001)));

        policy.Reset();
        Assert.Equal(HandsFreeActionKind.None, policy.OnPartial("hey computer open chrome", "", At(20)).Kind);
        Assert.True(policy.IsAwake);
        Assert.Equal("open chrome", policy.Caption);
    }

    [Fact]
    public void OnLevel_VoiceAtResetGraceBoundary_ResetsResetTimerInsteadOfCancelling()
    {
        var policy = Create();

        policy.OnLevel(-50, -40, T0);
        Assert.Equal(NoAction(), policy.OnLevel(-50, -40, Ms(10000)));
        Assert.False(policy.IsAwake);

        Assert.Equal(NoAction(), policy.Tick(Ms(19999)));
        Assert.Equal(CancelAction(), policy.Tick(Ms(20000)));
    }

    [Fact]
    public void OnLevel_NonVoiceAtResetGraceBoundary_DoesNotResetTimer()
    {
        var policy = Create();

        policy.OnLevel(-50, -40, T0);
        Assert.Equal(NoAction(), policy.OnLevel(-60, -50, Ms(9999)));
        Assert.Equal(CancelAction(), policy.OnLevel(-60, -50, Ms(10000)));
    }

    [Fact]
    public void OnLevel_VoiceInPassive_WithMismatch_KeepsAttemptAlive()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnPartial("hello", "", T0));
        Assert.Equal(NoAction(), policy.OnLevel(-50, -40, Ms(8000)));
        Assert.Equal(NoAction(), policy.Tick(Ms(17999)));
        Assert.Equal(CancelAction(), policy.Tick(Ms(18000)));
    }

    [Fact]
    public void OnLevel_VoiceAndWakePartial_AtSameTimestamp_StartsAwakeSession()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnLevel(-50, -40, T0));
        var wake = policy.OnPartial("hey computer open chrome", "", T0);

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None, "", null, "open chrome"), wake);
        Assert.True(policy.IsAwake);
        Assert.Equal(NoAction(), policy.Tick(Ms(2999)));
        Assert.Equal(FinishAction("silence", "open chrome", "open chrome"), policy.Tick(Ms(3000)));
    }

    [Fact]
    public void OnLevel_VoiceResetsAwakeSilenceTimer()
    {
        var policy = CreateAwake();

        Assert.Equal(NoAction(), policy.OnLevel(-50, -40, Ms(2000)));
        Assert.Equal(NoAction(), policy.Tick(Ms(4999)));
        Assert.True(policy.IsAwake);
        Assert.Equal(FinishAction("silence", "open chrome", "open chrome"), policy.Tick(Ms(5000)));
    }

    [Fact]
    public void OnLevel_VoiceAtSilenceBoundary_ResetsSilenceTimerInsteadOfFinishing()
    {
        var policy = CreateAwake();

        Assert.Equal(NoAction(), policy.OnLevel(-50, -40, Ms(3000)));
        Assert.True(policy.IsAwake);
        Assert.Equal(NoAction(), policy.Tick(Ms(5999)));
        Assert.Equal(FinishAction("silence", "open chrome", "open chrome"), policy.Tick(Ms(6000)));
    }

    [Fact]
    public void OnLevel_NonVoice_DoesNotResetAwakeSilenceTimer()
    {
        var policy = CreateAwake();

        Assert.Equal(NoAction(), policy.OnLevel(-60, -50, Ms(2000)));
        Assert.Equal(NoAction(), policy.Tick(Ms(2999)));
        Assert.Equal(FinishAction("silence", "open chrome", "open chrome"), policy.Tick(Ms(3000)));
    }

    [Fact]
    public void OnLevel_NonVoiceAtSilenceBoundary_FinishesFromLevelCallback()
    {
        var policy = CreateAwake();

        var action = policy.OnLevel(-60, -50, Ms(3000));

        Assert.Equal(FinishAction("silence", "open chrome", "open chrome"), action);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
    }

    // ---------------------------------------------------------------- awake silence

    [Theory]
    [InlineData(3)]
    [InlineData(10)]
    public void Tick_Awake_Silence_RespectsBoundary(int silenceSeconds)
    {
        var policy = CreateAwake(Options(silenceSeconds: silenceSeconds));
        var deadlineMs = silenceSeconds * 1000.0;

        Assert.Equal(NoAction(), policy.Tick(Ms(deadlineMs - 1)));
        Assert.True(policy.IsAwake);
        Assert.Equal("open chrome", policy.Caption);

        var action = policy.Tick(Ms(deadlineMs));

        Assert.Equal(FinishAction("silence", "open chrome", "open chrome"), action);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
    }

    [Fact]
    public void Tick_Awake_DefaultAutoEndpoint_FinishesAfter500MillisecondsOfSilence()
    {
        var policy = CreateAwake(Options(silenceSeconds: 0.5));

        Assert.Equal(NoAction(), policy.Tick(Ms(499)));
        Assert.True(policy.IsAwake);

        var action = policy.Tick(Ms(500));

        Assert.Equal(FinishAction("silence", "open chrome", "open chrome"), action);
        Assert.False(policy.IsAwake);
    }

    [Fact]
    public void DefaultOptionsFromSettings_ProduceA1250MillisecondSilenceGraceThatEndsCommandsAutomatically()
    {
        var options = HandsFreeRunner.OptionsFromSettings(new AppSettings());
        // 0.47.0: default silence grace 500 -> 1250 ms.
        Assert.Equal(1250, options.SilenceGrace.TotalMilliseconds);

        var policy = CreateAwake(options);
        Assert.Equal(NoAction(), policy.Tick(Ms(1249)));
        Assert.Equal(FinishAction("silence", "open chrome", "open chrome"), policy.Tick(Ms(1250)));
        Assert.False(policy.IsAwake);
    }

    [Fact]
    public void SettingsMigratedFromTheOld750MsDefault_ProduceA1250MillisecondEndpoint()
    {
        var settings = new AppSettings { LastRunVersion = "0.24.1", SilenceGraceMilliseconds = 750 };
        Assert.True(SettingsStore.MigrateSilenceGraceDefault(settings));

        var options = HandsFreeRunner.OptionsFromSettings(settings);
        // 0.47.0: a 0.24 profile chains 750 -> 500 -> 1250.
        Assert.Equal(1250, options.SilenceGrace.TotalMilliseconds);

        var policy = CreateAwake(options);
        Assert.Equal(NoAction(), policy.Tick(Ms(1249)));
        Assert.Equal(FinishAction("silence", "open chrome", "open chrome"), policy.Tick(Ms(1250)));
    }

    [Fact]
    public void SettingsMigratedFromTheOld500MsDefault_ProduceA1250MillisecondEndpoint()
    {
        var settings = new AppSettings { LastRunVersion = "0.46.0", SilenceGraceMilliseconds = 500 };
        Assert.True(SettingsStore.MigrateSilenceGraceDefault(settings));

        var options = HandsFreeRunner.OptionsFromSettings(settings);
        Assert.Equal(1250, options.SilenceGrace.TotalMilliseconds);

        var policy = CreateAwake(options);
        Assert.Equal(NoAction(), policy.Tick(Ms(1249)));
        Assert.Equal(FinishAction("silence", "open chrome", "open chrome"), policy.Tick(Ms(1250)));
    }

    [Fact]
    public void Tick_Awake_Raised750MillisecondEndpoint_StillGetsTheFullConfiguredGrace()
    {
        var policy = CreateAwake(Options(silenceSeconds: 0.75));

        Assert.Equal(NoAction(), policy.Tick(Ms(499)));
        Assert.Equal(NoAction(), policy.Tick(Ms(749)));
        Assert.Equal(FinishAction("silence", "open chrome", "open chrome"), policy.Tick(Ms(750)));
    }

    [Fact]
    public void Tick_Awake_TentativeContinuing_DoesNotFinishEarlyBeforeTheConfiguredGrace()
    {
        // Adaptive fast-finish was deliberately not added: a live tentative snapshot can clear between segments in
        // the middle of a sentence. Even when tentative is empty, the configured grace is the only early deadline.
        var policy = new HandsFreePolicy(Options(silenceSeconds: 0.5));
        Assert.Equal(HandsFreeActionKind.None, policy.OnPartial("hey computer open", "chrome", Ms(0)).Kind);
        Assert.Equal(HandsFreeActionKind.None, policy.OnPartial("hey computer open chrome", "", Ms(100)).Kind);

        // Even though the tentative tail has just cleared, the endpoint never fires before the configured grace.
        Assert.Equal(NoAction(), policy.Tick(Ms(499)));
        Assert.True(policy.IsAwake);
        Assert.Equal(FinishAction("silence", "open chrome", "open chrome"), policy.Tick(Ms(500)));
    }

    [Fact]
    public void Tick_Awake_MaximumSliderEndpoint_StillWaitsTenSecondsBeforeAutoFinishing()
    {
        var options = HandsFreeRunner.OptionsFromSettings(new AppSettings { SilenceGraceMilliseconds = 10000 });
        var policy = CreateAwake(options);

        Assert.Equal(NoAction(), policy.Tick(Ms(9999)));
        Assert.Equal(FinishAction("silence", "open chrome", "open chrome"), policy.Tick(Ms(10000)));
    }

    [Fact]
    public void Tick_Awake_PartialChangeResetsSilenceTimer()
    {
        var policy = CreateAwake();

        var update = policy.OnPartial("hey computer open chrome please", "", Ms(2000));

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None, "", null, "open chrome please"), update);
        Assert.Equal(NoAction(), policy.Tick(Ms(4999)));
        Assert.Equal(FinishAction("silence", "open chrome please", "open chrome please"), policy.Tick(Ms(5000)));
    }

    [Fact]
    public void Tick_Awake_WakeOnly_FinishesBySilenceWithEmptyCommand()
    {
        var policy = CreateAwake(snapshot: "hey computer");

        Assert.Equal("", policy.Caption);
        Assert.Equal(NoAction(), policy.Tick(Ms(2999)));

        var action = policy.Tick(Ms(3000));

        Assert.Equal(FinishAction("silence", "", ""), action);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
    }

    // ---------------------------------------------------------------- stop phrase (live)

    [Fact]
    public void OnPartial_Awake_StopPhrase_FinishesImmediately()
    {
        var policy = CreateAwake();

        var action = policy.OnPartial("hey computer open chrome stop listening", "", Ms(500));

        Assert.Equal(FinishAction("stop-phrase", "open chrome", "open chrome"), action);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Equal(NoAction(), policy.Tick(Ms(3000)));
    }

    [Fact]
    public void OnPartial_WakeAndStopOnly_FinishesWithEmptyCommand()
    {
        var policy = Create();

        var action = policy.OnPartial("Hey Computer, stop listening!", "", T0);

        Assert.Equal(FinishAction("stop-phrase", "", ""), action);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
    }

    [Fact]
    public void OnPartial_Awake_StopPhraseAtStartOfPostWakeText_LeavesEmptyCommand()
    {
        var policy = CreateAwake(snapshot: "hey computer");

        var action = policy.OnPartial("hey computer stop listening now", "", Ms(500));

        Assert.Equal(FinishAction("stop-phrase", "", ""), action);
        Assert.False(policy.IsAwake);
    }

    [Theory]
    [InlineData("hey computer open chrome Stop Listening!", "open chrome")]
    [InlineData("hey computer open chrome ... stop listening.", "open chrome")]
    [InlineData("HEY COMPUTER OPEN CHROME STOP LISTENING", "open chrome")]
    [InlineData("Hey Computer! Open Chrome? Stop, Listening...", "open chrome")]
    [InlineData("hey computer open chrome, stop listening please", "open chrome")]
    [InlineData("hey computer open chrome stop listening now", "open chrome")]
    [InlineData("hey computer open chrome stop listening to music", "open chrome")]
    public void OnPartial_Awake_StopPhrase_CasePunctuationAndTrailingWords(string transcript, string expectedCommand)
    {
        var policy = CreateAwake();

        var action = policy.OnPartial(transcript, "", Ms(500));

        Assert.Equal(FinishAction("stop-phrase", expectedCommand, expectedCommand), action);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
    }

    [Theory]
    [InlineData("hey computer open stoplistening app", "open stoplistening app")]
    [InlineData("hey computer open stop listeningx", "open stop listeningx")]
    [InlineData("hey computer open sto plistening", "open sto plistening")]
    public void OnPartial_Awake_StopPhrase_MustMatchWholeWords(string transcript, string expectedCaption)
    {
        var policy = Create();

        var action = policy.OnPartial(transcript, "", T0);

        Assert.Equal(HandsFreeActionKind.None, action.Kind);
        Assert.True(policy.IsAwake);
        Assert.Equal(expectedCaption, policy.Caption);
        Assert.Equal(expectedCaption, action.Caption);
    }

    [Fact]
    public void OnPartial_Awake_StopPhrase_WorksOnContinuationSnapshotWithoutWake()
    {
        var policy = CreateAwake();

        var action = policy.OnPartial("open chrome please stop listening", "", Ms(500));

        Assert.Equal(FinishAction("stop-phrase", "open chrome please", "open chrome please"), action);
        Assert.False(policy.IsAwake);
    }

    [Fact]
    public void OnPartial_Awake_StopPhraseInsideWakeText_DoesNotTrigger()
    {
        var options = Options(wake: "hey stop", stop: "stop");
        var policy = Create(options);

        var wake = policy.OnPartial("hey stop open chrome", "", T0);

        Assert.Equal(HandsFreeActionKind.None, wake.Kind);
        Assert.True(policy.IsAwake);
        Assert.Equal("open chrome", policy.Caption);

        var stop = policy.OnPartial("hey stop open chrome stop", "", Ms(500));

        Assert.Equal(FinishAction("stop-phrase", "open chrome", "open chrome"), stop);
    }

    [Fact]
    public void OnPartial_Awake_StopPhrase_StripsCaptionLiveOnceDetected()
    {
        var policy = Create();

        var first = policy.OnPartial("hey computer open chro", "", T0);
        Assert.Equal("open chro", first.Caption);

        var second = policy.OnPartial("hey computer open chrome stop", "", Ms(300));
        Assert.Equal(HandsFreeActionKind.None, second.Kind);
        Assert.Equal("open chrome stop", policy.Caption);
        Assert.Equal("open chrome stop", second.Caption);

        var third = policy.OnPartial("hey computer open chrome stop listening", "", Ms(600));
        Assert.Equal(FinishAction("stop-phrase", "open chrome", "open chrome"), third);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
    }

    [Fact]
    public void OnPartial_Awake_BareStop_IsNotAStopPhraseByDefault()
    {
        var policy = CreateAwake(snapshot: "hey computer open chrome stop");

        Assert.Equal("open chrome stop", policy.Caption);
        Assert.Equal(HandsFreeActionKind.None, policy.OnPartial("hey computer open chrome stop now", "", Ms(500)).Kind);
        Assert.Equal("open chrome stop now", policy.Caption);
        Assert.Equal(NoAction(), policy.Tick(Ms(3499)));
        Assert.Equal(FinishAction("silence", "open chrome stop now", "open chrome stop now"), policy.Tick(Ms(3500)));
    }

    [Fact]
    public void OnPartial_Awake_BareStop_StopsWhenConfiguredExactly()
    {
        var options = Options(stop: "stop");

        var first = Create(options);
        Assert.Equal(FinishAction("stop-phrase", "open chrome", "open chrome"), first.OnPartial("hey computer open chrome stop now", "", T0));

        var second = Create(options);
        Assert.Equal(FinishAction("stop-phrase", "", ""), second.OnPartial("hey computer stop", "", T0));

        var third = Create(options);
        Assert.Equal(HandsFreeActionKind.None, third.OnPartial("hey computer open chrome stoplistening", "", T0).Kind);
        Assert.Equal("open chrome stoplistening", third.Caption);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!!")]
    [InlineData("  , .  ")]
    public void OnPartial_Awake_StopPhraseDisabled_LeavesStopWordsInCommand(string stop)
    {
        var policy = CreateAwake(Options(stop: stop), snapshot: "hey computer open chrome stop listening");

        Assert.Equal("open chrome stop listening", policy.Caption);
        Assert.Equal(FinishAction("silence", "open chrome stop listening", "open chrome stop listening"), policy.Tick(Ms(3000)));
    }

    [Fact]
    public void OnPartial_Awake_StopPhraseFromOptions_IsNormalized()
    {
        var policy = CreateAwake(Options(stop: "  Stop,   LISTENING!  "));

        var action = policy.OnPartial("hey computer open chrome stop listening", "", Ms(500));

        Assert.Equal(FinishAction("stop-phrase", "open chrome", "open chrome"), action);
    }

    [Fact]
    public void OnPartial_Awake_StopPhrase_WinsOverElapsedMaxDuration()
    {
        var policy = CreateAwake(Options(maxUtteranceSeconds: 5));

        var action = policy.OnPartial("hey computer open chrome stop listening", "", Ms(5000));

        Assert.Equal(FinishAction("stop-phrase", "open chrome", "open chrome"), action);
        Assert.False(policy.IsAwake);
    }

    [Fact]
    public void OnPartial_Passive_StopPhraseWithoutWake_IsIgnored()
    {
        var policy = Create();

        var action = policy.OnPartial("stop listening", "", T0);

        Assert.Equal(NoAction(), action);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Equal("", action.Reason);
        Assert.Null(action.Command);
        Assert.Null(action.Caption);
        Assert.Equal(NoAction(), policy.Tick(Ms(9999)));
        Assert.Equal(CancelAction(), policy.Tick(Ms(10000)));
    }

    [Fact]
    public void OnPartial_Passive_StopPhraseWithoutWake_LatchesMismatch()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnPartial("stop listening", "", T0));
        Assert.Equal(NoAction(), policy.OnPartial("stop listening again", "", Ms(100)));

        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Equal(CancelAction(), policy.Tick(Ms(10100)));
    }

    // ---------------------------------------------------------------- max utterance and deadline ordering

    [Fact]
    public void Tick_Awake_MaxUtterance_RespectsBoundary()
    {
        var policy = CreateAwake(Options(maxUtteranceSeconds: 5));

        Assert.Equal(NoAction(), policy.OnLevel(-50, -40, Ms(1000)));
        Assert.Equal(NoAction(), policy.OnLevel(-50, -40, Ms(2000)));
        Assert.Equal(NoAction(), policy.OnLevel(-50, -40, Ms(3000)));
        Assert.Equal(NoAction(), policy.OnLevel(-50, -40, Ms(4000)));
        Assert.Equal(NoAction(), policy.Tick(Ms(4999)));
        Assert.True(policy.IsAwake);

        var action = policy.Tick(Ms(5000));

        Assert.Equal(FinishAction("max-duration", "open chrome", "open chrome"), action);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
    }

    [Fact]
    public void Tick_Awake_MaxUtterance_IsMeasuredFromWakeNotFirstCommand()
    {
        var policy = CreateAwake(Options(maxUtteranceSeconds: 5), snapshot: "hey computer");

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None, "", null, "open chrome"), policy.OnPartial("hey computer open chrome", "", Ms(1000)));
        Assert.Equal(NoAction(), policy.OnLevel(-50, -40, Ms(4000)));
        Assert.Equal(NoAction(), policy.Tick(Ms(4999)));
        Assert.Equal(FinishAction("max-duration", "open chrome", "open chrome"), policy.Tick(Ms(5000)));
    }

    [Fact]
    public void Tick_Awake_DefaultMaxUtterance_IsThirtySeconds()
    {
        var policy = CreateAwake();

        foreach (var second in new[] { 5, 10, 15, 20, 25, 29 })
        {
            Assert.Equal(NoAction(), policy.OnLevel(-50, -40, At(second)));
            Assert.True(policy.IsAwake);
        }

        Assert.Equal(NoAction(), policy.Tick(Ms(29999)));
        Assert.Equal(FinishAction("max-duration", "open chrome", "open chrome"), policy.Tick(Ms(30000)));
    }

    [Fact]
    public void OnLevel_Awake_VoiceAtMaxDeadline_FinishesMaxDuration()
    {
        var policy = CreateAwake(Options(maxUtteranceSeconds: 5));

        var action = policy.OnLevel(-50, -40, Ms(5000));

        Assert.Equal(FinishAction("max-duration", "open chrome", "open chrome"), action);
        Assert.False(policy.IsAwake);
    }

    [Fact]
    public void OnPartial_Awake_AtMaxDeadline_FinishesMaxDuration()
    {
        var policy = CreateAwake(Options(maxUtteranceSeconds: 5));

        var action = policy.OnPartial("hey computer open chrome now", "", Ms(5000));

        Assert.Equal(FinishAction("max-duration", "open chrome now", "open chrome now"), action);
        Assert.False(policy.IsAwake);
    }

    [Fact]
    public void Tick_Awake_WhenBothDeadlinesPassed_ReportsEarliestSilence()
    {
        var policy = CreateAwake(Options(silenceSeconds: 3, maxUtteranceSeconds: 10));

        Assert.Equal(FinishAction("silence", "open chrome", "open chrome"), policy.Tick(Ms(10000)));
    }

    [Fact]
    public void Tick_Awake_WhenBothDeadlinesPassed_ReportsEarliestMaxDuration()
    {
        var policy = CreateAwake(Options(silenceSeconds: 10, maxUtteranceSeconds: 3));

        Assert.Equal(FinishAction("max-duration", "open chrome", "open chrome"), policy.Tick(Ms(10000)));
    }

    [Fact]
    public void Tick_Awake_WhenDeadlinesTie_ReportsSilence()
    {
        var policy = CreateAwake(Options(silenceSeconds: 5, maxUtteranceSeconds: 5));

        Assert.Equal(FinishAction("silence", "open chrome", "open chrome"), policy.Tick(Ms(5000)));
    }

    [Fact]
    public void Tick_Awake_MaxUtterance_AppliesToWakeOnly()
    {
        var policy = CreateAwake(Options(silenceSeconds: 60, maxUtteranceSeconds: 5), snapshot: "hey computer");

        Assert.Equal(NoAction(), policy.Tick(Ms(4999)));
        Assert.Equal(FinishAction("max-duration", "", ""), policy.Tick(Ms(5000)));
    }

    // ---------------------------------------------------------------- passive reset grace and mismatch

    [Fact]
    public void Tick_Passive_NoActivity_StaysNoneIndefinitely()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.Tick(T0));
        Assert.Equal(NoAction(), policy.Tick(Ms(1000)));
        Assert.Equal(NoAction(), policy.Tick(At(3600)));
        Assert.Equal(NoAction(), policy.Tick(At(86400)));
        Assert.Equal(NoAction(), policy.OnPartial("", "", At(86400)));
        Assert.Equal(NoAction(), policy.OnLevel(-60, -50, At(86400)));
        Assert.Equal(NoAction(), policy.Tick(At(86401)));
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
    }

    [Fact]
    public void Tick_Passive_MismatchText_CancelsAtResetGrace()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnPartial("hello there", "", T0));
        Assert.Equal(NoAction(), policy.Tick(Ms(9999)));

        var cancel = policy.Tick(Ms(10000));

        Assert.Equal(CancelAction(), cancel);
        Assert.Null(cancel.Command);
        Assert.Null(cancel.Caption);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Equal(NoAction(), policy.Tick(Ms(10001)));
    }

    [Fact]
    public void Tick_Passive_PrefixWithoutWake_CancelsAtResetGrace()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnPartial("hey", "", T0));
        Assert.Equal(NoAction(), policy.Tick(Ms(9999)));
        Assert.Equal(CancelAction(), policy.Tick(Ms(10000)));
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
    }

    [Fact]
    public void Tick_Passive_ResetTimer_IsMeasuredFromLastPartialChange()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnPartial("hello", "", T0));
        Assert.Equal(NoAction(), policy.OnPartial("hello there", "", At(5)));
        Assert.Equal(NoAction(), policy.Tick(Ms(14999)));
        Assert.Equal(CancelAction(), policy.Tick(Ms(15000)));
    }

    [Fact]
    public void OnPartial_Passive_UnchangedSnapshot_DoesNotResetResetTimer()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnPartial("hello", "", T0));
        Assert.Equal(NoAction(), policy.OnPartial("hello", "", At(5)));
        Assert.Equal(NoAction(), policy.Tick(Ms(9999)));
        Assert.Equal(CancelAction(), policy.Tick(Ms(10000)));
    }

    [Fact]
    public void OnPartial_Passive_ClearingSnapshot_CountsAsPartialChange()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnPartial("hey", "", T0));
        Assert.Equal(NoAction(), policy.OnPartial("", "", At(5)));
        Assert.False(policy.IsAwake);
        Assert.Equal(NoAction(), policy.Tick(Ms(14999)));
        Assert.Equal(CancelAction(), policy.Tick(Ms(15000)));
    }

    [Fact]
    public void OnPartial_Passive_NonVoiceFrames_DoNotResetResetTimer()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnPartial("hello", "", T0));
        Assert.Equal(NoAction(), policy.OnLevel(-60, -50, At(5)));
        Assert.Equal(NoAction(), policy.Tick(Ms(9999)));
        Assert.Equal(CancelAction(), policy.Tick(Ms(10000)));
    }

    [Fact]
    public void OnPartial_Mismatch_ResetAfterResetGrace_ThenNewWakeSucceeds()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnPartial("hello", "", T0));
        Assert.Equal(CancelAction(), policy.Tick(Ms(10000)));
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);

        // Latched until Reset: new wake text and further ticks are ignored.
        Assert.Equal(NoAction(), policy.OnPartial("hey computer open chrome", "", Ms(10001)));
        Assert.False(policy.IsAwake);
        Assert.Equal(NoAction(), policy.Tick(Ms(20000)));

        policy.Reset();
        var action = policy.OnPartial("hey computer open chrome", "", At(21));

        Assert.True(policy.IsAwake);
        Assert.Equal("open chrome", policy.Caption);
        Assert.Equal("open chrome", action.Caption);
        Assert.Equal(FinishAction("silence", "open chrome", "open chrome"), policy.Tick(At(24)));
    }

    [Fact]
    public void OnPartial_AfterCancelAndRestart_IsIgnoredUntilReset()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnPartial("hello", "", T0));
        Assert.Equal(CancelAction(), policy.Tick(Ms(10000)));

        Assert.Equal(NoAction(), policy.OnPartial("hey computer open chrome", "", Ms(10001)));
        Assert.Equal(NoAction(), policy.OnLevel(-50, -40, Ms(10002)));
        Assert.Equal(NoAction(), policy.Tick(Ms(10003)));
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);

        policy.Reset();
        Assert.Equal(HandsFreeActionKind.None, policy.OnPartial("hey computer open chrome", "", Ms(10004)).Kind);
        Assert.True(policy.IsAwake);
        Assert.Equal("open chrome", policy.Caption);
    }

    // ---------------------------------------------------------------- reset and idempotence

    [Fact]
    public void Reset_WhileAwake_ClearsStateAndAllowsNewWake()
    {
        var policy = CreateAwake();

        policy.Reset();

        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Equal(NoAction(), policy.Tick(At(100000)));

        var action = policy.OnPartial("hey computer lock pc", "", At(100001));

        Assert.True(policy.IsAwake);
        Assert.Equal("lock pc", policy.Caption);
        Assert.Equal("lock pc", action.Caption);
        Assert.Equal(FinishAction("silence", "lock pc", "lock pc"), policy.Tick(At(100004)));
    }

    [Fact]
    public void Reset_WhilePassiveAfterMismatch_ClearsMismatchAndActivity()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnPartial("hello", "", T0));
        policy.Reset();

        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Equal(NoAction(), policy.Tick(At(1000)));

        var action = policy.OnPartial("hey computer open chrome", "", At(1000));

        Assert.True(policy.IsAwake);
        Assert.Equal("open chrome", policy.Caption);
        Assert.Equal("open chrome", action.Caption);
    }

    [Fact]
    public void Reset_IsIdempotent_AndKeepsConfiguredOptions()
    {
        var policy = Create(Options(stop: "stop"));

        policy.Reset();
        policy.Reset();

        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Equal(HandsFreeActionKind.None, policy.OnPartial("hey computer open chrome", "", T0).Kind);
        Assert.Equal(FinishAction("stop-phrase", "open chrome", "open chrome"), policy.OnPartial("hey computer open chrome stop now", "", Ms(500)));

        policy.Reset();
        policy.Reset();

        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Equal(HandsFreeActionKind.None, policy.OnPartial("hey computer open chrome", "", Ms(1000)).Kind);
        Assert.True(policy.IsAwake);
        Assert.Equal("open chrome", policy.Caption);
    }

    [Fact]
    public void Reset_AfterFinish_ClearsCaptionAndAllowsReuse()
    {
        var policy = CreateAwake();

        Assert.Equal(FinishAction("silence", "open chrome", "open chrome"), policy.Tick(Ms(3000)));
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);

        policy.Reset();
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Equal(NoAction(), policy.Tick(At(100000)));

        Assert.Equal(HandsFreeActionKind.None, policy.OnPartial("hey computer lock pc", "", At(100001)).Kind);
        Assert.True(policy.IsAwake);
        Assert.Equal("lock pc", policy.Caption);
    }

    [Fact]
    public void Tick_AfterFinish_ReturnsNoneAndDoesNotRepeatAction()
    {
        var policy = CreateAwake();

        Assert.Equal(FinishAction("silence", "open chrome", "open chrome"), policy.Tick(Ms(3000)));
        Assert.Equal(NoAction(), policy.Tick(Ms(3000)));
        Assert.Equal(NoAction(), policy.Tick(Ms(3001)));
        Assert.Equal(NoAction(), policy.Tick(At(100000)));
        Assert.Equal(NoAction(), policy.OnPartial("hey computer other", "", At(100001)));
        Assert.Equal(NoAction(), policy.OnLevel(-50, -40, At(100002)));
        Assert.Equal(NoAction(), policy.OnLevel(-60, -50, At(100003)));
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
    }

    [Fact]
    public void OnPartial_RepeatedStop_FinishesOnlyOnce()
    {
        var policy = CreateAwake();

        Assert.Equal(FinishAction("stop-phrase", "open chrome", "open chrome"), policy.OnPartial("hey computer open chrome stop listening", "", Ms(500)));
        Assert.Equal(NoAction(), policy.OnPartial("hey computer open chrome stop listening", "", Ms(501)));
        Assert.Equal(NoAction(), policy.Tick(Ms(600)));
        Assert.Equal(NoAction(), policy.OnPartial("hey computer other", "", Ms(700)));

        policy.Reset();
        Assert.Equal(HandsFreeActionKind.None, policy.OnPartial("hey computer open chrome", "", Ms(1000)).Kind);
        Assert.Equal(FinishAction("stop-phrase", "open chrome", "open chrome"), policy.OnPartial("hey computer open chrome stop listening", "", Ms(1500)));
    }

    [Fact]
    public void Tick_RepeatedBeforeDeadline_IsIdempotent()
    {
        var policy = CreateAwake();

        Assert.Equal(NoAction(), policy.Tick(Ms(1000)));
        Assert.Equal(NoAction(), policy.Tick(Ms(2000)));
        Assert.Equal(NoAction(), policy.Tick(Ms(2999)));
        Assert.True(policy.IsAwake);
        Assert.Equal("open chrome", policy.Caption);

        Assert.Equal(FinishAction("silence", "open chrome", "open chrome"), policy.Tick(Ms(3000)));
        Assert.Equal(NoAction(), policy.Tick(Ms(3000)));
        Assert.Equal(NoAction(), policy.Tick(Ms(4000)));
    }

    [Fact]
    public void OnPartial_RepeatedSameSnapshot_IsIdempotentAndDoesNotResetSilenceTimer()
    {
        var policy = Create();

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None, "", null, "open chrome"), policy.OnPartial("hey computer open chrome", "", T0));
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None, "", null, "open chrome"), policy.OnPartial("hey computer open chrome", "", Ms(1000)));
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None, "", null, "open chrome"), policy.OnPartial("hey computer open chrome", "", Ms(2000)));

        // The snapshot never changed, so last activity is still T0.
        Assert.Equal(FinishAction("silence", "open chrome", "open chrome"), policy.Tick(Ms(3000)));
    }

    // ---------------------------------------------------------------- action fields and snapshot handling

    [Fact]
    public void OnLevel_NoneActions_UseDefaultFields()
    {
        var passive = Create();
        Assert.Equal(NoAction(), passive.OnLevel(-60, -50, T0));
        Assert.Equal(NoAction(), passive.OnLevel(-50, -40, At(1)));
        Assert.Equal(NoAction(), passive.Tick(Ms(1500)));

        var awake = CreateAwake();
        Assert.Equal(NoAction(), awake.OnLevel(-60, -50, Ms(1000)));
        Assert.Equal(NoAction(), awake.OnLevel(-50, -40, Ms(2000)));
        Assert.Equal(NoAction(), awake.Tick(Ms(2500)));
        Assert.True(awake.IsAwake);
    }

    [Fact]
    public void PassiveNoneActions_CarryNoCaptionOrCommand()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnPartial("hey", "", T0));
        Assert.Equal(NoAction(), policy.Tick(Ms(1000)));
        Assert.Equal(NoAction(), policy.OnLevel(-60, -50, Ms(1000)));
        Assert.Null(policy.OnPartial("hey", "", Ms(1000)).Caption);
    }

    [Fact]
    public void OnPartial_Awake_ContinuationSnapshotWithoutWake_UpdatesCaption()
    {
        var policy = Create();

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None, "", null, "open"), policy.OnPartial("hey computer open", "", T0));
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None, "", null, "open chrome"), policy.OnPartial("open chrome", "", Ms(500)));
        Assert.Equal("open chrome", policy.Caption);
        Assert.True(policy.IsAwake);

        var finish = policy.OnPartial("open chrome stop listening", "", Ms(1000));

        Assert.Equal(FinishAction("stop-phrase", "open chrome", "open chrome"), finish);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
    }

    [Fact]
    public void OnPartial_Awake_EmptySnapshot_ClearsCaptionAndResetsSilenceTimer()
    {
        var policy = CreateAwake();

        var action = policy.OnPartial("", "", Ms(1000));

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None, "", null, ""), action);
        Assert.True(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Equal(NoAction(), policy.Tick(Ms(3999)));
        Assert.Equal(FinishAction("silence", "", ""), policy.Tick(Ms(4000)));
    }

    // ---------------------------------------------------------------- ExtractFinal

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("open chrome")]
    [InlineData("stop listening")]
    [InlineData("please hey computer open chrome")]
    [InlineData("ambient chatter hey computer open chrome")]
    [InlineData("hey computeropen")]
    [InlineData("computer open chrome")]
    [InlineData("hey")]
    [InlineData("stop listening hey computer open chrome")]
    [InlineData("x hey computer open chrome")]
    [InlineData("hey there hey computer open chrome")]
    public void ExtractFinal_WithoutWakeAtAbsoluteStart_ReturnsNoWake(string? transcript)
    {
        var policy = Create();

        var result = policy.ExtractFinal(transcript);

        Assert.Equal(new HandsFreeCommandResult(false, "", "no-wake"), result);
        Assert.False(result.HasWake);
        Assert.Equal("", result.Command);
        Assert.Equal("no-wake", result.Reason);
    }

    [Theory]
    [InlineData("hey computer")]
    [InlineData("Hey Computer!")]
    [InlineData("  hey   computer  ")]
    [InlineData("hey computer ???")]
    [InlineData("Hey Computer,")]
    [InlineData("hey computer stop listening")]
    [InlineData("Hey Computer, stop listening!")]
    [InlineData("hey computer stop listening now")]
    [InlineData("hey computer stop listening to music")]
    [InlineData(",, hey computer")]
    public void ExtractFinal_WakeOnly_ReturnsEmptyWithHasWakeTrue(string transcript)
    {
        var policy = Create();

        var result = policy.ExtractFinal(transcript);

        Assert.Equal(new HandsFreeCommandResult(true, "", "empty"), result);
        Assert.True(result.HasWake);
        Assert.Equal("", result.Command);
        Assert.Equal("empty", result.Reason);
    }

    [Theory]
    [InlineData("Hey Computer, open Chrome!", "open chrome")]
    [InlineData("HEY COMPUTER open chrome", "open chrome")]
    [InlineData("hey computer   open   chrome", "open chrome")]
    [InlineData("hey computer open chrome!", "open chrome")]
    [InlineData("hey computer, can you please open Chrome?", "can you please open chrome")]
    [InlineData("Hey Computer, lock my computer please.", "lock my computer please")]
    [InlineData("hey computer open chrome, please", "open chrome please")]
    [InlineData("hey computer open chrome & steam", "open chrome and steam")]
    [InlineData("hey computer computer", "computer")]
    [InlineData("hey computer open Chrome stop listening", "open chrome")]
    [InlineData("Hey Computer, open Chrome. Stop listening!", "open chrome")]
    [InlineData("hey computer open chrome stop listening now", "open chrome")]
    [InlineData("hey computer open chrome stop listening to music", "open chrome")]
    [InlineData("hey computer open stop listening chrome", "open")]
    [InlineData("hey computer open Chrome, stop listening please.", "open chrome")]
    [InlineData("hey computer stoplistening app", "stoplistening app")]
    [InlineData("hey computer open stop listeningx", "open stop listeningx")]
    [InlineData("hey computer open chrome stop", "open chrome stop")]
    public void ExtractFinal_ReturnsNormalizedRemainderCutAtStopPhrase(string transcript, string expectedCommand)
    {
        var policy = Create();

        var result = policy.ExtractFinal(transcript);

        Assert.Equal(new HandsFreeCommandResult(true, expectedCommand, "ok"), result);
        Assert.True(result.HasWake);
        Assert.Equal("ok", result.Reason);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!!")]
    [InlineData("  , .  ")]
    public void ExtractFinal_StopPhraseDisabled_KeepsStopWordsInCommand(string stop)
    {
        var policy = Create(Options(stop: stop));

        Assert.Equal(new HandsFreeCommandResult(true, "stop listening now", "ok"), policy.ExtractFinal("hey computer stop listening now"));
        Assert.Equal(new HandsFreeCommandResult(true, "open chrome stop", "ok"), policy.ExtractFinal("hey computer open chrome stop"));
    }

    [Fact]
    public void ExtractFinal_BareStopConfiguredExactly_CutsAtStop()
    {
        var policy = Create(Options(stop: "stop"));

        Assert.Equal(new HandsFreeCommandResult(true, "open chrome", "ok"), policy.ExtractFinal("hey computer open chrome stop now"));
        Assert.Equal(new HandsFreeCommandResult(true, "", "empty"), policy.ExtractFinal("hey computer stop"));
        Assert.Equal(new HandsFreeCommandResult(true, "open chrome stoplistening", "ok"), policy.ExtractFinal("hey computer open chrome stoplistening"));
    }

    [Fact]
    public void ExtractFinal_StopPhraseInsideWakeText_IsIgnored()
    {
        var policy = Create(Options(wake: "hey stop", stop: "stop"));

        Assert.Equal(new HandsFreeCommandResult(true, "open chrome", "ok"), policy.ExtractFinal("hey stop open chrome"));
        Assert.Equal(new HandsFreeCommandResult(true, "", "empty"), policy.ExtractFinal("hey stop stop"));
    }

    [Fact]
    public void ExtractFinal_StopPhraseFromOptions_IsNormalized()
    {
        var policy = Create(Options(stop: "  Stop,   LISTENING!  "));

        Assert.Equal(new HandsFreeCommandResult(true, "open chrome", "ok"), policy.ExtractFinal("Hey Computer, open Chrome. Stop listening!"));
    }

    [Fact]
    public void ExtractFinal_IsPureAndDoesNotAffectLiveState()
    {
        var awake = CreateAwake();

        Assert.Equal(new HandsFreeCommandResult(true, "lock my computer", "ok"), awake.ExtractFinal("hey computer lock my computer"));
        Assert.True(awake.IsAwake);
        Assert.Equal("open chrome", awake.Caption);
        Assert.Equal(NoAction(), awake.Tick(Ms(2999)));
        Assert.Equal(FinishAction("silence", "open chrome", "open chrome"), awake.Tick(Ms(3000)));

        var passive = Create();

        Assert.Equal(new HandsFreeCommandResult(true, "open chrome", "ok"), passive.ExtractFinal("hey computer open chrome"));
        Assert.False(passive.IsAwake);
        Assert.Equal("", passive.Caption);
        Assert.Equal(NoAction(), passive.Tick(At(100000)));
    }

    [Fact]
    public void ExtractFinal_ParsesCleanFinalTranscript_EvenWhenLiveAttemptMismatched()
    {
        var policy = Create();

        Assert.Equal(NoAction(), policy.OnPartial("hello", "", T0));
        Assert.Equal(new HandsFreeCommandResult(true, "open chrome", "ok"), policy.ExtractFinal("Hey Computer, open Chrome."));
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Equal(NoAction(), policy.Tick(Ms(2000)));
    }
}
