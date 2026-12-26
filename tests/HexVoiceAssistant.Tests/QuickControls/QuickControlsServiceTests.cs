using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.50 Quick controls service: injectable brightness platform + ISystemActions, unavailable states, All displays,
/// mute/media and the latest-wins debouncer. No real DDC/CI, audio or media keys are touched.
/// </summary>
public class QuickControlsServiceTests
{
    private sealed class FakeTarget : IMonitorBrightnessTarget
    {
        public int Value;
        public BrightnessReadStatus ReadStatus = BrightnessReadStatus.Ok;
        public BrightnessSetStatus SetStatus = BrightnessSetStatus.Ok;
        public int SetCalls;
        public string Label => "Test Display";
        public BrightnessReadStatus Read(out int current, out int minimum, out int maximum)
        {
            current = Value; minimum = 0; maximum = 100;
            return ReadStatus;
        }
        public BrightnessSetStatus Set(int value)
        {
            SetCalls++;
            if (SetStatus != BrightnessSetStatus.Ok) return SetStatus;
            Value = value;
            return BrightnessSetStatus.Ok;
        }
        public void Dispose() { }
    }

    private sealed class FakePlatform : IMonitorBrightnessPlatform
    {
        public FakeTarget Primary = new() { Value = 60 };
        public FakeTarget Secondary = new() { Value = 30 };
        public bool Empty;
        public IReadOnlyList<IMonitorBrightnessTarget> GetTargets(bool allMonitors, out string? error)
        {
            error = null;
            if (Empty) return Array.Empty<IMonitorBrightnessTarget>();
            return allMonitors ? new IMonitorBrightnessTarget[] { Primary, Secondary } : new IMonitorBrightnessTarget[] { Primary };
        }
    }

    private sealed class FakeActions : ISystemActions
    {
        public int Percent = 42;
        public bool Muted;
        public bool Available = true;
        public List<MediaKey> Media = new();
        public bool TryReadVolume(out VolumeState state) { state = new VolumeState(Percent, Muted); return Available; }
        public bool TrySetVolume(int percent) { if (!Available) return false; Percent = Math.Clamp(percent, 0, 100); return true; }
        public bool TryAdjustVolume(int deltaPercent, out int newPercent) { newPercent = Math.Clamp(Percent + deltaPercent, 0, 100); if (Available) Percent = newPercent; return Available; }
        public bool TrySetMute(bool muted) { if (!Available) return false; Muted = muted; return true; }
        public bool SendMediaKey(MediaKey key) { if (!Available) return false; Media.Add(key); return true; }
        public bool Sleep() => false; public bool SignOut() => false; public bool Restart() => false; public bool ShutDown() => false;
        public bool CancelShutdown() => false; public bool Hibernate() => false; public bool EmptyRecycleBin() => false;
        public bool OpenTarget(string target) => false; public bool TurnOffScreen() => false;
        public bool ScheduleShutdown(int seconds) => false; public bool ScheduleRestart(int seconds) => false;
        public string? SaveScreenshot() => null; public string? SaveScreenshotAllMonitors() => null; public string? SaveScreenshotOfScreen(int screenIndex) => null;
        public bool CopyScreenshotToClipboard() => false; public bool CopyScreenshotOfScreenToClipboard(int screenIndex) => false;
        public bool CopyAllMonitorsScreenshotToClipboard() => false;
        public bool LaunchShareXRegion(string path, out string? error) { error = null; return false; }
    }

    private static (QuickControlsService Service, FakePlatform Platform, FakeActions Actions, List<string> Logs, List<string> Warns) Create()
    {
        var platform = new FakePlatform(); var actions = new FakeActions();
        var logs = new List<string>(); var warns = new List<string>();
        var service = new QuickControlsService(new MonitorBrightnessService(platform), actions, logs.Add, warns.Add);
        return (service, platform, actions, logs, warns);
    }

    [Fact]
    public void ReadBrightness_ReadsActiveDisplay_AndLogsMetadataOnly()
    {
        var (service, platform, _, logs, _) = Create();
        var result = service.ReadBrightness(false, "system");
        Assert.True(result.Success);
        Assert.Equal(60, result.Value);
        Assert.Contains(logs, l => l == "QUICK_BRIGHTNESS_READ source=system; all=False; ok=True; value=60");
        Assert.Equal(0, platform.Primary.SetCalls);
        Assert.Equal(0, platform.Secondary.SetCalls);
    }

    [Fact]
    public void SetBrightness_AllDisplays_AppliesToEveryCapableMonitor_AndLogsReadBackLevels()
    {
        var (service, platform, _, logs, _) = Create();
        var result = service.SetBrightness(70, allMonitors: true, "system");
        Assert.True(result.Success);
        Assert.Equal(new[] { 70, 70 }, result.Levels);
        Assert.Equal(70, platform.Primary.Value);
        Assert.Equal(70, platform.Secondary.Value);
        Assert.Contains(logs, l => l == "QUICK_BRIGHTNESS_SET source=system; value=70; all=True; ok=True; levels=70,70");
    }

    [Fact]
    public void SetBrightness_ActiveOnly_DoesNotTouchSecondDisplay_AndClampsTo0To100()
    {
        var (service, platform, _, logs, _) = Create();
        var result = service.SetBrightness(150, allMonitors: false, "system");
        Assert.True(result.Success);
        Assert.Equal(100, platform.Primary.Value);
        Assert.Equal(30, platform.Secondary.Value);
        Assert.Equal(new[] { 100 }, result.Levels);
        Assert.Contains(logs, l => l.Contains("QUICK_BRIGHTNESS_SET source=system; value=100; all=False; ok=True; levels=100"));
    }

    [Fact]
    public void Brightness_UnsupportedOrFailed_ReturnsFailureKindAndWarns_WithoutThrowing()
    {
        var (service, platform, _, _, warns) = Create();
        platform.Primary.ReadStatus = BrightnessReadStatus.Unsupported;
        var unsupported = service.ReadBrightness(false, "system");
        Assert.False(unsupported.Success);
        Assert.Equal("unsupported", unsupported.FailureKind);
        Assert.Contains(warns, w => w.StartsWith("QUICK_BRIGHTNESS_UNAVAILABLE source=system; reason=unsupported", StringComparison.Ordinal));

        platform.Primary.ReadStatus = BrightnessReadStatus.Failed;
        var failed = service.ReadBrightness(false, "system");
        Assert.False(failed.Success);
        Assert.Equal("read", failed.FailureKind);

        platform.Primary.ReadStatus = BrightnessReadStatus.Ok;
        platform.Primary.SetStatus = BrightnessSetStatus.Failed;
        var setFailed = service.SetBrightness(80, false, "system");
        Assert.False(setFailed.Success);
        Assert.Equal("set", setFailed.FailureKind);
    }

    [Fact]
    public void VolumeReadSetMute_ReflectsState_AndLogsQuickVolumeLogs()
    {
        var (service, _, actions, logs, _) = Create();
        Assert.True(service.TryReadVolume(out var initial, "system"));
        Assert.Equal(new VolumeState(42, false), initial);
        Assert.True(service.SetVolume(63, "system"));
        Assert.True(service.TryReadVolume(out var afterSet, "system"));
        Assert.Equal(63, afterSet.Percent);
        Assert.True(service.SetMute(true, "system"));
        Assert.True(service.TryReadVolume(out var muted, "system"));
        Assert.True(muted.Muted);
        Assert.True(actions.Muted);
        Assert.Contains(logs, l => l == "QUICK_VOLUME_SET source=system; value=63; ok=True");
        Assert.Contains(logs, l => l == "QUICK_MUTE source=system; muted=True; ok=True");
        Assert.Contains(logs, l => l == "QUICK_VOLUME_READ source=system; ok=True; value=63; muted=True");
    }

    [Fact]
    public void Volume_Unavailable_ReturnsFalse_AndLogsUnavailable()
    {
        var (service, _, actions, _, warns) = Create();
        actions.Available = false;
        Assert.False(service.TryReadVolume(out _, "system"));
        Assert.False(service.SetVolume(50, "system"));
        Assert.False(service.SetMute(true, "system"));
        Assert.Contains(warns, w => w.StartsWith("QUICK_VOLUME_UNAVAILABLE source=system", StringComparison.Ordinal));
        Assert.Contains(warns, w => w.StartsWith("QUICK_VOLUME_SET_FAILED source=system", StringComparison.Ordinal));
        Assert.Contains(warns, w => w.StartsWith("QUICK_MUTE_FAILED source=system", StringComparison.Ordinal));
    }

    [Fact]
    public void Media_LogsAction_AndCallsSystemActions()
    {
        var (service, _, actions, logs, _) = Create();
        Assert.True(service.SendMedia(MediaKey.Previous, "previous"));
        Assert.True(service.SendMedia(MediaKey.PlayPause, "play-pause"));
        Assert.True(service.SendMedia(MediaKey.Next, "next"));
        Assert.Equal(new[] { MediaKey.Previous, MediaKey.PlayPause, MediaKey.Next }, actions.Media);
        Assert.Contains(logs, l => l == "QUICK_MEDIA action=previous; ok=True");
        Assert.Contains(logs, l => l == "QUICK_MEDIA action=play-pause; ok=True");
        Assert.Contains(logs, l => l == "QUICK_MEDIA action=next; ok=True");
    }

    [Fact]
    public async Task LatestWinsDebouncer_AppliesOnlyTheLastScheduledValue()
    {
        var applied = new List<int>();
        var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var debouncer = new LatestWinsDebouncer<int>(async (value, token) =>
        {
            applied.Add(value);
            if (value == 1) firstStarted.TrySetResult(true);
            await Task.Yield();
        });
        debouncer.Schedule(1, 40);
        debouncer.Schedule(2, 40);
        debouncer.Schedule(3, 40);
        // 0.51 CI hardening: wait for the latest value instead of a fixed short sleep (loaded CI agents can lag).
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!applied.Contains(3) && DateTime.UtcNow < deadline) await Task.Delay(20);
        await Task.Delay(120);
        Assert.Equal(new[] { 3 }, applied);
        Assert.False(firstStarted.Task.IsCompleted);
    }

    [Fact]
    public async Task LatestWinsDebouncer_ReportsErrorsInsteadOfThrowing()
    {
        var errors = new List<Exception>();
        var debouncer = new LatestWinsDebouncer<int>((_, _) => throw new InvalidOperationException("boom"), errors.Add);
        debouncer.Schedule(1, 1);
        // 0.51 CI hardening: poll for the error handler (the timer callback can be delayed on a busy CI agent).
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (errors.Count == 0 && DateTime.UtcNow < deadline) await Task.Delay(20);
        Assert.Single(errors);
    }

    [Fact]
    public async Task LatestWinsDebouncer_SeparateSchedulesRunInOrder_LatestWinsAcrossBurst()
    {
        var applied = new List<int>();
        var debouncer = new LatestWinsDebouncer<int>(async (value, _) => { await Task.Delay(value == 5 ? 60 : 5); applied.Add(value); });
        debouncer.Schedule(4, 1);
        await Task.Delay(20);
        debouncer.Schedule(5, 1);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (applied.Count < 2 && DateTime.UtcNow < deadline) await Task.Delay(20);
        await Task.Delay(80);
        Assert.Equal(new[] { 4, 5 }, applied);
    }

    [Theory]
    [InlineData(0, "00:00")]
    [InlineData(-3, "00:00")]
    [InlineData(1, "00:01")]
    [InlineData(59.1, "01:00")]
    [InlineData(65, "01:05")]
    [InlineData(272, "04:32")]
    [InlineData(300, "05:00")]
    [InlineData(1500, "25:00")]
    public void FormatTimerCountdown_ShowsMmSsRoundedUp(double seconds, string expected)
    {
        Assert.Equal(expected, QuickControlsService.FormatTimerCountdown(TimeSpan.FromSeconds(seconds)));
    }
}
