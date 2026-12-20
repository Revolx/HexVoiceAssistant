using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

[Collection(SettingsStoreCollection.Name)]
public class RunningAppStartMenuTests
{
    private static void WithStartMenu(string root, string targets, Action body)
    {
        var previousDirs = Environment.GetEnvironmentVariable("HEXVOICE_START_MENU_SEARCH_DIRS");
        var previousApps = Environment.GetEnvironmentVariable("HEXVOICE_APPS_FOLDER_ENTRIES");
        var previousTargets = Environment.GetEnvironmentVariable(AppLauncher.StartMenuShortcutTargetsVariable);
        try
        {
            Environment.SetEnvironmentVariable("HEXVOICE_START_MENU_SEARCH_DIRS", root);
            Environment.SetEnvironmentVariable("HEXVOICE_APPS_FOLDER_ENTRIES", "-");
            Environment.SetEnvironmentVariable(AppLauncher.StartMenuShortcutTargetsVariable, targets);
            body();
        }
        finally
        {
            Environment.SetEnvironmentVariable("HEXVOICE_START_MENU_SEARCH_DIRS", previousDirs);
            Environment.SetEnvironmentVariable("HEXVOICE_APPS_FOLDER_ENTRIES", previousApps);
            Environment.SetEnvironmentVariable(AppLauncher.StartMenuShortcutTargetsVariable, previousTargets);
        }
    }

    private static string Shortcut(string root, string relative)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "stub");
        return path;
    }

    private static string ExistingFile(string root, string relative)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "stub exe");
        return path;
    }

    [Fact]
    public void FindStartMenuApplication_SkipsStaleExactShortcut_AndUsesValidPrefixCandidate()
    {
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-startmenu-validity-" + Guid.NewGuid().ToString("N"));
        try
        {
            var staleTarget = Path.Combine(root, "Versions", "version-old", "RobloxPlayerBeta.exe"); // not created
            var validExe = ExistingFile(root, @"Versions\version-new\RobloxPlayerBeta.exe");
            Shortcut(root, "Roblox.lnk");
            Shortcut(root, @"Roblox\Roblox Player.lnk");
            var targets = "Roblox.lnk=" + staleTarget + ";Roblox Player.lnk=" + validExe;
            WithStartMenu(root, targets, () =>
            {
                var match = AppLauncher.FindStartMenuApplication("roblox");
                Assert.NotNull(match);
                Assert.Equal("Roblox Player", match!.Name);
                Assert.Equal(Path.Combine(root, @"Roblox\Roblox Player.lnk"), match.ShortcutPath);
                Assert.Equal("Roblox Player", AppLauncher.FindStartMenuApplication("roblox player")?.Name);

                // The full open path launches the valid shortcut, never the stale exact one.
                var launched = new List<string>();
                var opened = AppLauncher.TryOpenStartMenuApp("roblox", launched.Add, out var matched, out var isStore, out var error);
                Assert.True(opened);
                Assert.Null(error);
                Assert.Equal("Roblox Player", matched);
                Assert.False(isStore);
                Assert.Single(launched);
                Assert.Equal(match.ShortcutPath, launched[0]);
            });
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void FindStartMenuApplication_KeepsValidExactMatchPreference()
    {
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-startmenu-validity-" + Guid.NewGuid().ToString("N"));
        try
        {
            var brave = ExistingFile(root, "bin/brave.exe");
            var braveBeta = ExistingFile(root, "bin/brave-beta.exe");
            Shortcut(root, "Brave.lnk");
            Shortcut(root, "Brave Beta.lnk");
            Shortcut(root, "Brave Browser.lnk");
            var targets = "Brave.lnk=" + brave + ";Brave Beta.lnk=" + braveBeta + ";Brave Browser.lnk=" + brave;
            WithStartMenu(root, targets, () =>
            {
                Assert.Equal("Brave", AppLauncher.FindStartMenuApplication("brave")?.Name);
                Assert.Equal("Brave Beta", AppLauncher.FindStartMenuApplication("brave beta")?.Name);
                Assert.Equal("Brave Browser", AppLauncher.FindStartMenuApplication("brave browser")?.Name);
            });
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void FindStartMenuApplication_AllExactShortcutsStale_WithoutValidFallback_ReturnsNull()
    {
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-startmenu-validity-" + Guid.NewGuid().ToString("N"));
        try
        {
            Shortcut(root, "Stale App.lnk");
            var targets = "Stale App.lnk=" + Path.Combine(root, "gone", "StaleApp.exe");
            WithStartMenu(root, targets, () =>
            {
                Assert.Null(AppLauncher.FindStartMenuApplication("stale app"));
                var launched = new List<string>();
                Assert.False(AppLauncher.TryOpenStartMenuApp("stale app", launched.Add, out _, out var error));
                Assert.Empty(launched);
                Assert.Null(error);
            });
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void FindStartMenuApplication_StaleExactShortcut_DoesNotBlockAValidStoreApp()
    {
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-startmenu-validity-" + Guid.NewGuid().ToString("N"));
        try
        {
            Shortcut(root, "Spotify.lnk");
            var targets = "Spotify.lnk=" + Path.Combine(root, "gone", "Spotify.exe");
            WithStartMenu(root, targets, () =>
            {
                Environment.SetEnvironmentVariable("HEXVOICE_APPS_FOLDER_ENTRIES", "Spotify=SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify");
                var match = AppLauncher.FindStartMenuApplication("spotify");
                Assert.NotNull(match);
                Assert.Equal("Spotify", match!.Name);
                Assert.True(match.IsStoreApp);
                Assert.StartsWith("shell:AppsFolder\\", match.Target);
            });
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void IsShortcutTargetPresent_TreatsUrlsShellsFoldersAndFilesAsValid_ButNotMissingPaths()
    {
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-startmenu-validity-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var file = ExistingFile(root, "app.exe");
            Assert.True(AppLauncher.IsShortcutTargetPresent(file));
            Assert.True(AppLauncher.IsShortcutTargetPresent(root));
            Assert.True(AppLauncher.IsShortcutTargetPresent("https://example.com"));
            Assert.True(AppLauncher.IsShortcutTargetPresent("shell:AppsFolder\\Some.App_123!App"));
            Assert.False(AppLauncher.IsShortcutTargetPresent(Path.Combine(root, "missing", "app.exe")));
            Assert.True(AppLauncher.IsShortcutTargetPresent(""));
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }
}
