using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SystemExtras032ShareXTests
{
    [Fact]
    public void Screens_AreInOsOrder_WithOneBasedLabelsPrimaryMarkerAndBounds()
    {
        var screens = ScreenshotEnvironment.GetScreens();
        var actual = System.Windows.Forms.Screen.AllScreens;
        Assert.Equal(actual.Length, screens.Count);
        for (var i = 0; i < screens.Count; i++)
        {
            Assert.Equal(i, screens[i].Index);
            Assert.Equal(actual[i].Primary, screens[i].IsPrimary);
            Assert.Equal(actual[i].Bounds.Width, screens[i].Width);
            Assert.Equal(actual[i].Bounds.Height, screens[i].Height);
            Assert.StartsWith("Screen " + (i + 1), screens[i].Label);
            Assert.Contains(actual[i].Bounds.Width + " x " + actual[i].Bounds.Height, screens[i].Label);
            if (actual[i].Primary) Assert.Contains("(Primary)", screens[i].Label);
            else Assert.DoesNotContain("(Primary)", screens[i].Label);
        }
    }

    [Fact]
    public void ShareXPath_EnvOverride_IsAuthoritative()
    {
        var previous = Environment.GetEnvironmentVariable(ShareXSupport.PathVariable);
        try
        {
            var temp = Path.Combine(Path.GetTempPath(), "hex-sharex-override-" + Guid.NewGuid().ToString("N") + ".cmd");
            File.WriteAllText(temp, "@echo off\r\n");
            try
            {
                Environment.SetEnvironmentVariable(ShareXSupport.PathVariable, temp);
                Assert.Equal(temp, ShareXSupport.FindExecutable());
            }
            finally
            {
                try { File.Delete(temp); } catch { }
            }

            var missing = Path.Combine(Path.GetTempPath(), "hex-sharex-missing-" + Guid.NewGuid().ToString("N") + ".exe");
            Environment.SetEnvironmentVariable(ShareXSupport.PathVariable, missing);
            Assert.Null(ShareXSupport.FindExecutable()); // override missing -> unavailable, no fallback to a real install
        }
        finally
        {
            Environment.SetEnvironmentVariable(ShareXSupport.PathVariable, previous);
        }
    }

    [Fact]
    public void ShareXPath_AutoDetect_FindsInstalledShareXOrReturnsNull()
    {
        var previous = Environment.GetEnvironmentVariable(ShareXSupport.PathVariable);
        try
        {
            Environment.SetEnvironmentVariable(ShareXSupport.PathVariable, null);
            var detected = ShareXSupport.FindExecutable();
            var expectedKnown = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "ShareX", "ShareX.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "ShareX", "ShareX.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShareX", "ShareX.exe"),
            };
            var anyInstalled = expectedKnown.Any(File.Exists);
            if (anyInstalled)
            {
                Assert.NotNull(detected);
                Assert.Contains(detected!, expectedKnown);
                Assert.True(File.Exists(detected!));
            }
            else
            {
                Assert.Null(detected);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(ShareXSupport.PathVariable, previous);
        }
    }
}
