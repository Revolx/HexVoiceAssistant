using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace HexVoiceAssistant;

/// <summary>
/// 0.55: pure IPv4/IPv6 preview helpers: IPv6 collection filtering plus the exact text the read-only Network
/// addresses dialog shows and copies. Addresses are never logged anywhere; the preview only logs counts.
/// </summary>
internal static class NetworkAddresses
{
    public const string WindowTitle = "Network addresses - Hex Voice Assistant";
    public const string Heading = "Network addresses";
    public const string Subtitle = "Local addresses only — never logged or uploaded; nothing is sent.";
    public const string IPv4SectionTitle = "IPv4 addresses";
    public const string IPv6SectionTitle = "IPv6 addresses";
    public const string NoIPv4 = "No active IPv4 address";
    public const string NoIPv6 = "No active IPv6 address";
    public const string LinkLocalSuffix = " (link-local)";
    public const string CopyAllLabel = "Copy all";
    public const string CloseLabel = "Close";
    public const string CopyRowLabel = "Copy";
    public const string CopyAllStatus = "Copied all network addresses.";
    public const string CopyFailedStatus = "Couldn't copy to the clipboard.";
    public const string ReadyStatus = "Read-only preview. Addresses stay on this PC.";

    /// <summary>True for an IPv6 link-local address (fe80::/10), with or without a %scope suffix.</summary>
    public static bool IsLinkLocal(string? address)
    {
        var text = (address ?? string.Empty).Trim();
        if (text.Length == 0) return false;
        var percent = text.IndexOf('%');
        if (percent >= 0) text = text.Substring(0, percent);
        if (!IPAddress.TryParse(text, out var parsed)) return false;
        return parsed.AddressFamily == AddressFamily.InterNetworkV6 && parsed.IsIPv6LinkLocal;
    }

    /// <summary>
    /// True when an IPv6 address belongs in the preview: global unicast (2000::/3), unique local (fc00::/7) or
    /// link-local (fe80::/10). Loopback, multicast, unspecified and other reserved ranges are excluded.
    /// </summary>
    public static bool IsUsableIPv6(IPAddress? address)
    {
        if (address is null || address.AddressFamily != AddressFamily.InterNetworkV6) return false;
        if (IPAddress.IsLoopback(address) || address.IsIPv6Multicast) return false;
        var bytes = address.GetAddressBytes();
        if (bytes.Length != 16) return false;
        if (address.IsIPv6LinkLocal) return true; // fe80::/10
        if ((bytes[0] & 0xFE) == 0xFC) return true; // fc00::/7 unique local
        return (bytes[0] & 0xE0) == 0x20; // 2000::/3 global unicast
    }

    /// <summary>Trims, drops blanks, de-duplicates and ordinally sorts an address list (null-safe).</summary>
    public static IReadOnlyList<string> Clean(IEnumerable<string>? addresses)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (addresses is not null)
        {
            foreach (var address in addresses)
            {
                var trimmed = (address ?? string.Empty).Trim();
                if (trimmed.Length > 0) seen.Add(trimmed);
            }
        }
        var list = seen.ToList();
        list.Sort(StringComparer.Ordinal);
        return list;
    }

    /// <summary>Filters a raw IPv6 enumeration down to the usable addresses (deduped, ordinally sorted).</summary>
    public static IReadOnlyList<string> SelectIPv6(IEnumerable<IPAddress>? addresses)
    {
        var list = new List<string>();
        if (addresses is not null)
        {
            foreach (var address in addresses)
            {
                if (!IsUsableIPv6(address)) continue;
                var text = address.ToString();
                if (!list.Contains(text, StringComparer.Ordinal)) list.Add(text);
            }
        }
        list.Sort(StringComparer.Ordinal);
        return list;
    }

    /// <summary>One displayed/copied address row: the address, with a clear mark for link-local IPv6 addresses.</summary>
    public static string DisplayLine(string? address)
    {
        var text = (address ?? string.Empty).Trim();
        if (text.Length == 0) return string.Empty;
        return IsLinkLocal(text) ? text + LinkLocalSuffix : text;
    }

    /// <summary>The plain-text payload of "Copy all": both family sections, including the empty-state notes.</summary>
    public static string BuildCopyAllText(IReadOnlyList<string>? ipv4, IReadOnlyList<string>? ipv6)
    {
        var four = Clean(ipv4);
        var six = Clean(ipv6);
        var lines = new List<string> { IPv4SectionTitle };
        if (four.Count == 0) lines.Add(NoIPv4);
        else foreach (var address in four) lines.Add(DisplayLine(address));
        lines.Add(string.Empty);
        lines.Add(IPv6SectionTitle);
        if (six.Count == 0) lines.Add(NoIPv6);
        else foreach (var address in six) lines.Add(DisplayLine(address));
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>Counts-only log written when the user opens the preview. Never contains an address.</summary>
    public static string BuildOpenedLog(int ipv4Count, int ipv6Count) =>
        "IP_PREVIEW_OPENED: ipv4=" + ipv4Count.ToString(CultureInfo.InvariantCulture) +
        "; ipv6=" + ipv6Count.ToString(CultureInfo.InvariantCulture);

}
