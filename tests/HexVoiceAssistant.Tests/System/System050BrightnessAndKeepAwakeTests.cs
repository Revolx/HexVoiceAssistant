using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>0.50: natural screen/display/monitor brightness synonyms + Keep Awake ("Caffeine") parser/service.</summary>
[Collection("KeepAwake")]
public class System050BrightnessAndKeepAwakeTests : IDisposable
{
    private sealed class FakeKeepAwakeApi : IKeepAwakeApi
    {
        public readonly List<(bool On, int ThreadId)> Calls = new();
        public bool Result = true;

        public bool Set(bool keepAwake)
        {
            lock (Calls) Calls.Add((keepAwake, Environment.CurrentManagedThreadId));
            return Result;
        }
    }

    public void Dispose() => KeepAwakeService.ResetForTests();

    private static SystemCommand Parse(string transcript)
    {
        Assert.True(SystemCommandParser.TryParse(transcript, out var command), "Expected a system command: " + transcript);
        return command!;
    }

    // ----- (A) brightness synonyms -----

    [Theory]
    [InlineData("screen brightness up")]
    [InlineData("display brightness up")]
    [InlineData("monitor brightness up")]
    [InlineData("the screen brightness up")]
    [InlineData("my display brightness up")]
    [InlineData("increase screen brightness")]
    [InlineData("increase the screen brightness")]
    [InlineData("increase my screen brightness")]
    [InlineData("raise screen brightness")]
    [InlineData("raise the display brightness")]
    [InlineData("turn up screen brightness")]
    [InlineData("turn up the screen brightness")]
    [InlineData("turn screen brightness up")]
    [InlineData("turn the screen brightness up")]
    [InlineData("turn my screen brightness up")]
    [InlineData("turn the monitor brightness up")]
    [InlineData("brighten the screen")]
    [InlineData("brighten my screen")]
    [InlineData("brighten the display")]
    [InlineData("brighten screen")]
    public void BrightnessUp_ScreenSynonyms(string transcript)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.BrightnessUp, command.Kind);
        Assert.False(command.AllMonitors);
    }

    [Theory]
    [InlineData("screen brightness down")]
    [InlineData("display brightness down")]
    [InlineData("monitor brightness down")]
    [InlineData("decrease screen brightness")]
    [InlineData("decrease the display brightness")]
    [InlineData("lower the screen brightness")]
    [InlineData("lower my monitor brightness")]
    [InlineData("turn down screen brightness")]
    [InlineData("turn down the monitor brightness")]
    [InlineData("turn the screen brightness down")]
    [InlineData("turn my display brightness down")]
    [InlineData("dim the screen")]
    [InlineData("dim my screen")]
    [InlineData("dim screen")]
    [InlineData("dim the display")]
    [InlineData("dim the monitor")]
    public void BrightnessDown_ScreenSynonyms(string transcript)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.BrightnessDown, command.Kind);
        Assert.False(command.AllMonitors);
    }

    [Theory]
    [InlineData("set screen brightness to 50%", 50)]
    [InlineData("set display brightness to 50", 50)]
    [InlineData("set the screen brightness to 65", 65)]
    [InlineData("set my display brightness to 45%", 45)]
    [InlineData("change display brightness to 50", 50)]
    [InlineData("turn screen brightness to 50", 50)]
    [InlineData("turn the monitor brightness to 30", 30)]
    [InlineData("set monitor brightness to 40%", 40)]
    [InlineData("screen brightness 50", 50)]
    [InlineData("screen brightness to 50", 50)]
    [InlineData("screen brightness 50 percent", 50)]
    [InlineData("display brightness 70", 70)]
    [InlineData("the screen brightness 60", 60)]
    [InlineData("brightness on my screen to 50", 50)]
    [InlineData("brightness on the screen to 50", 50)]
    [InlineData("brightness on my display to 55", 55)]
    [InlineData("set brightness on my screen to 50", 50)]
    [InlineData("set the brightness on the screen to 70%", 70)]
    [InlineData("change brightness on my monitor to 35", 35)]
    [InlineData("set brightness to 50%", 50)]
    [InlineData("brightness 50", 50)]
    [InlineData("set brightness to 150", 100)]
    public void BrightnessSet_ScreenSynonyms_ParseAndClamp(string transcript, int expected)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.BrightnessSet, command.Kind);
        Assert.Equal(expected, command.Value);
        Assert.False(command.AllMonitors);
    }

    [Theory]
    [InlineData("screen brightness up on all monitors", SystemCommandKind.BrightnessUp)]
    [InlineData("display brightness up on all screens", SystemCommandKind.BrightnessUp)]
    [InlineData("increase the display brightness on all monitors", SystemCommandKind.BrightnessUp)]
    [InlineData("raise monitor brightness on all displays", SystemCommandKind.BrightnessUp)]
    [InlineData("brighten the screen on all monitors", SystemCommandKind.BrightnessUp)]
    [InlineData("screen brightness down on all screens", SystemCommandKind.BrightnessDown)]
    [InlineData("turn the monitor brightness down on all monitors", SystemCommandKind.BrightnessDown)]
    [InlineData("dim the display on all monitors", SystemCommandKind.BrightnessDown)]
    [InlineData("set screen brightness to 50% on all monitors", SystemCommandKind.BrightnessSet)]
    [InlineData("set brightness on all monitors to 50%", SystemCommandKind.BrightnessSet)]
    [InlineData("set all monitors brightness to 50%", SystemCommandKind.BrightnessSet)]
    [InlineData("brightness 40 on all monitors", SystemCommandKind.BrightnessSet)]
    [InlineData("screen brightness 40 on all screens", SystemCommandKind.BrightnessSet)]
    public void BrightnessSynonyms_AllMonitorsVariants(string transcript, SystemCommandKind expected)
    {
        var command = Parse(transcript);
        Assert.Equal(expected, command.Kind);
        Assert.True(command.AllMonitors);
    }

    [Theory]
    [InlineData("what's my screen brightness")]
    [InlineData("what is my screen brightness")]
    [InlineData("what is the screen brightness")]
    [InlineData("what's the display brightness")]
    [InlineData("what is my display brightness")]
    [InlineData("what's my monitor brightness")]
    [InlineData("screen brightness level")]
    [InlineData("screen brightness status")]
    [InlineData("display brightness status")]
    [InlineData("monitor brightness level")]
    [InlineData("the screen brightness level")]
    [InlineData("my display brightness status")]
    [InlineData("how bright is the screen")]
    [InlineData("how bright is the display")]
    [InlineData("how bright is my monitor")]
    [InlineData("what's my brightness")]
    [InlineData("brightness level")]
    [InlineData("how bright is my screen")]
    public void BrightnessStatus_ScreenSynonyms(string transcript)
    {
        var command = Parse(transcript);
        Assert.Equal(SystemCommandKind.BrightnessStatus, command.Kind);
        Assert.False(command.AllMonitors);
    }

    [Theory]
    [InlineData("screen brightness mode")]
    [InlineData("brightness")]
    [InlineData("set brightness")]
    [InlineData("brightness maybe")]
    [InlineData("bright")]
    public void UnrelatedBrightnessPhrases_AreStillNotIntercepted(string transcript) =>
        Assert.False(SystemCommandParser.TryParse(transcript, out _));

    [Theory]
    [InlineData("turn off the screen", SystemCommandKind.ScreenOff)]
    [InlineData("turn off my screen", SystemCommandKind.ScreenOff)]
    [InlineData("screen off", SystemCommandKind.ScreenOff)]
    [InlineData("turn down the volume", SystemCommandKind.VolumeDown)]
    [InlineData("lower the volume", SystemCommandKind.VolumeDown)]
    [InlineData("sleep pc", SystemCommandKind.Sleep)]
    [InlineData("keep spotify on top", SystemCommandKind.WindowTopmostOn)]
    [InlineData("take a screenshot", SystemCommandKind.Screenshot)]
    public void BrightnessSynonyms_DoNotStealOtherCommands(string transcript, SystemCommandKind expected)
    {
        Assert.Equal(expected, Parse(transcript).Kind);
    }

    // ----- (B) keep awake parser -----

    [Theory]
    [InlineData("keep awake")]
    [InlineData("keep my pc awake")]
    [InlineData("keep the pc awake")]
    [InlineData("keep my computer awake")]
    [InlineData("keep the computer awake")]
    [InlineData("keep this pc awake")]
    [InlineData("stay awake")]
    [InlineData("prevent sleep")]
    [InlineData("prevent the pc from sleeping")]
    [InlineData("keep the screen on")]
    [InlineData("keep my screen on")]
    [InlineData("keep the display on")]
    [InlineData("stop the pc from sleeping")]
    [InlineData("stop my computer from sleeping")]
    public void KeepAwakeOnPhrases(string transcript) =>
        Assert.Equal(SystemCommandKind.KeepAwakeOn, Parse(transcript).Kind);

    [Theory]
    [InlineData("stop keeping awake")]
    [InlineData("stop keep awake")]
    [InlineData("allow sleep")]
    [InlineData("let the pc sleep")]
    [InlineData("let my computer sleep")]
    [InlineData("let the computer sleep")]
    [InlineData("disable keep awake")]
    [InlineData("turn off keep awake")]
    [InlineData("stop keeping the pc awake")]
    [InlineData("stop keeping my computer awake")]
    [InlineData("you can sleep now")]
    [InlineData("allow the pc to sleep")]
    [InlineData("stop keeping the screen on")]
    public void KeepAwakeOffPhrases(string transcript) =>
        Assert.Equal(SystemCommandKind.KeepAwakeOff, Parse(transcript).Kind);

    [Theory]
    [InlineData("are you keeping the pc awake")]
    [InlineData("are you keeping my pc awake")]
    [InlineData("is keep awake on")]
    [InlineData("is keep awake enabled")]
    [InlineData("keep awake status")]
    [InlineData("keep awake state")]
    [InlineData("what's the keep awake status")]
    [InlineData("am i keeping the pc awake")]
    [InlineData("am i keeping my computer awake")]
    public void KeepAwakeStatusPhrases(string transcript) =>
        Assert.Equal(SystemCommandKind.KeepAwakeStatus, Parse(transcript).Kind);

    [Fact]
    public void KeepAwake_DoesNotCollideWithOtherBuiltins_AndStaysFree()
    {
        foreach (var kind in new[] { SystemCommandKind.KeepAwakeOn, SystemCommandKind.KeepAwakeOff, SystemCommandKind.KeepAwakeStatus })
        {
            Assert.False(ProFeaturePolicy.TryGetProOnlyFeature(kind, out var label), kind.ToString());
            Assert.False(ProFeaturePolicy.IsProOnly(kind), kind.ToString());
            Assert.Equal(string.Empty, label);
        }
        Assert.Equal(SystemCommandKind.Sleep, Parse("sleep pc").Kind);
        Assert.Equal(SystemCommandKind.ScreenOff, Parse("turn off the screen").Kind);
        Assert.Equal(SystemCommandKind.WindowTopmostOn, Parse("keep spotify on top").Kind);
        Assert.Equal(SystemCommandKind.Hibernate, Parse("hibernate this computer").Kind);
        Assert.Equal(SystemCommandKind.ShutdownScheduled, Parse("shut down in 30 minutes").Kind);
        Assert.Equal(VoiceActionKind.LockComputer, VoiceCommandParser.Parse("lock my computer", TestSupport.Catalog).Kind);
    }

    // ----- KeepAwakeService: state, idempotence, events, worker thread, dry-run, failure, shutdown -----

    [Fact]
    public void EnableDisableToggle_StateEventsAndPlatformCalls_AreIdempotent()
    {
        var fake = new FakeKeepAwakeApi();
        KeepAwakeService.ConfigureForTests(fake, initial: false);
        var events = new List<bool>();
        Action<bool> handler = on => events.Add(on);
        KeepAwakeService.Changed += handler;
        try
        {
            Assert.False(KeepAwakeService.IsEnabled);
            Assert.True(KeepAwakeService.Enable());
            Assert.True(KeepAwakeService.IsEnabled);
            Assert.Equal(new[] { true }, events);
            Assert.Single(fake.Calls);
            Assert.True(fake.Calls[0].On);

            Assert.True(KeepAwakeService.Enable()); // idempotent: no second platform call / log / event
            Assert.Single(fake.Calls);
            Assert.Equal(new[] { true }, events);

            Assert.False(KeepAwakeService.Toggle());
            Assert.False(KeepAwakeService.IsEnabled);
            Assert.Equal(new[] { true, false }, events);
            Assert.Equal(2, fake.Calls.Count);
            Assert.False(fake.Calls[1].On);
            Assert.Equal(fake.Calls[0].ThreadId, fake.Calls[1].ThreadId); // same owner thread for on and off

            Assert.False(KeepAwakeService.Disable()); // already off: no-op
            Assert.Equal(2, fake.Calls.Count);
            Assert.Equal(2, events.Count);

            Assert.True(KeepAwakeService.Toggle());
            Assert.True(KeepAwakeService.IsEnabled);
            Assert.Equal(3, fake.Calls.Count);
            Assert.Equal(new[] { true, false, true }, events);
        }
        finally
        {
            KeepAwakeService.Changed -= handler;
            KeepAwakeService.ResetForTests();
        }
    }

    [Fact]
    public void EnableFromOneThread_DisableFromAnother_BothApplyAndReleaseOnTheSameWorkerThread()
    {
        var fake = new FakeKeepAwakeApi();
        KeepAwakeService.ConfigureForTests(fake, initial: false);
        var events = new List<bool>();
        Action<bool> handler = on => events.Add(on);
        KeepAwakeService.Changed += handler;
        var callerIds = new int[2];
        var enabled = false;
        var disabled = true;
        var enableFinished = new ManualResetEventSlim(false);
        var disableFinished = new ManualResetEventSlim(false);
        // Deterministic order: the enable runs to completion on caller thread A first; caller thread B (which stays
        // a distinct live thread meanwhile) then disables. Both callers are different from the service worker.
        var enableThread = new Thread(() =>
        {
            callerIds[0] = Environment.CurrentManagedThreadId;
            enabled = KeepAwakeService.Enable();
            enableFinished.Set();
            disableFinished.Wait(8000); // stay alive so thread ids cannot be recycled while B runs
        }) { IsBackground = true };
        var disableThread = new Thread(() =>
        {
            enableFinished.Wait(8000);
            callerIds[1] = Environment.CurrentManagedThreadId;
            disabled = KeepAwakeService.Disable();
            disableFinished.Set();
        }) { IsBackground = true };
        try
        {
            enableThread.Start();
            disableThread.Start();
            Assert.True(enableThread.Join(8000));
            Assert.True(disableThread.Join(8000));

            // Different caller threads; the fake saw exactly one ON then one OFF, both on the SAME worker thread.
            Assert.NotEqual(callerIds[0], callerIds[1]);
            Assert.True(enabled);
            Assert.False(disabled);
            Assert.Equal(new[] { true, false }, fake.Calls.Select(c => c.On).ToArray());
            var workerIds = fake.Calls.Select(c => c.ThreadId).Distinct().ToArray();
            Assert.Single(workerIds);
            Assert.NotEqual(callerIds[0], workerIds[0]);
            Assert.NotEqual(callerIds[1], workerIds[0]);
            Assert.False(KeepAwakeService.IsEnabled);
            Assert.Equal(new[] { true, false }, events);
        }
        finally
        {
            KeepAwakeService.Changed -= handler;
            KeepAwakeService.ResetForTests();
        }
    }

    [Fact]
    public void DryRun_TogglesStateAndEvents_WithoutCallingThePlatform()
    {
        var fake = new FakeKeepAwakeApi();
        KeepAwakeService.ConfigureForTests(fake, initial: false);
        try
        {
            Assert.True(KeepAwakeService.Enable(dryRun: true));
            Assert.True(KeepAwakeService.IsEnabled);
            Assert.Empty(fake.Calls);
            Assert.False(KeepAwakeService.Toggle(dryRun: true));
            Assert.False(KeepAwakeService.IsEnabled);
            Assert.Empty(fake.Calls);
            Assert.True(KeepAwakeService.Enable(dryRun: true));
            Assert.False(KeepAwakeService.Disable(dryRun: true));
            Assert.Empty(fake.Calls);
        }
        finally
        {
            KeepAwakeService.ResetForTests();
        }
    }

    [Fact]
    public void DryRunEnvironmentSeam_SkipsThePlatform_AndIsClearedAfterwards()
    {
        var fake = new FakeKeepAwakeApi();
        KeepAwakeService.ConfigureForTests(fake, initial: false);
        var old = Environment.GetEnvironmentVariable(KeepAwakeService.DryRunVariable);
        try
        {
            Environment.SetEnvironmentVariable(KeepAwakeService.DryRunVariable, "1");
            Assert.True(KeepAwakeService.IsDryRunRequested());
            Assert.True(KeepAwakeService.Enable()); // env seam: no platform call
            Assert.True(KeepAwakeService.IsEnabled);
            Assert.Empty(fake.Calls);
            Assert.False(KeepAwakeService.Toggle());
            Assert.Empty(fake.Calls);
        }
        finally
        {
            Environment.SetEnvironmentVariable(KeepAwakeService.DryRunVariable, old);
            KeepAwakeService.ResetForTests();
        }
    }

    [Fact]
    public void PlatformFailure_LeavesStateOff_AndRaisesNoEvent()
    {
        var fake = new FakeKeepAwakeApi { Result = false };
        KeepAwakeService.ConfigureForTests(fake, initial: false);
        var events = new List<bool>();
        Action<bool> handler = on => events.Add(on);
        KeepAwakeService.Changed += handler;
        try
        {
            Assert.False(KeepAwakeService.Enable());
            Assert.False(KeepAwakeService.IsEnabled);
            Assert.Empty(events);
            Assert.Single(fake.Calls);
            Assert.True(fake.Calls[0].On);
        }
        finally
        {
            KeepAwakeService.Changed -= handler;
            KeepAwakeService.ResetForTests();
        }
    }

    [Fact]
    public void DisableForShutdown_ReleasesOnTheWorkerThread_AndRaisesOff()
    {
        var fake = new FakeKeepAwakeApi();
        KeepAwakeService.ConfigureForTests(fake, initial: false);
        var events = new List<bool>();
        Action<bool> handler = on => events.Add(on);
        KeepAwakeService.Changed += handler;
        try
        {
            Assert.True(KeepAwakeService.Enable());
            Assert.True(KeepAwakeService.IsEnabled);
            KeepAwakeService.DisableForShutdown();
            Assert.False(KeepAwakeService.IsEnabled);
            Assert.Equal(new[] { true, false }, fake.Calls.Select(c => c.On).ToArray());
            Assert.Single(fake.Calls.Select(c => c.ThreadId).Distinct());
            Assert.Equal(new[] { true, false }, events);
            KeepAwakeService.DisableForShutdown(); // already off: no extra platform call
            Assert.Equal(2, fake.Calls.Count);
        }
        finally
        {
            KeepAwakeService.Changed -= handler;
            KeepAwakeService.ResetForTests();
        }
    }

    [Fact]
    public void ReportStatus_LogsAndReturnsCurrentState_WithoutPlatformCalls()
    {
        var fake = new FakeKeepAwakeApi();
        KeepAwakeService.ConfigureForTests(fake, initial: false);
        try
        {
            Assert.False(KeepAwakeService.ReportStatus());
            Assert.True(KeepAwakeService.Enable());
            Assert.True(KeepAwakeService.ReportStatus());
            Assert.Single(fake.Calls); // ReportStatus itself never touches the platform
        }
        finally
        {
            KeepAwakeService.ResetForTests();
        }
    }
}
