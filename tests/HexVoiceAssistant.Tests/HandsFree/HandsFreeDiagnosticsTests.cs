using System.Reflection;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class HandsFreeDiagnosticsTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 21, 8, 18, 54, TimeSpan.FromHours(13));

    [Fact]
    public void FormatNoWake_IncludesTheWakePhraseAndLocalTimestampOnly()
    {
        var text = HandsFreeDiagnostics.FormatNoWake("test", At);

        Assert.Equal("Heard speech, but it did not start with the wake phrase \"test\". Say it first, then your command. (08:18:54)", text);
    }

    [Fact]
    public void FormatNoWake_TrimsTheWakePhraseAndNeverTakesAnyTranscriptText()
    {
        var text = HandsFreeDiagnostics.FormatNoWake("  hey computer  ", At);

        Assert.Contains("wake phrase \"hey computer\"", text);
        Assert.EndsWith("(08:18:54)", text);
        // The formatter only accepts the configured wake phrase and the time; there is no transcript parameter
        // and the record that reaches the UI carries only outcome, wake phrase and local time.
        var properties = typeof(HandsFreeWakeDiagnostic).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name).ToArray();
        Assert.DoesNotContain(properties, name => name.Contains("Transcript", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(properties, name => name.Contains("Caption", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(properties, name => name.Contains("Speech", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(0, "00:00:00")]
    [InlineData(8 * 3600 + 18 * 60 + 54, "08:18:54")]
    [InlineData(23 * 3600 + 59 * 60 + 59, "23:59:59")]
    public void FormatTime_Uses24HourLocalClock(int secondsOfDay, string expected)
    {
        var at = new DateTimeOffset(2026, 12, 21, 0, 0, 0, TimeSpan.Zero).AddSeconds(secondsOfDay);
        Assert.Equal(expected, HandsFreeDiagnostics.FormatTime(at));
    }

    [Fact]
    public void FormatWakeHeard_IsShortAndTimestamped()
    {
        Assert.Equal("Wake phrase heard at 08:18:54.", HandsFreeDiagnostics.FormatWakeHeard(At));
    }

    [Fact]
    public void DiagnosticMessage_SelectsTheFormatterForItsKind()
    {
        var noWake = new HandsFreeWakeDiagnostic(HandsFreeWakeDiagnosticKind.NoWake, "test", At);
        var heard = new HandsFreeWakeDiagnostic(HandsFreeWakeDiagnosticKind.WakeHeard, "test", At);

        Assert.Equal(HandsFreeDiagnostics.FormatNoWake("test", At), noWake.Message);
        Assert.Equal(HandsFreeDiagnostics.FormatWakeHeard(At), heard.Message);
        Assert.Contains("(08:18:54)", noWake.Message);
        Assert.Contains("08:18:54", heard.Message);
    }

    [Fact]
    public void NoWakeNoticeStaysReadableForTenSeconds_AndWakeConfirmationIsShorter()
    {
        Assert.Equal(TimeSpan.FromSeconds(10), HandsFreeDiagnostics.DisplayDurationFor(HandsFreeWakeDiagnosticKind.NoWake));
        Assert.Equal(TimeSpan.FromSeconds(4), HandsFreeDiagnostics.DisplayDurationFor(HandsFreeWakeDiagnosticKind.WakeHeard));
        Assert.True(HandsFreeDiagnostics.WakeHeardDisplayDuration < HandsFreeDiagnostics.NoWakeDisplayDuration);
        Assert.True(HandsFreeDiagnostics.NoWakeDisplayDuration >= TimeSpan.FromSeconds(8));
    }
}
