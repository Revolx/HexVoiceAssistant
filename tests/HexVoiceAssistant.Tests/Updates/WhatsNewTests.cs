using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

[Collection(SettingsStoreCollection.Name)]
public class WhatsNewTests
{
    [Fact]
    public void EmbeddedChangelog_CoversRecentReleasesNewestFirst()
    {
        var entries = WhatsNew.Load();
        var versions = entries.Select(entry => entry.VersionText).ToArray();
        Assert.Contains("0.58.0", versions);
        Assert.Contains("0.57.1", versions);
        Assert.Contains("0.57.0", versions);
        Assert.Contains("0.56.0", versions);
        Assert.Contains("0.55.0", versions);
        Assert.Contains("0.54.0", versions);
        Assert.Contains("0.53.0", versions);
        Assert.Contains("0.52.0", versions);
        Assert.Contains("0.28.0", versions);
        Assert.Contains("0.27.0", versions);
        Assert.Contains("0.26.0", versions);
        Assert.Contains("0.25.0", versions);
        Assert.Contains("0.24.1", versions);
        Assert.Contains("0.24.0", versions);
        Assert.Contains("0.23.1", versions);
        Assert.Contains("0.22.1", versions);
        Assert.Contains("0.22.0", versions);
        Assert.Contains("0.21.2", versions);
        Assert.Contains("0.21.1", versions);
        Assert.Contains("0.21.0", versions);
        Assert.Contains("0.20.0", versions);
        Assert.Contains("0.19.1", versions);
        Assert.Contains("0.19.0", versions);
        Assert.Contains("0.18.0", versions);
        Assert.Contains("0.17.0", versions);
        Assert.Contains("0.16.0", versions);
        Assert.Contains("0.15.0", versions);
        Assert.Equal(versions.OrderByDescending(text => Version.Parse(text)), versions);
        Assert.All(entries, entry => Assert.True(entry.Changes.Count >= 2));
    }

    [Fact]
    public void ForUpdate_ShowsCurrentAndSkippedVersionsButNotTheOneYouCameFrom()
    {
        var current = new Version(0, 58, 0, 0);
        var from0571 = WhatsNew.ForUpdate(current, new Version(0, 57, 1, 0));
        Assert.Equal(new[] { "0.58.0" }, from0571.Select(entry => entry.VersionText));
        var from0570 = WhatsNew.ForUpdate(current, new Version(0, 57, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1" }, from0570.Select(entry => entry.VersionText));
        var from0560 = WhatsNew.ForUpdate(current, new Version(0, 56, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0" }, from0560.Select(entry => entry.VersionText));
        var from0550 = WhatsNew.ForUpdate(current, new Version(0, 55, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0" }, from0550.Select(entry => entry.VersionText));
        var from0540 = WhatsNew.ForUpdate(current, new Version(0, 54, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0" }, from0540.Select(entry => entry.VersionText));
        var from0530 = WhatsNew.ForUpdate(current, new Version(0, 53, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0" }, from0530.Select(entry => entry.VersionText));
        var from0520 = WhatsNew.ForUpdate(current, new Version(0, 52, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0" }, from0520.Select(entry => entry.VersionText));
        var from0510 = WhatsNew.ForUpdate(current, new Version(0, 51, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0" }, from0510.Select(entry => entry.VersionText));
        var from0500 = WhatsNew.ForUpdate(current, new Version(0, 50, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0" }, from0500.Select(entry => entry.VersionText));
        var from0490 = WhatsNew.ForUpdate(current, new Version(0, 49, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0" }, from0490.Select(entry => entry.VersionText));
        var from0480 = WhatsNew.ForUpdate(current, new Version(0, 48, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0" }, from0480.Select(entry => entry.VersionText));
        var from0470 = WhatsNew.ForUpdate(current, new Version(0, 47, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0", "0.48.0" }, from0470.Select(entry => entry.VersionText));
        var from0370 = WhatsNew.ForUpdate(current, new Version(0, 37, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0", "0.48.0", "0.47.0", "0.46.0", "0.45.0", "0.44.0", "0.43.0", "0.42.0", "0.41.0", "0.40.0", "0.39.0", "0.38.0" }, from0370.Select(entry => entry.VersionText));
        var from0360 = WhatsNew.ForUpdate(current, new Version(0, 36, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0", "0.48.0", "0.47.0", "0.46.0", "0.45.0", "0.44.0", "0.43.0", "0.42.0", "0.41.0", "0.40.0", "0.39.0", "0.38.0", "0.37.0" }, from0360.Select(entry => entry.VersionText));
        var from0350 = WhatsNew.ForUpdate(current, new Version(0, 35, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0", "0.48.0", "0.47.0", "0.46.0", "0.45.0", "0.44.0", "0.43.0", "0.42.0", "0.41.0", "0.40.0", "0.39.0", "0.38.0", "0.37.0", "0.36.0" }, from0350.Select(entry => entry.VersionText));
        var from0340 = WhatsNew.ForUpdate(current, new Version(0, 34, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0", "0.48.0", "0.47.0", "0.46.0", "0.45.0", "0.44.0", "0.43.0", "0.42.0", "0.41.0", "0.40.0", "0.39.0", "0.38.0", "0.37.0", "0.36.0", "0.35.0" }, from0340.Select(entry => entry.VersionText));
        var from015 = WhatsNew.ForUpdate(current, new Version(0, 15, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0", "0.48.0", "0.47.0", "0.46.0", "0.45.0", "0.44.0", "0.43.0", "0.42.0", "0.41.0", "0.40.0", "0.39.0", "0.38.0", "0.37.0", "0.36.0", "0.35.0", "0.34.0", "0.33.0", "0.32.0", "0.31.0", "0.30.0", "0.29.0", "0.28.0", "0.27.0", "0.26.0", "0.25.0", "0.24.1", "0.24.0", "0.23.1", "0.23.0", "0.22.1", "0.22.0", "0.21.2", "0.21.1", "0.21.0", "0.20.0", "0.19.1", "0.19.0", "0.18.0", "0.17.0", "0.16.0" }, from015.Select(entry => entry.VersionText));
        var from0330 = WhatsNew.ForUpdate(current, new Version(0, 33, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0", "0.48.0", "0.47.0", "0.46.0", "0.45.0", "0.44.0", "0.43.0", "0.42.0", "0.41.0", "0.40.0", "0.39.0", "0.38.0", "0.37.0", "0.36.0", "0.35.0", "0.34.0" }, from0330.Select(entry => entry.VersionText));
        var from0320 = WhatsNew.ForUpdate(current, new Version(0, 32, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0", "0.48.0", "0.47.0", "0.46.0", "0.45.0", "0.44.0", "0.43.0", "0.42.0", "0.41.0", "0.40.0", "0.39.0", "0.38.0", "0.37.0", "0.36.0", "0.35.0", "0.34.0", "0.33.0" }, from0320.Select(entry => entry.VersionText));
        var from0310 = WhatsNew.ForUpdate(current, new Version(0, 31, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0", "0.48.0", "0.47.0", "0.46.0", "0.45.0", "0.44.0", "0.43.0", "0.42.0", "0.41.0", "0.40.0", "0.39.0", "0.38.0", "0.37.0", "0.36.0", "0.35.0", "0.34.0", "0.33.0", "0.32.0" }, from0310.Select(entry => entry.VersionText));
        var from0300 = WhatsNew.ForUpdate(current, new Version(0, 30, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0", "0.48.0", "0.47.0", "0.46.0", "0.45.0", "0.44.0", "0.43.0", "0.42.0", "0.41.0", "0.40.0", "0.39.0", "0.38.0", "0.37.0", "0.36.0", "0.35.0", "0.34.0", "0.33.0", "0.32.0", "0.31.0" }, from0300.Select(entry => entry.VersionText));
        var from0290 = WhatsNew.ForUpdate(current, new Version(0, 29, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0", "0.48.0", "0.47.0", "0.46.0", "0.45.0", "0.44.0", "0.43.0", "0.42.0", "0.41.0", "0.40.0", "0.39.0", "0.38.0", "0.37.0", "0.36.0", "0.35.0", "0.34.0", "0.33.0", "0.32.0", "0.31.0", "0.30.0" }, from0290.Select(entry => entry.VersionText));
        var from0280 = WhatsNew.ForUpdate(current, new Version(0, 28, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0", "0.48.0", "0.47.0", "0.46.0", "0.45.0", "0.44.0", "0.43.0", "0.42.0", "0.41.0", "0.40.0", "0.39.0", "0.38.0", "0.37.0", "0.36.0", "0.35.0", "0.34.0", "0.33.0", "0.32.0", "0.31.0", "0.30.0", "0.29.0" }, from0280.Select(entry => entry.VersionText));
        var from0270 = WhatsNew.ForUpdate(current, new Version(0, 27, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0", "0.48.0", "0.47.0", "0.46.0", "0.45.0", "0.44.0", "0.43.0", "0.42.0", "0.41.0", "0.40.0", "0.39.0", "0.38.0", "0.37.0", "0.36.0", "0.35.0", "0.34.0", "0.33.0", "0.32.0", "0.31.0", "0.30.0", "0.29.0", "0.28.0" }, from0270.Select(entry => entry.VersionText));
        var from0260 = WhatsNew.ForUpdate(current, new Version(0, 26, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0", "0.48.0", "0.47.0", "0.46.0", "0.45.0", "0.44.0", "0.43.0", "0.42.0", "0.41.0", "0.40.0", "0.39.0", "0.38.0", "0.37.0", "0.36.0", "0.35.0", "0.34.0", "0.33.0", "0.32.0", "0.31.0", "0.30.0", "0.29.0", "0.28.0", "0.27.0" }, from0260.Select(entry => entry.VersionText));
        var from0250 = WhatsNew.ForUpdate(current, new Version(0, 25, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0", "0.48.0", "0.47.0", "0.46.0", "0.45.0", "0.44.0", "0.43.0", "0.42.0", "0.41.0", "0.40.0", "0.39.0", "0.38.0", "0.37.0", "0.36.0", "0.35.0", "0.34.0", "0.33.0", "0.32.0", "0.31.0", "0.30.0", "0.29.0", "0.28.0", "0.27.0", "0.26.0" }, from0250.Select(entry => entry.VersionText));
        var from0241 = WhatsNew.ForUpdate(current, new Version(0, 24, 1, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0", "0.48.0", "0.47.0", "0.46.0", "0.45.0", "0.44.0", "0.43.0", "0.42.0", "0.41.0", "0.40.0", "0.39.0", "0.38.0", "0.37.0", "0.36.0", "0.35.0", "0.34.0", "0.33.0", "0.32.0", "0.31.0", "0.30.0", "0.29.0", "0.28.0", "0.27.0", "0.26.0", "0.25.0" }, from0241.Select(entry => entry.VersionText));
        var from0240 = WhatsNew.ForUpdate(current, new Version(0, 24, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0", "0.48.0", "0.47.0", "0.46.0", "0.45.0", "0.44.0", "0.43.0", "0.42.0", "0.41.0", "0.40.0", "0.39.0", "0.38.0", "0.37.0", "0.36.0", "0.35.0", "0.34.0", "0.33.0", "0.32.0", "0.31.0", "0.30.0", "0.29.0", "0.28.0", "0.27.0", "0.26.0", "0.25.0", "0.24.1" }, from0240.Select(entry => entry.VersionText));
        var from0231 = WhatsNew.ForUpdate(current, new Version(0, 23, 1, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0", "0.48.0", "0.47.0", "0.46.0", "0.45.0", "0.44.0", "0.43.0", "0.42.0", "0.41.0", "0.40.0", "0.39.0", "0.38.0", "0.37.0", "0.36.0", "0.35.0", "0.34.0", "0.33.0", "0.32.0", "0.31.0", "0.30.0", "0.29.0", "0.28.0", "0.27.0", "0.26.0", "0.25.0", "0.24.1", "0.24.0" }, from0231.Select(entry => entry.VersionText));
        var from0230 = WhatsNew.ForUpdate(current, new Version(0, 23, 0, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0", "0.48.0", "0.47.0", "0.46.0", "0.45.0", "0.44.0", "0.43.0", "0.42.0", "0.41.0", "0.40.0", "0.39.0", "0.38.0", "0.37.0", "0.36.0", "0.35.0", "0.34.0", "0.33.0", "0.32.0", "0.31.0", "0.30.0", "0.29.0", "0.28.0", "0.27.0", "0.26.0", "0.25.0", "0.24.1", "0.24.0", "0.23.1" }, from0230.Select(entry => entry.VersionText));
        var from0221 = WhatsNew.ForUpdate(current, new Version(0, 22, 1, 0));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0", "0.48.0", "0.47.0", "0.46.0", "0.45.0", "0.44.0", "0.43.0", "0.42.0", "0.41.0", "0.40.0", "0.39.0", "0.38.0", "0.37.0", "0.36.0", "0.35.0", "0.34.0", "0.33.0", "0.32.0", "0.31.0", "0.30.0", "0.29.0", "0.28.0", "0.27.0", "0.26.0", "0.25.0", "0.24.1", "0.24.0", "0.23.1", "0.23.0" }, from0221.Select(entry => entry.VersionText));
        Assert.Empty(WhatsNew.ForUpdate(current, current));
        Assert.Equal(new[] { "0.58.0", "0.57.1", "0.57.0", "0.56.0", "0.55.0", "0.54.0", "0.53.0", "0.52.0", "0.51.0", "0.50.0", "0.49.0", "0.48.0", "0.47.0", "0.46.0", "0.45.0", "0.44.0", "0.43.0", "0.42.0", "0.41.0", "0.40.0", "0.39.0", "0.38.0", "0.37.0", "0.36.0", "0.35.0", "0.34.0", "0.33.0", "0.32.0", "0.31.0", "0.30.0", "0.29.0", "0.28.0", "0.27.0", "0.26.0", "0.25.0", "0.24.1", "0.24.0", "0.23.1", "0.23.0", "0.22.1", "0.22.0", "0.21.2", "0.21.1", "0.21.0", "0.20.0", "0.19.1", "0.19.0", "0.18.0", "0.17.0", "0.16.0", "0.15.0" }, WhatsNew.ForUpdate(current, null).Select(entry => entry.VersionText));
        Assert.Empty(WhatsNew.ForUpdate(new Version(0, 42, 1, 0), new Version(0, 42, 0, 0)));
    }

    [Fact]
    public void ForCurrent_ReturnsTheCurrentVersionOrNewestKnownBelowIt()
    {
        Assert.Equal(new[] { "0.58.0" }, WhatsNew.ForCurrent(new Version(0, 58, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.57.1" }, WhatsNew.ForCurrent(new Version(0, 57, 1, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.57.0" }, WhatsNew.ForCurrent(new Version(0, 57, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.53.0" }, WhatsNew.ForCurrent(new Version(0, 53, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.51.0" }, WhatsNew.ForCurrent(new Version(0, 51, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.47.0" }, WhatsNew.ForCurrent(new Version(0, 47, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.46.0" }, WhatsNew.ForCurrent(new Version(0, 46, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.45.0" }, WhatsNew.ForCurrent(new Version(0, 45, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.44.0" }, WhatsNew.ForCurrent(new Version(0, 44, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.43.0" }, WhatsNew.ForCurrent(new Version(0, 43, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.42.0" }, WhatsNew.ForCurrent(new Version(0, 42, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.41.0" }, WhatsNew.ForCurrent(new Version(0, 41, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.40.0" }, WhatsNew.ForCurrent(new Version(0, 40, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.39.0" }, WhatsNew.ForCurrent(new Version(0, 39, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.38.0" }, WhatsNew.ForCurrent(new Version(0, 38, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.37.0" }, WhatsNew.ForCurrent(new Version(0, 37, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.36.0" }, WhatsNew.ForCurrent(new Version(0, 36, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.35.0" }, WhatsNew.ForCurrent(new Version(0, 35, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.34.0" }, WhatsNew.ForCurrent(new Version(0, 34, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.31.0" }, WhatsNew.ForCurrent(new Version(0, 31, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.30.0" }, WhatsNew.ForCurrent(new Version(0, 30, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.29.0" }, WhatsNew.ForCurrent(new Version(0, 29, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.28.0" }, WhatsNew.ForCurrent(new Version(0, 28, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.27.0" }, WhatsNew.ForCurrent(new Version(0, 27, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.26.0" }, WhatsNew.ForCurrent(new Version(0, 26, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.25.0" }, WhatsNew.ForCurrent(new Version(0, 25, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.24.1" }, WhatsNew.ForCurrent(new Version(0, 24, 1, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.24.0" }, WhatsNew.ForCurrent(new Version(0, 24, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.23.1" }, WhatsNew.ForCurrent(new Version(0, 23, 1, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.23.0" }, WhatsNew.ForCurrent(new Version(0, 23, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.22.1" }, WhatsNew.ForCurrent(new Version(0, 22, 1, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.22.0" }, WhatsNew.ForCurrent(new Version(0, 22, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.21.2" }, WhatsNew.ForCurrent(new Version(0, 21, 2, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.21.1" }, WhatsNew.ForCurrent(new Version(0, 21, 1, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.21.0" }, WhatsNew.ForCurrent(new Version(0, 21, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.20.0" }, WhatsNew.ForCurrent(new Version(0, 20, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.19.1" }, WhatsNew.ForCurrent(new Version(0, 19, 1, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.19.0" }, WhatsNew.ForCurrent(new Version(0, 19, 0, 0)).Select(entry => entry.VersionText));
        Assert.Equal(new[] { "0.17.0" }, WhatsNew.ForCurrent(new Version(0, 17, 1, 0)).Select(entry => entry.VersionText));
        Assert.Empty(WhatsNew.ForCurrent(new Version(0, 1, 0, 0)));
    }

    [Fact]
    public void Parse_IgnoresInvalidOrEmptyEntries()
    {
        const string json = "{\"versions\":[{\"version\":\"0.18.0\",\"title\":\"t\",\"changes\":[\"one\",\"  \",\"two\"]},{\"version\":\"bad\",\"changes\":[\"x\"]},{\"version\":\"0.17.0\",\"changes\":[]}]}";
        var entries = WhatsNew.Parse(json);
        var entry = Assert.Single(entries);
        Assert.Equal("0.18.0", entry.VersionText);
        Assert.Equal(new[] { "one", "two" }, entry.Changes);
    }

    [Fact]
    public void PendingUpdateMarker_RoundTripsAndIsConsumedOnce()
    {
        var previous = Environment.GetEnvironmentVariable("HEXVOICE_DATA_ROOT");
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-whatsnew-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", root);
            Assert.False(WhatsNew.ConsumePendingUpdate().Pending);
            WhatsNew.WritePendingUpdate(new Version(0, 15, 0, 0));
            var pending = WhatsNew.ConsumePendingUpdate();
            Assert.True(pending.Pending);
            Assert.Equal(new Version(0, 15, 0, 0), pending.FromVersion);
            Assert.False(File.Exists(WhatsNew.PendingPath));
            Assert.False(WhatsNew.ConsumePendingUpdate().Pending);

            WhatsNew.WritePendingUpdate(null);
            var unknown = WhatsNew.ConsumePendingUpdate();
            Assert.True(unknown.Pending);
            Assert.Null(unknown.FromVersion);
        }
        finally
        {
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", previous);
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void PendingUpdateMarker_CorruptFileIsDiscarded()
    {
        var previous = Environment.GetEnvironmentVariable("HEXVOICE_DATA_ROOT");
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-whatsnew-corrupt-" + Guid.NewGuid().ToString("N"));
        try
        {
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", root);
            Directory.CreateDirectory(root);
            File.WriteAllText(WhatsNew.PendingPath, "{ broken");
            Assert.False(WhatsNew.ConsumePendingUpdate().Pending);
            Assert.False(File.Exists(WhatsNew.PendingPath));
        }
        finally
        {
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", previous);
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }
}