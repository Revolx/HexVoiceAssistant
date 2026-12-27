using System.Text;

namespace HexVoiceAssistant;

/// <summary>One session's read-back state used for the per-app summary wording and metadata log.</summary>
internal sealed record AppVolumeReading(int Percent, bool Muted);

/// <summary>
/// 0.53 pure summaries/messages for per-app volume. One session (or every session in agreement) gets the
/// simple "Chrome volume is 30%." / "Chrome is muted (30%)." wording; a multi-session app whose sessions disagree
/// lists each read-back value so the user hears what really happened (never just what was requested).
/// </summary>
internal static class AppAudioText
{
    public const string AllAudioDisplay = "All audio";
    public const string PartialNote = " Some audio sessions didn't respond.";

    public static string SanitizeName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var builder = new StringBuilder(value.Length);
        foreach (var character in value) builder.Append(char.IsControl(character) ? ' ' : character);
        var text = string.Join(" ", builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim();
        if (text.Length > 60) text = text[..60].TrimEnd();
        return text;
    }

    public static IReadOnlyList<AppVolumeReading> FromSessions(IEnumerable<AppAudioSession> sessions) =>
        sessions.Select(session => new AppVolumeReading(Math.Clamp(session.Percent, 0, 100), session.Muted)).ToArray();

    public static IReadOnlyList<AppVolumeReading> Normalize(IReadOnlyList<AppVolumeReading> readings) =>
        readings.Select(reading => reading with { Percent = Math.Clamp(reading.Percent, 0, 100) }).ToArray();

    public static bool IsUniform(IReadOnlyList<AppVolumeReading> readings) =>
        readings.Count > 0 && readings.All(reading => reading.Percent == readings[0].Percent && reading.Muted == readings[0].Muted);

    /// <summary>Spoken/notification summary of the actual read-back state.</summary>
    public static string NotifySummary(string display, IReadOnlyList<AppVolumeReading> readings)
    {
        var name = DisplayName(display);
        if (readings.Count == 0) return name + " has no audio sessions.";
        var normalized = Normalize(readings);
        if (IsUniform(normalized))
        {
            var only = normalized[0];
            return only.Muted
                ? name + " is muted (" + only.Percent + "%)."
                : name + " volume is " + only.Percent + "%.";
        }
        return name + " volume: " + FormatParts(normalized) + ".";
    }

    /// <summary>Short Activity-history result for the same read-back state.</summary>
    public static string HistorySummary(string display, IReadOnlyList<AppVolumeReading> readings)
    {
        var name = DisplayName(display);
        if (readings.Count == 0) return name + " has no audio sessions";
        var normalized = Normalize(readings);
        if (IsUniform(normalized))
        {
            var only = normalized[0];
            return only.Muted
                ? name + " muted (" + only.Percent + "%)"
                : name + " volume " + only.Percent + "%";
        }
        return name + " volume " + FormatParts(normalized);
    }

    /// <summary>Metadata-only log fields: app name, session count and the read-back values, e.g. "percent=50 muted=False".</summary>
    public static string LogAttributes(IReadOnlyList<AppVolumeReading> readings)
    {
        var normalized = Normalize(readings);
        if (IsUniform(normalized))
        {
            return "percent=" + normalized[0].Percent.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                   " muted=" + (normalized[0].Muted ? "True" : "False");
        }
        var percents = string.Join(",", normalized.Select(reading => reading.Percent.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        var muted = string.Join(",", normalized.Select(reading => reading.Muted ? "True" : "False"));
        return "percent=" + percents + " muted=" + muted;
    }

    private static string DisplayName(string display)
    {
        var name = SanitizeName(display);
        return name.Length == 0 ? "App" : name;
    }

    private static string FormatParts(IReadOnlyList<AppVolumeReading> readings) =>
        string.Join(", ", readings.Select(reading => reading.Percent + "%" + (reading.Muted ? " (muted)" : string.Empty)));
}
