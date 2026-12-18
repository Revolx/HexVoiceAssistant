namespace HexVoiceAssistant;

/// <summary>
/// The single-file publish extracts the app runtime under %TEMP%\.net\HexVoiceAssistant.
/// The .NET host keeps caches for old builds, so remove caches that are no longer the
/// running build and are old enough that no other instance should still be using them.
/// </summary>
internal static class ExtractionCache
{
    internal static readonly TimeSpan MaxCacheAge = TimeSpan.FromDays(1);

    public static void CleanupCurrentUserCaches()
    {
        try
        {
            var tempRoot = Path.GetTempPath();
            var appName = typeof(ExtractionCache).Assembly.GetName().Name ?? "HexVoiceAssistant";
            var current = TryGetCurrentExtractionDirectory(tempRoot, appName);
            if (current is null) return;

            var removed = CleanupOldCaches(tempRoot, current, DateTime.UtcNow, MaxCacheAge, appName);
            if (removed > 0) AppLog.Info("EXTRACTION_CACHE_CLEANED: " + removed);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            AppLog.Warn("EXTRACTION_CACHE_CLEANUP_FAILED: " + ex.Message);
        }
    }

    internal static string? TryGetCurrentExtractionDirectory(string tempRoot, string appName)
    {
        var location = typeof(ExtractionCache).Assembly.Location;
        return FindCurrentExtractionDirectory(location, tempRoot, appName);
    }

    internal static string? FindCurrentExtractionDirectory(string? assemblyLocation, string tempRoot, string appName)
    {
        if (string.IsNullOrWhiteSpace(assemblyLocation) || string.IsNullOrWhiteSpace(tempRoot) || string.IsNullOrWhiteSpace(appName)) return null;
        try
        {
            var root = CacheRoot(tempRoot, appName);
            var directory = Path.GetDirectoryName(Path.GetFullPath(assemblyLocation));
            if (string.IsNullOrWhiteSpace(directory)) return null;
            var normalized = Normalize(directory);
            return normalized.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? normalized : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    internal static int CleanupOldCaches(string tempRoot, string? currentDirectory, DateTime utcNow, TimeSpan maxAge, string appName = "HexVoiceAssistant")
    {
        if (string.IsNullOrWhiteSpace(tempRoot) || string.IsNullOrWhiteSpace(currentDirectory) || string.IsNullOrWhiteSpace(appName)) return 0;

        var removed = 0;
        try
        {
            var root = CacheRoot(tempRoot, appName);
            var current = Normalize(currentDirectory);
            if (!current.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return 0;
            if (!Directory.Exists(root)) return 0;

            var cutoff = utcNow - maxAge;
            foreach (var directory in Directory.EnumerateDirectories(root))
            {
                try
                {
                    if (string.Equals(Normalize(directory), current, StringComparison.OrdinalIgnoreCase)) continue;
                    if (Directory.GetLastWriteTimeUtc(directory) > cutoff) continue;
                    Directory.Delete(directory, recursive: true);
                    removed++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // A cache still in use by another process is left for the next launch.
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
        }

        return removed;
    }

    private static string CacheRoot(string tempRoot, string appName)
    {
        var root = Path.GetFullPath(Path.Combine(tempRoot, ".net", appName));
        return Normalize(root);
    }

    private static string Normalize(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
}
