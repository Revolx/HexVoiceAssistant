using System.Text.Json;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class AppSettingsTests
{
    [Fact]
    public void Defaults_AreSafeAndEnableLaunchUpdateChecks()
    {
        var settings = new AppSettings();
        Assert.Equal("System", settings.Theme);
        Assert.True(settings.MinimizeToTray);
        Assert.False(settings.StartAssistantOnLaunch);
        Assert.True(settings.CheckForUpdatesOnLaunch);
        Assert.False(settings.StartWithWindows);
        Assert.Null(settings.AcceptedLicenseVersion);
        Assert.Null(settings.AcceptedLicenseFingerprint);
        Assert.Null(settings.LicenseAcceptedAtUtc);
    }

    [Fact]
    public void LicenseAcceptance_RoundTripsThroughJson()
    {
        var original = new AppSettings
        {
            AcceptedLicenseVersion = "1.0.0",
            AcceptedLicenseFingerprint = new string('a', 64),
            LicenseAcceptedAtUtc = new DateTimeOffset(2026, 12, 18, 5, 0, 0, TimeSpan.Zero),
        };

        var json = JsonSerializer.Serialize(original);
        var loaded = JsonSerializer.Deserialize<AppSettings>(json);

        Assert.NotNull(loaded);
        Assert.Equal(original.AcceptedLicenseVersion, loaded!.AcceptedLicenseVersion);
        Assert.Equal(original.AcceptedLicenseFingerprint, loaded.AcceptedLicenseFingerprint);
        Assert.Equal(original.LicenseAcceptedAtUtc, loaded.LicenseAcceptedAtUtc);
    }

    [Fact]
    public void MissingJsonProperty_KeepsLaunchUpdateChecksEnabled()
    {
        var settings = JsonSerializer.Deserialize<AppSettings>("{}", new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(settings);
        Assert.True(settings.CheckForUpdatesOnLaunch);
    }

    [Fact]
    public void ExplicitlyDisabledLaunchUpdateChecks_ArePreserved()
    {
        var settings = JsonSerializer.Deserialize<AppSettings>("{\"CheckForUpdatesOnLaunch\":false}", new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(settings);
        Assert.False(settings.CheckForUpdatesOnLaunch);
    }
}
