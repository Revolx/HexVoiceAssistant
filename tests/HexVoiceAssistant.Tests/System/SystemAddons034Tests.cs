using System.Text.Json;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>0.34 add-ons: Windows-style Storage rows + drive-root opening, Basic/Detailed view settings, TTL caches.</summary>
public class SystemAddons034Tests
{
    private const long GiB = 1024L * 1024 * 1024;

    private static DriveSnapshot Drive(string name, string label, bool system = false, long freeGiB = 40, long totalGiB = 100) =>
        new(name, label, "SSD", system, true, freeGiB * GiB, totalGiB * GiB);

    // ----- Storage: natural names, fixed drive roots, opening with an injected launcher -----

    [Theory]
    [InlineData("C:", "Windows", "Windows (C:)")]
    [InlineData("D:", "", "Local Disk (D:)")]
    [InlineData("E:", "   ", "Local Disk (E:)")]
    [InlineData("F:", "New Volume", "New Volume (F:)")]
    [InlineData("c:", "Data", "Data (C:)")]
    public void DisplayName_IsWindowsStorageStyle(string name, string label, string expected)
    {
        Assert.Equal(expected, SystemStorageActions.DisplayName(Drive(name, label)));
    }

    [Fact]
    public void DisplayName_TruncatesVeryLongLabelsButKeepsLetter()
    {
        var label = new string('x', 60);
        var name = SystemStorageActions.DisplayName(Drive("T:", label));
        Assert.EndsWith(" (T:)", name);
        Assert.Contains("…", name);
        Assert.True(name.Length < 36);
    }

    [Theory]
    [InlineData("C:", true, "C:\\")]
    [InlineData("c:", true, "C:\\")]
    [InlineData("D:", true, "D:\\")]
    [InlineData("C:\\", true, "C:\\")]
    [InlineData("C:\\Windows", false, "")]
    [InlineData("C:\\Users\\x", false, "")]
    [InlineData("C:foo", false, "")]
    [InlineData("CC:", false, "")]
    [InlineData("1:", false, "")]
    [InlineData("C", false, "")]
    [InlineData("", false, "")]
    public void TryGetRoot_AcceptsOnlyAFixedDriveLetterRoot(string name, bool ok, string expected)
    {
        var drive = new DriveSnapshot(name, "x", "SSD", false, true, 1, 2);
        Assert.Equal(ok, SystemStorageActions.TryGetRoot(drive, out var root));
        Assert.Equal(expected, root);
    }

    [Fact]
    public void UsedOfText_And_Percent_DescribeTheDrive()
    {
        var drive = Drive("C:", "Windows", true, 45, 500);
        Assert.Equal("455 GB used of 500 GB", SystemStorageActions.UsedOfText(drive));
        Assert.Equal(91, SystemStorageActions.UsedPercent(drive));
        Assert.Equal("Not ready", SystemStorageActions.UsedOfText(drive with { Ready = false }));
        Assert.Equal(0, SystemStorageActions.UsedPercent(drive with { TotalBytes = 0 }));
    }

    [Fact]
    public void OpenDrive_DryRun_LogsTheFixedRootAndNeverCallsTheLauncher()
    {
        var calls = new List<string>();
        var result = SystemStorageActions.OpenDrive(Drive("C:", "Windows"), root => { calls.Add(root); return true; }, dryRun: true);
        Assert.True(result.Success);
        Assert.True(result.DryRun);
        Assert.Equal("C:\\", result.Root);
        Assert.Equal("OPEN_DRIVE_DRY_RUN path=C:\\", result.LogLine);
        Assert.Empty(calls);
    }

    [Fact]
    public void OpenDrive_RealPath_PassesOnlyTheRootToTheInjectedLauncher()
    {
        var calls = new List<string>();
        var result = SystemStorageActions.OpenDrive(Drive("F:", "Data"), root => { calls.Add(root); return true; });
        Assert.True(result.Success);
        Assert.False(result.DryRun);
        Assert.Equal(new[] { "F:\\" }, calls);
        Assert.Equal("OPEN_DRIVE path=F:\\", result.LogLine);
    }

    [Fact]
    public void OpenDrive_LauncherFailureAndException_AreReportedWithoutThrowing()
    {
        var fail = SystemStorageActions.OpenDrive(Drive("D:", "Data"), _ => false);
        Assert.False(fail.Success);
        Assert.Equal("launch_failed", fail.Error);
        Assert.Equal("OPEN_DRIVE_FAILED path=D:\\ error=launch_failed", fail.LogLine);
        var boom = SystemStorageActions.OpenDrive(Drive("D:", "Data"), _ => throw new InvalidOperationException("nope"));
        Assert.False(boom.Success);
        Assert.Equal("InvalidOperationException", boom.Error);
        Assert.StartsWith("OPEN_DRIVE_FAILED path=D:\\ error=", boom.LogLine);
    }

    [Fact]
    public void OpenDrive_RejectsAnInvalidDriveNameBeforeAnyLaunch()
    {
        var called = false;
        var result = SystemStorageActions.OpenDrive(new DriveSnapshot("C:\\Windows", "x", "SSD", false, true, 1, 2), _ => { called = true; return true; });
        Assert.False(result.Success);
        Assert.Equal("invalid_root", result.Error);
        Assert.False(called);
        Assert.Equal("OPEN_DRIVE_FAILED path=<invalid>", result.LogLine);
    }

    [Fact]
    public void OpenAccessibleName_IsTheDriveLetterForm()
    {
        Assert.Equal("Open C: in File Explorer", SystemStorageActions.OpenAccessibleName(Drive("C:", "Windows")));
        Assert.Equal("Open D: in File Explorer", SystemStorageActions.OpenAccessibleName(Drive("d:", "")));
    }

    // ----- TTL cache (about/GPU-registry facts, snapshot reuse) and forced refresh -----

    [Fact]
    public void TimedCache_HitsWithinTtl_MissesAfterExpiry_AndForceBypasses()
    {
        long now = 1000;
        var cache = new TimedCache<object>(60000, () => now);
        var calls = 0;
        object Make() { calls++; return new object(); }
        var first = cache.Get(Make);
        Assert.Equal(1, calls);
        Assert.Equal(1, cache.Misses);
        Assert.True(cache.HasValue);
        now = 20000;
        Assert.Same(first, cache.Get(Make));
        Assert.Equal(1, calls);
        Assert.Equal(1, cache.Hits);
        now = 61000; // exactly the TTL is expired (stamp 1000 + 60000)
        var second = cache.Get(Make);
        Assert.NotSame(first, second);
        Assert.Equal(2, calls);
        var forced = cache.Get(Make, force: true);
        Assert.NotSame(second, forced);
        Assert.Equal(3, calls);
        cache.Invalidate();
        Assert.False(cache.HasValue);
        var third = cache.Get(Make);
        Assert.NotSame(forced, third);
        Assert.Equal(4, calls);
    }

    [Fact]
    public void TimedCache_InvalidateTwiceAndReuseAfterwards()
    {
        long now = 5;
        var cache = new TimedCache<string>(100, () => now);
        var calls = 0;
        string Make() { calls++; return "v" + calls; }
        Assert.Equal("v1", cache.Get(Make));
        cache.Invalidate(); cache.Invalidate();
        Assert.Equal("v2", cache.Get(Make));
        now = 105;
        Assert.Equal("v3", cache.Get(Make));
    }

    [Fact]
    public void Provider_Ttls_AreInTheAgreedRanges()
    {
        Assert.InRange(SystemPageProvider.AboutCacheMilliseconds, 30000, 60000);
        Assert.InRange(SystemPageProvider.GpuRegistryCacheMilliseconds, 30000, 60000);
        Assert.InRange(SystemPageProvider.SnapshotReuseMilliseconds, 500, 5000);
    }

    [Fact]
    public void Provider_Snapshot_IsReusedWhileFresh_ForcedAndInvalidatedOtherwise()
    {
        var first = SystemPageProvider.Capture(forceAll: true);
        Assert.Same(first, SystemPageProvider.LastSnapshot);
        Assert.Same(first, SystemPageProvider.GetOrCaptureSnapshot(60000)); // cached: no new capture
        var fresh = SystemPageProvider.GetOrCaptureSnapshot(-1); // maxAge < 0 forces a capture
        Assert.NotSame(first, fresh);
        Assert.Same(fresh, SystemPageProvider.LastSnapshot);
        SystemPageProvider.InvalidateCaches();
        Assert.Null(SystemPageProvider.LastSnapshot);
        var again = SystemPageProvider.GetOrCaptureSnapshot(60000);
        Assert.Same(again, SystemPageProvider.LastSnapshot);
    }

    // ----- Basic / Detailed System view persistence (backward compatible settings) -----

    [Fact]
    public void SystemViewSettings_NormalizesMissingOrUnknownToDetailed()
    {
        Assert.Equal("Detailed", SystemViewSettings.Normalize(null));
        Assert.Equal("Detailed", SystemViewSettings.Normalize(""));
        Assert.Equal("Detailed", SystemViewSettings.Normalize("Detailed"));
        Assert.Equal("Detailed", SystemViewSettings.Normalize("garbage"));
        Assert.Equal("Basic", SystemViewSettings.Normalize("Basic"));
        Assert.Equal("Basic", SystemViewSettings.Normalize("basic"));
        Assert.Equal("Basic", SystemViewSettings.Normalize("  BASIC  "));
        Assert.True(SystemViewSettings.IsBasic("basic"));
        Assert.False(SystemViewSettings.IsBasic(null));
    }

    [Fact]
    public void AppSettings_SystemViewMode_DefaultsToDetailed_AndRoundTripsThroughJson()
    {
        Assert.Equal("Detailed", new AppSettings().SystemViewMode);
        // Pre-0.34 settings JSON has no SystemViewMode property: it must load as Detailed.
        var legacy = JsonSerializer.Deserialize<AppSettings>("{}");
        Assert.NotNull(legacy);
        Assert.Equal("Detailed", SystemViewSettings.Normalize(legacy!.SystemViewMode));
        var saved = JsonSerializer.Serialize(new AppSettings { SystemViewMode = SystemViewSettings.Basic });
        Assert.Contains("\"SystemViewMode\":\"Basic\"", saved);
        var loaded = JsonSerializer.Deserialize<AppSettings>(saved);
        Assert.Equal("Basic", SystemViewSettings.Normalize(loaded!.SystemViewMode));
        Assert.Equal("Basic", SystemViewSettings.Normalize(JsonSerializer.Deserialize<AppSettings>("{\"SystemViewMode\":\"basic\"}")!.SystemViewMode));
    }
}
