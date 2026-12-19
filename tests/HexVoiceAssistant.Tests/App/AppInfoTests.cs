using System.Reflection;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class AppInfoTests
{
    [Fact]
    public void VersionText_RepresentsTheShippedVersion()
    {
        Assert.True(Version.TryParse(AppInfo.VersionText, out var parsed), AppInfo.VersionText);
        Assert.Equal(new Version(0, 19, 0, 0), VersionUtil.Normalize(AppInfo.Version));
        Assert.Equal(new Version(0, 19, 0, 0), VersionUtil.Normalize(parsed!));
        Assert.Matches(@"^0\.19\.0(?:\.0)?$", AppInfo.VersionText);
    }

    [Fact]
    public void Version_MatchesAssemblyVersionOfTheAppAssembly()
    {
        Assert.Equal("HexVoiceAssistant", typeof(AppInfo).Assembly.GetName().Name);
        Assert.Equal(VersionUtil.Normalize(Version.Parse(AppInfo.VersionText)), VersionUtil.Normalize(AppInfo.Version));
    }

    [Fact]
    public void Constants_AreConsistent()
    {
        Assert.Equal("Hex Voice Assistant", AppInfo.Name);
        Assert.Equal("HexVoiceAssistant.exe", AppInfo.ExecutableName);
        Assert.Equal("Revolx/HexVoiceAssistant", AppInfo.GitHubRepository);
        Assert.Equal("https://api.github.com/repos/Revolx/HexVoiceAssistant/releases/latest", AppInfo.LatestReleaseApiUrl);
    }

    [Fact]
    public void AssemblyMetadata_IdentifiesProductAndVersion()
    {
        var assembly = typeof(AppInfo).Assembly;
        Assert.Equal("Hex Voice Assistant", assembly.GetCustomAttribute<AssemblyProductAttribute>()?.Product);
        Assert.Equal("Hex Voice Assistant", assembly.GetCustomAttribute<AssemblyTitleAttribute>()?.Title);
        Assert.Equal("Revolx", assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company);
        Assert.Equal("0.19.0.0", assembly.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version);
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? string.Empty;
        Assert.StartsWith("0.19.0", informational);
    }

    [Fact]
    public void UserAgent_UsesExecutableNameAndVersionText()
    {
        Assert.Equal("HexVoiceAssistant/" + AppInfo.VersionText, AppInfo.UserAgent);
        Assert.StartsWith("HexVoiceAssistant/0.19.0", AppInfo.UserAgent);
    }
}
