using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class VersionUtilTests
{
    [Theory]
    [InlineData("v0.6.1", 0, 6, 1, 0)]
    [InlineData("V0.6.1", 0, 6, 1, 0)]
    [InlineData("V1.0.0", 1, 0, 0, 0)]
    [InlineData("1.0.0", 1, 0, 0, 0)]
    [InlineData("v0.6.0", 0, 6, 0, 0)]
    [InlineData("0.6.1", 0, 6, 1, 0)]
    [InlineData("v0.6.1.2", 0, 6, 1, 2)]
    [InlineData("v0.7", 0, 7, 0, 0)]
    [InlineData("0.7", 0, 7, 0, 0)]
    [InlineData("v1.2", 1, 2, 0, 0)]
    [InlineData("  v0.6.1  ", 0, 6, 1, 0)]
    [InlineData("v10.20.30", 10, 20, 30, 0)]
    public void TryParseTag_ParsesAndNormalizesValidTags(string tag, int major, int minor, int build, int revision)
    {
        var parsed = VersionUtil.TryParseTag(tag, out var version);
        Assert.True(parsed);
        Assert.Equal(new Version(major, minor, build, revision), version);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("v")]
    [InlineData("V")]
    [InlineData("latest")]
    [InlineData("v0.6.1-beta")]
    [InlineData("v0.6.1.2.3")]
    [InlineData("v1")]
    [InlineData("1")]
    [InlineData("vv0.6.1")]
    [InlineData("version 0.6.1")]
    [InlineData("0.6.x")]
    [InlineData("v-0.6.1")]
    [InlineData("v0.-6.1")]
    [InlineData("v0.6.1.")]
    [InlineData("v+0.6.1")]
    public void TryParseTag_RejectsInvalidTags(string? tag)
    {
        var parsed = VersionUtil.TryParseTag(tag, out var version);
        Assert.False(parsed);
        Assert.Equal(new Version(0, 0, 0, 0), version);
    }

    [Fact]
    public void Normalize_FillsMissingVersionComponentsWithZero()
    {
        Assert.Equal(new Version(1, 2, 0, 0), VersionUtil.Normalize(new Version(1, 2)));
        Assert.Equal(new Version(1, 2, 3, 0), VersionUtil.Normalize(new Version(1, 2, 3)));
        Assert.Equal(new Version(0, 6, 0, 0), VersionUtil.Normalize(new Version(0, 6)));
        Assert.Equal(new Version(1, 2, 3, 4), VersionUtil.Normalize(new Version(1, 2, 3, 4)));
        Assert.Equal(new Version(0, 0, 0, 0), VersionUtil.Normalize(new Version(0, 0)));
    }

    [Theory]
    [InlineData("v0.6.1", "0.6.0", true)]
    [InlineData("v0.6.0", "0.6.0", false)]
    [InlineData("v0.5.9", "0.6.0", false)]
    [InlineData("v1.0.0", "0.6.0", true)]
    [InlineData("v0.7", "0.6.0", true)]
    [InlineData("V0.6.1", "0.6.0", true)]
    [InlineData("v0.6.0.1", "0.6.0", true)]
    [InlineData("v0.6.0", "0.6", false)]
    [InlineData("v0.6.1", "0.6", true)]
    [InlineData("v0.6.0", "0.5.9", true)]
    [InlineData("v0.5.9", "0.5.9", false)]
    [InlineData("v0.6.0.0", "0.6.0.0", false)]
    [InlineData("0.6.1", "0.6.0.0", true)]
    [InlineData("v2.0", "1.9.9", true)]
    [InlineData("v0.6.0", "0.7.0", false)]
    [InlineData("v0.6.0", "0.6.1", false)]
    public void IsNewer_ComparesNormalizedVersions(string tag, string current, bool expected)
    {
        Assert.Equal(expected, VersionUtil.IsNewer(tag, Version.Parse(current)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("latest")]
    [InlineData("v0.6.1-beta")]
    public void IsNewer_InvalidTag_ReturnsFalse(string? tag)
    {
        Assert.False(VersionUtil.IsNewer(tag, new Version(0, 6, 0)));
    }

    [Fact]
    public void TryGetFileVersion_ReadsTheAppAssemblyVersion()
    {
        var assemblyPath = typeof(UpdateService).Assembly.Location;
        Assert.True(File.Exists(assemblyPath));
        Assert.True(UpdateService.TryGetFileVersion(assemblyPath, out var version));
        Assert.Equal(VersionUtil.Normalize(AppInfo.Version), version);
        Assert.False(UpdateService.TryGetFileVersion(
            Path.Combine(Path.GetTempPath(), "hexvoice-missing-" + Guid.NewGuid().ToString("N") + ".exe"),
            out _));
    }

    [Fact]
    public void EnsureDownloadedVersionMatches_AcceptsCurrentAndRejectsDifferentVersion()
    {
        var assemblyPath = typeof(UpdateService).Assembly.Location;
        UpdateService.EnsureDownloadedVersionMatches(assemblyPath, AppInfo.Version);
        Assert.Throws<InvalidDataException>(() => UpdateService.EnsureDownloadedVersionMatches(assemblyPath, new Version(9, 9, 9, 9)));
    }
}
