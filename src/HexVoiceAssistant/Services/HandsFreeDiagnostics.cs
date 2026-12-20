using System.Globalization;

namespace HexVoiceAssistant;

/// <summary>Which transient, privacy-safe wake diagnostic is being shown.</summary>
public enum HandsFreeWakeDiagnosticKind
{
    /// <summary>Speech was heard while passive but no wake phrase matched; the attempt was discarded.</summary>
    NoWake,
    /// <summary>The wake phrase matched and a command capture started.</summary>
    WakeHeard,
}

/// <summary>
/// Privacy-safe wake feedback: outcome plus the local time (and the configured wake phrase, which is a
/// setting). It never carries any pre-wake transcript text, so it is safe to show in the UI; the runner
/// never writes it to the activity log.
/// </summary>
public sealed record HandsFreeWakeDiagnostic(HandsFreeWakeDiagnosticKind Kind, string WakePhrase, DateTimeOffset AtLocal)
{
    public string Message => Kind == HandsFreeWakeDiagnosticKind.WakeHeard
        ? HandsFreeDiagnostics.FormatWakeHeard(AtLocal)
        : HandsFreeDiagnostics.FormatNoWake(WakePhrase, AtLocal);
}

/// <summary>Formatting and display timing for <see cref="HandsFreeWakeDiagnostic"/>.</summary>
public static class HandsFreeDiagnostics
{
    /// <summary>How long the "did not start with the wake phrase" notice stays on screen unless replaced or cleared.</summary>
    public static readonly TimeSpan NoWakeDisplayDuration = TimeSpan.FromSeconds(10);

    /// <summary>How long the positive "wake phrase heard" confirmation stays on screen.</summary>
    public static readonly TimeSpan WakeHeardDisplayDuration = TimeSpan.FromSeconds(4);

    public static TimeSpan DisplayDurationFor(HandsFreeWakeDiagnosticKind kind) =>
        kind == HandsFreeWakeDiagnosticKind.WakeHeard ? WakeHeardDisplayDuration : NoWakeDisplayDuration;

    /// <summary>
    /// "Heard speech, but it did not start with the wake phrase \"test\". Say it first, then your command. (08:18:54)"
    /// Only the configured wake phrase and the local time are included - never what the user actually said.
    /// </summary>
    public static string FormatNoWake(string wakePhrase, DateTimeOffset atLocal) =>
        "Heard speech, but it did not start with the wake phrase \"" + (wakePhrase ?? string.Empty).Trim() + "\". Say it first, then your command. (" + FormatTime(atLocal) + ")";

    public static string FormatWakeHeard(DateTimeOffset atLocal) =>
        "Wake phrase heard at " + FormatTime(atLocal) + ".";

    public static string FormatTime(DateTimeOffset value) =>
        value.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
}
