using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class ExtractionCacheTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "hex-extraction-test-" + Guid.NewGuid().ToString("N"));

    public ExtractionCacheTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); } catch { }
    }

    private string MakeCache(string appName, string name, DateTime lastWriteUtc)
    {
        var path = Path.Combine(_root, ".net", appName, name);
        Directory.CreateDirectory(path);
        File.WriteAllText(Path.Combine(path, "marker.txt"), "cache");
        Directory.SetLastWriteTimeUtc(path, lastWriteUtc);
        return path;
    }

    [Fact]
    public void FindCurrentExtractionDirectory_RecognizesThisAppsCache()
    {
        var cacheDir = MakeCache("HexVoiceAssistant", "abc123", DateTime.UtcNow);
        var location = Path.Combine(cacheDir, "HexVoiceAssistant.dll");

        Assert.Equal(cacheDir, ExtractionCache.FindCurrentExtractionDirectory(location, _root, "HexVoiceAssistant"));
    }

    [Fact]
    public void FindCurrentExtractionDirectory_RejectsPathsOutsideTheAppCache()
    {
        var otherApp = MakeCache("OtherApp", "abc123", DateTime.UtcNow);
        var otherLocation = Path.Combine(otherApp, "OtherApp.dll");
        var normalBuild = Path.Combine(_root, "bin", "HexVoiceAssistant.dll");

        Assert.Null(ExtractionCache.FindCurrentExtractionDirectory(otherLocation, _root, "HexVoiceAssistant"));
        Assert.Null(ExtractionCache.FindCurrentExtractionDirectory(normalBuild, _root, "HexVoiceAssistant"));
        Assert.Null(ExtractionCache.FindCurrentExtractionDirectory(null, _root, "HexVoiceAssistant"));
        Assert.Null(ExtractionCache.FindCurrentExtractionDirectory(string.Empty, _root, "HexVoiceAssistant"));
    }

    [Fact]
    public void CleanupOldCaches_RemovesOldCachesButKeepsCurrentRecentAndOtherApps()
    {
        var now = DateTime.UtcNow;
        var oldCache = MakeCache("HexVoiceAssistant", "old", now.AddDays(-2));
        var currentCache = MakeCache("HexVoiceAssistant", "current", now.AddDays(-2));
        var recentCache = MakeCache("HexVoiceAssistant", "recent", now.AddMinutes(-30));
        var otherAppCache = MakeCache("OtherApp", "old", now.AddDays(-2));

        var removed = ExtractionCache.CleanupOldCaches(_root, currentCache, now, TimeSpan.FromDays(1));

        Assert.Equal(1, removed);
        Assert.False(Directory.Exists(oldCache));
        Assert.True(Directory.Exists(currentCache));
        Assert.True(Directory.Exists(recentCache));
        Assert.True(Directory.Exists(otherAppCache));
    }

    [Fact]
    public void CleanupOldCaches_DoesNothingWhenCurrentCacheIsUnknown()
    {
        var now = DateTime.UtcNow;
        var oldCache = MakeCache("HexVoiceAssistant", "old", now.AddDays(-2));

        Assert.Equal(0, ExtractionCache.CleanupOldCaches(_root, null, now, TimeSpan.FromDays(1)));
        Assert.Equal(0, ExtractionCache.CleanupOldCaches(_root, Path.Combine(_root, "elsewhere"), now, TimeSpan.FromDays(1)));
        Assert.True(Directory.Exists(oldCache));
    }
}
