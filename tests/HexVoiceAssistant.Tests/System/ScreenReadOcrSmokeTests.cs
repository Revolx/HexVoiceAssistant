using System.Drawing;
using System.Drawing.Imaging;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.53 isolated Windows.Media.Ocr smoke test. It generates its own synthetic PNG in the temp folder (never reads the
/// real screen, never opens a dialog, never touches the clipboard) and exits quietly when this PC has no OCR language
/// pack, so CI machines without Windows OCR stay green. The app never uses this test seam in production.
/// </summary>
public class ScreenReadOcrSmokeTests
{
    [Fact]
    public async Task WindowsOcr_RecognizesSyntheticBitmap_AndNormalizesLines()
    {
        if (!WindowsScreenReadOcrEngine.IsAvailable()) return; // no OCR language pack on this machine

        var path = Path.Combine(ScreenReadCapture.TempDirectory, "ocr-smoke-" + Guid.NewGuid().ToString("N") + ".png");
        Directory.CreateDirectory(ScreenReadCapture.TempDirectory);
        try
        {
            WriteTextBitmap(path, 1200, 300, "HELLO SCREEN 12345", 48);
            var result = await new WindowsScreenReadOcrEngine().RecognizeAsync(path, CancellationToken.None);

            Assert.Equal(ScreenReadOcrStatus.Success, result.Status);
            Assert.False(result.Scaled);
            Assert.Equal(1200, result.SourceWidth);
            Assert.Equal(300, result.SourceHeight);
            Assert.Contains("HELLO", result.Text);
            Assert.Contains("12345", result.Text);
            Assert.Equal(ScreenReadText.CountLines(result.Text), result.LineCount);
            Assert.DoesNotContain("\r", result.Text);
        }
        finally
        {
            ScreenReadCapture.TryDeleteTempFile(path);
        }
    }

    [Fact]
    public async Task WindowsOcr_DownscalesAnOversizedImageBeforeRecognizing()
    {
        if (!WindowsScreenReadOcrEngine.IsAvailable()) return;

        var path = Path.Combine(ScreenReadCapture.TempDirectory, "ocr-smoke-scaled-" + Guid.NewGuid().ToString("N") + ".png");
        Directory.CreateDirectory(ScreenReadCapture.TempDirectory);
        try
        {
            WriteTextBitmap(path, 1600, 360, "SCALED SCREEN 67890", 72);
            // Force a 600-px engine limit so the 1600-px synthetic image takes the downscale path.
            var result = await new WindowsScreenReadOcrEngine(maxImageDimensionOverride: 600).RecognizeAsync(path, CancellationToken.None);

            Assert.True(result.Scaled);
            Assert.Equal(1600, result.SourceWidth);
            Assert.Equal(360, result.SourceHeight);
            Assert.NotEqual(ScreenReadOcrStatus.Failed, result.Status);
            Assert.NotEqual(ScreenReadOcrStatus.LanguageUnavailable, result.Status);
            Assert.NotEqual(ScreenReadOcrStatus.EngineUnavailable, result.Status);
            if (result.Status == ScreenReadOcrStatus.Success)
            {
                Assert.Contains("67890", result.Text);
            }
        }
        finally
        {
            ScreenReadCapture.TryDeleteTempFile(path);
        }
    }

    [Fact]
    public async Task WindowsOcr_BlankSyntheticBitmap_ReturnsNoText()
    {
        if (!WindowsScreenReadOcrEngine.IsAvailable()) return;

        var path = Path.Combine(ScreenReadCapture.TempDirectory, "ocr-smoke-blank-" + Guid.NewGuid().ToString("N") + ".png");
        Directory.CreateDirectory(ScreenReadCapture.TempDirectory);
        try
        {
            using (var bitmap = new Bitmap(640, 400))
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.White);
                bitmap.Save(path, ImageFormat.Png);
            }
            var result = await new WindowsScreenReadOcrEngine().RecognizeAsync(path, CancellationToken.None);

            Assert.Equal(ScreenReadOcrStatus.NoText, result.Status);
            Assert.Equal(string.Empty, result.Text);
            Assert.Equal(0, result.LineCount);
        }
        finally
        {
            ScreenReadCapture.TryDeleteTempFile(path);
        }
    }

    [Fact]
    public async Task WindowsOcr_MissingFile_ReturnsFailed_WithoutThrowingOrLoggingText()
    {
        if (!WindowsScreenReadOcrEngine.IsAvailable()) return;

        var path = Path.Combine(ScreenReadCapture.TempDirectory, "ocr-smoke-missing-" + Guid.NewGuid().ToString("N") + ".png");
        var result = await new WindowsScreenReadOcrEngine().RecognizeAsync(path, CancellationToken.None);

        Assert.Equal(ScreenReadOcrStatus.Failed, result.Status);
        Assert.Equal(string.Empty, result.Text);
        Assert.False(string.IsNullOrWhiteSpace(result.Detail));
    }

    private static void WriteTextBitmap(string path, int width, int height, string text, float pixelFontSize)
    {
        using var bitmap = new Bitmap(width, height);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.White);
            graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using var font = new Font("Segoe UI", pixelFontSize, FontStyle.Bold, GraphicsUnit.Pixel);
            graphics.DrawString(text, font, Brushes.Black, 24, (height - pixelFontSize) / 2f);
        }
        bitmap.Save(path, ImageFormat.Png);
    }
}
