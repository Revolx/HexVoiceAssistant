using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

[Collection(SettingsStoreCollection.Name)]
public class AppLauncherTests
{
    private static string CreateShortcut(string root, string relativePath)
    {
        var path = Path.Combine(root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "stub");
        return path;
    }

    [Fact]
    public void FindStartMenuApplication_MatchesExactNamesAndIgnoresFillerWords()
    {
        var previous = Environment.GetEnvironmentVariable("HEXVOICE_START_MENU_SEARCH_DIRS");
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-startmenu-search-" + Guid.NewGuid().ToString("N"));
        try
        {
            CreateShortcut(root, @"User\Brave.lnk");
            CreateShortcut(root, @"User\Discord Inc\Discord Canary.lnk");
            CreateShortcut(root, @"User\Discord Inc\Discord.lnk");
            CreateShortcut(root, @"Common\Google Chrome.lnk");
            CreateShortcut(root, @"Common\Visual Studio Code.lnk");
            CreateShortcut(root, @"Common\Not A Shortcut.lnk");
            CreateShortcut(root, @"Common\Ignored.txt");
            Environment.SetEnvironmentVariable("HEXVOICE_START_MENU_SEARCH_DIRS", root);

            Assert.Equal("Brave", AppLauncher.FindStartMenuApplication("brave")?.Name);
            Assert.Equal("Brave", AppLauncher.FindStartMenuApplication(VoiceCommandParser.GetFallbackOpenTarget("Open Brave Browser."))?.Name);
            Assert.Equal("Brave", AppLauncher.FindStartMenuApplication("the brave app")?.Name);
            Assert.Equal("Discord Canary", AppLauncher.FindStartMenuApplication("discord canary")?.Name);
            Assert.Equal("Discord Canary", AppLauncher.FindStartMenuApplication(VoiceCommandParser.GetFallbackOpenTarget("open Discord Canary please"))?.Name);
            Assert.Equal("Discord", AppLauncher.FindStartMenuApplication("discord")?.Name);
            Assert.Equal("Google Chrome", AppLauncher.FindStartMenuApplication("google chrome browser")?.Name);
            Assert.Equal("Not A Shortcut", AppLauncher.FindStartMenuApplication("not a shortcut")?.Name);

            // No fuzzy fallback: an unknown or partial name must not pick an installed app.
            Assert.Null(AppLauncher.FindStartMenuApplication("brave browser beta"));
            Assert.Null(AppLauncher.FindStartMenuApplication("visual studio"));
            Assert.Null(AppLauncher.FindStartMenuApplication("visual"));
            Assert.Null(AppLauncher.FindStartMenuApplication("chrome and steam"));
            Assert.Null(AppLauncher.FindStartMenuApplication("the door"));
            Assert.Null(AppLauncher.FindStartMenuApplication("spotify"));
            Assert.Null(AppLauncher.FindStartMenuApplication("ignored"));
            Assert.Null(AppLauncher.FindStartMenuApplication(""));
            Assert.Null(AppLauncher.FindStartMenuApplication("the app"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("HEXVOICE_START_MENU_SEARCH_DIRS", previous);
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void FindStartMenuApplication_PrefersExactMatchOverCoreWordMatch()
    {
        var previous = Environment.GetEnvironmentVariable("HEXVOICE_START_MENU_SEARCH_DIRS");
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-startmenu-exact-" + Guid.NewGuid().ToString("N"));
        try
        {
            CreateShortcut(root, @"Apps\Brave Beta.lnk");
            CreateShortcut(root, @"Apps\Brave Browser.lnk");
            CreateShortcut(root, @"Apps\Brave.lnk");
            Environment.SetEnvironmentVariable("HEXVOICE_START_MENU_SEARCH_DIRS", root);

            Assert.Equal("Brave Browser", AppLauncher.FindStartMenuApplication("brave browser")?.Name);
            Assert.Equal("Brave", AppLauncher.FindStartMenuApplication("brave")?.Name);
            Assert.Equal("Brave Beta", AppLauncher.FindStartMenuApplication("brave beta")?.Name);
        }
        finally
        {
            Environment.SetEnvironmentVariable("HEXVOICE_START_MENU_SEARCH_DIRS", previous);
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }
}
