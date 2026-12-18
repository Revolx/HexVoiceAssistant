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
