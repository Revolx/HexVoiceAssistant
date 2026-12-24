using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SmartActionRunnerTests
{
    private sealed class Stub
    {
        public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);
        public Func<SmartSettingDefinition, SmartSettingReadResult>? ReadBehavior { get; set; }
        public Func<SmartSettingDefinition, string, SmartSettingApplyResult>? ApplyBehavior { get; set; }
        public Exception? ConfirmException { get; set; }
        public int ReadCalls { get; private set; }
        public int ApplyCalls { get; private set; }
        public List<string> Writes { get; } = new();
        public SmartConfirmation? Confirmation { get; private set; }
        public int ConfirmCalls { get; private set; }
        public bool ConfirmResult { get; set; } = true;
        public List<string> Logs { get; } = new();

        public Stub With(string settingId, string canonical)
        {
            Values[settingId] = canonical;
            return this;
        }

        public SmartActionRunner Runner => new(Read, Apply, Confirm, Logs.Add);

        public Task<SmartActionOutcome> Run(string transcript) => Runner.RunAsync(SmartActionParser.Parse(transcript));

        private SmartSettingReadResult Read(SmartSettingDefinition definition)
        {
            ReadCalls++;
            if (ReadBehavior is not null) return ReadBehavior(definition);
            return Values.TryGetValue(definition.Id, out var value)
                ? SmartSettingReadResult.Success(value)
                : SmartSettingReadResult.Failure("no stub value for " + definition.Id);
        }

        private SmartSettingApplyResult Apply(SmartSettingDefinition definition, string value)
        {
            ApplyCalls++;
            Writes.Add(definition.Id + "=" + value);
            if (ApplyBehavior is not null) return ApplyBehavior(definition, value);
            Values[definition.Id] = value;
            return SmartSettingApplyResult.Success();
        }

        private Task<bool> Confirm(SmartConfirmation confirmation, CancellationToken cancellationToken)
        {
            ConfirmCalls++;
            Confirmation = confirmation;
            if (ConfirmException is not null) throw ConfirmException;
            return Task.FromResult(ConfirmResult);
        }
    }

    // ----- already at the target value: no dialog, no write, no-change result -----

    [Fact]
    public async Task AlreadySet_Op_NoDialogNoWrite_NoChangeMessage()
    {
        var stub = new Stub().With("click_interval_ms", "300");
        var outcome = await stub.Run("in OP Auto Clicker change the millisecond from 200 to 300");
        Assert.True(outcome.Success);
        Assert.False(outcome.Changed);
        Assert.False(outcome.Cancelled);
        Assert.Equal("OP Auto Clicker's Click interval is already 300 milliseconds.", outcome.Message);
        Assert.Equal("300", outcome.OldValue);
        Assert.Equal("300", outcome.NewValue);
        Assert.Equal(0, stub.ConfirmCalls);
        Assert.Equal(0, stub.ApplyCalls);
        Assert.Equal(1, stub.ReadCalls);
        Assert.Contains("SMART_ACTION_NO_CHANGE app=op_auto_clicker setting=click_interval_ms", stub.Logs);
        Assert.DoesNotContain(stub.Logs, line => line.StartsWith("SMART_ACTION_APPLIED", StringComparison.Ordinal));
        Assert.DoesNotContain(stub.Logs, line => line.StartsWith("SMART_ACTION_FAILED", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AlreadySet_Theme_NoDialog()
    {
        var stub = new Stub().With("theme", "Dark");
        var outcome = await stub.Run("in Hex Voice Assistant change the theme to dark mode");
        Assert.True(outcome.Success);
        Assert.False(outcome.Changed);
        Assert.Equal("Theme is already Dark.", outcome.Message);
        Assert.Equal(0, stub.ConfirmCalls);
        Assert.Equal(0, stub.ApplyCalls);
    }

    [Fact]
    public async Task AlreadySet_Boolean_NoDialog()
    {
        var stub = new Stub().With("minimize_to_tray", "true");
        var outcome = await stub.Run("in Hex Voice Assistant turn on minimize to tray");
        Assert.True(outcome.Success);
        Assert.False(outcome.Changed);
        Assert.Equal("Minimize to tray is already on.", outcome.Message);
        Assert.Equal(0, stub.ConfirmCalls);
        Assert.Equal(0, stub.ApplyCalls);
    }

    [Fact]
    public async Task AlreadySet_SilenceGrace_UsesMillisecondWording()
    {
        var stub = new Stub().With("silence_grace_ms", "1000");
        var outcome = await stub.Run("in Hex Voice Assistant change silence grace to 1000");
        Assert.Equal("Silence grace is already 1,000 milliseconds.", outcome.Message);
        Assert.Equal(0, stub.ConfirmCalls);
    }

    // ----- OP Auto Clicker: confirm -> write -> read back -> verified result -----

    [Fact]
    public async Task Op_ConfirmThenApply_ReadBackVerified_LogsMetadataOnly()
    {
        var stub = new Stub().With("click_interval_ms", "200");
        var outcome = await stub.Run("in OP Auto Clicker change the millisecond from 200 to 300");

        Assert.True(outcome.Success);
        Assert.True(outcome.Changed);
        Assert.False(outcome.Cancelled);
        Assert.Equal("Set OP Auto Clicker Click interval (milliseconds) to 300 ms (was 200).", outcome.Message);
        Assert.Equal("200", outcome.OldValue);
        Assert.Equal("300", outcome.NewValue);

        Assert.Equal(1, stub.ConfirmCalls);
        var confirmation = stub.Confirmation!;
        Assert.Equal("Apply app action?", confirmation.Title);
        Assert.Equal("Apply change", confirmation.ConfirmLabel);
        Assert.Equal("Cancel", confirmation.CancelLabel);
        Assert.False(confirmation.Danger);
        Assert.Contains("App: OP Auto Clicker", confirmation.Message);
        Assert.Contains("Setting: Click interval (milliseconds)", confirmation.Message);
        Assert.Contains("Current: 200 ms → New: 300 ms", confirmation.Message);
        Assert.Contains("This changes a setting in another app. Nothing is clicked, and clicking is never started.", confirmation.Message);
        Assert.DoesNotContain("Instruction said", confirmation.Message);

        Assert.Equal(1, stub.ApplyCalls);
        Assert.Equal(2, stub.ReadCalls);
        Assert.Equal("300", stub.Values["click_interval_ms"]);
        Assert.Equal(new[] { "click_interval_ms=300" }, stub.Writes);
        Assert.Contains("SMART_ACTION_APPLIED app=op_auto_clicker setting=click_interval_ms from=200 to=300", stub.Logs);
        Assert.DoesNotContain(stub.Logs, line => line.StartsWith("SMART_ACTION_FAILED", StringComparison.Ordinal));
        Assert.DoesNotContain("change the millisecond", string.Join(" | ", stub.Logs));
    }

    [Fact]
    public async Task Op_MouseButtonChoice_ConfirmShowsCanonicalValues()
    {
        var stub = new Stub().With("mouse_button", "Left");
        var outcome = await stub.Run("in OP Auto Clicker change the mouse button to right");
        Assert.True(outcome.Success);
        Assert.True(outcome.Changed);
        Assert.Equal("Set OP Auto Clicker Mouse button to Right (was Left).", outcome.Message);
        Assert.Contains("Current: Left → New: Right", stub.Confirmation!.Message);
        Assert.Equal("Right", stub.Values["mouse_button"]);
        Assert.Equal(1, stub.ApplyCalls);
    }

    [Fact]
    public async Task Op_ClickTypeChoice_ConfirmShowsCanonicalValues()
    {
        var stub = new Stub().With("click_type", "Single");
        var outcome = await stub.Run("in OP Auto Clicker set the click type to double click");
        Assert.Equal("Set OP Auto Clicker Click type to Double (was Single).", outcome.Message);
        Assert.Contains("Current: Single → New: Double", stub.Confirmation!.Message);
        Assert.Equal("Double", stub.Values["click_type"]);
    }

    [Fact]
    public async Task Op_FromValueMismatch_IsMentionedInConfirmation_ButApplyIsAllowed()
    {
        var stub = new Stub().With("click_interval_ms", "300");
        var outcome = await stub.Run("in OP Auto Clicker change the click interval from 500 to 400");
        Assert.True(outcome.Success);
        Assert.True(outcome.Changed);
        Assert.Equal(1, stub.ConfirmCalls);
        Assert.Contains("Current: 300 ms → New: 400 ms", stub.Confirmation!.Message);
        Assert.Contains("Instruction said from 500, current is 300.", stub.Confirmation.Message);
        Assert.Equal("400", stub.Values["click_interval_ms"]);
    }

    [Fact]
    public async Task Op_FromValueMatches_NoInstructionLine()
    {
        var stub = new Stub().With("click_interval_ms", "200");
        _ = await stub.Run("in OP Auto Clicker change the click interval from 200 to 300");
        Assert.DoesNotContain("Instruction said", stub.Confirmation!.Message);
    }

    [Fact]
    public async Task Op_FromValueDiffersButCurrentAlreadyTarget_NoDialog()
    {
        var stub = new Stub().With("click_interval_ms", "300");
        var outcome = await stub.Run("in OP Auto Clicker change the click interval from 200 to 300");
        Assert.True(outcome.Success);
        Assert.False(outcome.Changed);
        Assert.Equal(0, stub.ConfirmCalls);
        Assert.Equal(0, stub.ApplyCalls);
        Assert.Equal("OP Auto Clicker's Click interval is already 300 milliseconds.", outcome.Message);
    }

    // ----- Hex Voice Assistant own settings through the same runner -----

    [Fact]
    public async Task Hex_Theme_ConfirmHasNoOtherAppWarning_AndAppliedMessage()
    {
        var stub = new Stub().With("theme", "Dark");
        var outcome = await stub.Run("in Hex Voice Assistant change theme to Light");
        Assert.True(outcome.Success);
        Assert.True(outcome.Changed);
        Assert.Equal("Theme set to Light.", outcome.Message);
        var confirmation = stub.Confirmation!;
        Assert.Contains("App: Hex Voice Assistant", confirmation.Message);
        Assert.Contains("Setting: Theme", confirmation.Message);
        Assert.Contains("Current: Dark → New: Light", confirmation.Message);
        Assert.DoesNotContain("another app", confirmation.Message);
        Assert.DoesNotContain("Nothing is clicked", confirmation.Message);
        Assert.Equal("Light", stub.Values["theme"]);
        Assert.Contains("SMART_ACTION_APPLIED app=hex_voice_assistant setting=theme from=Dark to=Light", stub.Logs);
    }

    [Fact]
    public async Task Hex_Boolean_AppliedMessageAndConfirmValues()
    {
        var stub = new Stub().With("minimize_to_tray", "false");
        var outcome = await stub.Run("in Hex Voice Assistant turn on minimize to tray");
        Assert.Equal("Minimize to tray turned on.", outcome.Message);
        Assert.Contains("Current: Off → New: On", stub.Confirmation!.Message);
        Assert.Equal("true", stub.Values["minimize_to_tray"]);
    }

    [Fact]
    public async Task Hex_BooleanTurnOff_AppliedMessage()
    {
        var stub = new Stub().With("compact_volume_bubble", "true");
        var outcome = await stub.Run("in Hex Voice Assistant turn compact bubble off");
        Assert.Equal("Compact volume bubble turned off.", outcome.Message);
        Assert.Contains("Current: On → New: Off", stub.Confirmation!.Message);
        Assert.Equal("false", stub.Values["compact_volume_bubble"]);
    }

    [Fact]
    public async Task Hex_SilenceGrace_ConfirmShowsMilliseconds_AndAppliedMessage()
    {
        var stub = new Stub().With("silence_grace_ms", "500");
        var outcome = await stub.Run("in Hex Voice Assistant change the silence grace to 1,000");
        Assert.True(outcome.Success);
        Assert.True(outcome.Changed);
        Assert.Equal("Silence grace set to 1,000 ms.", outcome.Message);
        Assert.Contains("Setting: Silence grace (milliseconds)", stub.Confirmation!.Message);
        Assert.Contains("Current: 500 ms → New: 1,000 ms", stub.Confirmation.Message);
        Assert.Equal("1000", stub.Values["silence_grace_ms"]);
        Assert.Contains("SMART_ACTION_APPLIED app=hex_voice_assistant setting=silence_grace_ms from=500 to=1000", stub.Logs);
    }

    [Fact]
    public async Task Hex_CheckForUpdates_WhenControlUnavailable_FailureIsReportedAsIs()
    {
        var stub = new Stub().With("check_for_updates_on_launch", "false");
        stub.ApplyBehavior = (_, _) => SmartSettingApplyResult.Failure(
            "Check for updates on launch is unavailable in this build, so app actions can't change it.");
        var outcome = await stub.Run("in Hex Voice Assistant turn on check for updates on launch");
        Assert.False(outcome.Success);
        Assert.Equal("apply-failed", outcome.FailureReason);
        Assert.Equal("Check for updates on launch is unavailable in this build, so app actions can't change it.", outcome.Message);
        Assert.Equal(1, stub.ConfirmCalls); // confirm was shown; failure came from apply
        Assert.Contains("SMART_ACTION_FAILED app=hex_voice_assistant setting=check_for_updates_on_launch reason=apply-failed", stub.Logs);
    }

    // ----- cancel -----

    [Fact]
    public async Task Cancel_NoWrite_NoLogsApplied_OutcomeCancelled()
    {
        var stub = new Stub().With("click_interval_ms", "200");
        stub.ConfirmResult = false;
        var outcome = await stub.Run("in OP Auto Clicker change the millisecond from 200 to 300");
        Assert.False(outcome.Success);
        Assert.False(outcome.Changed);
        Assert.True(outcome.Cancelled);
        Assert.Equal("Okay, cancelled.", outcome.Message);
        Assert.Equal(1, stub.ConfirmCalls);
        Assert.Equal(0, stub.ApplyCalls);
        Assert.Equal("200", stub.Values["click_interval_ms"]);
        Assert.Contains("SMART_ACTION_CANCELLED app=op_auto_clicker setting=click_interval_ms", stub.Logs);
        Assert.DoesNotContain(stub.Logs, line => line.StartsWith("SMART_ACTION_APPLIED", StringComparison.Ordinal));
        Assert.DoesNotContain(stub.Logs, line => line.StartsWith("SMART_ACTION_FAILED", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Cancel_HexOwnSetting_LeavesValueUntouched()
    {
        var stub = new Stub().With("theme", "Dark");
        stub.ConfirmResult = false;
        var outcome = await stub.Run("in Hex Voice Assistant change theme to Light");
        Assert.True(outcome.Cancelled);
        Assert.Equal("Dark", stub.Values["theme"]);
        Assert.Equal(0, stub.ApplyCalls);
        Assert.Contains("SMART_ACTION_CANCELLED app=hex_voice_assistant setting=theme", stub.Logs);
    }

    // ----- read / confirm / apply failures -----

    [Fact]
    public async Task ReadFailure_SkipsDialog_FailsWithAdapterMessage()
    {
        var stub = new Stub();
        const string notOpen = "OP Auto Clicker isn't open. Open OP Auto Clicker and try again — app actions never click anything or start clicking.";
        stub.ReadBehavior = _ => SmartSettingReadResult.Failure(notOpen);
        var outcome = await stub.Run("in OP Auto Clicker change the millisecond to 300");
        Assert.False(outcome.Success);
        Assert.False(outcome.Cancelled);
        Assert.Equal("read-failed", outcome.FailureReason);
        Assert.Equal(notOpen, outcome.Message);
        Assert.Equal(0, stub.ConfirmCalls);
        Assert.Equal(0, stub.ApplyCalls);
        Assert.Contains("SMART_ACTION_FAILED app=op_auto_clicker setting=click_interval_ms reason=read-failed", stub.Logs);
        Assert.DoesNotContain("change the millisecond", string.Join(" | ", stub.Logs));
    }

    [Fact]
    public async Task ReadThrows_FailsWithFriendlyMessage_NoDialog()
    {
        var stub = new Stub();
        stub.ReadBehavior = _ => throw new InvalidOperationException("boom");
        var outcome = await stub.Run("in OP Auto Clicker change the millisecond to 300");
        Assert.False(outcome.Success);
        Assert.Equal("read-failed", outcome.FailureReason);
        Assert.Contains("Couldn't read the current value of Click interval (milliseconds).", outcome.Message);
        Assert.Contains("boom", outcome.Message);
        Assert.Equal(0, stub.ConfirmCalls);
        Assert.Equal(0, stub.ApplyCalls);
    }

    [Fact]
    public async Task ConfirmThrows_Fails_NoWrite()
    {
        var stub = new Stub().With("click_interval_ms", "200");
        stub.ConfirmException = new InvalidOperationException("no dialog");
        var outcome = await stub.Run("in OP Auto Clicker change the millisecond to 300");
        Assert.False(outcome.Success);
        Assert.Equal("confirm-failed", outcome.FailureReason);
        Assert.Contains("couldn't ask for confirmation", outcome.Message);
        Assert.Equal(0, stub.ApplyCalls);
        Assert.Equal("200", stub.Values["click_interval_ms"]);
        Assert.Contains("SMART_ACTION_FAILED app=op_auto_clicker setting=click_interval_ms reason=confirm-failed", stub.Logs);
    }

    [Fact]
    public async Task CancelledToken_AfterConfirm_Throws_NoWrite()
    {
        var stub = new Stub().With("click_interval_ms", "200");
        var parsed = SmartActionParser.Parse("in OP Auto Clicker change the millisecond to 300");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stub.Runner.RunAsync(parsed, new CancellationToken(canceled: true)));
        Assert.Equal(0, stub.ApplyCalls);
        Assert.Equal("200", stub.Values["click_interval_ms"]);
        Assert.DoesNotContain(stub.Logs, line => line.StartsWith("SMART_ACTION_APPLIED", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ApplyFailure_SettingUnchanged_DoesNotWriteRestore()
    {
        var stub = new Stub().With("click_interval_ms", "200");
        stub.ApplyBehavior = (_, _) => SmartSettingApplyResult.Failure("OP Auto Clicker didn't accept the new Click interval value.");
        var outcome = await stub.Run("in OP Auto Clicker change the millisecond to 300");
        Assert.False(outcome.Success);
        Assert.Equal("apply-failed", outcome.FailureReason);
        Assert.Equal("OP Auto Clicker didn't accept the new Click interval value.", outcome.Message);
        Assert.Equal(new[] { "click_interval_ms=300" }, stub.Writes);
        Assert.Equal("200", stub.Values["click_interval_ms"]);
        Assert.Contains("SMART_ACTION_FAILED app=op_auto_clicker setting=click_interval_ms reason=apply-failed", stub.Logs);
    }

    [Fact]
    public async Task ApplyFailure_AfterPartialWrite_RestoresOriginal()
    {
        var stub = new Stub().With("click_interval_ms", "200");
        stub.ApplyBehavior = (_, value) =>
        {
            if (value == "300")
            {
                stub.Values["click_interval_ms"] = "250";
                return SmartSettingApplyResult.Failure("OP Auto Clicker didn't accept the new Click interval value.");
            }
            stub.Values["click_interval_ms"] = value;
            return SmartSettingApplyResult.Success();
        };
        var outcome = await stub.Run("in OP Auto Clicker change the millisecond to 300");
        Assert.False(outcome.Success);
        Assert.Equal("apply-failed", outcome.FailureReason);
        Assert.Equal("OP Auto Clicker didn't accept the new Click interval value.", outcome.Message);
        Assert.Equal(new[] { "click_interval_ms=300", "click_interval_ms=200" }, stub.Writes);
        Assert.Equal("200", stub.Values["click_interval_ms"]);
        Assert.DoesNotContain("Couldn't restore", outcome.Message);
    }

    [Fact]
    public async Task ApplyFailure_WhenRestoreFails_SaysSo()
    {
        var stub = new Stub().With("click_interval_ms", "200");
        stub.ApplyBehavior = (_, value) =>
        {
            if (value == "300")
            {
                stub.Values["click_interval_ms"] = "250";
                return SmartSettingApplyResult.Failure("OP Auto Clicker didn't accept the new Click interval value.");
            }
            return SmartSettingApplyResult.Failure("The value is locked.");
        };
        var outcome = await stub.Run("in OP Auto Clicker change the millisecond to 300");
        Assert.False(outcome.Success);
        Assert.Equal("apply-failed", outcome.FailureReason);
        Assert.Contains("Couldn't restore the previous value.", outcome.Message);
        Assert.Equal(new[] { "click_interval_ms=300", "click_interval_ms=200" }, stub.Writes);
        Assert.Equal("250", stub.Values["click_interval_ms"]);
    }

    [Fact]
    public async Task ApplyThrows_FailsWithFriendlyMessage_AndKeepsOriginal()
    {
        var stub = new Stub().With("click_interval_ms", "200");
        stub.ApplyBehavior = (_, _) => throw new IOException("device busy");
        var outcome = await stub.Run("in OP Auto Clicker change the millisecond to 300");
        Assert.False(outcome.Success);
        Assert.Equal("apply-failed", outcome.FailureReason);
        Assert.Contains("Couldn't change Click interval (milliseconds).", outcome.Message);
        Assert.Contains("device busy", outcome.Message);
        Assert.Equal("200", stub.Values["click_interval_ms"]);
    }

    [Fact]
    public async Task ApplyFailure_AfterPartialWrite_WhenReadAlsoFails_StillAttemptsRestore()
    {
        var stub = new Stub().With("click_interval_ms", "200");
        var reads = 0;
        stub.ReadBehavior = _ =>
        {
            reads++;
            if (reads == 1) return SmartSettingReadResult.Success("200");
            return SmartSettingReadResult.Failure("cannot read");
        };
        stub.ApplyBehavior = (_, value) =>
        {
            stub.Values["click_interval_ms"] = value;
            if (value == "300") return SmartSettingApplyResult.Failure("write failed");
            return SmartSettingApplyResult.Success();
        };
        var outcome = await stub.Run("in OP Auto Clicker change the millisecond to 300");
        Assert.False(outcome.Success);
        Assert.Equal("apply-failed", outcome.FailureReason);
        // Read-back after the failure is unavailable, so the runner still writes the original value back.
        Assert.Equal(new[] { "click_interval_ms=300", "click_interval_ms=200" }, stub.Writes);
        Assert.Contains("Couldn't restore the previous value.", outcome.Message);
    }

    [Fact]
    public async Task ReadbackMismatch_RestoresOriginal_AndReportsBothValues()
    {
        var stub = new Stub().With("click_interval_ms", "200");
        stub.ApplyBehavior = (_, value) =>
        {
            stub.Values["click_interval_ms"] = value == "300" ? "250" : value;
            return SmartSettingApplyResult.Success();
        };
        var outcome = await stub.Run("in OP Auto Clicker change the millisecond to 300");
        Assert.False(outcome.Success);
        Assert.Equal("verify-failed", outcome.FailureReason);
        Assert.Contains("it reads back as 250 ms instead of 300 ms", outcome.Message);
        Assert.Contains("Restored the previous value.", outcome.Message);
        Assert.Equal(new[] { "click_interval_ms=300", "click_interval_ms=200" }, stub.Writes);
        Assert.Equal("200", stub.Values["click_interval_ms"]);
        Assert.Equal(3, stub.ReadCalls);
        Assert.Contains("SMART_ACTION_FAILED app=op_auto_clicker setting=click_interval_ms reason=verify-failed", stub.Logs);
        Assert.DoesNotContain(stub.Logs, line => line.StartsWith("SMART_ACTION_APPLIED", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ReadbackMismatch_WhenRestoreFails_SaysSo()
    {
        var stub = new Stub().With("click_interval_ms", "200");
        stub.ApplyBehavior = (_, value) =>
        {
            if (value == "300")
            {
                stub.Values["click_interval_ms"] = "250";
                return SmartSettingApplyResult.Success();
            }
            return SmartSettingApplyResult.Failure("The value is locked.");
        };
        var outcome = await stub.Run("in OP Auto Clicker change the millisecond to 300");
        Assert.False(outcome.Success);
        Assert.Equal("verify-failed", outcome.FailureReason);
        Assert.Contains("it reads back as 250 ms instead of 300 ms", outcome.Message);
        Assert.Contains("Couldn't restore the previous value.", outcome.Message);
        Assert.Equal("250", stub.Values["click_interval_ms"]);
        Assert.Equal(new[] { "click_interval_ms=300", "click_interval_ms=200" }, stub.Writes);
    }

    [Fact]
    public async Task ReadbackThrows_AttemptsRestore_AndReportsVerificationFailure()
    {
        var stub = new Stub().With("click_interval_ms", "200");
        var reads = 0;
        stub.ReadBehavior = _ =>
        {
            reads++;
            if (reads == 1) return SmartSettingReadResult.Success("200");
            throw new InvalidOperationException("window gone");
        };
        var outcome = await stub.Run("in OP Auto Clicker change the millisecond to 300");
        Assert.False(outcome.Success);
        Assert.Equal("verify-failed", outcome.FailureReason);
        Assert.Contains("Couldn't verify the change to Click interval (milliseconds).", outcome.Message);
        Assert.Contains("window gone", outcome.Message);
        Assert.Equal(new[] { "click_interval_ms=300", "click_interval_ms=200" }, stub.Writes);
    }

    [Fact]
    public async Task ReadbackNotOk_AttemptsRestore_AndReportsVerificationFailure()
    {
        var stub = new Stub().With("click_interval_ms", "200");
        var reads = 0;
        stub.ReadBehavior = _ =>
        {
            reads++;
            if (reads == 1) return SmartSettingReadResult.Success("200");
            if (reads == 2) return SmartSettingReadResult.Failure("cannot read");
            return SmartSettingReadResult.Success("200");
        };
        var outcome = await stub.Run("in OP Auto Clicker change the millisecond to 300");
        Assert.False(outcome.Success);
        Assert.Equal("verify-failed", outcome.FailureReason);
        Assert.Contains("Couldn't verify the change to Click interval (milliseconds).", outcome.Message);
        Assert.Contains("Restored the previous value.", outcome.Message);
        Assert.Equal(new[] { "click_interval_ms=300", "click_interval_ms=200" }, stub.Writes);
    }

    // ----- non-parsed input is refused, never attempted -----

    [Fact]
    public async Task NotParsed_FailsWithoutReadingOrConfirming()
    {
        var stub = new Stub();
        var outcome = await stub.Runner.RunAsync(SmartParseResult.NotSmart);
        Assert.False(outcome.Success);
        Assert.Equal("not-parsed", outcome.FailureReason);
        Assert.Equal(0, stub.ReadCalls);
        Assert.Equal(0, stub.ConfirmCalls);
        Assert.Equal(0, stub.ApplyCalls);
        Assert.Empty(stub.Logs);
    }

    [Fact]
    public async Task UnsupportedParse_PassesThroughParserMessage()
    {
        var stub = new Stub();
        var parsed = SmartActionParser.Parse("in OP Auto Clicker change the click interval to 1000");
        var outcome = await stub.Runner.RunAsync(parsed);
        Assert.False(outcome.Success);
        Assert.Equal("not-parsed", outcome.FailureReason);
        Assert.Equal(parsed.Message, outcome.Message);
        Assert.Equal(0, stub.ReadCalls);
        Assert.Equal(0, stub.ConfirmCalls);
    }

    [Fact]
    public async Task NullParsed_Throws()
    {
        var stub = new Stub();
        await Assert.ThrowsAsync<ArgumentNullException>(() => stub.Runner.RunAsync(null!));
    }
}
