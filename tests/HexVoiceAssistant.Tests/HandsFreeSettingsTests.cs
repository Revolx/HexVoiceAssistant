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
        Assert.Equal(3, HandsFreeSettings.MinSilenceGraceSeconds);
        Assert.Equal(10, HandsFreeSettings.MaxSilenceGraceSeconds);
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
    [InlineData(int.MinValue, 3)]
    [InlineData(-5, 3)]
    [InlineData(0, 3)]
    [InlineData(2, 3)]
    [InlineData(3, 3)]
    [InlineData(5, 5)]
    [InlineData(10, 10)]
    [InlineData(11, 10)]
    [InlineData(99, 10)]
    [InlineData(int.MaxValue, 10)]
    public void NormalizeSilenceGrace_ClampsToSupportedRange(int input, int expected)
    {
        Assert.Equal(expected, HandsFreeSettings.NormalizeSilenceGrace(input));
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
            SilenceGraceSeconds = 7,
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
        Assert.Equal(7, settings.SilenceGraceSeconds);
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
            SilenceGraceSeconds = 4,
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
        Assert.Equal(4, settings.SilenceGraceSeconds);
        Assert.True(settings.StartWithWindows);
    }
}
