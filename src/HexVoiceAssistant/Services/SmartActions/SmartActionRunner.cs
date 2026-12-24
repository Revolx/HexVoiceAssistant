namespace HexVoiceAssistant;

/// <summary>One parsed smart action passed from the voice service to the UI (confirmation + apply).</summary>
public sealed class SmartActionRequest
{
    public SmartActionRequest(SmartParseResult parsed)
    {
        Parsed = parsed ?? throw new ArgumentNullException(nameof(parsed));
    }

    public SmartParseResult Parsed { get; }
    public string? AppId => Parsed.AppId;
    public string? SettingId => Parsed.SettingId;
}

/// <summary>Confirmation dialog payload built from a parsed action and the real current value.</summary>
public sealed record SmartConfirmation(string Title, string Message, string ConfirmLabel, string CancelLabel, bool Danger);

/// <summary>Result of reading one allowlisted setting from the owning app. Value is canonical, or Error is user-facing.</summary>
public sealed record SmartSettingReadResult(bool Ok, string? Value, string? Error)
{
    public static SmartSettingReadResult Success(string value) => new(true, value, null);
    public static SmartSettingReadResult Failure(string error) => new(false, null, error);
}

/// <summary>Result of writing one allowlisted setting. Error is user-facing and only set when Ok is false.</summary>
public sealed record SmartSettingApplyResult(bool Ok, string? Error)
{
    public static SmartSettingApplyResult Success() => new(true, null);
    public static SmartSettingApplyResult Failure(string error) => new(false, error);
}

/// <summary>Final outcome of one smart action request; the service records/notifies from this exactly once.</summary>
public sealed class SmartActionOutcome
{
    public bool Success { get; init; }
    public bool Changed { get; init; }
    public bool Cancelled { get; init; }
    public string Message { get; init; } = string.Empty;
    public string? FailureReason { get; init; }
    public string? OldValue { get; init; }
    public string? NewValue { get; init; }

    public static SmartActionOutcome Applied(string message, string oldValue, string newValue) =>
        new() { Success = true, Changed = true, Message = message, OldValue = oldValue, NewValue = newValue };

    public static SmartActionOutcome AlreadySet(string message, string current) =>
        new() { Success = true, Changed = false, Message = message, OldValue = current, NewValue = current };

    public static SmartActionOutcome UserCancelled(string message = "Okay, cancelled.") =>
        new() { Success = false, Cancelled = true, Message = message, FailureReason = "user-cancelled" };

    public static SmartActionOutcome Failed(string message, string reason) =>
        new() { Success = false, Message = message, FailureReason = reason };
}

/// <summary>
/// Applies one parsed smart action with a confirmation step: read the current value, skip the dialog when it
/// already equals the target, confirm with the exact app/setting/current/new values, write, then read back and
/// verify. A mismatch restores the original value when possible and reports the failure. Pure orchestration:
/// all UI/win32 work is injected through the read/apply/confirm callbacks so every path is unit-testable.
/// </summary>
public sealed class SmartActionRunner
{
    private readonly Func<SmartSettingDefinition, SmartSettingReadResult> _read;
    private readonly Func<SmartSettingDefinition, string, SmartSettingApplyResult> _apply;
    private readonly Func<SmartConfirmation, CancellationToken, Task<bool>> _confirm;
    private readonly Action<string> _log;

    public SmartActionRunner(
        Func<SmartSettingDefinition, SmartSettingReadResult> read,
        Func<SmartSettingDefinition, string, SmartSettingApplyResult> apply,
        Func<SmartConfirmation, CancellationToken, Task<bool>> confirm,
        Action<string> log)
    {
        _read = read ?? throw new ArgumentNullException(nameof(read));
        _apply = apply ?? throw new ArgumentNullException(nameof(apply));
        _confirm = confirm ?? throw new ArgumentNullException(nameof(confirm));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<SmartActionOutcome> RunAsync(SmartParseResult parsed, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parsed);
        var definition = parsed.Setting;
        if (parsed.Status != SmartParseStatus.Parsed || definition is null || string.IsNullOrEmpty(parsed.Value))
            return SmartActionOutcome.Failed(parsed.Message ?? "Smart local actions can't do that.", "not-parsed");

        var target = parsed.Value;
        SmartSettingReadResult currentRead;
        try { currentRead = _read(definition); }
        catch (Exception ex) { return Fail(definition, "read-failed", "Couldn't read the current value of " + definition.DisplayName + ". " + ex.Message); }
        if (!currentRead.Ok || currentRead.Value is null)
            return Fail(definition, "read-failed", currentRead.Error ?? ("Couldn't read the current value of " + definition.DisplayName + "."));
        var current = currentRead.Value;

        if (string.Equals(current, target, StringComparison.Ordinal))
        {
            _log("SMART_ACTION_NO_CHANGE app=" + definition.AppId + " setting=" + definition.Id);
            return SmartActionOutcome.AlreadySet(SmartActionText.Already(definition, current), current);
        }

        var confirmation = SmartActionText.BuildConfirmation(definition, current, target, parsed.FromValue);
        bool confirmed;
        try { confirmed = await _confirm(confirmation, cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return Fail(definition, "confirm-failed", "Smart local actions couldn't ask for confirmation. " + ex.Message);
        }
        if (!confirmed)
        {
            _log("SMART_ACTION_CANCELLED app=" + definition.AppId + " setting=" + definition.Id);
            return SmartActionOutcome.UserCancelled();
        }
        cancellationToken.ThrowIfCancellationRequested();

        SmartSettingApplyResult applied;
        try { applied = _apply(definition, target); }
        catch (Exception ex) { applied = SmartSettingApplyResult.Failure("Couldn't change " + definition.DisplayName + ". " + ex.Message); }
        if (!applied.Ok)
        {
            var restoredOnFailure = EnsureOriginal(definition, current);
            var failureMessage = applied.Error ?? ("Couldn't change " + definition.DisplayName + ".");
            if (!restoredOnFailure) failureMessage += " Couldn't restore the previous value.";
            return Fail(definition, "apply-failed", failureMessage);
        }

        // Read the setting back from the owning app and verify the change actually landed.
        SmartSettingReadResult after;
        try { after = _read(definition); }
        catch (Exception ex)
        {
            var restored = TryRestore(definition, current);
            return Fail(definition, "verify-failed", "Couldn't verify the change to " + definition.DisplayName + ". " + ex.Message +
                                              (restored ? " Restored the previous value." : " Couldn't restore the previous value."));
        }
        if (!after.Ok || after.Value is null)
        {
            var restored = TryRestore(definition, current);
            return Fail(definition, "verify-failed", "Couldn't verify the change to " + definition.DisplayName + "." +
                                              (restored ? " Restored the previous value." : " Couldn't restore the previous value."));
        }
        if (!string.Equals(after.Value, target, StringComparison.Ordinal))
        {
            var restored = TryRestore(definition, current);
            return Fail(definition, "verify-failed",
                "Couldn't verify the change to " + definition.DisplayName + ": it reads back as " +
                SmartActionValues.Format(definition, after.Value) + " instead of " + SmartActionValues.Format(definition, target) + "." +
                (restored ? " Restored the previous value." : " Couldn't restore the previous value."));
        }

        _log("SMART_ACTION_APPLIED app=" + definition.AppId + " setting=" + definition.Id + " from=" + current + " to=" + target);
        return SmartActionOutcome.Applied(SmartActionText.Applied(definition, current, target), current, target);
    }

    /// <summary>After a failed write, make sure the setting is still the original value (restore it when it is not).</summary>
    private bool EnsureOriginal(SmartSettingDefinition definition, string original)
    {
        try
        {
            var now = _read(definition);
            if (now.Ok && string.Equals(now.Value, original, StringComparison.Ordinal)) return true;
            return TryRestore(definition, original);
        }
        catch
        {
            return TryRestore(definition, original);
        }
    }

    /// <summary>Writes the original value back, then reads it to confirm. Best effort: never throws.</summary>
    private bool TryRestore(SmartSettingDefinition definition, string original)
    {
        try
        {
            var write = _apply(definition, original);
            if (!write.Ok) return false;
            var read = _read(definition);
            return read.Ok && string.Equals(read.Value, original, StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }

    private SmartActionOutcome Fail(SmartSettingDefinition definition, string reason, string message)
    {
        _log("SMART_ACTION_FAILED app=" + definition.AppId + " setting=" + definition.Id + " reason=" + reason);
        return SmartActionOutcome.Failed(message, reason);
    }
}
