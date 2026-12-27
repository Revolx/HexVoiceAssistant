using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>0.53 per-app summary wording: one state is simple; disagreeing multi-session apps list read-back values.</summary>
public class AppAudioTextTests
{
    private static AppVolumeReading Reading(int percent, bool muted = false) => new(percent, muted);

    [Fact]
    public void SingleUnmutedSession_UsesSimpleVolumeWording()
    {
        var readings = new[] { Reading(30) };
        Assert.Equal("Chrome volume is 30%.", AppAudioText.NotifySummary("Chrome", readings));
        Assert.Equal("Chrome volume 30%", AppAudioText.HistorySummary("Chrome", readings));
        Assert.Equal("percent=30 muted=False", AppAudioText.LogAttributes(readings));
    }

    [Fact]
    public void SingleMutedSession_ReportsMutedAndPercent()
    {
        var readings = new[] { Reading(42, muted: true) };
        Assert.Equal("Chrome is muted (42%).", AppAudioText.NotifySummary("Chrome", readings));
        Assert.Equal("Chrome muted (42%)", AppAudioText.HistorySummary("Chrome", readings));
        Assert.Equal("percent=42 muted=True", AppAudioText.LogAttributes(readings));
    }

    [Fact]
    public void MultiSessionApp_WithAgreeingSessions_StaysSimple()
    {
        var readings = new[] { Reading(50), Reading(50) };
        Assert.Equal("Chrome volume is 50%.", AppAudioText.NotifySummary("Chrome", readings));
        Assert.Equal("Chrome volume 50%", AppAudioText.HistorySummary("Chrome", readings));
        Assert.Equal("percent=50 muted=False", AppAudioText.LogAttributes(readings));
    }

    [Fact]
    public void MultiSessionApp_WithDifferentVolumes_ListsEveryReadBackValue()
    {
        var readings = new[] { Reading(50), Reading(30) };
        Assert.Equal("Chrome volume: 50%, 30%.", AppAudioText.NotifySummary("Chrome", readings));
        Assert.Equal("Chrome volume 50%, 30%", AppAudioText.HistorySummary("Chrome", readings));
        Assert.Equal("percent=50,30 muted=False,False", AppAudioText.LogAttributes(readings));
    }

    [Fact]
    public void MultiSessionApp_WithMixedMuteState_ShowsMutedSuffixPerSession()
    {
        var readings = new[] { Reading(50, muted: true), Reading(30) };
        Assert.Equal("Chrome volume: 50% (muted), 30%.", AppAudioText.NotifySummary("Chrome", readings));
        Assert.Equal("Chrome volume 50% (muted), 30%", AppAudioText.HistorySummary("Chrome", readings));
        Assert.Equal("percent=50,30 muted=True,False", AppAudioText.LogAttributes(readings));
    }

    [Fact]
    public void MultiSessionApp_AllMutedWithDifferentVolumes_KeepsEachMutedValue()
    {
        var readings = new[] { Reading(50, muted: true), Reading(30, muted: true) };
        Assert.Equal("Chrome volume: 50% (muted), 30% (muted).", AppAudioText.NotifySummary("Chrome", readings));
        Assert.Equal("Chrome volume 50% (muted), 30% (muted)", AppAudioText.HistorySummary("Chrome", readings));
    }

    [Fact]
    public void AllAudioAndEverything_UsesTheSameSummaryRules()
    {
        var uniform = new[] { Reading(50), Reading(50), Reading(50) };
        Assert.Equal("All audio volume is 50%.", AppAudioText.NotifySummary(AppAudioText.AllAudioDisplay, uniform));
        Assert.Equal("All audio volume 50%", AppAudioText.HistorySummary(AppAudioText.AllAudioDisplay, uniform));

        var muted = new[] { Reading(50, muted: true), Reading(50, muted: true), Reading(40, muted: true) };
        Assert.Equal("All audio volume: 50% (muted), 50% (muted), 40% (muted).", AppAudioText.NotifySummary(AppAudioText.AllAudioDisplay, muted));
    }

    [Fact]
    public void Percentages_AreClampedTo0To100_ForWordingAndLogs()
    {
        Assert.Equal("Chrome volume is 100%.", AppAudioText.NotifySummary("Chrome", new[] { Reading(150) }));
        Assert.Equal("Chrome volume is 0%.", AppAudioText.NotifySummary("Chrome", new[] { Reading(-20) }));
        Assert.Equal("percent=100,0 muted=False,False", AppAudioText.LogAttributes(new[] { Reading(150), Reading(-20) }));
    }

    [Fact]
    public void ReadingFromSessions_UsesActualSessionState()
    {
        var sessions = new[]
        {
            new AppAudioSession("k1", 1, "chrome", "Chrome", new[] { "chrome" }, 30, false),
            new AppAudioSession("k2", 1, "chrome", "Chrome", new[] { "chrome" }, 60, true),
        };
        var readings = AppAudioText.FromSessions(sessions);
        Assert.Equal(new[] { Reading(30), Reading(60, muted: true) }, readings.ToArray());
    }

    [Fact]
    public void SanitizeName_CollapsesWhitespaceAndControlCharacters_AndBoundsLength()
    {
        Assert.Equal("Google Chrome", AppAudioText.SanitizeName("  Google\r\n  Chrome\t "));
        Assert.Equal(string.Empty, AppAudioText.SanitizeName(null));
        Assert.Equal(60, AppAudioText.SanitizeName(new string('x', 120)).Length);
    }

    [Fact]
    public void BlankDisplay_FallsBackToApp_AndEmptyReadingsSayNoSessions()
    {
        Assert.Equal("App volume is 30%.", AppAudioText.NotifySummary("  ", new[] { Reading(30) }));
        Assert.Equal("Chrome has no audio sessions.", AppAudioText.NotifySummary("Chrome", Array.Empty<AppVolumeReading>()));
        Assert.Equal("Chrome has no audio sessions", AppAudioText.HistorySummary("Chrome", Array.Empty<AppVolumeReading>()));
    }
}
