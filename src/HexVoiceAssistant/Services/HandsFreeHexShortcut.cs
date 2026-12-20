namespace HexVoiceAssistant;

internal enum HexShortcutMode
{
    Hold,
    Toggle,
}

internal enum HexShortcutTrigger
{
    None,
    Start,
    Stop,
}

/// <summary>What the keyboard hook should do with one physical key event.</summary>
internal readonly record struct HexShortcutKeyDecision(bool Swallow, HexShortcutTrigger Trigger, bool MaskRelease);

/// <summary>
/// Pure state machine deciding which Hex dictation shortcut presses to swallow and when to signal the handoff.
/// Hold mode signals Stop when any chord key is released; toggle mode signals Stop on the next full chord press.
/// Chord keys that were already down before the chord completed (typically its modifiers) were already delivered
/// to the foreground; a menu modifier (Alt/Windows) among them gets a masked release so it cannot open a menu.
/// While stopping/resuming, matching chord presses are swallowed without a trigger so Hex's own shortcut (which
/// becomes active again once our service session ends) cannot fire natively or start a second handoff.
/// </summary>
internal sealed class HandsFreeHexShortcutGate
{
    private enum Phase
    {
        Idle,
        Capturing,
        Stopping,
    }

    private static readonly HexShortcutKeyDecision Pass = new(false, HexShortcutTrigger.None, false);
    private static readonly HexShortcutKeyDecision SwallowOnly = new(true, HexShortcutTrigger.None, false);

    private readonly HexShortcutBinding _binding;
    private readonly HexShortcutMode _mode;
    private readonly HashSet<int> _down = new();
    private readonly HashSet<int> _suppress = new();
    private readonly HashSet<int> _leakedMenu = new();
    private readonly HashSet<int> _chord = new();
    private Phase _phase = Phase.Idle;

    public HandsFreeHexShortcutGate(HexShortcutBinding binding, HexShortcutMode mode)
    {
        _binding = binding;
        _mode = mode;
    }

    public bool IsIdle => _phase == Phase.Idle;
    public bool IsCapturing => _phase == Phase.Capturing;
    public bool IsStopping => _phase == Phase.Stopping;

    public HexShortcutKeyDecision ProcessKey(int virtualKey, bool isDown)
    {
        if (isDown) return ProcessKeyDown(virtualKey);
        return ProcessKeyUp(virtualKey);
    }

    private HexShortcutKeyDecision ProcessKeyDown(int virtualKey)
    {
        if (!_down.Add(virtualKey)) // auto-repeat: the key was already down
        {
            if (_suppress.Contains(virtualKey)) return SwallowOnly;
            if (_phase != Phase.Idle && _chord.Contains(virtualKey)) return SwallowOnly;
            return Pass;
        }

        // Key chords complete on their non-modifier key; a modifier pressed after the key has already reached the
        // app cannot be un-sent without leaking the key, so that press order is intentionally not treated as a
        // trigger (normal order: modifiers first, then the key). Modifier-only bindings complete on a modifier.
        var completes = _binding.CanCompleteOn(virtualKey) && _binding.Matches(_down);
        if (completes)
        {
            if (_phase == Phase.Idle)
            {
                BeginChord(virtualKey);
                _phase = Phase.Capturing;
                return new HexShortcutKeyDecision(true, HexShortcutTrigger.Start, false);
            }
            if (_phase == Phase.Capturing && _mode == HexShortcutMode.Toggle)
            {
                BeginChord(virtualKey);
                _phase = Phase.Stopping;
                return new HexShortcutKeyDecision(true, HexShortcutTrigger.Stop, false);
            }
            // Capturing (hold) or already stopping: swallow the chord so it cannot reach Hex's own shortcut,
            // but never signal another trigger.
            BeginChord(virtualKey);
            return SwallowOnly;
        }

        if (_suppress.Contains(virtualKey)) return SwallowOnly;
        if (_phase != Phase.Idle && _chord.Contains(virtualKey)) return SwallowOnly;
        return Pass;
    }

    private HexShortcutKeyDecision ProcessKeyUp(int virtualKey)
    {
        _down.Remove(virtualKey);
        var suppress = _suppress.Remove(virtualKey);
        var masked = _leakedMenu.Remove(virtualKey);
        var wasChordKey = _chord.Remove(virtualKey);

        var trigger = HexShortcutTrigger.None;
        if (wasChordKey && _phase == Phase.Capturing && _mode == HexShortcutMode.Hold)
        {
            // Hex's "lift any of the chord's keys ends the hold" semantics.
            _phase = Phase.Stopping;
            trigger = HexShortcutTrigger.Stop;
        }

        if (_chord.Count == 0)
        {
            // Defensive cleanup once every chord key is up; a new chord press while Stopping repopulates these.
            _suppress.Clear();
            _leakedMenu.Clear();
        }

        if (masked) return new HexShortcutKeyDecision(false, trigger, true);
        if (suppress) return new HexShortcutKeyDecision(true, trigger, false);
        return trigger == HexShortcutTrigger.None ? Pass : new HexShortcutKeyDecision(false, trigger, false);
    }

    private void BeginChord(int virtualKey)
    {
        foreach (var key in _binding.ChordVirtualKeys(_down))
        {
            _chord.Add(key);
            if (key == virtualKey)
            {
                _suppress.Add(key);
            }
            else if (HexShortcutBinding.IsMenuModifier(key))
            {
                // Already delivered to the foreground before the chord completed; its release will be masked.
                _leakedMenu.Add(key);
            }
        }
        _leakedMenu.Remove(virtualKey);
    }

    /// <summary>Called after the handoff ends (resumed, failed or aborted): arm for the next Start press.</summary>
    public void OnHandoffCompleted()
    {
        _phase = Phase.Idle;
    }

    public void Reset()
    {
        _phase = Phase.Idle;
        _down.Clear();
        _suppress.Clear();
        _leakedMenu.Clear();
        _chord.Clear();
    }
}

/// <summary>
/// Owns the hands-free Hex dictation shortcut hook/state machine and delivers Start/Stop triggers to the service.
/// In quiet UI harnesses or fake-Hex runs the hook is never installed (CanInstallHook checks both gates); tests
/// can still construct the listener without a hook and feed ProcessKey directly.
/// </summary>
internal sealed class HandsFreeHexShortcutListener : IDisposable
{
    private readonly HandsFreeHexShortcutGate _gate;
    private readonly LowLevelKeyboardHook? _hook;
    private readonly object _gateSync = new();
    private readonly object _signalSync = new();
    private readonly Queue<HexShortcutTrigger> _pending = new();
    private TaskCompletionSource<HexShortcutTrigger>? _waiter;
    private bool _disposed;

    public HandsFreeHexShortcutListener(HexShortcutBinding binding, HexShortcutMode mode, bool installHook)
    {
        Binding = binding;
        Mode = mode;
        _gate = new HandsFreeHexShortcutGate(binding, mode);
        if (installHook) _hook = new LowLevelKeyboardHook(OnHookKey);
    }

    public HexShortcutBinding Binding { get; }
    public HexShortcutMode Mode { get; }

    public bool IsHookActive => _hook is not null;

    /// <summary>Pure gate used by tests and by the real hook.</summary>
    public static bool CanInstallHook(bool quiet, string? hexOverridePath) => !quiet && string.IsNullOrWhiteSpace(hexOverridePath);

    /// <summary>
    /// The hook is installed only for real hands-free runs against the real Hex install: never in quiet UI/E2E
    /// harnesses and never when HEXVOICE_HEX_PATH points at fake Hex (or any test override).
    /// </summary>
    public static bool CanInstallHook() => CanInstallHook(UiTestMode.Quiet, Environment.GetEnvironmentVariable("HEXVOICE_HEX_PATH"));

    public bool Start()
    {
        if (_disposed || _hook is null) return false;
        var installed = _hook.Install();
        if (!installed) AppLog.Warn("HEX_SHORTCUT_HOOK_INSTALL_FAILED: hands-free Hex shortcut handoff is unavailable.");
        return installed;
    }

    /// <summary>
    /// Feed one physical key event (also the test seam). Returns what the hook should do; triggers are queued for
    /// WaitForTriggerAsync. The real hook calls this on its own thread, so the gate is synchronized.
    /// </summary>
    internal HexShortcutKeyDecision ProcessKey(int virtualKey, bool isDown)
    {
        if (_disposed) return new HexShortcutKeyDecision(false, HexShortcutTrigger.None, false);
        HexShortcutKeyDecision decision;
        lock (_gateSync) decision = _gate.ProcessKey(virtualKey, isDown);
        if (decision.Trigger != HexShortcutTrigger.None) Signal(decision.Trigger);
        return decision;
    }

    private bool OnHookKey(int virtualKey, int scanCode, bool isDown, bool isExtended)
    {
        var decision = ProcessKey(virtualKey, isDown);
        if (decision.MaskRelease)
        {
            // Swallow the Alt/Windows release and replay it with a harmless mask key so the foreground sees a
            // chord instead of an Alt/Start tap. If Windows refuses the injection (elevated foreground), let the
            // release through rather than leaving the key held.
            if (NativeMethods.SendMaskedKeyRelease(virtualKey, scanCode, isExtended)) return true;
            return false;
        }
        return decision.Swallow;
    }

    /// <summary>
    /// Waits for the next Start/Stop trigger. Triggers that arrive before this call are queued, so a fast
    /// press/release cannot be lost between the service's wait and the hook callback.
    /// </summary>
    public Task<HexShortcutTrigger> WaitForTriggerAsync(CancellationToken cancellationToken)
    {
        lock (_signalSync)
        {
            if (_pending.Count > 0) return Task.FromResult(_pending.Dequeue());
            _waiter ??= new TaskCompletionSource<HexShortcutTrigger>(TaskCreationOptions.RunContinuationsAsynchronously);
            return _waiter.Task.WaitAsync(cancellationToken);
        }
    }

    private void Signal(HexShortcutTrigger trigger)
    {
        lock (_signalSync)
        {
            if (_waiter is { } waiter)
            {
                _waiter = null;
                waiter.TrySetResult(trigger);
            }
            else
            {
                _pending.Enqueue(trigger);
            }
        }
    }

    /// <summary>
    /// Handoff ended (resumed after success/failure or aborted): re-arm the gate and drop any stale queued Stop
    /// trigger so it cannot be mistaken for the next Start. Keys still physically held stay suppressed until
    /// their own releases arrive.
    /// </summary>
    public void CompleteHandoff()
    {
        lock (_gateSync) _gate.OnHandoffCompleted();
        lock (_signalSync)
        {
            _pending.Clear();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _hook?.Dispose(); } catch { }
        try { lock (_gateSync) _gate.Reset(); } catch { }
        lock (_signalSync)
        {
            _pending.Clear();
            _waiter?.TrySetCanceled();
            _waiter = null;
        }
    }
}
