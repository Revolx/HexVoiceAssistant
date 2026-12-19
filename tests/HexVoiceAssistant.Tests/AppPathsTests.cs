using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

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
