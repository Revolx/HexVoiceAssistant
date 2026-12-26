using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.48 safe diagnostics: allowlisted environment fields only; wake/stop phrases, microphone ids/names, Pro/licence
/// data, custom paths, transcript/history and usernames never enter the block.
/// </summary>
public class SupportDiagnosticsTests
{
    private const string WakeSentinel = "wake-phrase-SENTINEL-123";
    private const string StopSentinel = "stop-phrase-SENTINEL-456";
    private const string MicSentinel = "mic-endpoint-SENTINEL-789";
    private const string PathSentinel = "C:\\Users\\secretuser\\custom-secret.wav";

    private static AppSettings SensitiveSettings() => new()
    {
        WakePhrase = WakeSentinel,
        StopPhrase = StopSentinel,
        SpeechMicrophoneDevice = MicSentinel,
        CustomSoundPath = PathSentinel,
        AcceptedLicenseVersion = "secret-license-version",
        AcceptedLicenseFingerprint = "secret-license-fingerprint",
        ActivationMode = HandsFreeSettings.PushToTalk,
        SilenceGraceMilliseconds = 500,
        Theme = "Dark",
    };

    private static SupportDiagnosticsInfo SafeInfo() => SupportDiagnostics.Collect(
        SensitiveSettings(),
        isPortable: true,
        engine: SpeechEngineMode.Local,
        windowsVersion: "Windows 11 Pro 24H2 (build 26100.1234)",
        architecture: "x64",
        isPro: false,
        installKind: "Portable");

    [Fact]
    public void Build_ContainsTheAllowlistedEnvironmentFields()
    {
        var text = SupportDiagnostics.Build(SafeInfo());
        Assert.Contains("Hex Voice Assistant diagnostics (safe to share)", text);
        Assert.Contains("App: Hex Voice Assistant " + AppInfo.VersionText, text);
        Assert.Contains("Edition: Free", text);
        Assert.Contains("Windows: Windows 11 Pro 24H2 (build 26100.1234) (x64)", text);
        Assert.Contains("Install: Portable", text);
        Assert.Contains("Speech engine: Bundled local", text);
        Assert.Contains("Activation mode: Push-to-talk", text);
        Assert.Contains("Silence grace: 500 ms", text);
        Assert.Contains("Wake matching: Strict", text);
        Assert.Contains("Speaker guard: On", text);
        Assert.Contains("Theme: Dark", text);
        Assert.Contains(SupportDiagnostics.PrivacyLine, text);
    }

    [Fact]
    public void Build_NeverIncludesWakeStopMicrophoneProLicencePathsOrUsernames()
    {
        var text = SupportDiagnostics.Build(SafeInfo());
        Assert.DoesNotContain(WakeSentinel, text);
        Assert.DoesNotContain(StopSentinel, text);
        Assert.DoesNotContain(MicSentinel, text);
        Assert.DoesNotContain(PathSentinel, text);
        Assert.DoesNotContain("secretuser", text);
        Assert.DoesNotContain("custom-secret.wav", text);
        Assert.DoesNotContain("secret-license", text);
        Assert.DoesNotContain("C:\\", text);
        Assert.DoesNotContain("activity.log", text);
        Assert.DoesNotContain("Hey computer", text, StringComparison.OrdinalIgnoreCase);
        var userName = Environment.UserName;
        if (!string.IsNullOrWhiteSpace(userName) && userName.Length >= 4) Assert.DoesNotContain(userName, text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Collect_ReflectsEditionEngineActivationInstallSilenceAndTheme()
    {
        var settings = SensitiveSettings();
        settings.ActivationMode = HandsFreeSettings.OpenMic;
        settings.SilenceGraceMilliseconds = 7000;
        settings.WakeSensitivity = HandsFreeSettings.WakeSensitivityBroad;
        settings.IgnoreSpeakerAudio = false;
        settings.Theme = "Light";
        var text = SupportDiagnostics.Build(SupportDiagnostics.Collect(settings, isPortable: false,
            engine: SpeechEngineMode.Hex, windowsVersion: "Windows 10 Pro 22H2 (build 19045.1)", architecture: "ARM64",
            isPro: true, installKind: "Microsoft Store"));
        Assert.Contains("Edition: Pro", text);
        Assert.Contains("Install: Microsoft Store", text);
        Assert.Contains("Speech engine: Hex (installed)", text);
        Assert.Contains("Activation mode: Hands-free", text);
        Assert.Contains("Silence grace: 7000 ms", text);
        Assert.Contains("Wake matching: Broad", text);
        Assert.Contains("Speaker guard: Off", text);
        Assert.Contains("Theme: Light", text);
        Assert.Contains("Windows: Windows 10 Pro 22H2 (build 19045.1) (ARM64)", text);
    }

    [Theory]
    [InlineData("  Windows 11\r\nPro\t24H2  ", "Windows 11 Pro 24H2")]
    [InlineData("C:\\Users\\alice\\secret /tmp <x> name", "C:Usersalicesecret tmp x name")]
    [InlineData("   ", "Unknown")]
    [InlineData(null, "Unknown")]
    [InlineData("line1\u0001line2\u0002", "line1 line2")]
    public void SanitizeValue_StripsControlCharactersNewlinesPathsAndCapsLength(string? raw, string expected)
    {
        Assert.Equal(expected, SupportDiagnostics.SanitizeValue(raw));
    }

    [Fact]
    public void SanitizeValue_CapsLongValues()
    {
        var clean = SupportDiagnostics.SanitizeValue(new string('x', 300), maxLength: 40);
        Assert.Equal(40, clean.Length);
        Assert.All(clean, ch => Assert.Equal('x', ch));
    }

    [Fact]
    public void CollectAndBuild_IsOneSafeBlock()
    {
        var text = SupportDiagnostics.CollectAndBuild(SensitiveSettings(), isPortable: true);
        Assert.StartsWith(SupportDiagnostics.Heading, text);
        Assert.Contains("App: Hex Voice Assistant " + AppInfo.VersionText, text);
        Assert.DoesNotContain(WakeSentinel, text);
        Assert.DoesNotContain(StopSentinel, text);
        Assert.DoesNotContain(MicSentinel, text);
    }
}
