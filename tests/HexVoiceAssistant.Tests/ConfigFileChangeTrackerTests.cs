using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class ConfigFileChangeTrackerTests
{
    [Fact]
    public void HasChanged_DetectsContentLengthChangeOnce()
    {
        var directory = Path.Combine(Path.GetTempPath(), "hexvoice-config-tracker-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "applications.json");
        try
        {
            File.WriteAllText(path, "{}");
            var tracker = new ConfigFileChangeTracker(path);
            Assert.False(tracker.HasChanged());

            File.WriteAllText(path, "{\"changed\":true}");
            Assert.True(tracker.HasChanged());
            Assert.False(tracker.HasChanged());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void HasChanged_DetectsFileRecreationAndMissingFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), "hexvoice-config-tracker-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "applications.json");
        try
        {
            var missing = new ConfigFileChangeTracker(path);
            Assert.False(missing.HasChanged());

            File.WriteAllText(path, "abc");
            Assert.True(missing.HasChanged());
            Assert.False(missing.HasChanged());

            File.Delete(path);
            Assert.False(missing.HasChanged());
            File.WriteAllText(path, "xyz");
            Assert.True(missing.HasChanged());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
