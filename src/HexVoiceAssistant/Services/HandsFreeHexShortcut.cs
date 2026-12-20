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
/// Pure state machine for Hex's own dictation shortcut while hands-free is on.
/// <para>
/// Key chords (e.g. Ctrl+Shift+Space) keep the immediate behaviour: the trigger key is swallowed, already-delivered
/// Ctrl/Shift stay through, and a leaked Alt/Windows release is masked.
/// </para>
/// <para>
/// Modifier-only bindings (default left-option, Ctrl+Alt, both Options, …) are Hex-style held-alone gestures:
/// the modifier key-down is delivered to the app and a candidate starts; after a short grace (~280 ms) with the
/// chord still held and no other key or modifier joining, the candidate commits and signals Start (Hold stops on
/// release; Toggle stops on the next committed press). If anything joins before the grace, the candidate is simply
/// cancelled and all keys pass normally, so Alt+Tab, Alt+F4 and other Alt chords keep working. A quick lone tap
/// never hands off and its release is swallowed/masked so no Alt/Windows menu opens.
/// </para>
/// </summary>
internal sealed class HandsFreeHexShortcutGate
{
    public static readonly TimeSpan DefaultModifierGrace = TimeSpan.FromMilliseconds(280);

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
    private readonly bool _modifierOnly;
    private readonly Func<long> _clock;
    private readonly long _graceMs;

    private readonly HashSet<int> _down = new();
    private readonly HashSet<int> _suppress = new();
    private readonly HashSet<int> _leakedMenu = new();
    private readonly HashSet<int> _chord = new();
    private Phase _phase = Phase.Idle;

    // Modifier-only held-alone candidate (start or toggle stop), committed by Tick() once the grace elapses.
    private bool _pending;
    private long _pendingDeadlineMs;
    private HexShortcutTrigger _pendingIntent;

    public HandsFreeHexShortcutGate(HexShortcutBinding binding, HexShortcutMode mode, Func<long>? clock = null, TimeSpan? modifierGrace = null)
    {
        _binding = binding;
        _mode = mode;
        _modifierOnly = binding.IsModifierOnly;
        _clock = clock ?? (() => Environment.TickCount64);
        _graceMs = (long)Math.Max(0, (modifierGrace ?? DefaultModifierGrace).TotalMilliseconds);
    }

    public bool IsIdle => _phase == Phase.Idle;
    public bool IsCapturing => _phase == Phase.Capturing;
    public bool IsStopping => _phase == Phase.Stopping;
    public bool IsPending => _pending;

    public HexShortcutKeyDecision ProcessKey(int virtualKey, bool isDown)
    {
        if (_modifierOnly) return isDown ? ModifierDown(virtualKey) : ModifierUp(virtualKey);
        return isDown ? ProcessKeyDown(virtualKey) : ProcessKeyUp(virtualKey);
    }

    /// <summary>
    /// Advances the modifier-only grace timer. Returns Start/Stop when a held-alone candidate commits.
    /// The listener drives this from a short timer on the hook thread (tests call it directly with a fake clock).
    /// </summary>
    public HexShortcutTrigger Tick()
    {
        if (!_pending) return HexShortcutTrigger.None;
        if (_clock() < _pendingDeadlineMs) return HexShortcutTrigger.None;
        _pending = false;
        var intent = _pendingIntent;
        if (intent == HexShortcutTrigger.Start) _phase = Phase.Capturing;
        else if (intent == HexShortcutTrigger.Stop) _phase = Phase.Stopping;
        return intent;
    }

    // ----- modifier-only: held-alone grace, pass the modifier through, mask menu releases -----

    private HexShortcutKeyDecision ModifierDown(int virtualKey)
    {
        if (!_down.Add(virtualKey))
        {
            // Auto-repeat carries no new information; a modifier swallowed while Stopping stays swallowed.
            return _suppress.Contains(virtualKey) ? SwallowOnly : Pass;
        }

        if (_phase == Phase.Stopping)
        {
            // Hex's own shortcut is active again while we finish/resume; don't let a new modifier-only chord start
            // Hex's native capture. (A short window; non-modifier keys still pass.)
            if (HexShortcutBinding.IsModifierVirtualKey(virtualKey))
            {
                _suppress.Add(virtualKey);
                return SwallowOnly;
            }
            return Pass;
        }

        if (_pending)
        {
            // Any other key or non-chord modifier joining before the grace makes this another app's chord
            // (Alt+Tab, Alt+F4, Alt+Shift, …): cancel the candidate and let everything through. The joining
            // key also clears the would-be menu mask, so the normal Alt chord release is not swallowed.
            _pending = false;
            _leakedMenu.Clear();
            return Pass;
        }

        if (_binding.Matches(_down))
        {
            _pending = true;
            _pendingDeadlineMs = _clock() + _graceMs;
            _pendingIntent = _phase == Phase.Capturing ? HexShortcutTrigger.Stop : HexShortcutTrigger.Start;
            foreach (var key in _binding.ChordVirtualKeys(_down))
            {
                if (HexShortcutBinding.IsMenuModifier(key)) _leakedMenu.Add(key);
            }
        }
        // The key-down has already reached the foreground app (and Hex's hook): that is what keeps Alt+Tab alive.
        return Pass;
    }

    private HexShortcutKeyDecision ModifierUp(int virtualKey)
    {
        var wasHolding = _binding.Matches(_down);
        var wasDown = _down.Remove(virtualKey);

        if (_pending)
        {
            // Quick lone modifier tap (< grace): no handoff; the menu release is swallowed/masked below.
            _pending = false;
            return _leakedMenu.Remove(virtualKey) ? new HexShortcutKeyDecision(false, HexShortcutTrigger.None, true) : Pass;
        }

        var suppressed = _suppress.Remove(virtualKey);
        var menu = _leakedMenu.Remove(virtualKey);
        if (!wasDown)
        {
            // Key-up whose key-down we never saw (missed after a hook swap / replay): still mask a menu release.
            if (menu) return new HexShortcutKeyDecision(false, HexShortcutTrigger.None, true);
            return suppressed ? SwallowOnly : Pass;
        }

        var trigger = HexShortcutTrigger.None;
        if (wasHolding && _phase == Phase.Capturing && _mode == HexShortcutMode.Hold)
        {
            _phase = Phase.Stopping;
            trigger = HexShortcutTrigger.Stop;
        }

        if (menu) return new HexShortcutKeyDecision(false, trigger, true);
        if (suppressed) return new HexShortcutKeyDecision(true, trigger, false);
        return trigger == HexShortcutTrigger.None ? Pass : new HexShortcutKeyDecision(false, trigger, false);
    }

    /// <summary>
    /// The hook missed the physical release (for example Hex re-armed its hook above ours and swallowed it).
    /// GetAsyncKeyState says the chord is no longer held: drop stale key/pending state and, for a Hold capture,
    /// move to Stopping. Returns true when this completes a Hold capture.
    /// </summary>
    public bool CompletePolledRelease()
    {
        _pending = false;
        var stop = false;
        if (_phase == Phase.Capturing && _mode == HexShortcutMode.Hold)
        {
            _phase = Phase.Stopping;
            stop = true;
        }
        _down.Clear();
        _leakedMenu.Clear();
        _suppress.Clear();
        _chord.Clear();
        return stop;
    }

    // ----- key chords: immediate, trigger key swallowed, Alt/Win releases masked -----

    private HexShortcutKeyDecision ProcessKeyDown(int virtualKey)
    {
        if (!_down.Add(virtualKey))
        {
            if (_suppress.Contains(virtualKey)) return SwallowOnly;
            if (_phase != Phase.Idle && _chord.Contains(virtualKey)) return SwallowOnly;
            return Pass;
        }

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
            _phase = Phase.Stopping;
            trigger = HexShortcutTrigger.Stop;
        }

        if (_chord.Count == 0)
        {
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
            if (key == virtualKey) _suppress.Add(key);
            else if (HexShortcutBinding.IsMenuModifier(key)) _leakedMenu.Add(key);
        }
        _leakedMenu.Remove(virtualKey);
    }

    /// <summary>Called after the handoff ends (resumed, failed or aborted): arm for the next Start press.</summary>
    public void OnHandoffCompleted()
    {
        _pending = false;
        _phase = Phase.Idle;
    }

    public void Reset()
    {
        _pending = false;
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
/// can still construct the listener without a hook and feed ProcessKey/Tick directly.
/// </summary>
internal sealed class HandsFreeHexShortcutListener : IDisposable
{
    private readonly HandsFreeHexShortcutGate _gate;
    private readonly LowLevelKeyboardHook? _hook;
    private readonly object _gateSync = new();
    private readonly object _signalSync = new();
    private readonly Queue<HexShortcutTrigger> _pending = new();
    private readonly int _tickIntervalMs;
    private TaskCompletionSource<HexShortcutTrigger>? _waiter;
    private System.Threading.Timer? _tickTimer;
    private bool _disposed;

    public HandsFreeHexShortcutListener(HexShortcutBinding binding, HexShortcutMode mode, bool installHook,
        Func<long>? clock = null, TimeSpan? modifierGrace = null, int tickIntervalMs = 20)
    {
        Binding = binding;
        Mode = mode;
        _gate = new HandsFreeHexShortcutGate(binding, mode, clock, modifierGrace);
        _tickIntervalMs = Math.Max(5, tickIntervalMs);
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
        if (!installed)
        {
            AppLog.Warn("HEX_SHORTCUT_HOOK_INSTALL_FAILED: hands-free Hex shortcut handoff is unavailable.");
            return false;
        }
        // Drives the modifier-only held-alone grace (and lets a joined key cancel before commit).
        _tickTimer = new System.Threading.Timer(_ => Tick(), null, _tickIntervalMs, _tickIntervalMs);
        return true;
    }

    /// <summary>
    /// Re-installs our low-level hook above Hex's after a HUD settings write (Hex may restart its listener and
    /// install its own hook above ours) or after dictation start.
    /// </summary>
    public bool RearmHook()
    {
        if (_disposed || _hook is null) return false;
        try { return _hook.Reinstall(); }
        catch (Exception ex)
        {
            AppLog.Warn("HEX_SHORTCUT_HOOK_REINSTALL_FAILED: " + ex.GetType().Name + ": " + ex.Message);
            return false;
        }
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

    /// <summary>Advances the modifier-only grace timer (timer callback in real runs, direct in tests).</summary>
    internal HexShortcutTrigger Tick()
    {
        if (_disposed) return HexShortcutTrigger.None;
        HexShortcutTrigger trigger;
        lock (_gateSync) trigger = _gate.Tick();
        if (trigger != HexShortcutTrigger.None) Signal(trigger);
        return trigger;
    }

    /// <summary>Tell the gate that GetAsyncKeyState found the chord physically released while the hook missed it.</summary>
    internal void CompletePolledRelease()
    {
        if (_disposed) return;
        lock (_gateSync) _gate.CompletePolledRelease();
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
    /// trigger so it cannot be mistaken for the next Start. Keys still physically held stay tracked until their
    /// own releases arrive.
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
        try { _tickTimer?.Dispose(); } catch { }
        _tickTimer = null;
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
