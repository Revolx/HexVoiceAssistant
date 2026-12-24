using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// Tolerant wake matching for a wake phrase such as the default "hey pc": spaces inside the matched
/// prefix are ignored, so "Hey, P.C.", "hey p c" and "heypc" all wake, while a longer word such as
/// "heypcopen" must not. The matched spelling is stripped from the command.
/// </summary>
public class HandsFreePolicyWakeToleranceTests
{
    private const string Wake = "hey pc";
    private const string Stop = "stop listening";

    private static readonly DateTimeOffset T0 = new(2026, 12, 18, 5, 0, 0, TimeSpan.Zero);

    private static DateTimeOffset Ms(double milliseconds) => T0.AddMilliseconds(milliseconds);

    private static HandsFreeOptions Options(string wake = Wake, string stop = Stop) =>
        new(wake, stop, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(10));

    [Theory]
    [InlineData("Hey, P.C. open brave")]
    [InlineData("hey p c open brave")]
    [InlineData("heypc open brave")]
    [InlineData("HEY P C open brave")]
    [InlineData("Hey P.C., open Brave!")]
    [InlineData("heypc, open brave")]
    public void OnPartial_PcWakeSpellingVariants_WakeAndStripMatchedWake(string transcript)
    {
        var policy = new HandsFreePolicy(Options());

        var action = policy.OnPartial(transcript, "", T0);

        Assert.True(policy.IsAwake);
        Assert.Equal("open brave", policy.Caption);
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None, "", null, "open brave"), action);
    }

    [Theory]
    [InlineData("Hey, P.C.")]
    [InlineData("hey p c")]
    [InlineData("heypc")]
    [InlineData("hey pc")]
    public void OnPartial_PcWakeOnlySpellingVariants_WakeWithEmptyCaption(string transcript)
    {
        var policy = new HandsFreePolicy(Options());

        var action = policy.OnPartial(transcript, "", T0);

        Assert.True(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None, "", null, ""), action);
    }

    [Theory]
    // Longer words that merely start with the wake ("heypcopen", "heypcbrave") must not wake. One extra
    // letter ("heypcx", "heypco", "hey pcx", "hey p cx") is a fuzzy near miss and is covered by
    // HandsFreePolicyWakeRobustnessTests.
    [InlineData("heypcopen brave")]
    [InlineData("heypcbrave")]
    [InlineData("hey p copen brave")]
    public void OnPartial_LongerWordAfterCompactWake_DoesNotWake(string transcript)
    {
        var policy = new HandsFreePolicy(Options());

        var action = policy.OnPartial(transcript, "", T0);

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), action);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
    }

    [Fact]
    public void OnPartial_CompactWakePrefixes_WaitWithoutWaking_ThenTolerantWakeMatches()
    {
        var policy = new HandsFreePolicy(Options());
        var prefixes = new[] { "h", "he", "hey", "hey p", "heyp" };

        foreach (var prefix in prefixes)
        {
            Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial(prefix, "", T0));
            Assert.False(policy.IsAwake, prefix);
            Assert.Equal("", policy.Caption);
        }

        var action = policy.OnPartial("Hey, P.C. open brave", "", Ms(500));

        Assert.True(policy.IsAwake);
        Assert.Equal("open brave", policy.Caption);
        Assert.Equal("open brave", action.Caption);
        Assert.Equal(HandsFreeActionKind.None, action.Kind);
    }

    [Fact]
    public void OnPartial_PrefixThenLongerWordAfterCompactWake_LatchesMismatch()
    {
        var policy = new HandsFreePolicy(Options());

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial("heyp", "", T0));
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial("heypcopen brave", "", Ms(200)));
        // 0.45: a later snapshot that starts with the wake recovers; this one still leads with the merged word.
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial("heypcopen brave again", "", Ms(400)));

        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.CancelAndRestart, "no-wake"), policy.Tick(Ms(10400)));
    }

    [Fact]
    public void OnPartial_Awake_TolerantWakeStillInLaterSnapshot_IsStripped()
    {
        var policy = new HandsFreePolicy(Options());

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial("hey p", "", T0));
        Assert.False(policy.IsAwake);

        var wakeOnly = policy.OnPartial("Hey, P.C.", "", Ms(100));

        Assert.True(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None, "", null, ""), wakeOnly);

        var action = policy.OnPartial("Hey, P.C. open brave", "", Ms(200));

        Assert.True(policy.IsAwake);
        Assert.Equal("open brave", policy.Caption);
        Assert.Equal("open brave", action.Caption);
    }

    [Fact]
    public void OnPartial_TolerantWake_StopPhraseStillCutsAtStop()
    {
        var policy = new HandsFreePolicy(Options());

        var action = policy.OnPartial("Hey, P.C. open brave, stop listening please.", "", T0);

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.Finish, "stop-phrase", "open brave", "open brave"), action);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
    }

    [Theory]
    [InlineData("heycomputer open chrome", "open chrome")]
    [InlineData("hey computer open chrome", "open chrome")]
    [InlineData("Hey, Computer: open Chrome.", "open chrome")]
    public void OnPartial_CompactionAlsoAppliesToOtherWakePhrases(string transcript, string expectedCaption)
    {
        var policy = new HandsFreePolicy(Options(wake: "hey computer"));

        var action = policy.OnPartial(transcript, "", T0);

        Assert.True(policy.IsAwake);
        Assert.Equal(expectedCaption, policy.Caption);
        Assert.Equal(expectedCaption, action.Caption);
    }

    [Theory]
    [InlineData("Hey, P.C. open brave", "open brave", "ok")]
    [InlineData("hey p c open brave", "open brave", "ok")]
    [InlineData("heypc open brave", "open brave", "ok")]
    [InlineData("Hey P.C., open Brave. Stop listening!", "open brave", "ok")]
    [InlineData("heypc open brave stop listening now", "open brave", "ok")]
    [InlineData("Hey, P.C.", "", "empty")]
    [InlineData("hey p c", "", "empty")]
    [InlineData("heypc stop listening", "", "empty")]
    public void ExtractFinal_TolerantWake_MatchesAtStartAndStripsMatchedWake(string transcript, string expectedCommand, string expectedReason)
    {
        var policy = new HandsFreePolicy(Options());

        var result = policy.ExtractFinal(transcript);

        Assert.Equal(new HandsFreeCommandResult(true, expectedCommand, expectedReason), result);
    }

    [Theory]
    // One-letter near misses ("heypcx", "hey p cx") and the lead-in form ("hello heypc") are accepted by the
    // fuzzy / lead-in rules; longer merged words and a delayed wake after unrelated speech stay no-wake.
    [InlineData("heypcopen brave")]
    [InlineData("ambient hey p c open brave")]
    public void ExtractFinal_LongerOrDelayedCompactWake_IsNoWake(string transcript)
    {
        var policy = new HandsFreePolicy(Options());

        Assert.Equal(new HandsFreeCommandResult(false, "", "no-wake"), policy.ExtractFinal(transcript));
    }
}
