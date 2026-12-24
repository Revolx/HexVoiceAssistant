using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.43 wake-word robustness for the local hands-free path: fuzzy near-homophones at the start (1 edit for
/// short wakes, 2 for longer ones), common attention lead-ins ("hey rev", "okay rev", ...), both on live
/// partials and final extraction, plus the raised cold-start reset grace and the primed-awake continuation
/// used after a wake-only base final transcript.
/// </summary>
public class HandsFreePolicyWakeRobustnessTests
{
    private const string Rev = "rev";
    private const string Stop = "stop listening";
    private static readonly DateTimeOffset T0 = new(2026, 12, 18, 5, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset Ms(double milliseconds) => T0.AddMilliseconds(milliseconds);

    private static HandsFreeOptions Options(string wake = Rev, string stop = Stop, double silenceSeconds = 3, double resetSeconds = 10) =>
        new(wake, stop, TimeSpan.FromSeconds(silenceSeconds), TimeSpan.FromSeconds(resetSeconds));

    private static HandsFreePolicy Create(string wake = Rev, double silenceSeconds = 3, double resetSeconds = 10) =>
        new(Options(wake: wake, silenceSeconds: silenceSeconds, resetSeconds: resetSeconds));

    // ------------------------------------------------------------------ fuzzy short wake ("rev")

    [Theory]
    [InlineData("Red, open notepad.")]
    [InlineData("Ref open notepad")]
    [InlineData("Rav, open notepad")]
    [InlineData("Revs open notepad")]
    [InlineData("Reff open notepad")]
    [InlineData("Revv open notepad")]
    [InlineData("REV open notepad")]
    public void OnPartial_ShortWakeNearHomophones_WakeAndStripTheMatchedWord(string transcript)
    {
        var policy = Create();

        var action = policy.OnPartial(transcript, "", T0);

        Assert.True(policy.IsAwake);
        Assert.Equal("open notepad", policy.Caption);
        Assert.Equal("open notepad", action.Caption);
        Assert.Equal(HandsFreeActionKind.None, action.Kind);
    }

    [Theory]
    [InlineData("Red")]
    [InlineData("Rev")]
    [InlineData("Revs.")]
    [InlineData("Reff")]
    public void OnPartial_ShortWakeVariantOnly_WakesWithEmptyCaption(string transcript)
    {
        var policy = Create();

        var action = policy.OnPartial(transcript, "", T0);

        Assert.True(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None, "", null, ""), action);
    }

    [Theory]
    [InlineData("Red, open notepad.", "open notepad", true)]
    [InlineData("Ref open notepad", "open notepad", true)]
    [InlineData("Rav open notepad", "open notepad", true)]
    [InlineData("Revs open notepad", "open notepad", true)]
    [InlineData("Reff open notepad", "open notepad", true)]
    [InlineData("REV open notepad", "open notepad", false)]
    [InlineData("Rev. Stop listening!", "", false)]
    public void ExtractFinal_ShortWakeNearHomophones_MatchAtStart(string transcript, string expectedCommand, bool expectedFuzzy)
    {
        var policy = Create();

        var result = policy.ExtractFinal(transcript, out var fuzzy, out var leadIn);

        Assert.Equal(new HandsFreeCommandResult(true, expectedCommand, expectedCommand.Length == 0 ? "empty" : "ok"), result);
        Assert.Equal(expectedFuzzy, fuzzy);
        Assert.False(leadIn);
    }

    [Theory]
    [InlineData("open notepad")]
    [InlineData("really open notepad")]
    [InlineData("revelation open notepad")]
    [InlineData("the rev open notepad")]
    [InlineData("please rev open notepad")]
    [InlineData("ambient rev open notepad")]
    [InlineData("what time is it")]
    [InlineData("computer open notepad")]
    [InlineData("re open notepad")] // dropping a letter from the wake never matches
    [InlineData("rest open notepad")]
    [InlineData("ever open notepad")]
    [InlineData("x rev open notepad")] // a stray short token before the wake is not swallowed
    public void OnPartial_UnrelatedOrDroppedLetterSpeech_DoesNotWake(string transcript)
    {
        var policy = Create();

        var action = policy.OnPartial(transcript, "", T0);

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), action);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Equal(new HandsFreeCommandResult(false, "", "no-wake"), policy.ExtractFinal(transcript));
    }

    // ------------------------------------------------------------------ attention lead-ins

    [Theory]
    [InlineData("Hey Rev, open notepad.")]
    [InlineData("Okay rev, open notepad")]
    [InlineData("ok rev open notepad")]
    [InlineData("Hi rev open notepad")]
    [InlineData("Hello, Rev. Open notepad!")]
    [InlineData("Um, rev, open notepad")]
    [InlineData("uh rev open notepad")]
    [InlineData("So rev open notepad")]
    [InlineData("Hey Red, open notepad")]
    [InlineData("Okay, so rev — open notepad")]
    public void OnPartial_AttentionLeadIns_WakeAndStripLeadInAndWake(string transcript)
    {
        var policy = Create();

        var action = policy.OnPartial(transcript, "", T0);

        Assert.True(policy.IsAwake);
        Assert.Equal("open notepad", policy.Caption);
        Assert.Equal("open notepad", action.Caption);
        Assert.True(policy.LastWakeMatchedLeadIn);
    }

    [Theory]
    [InlineData("Hey Rev", false)]
    [InlineData("Hey, Red.", true)]
    [InlineData("Okay rev", false)]
    [InlineData("um rev", false)]
    public void OnPartial_LeadInWakeOnly_WakesWithEmptyCaption(string transcript, bool expectedFuzzy)
    {
        var policy = Create();

        var action = policy.OnPartial(transcript, "", T0);

        Assert.True(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.True(policy.LastWakeMatchedLeadIn);
        Assert.Equal(expectedFuzzy, policy.LastWakeMatchedFuzzy);
    }

    [Theory]
    [InlineData("Hey Rev, open notepad.", "open notepad", true, false)]
    [InlineData("Okay rev open notepad", "open notepad", true, false)]
    [InlineData("Hello, Red! Open notepad.", "open notepad", true, true)]
    [InlineData("Hey Rev", "", true, false)]
    [InlineData("rev open notepad", "open notepad", false, false)]
    public void ExtractFinal_AttentionLeadIns_MatchAtStart(string transcript, string expectedCommand, bool expectedLeadIn, bool expectedFuzzy)
    {
        var policy = Create();

        var result = policy.ExtractFinal(transcript, out var fuzzy, out var leadIn);

        Assert.Equal(expectedCommand, result.Command);
        Assert.True(result.HasWake);
        Assert.Equal(expectedLeadIn, leadIn);
        Assert.Equal(expectedFuzzy, fuzzy);
    }

    [Theory]
    [InlineData("hey there open notepad")]
    [InlineData("hello there open notepad")]
    [InlineData("okay open notepad")]
    [InlineData("so open notepad")]
    [InlineData("um open notepad")]
    [InlineData("hello")]
    [InlineData("uh")]
    public void OnPartial_LeadInAloneOrFollowedByNonWake_DoesNotWake(string transcript)
    {
        var policy = Create();

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial(transcript, "", T0));
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        // A lead-in on its own waits; non-wake words after it latch a mismatch, cancelled after the reset grace.
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.CancelAndRestart, "no-wake"), policy.Tick(Ms(10000)));
    }

    [Fact]
    public void OnPartial_WakeThatStartsWithLeadIn_MatchesWithoutDoubleLeadIn()
    {
        var direct = Create("hey computer");
        var directAction = direct.OnPartial("hey computer open chrome", "", T0);
        Assert.True(direct.IsAwake);
        Assert.Equal("open chrome", directAction.Caption);
        Assert.False(direct.LastWakeMatchedLeadIn);
        Assert.False(direct.LastWakeMatchedFuzzy);

        var withLeadIn = Create("hey computer");
        var action = withLeadIn.OnPartial("okay, hey computer, open chrome", "", T0);
        Assert.True(withLeadIn.IsAwake);
        Assert.Equal("open chrome", action.Caption);
        Assert.True(withLeadIn.LastWakeMatchedLeadIn);

        // "hello, hey computer ..." is accepted through the lead-in rule; the wake's own "hey" is not stripped twice.
        var hello = Create("hey computer");
        Assert.Equal("open chrome", hello.OnPartial("hello, hey computer open chrome", "", T0).Caption);
        Assert.True(hello.IsAwake);
        Assert.True(hello.LastWakeMatchedLeadIn);

        // "hey hey computer" is not a wake.
        var doubled = Create("hey computer");
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), doubled.OnPartial("hey hey computer open chrome", "", T0));
        Assert.False(doubled.IsAwake);
    }

    // ------------------------------------------------------------------ fuzzy longer wake ("hey computer")

    [Theory]
    [InlineData("hey computor open chrome", "open chrome", true)]
    [InlineData("Hey, Computor! open Chrome", "open chrome", true)]
    [InlineData("hay computer open chrome", "open chrome", true)]
    [InlineData("they computer open chrome", "open chrome", true)] // one extra leading letter
    [InlineData("hey computerx open chrome", "open chrome", true)] // one extra trailing letter
    [InlineData("hey computerxx open chrome", "open chrome", true)] // two extra letters for a longer wake
    [InlineData("hey compuuter open chrome", "open chrome", true)] // doubled letter counts as one edit
    [InlineData("hey computer open chrome", "open chrome", false)]
    public void OnPartial_LongerWake_FuzzyTolerance(string transcript, string expectedCaption, bool expectedFuzzy)
    {
        var policy = Create("hey computer");

        var action = policy.OnPartial(transcript, "", T0);

        Assert.True(policy.IsAwake);
        Assert.Equal(expectedCaption, action.Caption);
        Assert.Equal(expectedFuzzy, policy.LastWakeMatchedFuzzy);
        Assert.False(policy.LastWakeMatchedLeadIn);
    }

    [Theory]
    [InlineData("hey computeropen chrome")]
    [InlineData("hey computr open chrome")]
    [InlineData("hey compute open chrome")]
    [InlineData("hey computerxopen chrome")]
    [InlineData("please hey computer open chrome")]
    public void OnPartial_LongerWake_DoesNotWakeForDroppedOrGluedLetters(string transcript)
    {
        var policy = Create("hey computer");

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial(transcript, "", T0));
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
    }

    [Fact]
    public void OnPartial_ExactWake_ReportsNoFuzzyOrLeadInMetadata()
    {
        var policy = Create();
        policy.OnPartial("rev open notepad", "", T0);
        Assert.True(policy.IsAwake);
        Assert.False(policy.LastWakeMatchedFuzzy);
        Assert.False(policy.LastWakeMatchedLeadIn);
    }

    [Fact]
    public void WakeUnderThreeLetters_IsExactOnly_NoFuzzy()
    {
        var fuzzy = Create("go");
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), fuzzy.OnPartial("do open notepad", "", T0));
        Assert.False(fuzzy.IsAwake);

        var exact = Create("go");
        Assert.Equal("open notepad", exact.OnPartial("go open notepad", "", T0).Caption);
        Assert.True(exact.IsAwake);
    }

    // ------------------------------------------------------------------ waiting prefixes, mismatch latch

    [Fact]
    public void OnPartial_LeadInAndFuzzyPrefixes_WaitWithoutLatchingMismatch()
    {
        var policy = Create("rev");
        var prefixes = new[] { "h", "he", "hel", "hello", "hey", "hey r", "hey re", "r", "re", "ok", "o" };
        var milliseconds = 0.0;
        foreach (var prefix in prefixes)
        {
            Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial(prefix, "", Ms(milliseconds)));
            Assert.False(policy.IsAwake, prefix);
            milliseconds += 100;
        }

        var action = policy.OnPartial("hey red open notepad", "", Ms(milliseconds));

        Assert.True(policy.IsAwake);
        Assert.Equal("open notepad", action.Caption);
        Assert.True(policy.LastWakeMatchedLeadIn);
        Assert.True(policy.LastWakeMatchedFuzzy);
    }

    [Fact]
    public void OnPartial_LeadInPrefixThenJunk_LatchesMismatchUntilReset()
    {
        var policy = Create("rev");
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial("hel", "", T0));
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial("hel x rev open notepad", "", Ms(100)));
        // 0.45: a later snapshot that starts with the wake recovers (see the recovery tests below). A snapshot
        // that still does not start with the wake keeps the attempt latched until the reset grace.
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial("x rev open notepad", "", Ms(200)));
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.CancelAndRestart, "no-wake"), policy.Tick(Ms(10300)));
    }

    // ------------------------------------------------------------------ awake stripping, stop phrase, salvage

    [Theory]
    [InlineData("Hey Rev, open notepad", "open notepad")]
    [InlineData("Red open notepad", "open notepad")]
    [InlineData("Rev open notepad", "open notepad")]
    public void OnPartial_Awake_TolerantWakeStillInSnapshot_IsStripped(string snapshot, string expectedCaption)
    {
        var policy = Create();
        policy.OnPartial("Hey Rev", "", T0);
        Assert.True(policy.IsAwake);

        var action = policy.OnPartial(snapshot, "", Ms(200));

        Assert.Equal(expectedCaption, policy.Caption);
        Assert.Equal(expectedCaption, action.Caption);
    }

    [Fact]
    public void OnPartial_Awake_ContinuationWithoutWake_IsCaption()
    {
        var policy = Create();
        policy.OnPartial("Hey Rev, open", "", T0);
        Assert.Equal("open", policy.Caption);

        var action = policy.OnPartial("open notepad", "", Ms(200));

        Assert.Equal("open notepad", action.Caption);
        Assert.Equal("open notepad", policy.Caption);
    }

    [Theory]
    [InlineData("Hey Rev, open notepad, stop listening.")]
    [InlineData("Red open notepad stop listening")]
    public void OnPartial_TolerantWake_StopPhraseStillCutsAtStop(string transcript)
    {
        var policy = Create();

        var action = policy.OnPartial(transcript, "", T0);

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.Finish, "stop-phrase", "open notepad", "open notepad"), action);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
    }

    [Fact]
    public void ExtractFinal_AwakeSession_EmbeddedLeadInAndFuzzyWake_DropsAmbientPrefix()
    {
        var policy = Create();
        policy.OnPartial("hey rev open notepad", "", T0);
        var finish = policy.Tick(Ms(3000));
        Assert.Equal(HandsFreeActionKind.Finish, finish.Kind);
        Assert.Equal("open notepad", finish.Caption);

        var result = policy.ExtractFinal("ambient chatter hey red open notepad", finish.Caption);

        Assert.Equal(new HandsFreeCommandResult(true, "open notepad", "ok"), result);
    }

    [Fact]
    public void ExtractFinal_Strict_StillRejectsWakeAfterUnrelatedAmbientSpeech()
    {
        var policy = Create();

        Assert.Equal(new HandsFreeCommandResult(false, "", "no-wake"), policy.ExtractFinal("ambient chatter hey rev open notepad"));
        Assert.Equal(new HandsFreeCommandResult(false, "", "no-wake"), policy.ExtractFinal("please hey rev open notepad"));
        Assert.Equal(new HandsFreeCommandResult(false, "", "no-wake"), policy.ExtractFinal("hey there rev open notepad"));
    }

    // ------------------------------------------------------------------ cold-start reset grace

    [Fact]
    public void ColdStart_FirstPartialAfterModelLoadDelay_StillWakes()
    {
        // The first tiny partial can arrive ~1.4 s after a short "rev" while the old 1.2 s reset grace would
        // already have discarded the attempt. With the runner's raised 2.5 s grace the primary wake still wins.
        var policy = Create(resetSeconds: 2.5);
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnLevel(-25, -10, T0));
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnLevel(-25, -10, Ms(400)));
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.Tick(Ms(1500)));

        var action = policy.OnPartial("Red open notepad", "", Ms(1600));

        Assert.True(policy.IsAwake);
        Assert.Equal("open notepad", action.Caption);
        Assert.Equal(HandsFreeActionKind.None, policy.Tick(Ms(2000)).Kind);
    }

    [Fact]
    public void ColdStart_VoiceOnly_StillCancelsAfterTheRaisedGrace()
    {
        var policy = Create(resetSeconds: 2.5);
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnLevel(-25, -10, T0));
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.Tick(Ms(2499)));
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.CancelAndRestart, "no-wake"), policy.Tick(Ms(2500)));
    }

    // ------------------------------------------------------------------ primed awake (wake-only base final)

    [Fact]
    public void WakeWithoutText_AcceptsCommandWithoutWake_AfterFirstCommandGrace()
    {
        var policy = Create(silenceSeconds: 3);
        policy.WakeWithoutText(T0, TimeSpan.FromSeconds(3));

        Assert.True(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        // Before the first command word the normal 3 s silence grace must not end the primed session.
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.Tick(Ms(1000)));

        var action = policy.OnPartial("open notepad", "", Ms(1200));
        Assert.Equal("open notepad", action.Caption);
        Assert.True(policy.IsAwake);

        // Once command text is heard the normal silence grace applies again.
        Assert.Equal(
            new HandsFreeAction(HandsFreeActionKind.Finish, "silence", "open notepad", "open notepad"),
            policy.Tick(Ms(4200)));
    }

    [Fact]
    public void WakeWithoutText_NoCommand_FinishesAfterFirstCommandGrace()
    {
        var policy = Create(silenceSeconds: 3);
        policy.WakeWithoutText(T0, TimeSpan.FromSeconds(3));

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.Tick(Ms(2999)));
        var finish = policy.Tick(Ms(3000));

        Assert.Equal(HandsFreeActionKind.Finish, finish.Kind);
        Assert.Equal("silence", finish.Reason);
        Assert.Equal("", finish.Command);
        Assert.False(policy.IsAwake);
    }

    [Fact]
    public void WakeWithoutText_WakeOnlyPartial_KeepsWaitingForCommandUntilGrace()
    {
        var policy = Create(silenceSeconds: 3);
        policy.WakeWithoutText(T0, TimeSpan.FromSeconds(3));

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None, "", null, ""), policy.OnPartial("rev", "", Ms(500)));
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.Tick(Ms(3000)));
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.Finish, "silence", "", ""), policy.Tick(Ms(3500)));
    }

    [Fact]
    public void WakeWithoutText_ResetReturnsToPassiveListening()
    {
        var policy = Create(silenceSeconds: 3);
        policy.WakeWithoutText(T0, TimeSpan.FromSeconds(3));
        policy.Reset();

        Assert.False(policy.IsAwake);
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.Tick(Ms(1000)));
        Assert.False(policy.IsAwake);
    }

    // ------------------------------------------------------------------ 0.45: mismatch recovery

    [Fact]
    public void OnPartial_MismatchThenWakeStartSnapshot_Recovers()
    {
        var policy = Create();
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial("right", "", T0));
        Assert.True(policy.HasMismatch);
        Assert.False(policy.IsAwake);

        var action = policy.OnPartial("Rev, open notepad.", "", Ms(300));

        Assert.True(policy.IsAwake);
        Assert.False(policy.HasMismatch);
        Assert.Equal("open notepad", policy.Caption);
        Assert.Equal("open notepad", action.Caption);
        Assert.Equal(HandsFreeActionKind.None, action.Kind);
    }

    [Fact]
    public void OnPartial_GarbageFirstPartialThenCleanWakeStart_Recovers()
    {
        // The user's 0.44 log: tiny.en's first partial is a junk fragment and used to latch the mismatch until
        // the base final. A later snapshot that starts with the wake now recovers immediately.
        var policy = Create();
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial("Right.", "", T0));
        Assert.True(policy.HasMismatch);
        Assert.False(policy.IsAwake);

        var action = policy.OnPartial("Rev open notepad", "", Ms(500));

        Assert.True(policy.IsAwake);
        Assert.False(policy.HasMismatch);
        Assert.Equal("open notepad", action.Caption);
    }

    [Fact]
    public void OnPartial_MismatchAfterAmbientPrefix_RecoversOnlyWhenSnapshotItselfStartsWithWake()
    {
        var policy = Create();
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial("hello there", "", T0));
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial("hello there rev open notepad", "", Ms(200)));
        Assert.False(policy.IsAwake);
        Assert.True(policy.HasMismatch);

        var action = policy.OnPartial("Rev open notepad", "", Ms(600));

        Assert.True(policy.IsAwake);
        Assert.False(policy.HasMismatch);
        Assert.Equal("open notepad", action.Caption);
        Assert.Equal("open notepad", policy.Caption);
    }

    [Fact]
    public void OnPartial_RecoveredWake_IgnoresEarlierAmbientText()
    {
        var policy = Create();
        policy.OnPartial("hello there", "", T0);
        var action = policy.OnPartial("rev open notepad", "", Ms(300));
        Assert.Equal("open notepad", action.Caption);
        Assert.Equal("open notepad", policy.Caption);

        var finish = policy.Tick(Ms(3300));
        Assert.Equal(HandsFreeActionKind.Finish, finish.Kind);
        Assert.Equal("open notepad", finish.Command);
        // Final salvage drops the ambient prefix through the embedded wake.
        Assert.Equal(new HandsFreeCommandResult(true, "open notepad", "ok"), policy.ExtractFinal("hello there rev open notepad", finish.Caption));
    }

    // ------------------------------------------------------------------ 0.45: short-wake prefix family

    [Theory]
    [InlineData("Reverend open notepad")]
    [InlineData("Reverend, open notepad.")]
    [InlineData("Revrent open notepad")]
    [InlineData("Review open notepad")]
    [InlineData("Reverse open notepad")]
    public void OnPartial_ShortWakePrefixFamily_Wakes(string transcript)
    {
        var policy = Create();

        var action = policy.OnPartial(transcript, "", T0);

        Assert.True(policy.IsAwake);
        Assert.Equal("open notepad", policy.Caption);
        Assert.Equal("open notepad", action.Caption);
        Assert.True(policy.LastWakeMatchedFuzzy);
        Assert.True(policy.LastWakeMatchedPrefixFamily);
    }

    [Theory]
    [InlineData("revelation open notepad")]
    [InlineData("revolution open notepad")]
    [InlineData("reverently open notepad")]
    [InlineData("reviewing open notepad")]
    [InlineData("reverendx open notepad")]
    public void OnPartial_ShortWakePrefixFamily_DoesNotOverreach(string transcript)
    {
        var policy = Create();

        var action = policy.OnPartial(transcript, "", T0);

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), action);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
    }

    [Fact]
    public void ExtractFinal_PrefixFamilyWithRepeats_StripsToCommand()
    {
        var policy = Create();

        var result = policy.ExtractFinal("Reverend Reverend play spotify Reverend play spotify", out var fuzzy, out var leadIn, out var family);

        Assert.Equal(new HandsFreeCommandResult(true, "play spotify", "ok"), result);
        Assert.True(fuzzy);
        Assert.False(leadIn);
        Assert.True(family);
    }

    // ------------------------------------------------------------------ 0.45: repeated wake words and retry boundaries

    [Theory]
    [InlineData("rev rev open notepad", "open notepad")]
    [InlineData("Rev. Rev. Rev. Open notepad.", "open notepad")]
    [InlineData("rev reff open notepad", "open notepad")]
    [InlineData("Reverend Reverend Open Notepad.", "open notepad")]
    [InlineData("Reverend Red. Open Notepad.", "open notepad")]
    public void OnPartial_RepeatedLeadingWakeWords_AreStripped(string transcript, string expectedCaption)
    {
        var policy = Create();

        var action = policy.OnPartial(transcript, "", T0);

        Assert.True(policy.IsAwake);
        Assert.Equal(expectedCaption, policy.Caption);
        Assert.Equal(expectedCaption, action.Caption);
        Assert.Equal(new HandsFreeCommandResult(true, expectedCaption, "ok"), policy.ExtractFinal(transcript));
    }

    [Theory]
    [InlineData("Rev play spotify rev play spotify", "play spotify")]
    [InlineData("Rev, play Spotify. Rev, play Spotify.", "play spotify")]
    [InlineData("Rev spotify rev play spotify", "play spotify")]
    [InlineData("Hey rev play spotify hey rev play spotify", "play spotify")]
    [InlineData("Rev play spotify rev play spotify rev", "play spotify")]
    [InlineData("Rev play spotify rev", "play spotify")]
    [InlineData("Reverend play spotify Reverend play spotify", "play spotify")]
    [InlineData("Rev play spotify rev open calculator rev play spotify", "play spotify")]
    public void OnPartial_RetryBoundaries_KeepTextAfterLastWake(string transcript, string expectedCaption)
    {
        var policy = Create();

        var action = policy.OnPartial(transcript, "", T0);

        Assert.True(policy.IsAwake);
        Assert.Equal(expectedCaption, policy.Caption);
        Assert.Equal(expectedCaption, action.Caption);
        Assert.Equal(new HandsFreeCommandResult(true, expectedCaption, "ok"), policy.ExtractFinal(transcript));
    }

    [Fact]
    public void OnPartial_RetryThenStopPhrase_StillFinishesWithPreStopCommand()
    {
        var policy = Create();

        var action = policy.OnPartial("rev play spotify rev play spotify stop listening", "", T0);

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.Finish, "stop-phrase", "play spotify", "play spotify"), action);
        Assert.False(policy.IsAwake);
    }

    [Fact]
    public void OnPartial_RetryAfterStopPhrase_IsIgnored()
    {
        var policy = Create();

        var action = policy.OnPartial("rev open notepad stop listening rev play spotify", "", T0);

        Assert.Equal(HandsFreeActionKind.Finish, action.Kind);
        Assert.Equal("open notepad", action.Command);
    }

    [Fact]
    public void OnPartial_FuzzyNearHomophoneInsideCommand_IsNotARetryBoundary()
    {
        var policy = Create();

        policy.OnPartial("rev open red dead redemption", "", T0);

        Assert.Equal("open red dead redemption", policy.Caption);
    }

    [Fact]
    public void OnPartial_Awake_RollingSnapshotWithRetry_CaptionUsesLastWakeBoundary()
    {
        var policy = Create();
        policy.OnPartial("rev play spotify", "", T0);
        Assert.Equal("play spotify", policy.Caption);

        // The wake slid out of the 3 s rolling partial window; the later wake token is still a retry boundary.
        var action = policy.OnPartial("play spotify rev play spotify", "", Ms(300));

        Assert.Equal("play spotify", action.Caption);
        Assert.Equal("play spotify", policy.Caption);
    }

    [Fact]
    public void OnPartial_Awake_ExactWakeThenReverseCommand_KeepsReverse()
    {
        var policy = Create();
        var first = policy.OnPartial("rev reverse camera", "", T0);
        Assert.Equal("reverse camera", first.Caption);

        // Wake slid out of the rolling window: "reverse" is command text, not a prefix-family wake.
        var next = policy.OnPartial("reverse camera", "", Ms(300));

        Assert.Equal("reverse camera", next.Caption);
        Assert.Equal("reverse camera", policy.Caption);
    }

    [Fact]
    public void ExtractFinal_AwakeSession_EmbeddedLatestRetryBoundary_Wins()
    {
        var policy = Create(silenceSeconds: 10);
        policy.OnPartial("rev play spotify", "", T0);
        var finish = policy.Tick(Ms(10000));
        Assert.Equal(HandsFreeActionKind.Finish, finish.Kind);

        var result = policy.ExtractFinal("ambient chatter rev play spotify rev play spotify", finish.Caption);

        Assert.Equal(new HandsFreeCommandResult(true, "play spotify", "ok"), result);
    }
}
