using System.Drawing;
using System.Windows.Forms;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>Pure helpers for on-device screen reading: OCR text normalization, summary wording, geometry and source resolution.</summary>
public class ScreenReadModelTests
{
    // ----- ScreenReadText.Normalize / CountLines / Summary -----

    [Fact]
    public void Normalize_TrimsCollapsesHorizontalWhitespace_DropsBlankLines_AndKeepsLineBreaks()
    {
        var text = ScreenReadText.Normalize(new[] { "  Hello   world  ", "", " \tSecond\tline ", "third" });
        Assert.Equal("Hello world\nSecond line\nthird", text);
    }

    [Fact]
    public void Normalize_SplitsEmbeddedCrLfAndCr_IntoNormalizedLines()
    {
        Assert.Equal("alpha\nbeta\ngamma", ScreenReadText.Normalize(new[] { "alpha\r\nbeta\rgamma" }));
    }

    [Fact]
    public void Normalize_HandlesNullEmptyAndWhitespaceOnlyInput()
    {
        Assert.Equal(string.Empty, ScreenReadText.Normalize(null));
        Assert.Equal(string.Empty, ScreenReadText.Normalize(Array.Empty<string?>()));
        Assert.Equal(string.Empty, ScreenReadText.Normalize(new string?[] { null, "", "   ", "\t\r\n" }));
    }

    [Fact]
    public void Normalize_KeepsUnicodeAndStripsNonBreakingSpaceRuns()
    {
        Assert.Equal("caf\u00E9 \u2014 \u4F60\u597D\nnext", ScreenReadText.Normalize(new[] { " caf\u00E9\u00A0\u00A0\u2014\u00A0\u4F60\u597D ", "next" }));
    }

    [Fact]
    public void Normalize_PreservesLegitimateSingleSpacesAndPunctuation()
    {
        Assert.Equal("Hello, world! 50% (ok)", ScreenReadText.Normalize(new[] { " Hello,  world! 50% (ok) " }));
    }

    [Fact]
    public void CountLines_CountsNormalizedLines()
    {
        Assert.Equal(0, ScreenReadText.CountLines(null));
        Assert.Equal(0, ScreenReadText.CountLines(string.Empty));
        Assert.Equal(1, ScreenReadText.CountLines("one"));
        Assert.Equal(3, ScreenReadText.CountLines("one\ntwo\nthree"));
    }

    [Fact]
    public void Summary_FormatsSourceCountsAndPluralization()
    {
        Assert.Equal("Screen 1 (Primary) - 1920 x 1080 \u00B7 12 lines \u00B7 340 characters",
            ScreenReadText.Summary("Screen 1 (Primary) - 1920 x 1080", 12, 340));
        Assert.Equal("1 line \u00B7 1 character", ScreenReadText.Summary(null, 1, 1));
        Assert.Equal("Active window \u00B7 0 lines \u00B7 0 characters", ScreenReadText.Summary("  Active window  ", 0, 0));
    }

    // ----- ScreenReadGeometry -----

    [Fact]
    public void ClipToBounds_Intersects_Clips_OrReturnsEmpty()
    {
        var container = new Rectangle(0, 0, 100, 100);
        Assert.Equal(new Rectangle(10, 10, 20, 20), ScreenReadGeometry.ClipToBounds(new Rectangle(10, 10, 20, 20), container));
        Assert.Equal(new Rectangle(0, 0, 50, 50), ScreenReadGeometry.ClipToBounds(new Rectangle(-10, -10, 60, 60), container));
        Assert.Equal(Rectangle.Empty, ScreenReadGeometry.ClipToBounds(new Rectangle(200, 200, 20, 20), container));
        Assert.Equal(Rectangle.Empty, ScreenReadGeometry.ClipToBounds(new Rectangle(100, 0, 10, 10), container));
        Assert.Equal(Rectangle.Empty, ScreenReadGeometry.ClipToBounds(new Rectangle(10, 10, 20, 20), new Rectangle(0, 0, 0, 0)));
    }

    [Theory]
    [InlineData(1920, 1080, 10000, 1920, 1080)]   // below the engine limit: no scaling
    [InlineData(3840, 2160, 2600, 2600, 1463)]     // 4K on a 2600-px engine: keep aspect ratio
    [InlineData(2160, 3840, 2600, 1463, 2600)]     // portrait / rotated monitor
    [InlineData(10000, 10000, 10000, 10000, 10000)]
    [InlineData(10001, 1, 10000, 10000, 1)]
    [InlineData(1, 10001, 10000, 1, 10000)]
    [InlineData(12000, 10000, 2600, 2600, 2167)]
    [InlineData(300, 200, 0, 300, 200)]            // no configured limit -> unchanged
    [InlineData(300, 200, -1, 300, 200)]
    public void FitWithin_ScalesDownProportionally_NeverUpscales(int width, int height, int max, int expectedWidth, int expectedHeight)
    {
        var size = ScreenReadGeometry.FitWithin(width, height, max);
        Assert.Equal(new Size(expectedWidth, expectedHeight), size);
        if (max > 0 && width > 0 && height > 0)
        {
            Assert.True(size.Width <= Math.Max(max, width));
            Assert.True(size.Height <= Math.Max(max, height));
            if (width > max || height > max)
            {
                Assert.True(size.Width <= max);
                Assert.True(size.Height <= max);
            }
        }
    }

    [Fact]
    public void FitWithin_ReturnsEmpty_ForNonPositiveDimensions()
    {
        Assert.Equal(Size.Empty, ScreenReadGeometry.FitWithin(0, 100, 100));
        Assert.Equal(Size.Empty, ScreenReadGeometry.FitWithin(-1, 100, 100));
        Assert.Equal(Size.Empty, ScreenReadGeometry.FitWithin(100, 0, 100));
    }

    // ----- ScreenReadDpi + temp-file cleanup (OS-backed, still no real capture or clipboard) -----

    [Fact]
    public void ScreenReadDpi_PhysicalMonitorEnumeration_CoversEveryOsScreen_AndVirtualScreenContainsThem()
    {
        var previous = ScreenReadDpi.EnterPhysicalPixelContext();
        try
        {
            var count = Screen.AllScreens.Length;
            if (count == 0) return; // headless CI: no monitors to enumerate
            var virtualBounds = ScreenReadDpi.TryGetVirtualScreenBounds();
            Assert.NotNull(virtualBounds);
            for (var i = 0; i < count; i++)
            {
                var bounds = ScreenReadDpi.TryGetMonitorBounds(i);
                Assert.NotNull(bounds);
                Assert.True(bounds!.Value.Width > 0 && bounds.Value.Height > 0);
                Assert.True(virtualBounds!.Value.Contains(bounds.Value), "virtual screen must contain monitor " + i);
            }
            Assert.Null(ScreenReadDpi.TryGetMonitorBounds(-1));
            Assert.Null(ScreenReadDpi.TryGetMonitorBounds(count));
        }
        finally
        {
            ScreenReadDpi.Leave(previous);
        }
    }

    [Fact]
    public void TryDeleteTempFile_DeletesItsOwnTempImage_AndIsIdempotent()
    {
        Directory.CreateDirectory(ScreenReadCapture.TempDirectory);
        var path = Path.Combine(ScreenReadCapture.TempDirectory, "ocr-delete-test-" + Guid.NewGuid().ToString("N") + ".png");
        File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
        try
        {
            Assert.True(File.Exists(path));
            Assert.True(ScreenReadCapture.TryDeleteTempFile(path));
            Assert.False(File.Exists(path));
            Assert.True(ScreenReadCapture.TryDeleteTempFile(path)); // already gone -> still true
            Assert.True(ScreenReadCapture.TryDeleteTempFile(null));
            Assert.True(ScreenReadCapture.TryDeleteTempFile(string.Empty));
        }
        finally
        {
            ScreenReadCapture.TryDeleteTempFile(path);
        }
    }

    // ----- ScreenReadSourceResolver -----

    private static IReadOnlyList<ScreenshotPromptScreen> TwoScreens() => new[]
    {
        new ScreenshotPromptScreen(0, "Screen 1 (Primary) - 1920 x 1080", true, 1920, 1080),
        new ScreenshotPromptScreen(1, "Screen 2 - 1280 x 720", false, 1280, 720),
    };

    [Fact]
    public void Resolve_ScreenChoice_UsesCurrentScreensList_AndBuildsScreenTarget()
    {
        Assert.True(ScreenReadSourceResolver.TryResolve(ScreenReadPromptChoice.ForScreen(1), TwoScreens(), null, out var target));
        Assert.Equal(ScreenReadSourceKind.Screen, target.Kind);
        Assert.Equal(1, target.ScreenIndex);
        Assert.Equal("Screen 2 - 1280 x 720", target.Label);
        Assert.Equal("screen=2", target.SourceTag);
        Assert.Equal(Rectangle.Empty, target.Bounds);

        Assert.True(ScreenReadSourceResolver.TryResolve(ScreenReadPromptChoice.ForScreen(0), TwoScreens(), null, out var primary));
        Assert.Equal("screen=1", primary.SourceTag);
        Assert.Equal("Screen 1 (Primary) - 1920 x 1080", primary.Label);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    [InlineData(99)]
    public void Resolve_ScreenChoice_RejectsStaleOrOutOfRangeIndex(int index)
    {
        Assert.False(ScreenReadSourceResolver.TryResolve(ScreenReadPromptChoice.ForScreen(index), TwoScreens(), null, out _));
    }

    [Fact]
    public void Resolve_ScreenChoice_RejectsMissingOrInvalidScreens()
    {
        Assert.False(ScreenReadSourceResolver.TryResolve(ScreenReadPromptChoice.ForScreen(0), null, null, out _));
        Assert.False(ScreenReadSourceResolver.TryResolve(ScreenReadPromptChoice.ForScreen(0), Array.Empty<ScreenshotPromptScreen>(), null, out _));
        var mismatched = new[] { new ScreenshotPromptScreen(5, "Screen X", false, 800, 600) };
        Assert.False(ScreenReadSourceResolver.TryResolve(ScreenReadPromptChoice.ForScreen(0), mismatched, null, out _));
        var zeroSized = new[] { new ScreenshotPromptScreen(0, "Screen 1", true, 0, 600) };
        Assert.False(ScreenReadSourceResolver.TryResolve(ScreenReadPromptChoice.ForScreen(0), zeroSized, null, out _));
    }

    [Fact]
    public void Resolve_ActiveWindowChoice_UsesThePrePromptSnapshotBounds()
    {
        var bounds = new Rectangle(100, 50, 800, 600);
        var snapshot = new ActiveWindowSnapshot(new IntPtr(4321), bounds);
        Assert.True(ScreenReadSourceResolver.TryResolve(ScreenReadPromptChoice.ActiveWindow, TwoScreens(), snapshot, out var target));
        Assert.Equal(ScreenReadSourceKind.ActiveWindow, target.Kind);
        Assert.Equal(-1, target.ScreenIndex);
        Assert.Equal("Active window", target.Label);
        Assert.Equal("activeWindow", target.SourceTag);
        Assert.Equal(bounds, target.Bounds);
    }

    [Fact]
    public void Resolve_ActiveWindowChoice_RejectsMissingOrEmptySnapshot()
    {
        Assert.False(ScreenReadSourceResolver.TryResolve(ScreenReadPromptChoice.ActiveWindow, TwoScreens(), null, out _));
        var empty = new ActiveWindowSnapshot(new IntPtr(1), Rectangle.Empty);
        Assert.False(ScreenReadSourceResolver.TryResolve(ScreenReadPromptChoice.ActiveWindow, TwoScreens(), empty, out _));
        var zeroWidth = new ActiveWindowSnapshot(new IntPtr(1), new Rectangle(10, 10, 0, 100));
        Assert.False(ScreenReadSourceResolver.TryResolve(ScreenReadPromptChoice.ActiveWindow, TwoScreens(), zeroWidth, out _));
    }

    [Fact]
    public void Resolve_CancelOrNullChoice_NeverYieldsATarget()
    {
        Assert.False(ScreenReadSourceResolver.TryResolve(ScreenReadPromptChoice.Cancelled, TwoScreens(), new ActiveWindowSnapshot(new IntPtr(1), new Rectangle(1, 1, 50, 50)), out _));
        Assert.False(ScreenReadSourceResolver.TryResolve(null, TwoScreens(), null, out _));
    }
}
