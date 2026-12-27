using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.54 natural attention-word variants for wake phrases that begin with an attention word: "hey computer"
/// also wakes as "okay computer", "ok computer", "hi computer" and "hello computer" by replacing the opening
/// attention word before the same core phrase. Strict keeps the core exact; filler words, a bare core and a
/// doubled attention word do not wake. Wakes not starting with an attention word keep their existing rules.
/// </summary>
public class HandsFreePolicyWakeAttentionVariantTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 27, 5, 0, 0, TimeSpan.Zero);

    private static DateTimeOffset Ms(double milliseconds) => T0.AddMilliseconds(milliseconds);

    private static HandsFreeOptions Options(string wake = "hey computer", string sensitivity = "strict", string stop = "stop listening") =>
        new(wake, stop, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(10), WakeSensitivity: sensitivity);

    private static HandsFreePolicy Create(string wake = "hey computer", string sensitivity = "strict") =>
        new(Options(wake, sensitivity));

    // ------------------------------------------------------------------ default wake "hey computer"

    [Theory]
    [InlineData("hey computer open chrome", "open chrome", false)]
    [InlineData("Hey, Computer! Open Chrome.", "open chrome", false)]
    [InlineData("okay computer open chrome", "open chrome", true)]
    [InlineData("Okay, Computer: open Chrome!", "open chrome", true)]
    [InlineData("OK COMPUTER open chrome", "open chrome", true)]
    [InlineData("ok computer open chrome", "open chrome", true)]
    [InlineData("hi computer open chrome", "open chrome", true)]
    [InlineData("Hi, computer. Open chrome?", "open chrome", true)]
    [InlineData("hello computer open chrome", "open chrome", true)]
    [InlineData("Hello, Computer! Open Chrome.", "open chrome", true)]
    [InlineData("HELLO COMPUTER open chrome", "open chrome", true)]
    [InlineData("okay computer", "", true)]
    [InlineData("Hi, computer!", "", true)]
    [InlineData("hello computer???", "", true)]
    public void OnPartial_AttentionWordVariants_WakeAndStripAttentionWordAndCore(string transcript, string expectedCaption, bool expectedLeadIn)
    {
        var policy = Create();

        var action = policy.OnPartial(transcript, "", T0);

        Assert.True(policy.IsAwake);
        Assert.Equal(expectedCaption, policy.Caption);
        Assert.Equal(expectedCaption, action.Caption);
        Assert.Equal(HandsFreeActionKind.None, action.Kind);
        Assert.Equal(expectedLeadIn, policy.LastWakeMatchedLeadIn);
        Assert.False(policy.LastWakeMatchedFuzzy);
        Assert.False(policy.LastWakeMatchedPrefixFamily);
    }

    [Theory]
    [InlineData("hey computer open chrome", "open chrome", false, "ok")]
    [InlineData("okay computer open chrome", "open chrome", true, "ok")]
    [InlineData("OK, Computer: open Chrome!", "open chrome", true, "ok")]
    [InlineData("ok computer open chrome", "open chrome", true, "ok")]
    [InlineData("Hi, computer!", "", true, "empty")]
    [InlineData("Hello, Computer! open chrome stop listening now", "open chrome", true, "ok")]
    [InlineData("Okay computer stop listening", "", true, "empty")]
    public void ExtractFinal_AttentionWordVariants_MatchAtStartWithLeadInButNotFuzzyOrFamily(string transcript, string expectedCommand, bool expectedLeadIn, string expectedReason)
    {
        var policy = Create();

        var result = policy.ExtractFinal(transcript, out var fuzzy, out var leadIn, out var family);

        Assert.Equal(new HandsFreeCommandResult(true, expectedCommand, expectedReason), result);
        Assert.Equal(expectedLeadIn, leadIn);
        Assert.False(fuzzy);
        Assert.False(family);
    }

    [Theory]
    [InlineData("hey computer", "hey computer", false)]
    [InlineData("hey computer", "okay computer", true)]
    [InlineData("hey computer", "ok computer", true)]
    [InlineData("hey computer", "hi computer", true)]
    [InlineData("hey computer", "hello computer", true)]
    [InlineData("hey hex", "hey hex", false)]
    [InlineData("hey hex", "okay hex", true)]
    [InlineData("hey hex", "ok hex", true)]
    [InlineData("hey hex", "hi hex", true)]
    [InlineData("hey hex", "hello hex", true)]
    public void ExactAttentionVariants_AreNeverFuzzyOrPrefixFamily_InAnySensitivity(string wake, string phrase, bool expectedLeadIn)
    {
        foreach (var sensitivity in new[] { "strict", "balanced", "broad" })
        {
            var policy = Create(wake, sensitivity);

            var action = policy.OnPartial(phrase + " open chrome", "", T0);

            Assert.True(policy.IsAwake, wake + "/" + sensitivity);
            Assert.Equal("open chrome", action.Caption);
            Assert.Equal(expectedLeadIn, policy.LastWakeMatchedLeadIn);
            Assert.False(policy.LastWakeMatchedFuzzy, wake + "/" + sensitivity);
            Assert.False(policy.LastWakeMatchedPrefixFamily, wake + "/" + sensitivity);
        }
    }

    // ------------------------------------------------------------------ short core "hey hex"

    [Theory]
    [InlineData("hey hex open notepad", "open notepad", false)]
    [InlineData("okay hex open notepad", "open notepad", true)]
    [InlineData("Ok, hex: open Notepad!", "open notepad", true)]
    [InlineData("hi hex open notepad", "open notepad", true)]
    [InlineData("Hello, Hex! open notepad", "open notepad", true)]
    [InlineData("hi hex", "", true)]
    public void OnPartial_ShortCoreAttentionWordVariants_WakeAndStrip(string transcript, string expectedCaption, bool expectedLeadIn)
    {
        var policy = Create("hey hex");

        var action = policy.OnPartial(transcript, "", T0);

        Assert.True(policy.IsAwake);
        Assert.Equal(expectedCaption, policy.Caption);
        Assert.Equal(expectedCaption, action.Caption);
        Assert.Equal(expectedLeadIn, policy.LastWakeMatchedLeadIn);
        Assert.False(policy.LastWakeMatchedFuzzy);
        Assert.False(policy.LastWakeMatchedPrefixFamily);
    }

    [Theory]
    [InlineData("hey hex open notepad", "open notepad", false)]
    [InlineData("okay hex open notepad", "open notepad", true)]
    [InlineData("OK, Hex: open Notepad!", "open notepad", true)]
    [InlineData("hello hex", "", true)]
    public void ExtractFinal_ShortCoreAttentionWordVariants_MatchAtStart(string transcript, string expectedCommand, bool expectedLeadIn)
    {
        var policy = Create("hey hex");

        var result = policy.ExtractFinal(transcript, out var fuzzy, out var leadIn, out var family);

        Assert.Equal(expectedCommand.Length == 0 ? "empty" : "ok", result.Reason);
        Assert.True(result.HasWake);
        Assert.Equal(expectedCommand, result.Command);
        Assert.Equal(expectedLeadIn, leadIn);
        Assert.False(fuzzy);
        Assert.False(family);
    }

    // ------------------------------------------------------------------ strict negatives

    [Theory]
    [InlineData("hey computer", "computer open chrome")]
    [InlineData("hey computer", "computer")]
    [InlineData("hey computer", "um computer open chrome")]
    [InlineData("hey computer", "uh computer open chrome")]
    [InlineData("hey computer", "so computer open chrome")]
    [InlineData("hey computer", "hey hey computer open chrome")]
    [InlineData("hey computer", "okay okay computer open chrome")]
    [InlineData("hey computer", "hi hi computer open chrome")]
    [InlineData("hey computer", "hello hello computer open chrome")]
    [InlineData("hey computer", "hey okay computer open chrome")]
    [InlineData("hey computer", "okay hi computer open chrome")]
    [InlineData("hey computer", "okay computor open chrome")]
    [InlineData("hey computer", "hi computor open chrome")]
    [InlineData("hey computer", "hello computerx open chrome")]
    [InlineData("hey computer", "ok computerx open chrome")]
    [InlineData("hey computer", "hey computerx open chrome")]
    [InlineData("hey computer", "okay computerx open chrome")]
    [InlineData("hey computer", "okay computeropen chrome")]
    [InlineData("hey computer", "okay compute open chrome")]
    [InlineData("hey hex", "hex open notepad")]
    [InlineData("hey hex", "um hex open notepad")]
    [InlineData("hey hex", "uh hex open notepad")]
    [InlineData("hey hex", "so hex open notepad")]
    [InlineData("hey hex", "hey hey hex open notepad")]
    [InlineData("hey hex", "okay okay hex open notepad")]
    [InlineData("hey hex", "hey okay hex open notepad")]
    [InlineData("hey hex", "okay hexs open notepad")]
    [InlineData("hey hex", "okay hexes open notepad")]
    [InlineData("hey hex", "hi hexa open notepad")]
    [InlineData("hey hex", "hello hexed open notepad")]
    [InlineData("hey hex", "okay hexopen notepad")]
    public void Strict_BareCoreFillerDoubleAttentionAndCoreMismatch_DoNotWake(string wake, string transcript)
    {
        var policy = Create(wake);

        var action = policy.OnPartial(transcript, "", T0);

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), action);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        var final = policy.ExtractFinal(transcript);
        Assert.Equal(new HandsFreeCommandResult(false, "", "no-wake"), final);
    }

    [Fact]
    public void DoubleAttention_IsNotAWake_ButExistingLeadInBeforeTheFullWakeStillWorks()
    {
        foreach (var sensitivity in new[] { "strict", "balanced", "broad" })
        {
            var doubled = Create("hey computer", sensitivity);
            Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), doubled.OnPartial("hey hey computer open chrome", "", T0));
            Assert.False(doubled.IsAwake, sensitivity);
            Assert.Equal(new HandsFreeCommandResult(false, "", "no-wake"), doubled.ExtractFinal("hey hey computer open chrome"));
        }

        // Existing documented behavior: an allowed lead-in before the configured full wake still matches.
        var withLeadIn = Create();
        var action = withLeadIn.OnPartial("okay, hey computer, open chrome", "", T0);
        Assert.True(withLeadIn.IsAwake);
        Assert.Equal("open chrome", action.Caption);
        Assert.True(withLeadIn.LastWakeMatchedLeadIn);
    }

    // ------------------------------------------------------------------ partials wait for the core phrase

    [Theory]
    [InlineData("okay")]
    [InlineData("ok")]
    [InlineData("hi")]
    [InlineData("hello")]
    public void OnPartial_AttentionVariantPartials_WaitForCoreWithoutMismatch_ThenWake(string attention)
    {
        var policy = Create();
        var partials = new[] { attention, attention + " c", attention + " comp", attention + " compute" };
        var milliseconds = 0.0;
        foreach (var partial in partials)
        {
            Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial(partial, "", Ms(milliseconds)));
            Assert.False(policy.IsAwake, partial);
            Assert.False(policy.HasMismatch, partial);
            milliseconds += 100;
        }

        var action = policy.OnPartial(attention + " computer open chrome", "", Ms(milliseconds));

        Assert.True(policy.IsAwake);
        Assert.Equal("open chrome", action.Caption);
        Assert.Equal("open chrome", policy.Caption);
        Assert.True(policy.LastWakeMatchedLeadIn);
        Assert.False(policy.LastWakeMatchedFuzzy);
    }

    [Fact]
    public void OnPartial_ShortCoreAttentionVariantPartial_WaitsForCoreThenWakes()
    {
        var policy = Create("hey hex");

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial("okay he", "", T0));
        Assert.False(policy.IsAwake);
        Assert.False(policy.HasMismatch);

        var action = policy.OnPartial("okay hex open notepad", "", Ms(200));

        Assert.True(policy.IsAwake);
        Assert.Equal("open notepad", action.Caption);
        Assert.True(policy.LastWakeMatchedLeadIn);
        Assert.False(policy.LastWakeMatchedFuzzy);
    }

    // ------------------------------------------------------------------ stop phrase / punctuation

    [Theory]
    [InlineData("okay computer open chrome stop listening", "open chrome")]
    [InlineData("Hi, computer! open chrome, stop listening please.", "open chrome")]
    [InlineData("hello computer stop listening", "")]
    public void OnPartial_AttentionVariant_StopPhraseStillCutsCommand(string transcript, string expectedCommand)
    {
        var policy = Create();

        var action = policy.OnPartial(transcript, "", T0);

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.Finish, "stop-phrase", expectedCommand, expectedCommand), action);
        Assert.False(policy.IsAwake);
    }

    [Fact]
    public void OnPartial_AttentionVariant_IgnoresSpacesAndPunctuationInsideTheCorePhrase()
    {
        var policy = Create("hey pc");

        var action = policy.OnPartial("Okay, P.C. open brave", "", T0);

        Assert.True(policy.IsAwake);
        Assert.Equal("open brave", action.Caption);
        Assert.True(policy.LastWakeMatchedLeadIn);
        Assert.False(policy.LastWakeMatchedFuzzy);
        Assert.False(policy.LastWakeMatchedPrefixFamily);
    }

    // ------------------------------------------------------------------ non-strict core tolerance

    [Theory]
    [InlineData("balanced", "okay computor open chrome")]
    [InlineData("balanced", "hi computor open chrome")]
    [InlineData("balanced", "hello computerx open chrome")]
    [InlineData("balanced", "ok computerxx open chrome")]
    [InlineData("broad", "okay computor open chrome")]
    [InlineData("broad", "hi computor open chrome")]
    [InlineData("broad", "hello computerx open chrome")]
    [InlineData("broad", "ok computerxx open chrome")]
    public void NonStrict_AttentionVariantCoreNearHomophones_WakeWithLeadInAndFuzzy(string sensitivity, string transcript)
    {
        var policy = Create("hey computer", sensitivity);

        var action = policy.OnPartial(transcript, "", T0);

        Assert.True(policy.IsAwake);
        Assert.Equal("open chrome", action.Caption);
        Assert.True(policy.LastWakeMatchedLeadIn);
        Assert.True(policy.LastWakeMatchedFuzzy);
        Assert.False(policy.LastWakeMatchedPrefixFamily);
    }

    [Theory]
    [InlineData("balanced", "okay computr open chrome")]
    [InlineData("balanced", "hi computr open chrome")]
    [InlineData("balanced", "okay computeropen chrome")]
    [InlineData("balanced", "hello computr open chrome")]
    [InlineData("broad", "okay computeropen chrome")]
    [InlineData("broad", "hi computr open chrome")]
    public void NonStrict_AttentionVariantCoreDroppedOrGluedLetters_DoNotWake(string sensitivity, string transcript)
    {
        var policy = Create("hey computer", sensitivity);

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial(transcript, "", T0));
        Assert.False(policy.IsAwake);
    }

    [Fact]
    public void Balanced_ShortCoreAttentionVariant_AllowsOneEditButNotTwo()
    {
        var fuzzy = Create("hey hex", "balanced");
        var action = fuzzy.OnPartial("okay hexa open notepad", "", T0);
        Assert.True(fuzzy.IsAwake);
        Assert.Equal("open notepad", action.Caption);
        Assert.True(fuzzy.LastWakeMatchedLeadIn);
        Assert.True(fuzzy.LastWakeMatchedFuzzy);
        Assert.False(fuzzy.LastWakeMatchedPrefixFamily);

        var twoEdits = Create("hey hex", "balanced");
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), twoEdits.OnPartial("okay hexes open notepad", "", T0));
        Assert.False(twoEdits.IsAwake);
    }

    [Fact]
    public void Broad_ShortCoreAttentionVariant_UsesCorePrefixFamily()
    {
        var policy = Create("hey hex", "broad");

        var action = policy.OnPartial("okay hexes open notepad", "", T0);

        Assert.True(policy.IsAwake);
        Assert.Equal("open notepad", action.Caption);
        Assert.True(policy.LastWakeMatchedLeadIn);
        Assert.True(policy.LastWakeMatchedFuzzy);
        Assert.True(policy.LastWakeMatchedPrefixFamily);

        var tooLong = Create("hey hex", "broad");
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), tooLong.OnPartial("okay hexadecimal open notepad", "", T0));
        Assert.False(tooLong.IsAwake);
    }

    [Fact]
    public void ExtractFinal_Balanced_AttentionVariantFuzzyCore_ReportsLeadInAndFuzzy()
    {
        var policy = Create("hey computer", "balanced");

        var result = policy.ExtractFinal("Okay, computor: open Chrome!", out var fuzzy, out var leadIn, out var family);

        Assert.Equal(new HandsFreeCommandResult(true, "open chrome", "ok"), result);
        Assert.True(leadIn);
        Assert.True(fuzzy);
        Assert.False(family);
    }

    // ------------------------------------------------------------------ awake, retry, embedded and salvage

    [Fact]
    public void OnPartial_AttentionVariants_EmbeddedRetryAndRollingSnapshots_StripCorrectly()
    {
        var retry = Create();
        var first = retry.OnPartial("okay computer open chrome hi computer play music", "", T0);
        Assert.True(retry.IsAwake);
        Assert.Equal("play music", first.Caption);
        Assert.Equal("play music", retry.Caption);
        Assert.True(retry.LastWakeMatchedLeadIn);

        var fromExact = Create();
        Assert.Equal("play music", fromExact.OnPartial("hey computer open chrome hello computer play music", "", T0).Caption);
        Assert.False(fromExact.LastWakeMatchedLeadIn);

        var repeated = Create();
        Assert.Equal("play music", repeated.OnPartial("okay computer hi computer play music", "", T0).Caption);

        var rolling = Create();
        Assert.Equal("play spotify", rolling.OnPartial("hey computer play spotify", "", T0).Caption);
        var next = rolling.OnPartial("play spotify hi computer play spotify", "", Ms(300));
        Assert.Equal("play spotify", next.Caption);
        Assert.Equal("play spotify", rolling.Caption);
    }

    [Fact]
    public void OnPartial_AwakeSnapshotStartingWithAttentionVariant_StripsAttentionWordAndCore()
    {
        var policy = Create();

        Assert.Equal("open chrome", policy.OnPartial("hey computer open chrome", "", T0).Caption);
        Assert.Equal("open chrome", policy.OnPartial("okay computer open chrome", "", Ms(200)).Caption);
        Assert.Equal("play music", policy.OnPartial("hi computer play music", "", Ms(400)).Caption);
        Assert.Equal("play music", policy.OnPartial("play music", "", Ms(600)).Caption);
        Assert.Equal("open chrome", policy.OnPartial("okay computer hi computer open chrome", "", Ms(800)).Caption);
        Assert.True(policy.IsAwake);
    }

    [Fact]
    public void OnPartial_TrailingAttentionVariant_IsTrimmedAsARetryCue()
    {
        var alias = Create();
        var action = alias.OnPartial("okay computer play spotify okay computer", "", T0);
        Assert.True(alias.IsAwake);
        Assert.Equal("play spotify", action.Caption);
        Assert.Equal("play spotify", alias.Caption);

        var exact = Create();
        Assert.Equal("open chrome", exact.OnPartial("hey computer open chrome hi computer", "", T0).Caption);

        var final = Create();
        Assert.Equal(new HandsFreeCommandResult(true, "play music", "ok"),
            final.ExtractFinal("hey computer play music hello computer"));
        Assert.Equal(new HandsFreeCommandResult(true, "play music", "ok"),
            final.ExtractFinal("ok computer play music okay computer"));
    }

    [Fact]
    public void NonStrict_TrailingFuzzyAttentionVariant_IsOnlyTrimmedWhenItIsTheSessionsMatchedVariant()
    {
        var fromExact = Create("hey computer", "balanced");
        var kept = fromExact.OnPartial("hey computer open chrome hi computor", "", T0);
        Assert.True(fromExact.IsAwake);
        Assert.Equal("open chrome hi computor", kept.Caption);

        var fromFuzzy = Create("hey computer", "balanced");
        var trimmed = fromFuzzy.OnPartial("hi computor play music hi computor", "", T0);
        Assert.True(fromFuzzy.IsAwake);
        Assert.Equal("play music", trimmed.Caption);
    }

    [Fact]
    public void ExtractFinal_AwakeSession_EmbeddedAttentionVariant_DropsAmbientPrefix()
    {
        var policy = Create();
        Assert.Equal("open chrome", policy.OnPartial("okay computer open chrome", "", T0).Caption);
        var finish = policy.Tick(Ms(3000));
        Assert.Equal(HandsFreeActionKind.Finish, finish.Kind);
        Assert.Equal("open chrome", finish.Caption);

        Assert.Equal(new HandsFreeCommandResult(true, "open chrome", "ok"),
            policy.ExtractFinal("ambient chatter hi computer open chrome", finish.Caption));
        Assert.Equal(new HandsFreeCommandResult(true, "open chrome", "ok"),
            policy.ExtractFinal("hello there okay computer open chrome", finish.Caption));
        Assert.Equal(new HandsFreeCommandResult(true, "open chrome", "ok"),
            policy.ExtractFinal("open chrome", finish.Caption));
        Assert.Equal(new HandsFreeCommandResult(true, "play music", "ok"),
            policy.ExtractFinal("ambient chatter hi computer open chrome hello computer play music", finish.Caption));
    }

    [Fact]
    public void ExtractFinal_PassiveSession_AttentionVariantAfterAmbient_IsNoWake()
    {
        var policy = Create();

        Assert.Equal(new HandsFreeCommandResult(false, "", "no-wake"), policy.ExtractFinal("ambient chatter okay computer open chrome"));
        Assert.Equal(new HandsFreeCommandResult(false, "", "no-wake"), policy.ExtractFinal("please hi computer open chrome"));
        Assert.Equal(new HandsFreeCommandResult(false, "", "no-wake"), policy.ExtractFinal("computer open chrome"));
    }

    // ------------------------------------------------------------------ regression: non-attention wakes

    [Theory]
    [InlineData("bot", "hey bot open chrome", "open chrome", true)]
    [InlineData("bot", "okay bot open chrome", "open chrome", true)]
    [InlineData("bot", "hi bot open chrome", "open chrome", true)]
    [InlineData("bot", "um bot open chrome", "open chrome", true)]
    [InlineData("bot", "so bot open chrome", "open chrome", true)]
    [InlineData("bot", "bot open chrome", "open chrome", false)]
    [InlineData("rev", "hey rev open notepad", "open notepad", true)]
    [InlineData("rev", "hello rev open notepad", "open notepad", true)]
    [InlineData("rev", "rev open notepad", "open notepad", false)]
    public void ExistingLeadIns_ForWakeNotStartingWithAttentionWord_StillWork(string wake, string transcript, string expectedCaption, bool expectedLeadIn)
    {
        var policy = Create(wake);

        var action = policy.OnPartial(transcript, "", T0);

        Assert.True(policy.IsAwake);
        Assert.Equal(expectedCaption, action.Caption);
        Assert.Equal(expectedLeadIn, policy.LastWakeMatchedLeadIn);
        Assert.False(policy.LastWakeMatchedFuzzy);
        Assert.False(policy.LastWakeMatchedPrefixFamily);
    }

    [Fact]
    public void WakeThatIsOnlyAnAttentionWord_DoesNotGainAliasVariants()
    {
        var policy = Create("hey");

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial("okay open chrome", "", T0));
        Assert.False(policy.IsAwake);

        var action = policy.OnPartial("okay hey open chrome", "", Ms(200));
        Assert.True(policy.IsAwake);
        Assert.Equal("open chrome", action.Caption);
        Assert.True(policy.LastWakeMatchedLeadIn);
    }
}
