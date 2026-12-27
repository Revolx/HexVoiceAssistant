using System.Globalization;
using System.Runtime.InteropServices;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;

namespace HexVoiceAssistant;

/// <summary>
/// On-device OCR through Windows.Media.Ocr (Windows built-in; no network and no extra dependency). Decodes the local
/// temp PNG with BitmapDecoder, downscales images larger than OcrEngine.MaxImageDimension while keeping the aspect
/// ratio, then joins the recognized lines through ScreenReadText.Normalize. Recognized text is returned ONLY to the
/// caller: this class never logs it, never sends it anywhere and never persists it.
/// </summary>
internal sealed class WindowsScreenReadOcrEngine : IScreenReadOcrEngine
{
    private readonly uint _maxImageDimensionOverride;

    public WindowsScreenReadOcrEngine() : this(0) { }

    /// <summary>Test seam: forces a smaller max dimension so the downscale path can be exercised with a synthetic image.</summary>
    internal WindowsScreenReadOcrEngine(uint maxImageDimensionOverride) => _maxImageDimensionOverride = maxImageDimensionOverride;

    /// <summary>True when Windows has an OCR engine for the user profile or any installed recognizer language. Never captures anything.</summary>
    public static bool IsAvailable()
    {
        try
        {
            if (OcrEngine.TryCreateFromUserProfileLanguages() is not null) return true;
            foreach (var language in OcrEngine.AvailableRecognizerLanguages)
                if (OcrEngine.TryCreateFromLanguage(language) is not null) return true;
            return false;
        }
        catch (Exception ex) when (IsEngineException(ex))
        {
            return false;
        }
    }

    public async Task<ScreenReadOcrResult> RecognizeAsync(string imagePath, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(imagePath)) return ScreenReadOcrResult.Failure(ScreenReadOcrStatus.Failed, "empty-path");

        OcrEngine? engine;
        try
        {
            engine = CreateEngine();
        }
        catch (Exception ex) when (IsEngineException(ex))
        {
            return ScreenReadOcrResult.Failure(ScreenReadOcrStatus.EngineUnavailable, Describe(ex));
        }

        if (engine is null)
        {
            var hasLanguage = false;
            try { hasLanguage = OcrEngine.AvailableRecognizerLanguages.Count > 0; }
            catch (Exception ex) when (IsEngineException(ex)) { }
            return ScreenReadOcrResult.Failure(hasLanguage ? ScreenReadOcrStatus.EngineUnavailable : ScreenReadOcrStatus.LanguageUnavailable,
                hasLanguage ? "engine-create-failed" : "no-ocr-language");
        }

        try
        {
            var file = await StorageFile.GetFileFromPathAsync(Path.GetFullPath(imagePath)).AsTask(token).ConfigureAwait(false);
            using var stream = await file.OpenAsync(FileAccessMode.Read).AsTask(token).ConfigureAwait(false);
            var decoder = await BitmapDecoder.CreateAsync(stream).AsTask(token).ConfigureAwait(false);
            var sourceWidth = checked((int)decoder.PixelWidth);
            var sourceHeight = checked((int)decoder.PixelHeight);
            if (sourceWidth <= 0 || sourceHeight <= 0) return ScreenReadOcrResult.Failure(ScreenReadOcrStatus.Failed, "empty-image");

            var targetSize = ScreenReadGeometry.FitWithin(sourceWidth, sourceHeight, EffectiveMaxImageDimension());
            if (targetSize.Width <= 0 || targetSize.Height <= 0) return ScreenReadOcrResult.Failure(ScreenReadOcrStatus.Failed, "scale-failed");
            var scaled = targetSize.Width != sourceWidth || targetSize.Height != sourceHeight;

            SoftwareBitmap softwareBitmap;
            if (scaled)
            {
                var transform = new BitmapTransform
                {
                    ScaledWidth = (uint)targetSize.Width,
                    ScaledHeight = (uint)targetSize.Height,
                    InterpolationMode = BitmapInterpolationMode.Fant,
                };
                softwareBitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
                    ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage).AsTask(token).ConfigureAwait(false);
            }
            else
            {
                softwareBitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied)
                    .AsTask(token).ConfigureAwait(false);
            }

            using (softwareBitmap)
            {
                var ocrResult = await engine.RecognizeAsync(softwareBitmap).AsTask(token).ConfigureAwait(false);
                var rawLines = new List<string>();
                foreach (var line in ocrResult.Lines) rawLines.Add(line.Text);
                var text = ScreenReadText.Normalize(rawLines);
                return text.Length == 0
                    ? ScreenReadOcrResult.NoTextResult(scaled, sourceWidth, sourceHeight)
                    : ScreenReadOcrResult.SuccessResult(text, scaled, sourceWidth, sourceHeight);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (IsEngineException(ex) || ex is IOException or ArgumentException or UnauthorizedAccessException or OverflowException or OutOfMemoryException)
        {
            return ScreenReadOcrResult.Failure(ScreenReadOcrStatus.Failed, Describe(ex));
        }
    }

    private static OcrEngine? CreateEngine()
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine is not null) return engine;
        foreach (var language in OcrEngine.AvailableRecognizerLanguages)
        {
            engine = OcrEngine.TryCreateFromLanguage(language);
            if (engine is not null) return engine;
        }
        return null;
    }

    private int EffectiveMaxImageDimension()
    {
        if (_maxImageDimensionOverride > 0) return (int)Math.Min(_maxImageDimensionOverride, int.MaxValue);
        try
        {
            var max = (long)OcrEngine.MaxImageDimension;
            if (max > 0) return (int)Math.Min(max, int.MaxValue);
        }
        catch (Exception ex) when (IsEngineException(ex)) { }
        return 10000;
    }

    private static bool IsEngineException(Exception ex) =>
        ex is COMException or TypeInitializationException or PlatformNotSupportedException or NotSupportedException
            or InvalidOperationException or FileNotFoundException or DllNotFoundException or EntryPointNotFoundException;

    /// <summary>Metadata-only failure detail: exception type + HRESULT, never the message (which could echo a path).</summary>
    private static string Describe(Exception ex) =>
        ex.GetType().Name + " hr=0x" + ex.HResult.ToString("X8", CultureInfo.InvariantCulture);
}
