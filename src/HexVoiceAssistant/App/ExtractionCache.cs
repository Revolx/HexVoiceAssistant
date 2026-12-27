namespace HexVoiceAssistant;

/// <summary>
/// Earlier single-file publishes (0.56 and before, IncludeAllContentForSelfExtract=true) extracted the whole app
/// runtime under %TEMP%\.net\HexVoiceAssistant on every build/launch — around 250 MB each — and the .NET host kept
/// caches for older builds. 0.57 no longer extracts the runtime to %TEMP%, but legacy caches (possibly several from
/// the same day) can remain. Remove caches that are not the running build and are older than <see cref="MaxCacheAge"/>.
/// A cache still in use by another process is locked and skipped; the current cache, if this process happens to run
/// from one, is never touched.
/// </summary>
internal static class ExtractionCache
{
    /// <summary>Age after which an unused legacy extraction cache is removed (0.57: one hour; was one day).</summary>
    internal static readonly TimeSpan MaxCacheAge = TimeSpan.FromHours(1);

    public static void CleanupCurrentUserCaches()
    {
        try
        {
            var tempRoot = Path.GetTempPath();
            var appName = typeof(ExtractionCache).Assembly.GetName().Name ?? "HexVoiceAssistant";
            // 0.57 normally has no current extraction cache (the app runs from its install folder): null means
            // "nothing to protect" and old legacy caches are still cleaned.
            var current = TryGetCurrentExtractionDirectory(tempRoot, appName);
            var removed = CleanupOldCaches(tempRoot, current, DateTime.UtcNow, MaxCacheAge, appName);
            if (removed > 0) AppLog.Info("EXTRACTION_CACHE_CLEANED: " + removed);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            AppLog.Warn("EXTRACTION_CACHE_CLEANUP_FAILED: " + ex.Message);
        }
    }

    /// <summary>
    /// The legacy extraction directory this process is running from, if any. Uses <see cref="AppContext.BaseDirectory"/>
    /// instead of <c>Assembly.Location</c>: in a single-file app Assembly.Location is empty (and raises IL3000 under
    /// TreatWarningsAsErrors). A 0.57 process runs from its install folder, which is not under a cache root, so null
    /// simply means there is no current extraction cache to protect.
    /// </summary>
    internal static string? TryGetCurrentExtractionDirectory(string tempRoot, string appName) =>
        FindCurrentExtractionDirectory(AppContext.BaseDirectory, tempRoot, appName);

    internal static string? FindCurrentExtractionDirectory(string? baseDirectory, string tempRoot, string appName)
    {
        if (string.IsNullOrWhiteSpace(baseDirectory) || string.IsNullOrWhiteSpace(tempRoot) || string.IsNullOrWhiteSpace(appName)) return null;
        try
        {
            var root = CacheRoot(tempRoot, appName);
            var normalized = Normalize(baseDirectory);
            return normalized.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? normalized : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Removes extraction caches under &lt;tempRoot&gt;\.net\&lt;appName&gt; older than <paramref name="maxAge"/>.
    /// When <paramref name="currentDirectory"/> is a cache directory it is kept; when it is null or outside the cache
    /// root the current cache is treated as unknown and old legacy caches are still removed. Locked/in-use caches are
    /// skipped for the next launch (never thrown). Other apps' caches are untouched.
    /// </summary>
    internal static int CleanupOldCaches(string tempRoot, string? currentDirectory, DateTime utcNow, TimeSpan maxAge, string appName = "HexVoiceAssistant")
    {
        if (string.IsNullOrWhiteSpace(tempRoot) || string.IsNullOrWhiteSpace(appName)) return 0;

        var removed = 0;
        try
        {
            var root = CacheRoot(tempRoot, appName);
            string? current = null;
            if (!string.IsNullOrWhiteSpace(currentDirectory))
            {
                try
                {
                    var normalized = Normalize(currentDirectory);
                    if (normalized.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) current = normalized;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    // An unparseable current path is treated as unknown; old caches are still cleaned.
                }
            }
            if (!Directory.Exists(root)) return 0;

            var cutoff = utcNow - maxAge;
            foreach (var directory in Directory.EnumerateDirectories(root))
            {
                try
                {
                    if (current is not null && string.Equals(Normalize(directory), current, StringComparison.OrdinalIgnoreCase)) continue;
                    if (Directory.GetLastWriteTimeUtc(directory) > cutoff) continue;
                    Directory.Delete(directory, recursive: true);
                    removed++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // A cache still in use by another process is locked; leave it for the next launch.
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
