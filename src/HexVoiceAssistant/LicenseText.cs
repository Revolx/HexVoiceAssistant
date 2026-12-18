using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace HexVoiceAssistant;

internal static class LicenseText
{
    public const string ResourceName = "HexVoiceAssistant.LICENSE";
    private const string Fallback = "The license text could not be loaded. See the LICENSE file in the repository.";

    private static readonly string Raw = LoadRaw();

    public static string Version { get; } = ParseVersion(Raw);

    public static string Fingerprint { get; } = ComputeFingerprint(Raw);

    public static string DisplayText { get; } = FormatForDisplay(Raw);

    public static bool IsAccepted(string? fingerprint) =>
        !string.IsNullOrWhiteSpace(fingerprint) &&
        string.Equals(fingerprint.Trim(), Fingerprint, StringComparison.OrdinalIgnoreCase);

    internal static string Normalize(string raw) => raw.Replace("\r\n", "\n").Replace('\r', '\n').Trim();

    private static string LoadRaw()
    {
        try
        {
            using var stream = typeof(LicenseText).Assembly.GetManifestResourceStream(ResourceName);
            if (stream is null) return Fallback;
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch
        {
            return Fallback;
        }
    }

    private static string ParseVersion(string raw)
    {
        var heading = raw.Replace("\r\n", "\n").Replace('\r', '\n')
            .Split('\n')
            .Select(line => line.Trim())
            .FirstOrDefault(line => line.StartsWith("# ", StringComparison.Ordinal));
        if (heading is null) return "1.0.0";

        var match = Regex.Match(heading, @"License\s+([0-9]+(?:\.[0-9]+)*)");
        return match.Success ? match.Groups[1].Value : "1.0.0";
    }

    private static string ComputeFingerprint(string raw)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(Normalize(raw)));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private static string FormatForDisplay(string raw)
    {
        // Present the embedded Markdown license as clean plain text for on-screen reading.
        var normalized = raw.Replace("\r\n", "\n").Replace('\r', '\n');
        var builder = new StringBuilder();
        foreach (var sourceLine in normalized.Split('\n'))
        {
            var line = sourceLine.TrimEnd();
            var content = line.TrimStart();
            if (content.StartsWith("#", StringComparison.Ordinal))
            {
                line = content.TrimStart('#').TrimStart();
            }
            else if (content.StartsWith(">", StringComparison.Ordinal))
            {
                line = content[1..].TrimStart();
            }

            if (line.StartsWith("- ", StringComparison.Ordinal)) line = "• " + line[2..];
            line = line.Replace("**", string.Empty, StringComparison.Ordinal);
            line = Regex.Replace(line, @"\[([^\]]+)\]\([^)]+\)", "$1");
            builder.AppendLine(line);
        }

        return builder.ToString().TrimEnd() + Environment.NewLine;
    }
}
