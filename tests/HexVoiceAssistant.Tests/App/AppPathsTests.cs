using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

[Collection(SettingsStoreCollection.Name)]
public class AppPathsTests
{
    [Fact]
    public void StartMenuShortcutPath_UsesOverrideFolderAndAppName()
    {
        var previous = Environment.GetEnvironmentVariable("HEXVOICE_START_MENU_DIR");
        var folder = Path.Combine(Path.GetTempPath(), "hexvoice-startmenu-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            Environment.SetEnvironmentVariable("HEXVOICE_START_MENU_DIR", folder);
            Assert.Equal(Path.Combine(folder, AppInfo.Name + ".lnk"), AppPaths.StartMenuShortcutPath);
        }
        finally
        {
            Environment.SetEnvironmentVariable("HEXVOICE_START_MENU_DIR", previous);
        }
    }

    [Fact]
    public void InstallDirectory_UsesAndClearsStoredInstallLocation()
    {
        var previousData = Environment.GetEnvironmentVariable("HEXVOICE_DATA_ROOT");
        var previousInstall = Environment.GetEnvironmentVariable("HEXVOICE_INSTALL_ROOT");
        var previousRegistry = Environment.GetEnvironmentVariable("HEXVOICE_UNINSTALL_REGISTRY_KEY");
        var data = Path.Combine(Path.GetTempPath(), "hexvoice-paths-test-" + Guid.NewGuid().ToString("N"));
        var custom = Path.Combine(data, "CustomApps", "HexVoiceAssistant");
        try
        {
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", data);
            Environment.SetEnvironmentVariable("HEXVOICE_INSTALL_ROOT", null);
            Environment.SetEnvironmentVariable("HEXVOICE_UNINSTALL_REGISTRY_KEY", @"Software\Revolx\HexVoiceAssistantTests\paths-" + Guid.NewGuid().ToString("N"));

            Assert.Equal(AppPaths.DefaultInstallDirectory, AppPaths.InstallDirectory);
            AppPaths.SetInstallLocation(custom);
            Assert.Equal(Path.GetFullPath(custom), AppPaths.InstallDirectory);
            Assert.Equal(Path.Combine(Path.GetFullPath(custom), AppInfo.ExecutableName), AppPaths.InstalledExePath);
            Assert.True(File.Exists(AppPaths.InstallLocationFilePath));

            AppPaths.ClearInstallLocation();
            Assert.Equal(AppPaths.DefaultInstallDirectory, AppPaths.InstallDirectory);
            Assert.False(File.Exists(AppPaths.InstallLocationFilePath));
        }
        finally
        {
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", previousData);
            Environment.SetEnvironmentVariable("HEXVOICE_INSTALL_ROOT", previousInstall);
            Environment.SetEnvironmentVariable("HEXVOICE_UNINSTALL_REGISTRY_KEY", previousRegistry);
            try { if (Directory.Exists(data)) Directory.Delete(data, recursive: true); } catch { }
        }
    }

    [Fact]
    public void ValidateInstallDirectory_AcceptsDedicatedFoldersAndRejectsUnsafeOnes()
    {
        var previousData = Environment.GetEnvironmentVariable("HEXVOICE_DATA_ROOT");
        var previousInstall = Environment.GetEnvironmentVariable("HEXVOICE_INSTALL_ROOT");
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-validate-test-" + Guid.NewGuid().ToString("N"));
        var empty = Path.Combine(root, "Empty");
        var appOnly = Path.Combine(root, "AppOnly");
        var nonEmpty = Path.Combine(root, "NonEmpty");
        var data = Path.Combine(root, "Data");
        try
        {
            Directory.CreateDirectory(empty);
            Directory.CreateDirectory(appOnly);
            Directory.CreateDirectory(nonEmpty);
            Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(appOnly, AppInfo.ExecutableName), "stub");
            File.WriteAllText(Path.Combine(nonEmpty, "unrelated.txt"), "keep me");
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", data);
            Environment.SetEnvironmentVariable("HEXVOICE_INSTALL_ROOT", null);

            Assert.False(InstallationService.ValidateInstallDirectory(null, out _, out _));
            Assert.False(InstallationService.ValidateInstallDirectory("", out _, out _));
            Assert.False(InstallationService.ValidateInstallDirectory("relative\\folder", out _, out _));
            Assert.False(InstallationService.ValidateInstallDirectory(Path.GetPathRoot(root)!, out _, out _));
            Assert.False(InstallationService.ValidateInstallDirectory(nonEmpty, out _, out _));
            Assert.False(InstallationService.ValidateInstallDirectory(data, out _, out _));
            Assert.False(InstallationService.ValidateInstallDirectory(Path.Combine(data, "Install"), out _, out _));
            Assert.False(InstallationService.ValidateInstallDirectory(Environment.GetFolderPath(Environment.SpecialFolder.Windows), out _, out _));

            Assert.True(InstallationService.ValidateInstallDirectory(empty, out var normalizedEmpty, out var errorEmpty), errorEmpty);
            Assert.Equal(Path.GetFullPath(empty), normalizedEmpty);
            Assert.True(InstallationService.ValidateInstallDirectory(appOnly, out var normalizedApp, out var errorApp), errorApp);
            Assert.Equal(Path.GetFullPath(appOnly), normalizedApp);
            Assert.True(InstallationService.ValidateInstallDirectory(AppPaths.DefaultInstallDirectory, out _, out var errorDefault), errorDefault);
        }
        finally
        {
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", previousData);
            Environment.SetEnvironmentVariable("HEXVOICE_INSTALL_ROOT", previousInstall);
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void UninstallRegistryKeyPath_UsesOverrideWithoutPathNormalization()
    {
        var previous = Environment.GetEnvironmentVariable("HEXVOICE_UNINSTALL_REGISTRY_KEY");
        try
        {
            Environment.SetEnvironmentVariable("HEXVOICE_UNINSTALL_REGISTRY_KEY", @"Software\Revolx\HexVoiceAssistantTests\sample");
            Assert.Equal(@"Software\Revolx\HexVoiceAssistantTests\sample", AppPaths.UninstallRegistryKeyPath);
        }
        finally
        {
            Environment.SetEnvironmentVariable("HEXVOICE_UNINSTALL_REGISTRY_KEY", previous);
        }
    }
}
