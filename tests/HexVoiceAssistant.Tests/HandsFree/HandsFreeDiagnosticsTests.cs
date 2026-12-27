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
    public void NoWakeNoticeIsShortLived_AtMostEightSeconds_AndWakeConfirmationIsShorter()
    {
        Assert.Equal(TimeSpan.FromSeconds(8), HandsFreeDiagnostics.DisplayDurationFor(HandsFreeWakeDiagnosticKind.NoWake));
        Assert.Equal(TimeSpan.FromSeconds(4), HandsFreeDiagnostics.DisplayDurationFor(HandsFreeWakeDiagnosticKind.WakeHeard));
        Assert.True(HandsFreeDiagnostics.WakeHeardDisplayDuration < HandsFreeDiagnostics.NoWakeDisplayDuration);
        Assert.InRange(HandsFreeDiagnostics.NoWakeDisplayDuration.TotalSeconds, 6, 8);
    }

    // ------------------------------------------------------------------ near-miss gate (ambient speech stays quiet)

    [Theory]
    // wake phrase "rev": near misses light up the notice, unrelated speech does not.
    [InlineData("rev", "rev open spotify", true)] // exact would have woken; still a wake attempt by definition
    [InlineData("rev", "ref open spotify", true)]
    [InlineData("rev", "red open spotify", true)]
    [InlineData("rev", "revolution now", true)]
    [InlineData("rev", "rev", true)]
    [InlineData("rev", "re open spotify", true)]
    [InlineData("rev", "hello there", false)]
    // 0.43: an allowed attention lead-in is skipped, so a near miss after it still counts; a lead-in alone
    // or unrelated words after it never do.
    [InlineData("rev", "hey revelation now", true)]
    [InlineData("rev", "um ref open spotify", true)]
    [InlineData("rev", "hey there", false)]
    [InlineData("rev", "hello there rev", false)]
    [InlineData("hey pc", "okay hey there", true)]
    [InlineData("hey pc", "hello there", false)]
    [InlineData("rev", "what time is it", false)]
    [InlineData("rev", "the weather is nice today", false)]
    [InlineData("rev", "really good job", false)]
    [InlineData("rev", "computer", false)]
    // multi-word wake phrase "hey computer".
    [InlineData("hey computer", "hey what time is it", true)]
    [InlineData("hey computer", "they computer", true)]
    [InlineData("hey computer", "hey computor open notepad", true)]
    [InlineData("hey computer", "hey computer", true)]
    [InlineData("hey computer", "hey", true)]
    [InlineData("hey computer", "hey there", true)]
    [InlineData("hey computer", "hello", false)]
    [InlineData("hey computer", "what time is it", false)]
    [InlineData("hey computer", "the computer is slow", false)]
    [InlineData("hey computer", "computer", false)]
    // other wake phrases and normalization.
    [InlineData("okay computer", "okay where is the weather", true)]
    [InlineData("okay computer", "okay", true)]
    [InlineData("test", "tests hello there", true)]
    [InlineData("test", "test open example app", true)]
    [InlineData("test", "hello there", false)]
    [InlineData("  Hey   Computer!  ", "Hey, computer - open notepad", true)]
    [InlineData("", "hello there", false)]
    [InlineData("rev", "", false)]
    [InlineData("rev", "   ", false)]
    [InlineData("rev", null, false)]
    [InlineData(null, "rev open spotify", false)]
    public void LooksLikeWakeAttempt_FlagsOnlyPlausibleWakeNearMisses(string? wake, string? heard, bool expected)
    {
        Assert.Equal(expected, HandsFreeDiagnostics.LooksLikeWakeAttempt(wake, heard));
    }

    [Theory]
    // 0.48 Strict: only an exact first wake word / a proper prefix is a near miss. For "bot", close spellings and
    // look-alike words no longer trigger the no-wake notice.
    [InlineData("bot", "both open chrome", "strict", false)]
    [InlineData("bot", "bots open chrome", "strict", false)]
    [InlineData("bot", "bottle", "strict", false)]
    [InlineData("bot", "bottom", "strict", false)]
    [InlineData("bot", "bother", "strict", false)]
    [InlineData("bot", "botany", "strict", false)]
    [InlineData("bot", "bot open chrome", "strict", true)]
    [InlineData("bot", "hey bot", "strict", true)]
    [InlineData("bot", "bo", "strict", false)]
    [InlineData("rev", "red open spotify", "strict", false)]
    [InlineData("rev", "revolution now", "strict", false)]
    [InlineData("rev", "ref open spotify", "strict", false)]
    [InlineData("rev", "rev open spotify", "strict", true)]
    // Balanced: old fuzzy edit-distance near misses, but no prefix-family look-alikes.
    [InlineData("bot", "both open chrome", "balanced", true)]
    [InlineData("bot", "bots open chrome", "balanced", true)]
    [InlineData("bot", "bottle", "balanced", false)]
    [InlineData("bot", "bother", "balanced", false)]
    [InlineData("bot", "botany", "balanced", false)]
    [InlineData("rev", "red open spotify", "balanced", true)]
    [InlineData("rev", "revolution now", "balanced", false)]
    // Broad: also words that start with the whole wake word.
    [InlineData("bot", "both open chrome", "broad", true)]
    [InlineData("bot", "bottle", "broad", true)]
    [InlineData("bot", "bother", "broad", true)]
    [InlineData("bot", "botany", "broad", true)]
    [InlineData("rev", "revolution now", "broad", true)]
    public void LooksLikeWakeAttempt_HonoursWakeSensitivity(string wake, string heard, string sensitivity, bool expected)
    {
        Assert.Equal(expected, HandsFreeDiagnostics.LooksLikeWakeAttempt(wake, heard, sensitivity));
    }

    [Theory]
    // 0.54 attention-word variants: a near miss after a substitute attention word ("okay computor" for
    // "hey computer") surfaces the notice the same way one after the configured word ("hey computor") does.
    [InlineData("hey computer", "okay comp", "strict", true)]
    [InlineData("hey computer", "okay compute", "strict", true)]
    [InlineData("hey computer", "hello compu", "strict", true)]
    [InlineData("hey computer", "okay computor", "strict", false)]
    [InlineData("hey computer", "okay computerx", "strict", false)]
    [InlineData("hey computer", "hi computor", "balanced", true)]
    [InlineData("hey computer", "okay computor", "balanced", true)]
    [InlineData("hey computer", "okay computor", "broad", true)]
    [InlineData("hey computer", "okay computerx", "balanced", true)]
    [InlineData("hey computer", "okay where is the weather", "strict", false)]
    [InlineData("hey computer", "okay where is the weather", "broad", false)]
    [InlineData("hey computer", "um computer", "balanced", false)]
    [InlineData("hey computer", "so computor", "balanced", false)]
    [InlineData("hey computer", "uh computerx", "broad", false)]
    [InlineData("hey hex", "okay hexa", "balanced", true)]
    [InlineData("hey hex", "okay hexes", "balanced", false)]
    [InlineData("hey hex", "okay hexes", "broad", true)]
    [InlineData("hey hex", "okay hexagon", "broad", true)]
    [InlineData("hey hex", "okay where", "broad", false)]
    public void LooksLikeWakeAttempt_FlagsNearMissesAfterSubstituteAttentionWords(string wake, string heard, string sensitivity, bool expected)
    {
        Assert.Equal(expected, HandsFreeDiagnostics.LooksLikeWakeAttempt(wake, heard, sensitivity));
    }
}
