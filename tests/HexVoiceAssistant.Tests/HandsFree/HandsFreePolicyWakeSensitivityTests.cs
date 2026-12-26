using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.48 wake precision modes for the short wake phrase "bot" (the reported real-world over-detection case):
/// Strict (default) accepts only the exact normalized phrase ("bot" / "hey bot"), Balanced adds the old fuzzy
/// near-homophone tolerance but no prefix family, Broad is the old fuzzy + prefix-family behaviour.
/// </summary>
public class HandsFreePolicyWakeSensitivityTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 18, 5, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset Ms(double milliseconds) => T0.AddMilliseconds(milliseconds);

    private static HandsFreeOptions Options(string wake = "bot", string sensitivity = "strict") =>
        new(wake, "stop listening", TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(10), WakeSensitivity: sensitivity);

    // ---------------------------------------------------------------- Strict: exact only

    [Theory]
    [InlineData("both")]
    [InlineData("bots")]
    [InlineData("bottle")]
    [InlineData("bottom")]
    [InlineData("bother")]
    [InlineData("botany")]
    [InlineData("not")]
    [InlineData("but")]
    [InlineData("bought")]
    [InlineData("boot")]
    [InlineData("both open chrome")]
    [InlineData("bots open chrome")]
    [InlineData("bottle open chrome")]
    [InlineData("bottom open chrome")]
    [InlineData("bother open chrome")]
    [InlineData("not open chrome")]
    [InlineData("but open chrome")]
    [InlineData("bought open chrome")]
    public void Strict_DoesNotWake_ForCloseSpellingsOrLookAlikeWords_WhenWakeIsBot(string transcript)
    {
        var policy = new HandsFreePolicy(Options());

        var action = policy.OnPartial(transcript, "", T0);

        Assert.Equal(HandsFreeActionKind.None, action.Kind);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.False(policy.LastWakeMatchedFuzzy);
        // The same text is rejected by the final/base-final path too.
        var final = policy.ExtractFinal(transcript);
        Assert.False(final.HasWake);
        Assert.Equal("no-wake", final.Reason);
    }

    [Theory]
    [InlineData("bot", "", "empty")]
    [InlineData("Bot!", "", "empty")]
    [InlineData("BOT", "", "empty")]
    [InlineData("hey bot", "", "empty")]
    [InlineData("Hey, Bot!", "", "empty")]
    [InlineData("bot open chrome", "open chrome", "ok")]
    [InlineData("hey bot open chrome", "open chrome", "ok")]
    [InlineData("hey, bot: open Chrome.", "open chrome", "ok")]
    [InlineData("okay bot what is 12 times 8", "what is 12 times 8", "ok")]
    [InlineData("so bot open notepad", "open notepad", "ok")]
    public void Strict_Wakes_OnTheExactNormalizedPhrase_WithOptionalLeadIn(string transcript, string expectedCommand, string expectedReason)
    {
        var policy = new HandsFreePolicy(Options());
        var final = policy.ExtractFinal(transcript);

        Assert.True(final.HasWake);
        Assert.Equal(expectedCommand, final.Command);
        Assert.Equal(expectedReason, final.Reason);

        var action = policy.OnPartial(transcript, "", T0);
        if (expectedCommand.Length == 0)
        {
            Assert.True(policy.IsAwake);
            Assert.Equal("", policy.Caption);
            Assert.Equal(HandsFreeActionKind.None, action.Kind);
        }
        else
        {
            Assert.True(policy.IsAwake);
            Assert.Equal(expectedCommand, policy.Caption);
            Assert.Equal(HandsFreeActionKind.None, action.Kind);
        }
    }

    [Fact]
    public void Strict_FlagsExactAndLeadInMatches_WithoutFuzzyOrFamily()
    {
        var exact = new HandsFreePolicy(Options());
        exact.OnPartial("bot open chrome", "", T0);
        Assert.True(exact.IsAwake);
        Assert.False(exact.LastWakeMatchedFuzzy);
        Assert.False(exact.LastWakeMatchedLeadIn);
        Assert.False(exact.LastWakeMatchedPrefixFamily);
        Assert.Equal("strict", exact.WakeSensitivity);

        var leadIn = new HandsFreePolicy(Options());
        leadIn.OnPartial("hey bot open chrome", "", T0);
        Assert.True(leadIn.IsAwake);
        Assert.False(leadIn.LastWakeMatchedFuzzy);
        Assert.True(leadIn.LastWakeMatchedLeadIn);
        Assert.False(leadIn.LastWakeMatchedPrefixFamily);
    }

    [Fact]
    public void Strict_WaitsOnAProperPrefix_ThenWakesOnTheCompletedPhrase()
    {
        var policy = new HandsFreePolicy(Options());

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial("bo", "", T0));
        Assert.False(policy.IsAwake);
        Assert.False(policy.HasMismatch);
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None, "", null, "open chrome"), policy.OnPartial("bot open chrome", "", Ms(200)));
        Assert.True(policy.IsAwake);
        Assert.Equal("open chrome", policy.Caption);
    }

    [Fact]
    public void Strict_AfterWake_KeepsCommandWordsIncludingLookAlikes_AndHandlesRepeatedWakeRetry()
    {
        var reverse = new HandsFreePolicy(Options());
        reverse.OnPartial("bot reverse camera", "", T0);
        Assert.True(reverse.IsAwake);
        Assert.Equal("reverse camera", reverse.Caption);

        var repeated = new HandsFreePolicy(Options());
        repeated.OnPartial("bot bot open chrome", "", T0);
        Assert.True(repeated.IsAwake);
        Assert.Equal("open chrome", repeated.Caption);

        var retry = new HandsFreePolicy(Options());
        retry.OnPartial("bot open chrome bot open chrome", "", T0);
        Assert.True(retry.IsAwake);
        Assert.Equal("open chrome", retry.Caption);
    }

    [Fact]
    public void Strict_ExtractFinal_AwakeSession_FindsAnEmbeddedExactWake_ButNotALookAlike()
    {
        var policy = new HandsFreePolicy(Options());

        var exact = policy.ExtractFinal("ambient chatter bot open chrome", "open chrome");
        Assert.True(exact.HasWake);
        Assert.Equal("open chrome", exact.Command);

        // "both" is not the wake in Strict; no embedded wake is found, so the post-wake final text is used as-is.
        var lookalike = policy.ExtractFinal("ambient chatter both open chrome", "ambient chatter both open chrome");
        Assert.True(lookalike.HasWake);
        Assert.Equal("ambient chatter both open chrome", lookalike.Command);
    }

    // ---------------------------------------------------------------- Balanced: old fuzzy, no prefix family

    [Theory]
    [InlineData("both", true, "open chrome")]
    [InlineData("bots", true, "open chrome")]
    [InlineData("bothe open chrome", false, "")]
    [InlineData("bottle open chrome", false, "")]
    [InlineData("bottom open chrome", false, "")]
    [InlineData("bother open chrome", false, "")]
    public void Balanced_AllowsFuzzyCloseSpellings_ButNotTheShortWakePrefixFamily(string transcript, bool wakes, string expectedCaption)
    {
        var policy = new HandsFreePolicy(Options(sensitivity: "balanced"));
        var full = transcript.EndsWith("open chrome", StringComparison.Ordinal) ? transcript : transcript + " open chrome";

        policy.OnPartial(full, "", T0);

        Assert.Equal(wakes, policy.IsAwake);
        if (wakes)
        {
            Assert.Equal(expectedCaption, policy.Caption);
            Assert.True(policy.LastWakeMatchedFuzzy);
            Assert.False(policy.LastWakeMatchedPrefixFamily);
        }
        else
        {
            Assert.Equal("", policy.Caption);
            var final = policy.ExtractFinal(full);
            Assert.False(final.HasWake);
        }
    }

    [Fact]
    public void Balanced_DoesNotUseTheShortWakePrefixFamily_ForRev()
    {
        var policy = new HandsFreePolicy(Options(wake: "rev", sensitivity: "balanced"));
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial("Reverend open notepad", "", T0));
        Assert.False(policy.IsAwake);
        Assert.False(policy.ExtractFinal("Reverend open notepad").HasWake);

        // Old fuzzy tolerance still applies in Balanced: "Red" (one substitution) wakes "rev".
        var fuzzy = new HandsFreePolicy(Options(wake: "rev", sensitivity: "balanced"));
        fuzzy.OnPartial("Red open notepad", "", T0);
        Assert.True(fuzzy.IsAwake);
        Assert.True(fuzzy.LastWakeMatchedFuzzy);
        Assert.False(fuzzy.LastWakeMatchedPrefixFamily);
        Assert.Equal("open notepad", fuzzy.Caption);
    }

    // ---------------------------------------------------------------- Broad: old fuzzy + prefix family

    [Theory]
    [InlineData("both open chrome")]
    [InlineData("bots open chrome")]
    [InlineData("bottle open chrome")]
    [InlineData("bottom open chrome")]
    [InlineData("bother open chrome")]
    [InlineData("botany open chrome")]
    public void Broad_StillAcceptsFuzzyAndLookAlikeWords_AsTheOldBehaviour(string transcript)
    {
        var policy = new HandsFreePolicy(Options(sensitivity: "broad"));

        policy.OnPartial(transcript, "", T0);

        Assert.True(policy.IsAwake);
        Assert.Equal("open chrome", policy.Caption);
        Assert.Equal("broad", policy.WakeSensitivity);
    }

    [Fact]
    public void Broad_UsesTheShortWakePrefixFamily_ForRev()
    {
        var policy = new HandsFreePolicy(Options(wake: "rev", sensitivity: "broad"));

        policy.OnPartial("Reverend open notepad", "", T0);

        Assert.True(policy.IsAwake);
        Assert.True(policy.LastWakeMatchedFuzzy);
        Assert.True(policy.LastWakeMatchedPrefixFamily);
        Assert.Equal("open notepad", policy.Caption);
    }

    // ---------------------------------------------------------------- default + compatibility

    [Fact]
    public void DirectOptionsDefault_KeepsTheLegacyBroadBehaviour_WhilePersistedSettingDefaultsStrict()
    {
        // Low-level direct construction keeps Broad so existing policy tests/callers are unchanged.
        var direct = new HandsFreeOptions("bot", "stop listening", TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(10));
        Assert.Equal("broad", direct.WakeSensitivity);
        var legacyPolicy = new HandsFreePolicy(direct);
        legacyPolicy.OnPartial("bottle open chrome", "", T0);
        Assert.True(legacyPolicy.IsAwake);

        // Production/runner options come from the persisted setting, which defaults to Strict.
        var fromSettings = HandsFreeRunner.OptionsFromSettings(new AppSettings { WakePhrase = "bot" });
        Assert.Equal("strict", fromSettings.WakeSensitivity);
        Assert.True(fromSettings.IgnoreSpeakerAudio);
        var runnerDefault = new HandsFreePolicy(fromSettings);
        Assert.Equal(HandsFreeActionKind.None, runnerDefault.OnPartial("bottle open chrome", "", T0).Kind);
        Assert.False(runnerDefault.IsAwake);
        runnerDefault.OnPartial("bot open chrome", "", Ms(200));
        Assert.True(runnerDefault.IsAwake);
        Assert.Equal("open chrome", runnerDefault.Caption);
        Assert.Equal("strict", runnerDefault.WakeSensitivity);
    }

    [Fact]
    public void UnknownOptionSensitivity_KeepsTheLegacyBroadDefault()
    {
        var policy = new HandsFreePolicy(Options(sensitivity: "nonsense"));
        Assert.Equal("broad", policy.WakeSensitivity);
        policy.OnPartial("bottle open chrome", "", T0);
        Assert.True(policy.IsAwake);
    }
}
