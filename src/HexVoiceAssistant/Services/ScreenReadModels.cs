using System.Drawing;
using System.Globalization;

namespace HexVoiceAssistant;

internal enum ScreenReadSourceKind { Screen, ActiveWindow }

internal sealed record ScreenReadTarget(ScreenReadSourceKind Kind, int ScreenIndex, string Label, Rectangle Bounds)
{
    public static ScreenReadTarget ForScreen(ScreenshotPromptScreen screen) =>
        new(ScreenReadSourceKind.Screen, screen.Index, screen.Label, Rectangle.Empty);

    public static ScreenReadTarget ForActiveWindow(Rectangle bounds) =>
        new(ScreenReadSourceKind.ActiveWindow, -1, ScreenReadMessages.ActiveWindowLabel, bounds);

    /// <summary>Metadata-only tag for logs and history details (never text and never a window title).</summary>
    public string SourceTag => Kind == ScreenReadSourceKind.ActiveWindow
        ? "activeWindow"
        : "screen=" + (ScreenIndex + 1).ToString(CultureInfo.InvariantCulture);
}

/// <summary>The foreground window snapshot taken BEFORE the picker opens (so "Active window" is not the picker).</summary>
internal sealed record ActiveWindowSnapshot(IntPtr Handle, Rectangle Bounds);

internal enum ScreenReadPromptChoiceKind { Cancel, Screen, ActiveWindow }

internal sealed record ScreenReadPromptChoice(ScreenReadPromptChoiceKind Kind, int ScreenIndex = -1)
{
    public static ScreenReadPromptChoice Cancelled { get; } = new(ScreenReadPromptChoiceKind.Cancel);
    public static ScreenReadPromptChoice ActiveWindow { get; } = new(ScreenReadPromptChoiceKind.ActiveWindow);
    public static ScreenReadPromptChoice ForScreen(int index) => new(ScreenReadPromptChoiceKind.Screen, index);
}

internal sealed record ScreenReadPromptRequest(
    IReadOnlyList<ScreenshotPromptScreen> Screens,
    bool ActiveWindowAvailable,
    bool CopyToClipboard,
    CancellationToken Token = default);

/// <summary>Outcome of the read-mode result dialog. Text itself is never returned to logs or history.</summary>
internal sealed record ScreenReadDialogOutcome(bool Shown, bool Copied, bool Cancelled)
{
    public static ScreenReadDialogOutcome Closed(bool copied = false) => new(true, copied, false);
    public static ScreenReadDialogOutcome TokenCancelled { get; } = new(false, false, true);
    public static ScreenReadDialogOutcome UnavailableDialog { get; } = new(false, false, false);
}

internal enum ScreenReadOcrStatus { Success, NoText, LanguageUnavailable, EngineUnavailable, Failed }

internal sealed record ScreenReadOcrResult(
    ScreenReadOcrStatus Status,
    string Text = "",
    int LineCount = 0,
    bool Scaled = false,
    int SourceWidth = 0,
    int SourceHeight = 0,
    /// <summary>Metadata-only diagnostic detail (exception type/HRESULT or a short reason) — never recognized text.</summary>
    string? Detail = null)
{
    public static ScreenReadOcrResult SuccessResult(string text, bool scaled, int sourceWidth, int sourceHeight) =>
        new(ScreenReadOcrStatus.Success, text, ScreenReadText.CountLines(text), scaled, sourceWidth, sourceHeight);

    public static ScreenReadOcrResult NoTextResult(bool scaled, int sourceWidth, int sourceHeight) =>
        new(ScreenReadOcrStatus.NoText, string.Empty, 0, scaled, sourceWidth, sourceHeight);

    public static ScreenReadOcrResult Failure(ScreenReadOcrStatus status, string? detail = null) =>
        new(status, Detail: detail);
}

internal interface IScreenReadOcrEngine
{
    /// <summary>Recognizes text in a local image file. Throws OperationCanceledException when cancelled.</summary>
    Task<ScreenReadOcrResult> RecognizeAsync(string imagePath, CancellationToken token);
}

/// <summary>Pure geometry: source bounds clipping and high-resolution OCR downscale math.</summary>
internal static class ScreenReadGeometry
{
    public static Rectangle ClipToBounds(Rectangle bounds, Rectangle container)
    {
        var left = Math.Max(bounds.Left, container.Left);
        var top = Math.Max(bounds.Top, container.Top);
        var right = Math.Min(bounds.Right, container.Right);
        var bottom = Math.Min(bounds.Bottom, container.Bottom);
        return right <= left || bottom <= top ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right, bottom);
    }

    /// <summary>Largest aspect-preserving size with both dimensions &lt;= maxDimension (Empty for non-positive input).</summary>
    public static Size FitWithin(int width, int height, int maxDimension)
    {
        if (width <= 0 || height <= 0) return Size.Empty;
        if (maxDimension <= 0 || (width <= maxDimension && height <= maxDimension)) return new Size(width, height);
        var scale = maxDimension / (double)Math.Max(width, height);
        var scaledWidth = Math.Max(1, (int)Math.Round(width * scale, MidpointRounding.AwayFromZero));
        var scaledHeight = Math.Max(1, (int)Math.Round(height * scale, MidpointRounding.AwayFromZero));
        return new Size(Math.Min(scaledWidth, maxDimension), Math.Min(scaledHeight, maxDimension));
    }
}

/// <summary>
/// Resolves the picker's choice against the CURRENT screen list / active-window snapshot. Pure so stale indices and
/// unavailable sources are unit-testable; the executor never captures a screen it could not resolve.
/// </summary>
internal static class ScreenReadSourceResolver
{
    public static bool TryResolve(
        ScreenReadPromptChoice? choice,
        IReadOnlyList<ScreenshotPromptScreen>? screens,
        ActiveWindowSnapshot? activeWindow,
        out ScreenReadTarget target)
    {
        target = null!;
        if (choice is null) return false;
        switch (choice.Kind)
        {
            case ScreenReadPromptChoiceKind.Screen:
                if (screens is null || choice.ScreenIndex < 0 || choice.ScreenIndex >= screens.Count) return false;
                var screen = screens[choice.ScreenIndex];
                if (screen.Index != choice.ScreenIndex || screen.Width <= 0 || screen.Height <= 0) return false;
                target = ScreenReadTarget.ForScreen(screen);
                return true;
            case ScreenReadPromptChoiceKind.ActiveWindow:
                if (activeWindow is null || activeWindow.Bounds.Width <= 0 || activeWindow.Bounds.Height <= 0) return false;
                target = ScreenReadTarget.ForActiveWindow(activeWindow.Bounds);
                return true;
            default:
                return false;
        }
    }
}
