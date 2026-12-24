using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class HandsFreeSettingsTests
{
    [Fact]
    public void Constants_HaveExpectedValues()
    {
        Assert.Equal("PushToTalk", HandsFreeSettings.PushToTalk);
        Assert.Equal("OpenMic", HandsFreeSettings.OpenMic);
        Assert.Equal("1", HandsFreeSettings.ConsentVersion);
        Assert.Equal("hey computer", HandsFreeSettings.DefaultWakePhrase);
        Assert.Equal("stop listening", HandsFreeSettings.DefaultStopPhrase);
        Assert.Equal(250, HandsFreeSettings.MinSilenceGraceMilliseconds);
        Assert.Equal(10000, HandsFreeSettings.MaxSilenceGraceMilliseconds);
        // 0.47.0 default 1250 ms; 0.25-0.46 default 500 ms; 0.24.x default 750 ms.
        Assert.Equal(1250, HandsFreeSettings.DefaultSilenceGraceMilliseconds);
        Assert.Equal(500, HandsFreeSettings.PreviousDefaultSilenceGraceMilliseconds);
        Assert.Equal(750, HandsFreeSettings.LegacyDefaultSilenceGraceMilliseconds);
        Assert.Equal(250, HandsFreeSettings.SilenceGraceStepMilliseconds);
    }

    [Theory]
    [InlineData(null, "PushToTalk")]
    [InlineData("", "PushToTalk")]
    [InlineData("   ", "PushToTalk")]
    [InlineData("PushToTalk", "PushToTalk")]
    [InlineData("pushtotalk", "PushToTalk")]
    [InlineData("OpenMic", "OpenMic")]
    [InlineData("openmic", "OpenMic")]
    [InlineData("  OPENMIC  ", "OpenMic")]
    [InlineData("Open Mic", "PushToTalk")]
    [InlineData("AlwaysListening", "PushToTalk")]
    [InlineData("wake", "PushToTalk")]
    public void NormalizeMode_AcceptsOnlyOpenMicCaseInsensitively(string? input, string expected)
    {
        Assert.Equal(expected, HandsFreeSettings.NormalizeMode(input));
    }

    [Theory]
    [InlineData(null, "hey computer")]
    [InlineData("", "hey computer")]
    [InlineData("   ", "hey computer")]
    [InlineData("hey computer", "hey computer")]
    [InlineData("  Hey   Computer  ", "Hey Computer")]
    [InlineData("hey\tcomputer\nnow", "hey computer now")]
    [InlineData("...", "hey computer")]
    [InlineData("!!! ???", "hey computer")]
    public void NormalizeWakePhrase_TrimsCollapsesAndDefaultsBlank(string? input, string expected)
    {
        Assert.Equal(expected, HandsFreeSettings.NormalizeWakePhrase(input));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData("  stop   listening  ", "stop listening")]
    [InlineData("Stop\tListening\nNow", "Stop Listening Now")]
    [InlineData("...", "")]
    [InlineData("!!!", "")]
    public void NormalizeStopPhrase_TrimsCollapsesAndAllowsBlankToDisable(string? input, string expected)
    {
        Assert.Equal(expected, HandsFreeSettings.NormalizeStopPhrase(input));
    }

    [Theory]
    [InlineData(int.MinValue, 250)]
    [InlineData(-5, 250)]
    [InlineData(0, 250)]
    [InlineData(100, 250)]
    [InlineData(249, 250)]
    [InlineData(250, 250)]
    [InlineData(300, 250)]
    [InlineData(374, 250)]
    [InlineData(375, 500)]
    [InlineData(376, 500)]
    [InlineData(500, 500)]
    [InlineData(750, 750)]
    [InlineData(760, 750)]
    [InlineData(875, 1000)]
    [InlineData(1000, 1000)]
    [InlineData(1500, 1500)]
    [InlineData(7000, 7000)]
    [InlineData(9875, 10000)]
    [InlineData(10000, 10000)]
    [InlineData(10001, 10000)]
    [InlineData(99999, 10000)]
    [InlineData(int.MaxValue, 10000)]
    public void NormalizeSilenceGrace_ClampsToRangeAndSnapsToThe250msStep(int input, int expected)
    {
        Assert.Equal(expected, HandsFreeSettings.NormalizeSilenceGrace(input));
    }

    [Fact]
    public void NormalizeSilenceGrace_DefaultIsTheAutomatic1250Milliseconds()
    {
        Assert.Equal(1250, HandsFreeSettings.NormalizeSilenceGrace(HandsFreeSettings.DefaultSilenceGraceMilliseconds));
        Assert.Equal(1250, new AppSettings().SilenceGraceMilliseconds);
        Assert.Equal("1.25 s", HandsFreeSettings.FormatSilenceGrace(HandsFreeSettings.DefaultSilenceGraceMilliseconds));
        // Old defaults: 500 ms (0.25.0-0.46.x) and 750 ms (0.24.x, migrated before 0.25.0).
        Assert.Equal(500, HandsFreeSettings.PreviousDefaultSilenceGraceMilliseconds);
        Assert.Equal(750, HandsFreeSettings.LegacyDefaultSilenceGraceMilliseconds);
    }

    [Theory]
    [InlineData("test", true)]
    [InlineData("hey", true)]
    [InlineData("Test!", true)]
    [InlineData("  test  ", true)]
    [InlineData("computer", true)]
    [InlineData("hey computer", false)]
    [InlineData("hey jarvis", false)]
    [InlineData("okay computer", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void IsRiskyWakePhrase_FlagsOnlySingleShortWords(string? phrase, bool expected)
    {
        Assert.Equal(expected, HandsFreeSettings.IsRiskyWakePhrase(phrase));
    }

    [Fact]
    public void WakePhraseTip_MentionsTheConfiguredOneWordPhrase_AndIsNullForAKeepsakePhrase()
    {
        var tip = HandsFreeSettings.WakePhraseTip("test");
        Assert.NotNull(tip);
        Assert.Contains("short one-word wake phrase like \"test\"", tip);
        Assert.Contains("distinctive two-word phrase works best", tip);
        Assert.Null(HandsFreeSettings.WakePhraseTip("hey computer"));
        Assert.Null(HandsFreeSettings.WakePhraseTip(""));
    }

    [Theory]
    [InlineData(250, "0.25 s")]
    [InlineData(500, "0.5 s")]
    [InlineData(750, "0.75 s")]
    [InlineData(1000, "1 s")]
    [InlineData(1250, "1.25 s")]
    [InlineData(1500, "1.5 s")]
    [InlineData(7000, "7 s")]
    [InlineData(10000, "10 s")]
    [InlineData(0, "0.25 s")]
    [InlineData(99999, "10 s")]
    public void FormatSilenceGrace_UsesSecondsWithUpToTwoDecimals(int input, string expected)
    {
        Assert.Equal(expected, HandsFreeSettings.FormatSilenceGrace(input));
    }

    [Theory]
    [InlineData("PushToTalk", false)]
    [InlineData("OpenMic", true)]
    [InlineData("openmic", true)]
    [InlineData("  OPENMIC  ", true)]
    [InlineData("AlwaysListening", false)]
    [InlineData(null, false)]
    public void IsOpenMic_ReflectsActivationMode(string? mode, bool expected)
    {
        var settings = new AppSettings { ActivationMode = mode! };
        Assert.Equal(expected, HandsFreeSettings.IsOpenMic(settings));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("0", false)]
    [InlineData("2", false)]
    [InlineData(" 1", false)]
    [InlineData("1 ", false)]
    [InlineData("01", false)]
    [InlineData("1", true)]
    public void IsConsentCurrent_RequiresExactCurrentVersion(string? version, bool expected)
    {
        var settings = new AppSettings { HandsFreeConsentVersion = version };
        Assert.Equal(expected, HandsFreeSettings.IsConsentCurrent(settings));
    }

    [Fact]
    public void IsConsentCurrent_IgnoresTimestampWithoutMatchingVersion()
    {
        var settings = new AppSettings { HandsFreeConsentAcceptedAtUtc = DateTimeOffset.UtcNow };
        Assert.False(HandsFreeSettings.IsConsentCurrent(settings));
    }

    [Fact]
    public void AcceptConsent_RecordsCurrentVersionAndUtcTimestampWithoutTouchingOtherSettings()
    {
        var settings = new AppSettings
        {
            ActivationMode = HandsFreeSettings.OpenMic,
            WakePhrase = "hey hex",
            StopPhrase = "halt",
            SilenceGraceMilliseconds = 7000,
            HandsFreeConsentVersion = "0",
            HandsFreeConsentAcceptedAtUtc = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero),
            StartWithWindows = true,
        };
        var before = DateTimeOffset.UtcNow;

        HandsFreeSettings.AcceptConsent(settings);
        var after = DateTimeOffset.UtcNow;

        Assert.Equal("1", settings.HandsFreeConsentVersion);
        Assert.NotNull(settings.HandsFreeConsentAcceptedAtUtc);
        Assert.Equal(TimeSpan.Zero, settings.HandsFreeConsentAcceptedAtUtc!.Value.Offset);
        Assert.InRange(settings.HandsFreeConsentAcceptedAtUtc.Value, before, after);
        Assert.True(HandsFreeSettings.IsConsentCurrent(settings));
        Assert.Equal("OpenMic", settings.ActivationMode);
        Assert.Equal("hey hex", settings.WakePhrase);
        Assert.Equal("halt", settings.StopPhrase);
        Assert.Equal(7000, settings.SilenceGraceMilliseconds);
        Assert.True(settings.StartWithWindows);
    }

    [Fact]
    public void ClearConsent_ClearsOnlyConsentFields()
    {
        var settings = new AppSettings
        {
            ActivationMode = HandsFreeSettings.OpenMic,
            WakePhrase = "hey hex",
            StopPhrase = "",
            SilenceGraceMilliseconds = 4000,
            HandsFreeConsentVersion = HandsFreeSettings.ConsentVersion,
            HandsFreeConsentAcceptedAtUtc = new DateTimeOffset(2026, 12, 18, 5, 0, 0, TimeSpan.Zero),
            StartWithWindows = true,
        };

        HandsFreeSettings.ClearConsent(settings);

        Assert.Null(settings.HandsFreeConsentVersion);
        Assert.Null(settings.HandsFreeConsentAcceptedAtUtc);
        Assert.False(HandsFreeSettings.IsConsentCurrent(settings));
        Assert.Equal("OpenMic", settings.ActivationMode);
        Assert.Equal("hey hex", settings.WakePhrase);
        Assert.Equal("", settings.StopPhrase);
        Assert.Equal(4000, settings.SilenceGraceMilliseconds);
        Assert.True(settings.StartWithWindows);
    }
}
