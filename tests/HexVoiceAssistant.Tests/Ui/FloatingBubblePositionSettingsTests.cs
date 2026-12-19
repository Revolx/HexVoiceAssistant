using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

[Collection(SettingsStoreCollection.Name)]
public class FloatingBubblePositionSettingsTests
{
    [Fact]
    public void SettingsStore_NormalizesAndPersistsTheFloatingBubblePosition()
    {
        var previous = Environment.GetEnvironmentVariable("HEXVOICE_DATA_ROOT");
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-position-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", root);
            var defaults = SettingsStore.Load();
            Assert.Equal(OverlayPosition.BottomRight, defaults.FloatingBubblePosition);
            defaults.FloatingBubblePosition = "top middle";
            SettingsStore.Save(defaults);
            Assert.Equal(OverlayPosition.TopMiddle, SettingsStore.Load().FloatingBubblePosition);
            var saved = File.ReadAllText(AppPaths.SettingsPath);
            Assert.Contains("\"FloatingBubblePosition\": \"TopMiddle\"", saved);
            defaults.FloatingBubblePosition = "not-a-position";
            SettingsStore.Save(defaults);
            Assert.Equal(OverlayPosition.BottomRight, SettingsStore.Load().FloatingBubblePosition);
        }
        finally
        {
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", previous);
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }
}
