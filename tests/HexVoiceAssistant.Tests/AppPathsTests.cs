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
}
