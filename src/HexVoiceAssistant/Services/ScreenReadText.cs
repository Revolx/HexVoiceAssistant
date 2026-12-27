using System.Globalization;
using System.Text;

namespace HexVoiceAssistant;

/// <summary>
/// Pure text normalization and summary helpers for on-device screen reading (OCR). Recognized text is only ever
/// displayed or copied; these helpers never log it. Lines are trimmed, horizontal whitespace is collapsed to single
/// spaces and blank OCR lines are dropped, while real line breaks are kept (joined with '\n').
/// </summary>
internal static class ScreenReadText
{
    public static string Normalize(IEnumerable<string?>? lines)
    {
        if (lines is null) return string.Empty;
        var output = new StringBuilder();
        foreach (var raw in lines)
        {
            if (string.IsNullOrEmpty(raw)) continue;
            var line = new StringBuilder();
            foreach (var ch in raw)
            {
                if (ch is '\r' or '\n')
                {
                    AppendLine(output, line);
                    continue;
                }
                if (char.IsWhiteSpace(ch))
                {
                    if (line.Length > 0 && line[^1] != ' ') line.Append(' ');
                    continue;
                }
                line.Append(ch);
            }
            AppendLine(output, line);
        }
        return output.ToString();
    }

    private static void AppendLine(StringBuilder output, StringBuilder line)
    {
        var text = line.ToString().Trim();
        line.Clear();
        if (text.Length == 0) return;
        if (output.Length > 0) output.Append('\n');
        output.Append(text);
    }

    public static int CountLines(string? text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        var count = 1;
        foreach (var ch in text)
            if (ch == '\n') count++;
        return count;
    }

    /// <summary>Dialog subtitle: "&lt;source&gt; \u00B7 N lines \u00B7 M characters" (source omitted when blank).</summary>
    public static string Summary(string? sourceLabel, int lineCount, int charCount)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(sourceLabel)) parts.Add(sourceLabel.Trim());
        parts.Add(lineCount.ToString(CultureInfo.InvariantCulture) + (lineCount == 1 ? " line" : " lines"));
        parts.Add(charCount.ToString(CultureInfo.InvariantCulture) + (charCount == 1 ? " character" : " characters"));
        return string.Join(" \u00B7 ", parts);
    }
}
