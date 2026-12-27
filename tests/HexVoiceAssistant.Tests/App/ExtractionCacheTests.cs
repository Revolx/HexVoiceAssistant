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
    public void MaxCacheAge_IsOneHour()
    {
        // 0.57 no longer creates runtime extraction caches; legacy ones are reclaimed promptly (was one day).
        Assert.Equal(TimeSpan.FromHours(1), ExtractionCache.MaxCacheAge);
    }

    [Fact]
    public void FindCurrentExtractionDirectory_RecognizesThisAppsCache()
    {
        var cacheDir = MakeCache("HexVoiceAssistant", "abc123", DateTime.UtcNow);

        // AppContext.BaseDirectory-based lookup: the current cache is the directory the app runs from.
        Assert.Equal(cacheDir, ExtractionCache.FindCurrentExtractionDirectory(cacheDir, _root, "HexVoiceAssistant"));
        Assert.Equal(cacheDir, ExtractionCache.FindCurrentExtractionDirectory(cacheDir + Path.DirectorySeparatorChar, _root, "HexVoiceAssistant"));
    }

    [Fact]
    public void FindCurrentExtractionDirectory_RejectsPathsOutsideTheAppCache()
    {
        var otherApp = MakeCache("OtherApp", "abc123", DateTime.UtcNow);
        var siblingPrefix = Path.Combine(_root, ".net", "HexVoiceAssistant2", "abc123");
        Directory.CreateDirectory(siblingPrefix);
        var normalBuild = Path.Combine(_root, "bin", "HexVoiceAssistant.dll");

        Assert.Null(ExtractionCache.FindCurrentExtractionDirectory(otherApp, _root, "HexVoiceAssistant"));
        Assert.Null(ExtractionCache.FindCurrentExtractionDirectory(siblingPrefix, _root, "HexVoiceAssistant"));
        Assert.Null(ExtractionCache.FindCurrentExtractionDirectory(normalBuild, _root, "HexVoiceAssistant"));
        Assert.Null(ExtractionCache.FindCurrentExtractionDirectory(null, _root, "HexVoiceAssistant"));
        Assert.Null(ExtractionCache.FindCurrentExtractionDirectory(string.Empty, _root, "HexVoiceAssistant"));
    }

    [Fact]
    public void TryGetCurrentExtractionDirectory_ReturnsNullWhenNotRunningFromALegacyCache()
    {
        // The test runner runs from bin/, not from %TEMP%\.net\HexVoiceAssistant, so a 0.57-style process has no
        // current extraction cache to protect — and old legacy caches under the temp root are still cleaned.
        var oldCache = MakeCache("HexVoiceAssistant", "old", DateTime.UtcNow.AddHours(-2));

        Assert.Null(ExtractionCache.FindCurrentExtractionDirectory(AppContext.BaseDirectory, _root, "HexVoiceAssistant"));
        Assert.Null(ExtractionCache.TryGetCurrentExtractionDirectory(_root, "HexVoiceAssistant"));
        Assert.Equal(1, ExtractionCache.CleanupOldCaches(_root, null, DateTime.UtcNow, ExtractionCache.MaxCacheAge));
        Assert.False(Directory.Exists(oldCache));
    }

    [Fact]
    public void CleanupOldCaches_RemovesOldCachesButKeepsCurrentRecentAndOtherApps()
    {
        var now = DateTime.UtcNow;
        var oldCache = MakeCache("HexVoiceAssistant", "old", now.AddHours(-2));
        var currentCache = MakeCache("HexVoiceAssistant", "current", now.AddHours(-2));
        var recentCache = MakeCache("HexVoiceAssistant", "recent", now.AddMinutes(-30));
        var otherAppCache = MakeCache("OtherApp", "old", now.AddHours(-2));

        var removed = ExtractionCache.CleanupOldCaches(_root, currentCache, now, ExtractionCache.MaxCacheAge);

        Assert.Equal(1, removed);
        Assert.False(Directory.Exists(oldCache));
        Assert.True(Directory.Exists(currentCache));
        Assert.True(Directory.Exists(recentCache));
        Assert.True(Directory.Exists(otherAppCache));
    }

    [Fact]
    public void CleanupOldCaches_WithoutKnownCurrentCache_StillRemovesOldLegacyCaches()
    {
        var now = DateTime.UtcNow;
        var recentCache = MakeCache("HexVoiceAssistant", "recent", now.AddMinutes(-30));
        var elsewhere = Path.Combine(_root, "elsewhere", "install");
        Directory.CreateDirectory(elsewhere);

        foreach (var unknownCurrent in new[] { null, string.Empty, elsewhere })
        {
            var oldCache = MakeCache("HexVoiceAssistant", "old-" + Guid.NewGuid().ToString("N"), now.AddHours(-2));
            var removed = ExtractionCache.CleanupOldCaches(_root, unknownCurrent, now, ExtractionCache.MaxCacheAge);
            Assert.Equal(1, removed);
            Assert.False(Directory.Exists(oldCache));
        }

        // An unknown "current" directory outside the cache root is never treated as a cache and never deleted.
        Assert.True(Directory.Exists(elsewhere));
        Assert.True(Directory.Exists(recentCache));
    }

    [Fact]
    public void CleanupOldCaches_SkipsLockedOldCaches_AndStillRemovesOtherOldCaches()
    {
        var now = DateTime.UtcNow;
        var lockedCache = MakeCache("HexVoiceAssistant", "locked", now.AddHours(-2));
        var otherCache = MakeCache("HexVoiceAssistant", "other", now.AddHours(-2));
        var lockedFile = Path.Combine(lockedCache, "marker.txt");

        using (var hold = new FileStream(lockedFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var removed = ExtractionCache.CleanupOldCaches(_root, null, now, ExtractionCache.MaxCacheAge);

            Assert.Equal(1, removed);
            Assert.False(Directory.Exists(otherCache));
            Assert.True(Directory.Exists(lockedCache));
        }

        // Once the lock is gone the next launch can reclaim it.
        var later = ExtractionCache.CleanupOldCaches(_root, null, now.AddMinutes(1), ExtractionCache.MaxCacheAge);
        Assert.Equal(1, later);
        Assert.False(Directory.Exists(lockedCache));
    }

    [Fact]
    public void CleanupOldCaches_DoesNothingWhenTheCacheRootIsMissing()
    {
        var missing = Path.Combine(_root, "no-such-temp");

        Assert.Equal(0, ExtractionCache.CleanupOldCaches(missing, null, DateTime.UtcNow, ExtractionCache.MaxCacheAge));
        Assert.Equal(0, ExtractionCache.CleanupOldCaches(_root, null, DateTime.UtcNow.AddHours(-2), TimeSpan.FromHours(4)));
    }
}
