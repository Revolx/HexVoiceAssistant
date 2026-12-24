using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// Final transcript salvage for a session that woke from live partials. Hex's FinishAsync
/// transcript can lose the wake phrase (or be empty); the command must still be extracted, while a
/// passive ambient session remains rejected.
/// </summary>
public class HandsFreePolicyFinalSalvageTests
{
    private const string Wake = "hey pc";
    private const string Stop = "stop listening";

    private static readonly DateTimeOffset T0 = new(2026, 12, 18, 5, 0, 0, TimeSpan.Zero);

    private static HandsFreeOptions Options(double silenceSeconds = 3, double maxSeconds = 30) =>
        new(Wake, Stop, TimeSpan.FromSeconds(silenceSeconds), TimeSpan.FromSeconds(10), MaxUtterance: TimeSpan.FromSeconds(maxSeconds));

    private static HandsFreeAction FinishFromPartials(string partial, out HandsFreePolicy policy, double silenceSeconds = 3)
    {
        policy = new HandsFreePolicy(Options(silenceSeconds));
        var live = policy.OnPartial(partial, "", T0);
        Assert.Equal(HandsFreeActionKind.None, live.Kind);
        Assert.True(policy.IsAwake);
        var finish = policy.Tick(T0.AddSeconds(silenceSeconds));
        Assert.Equal(HandsFreeActionKind.Finish, finish.Kind);
        Assert.Equal("silence", finish.Reason);
        return finish;
    }

    [Fact]
    public void ExtractFinal_AwakeSession_WakeLessFinal_IsAcceptedAsCommand()
    {
        var finish = FinishFromPartials("hey pc open brave", out var policy);
        Assert.Equal("open brave", finish.Caption);
        Assert.Equal("open brave", finish.Command);

        var result = policy.ExtractFinal("Open brave.", finish.Caption);

        Assert.Equal(new HandsFreeCommandResult(true, "open brave", "ok"), result);
    }

    [Theory]
    [InlineData("hey pc open brave", "Open brave.", "open brave")]
    [InlineData("Hey, P.C. open brave", "open brave", "open brave")]
    [InlineData("hey pc open brave", "Hey, P.C. open brave", "open brave")]
    [InlineData("heypc open brave", "hey p c open brave", "open brave")]
    [InlineData("hey pc open brave", "open brave now", "open brave now")]
    public void ExtractFinal_AwakeSession_AcceptsFinalWithOrWithoutWakePrefix(string partial, string final, string expected)
    {
        var finish = FinishFromPartials(partial, out var policy);

        var result = policy.ExtractFinal(final, finish.Caption);

        Assert.Equal(new HandsFreeCommandResult(true, expected, "ok"), result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!!")]
    [InlineData(" , . ")]
    public void ExtractFinal_AwakeSession_EmptyFinal_FallsBackToLastAwakeCaption(string? final)
    {
        var finish = FinishFromPartials("hey pc open brave", out var policy);

        var result = policy.ExtractFinal(final, finish.Caption);

        Assert.Equal(new HandsFreeCommandResult(true, "open brave", "ok"), result);
    }

    [Fact]
    public void ExtractFinal_AwakeSession_WakeOnlyPartialsButCommandInFinal_UsesFinalCommand()
    {
        var finish = FinishFromPartials("hey pc", out var policy);
        Assert.Equal("", finish.Caption);

        var result = policy.ExtractFinal("open brave", finish.Caption);

        Assert.Equal(new HandsFreeCommandResult(true, "open brave", "ok"), result);
    }

    [Fact]
    public void ExtractFinal_AwakeSession_WakeLessFinal_StillCutsAtStopPhrase()
    {
        var finish = FinishFromPartials("hey pc open brave", out var policy);

        Assert.Equal(new HandsFreeCommandResult(true, "open brave", "ok"), policy.ExtractFinal("open brave stop listening", finish.Caption));
        Assert.Equal(new HandsFreeCommandResult(true, "open brave", "ok"), policy.ExtractFinal("open brave, stop listening please", finish.Caption));
        Assert.Equal(new HandsFreeCommandResult(true, "open brave", "ok"), policy.ExtractFinal("open brave stop listening now", finish.Caption));

        // A final that is only the stop phrase yields no command before the stop; the live caption is
        // the pre-stop command already accepted by the policy.
        Assert.Equal(new HandsFreeCommandResult(true, "open brave", "ok"), policy.ExtractFinal("stop listening", finish.Caption));
    }

    [Fact]
    public void ExtractFinal_StopPhraseFinish_WakeLessFinal_IsCutAtStop()
    {
        var policy = new HandsFreePolicy(Options());
        Assert.Equal(HandsFreeActionKind.None, policy.OnPartial("hey pc open brave", "", T0).Kind);

        var finish = policy.OnPartial("Hey, P.C. open brave stop listening", "", T0.AddSeconds(1));

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.Finish, "stop-phrase", "open brave", "open brave"), finish);
        Assert.Equal(new HandsFreeCommandResult(true, "open brave", "ok"), policy.ExtractFinal("open brave stop listening", finish.Caption));
    }

    [Fact]
    public void ExtractFinal_AwakeSession_WakeOnlyFinal_FallsBackToLiveCaption()
    {
        var finish = FinishFromPartials("hey pc open brave", out var policy);

        Assert.Equal(new HandsFreeCommandResult(true, "open brave", "ok"), policy.ExtractFinal("hey pc", finish.Caption));
        Assert.Equal(new HandsFreeCommandResult(true, "open brave", "ok"), policy.ExtractFinal("Hey, P.C. stop listening", finish.Caption));
    }

    [Theory]
    [InlineData("hello there hey pc open brave", "open brave")]
    [InlineData("hello there hey p c open brave", "open brave")]
    [InlineData("hello there heypc open brave", "open brave")]
    [InlineData("hello there hey pc open brave stop listening", "open brave")]
    [InlineData("hello there hey pc stop listening", "open brave")]
    public void ExtractFinal_AwakeSession_WakeLessFinal_EmbeddedWakeDropsAmbientPrefix(string final, string expected)
    {
        var finish = FinishFromPartials("hey pc open brave", out var policy);

        var result = policy.ExtractFinal(final, finish.Caption);

        Assert.Equal(new HandsFreeCommandResult(true, expected, "ok"), result);
    }

    [Fact]
    public void ExtractFinal_AwakeSession_EmptyFinalAndCaption_ReturnsEmpty()
    {
        var finish = FinishFromPartials("hey pc", out var policy);
        Assert.Equal("", finish.Caption);

        foreach (var final in new string?[] { null, "", "   ", "!!!", "hey pc", "Hey, P.C.", "hey pc stop listening" })
            Assert.Equal(new HandsFreeCommandResult(true, "", "empty"), policy.ExtractFinal(final, finish.Caption));
    }

    [Fact]
    public void ExtractFinal_PassiveSession_NullCaption_StillRejectsWakeLessAmbientFinal()
    {
        var policy = new HandsFreePolicy(Options());

        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial("hello there open brave", "", T0));
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);

        Assert.Equal(new HandsFreeCommandResult(false, "", "no-wake"), policy.ExtractFinal("hello there open brave"));
        Assert.Equal(new HandsFreeCommandResult(false, "", "no-wake"), policy.ExtractFinal("hello there open brave", null));
        Assert.Equal(new HandsFreeCommandResult(false, "", "no-wake"), policy.ExtractFinal("hello there hey pc open brave", null));

        // 0.45: a later snapshot that STARTS with the wake recovers from the mismatch; a wake-less snapshot
        // that still carries the ambient prefix stays rejected and is cancelled at the reset grace.
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.OnPartial("hello there open brave again", "", T0.AddSeconds(1)));
        Assert.False(policy.IsAwake);
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.CancelAndRestart, "no-wake"), policy.Tick(T0.AddSeconds(11)));
    }

    [Fact]
    public void ExtractFinal_MaxDurationFinish_SalvagesWakeLessAndEmptyFinal()
    {
        var policy = new HandsFreePolicy(Options(silenceSeconds: 10, maxSeconds: 2));
        Assert.Equal(HandsFreeActionKind.None, policy.OnPartial("hey pc open brave", "", T0).Kind);
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.Tick(T0.AddSeconds(1)));
        var finish = policy.Tick(T0.AddSeconds(2));
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.Finish, "max-duration", "open brave", "open brave"), finish);

        Assert.Equal(new HandsFreeCommandResult(true, "open brave", "ok"), policy.ExtractFinal("open brave", finish.Caption));

        var emptyFinalPolicy = new HandsFreePolicy(Options(silenceSeconds: 10, maxSeconds: 2));
        Assert.Equal(HandsFreeActionKind.None, emptyFinalPolicy.OnPartial("Hey, P.C. open brave", "", T0).Kind);
        var emptyFinish = emptyFinalPolicy.Tick(T0.AddSeconds(2));
        Assert.Equal("max-duration", emptyFinish.Reason);
        Assert.Equal(new HandsFreeCommandResult(true, "open brave", "ok"), emptyFinalPolicy.ExtractFinal("", emptyFinish.Caption));
    }

    [Fact]
    public void ExtractFinal_AwakeSession_IsPureAndDoesNotAffectLatchedState()
    {
        var finish = FinishFromPartials("hey pc open brave", out var policy);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);

        var result = policy.ExtractFinal("open brave", finish.Caption);

        Assert.Equal(new HandsFreeCommandResult(true, "open brave", "ok"), result);
        Assert.False(policy.IsAwake);
        Assert.Equal("", policy.Caption);
        Assert.Equal(new HandsFreeAction(HandsFreeActionKind.None), policy.Tick(T0.AddSeconds(30)));
    }
}
