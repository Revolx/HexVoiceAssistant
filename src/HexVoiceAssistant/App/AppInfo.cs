using System.Reflection;

namespace HexVoiceAssistant;

public static class AppInfo
{
    public const string Name = "Hex Voice Assistant";
    public const string ExecutableName = "HexVoiceAssistant.exe";
    public const string GitHubRepository = "Revolx/HexVoiceAssistant";
    public const string RepositoryUrl = "https://github.com/" + GitHubRepository;
    public const string LatestReleaseApiUrl = "https://api.github.com/repos/" + GitHubRepository + "/releases/latest";

    public static Version Version => Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0, 0);

    public static string VersionText
    {
        get
        {
            var version = Version;
            return version.Revision > 0
                ? $"{version.Major}.{version.Minor}.{version.Build}.{version.Revision}"
                : $"{version.Major}.{version.Minor}.{version.Build}";
        }
    }

    public static string UserAgent => "HexVoiceAssistant/" + VersionText;
}
