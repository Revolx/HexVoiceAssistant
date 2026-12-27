using Windows.Devices.Radios;

namespace HexVoiceAssistant;

/// <summary>0.53: which radio a Wi-Fi / Bluetooth voice command targets.</summary>
internal enum RadioKind
{
    Wifi,
    Bluetooth,
}

/// <summary>Radio power state as reported by Windows.Devices.Radios.RadioState (Unknown when unreadable).</summary>
internal enum RadioPowerState
{
    Unknown,
    On,
    Off,
    Disabled,
}

/// <summary>
/// Outcome of one radio read or change, shared by both operations. Read outcomes: Ok, NotFound, DeniedByUser,
/// DeniedBySystem, Denied, UnknownState, Failed. Set outcomes add: Changed (read-back confirmed), AlreadyInState,
/// ReadBackMismatch, Disabled. The executor turns these into plain-language notify/history/log wording.
/// </summary>
internal enum RadioOutcome
{
    Ok,
    Changed,
    AlreadyInState,
    ReadBackMismatch,
    NotFound,
    Disabled,
    DeniedByUser,
    DeniedBySystem,
    Denied,
    UnknownState,
    Failed,
}

internal sealed record RadioResult(RadioOutcome Outcome, RadioPowerState State = RadioPowerState.Unknown, string? Detail = null);

/// <summary>
/// 0.53 injectable seam for the WinRT Radio API (Windows.Devices.Radios.Radio). The executor never touches a real
/// radio from unit tests or dry runs: it talks to this interface and tests pass a fake. The real implementation
/// only reads the radio list / sets the requested state and reads the state back; it never logs device names.
/// </summary>
internal interface IRadioActions
{
    Task<RadioResult> ReadAsync(RadioKind kind, CancellationToken token);
    Task<RadioResult> SetAsync(RadioKind kind, bool on, CancellationToken token);
}

/// <summary>
/// Real Windows radio backend for Wi-Fi and Bluetooth: Radio.RequestAccessAsync, Radio.GetRadiosAsync and
/// Radio.SetStateAsync. Every change is verified with a fresh GetRadiosAsync read-back; only a matching state is
/// reported as Changed. All WinRT failures become a Failed result (cancellation still propagates) so voice commands
/// never crash on a missing or locked-down radio.
/// </summary>
internal sealed class WindowsRadioActions : IRadioActions
{
    public async Task<RadioResult> ReadAsync(RadioKind kind, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            // Reading radio state needs no permission (and may run off the UI thread where a consent prompt would be
            // wrong). Only SetAsync requests access; the packaged manifest declares the radios capability.
            var radio = FindRadio(await Radio.GetRadiosAsync(), kind);
            if (radio is null) return new RadioResult(RadioOutcome.NotFound);
            var state = MapState(radio.State);
            return state == RadioPowerState.Unknown
                ? new RadioResult(RadioOutcome.UnknownState, RadioPowerState.Unknown)
                : new RadioResult(RadioOutcome.Ok, state);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { return new RadioResult(RadioOutcome.Failed, RadioPowerState.Unknown, Describe(ex)); }
    }

    public async Task<RadioResult> SetAsync(RadioKind kind, bool on, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            var denied = MapAccess(await Radio.RequestAccessAsync());
            if (denied is not null) return new RadioResult(denied.Value);
            var radio = FindRadio(await Radio.GetRadiosAsync(), kind);
            if (radio is null) return new RadioResult(RadioOutcome.NotFound);
            var before = MapState(radio.State);
            if (before == RadioPowerState.Disabled) return new RadioResult(RadioOutcome.Disabled, before);
            var desired = on ? RadioState.On : RadioState.Off;
            if (radio.State == desired) return new RadioResult(RadioOutcome.AlreadyInState, MapState(desired));

            var setAccess = MapAccess(await radio.SetStateAsync(desired));
            if (setAccess is not null) return new RadioResult(setAccess.Value, before);

            // Read-back from a fresh radio list: the request is only a success when Windows reports the requested state.
            var after = FindRadio(await Radio.GetRadiosAsync(), kind);
            if (after is null)
                return new RadioResult(RadioOutcome.Failed, RadioPowerState.Unknown, "The radio disappeared after the change request.");
            var afterState = MapState(after.State);
            var expected = on ? RadioPowerState.On : RadioPowerState.Off;
            return afterState == expected
                ? new RadioResult(RadioOutcome.Changed, afterState)
                : new RadioResult(RadioOutcome.ReadBackMismatch, afterState);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { return new RadioResult(RadioOutcome.Failed, RadioPowerState.Unknown, Describe(ex)); }
    }

    /// <summary>Maps a WinRT RadioState to the executor's state. Unknown (and any future value) stays Unknown.</summary>
    internal static RadioPowerState MapState(RadioState state) => state switch
    {
        RadioState.On => RadioPowerState.On,
        RadioState.Off => RadioPowerState.Off,
        RadioState.Disabled => RadioPowerState.Disabled,
        _ => RadioPowerState.Unknown,
    };

    private static RadioOutcome? MapAccess(RadioAccessStatus status) => status switch
    {
        RadioAccessStatus.Allowed => null,
        RadioAccessStatus.DeniedByUser => RadioOutcome.DeniedByUser,
        RadioAccessStatus.DeniedBySystem => RadioOutcome.DeniedBySystem,
        _ => RadioOutcome.Denied,
    };

    private static Radio? FindRadio(IReadOnlyList<Radio> radios, RadioKind kind)
    {
        var wanted = kind == RadioKind.Wifi ? Windows.Devices.Radios.RadioKind.WiFi : Windows.Devices.Radios.RadioKind.Bluetooth;
        if (radios is null) return null;
        foreach (var radio in radios)
        {
            if (radio is not null && radio.Kind == wanted) return radio;
        }
        return null;
    }

    private static string Describe(Exception ex) => ex.GetType().Name + ": " + ex.Message;
}
