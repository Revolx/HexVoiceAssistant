using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class HandsFreeHexShortcutTests
{
    private const int LCtrl = 0xA2;
    private const int RCtrl = 0xA3;
    private const int LShift = 0xA0;
    private const int RShift = 0xA1;
    private const int LAlt = 0xA4;
    private const int RAlt = 0xA5;
    private const int LWin = 0x5B;
    private const int Space = 0x20;
    private const int K = 0x4B;
    private const int Tab = 0x09;
    private const int F4 = 0x73;

    private sealed class FakeClock
    {
        public long Now = 10_000;
        public void Advance(int milliseconds) => Now += milliseconds;
    }

    private static HexShortcutBinding Binding(string text)
    {
        Assert.True(HexShortcutBinding.TryParse(text, out var binding));
        return binding!;
    }

    private static (HandsFreeHexShortcutGate Gate, FakeClock Clock) Gate(string binding, HexShortcutMode mode = HexShortcutMode.Hold)
    {
        var clock = new FakeClock();
        return (new HandsFreeHexShortcutGate(Binding(binding), mode, () => clock.Now), clock);
    }

    private static void AssertDecision(HexShortcutKeyDecision decision, bool swallow, HexShortcutTrigger trigger, bool mask = false)
    {
        Assert.Equal(swallow, decision.Swallow);
        Assert.Equal(trigger, decision.Trigger);
        Assert.Equal(mask, decision.MaskRelease);
    }

    // ----- modifier-only: held-alone grace, pass modifier through, mask menu release -----

    [Fact]
    public void ModifierOnly_LeftOption_HiddenHeldAloneForGrace_CommitsStart_AndReleaseStopsWithMaskedAlt()
    {
        var (gate, clock) = Gate("left-option");

        // The Alt down passes through to the app (that is what keeps Alt+Tab etc. working).
        AssertDecision(gate.ProcessKey(LAlt, true), false, HexShortcutTrigger.None);
        Assert.True(gate.IsPending);
        clock.Advance(279);
        Assert.Equal(HexShortcutTrigger.None, gate.Tick());
        Assert.False(gate.IsCapturing);

        clock.Advance(1);
        Assert.Equal(HexShortcutTrigger.Start, gate.Tick());
        Assert.True(gate.IsCapturing);
        Assert.Equal(HexShortcutTrigger.None, gate.Tick()); // no double trigger

        // Releasing Left Alt stops Hold and masks the release so no Alt menu opens (Alt down was delivered).
        AssertDecision(gate.ProcessKey(LAlt, false), false, HexShortcutTrigger.Stop, mask: true);
        Assert.True(gate.IsStopping);
        AssertDecision(gate.ProcessKey(LAlt, true), true, HexShortcutTrigger.None); // modifier swallowed while Stopping
        AssertDecision(gate.ProcessKey(LAlt, false), true, HexShortcutTrigger.None);
        gate.OnHandoffCompleted();
        Assert.True(gate.IsIdle);
    }

    [Fact]
    public void ModifierOnly_QuickLoneTap_BeforeGrace_DoesNotHandOff_AndMasksTheRelease()
    {
        var (gate, clock) = Gate("left-option");
        AssertDecision(gate.ProcessKey(LAlt, true), false, HexShortcutTrigger.None);
        clock.Advance(100);
        Assert.Equal(HexShortcutTrigger.None, gate.Tick());
        AssertDecision(gate.ProcessKey(LAlt, false), false, HexShortcutTrigger.None, mask: true);
        clock.Advance(1000);
        Assert.Equal(HexShortcutTrigger.None, gate.Tick());
        Assert.True(gate.IsIdle);
        Assert.False(gate.IsPending);
    }

    [Theory]
    [InlineData(Tab)]
    [InlineData(F4)]
    public void ModifierOnly_AltChord_JoiningKeyBeforeGrace_CancelsCandidate_AndPassesEverything(int joinKey)
    {
        var (gate, clock) = Gate("left-option");
        AssertDecision(gate.ProcessKey(LAlt, true), false, HexShortcutTrigger.None);
        clock.Advance(100);
        // Alt+Tab / Alt+F4: the joining key cancels the candidate and passes through; Alt is already down.
        AssertDecision(gate.ProcessKey(joinKey, true), false, HexShortcutTrigger.None);
        Assert.False(gate.IsPending);
        clock.Advance(1000);
        Assert.Equal(HexShortcutTrigger.None, gate.Tick());
        Assert.True(gate.IsIdle);

        AssertDecision(gate.ProcessKey(joinKey, false), false, HexShortcutTrigger.None);
        // The joining key cleared the would-be menu mask: the normal Alt chord release passes.
        AssertDecision(gate.ProcessKey(LAlt, false), false, HexShortcutTrigger.None);
        Assert.True(gate.IsIdle);
    }

    [Fact]
    public void ModifierOnly_AltChord_ExtraModifierJoiningBeforeGrace_CancelsCandidate()
    {
        var (gate, clock) = Gate("control+option");
        AssertDecision(gate.ProcessKey(LCtrl, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LAlt, true), false, HexShortcutTrigger.None);
        Assert.True(gate.IsPending);
        clock.Advance(100);
        // Shift joins: another app's chord (e.g. input-language switch), not our shortcut.
        AssertDecision(gate.ProcessKey(LShift, true), false, HexShortcutTrigger.None);
        Assert.False(gate.IsPending);
        clock.Advance(1000);
        Assert.Equal(HexShortcutTrigger.None, gate.Tick());
        gate.ProcessKey(LShift, false);
        gate.ProcessKey(LAlt, false);
        gate.ProcessKey(LCtrl, false);
        Assert.True(gate.IsIdle);
    }

    [Fact]
    public void ModifierOnly_CtrlAlt_HeldAlone_Commits_AndMasksOnlyAltRelease()
    {
        var (gate, clock) = Gate("control+option");
        AssertDecision(gate.ProcessKey(LCtrl, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LAlt, true), false, HexShortcutTrigger.None);
        clock.Advance(300);
        Assert.Equal(HexShortcutTrigger.Start, gate.Tick());

        // Releasing Alt stops Hold and masks the Alt release; Ctrl is not a menu modifier, its release passes.
        AssertDecision(gate.ProcessKey(LAlt, false), false, HexShortcutTrigger.Stop, mask: true);
        AssertDecision(gate.ProcessKey(LCtrl, false), false, HexShortcutTrigger.None);
        Assert.True(gate.IsStopping);
    }

    [Fact]
    public void ModifierOnly_BothOptions_HeldAlone_Commits_AndMasksBothAltReleases()
    {
        var (gate, clock) = Gate("left-option+right-option");
        AssertDecision(gate.ProcessKey(LAlt, true), false, HexShortcutTrigger.None); // incomplete: still just an Alt
        Assert.False(gate.IsPending);
        AssertDecision(gate.ProcessKey(RAlt, true), false, HexShortcutTrigger.None);
        Assert.True(gate.IsPending);
        clock.Advance(300);
        Assert.Equal(HexShortcutTrigger.Start, gate.Tick());

        AssertDecision(gate.ProcessKey(LAlt, false), false, HexShortcutTrigger.Stop, mask: true);
        AssertDecision(gate.ProcessKey(RAlt, false), false, HexShortcutTrigger.None, mask: true);
        Assert.True(gate.IsStopping);
    }

    [Fact]
    public void ModifierOnly_Toggle_SecondCommittedPressStops_NotTheRelease()
    {
        var (gate, clock) = Gate("left-option", HexShortcutMode.Toggle);
        gate.ProcessKey(LAlt, true);
        clock.Advance(300);
        Assert.Equal(HexShortcutTrigger.Start, gate.Tick());
        Assert.True(gate.IsCapturing);

        // Release after a toggle start: no Stop, but the Alt release is still masked.
        AssertDecision(gate.ProcessKey(LAlt, false), false, HexShortcutTrigger.None, mask: true);
        Assert.True(gate.IsCapturing);

        gate.ProcessKey(LAlt, true);
        clock.Advance(100);
        Assert.Equal(HexShortcutTrigger.None, gate.Tick()); // must hold alone again
        clock.Advance(200);
        Assert.Equal(HexShortcutTrigger.Stop, gate.Tick());
        Assert.True(gate.IsStopping);
        AssertDecision(gate.ProcessKey(LAlt, false), false, HexShortcutTrigger.None, mask: true);
        gate.OnHandoffCompleted();
        Assert.True(gate.IsIdle);
    }

    [Fact]
    public void ModifierOnly_Toggle_AltTabDuringActiveDictation_DoesNotStop()
    {
        var (gate, clock) = Gate("left-option", HexShortcutMode.Toggle);
        gate.ProcessKey(LAlt, true);
        clock.Advance(300);
        gate.Tick();
        gate.ProcessKey(LAlt, false);

        gate.ProcessKey(LAlt, true);
        gate.ProcessKey(Tab, true); // cancels the candidate: Alt+Tab is another app's chord
        clock.Advance(1000);
        Assert.Equal(HexShortcutTrigger.None, gate.Tick());
        Assert.True(gate.IsCapturing);
        gate.ProcessKey(Tab, false);
        gate.ProcessKey(LAlt, false);
        Assert.True(gate.IsCapturing);
    }

    [Fact]
    public void ModifierOnly_PressDuringStopping_IsSwallowed_AndReArmsAfterCompleteHandoff()
    {
        var (gate, clock) = Gate("left-option");
        gate.ProcessKey(LAlt, true);
        clock.Advance(300);
        gate.Tick();
        AssertDecision(gate.ProcessKey(LAlt, false), false, HexShortcutTrigger.Stop, mask: true);
        Assert.True(gate.IsStopping);

        AssertDecision(gate.ProcessKey(LAlt, true), true, HexShortcutTrigger.None);
        clock.Advance(1000);
        Assert.Equal(HexShortcutTrigger.None, gate.Tick());
        AssertDecision(gate.ProcessKey(LAlt, false), true, HexShortcutTrigger.None);

        gate.OnHandoffCompleted();
        gate.ProcessKey(LAlt, true);
        clock.Advance(300);
        Assert.Equal(HexShortcutTrigger.Start, gate.Tick());
    }

    [Fact]
    public void ModifierOnly_CompletePolledRelease_StopsHold_AndDoesNotDoubleTrigger()
    {
        var (gate, clock) = Gate("left-option");
        gate.ProcessKey(LAlt, true);
        clock.Advance(300);
        gate.Tick();
        Assert.True(gate.IsCapturing);

        Assert.True(gate.CompletePolledRelease()); // GetAsyncKeyState said Alt is up
        Assert.True(gate.IsStopping);
        AssertDecision(gate.ProcessKey(LAlt, false), false, HexShortcutTrigger.None); // late key-up: no Stop trigger
        AssertDecision(gate.ProcessKey(LAlt, true), true, HexShortcutTrigger.None); // Stopping still swallows
        AssertDecision(gate.ProcessKey(LAlt, false), true, HexShortcutTrigger.None);
    }

    [Fact]
    public void ModifierOnly_CompletePolledRelease_BeforeCommit_CancelsCandidate()
    {
        var (gate, clock) = Gate("left-option");
        gate.ProcessKey(LAlt, true);
        clock.Advance(100);
        Assert.False(gate.CompletePolledRelease()); // not capturing: no Stop
        clock.Advance(1000);
        Assert.Equal(HexShortcutTrigger.None, gate.Tick());
        Assert.True(gate.IsIdle);
    }

    // ----- key chords: unchanged immediate behaviour + Alt/Win mask -----

    [Fact]
    public void Hold_Chord_ModifiersPass_TriggerAndItsReleaseAreSwallowed_ReleaseAnyChordKeyStops()
    {
        var (gate, _) = Gate("control+shift+space");
        AssertDecision(gate.ProcessKey(LCtrl, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LShift, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(Space, true), true, HexShortcutTrigger.Start);
        AssertDecision(gate.ProcessKey(Space, true), true, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(Space, false), true, HexShortcutTrigger.Stop);
        AssertDecision(gate.ProcessKey(LShift, false), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LCtrl, false), false, HexShortcutTrigger.None);
    }

    [Fact]
    public void Hold_Chord_ReleasingAModifierFirstAlsoStops()
    {
        var (gate, _) = Gate("control+shift+space");
        gate.ProcessKey(LCtrl, true);
        gate.ProcessKey(LShift, true);
        gate.ProcessKey(Space, true);
        AssertDecision(gate.ProcessKey(LCtrl, false), false, HexShortcutTrigger.Stop);
        gate.ProcessKey(LShift, false);
        AssertDecision(gate.ProcessKey(Space, false), true, HexShortcutTrigger.None);
    }

    [Fact]
    public void Hold_AltChord_WhenAltReleaseComesAfterTrigger_MasksTheLeakedAltRelease()
    {
        var (gate, _) = Gate("control+alt+space");
        AssertDecision(gate.ProcessKey(LCtrl, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LAlt, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(Space, true), true, HexShortcutTrigger.Start);
        AssertDecision(gate.ProcessKey(Space, false), true, HexShortcutTrigger.Stop);
        AssertDecision(gate.ProcessKey(LAlt, false), false, HexShortcutTrigger.None, mask: true);
        AssertDecision(gate.ProcessKey(LCtrl, false), false, HexShortcutTrigger.None);
    }

    [Fact]
    public void Hold_AltChord_WhenAltIsReleasedFirst_MasksAndStopsInOneDecision()
    {
        var (gate, _) = Gate("control+alt+space");
        gate.ProcessKey(LCtrl, true);
        gate.ProcessKey(LAlt, true);
        gate.ProcessKey(Space, true);
        AssertDecision(gate.ProcessKey(LAlt, false), false, HexShortcutTrigger.Stop, mask: true);
        AssertDecision(gate.ProcessKey(Space, false), true, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LCtrl, false), false, HexShortcutTrigger.None);
    }

    [Fact]
    public void Hold_WinChord_MasksLeakedWindowsReleaseToo()
    {
        var (gate, _) = Gate("control+win+space");
        gate.ProcessKey(LCtrl, true);
        gate.ProcessKey(LWin, true);
        gate.ProcessKey(Space, true);
        gate.ProcessKey(Space, false);
        AssertDecision(gate.ProcessKey(LWin, false), false, HexShortcutTrigger.None, mask: true);
        AssertDecision(gate.ProcessKey(LCtrl, false), false, HexShortcutTrigger.None);
    }

    [Fact]
    public void ExtraModifierOrKeyBlocksTheChord_AndPassesThrough()
    {
        var (gate, _) = Gate("control+shift+space");
        AssertDecision(gate.ProcessKey(LCtrl, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LAlt, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LShift, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(Space, true), false, HexShortcutTrigger.None);
        Assert.True(gate.IsIdle);
        gate.ProcessKey(Space, false);
        gate.ProcessKey(LAlt, false);
        gate.ProcessKey(LShift, false);
        gate.ProcessKey(LCtrl, false);

        AssertDecision(gate.ProcessKey(LCtrl, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LShift, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(K, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(Space, true), false, HexShortcutTrigger.None);
        Assert.True(gate.IsIdle);
    }

    [Fact]
    public void KeyPressedBeforeItsModifiers_DoesNotTrigger_NoKeyLeak()
    {
        var (gate, _) = Gate("control+shift+space");
        AssertDecision(gate.ProcessKey(Space, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LCtrl, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LShift, true), false, HexShortcutTrigger.None);
        Assert.True(gate.IsIdle);
        gate.ProcessKey(LShift, false);
        gate.ProcessKey(LCtrl, false);
        gate.ProcessKey(Space, false);
        Assert.True(gate.IsIdle);
    }

    [Fact]
    public void Stopping_RePressedChordIsSwallowedAndNeverSignalsAgain()
    {
        var (gate, _) = Gate("control+shift+space");
        gate.ProcessKey(LCtrl, true);
        gate.ProcessKey(LShift, true);
        gate.ProcessKey(Space, true);
        AssertDecision(gate.ProcessKey(Space, false), true, HexShortcutTrigger.Stop);
        AssertDecision(gate.ProcessKey(Space, true), true, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(Space, false), true, HexShortcutTrigger.None);
        gate.ProcessKey(LShift, false);
        gate.ProcessKey(LCtrl, false);
        Assert.True(gate.IsStopping);
        gate.OnHandoffCompleted();
        gate.ProcessKey(LCtrl, true);
        gate.ProcessKey(LShift, true);
        AssertDecision(gate.ProcessKey(Space, true), true, HexShortcutTrigger.Start);
    }

    [Fact]
    public void Toggle_Chord_StopsOnlyOnAFullSecondPress_NotPartialPresses()
    {
        var (gate, _) = Gate("control+shift+space", HexShortcutMode.Toggle);
        gate.ProcessKey(LCtrl, true);
        gate.ProcessKey(LShift, true);
        AssertDecision(gate.ProcessKey(Space, true), true, HexShortcutTrigger.Start);
        gate.ProcessKey(Space, false);
        gate.ProcessKey(LShift, false);
        gate.ProcessKey(LCtrl, false);

        AssertDecision(gate.ProcessKey(LCtrl, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LShift, true), false, HexShortcutTrigger.None);
        gate.ProcessKey(LCtrl, false);
        gate.ProcessKey(LShift, false);

        gate.ProcessKey(LCtrl, true);
        gate.ProcessKey(LShift, true);
        AssertDecision(gate.ProcessKey(Space, true), true, HexShortcutTrigger.Stop);
    }

    // ----- listener: queued triggers, timer-driven commit, polled release, gate -----

    [Fact]
    public async Task Listener_TickCommitsHeldAloneStart_AndQueuesStopOnRelease()
    {
        var clock = new FakeClock();
        using var listener = new HandsFreeHexShortcutListener(Binding("left-option"), HexShortcutMode.Hold, installHook: false,
            clock: () => clock.Now, modifierGrace: TimeSpan.FromMilliseconds(280));
        Assert.False(listener.IsHookActive);
        Assert.False(listener.Start()); // no hook was requested (test construction)

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        Assert.Equal(HexShortcutTrigger.None, listener.ProcessKey(LAlt, true).Trigger);
        clock.Advance(300);
        Assert.Equal(HexShortcutTrigger.Start, listener.Tick());
        Assert.Equal(HexShortcutTrigger.Start, await listener.WaitForTriggerAsync(cts.Token));

        Assert.Equal(HexShortcutTrigger.Stop, listener.ProcessKey(LAlt, false).Trigger);
        Assert.Equal(HexShortcutTrigger.Stop, await listener.WaitForTriggerAsync(cts.Token));

        listener.CompleteHandoff();
        listener.ProcessKey(LAlt, true);
        clock.Advance(300);
        listener.Tick();
        Assert.Equal(HexShortcutTrigger.Start, await listener.WaitForTriggerAsync(cts.Token));
    }

    [Fact]
    public async Task Listener_CompleteHandoffDropsAStaleStopTrigger()
    {
        var clock = new FakeClock();
        using var listener = new HandsFreeHexShortcutListener(Binding("left-option"), HexShortcutMode.Hold, installHook: false,
            clock: () => clock.Now, modifierGrace: TimeSpan.FromMilliseconds(10));
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        listener.ProcessKey(LAlt, true);
        clock.Advance(20);
        listener.Tick();
        Assert.Equal(HexShortcutTrigger.Start, await listener.WaitForTriggerAsync(cts.Token));

        listener.ProcessKey(LAlt, false); // Stop queued (e.g. the Hex start failed and nobody awaited it)
        listener.CompleteHandoff();       // must drop the stale Stop
        listener.ProcessKey(LAlt, true);
        clock.Advance(20);
        listener.Tick();
        Assert.Equal(HexShortcutTrigger.Start, await listener.WaitForTriggerAsync(cts.Token));
    }

    [Fact]
    public void Listener_CompletePolledRelease_ReachesTheGate()
    {
        var clock = new FakeClock();
        using var listener = new HandsFreeHexShortcutListener(Binding("left-option"), HexShortcutMode.Hold, installHook: false,
            clock: () => clock.Now, modifierGrace: TimeSpan.FromMilliseconds(10));
        listener.ProcessKey(LAlt, true);
        clock.Advance(20);
        listener.Tick();
        listener.CompletePolledRelease();
        // After the polled release the gate is Stopping: the late key-up must not queue another trigger.
        Assert.Equal(HexShortcutTrigger.None, listener.ProcessKey(LAlt, false).Trigger);
    }

    [Fact]
    public void CanInstallHook_IsAllowedOnlyOutsideQuietAndFakeHexEnvironments()
    {
        Assert.True(HandsFreeHexShortcutListener.CanInstallHook(quiet: false, hexOverridePath: null));
        Assert.True(HandsFreeHexShortcutListener.CanInstallHook(quiet: false, hexOverridePath: ""));
        Assert.True(HandsFreeHexShortcutListener.CanInstallHook(quiet: false, hexOverridePath: "   "));
        Assert.False(HandsFreeHexShortcutListener.CanInstallHook(quiet: true, hexOverridePath: null));
        Assert.False(HandsFreeHexShortcutListener.CanInstallHook(quiet: false, hexOverridePath: @"C:\fake\hex.exe"));
        Assert.False(HandsFreeHexShortcutListener.CanInstallHook(quiet: true, hexOverridePath: @"C:\fake\hex.exe"));
    }

    [Fact]
    public void IsPhysicallyHeld_ChecksAllRequiredKeysAndSides()
    {
        var leftAlt = Binding("left-option");
        Assert.True(leftAlt.IsPhysicallyHeld(new HashSet<int> { LAlt }.Contains));
        Assert.False(leftAlt.IsPhysicallyHeld(new HashSet<int> { RAlt }.Contains));
        Assert.True(leftAlt.IsPhysicallyHeld(new HashSet<int> { LAlt, RAlt }.Contains)); // extra alt does not look like a release

        var ctrlAlt = Binding("control+option");
        Assert.True(ctrlAlt.IsPhysicallyHeld(new HashSet<int> { LCtrl, LAlt }.Contains));
        Assert.True(ctrlAlt.IsPhysicallyHeld(new HashSet<int> { RCtrl, RAlt }.Contains));
        Assert.False(ctrlAlt.IsPhysicallyHeld(new HashSet<int> { LAlt }.Contains));

        var both = Binding("left-option+right-option");
        Assert.True(both.IsPhysicallyHeld(new HashSet<int> { LAlt, RAlt }.Contains));
        Assert.False(both.IsPhysicallyHeld(new HashSet<int> { LAlt }.Contains));

        var chord = Binding("control+shift+space");
        Assert.True(chord.IsPhysicallyHeld(new HashSet<int> { LCtrl, LShift, Space }.Contains));
        Assert.False(chord.IsPhysicallyHeld(new HashSet<int> { LCtrl, LShift }.Contains));
    }
}
