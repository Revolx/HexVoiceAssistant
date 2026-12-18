using System.Text.RegularExpressions;

namespace HexVoiceAssistant;

public static class VoiceCommandText
{
    private static readonly Regex NonAlphanumeric = new(@"[^a-z0-9\s]", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex WakeWord = new(@"^(?:hey computer|okay computer|ok computer|computer)\s+", RegexOptions.Compiled);
    private static readonly Regex PoliteLeadIn = new(@"^(?:(?:please|can you|could you|would you|i want you to|i need you to)\s+)+", RegexOptions.Compiled);
    private static readonly Regex TrailingPlease = new(@"(?:\s+please)+$", RegexOptions.Compiled);
    private static readonly Regex TrailingRequestSoftener = new(@"(?:\s+(?:for me|please))+$", RegexOptions.Compiled);

    public static string Normalize(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var lowered = value.ToLowerInvariant().Replace("&", " and ");
        var stripped = NonAlphanumeric.Replace(lowered, " ");
        return Whitespace.Replace(stripped, " ").Trim();
    }

    public static string PrepareCommandText(string? transcript)
    {
        var text = Normalize(transcript);
        text = WakeWord.Replace(text, string.Empty);
        text = PoliteLeadIn.Replace(text, string.Empty);
        text = TrailingPlease.Replace(text, string.Empty);
        return text.Trim();
    }

    public static string CleanRequestedTarget(string value)
    {
        var target = TrailingRequestSoftener.Replace(value, string.Empty);
        return target.Trim();
    }
}
