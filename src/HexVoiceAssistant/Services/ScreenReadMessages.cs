namespace HexVoiceAssistant;

/// <summary>User-facing wording and metadata-only result labels for on-device screen reading (never recognized text).</summary>
internal static class ScreenReadMessages
{
    public const string ReadHeading = "Read this screen";
    public const string CopyHeading = "Copy text from this screen";
    public const string ReadPrompt = "What should I read?";
    public const string CopyPrompt = "What should I copy?";
    public const string PrivacyNote = "Text is recognized on this PC and never uploaded.";
    public const string ActiveWindowLabel = "Active window";
    public const string ActiveWindowDescription = "Uses the window that was active before this prompt opened.";
    public const string CancelLabel = "Cancel";
    public const string PromptWindowTitle = "Read screen - " + AppInfo.Name;
    public const string CopyPromptWindowTitle = "Copy screen text - " + AppInfo.Name;
    public const string ResultWindowTitle = "Screen text - " + AppInfo.Name;
    public const string ResultHeading = "Recognized text";
    public const string ResultTextAccessibleName = "Recognized screen text";
    public const string CopyTextLabel = "Copy text";
    public const string CloseLabel = "Close";
    public const string ResultReadyStatus = "Read-only \u00B7 Enter copies all text \u00B7 Esc closes";
    public const string CopiedStatus = "Copied to clipboard.";
    public const string CopyFailedStatus = "Couldn't copy to clipboard. The clipboard may be busy.";
    public const string EmptyTextStatus = "There is no text to copy.";

    public const string CopiedNotification = "Text copied to clipboard.";
    public const string NoTextNotification = "I didn't find any text on that screen.";
    public const string CaptureFailedNotification = "I couldn't capture that screen.";
    public const string EngineUnavailableNotification = "Windows OCR isn't available on this PC.";
    public const string LanguageUnavailableNotification = "Windows OCR needs a language pack. Add one in Windows Settings under Language, then try again.";
    public const string ReadFailedNotification = "I couldn't read the text on that screen.";
    public const string ClipboardFailedNotification = "I couldn't copy the text to the clipboard. The clipboard may be busy.";
    public const string CancelledNotification = "Screen reading cancelled.";
    public const string ScreenUnavailableNotification = "That screen is no longer available. Try again.";
    public const string ActiveWindowUnavailableNotification = "There's no active window to read. Try again.";
    public const string NoSourcesNotification = "I couldn't find a screen to read.";
    public const string DialogUnavailableNotification = "I couldn't show the recognized text.";
    public const string PromptFailedNotification = "I couldn't show the screen reading options.";
    public const string ScreenListFailedNotification = "I couldn't list the screens. Try again.";
    public const string DryRunReadNotification = "Screen reading planned (dry run).";
    public const string DryRunCopyNotification = "Screen text copy planned (dry run).";

    public const string ReadResult = "Read screen text";
    public const string CopyResult = "Screen text copied";
    public const string CancelledResult = "Screen reading cancelled";
    public const string NoTextResult = "No text found on screen";
    public const string DryRunReadResult = "Screen reading planned (dry run)";
    public const string DryRunCopyResult = "Screen text copy planned (dry run)";
    public const string ScreenListFailedResult = "Couldn't list the screens";
    public const string PromptFailedResult = "Screen reading prompt failed";
    public const string ScreenUnavailableResult = "That screen is no longer available";
    public const string ActiveWindowUnavailableResult = "No active window to read";
    public const string NoSourcesResult = "Couldn't find a screen to read";
    public const string CaptureFailedResult = "Couldn't capture the screen";
    public const string LanguageUnavailableResult = "Screen reading unavailable (language pack needed)";
    public const string EngineUnavailableResult = "Screen reading unavailable";
    public const string OcrFailedResult = "Couldn't read the screen text";
    public const string ClipboardFailedResult = "Couldn't copy screen text";
    public const string DialogUnavailableResult = "Couldn't show screen text";
}
