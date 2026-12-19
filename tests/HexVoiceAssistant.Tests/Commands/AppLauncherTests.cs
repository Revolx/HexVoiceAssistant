using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

[Collection(SettingsStoreCollection.Name)]
public class AppLauncherTests
{
    private const string StartMenuDirsVariable = "HEXVOICE_START_MENU_SEARCH_DIRS";
    private const string AppsFolderEntriesVariable = "HEXVOICE_APPS_FOLDER_ENTRIES";
    private const string SpotifyAumid = "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify";

    private static string CreateShortcut(string root, string relativePath)
    {
        var path = Path.Combine(root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "stub");
        return path;
    }

    private static void WithInstalledApps(Action<string> body, string? appsFolderEntries = null)
    {
        var previousStartMenu = Environment.GetEnvironmentVariable(StartMenuDirsVariable);
        var previousAppsFolder = Environment.GetEnvironmentVariable(AppsFolderEntriesVariable);
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-startmenu-search-" + Guid.NewGuid().ToString("N"));
        try
        {
            Environment.SetEnvironmentVariable(StartMenuDirsVariable, root);
            // Always override the real shell AppsFolder (even with no Store entries) so tests never depend on the
            // Store apps installed on the machine running them.
            Environment.SetEnvironmentVariable(AppsFolderEntriesVariable, appsFolderEntries ?? "-");
            body(root);
        }
        finally
        {
            Environment.SetEnvironmentVariable(StartMenuDirsVariable, previousStartMenu);
            Environment.SetEnvironmentVariable(AppsFolderEntriesVariable, previousAppsFolder);
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void FindStartMenuApplication_MatchesExactNamesAndIgnoresFillerWords()
    {
        WithInstalledApps(root =>
        {
            CreateShortcut(root, @"User\Brave.lnk");
            CreateShortcut(root, @"User\Discord Inc\Discord Canary.lnk");
            CreateShortcut(root, @"User\Discord Inc\Discord.lnk");
            CreateShortcut(root, @"Common\Google Chrome.lnk");
            CreateShortcut(root, @"Common\Visual Studio Code.lnk");
            CreateShortcut(root, @"Common\Not A Shortcut.lnk");
            CreateShortcut(root, @"Common\Ignored.txt");

            Assert.Equal("Brave", AppLauncher.FindStartMenuApplication("brave")?.Name);
            Assert.Equal("Brave", AppLauncher.FindStartMenuApplication(VoiceCommandParser.GetFallbackOpenTarget("Open Brave Browser."))?.Name);
            Assert.Equal("Brave", AppLauncher.FindStartMenuApplication("the brave app")?.Name);
            Assert.Equal("Discord Canary", AppLauncher.FindStartMenuApplication("discord canary")?.Name);
            Assert.Equal("Discord Canary", AppLauncher.FindStartMenuApplication(VoiceCommandParser.GetFallbackOpenTarget("open Discord Canary please"))?.Name);
            Assert.Equal("Discord", AppLauncher.FindStartMenuApplication("discord")?.Name);
            Assert.Equal("Google Chrome", AppLauncher.FindStartMenuApplication("google chrome browser")?.Name);
            Assert.Equal("Not A Shortcut", AppLauncher.FindStartMenuApplication("not a shortcut")?.Name);
            Assert.False(AppLauncher.FindStartMenuApplication("brave")!.IsStoreApp);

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
        });
    }

    [Fact]
    public void FindStartMenuApplication_PrefersExactMatchOverCoreWordMatch()
    {
        WithInstalledApps(root =>
        {
            CreateShortcut(root, @"Apps\Brave Beta.lnk");
            CreateShortcut(root, @"Apps\Brave Browser.lnk");
            CreateShortcut(root, @"Apps\Brave.lnk");

            Assert.Equal("Brave Browser", AppLauncher.FindStartMenuApplication("brave browser")?.Name);
            Assert.Equal("Brave", AppLauncher.FindStartMenuApplication("brave")?.Name);
            Assert.Equal("Brave Beta", AppLauncher.FindStartMenuApplication("brave beta")?.Name);
        });
    }

    [Fact]
    public void FindStartMenuApplication_FindsStoreAppsAndReturnsShellAppsFolderTarget()
    {
        WithInstalledApps(root =>
        {
            CreateShortcut(root, @"Apps\Brave.lnk");
            var spotify = AppLauncher.FindStartMenuApplication("spotify");
            Assert.NotNull(spotify);
            Assert.Equal("Spotify", spotify!.Name);
            Assert.True(spotify.IsStoreApp);
            Assert.Equal($@"shell:AppsFolder\{SpotifyAumid}", spotify.Target);
            Assert.Equal(spotify.Target, spotify.ShortcutPath);

            // Exact and filler-word-exact matching is the same as for Start Menu shortcuts (case-insensitive).
            Assert.Equal("Spotify", AppLauncher.FindStartMenuApplication("Spotify")?.Name);
            Assert.Equal("Spotify", AppLauncher.FindStartMenuApplication("SPOTIFY")?.Name);
            Assert.Equal("Spotify", AppLauncher.FindStartMenuApplication("the spotify app")?.Name);
            Assert.Equal("Spotify", AppLauncher.FindStartMenuApplication(VoiceCommandParser.GetFallbackOpenTarget("Open Spotify."))?.Name);
            Assert.Equal("Spotify", AppLauncher.FindStartMenuApplication(VoiceCommandParser.GetFallbackOpenTarget("hey computer open spotify please"))?.Name);
            Assert.Equal("Microsoft To Do", AppLauncher.FindStartMenuApplication("microsoft to do")?.Name);

            // Still no fuzzy fallback for Store apps.
            Assert.Null(AppLauncher.FindStartMenuApplication("spot"));
            Assert.Null(AppLauncher.FindStartMenuApplication("spo"));
            Assert.Null(AppLauncher.FindStartMenuApplication("spotify premium"));
            Assert.Null(AppLauncher.FindStartMenuApplication("spotify music"));
            Assert.Null(AppLauncher.FindStartMenuApplication("to do"));

            // Start Menu matches keep their existing precedence.
            Assert.Equal("Brave", AppLauncher.FindStartMenuApplication("brave")?.Name);
            Assert.False(AppLauncher.FindStartMenuApplication("brave")!.IsStoreApp);
        }, "Spotify=" + SpotifyAumid + ";Microsoft To Do=Microsoft.Todos_8wekyb3d8bbwe!App");
    }

    [Fact]
    public void FindStartMenuApplication_PrefersStartMenuShortcutWhenStoreAppHasSameName()
    {
        WithInstalledApps(root =>
        {
            CreateShortcut(root, @"Apps\Spotify.lnk");
            CreateShortcut(root, @"Apps\Notepad.lnk");

            var spotify = AppLauncher.FindStartMenuApplication("spotify");
            Assert.NotNull(spotify);
            Assert.False(spotify!.IsStoreApp);
            Assert.EndsWith("Spotify.lnk", spotify.ShortcutPath, StringComparison.OrdinalIgnoreCase);

            var notepad = AppLauncher.FindStartMenuApplication("notepad");
            Assert.Equal("Notepad", notepad?.Name);
            Assert.False(notepad!.IsStoreApp);
            Assert.EndsWith("Notepad.lnk", notepad.ShortcutPath, StringComparison.OrdinalIgnoreCase);

            // Store-only names still resolve while the Start Menu shortcut with the same name is preferred.
            var calculator = AppLauncher.FindStartMenuApplication("calculator");
            Assert.Equal("Calculator", calculator?.Name);
            Assert.True(calculator!.IsStoreApp);
            Assert.Equal("shell:AppsFolder\\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", calculator.Target);
        }, "Spotify=" + SpotifyAumid + ";Notepad=Microsoft.WindowsNotepad_8wekyb3d8bbwe!App;Calculator=Microsoft.WindowsCalculator_8wekyb3d8bbwe!App");
    }

    [Fact]
    public void TryOpenStartMenuApp_LaunchesStoreAppThroughShellAppsFolderTarget()
    {
        WithInstalledApps(root =>
        {
            CreateShortcut(root, @"Apps\Brave.lnk");
            var launched = new List<string>();
            var opened = AppLauncher.TryOpenStartMenuApp(VoiceCommandParser.GetFallbackOpenTarget("open spotify"), launched.Add, out var matchedName, out var error);

            Assert.True(opened);
            Assert.Null(error);
            Assert.Equal("Spotify", matchedName);
            Assert.Equal(new[] { $@"shell:AppsFolder\{SpotifyAumid}" }, launched);

            // Nothing matched: no launcher call and no error (the caller reports its own no-match).
            launched.Clear();
            var unmatched = AppLauncher.TryOpenStartMenuApp("spot", launched.Add, out var unmatchedName, out var unmatchedError);
            Assert.False(unmatched);
            Assert.Empty(launched);
            Assert.Equal(string.Empty, unmatchedName);
            Assert.Null(unmatchedError);

            // A Start Menu shortcut still launches by its .lnk path when both sources have the name.
            launched.Clear();
            var braveOpened = AppLauncher.TryOpenStartMenuApp("brave browser", launched.Add, out var braveName, out _);
            Assert.True(braveOpened);
            Assert.Equal("Brave", braveName);
            Assert.Single(launched);
            Assert.EndsWith("Brave.lnk", launched[0], StringComparison.OrdinalIgnoreCase);
        }, "Spotify=" + SpotifyAumid);
    }
}
