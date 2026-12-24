using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.43 push-to-talk while local hands-free is on: the chord may only start a capture from the wake-idle
/// (Listening) state, never while a wake capture or command is in flight; the scripted auto chord fires
/// once at/after its press time and is deferred until the runner is wake-idle; and stopping the run must
/// always cancel a local push-to-talk capture even though the hands-free flag is set.
/// </summary>
public class LocalHandsFreePushToTalkTests
{
    [Theory]
    [InlineData(AssistantState.Listening, false, true)]
    [InlineData(AssistantState.Listening, true, false)]
    [InlineData(AssistantState.Recording, false, false)]
    [InlineData(AssistantState.Transcribing, false, false)]
    [InlineData(AssistantState.Processing, false, false)]
    [InlineData(AssistantState.Starting, false, false)]
    [InlineData(AssistantState.Stopping, false, false)]
    [InlineData(AssistantState.Error, false, false)]
    [InlineData(AssistantState.Stopped, false, false)]
    public void CanStartHandsFreePushToTalk_OnlyWhenWakeIdle(AssistantState state, bool recording, bool expected)
    {
        Assert.Equal(expected, VoiceAssistantService.CanStartHandsFreePushToTalk(state, recording));
    }

    [Fact]
    public void ScriptedTrigger_FiresOnceAtOrAfterItsPressTime_OnlyWhenListening()
    {
        var trigger = new VoiceAssistantService.LocalHandsFreePttTrigger(scripted: true, nowMilliseconds: 1000);

        Assert.False(trigger.ShouldTrigger(1399, AssistantState.Listening, false, chordHeld: false));
        // Auto press at t=1400 lands while a hands-free wake capture is in flight: deferred, not lost.
        Assert.False(trigger.ShouldTrigger(1400, AssistantState.Recording, false, chordHeld: false));
        Assert.False(trigger.ShouldTrigger(1500, AssistantState.Transcribing, false, chordHeld: false));
        Assert.False(trigger.ShouldTrigger(1600, AssistantState.Processing, false, chordHeld: false));
        // Still pending once the runner is back in wake-idle Listening.
        Assert.True(trigger.ShouldTrigger(2100, AssistantState.Listening, false, chordHeld: false));
        Assert.False(trigger.ShouldTrigger(2200, AssistantState.Listening, false, chordHeld: false));
        Assert.False(trigger.ShouldTrigger(3000, AssistantState.Listening, false, chordHeld: false));
    }

    [Fact]
    public void ScriptedTrigger_DoesNotFireWhileRecordingInListeningState()
    {
        var trigger = new VoiceAssistantService.LocalHandsFreePttTrigger(scripted: true, nowMilliseconds: 0);

        Assert.False(trigger.ShouldTrigger(1000, AssistantState.Listening, recording: true, chordHeld: false));
        Assert.True(trigger.ShouldTrigger(1001, AssistantState.Listening, recording: false, chordHeld: false));
    }

    [Fact]
    public void RealChordTrigger_FiresOnlyWhileListeningAndNotRecording()
    {
        var trigger = new VoiceAssistantService.LocalHandsFreePttTrigger(scripted: false);

        Assert.False(trigger.ShouldTrigger(0, AssistantState.Listening, false, chordHeld: false));
        Assert.False(trigger.ShouldTrigger(0, AssistantState.Recording, false, chordHeld: true));
        Assert.False(trigger.ShouldTrigger(0, AssistantState.Transcribing, false, chordHeld: true));
        Assert.False(trigger.ShouldTrigger(0, AssistantState.Processing, false, chordHeld: true));
        Assert.False(trigger.ShouldTrigger(0, AssistantState.Listening, true, chordHeld: true));
        Assert.True(trigger.ShouldTrigger(0, AssistantState.Listening, false, chordHeld: true));
    }

    [Theory]
    [InlineData(SpeechEngineMode.Local, true, true)]
    [InlineData(SpeechEngineMode.Local, false, true)]
    [InlineData(SpeechEngineMode.Hex, true, false)]
    [InlineData(SpeechEngineMode.Hex, false, true)]
    public void ShouldCancelDictationOnStop_AlwaysCancelsLocalHandsFreePtt(SpeechEngineMode mode, bool handsFreeRun, bool expected)
    {
        Assert.Equal(expected, VoiceAssistantService.ShouldCancelDictationOnStop(mode, handsFreeRun));
    }
}
