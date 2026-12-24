using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SmartActionLaunchTests
{
    [Fact]
    public void ShouldOpen_OnlyForParsedOpenForm_OfAClosedOpAutoClicker()
    {
        var open = SmartActionParser.Parse("Open OP Auto Clicker and change the milliseconds to 300.");
        Assert.True(SmartActionLaunch.ShouldOpen(open, appIsRunning: false));
        Assert.False(SmartActionLaunch.ShouldOpen(open, appIsRunning: true));

        Assert.False(SmartActionLaunch.ShouldOpen(SmartActionParser.Parse("in OP Auto Clicker change the millisecond to 300"), appIsRunning: false));
        Assert.False(SmartActionLaunch.ShouldOpen(SmartActionParser.Parse("open Hex Voice Assistant and change theme to Light"), appIsRunning: false));
        Assert.False(SmartActionLaunch.ShouldOpen(SmartActionParser.Parse("open notepad and change the theme to Light"), appIsRunning: false));
        Assert.False(SmartActionLaunch.ShouldOpen(SmartActionParser.Parse("open OP Auto Clicker"), appIsRunning: false));
        Assert.False(SmartActionLaunch.ShouldOpen(SmartActionParser.Parse("open OP Auto Clicker and change the start hotkey to F8"), appIsRunning: false));
        Assert.False(SmartActionLaunch.ShouldOpen(SmartActionParser.Parse("open OP Auto Clicker and change the milliseconds to 1000"), appIsRunning: false));
        Assert.False(SmartActionLaunch.ShouldOpen(null, appIsRunning: false));
    }

    [Fact]
    public async Task WaitForAsync_ReturnsTrueImmediately_WhenAlreadyReady()
    {
        var calls = 0;
        var ready = await SmartActionLaunch.WaitForAsync(() => { calls++; return true; }, 1000, 50);
        Assert.True(ready);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task WaitForAsync_PollsUntilTheAppIsReady()
    {
        var calls = 0;
        var ready = await SmartActionLaunch.WaitForAsync(() => ++calls >= 4, 2000, 10);
        Assert.True(ready);
        Assert.True(calls >= 4);
    }

    [Fact]
    public async Task WaitForAsync_ReturnsFalse_WhenTheTimeoutExpires()
    {
        var calls = 0;
        var ready = await SmartActionLaunch.WaitForAsync(() => { calls++; return false; }, 60, 15);
        Assert.False(ready);
        Assert.True(calls >= 2);
    }

    [Fact]
    public async Task WaitForAsync_HonoursCancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SmartActionLaunch.WaitForAsync(() => false, 5000, 25, cts.Token));
    }

    [Fact]
    public void FakeOp_ClosedSeam_MakesTheAppNotRunning_UntilTheFakeLaunchOpensIt()
    {
        var fake = FakeOpAutoClickerAdapter.Parse("click_interval_ms=200");
        Assert.True(fake.IsRunning);
        fake.MarkClosed();
        Assert.False(fake.IsRunning);
        var read = fake.Read("click_interval_ms");
        Assert.False(read.Ok);
        Assert.Equal(SmartActionLaunch.OpNotOpenMessage, read.Error);
        var apply = fake.Apply("click_interval_ms", "300");
        Assert.False(apply.Ok);
        Assert.Equal(SmartActionLaunch.OpNotOpenMessage, apply.Error);
        Assert.Equal("200", fake.Snapshot["click_interval_ms"]);
        fake.MarkOpen();
        Assert.True(fake.IsRunning);
        Assert.True(fake.Read("click_interval_ms").Ok);
    }
}
