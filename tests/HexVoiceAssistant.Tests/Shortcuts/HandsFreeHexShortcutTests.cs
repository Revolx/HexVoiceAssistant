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

    private static HexShortcutBinding Binding(string text)
    {
        Assert.True(HexShortcutBinding.TryParse(text, out var binding));
        return binding!;
    }

    private static HandsFreeHexShortcutGate Gate(string binding, HexShortcutMode mode = HexShortcutMode.Hold) =>
        new(Binding(binding), mode);

    private static void AssertDecision(HexShortcutKeyDecision decision, bool swallow, HexShortcutTrigger trigger, bool mask = false)
    {
        Assert.Equal(swallow, decision.Swallow);
        Assert.Equal(trigger, decision.Trigger);
        Assert.Equal(mask, decision.MaskRelease);
    }

    [Fact]
    public void Hold_LeftOption_SwallowsModifierDownRepeatAndUp_StartsThenStops()
    {
        var gate = Gate("left-option");

        AssertDecision(gate.ProcessKey(LAlt, true), true, HexShortcutTrigger.Start);
        AssertDecision(gate.ProcessKey(LAlt, true), true, HexShortcutTrigger.None); // auto-repeat stays swallowed
        AssertDecision(gate.ProcessKey(LAlt, false), true, HexShortcutTrigger.Stop);
        Assert.True(gate.IsStopping);

        gate.OnHandoffCompleted();
        Assert.True(gate.IsIdle);
        AssertDecision(gate.ProcessKey(LAlt, true), true, HexShortcutTrigger.Start);
    }

    [Fact]
    public void Toggle_LeftOption_StartsOnFirstPress_StopsOnSecondPress_AndReArmsAfterCompletion()
    {
        var gate = Gate("left-option", HexShortcutMode.Toggle);

        AssertDecision(gate.ProcessKey(LAlt, true), true, HexShortcutTrigger.Start);
        Assert.True(gate.IsCapturing);
        AssertDecision(gate.ProcessKey(LAlt, false), true, HexShortcutTrigger.None); // release does not stop in toggle mode

        AssertDecision(gate.ProcessKey(LAlt, true), true, HexShortcutTrigger.Stop);
        Assert.True(gate.IsStopping);
        AssertDecision(gate.ProcessKey(LAlt, false), true, HexShortcutTrigger.None);

        // A further press before the handoff completes is swallowed but must not signal another stop.
        AssertDecision(gate.ProcessKey(LAlt, true), true, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LAlt, false), true, HexShortcutTrigger.None);

        gate.OnHandoffCompleted();
        AssertDecision(gate.ProcessKey(LAlt, true), true, HexShortcutTrigger.Start);
    }

    [Fact]
    public void Hold_Chord_ModifiersPass_TriggerAndItsReleaseAreSwallowed_ReleaseAnyChordKeyStops()
    {
        var gate = Gate("control+shift+space");

        AssertDecision(gate.ProcessKey(LCtrl, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LShift, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(Space, true), true, HexShortcutTrigger.Start);
        AssertDecision(gate.ProcessKey(Space, true), true, HexShortcutTrigger.None); // repeat
        AssertDecision(gate.ProcessKey(Space, false), true, HexShortcutTrigger.Stop);
        AssertDecision(gate.ProcessKey(LShift, false), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LCtrl, false), false, HexShortcutTrigger.None);
    }

    [Fact]
    public void Hold_Chord_ReleasingAModifierFirstAlsoStops()
    {
        var gate = Gate("control+shift+space");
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
        var gate = Gate("control+alt+space");
        AssertDecision(gate.ProcessKey(LCtrl, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LAlt, true), false, HexShortcutTrigger.None); // already delivered to the foreground
        AssertDecision(gate.ProcessKey(Space, true), true, HexShortcutTrigger.Start);
        AssertDecision(gate.ProcessKey(Space, false), true, HexShortcutTrigger.Stop);

        // The Alt release was already seen as a press by the foreground; mask it so no menu opens.
        AssertDecision(gate.ProcessKey(LAlt, false), false, HexShortcutTrigger.None, mask: true);
        AssertDecision(gate.ProcessKey(LCtrl, false), false, HexShortcutTrigger.None);
    }

    [Fact]
    public void Hold_AltChord_WhenAltIsReleasedFirst_MasksAndStopsInOneDecision()
    {
        var gate = Gate("control+alt+space");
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
        var gate = Gate("control+win+space");
        gate.ProcessKey(LCtrl, true);
        gate.ProcessKey(LWin, true);
        gate.ProcessKey(Space, true);
        gate.ProcessKey(Space, false);

        AssertDecision(gate.ProcessKey(LWin, false), false, HexShortcutTrigger.None, mask: true);
        AssertDecision(gate.ProcessKey(LCtrl, false), false, HexShortcutTrigger.None);
    }

    [Fact]
    public void Hold_ModifierOnlyCtrlAlt_AltLast_SwallowsAlt_NoMaskNeeded()
    {
        var gate = Gate("control+option");
        AssertDecision(gate.ProcessKey(LCtrl, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LAlt, true), true, HexShortcutTrigger.Start);

        // Ctrl was delivered before the chord completed, but Ctrl is not a menu modifier: its release passes.
        AssertDecision(gate.ProcessKey(LCtrl, false), false, HexShortcutTrigger.Stop);
        AssertDecision(gate.ProcessKey(LAlt, false), true, HexShortcutTrigger.None);
    }

    [Fact]
    public void Hold_ModifierOnlyCtrlAlt_AltFirst_MasksLeakedAltAndStops()
    {
        var gate = Gate("control+option");
        AssertDecision(gate.ProcessKey(LAlt, true), false, HexShortcutTrigger.None); // leaked (needs Ctrl)
        AssertDecision(gate.ProcessKey(LCtrl, true), true, HexShortcutTrigger.Start);

        AssertDecision(gate.ProcessKey(LAlt, false), false, HexShortcutTrigger.Stop, mask: true);
        AssertDecision(gate.ProcessKey(LCtrl, false), true, HexShortcutTrigger.None);
    }

    [Fact]
    public void Hold_BothOptions_MasksTheLeakedFirstAlt()
    {
        var gate = Gate("left-option+right-option");
        AssertDecision(gate.ProcessKey(LAlt, true), false, HexShortcutTrigger.None); // left alone is not the chord
        AssertDecision(gate.ProcessKey(RAlt, true), true, HexShortcutTrigger.Start);

        AssertDecision(gate.ProcessKey(LAlt, false), false, HexShortcutTrigger.Stop, mask: true);
        AssertDecision(gate.ProcessKey(RAlt, false), true, HexShortcutTrigger.None);
    }

    [Fact]
    public void ExtraModifierOrKeyBlocksTheChord_AndPassesThrough()
    {
        var gate = Gate("control+shift+space");
        AssertDecision(gate.ProcessKey(LCtrl, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LAlt, true), false, HexShortcutTrigger.None); // extra Alt
        AssertDecision(gate.ProcessKey(LShift, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(Space, true), false, HexShortcutTrigger.None); // not the chord: pass
        Assert.True(gate.IsIdle);

        gate.ProcessKey(Space, false);
        gate.ProcessKey(LAlt, false);
        gate.ProcessKey(LShift, false);
        gate.ProcessKey(LCtrl, false);

        // Extra non-modifier key also prevents a match.
        AssertDecision(gate.ProcessKey(LCtrl, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LShift, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(K, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(Space, true), false, HexShortcutTrigger.None);
        Assert.True(gate.IsIdle);
    }

    [Fact]
    public void KeyPressedBeforeItsModifiers_DoesNotTrigger_NoKeyLeak()
    {
        // The key would already have reached the foreground; matching on a later modifier would leak a typed
        // Space. The handoff is armed only for the normal order (modifiers, then the key).
        var gate = Gate("control+shift+space");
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
        var gate = Gate("control+shift+space");
        gate.ProcessKey(LCtrl, true);
        gate.ProcessKey(LShift, true);
        gate.ProcessKey(Space, true);
        AssertDecision(gate.ProcessKey(Space, false), true, HexShortcutTrigger.Stop);

        // Modifiers are still down; pressing Space again completes the chord while the handoff is stopping.
        AssertDecision(gate.ProcessKey(Space, true), true, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(Space, false), true, HexShortcutTrigger.None);
        gate.ProcessKey(LShift, false);
        gate.ProcessKey(LCtrl, false);
        Assert.True(gate.IsStopping);

        gate.OnHandoffCompleted();
        AssertDecision(gate.ProcessKey(LCtrl, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LShift, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(Space, true), true, HexShortcutTrigger.Start);
    }

    [Fact]
    public void Toggle_Chord_StopsOnlyOnAFullSecondPress_NotPartialPresses()
    {
        var gate = Gate("control+shift+space", HexShortcutMode.Toggle);
        gate.ProcessKey(LCtrl, true);
        gate.ProcessKey(LShift, true);
        AssertDecision(gate.ProcessKey(Space, true), true, HexShortcutTrigger.Start);
        gate.ProcessKey(Space, false);
        gate.ProcessKey(LShift, false);
        gate.ProcessKey(LCtrl, false);

        // Partial presses neither trigger nor get stuck.
        AssertDecision(gate.ProcessKey(LCtrl, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LShift, true), false, HexShortcutTrigger.None);
        AssertDecision(gate.ProcessKey(LCtrl, false), false, HexShortcutTrigger.None);
        gate.ProcessKey(LShift, false);

        gate.ProcessKey(LCtrl, true);
        gate.ProcessKey(LShift, true);
        AssertDecision(gate.ProcessKey(Space, true), true, HexShortcutTrigger.Stop);
    }

    [Fact]
    public async Task Listener_QueuesStartAndStopTriggers_AndReArmsAfterCompleteHandoff()
    {
        using var listener = new HandsFreeHexShortcutListener(Binding("left-option"), HexShortcutMode.Hold, installHook: false);
        Assert.False(listener.IsHookActive);
        Assert.False(listener.Start()); // no hook was requested (test construction)

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        Assert.Equal(HexShortcutTrigger.Start, listener.ProcessKey(LAlt, true).Trigger);
        Assert.Equal(HexShortcutTrigger.Start, await listener.WaitForTriggerAsync(cts.Token));

        Assert.Equal(HexShortcutTrigger.Stop, listener.ProcessKey(LAlt, false).Trigger);
        Assert.Equal(HexShortcutTrigger.Stop, await listener.WaitForTriggerAsync(cts.Token));

        listener.CompleteHandoff();
        listener.ProcessKey(LAlt, true);
        Assert.Equal(HexShortcutTrigger.Start, await listener.WaitForTriggerAsync(cts.Token));
    }

    [Fact]
    public async Task Listener_CompleteHandoffDropsAStaleStopTrigger()
    {
        using var listener = new HandsFreeHexShortcutListener(Binding("left-option"), HexShortcutMode.Hold, installHook: false);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        listener.ProcessKey(LAlt, true);
        Assert.Equal(HexShortcutTrigger.Start, await listener.WaitForTriggerAsync(cts.Token));

        listener.ProcessKey(LAlt, false); // Stop queued (for example the Hex start failed and nobody awaited it)
        listener.CompleteHandoff();       // must drop the stale Stop
        listener.ProcessKey(LAlt, true);
        Assert.Equal(HexShortcutTrigger.Start, await listener.WaitForTriggerAsync(cts.Token));
        listener.ProcessKey(LAlt, false);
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
}
