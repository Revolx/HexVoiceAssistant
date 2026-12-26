using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.51 Quick timer presets start through VoiceAssistantService.StartTimerFromUi, which shares the single
/// SystemTimerService timer with voice commands and the System page: same CurrentTimer snapshot, notify text and
/// history entry style. These tests use real SystemTimerService scheduling but cancel/dispose promptly.
/// </summary>
public class QuickTimerFromUiTests
{
    private static (VoiceAssistantService Service, List<string> Notifications, List<VoiceCommandHistoryEntry> History) Create()
    {
        var service = new VoiceAssistantService();
        var notifications = new List<string>();
        var history = new List<VoiceCommandHistoryEntry>();
        service.NotificationRequested += notifications.Add;
        service.CommandRecorded += history.Add;
        return (service, notifications, history);
    }

    [Fact]
    public void StartTimerFromUi_StartsTheSharedOneShotTimer_WithVoiceStyleNotifyAndHistory()
    {
        var (service, notifications, history) = Create();
        using (service)
        {
            Assert.True(service.StartTimerFromUi(TimeSpan.FromMinutes(5)));
            var snapshot = service.CurrentTimer;
            Assert.NotNull(snapshot);
            Assert.Equal(TimeSpan.FromMinutes(5), snapshot!.Duration);
            Assert.InRange(snapshot.Remaining, TimeSpan.FromMinutes(4), TimeSpan.FromMinutes(5));
            Assert.Contains("Timer set for 5 minutes.", notifications);
            Assert.Contains(history, h => h.Transcript == "Timer" && h.Result == "Timer set for 5 minutes" && h.Success);
            Assert.True(service.CancelTimerFromUi());
            Assert.Null(service.CurrentTimer);
            Assert.Contains("Timer cancelled.", notifications);
            Assert.Contains(history, h => h.Result == "Timer cancelled" && h.Success);
        }
    }

    [Fact]
    public void StartTimerFromUi_ReplacingAnActiveTimer_IsAReplacement_NotTwoTimers()
    {
        var (service, notifications, history) = Create();
        using (service)
        {
            Assert.True(service.StartTimerFromUi(TimeSpan.FromMinutes(5)));
            Assert.True(service.StartTimerFromUi(TimeSpan.FromMinutes(10)));
            var snapshot = service.CurrentTimer;
            Assert.NotNull(snapshot);
            Assert.Equal(TimeSpan.FromMinutes(10), snapshot!.Duration);
            Assert.Contains("Timer reset for 10 minutes.", notifications);
            Assert.Contains(history, h => h.Result == "Timer reset for 10 minutes" && h.Success);
            Assert.True(service.CancelTimerFromUi());
            Assert.Null(service.CurrentTimer);
        }
    }

    [Fact]
    public void StartTimerFromUi_RejectsNonPositiveDurations_AndDoesNotDisturbAnActiveTimer()
    {
        var (service, _, _) = Create();
        using (service)
        {
            Assert.True(service.StartTimerFromUi(TimeSpan.FromMinutes(5)));
            Assert.False(service.StartTimerFromUi(TimeSpan.Zero));
            Assert.False(service.StartTimerFromUi(TimeSpan.FromSeconds(-1)));
            Assert.Equal(TimeSpan.FromMinutes(5), service.CurrentTimer!.Duration);
            Assert.True(service.CancelTimerFromUi());
        }
    }

    [Fact]
    public void StartTimerFromUi_AfterDispose_ReturnsFalse()
    {
        var (service, _, _) = Create();
        service.Dispose();
        Assert.False(service.StartTimerFromUi(TimeSpan.FromMinutes(5)));
        Assert.Null(service.CurrentTimer);
    }
}
