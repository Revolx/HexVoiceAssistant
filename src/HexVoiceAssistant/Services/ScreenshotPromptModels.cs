using System.Windows.Forms;

namespace HexVoiceAssistant;

internal sealed record ScreenshotPromptScreen(int Index, string Label, bool IsPrimary, int Width, int Height);

internal sealed record ScreenshotPromptRequest(
    IReadOnlyList<ScreenshotPromptScreen> Screens,
    bool ShareXAvailable,
    string? ShareXPath,
    CancellationToken Token = default);

internal enum ScreenshotPromptChoiceKind { Cancel, Screen, AllMonitors, ShareX }

internal sealed record ScreenshotPromptChoice(ScreenshotPromptChoiceKind Kind, int ScreenIndex = -1, bool CopyToClipboard = false)
{
    public static ScreenshotPromptChoice Cancelled { get; } = new(ScreenshotPromptChoiceKind.Cancel);
    public static ScreenshotPromptChoice AllMonitors { get; } = new(ScreenshotPromptChoiceKind.AllMonitors);
    public static ScreenshotPromptChoice ShareX { get; } = new(ScreenshotPromptChoiceKind.ShareX);
    public static ScreenshotPromptChoice ForScreen(int index, bool copyToClipboard = false) => new(ScreenshotPromptChoiceKind.Screen, index, copyToClipboard);
}

/// <summary>Persisted screenshot preferences ("Built-in" default or "ShareX"; ask-before-capture default on).</summary>
internal static class ScreenshotSettings
{
    public const string BuiltIn = "Built-in";
    public const string ShareX = "ShareX";

    public static string NormalizeTool(string? value) =>
        string.Equals((value ?? string.Empty).Trim(), ShareX, StringComparison.OrdinalIgnoreCase) ? ShareX : BuiltIn;

    public static bool IsShareX(string? value) => NormalizeTool(value) == ShareX;
}

internal sealed record ScreenshotPreferences(string Tool, bool AskWhatToCapture)
{
    public static ScreenshotPreferences Default { get; } = new(ScreenshotSettings.BuiltIn, true);
    public bool UseShareX => ScreenshotSettings.IsShareX(Tool);

    public static ScreenshotPreferences FromSettings(AppSettings settings) =>
        new(ScreenshotSettings.NormalizeTool(settings.ScreenshotTool), settings.ScreenshotAskWhatToCapture);
}

/// <summary>Builds the prompt's screen list in OS Screen.AllScreens order (1-based labels, primary marker, physical bounds).</summary>
internal static class ScreenshotEnvironment
{
    public static IReadOnlyList<ScreenshotPromptScreen> GetScreens()
    {
        try
        {
            var screens = Screen.AllScreens;
            var list = new List<ScreenshotPromptScreen>();
            for (var index = 0; index < screens.Length; index++)
            {
                var bounds = screens[index].Bounds;
                var primary = screens[index].Primary;
                var label = "Screen " + (index + 1) + (primary ? " (Primary)" : string.Empty) + " - " + bounds.Width + " x " + bounds.Height;
                list.Add(new ScreenshotPromptScreen(index, label, primary, bounds.Width, bounds.Height));
            }
            return list;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            return Array.Empty<ScreenshotPromptScreen>();
        }
    }
}

/// <summary>
/// Finds ShareX for the prompt's ShareX button and direct ShareX voice phrases. HEXVOICE_E2E_SHAREX_PATH overrides
/// detection for harnesses (authoritative: a missing override file means unavailable, never fall back to a real install).
/// </summary>
internal static class ShareXSupport
{
    public const string PathVariable = "HEXVOICE_E2E_SHAREX_PATH";

    public static string? FindExecutable()
    {
        var overridden = Environment.GetEnvironmentVariable(PathVariable);
        if (!string.IsNullOrWhiteSpace(overridden))
        {
            try { return File.Exists(overridden) ? overridden : null; }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException) { return null; }
        }

        var candidates = new List<string>();
        try
        {
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (!string.IsNullOrWhiteSpace(programFiles)) candidates.Add(Path.Combine(programFiles, "ShareX", "ShareX.exe"));
            var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (!string.IsNullOrWhiteSpace(programFilesX86)) candidates.Add(Path.Combine(programFilesX86, "ShareX", "ShareX.exe"));
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrWhiteSpace(localAppData)) candidates.Add(Path.Combine(localAppData, "ShareX", "ShareX.exe"));
        }
        catch (Exception ex) when (ex is PlatformNotSupportedException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
        foreach (var candidate in candidates)
        {
            try { if (File.Exists(candidate)) return candidate; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return null;
    }
}
