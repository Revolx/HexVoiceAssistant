namespace HexVoiceAssistant;

/// <summary>
/// Injectable seams for on-device screen reading. The defaults are the real Windows implementations; tests replace
/// every boundary (picker, active-window snapshot, capture, OCR, clipboard and result dialog) with fakes so nothing
/// captures the desktop, writes a screenshot, or touches the clipboard.
/// </summary>
internal sealed class ScreenReadDependencies
{
    public Func<ScreenReadPromptRequest, ScreenReadPromptChoice> Prompt { get; init; } = ScreenReadPromptDialog.Prompt;
    public Func<IReadOnlyList<ScreenshotPromptScreen>> Screens { get; init; } = ScreenshotEnvironment.GetScreens;
    public Func<ActiveWindowSnapshot?> ActiveWindow { get; init; } = ScreenReadEnvironment.TryGetActiveWindow;
    public Action<IntPtr> RestoreForeground { get; init; } = ScreenReadEnvironment.RestoreForeground;
    public Func<ScreenReadTarget, string?> Capture { get; init; } = ScreenReadCapture.CaptureToTempFile;
    public Func<string?, bool> Cleanup { get; init; } = ScreenReadCapture.TryDeleteTempFile;
    public IScreenReadOcrEngine Ocr { get; init; } = new WindowsScreenReadOcrEngine();
    public Func<string, string, CancellationToken, ScreenReadDialogOutcome> ShowResult { get; init; } = ScreenReadResultDialog.Present;
    public Func<string, bool> CopyText { get; init; } = ClipboardText.TrySetText;

    /// <summary>Short pause after the picker closes (and the previous window is restored) so the screen repaints before capture.</summary>
    public TimeSpan PostPromptSettleDelay { get; init; } = TimeSpan.FromMilliseconds(150);

    public static ScreenReadDependencies Default { get; } = new();
}
