namespace HexVoiceAssistant;

/// <summary>
/// 0.55: shared guards for non-fatal UI failures (icon loading, Commands row building/painting, page switching).
/// A failure in one row or one paint must never take down the page switch or the message loop: the details are
/// logged as type + a bounded single-line message (never the raw exception text, which can contain paths) and a
/// safe fallback is used instead. Programming errors are still logged, not swallowed silently.
/// </summary>
internal static class UiResilience
{
    /// <summary>True for exceptions a UI boundary should contain: anything except process-fatal conditions.
    /// OutOfMemory / StackOverflow / AccessViolation are left to the runtime rather than masked as a UI glitch.</summary>
    public static bool IsNonFatal(Exception ex) =>
        ex is not OutOfMemoryException and not StackOverflowException and not AccessViolationException;

    /// <summary>Exception type name only (for COMMAND_ICON_FALLBACK logs: no paths, messages or user data).</summary>
    public static string TypeName(Exception ex) => ex.GetType().Name;

    /// <summary>Type + single-line message, bounded so a large exception message cannot flood the activity log.</summary>
    public static string Describe(Exception ex)
    {
        try
        {
            var message = (ex.Message ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (message.Length > 300) message = message[..297] + "...";
            return message.Length == 0 ? ex.GetType().Name : ex.GetType().Name + ": " + message;
        }
        catch
        {
            return "Exception";
        }
    }
}
