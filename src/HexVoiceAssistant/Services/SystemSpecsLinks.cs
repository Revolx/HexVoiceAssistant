using System.Diagnostics;
using System.Globalization;

namespace HexVoiceAssistant;

/// <summary>Fixed vendor info for a GPU vendor (driver page URL + the vendor's own update app).</summary>
internal sealed record GpuVendorInfo(string Key, string Name, string Url, string AppName);

/// <summary>Motherboard vendor support target: a known fixed support URL, or a Bing search for unknown vendors.</summary>
internal sealed record BoardVendorInfo(string Name, string Url, bool IsKnownVendor);

/// <summary>
/// The only link targets the System specs dialog may open. Vendor/board URLs are fixed constants; the unknown-board
/// fallback is a fixed Bing search prefix with the board text URL-encoded. Everything else is rejected.
/// </summary>
internal static class SystemSpecsLinks
{
    public const string WindowsUpdateUri = "ms-settings:windowsupdate";
    public const string SearchPrefix = "https://www.bing.com/search?q=";
    public const string OpenUrlDryRunEnv = "HEXVOICE_E2E_OPEN_URL_DRY_RUN";
    public const string OpenUrlDryRunLogPrefix = "OPEN_URL_DRY_RUN url=";

    public static readonly GpuVendorInfo Nvidia = new("nvidia", "NVIDIA", "https://www.nvidia.com/en-us/geforce/drivers/", "NVIDIA App");
    public static readonly GpuVendorInfo Amd = new("amd", "AMD", "https://www.amd.com/en/support", "AMD Software: Adrenalin Edition");
    public static readonly GpuVendorInfo Intel = new("intel", "Intel", "https://www.intel.com/content/www/us/en/download-center/home.html", "Intel Driver & Support Assistant (DSA)");

    private static readonly (string Needle, string Name, string Url)[] BoardVendors =
    {
        ("micro-star", "MSI", "https://www.msi.com/support"),
        ("msi", "MSI", "https://www.msi.com/support"),
        ("asustek", "ASUS", "https://www.asus.com/support/"),
        ("asus", "ASUS", "https://www.asus.com/support/"),
        ("gigabyte", "Gigabyte", "https://www.gigabyte.com/Support"),
        ("asrock", "ASRock", "https://www.asrock.com/support/index.asp"),
        ("evga", "EVGA", "https://www.evga.com/support/"),
        ("biostar", "Biostar", "https://www.biostar.com.tw/app/en/support/"),
        ("dell", "Dell", "https://www.dell.com/support"),
        ("hewlett", "HP", "https://support.hp.com"),
        ("lenovo", "Lenovo", "https://support.lenovo.com"),
        ("acer", "Acer", "https://www.acer.com/support"),
        ("surface", "Microsoft Surface", "https://support.microsoft.com/surface"),
    };

    private static readonly HashSet<string> FixedUrls = new(StringComparer.OrdinalIgnoreCase)
    {
        Nvidia.Url, Amd.Url, Intel.Url,
        "https://www.msi.com/support", "https://www.asus.com/support/", "https://www.gigabyte.com/Support",
        "https://www.asrock.com/support/index.asp", "https://www.evga.com/support/", "https://www.biostar.com.tw/app/en/support/",
        "https://www.dell.com/support", "https://support.hp.com", "https://support.lenovo.com", "https://www.acer.com/support",
        "https://support.microsoft.com/surface",
    };

    /// <summary>Detects the GPU vendor from the adapter name and/or provider (NVIDIA, AMD, Intel); null when unknown.</summary>
    public static GpuVendorInfo? GpuVendorFor(string? adapterName, string? providerName = null)
    {
        var text = ((adapterName ?? string.Empty) + " " + (providerName ?? string.Empty)).ToLowerInvariant();
        if (text.Contains("nvidia", StringComparison.Ordinal) || text.Contains("geforce", StringComparison.Ordinal)) return Nvidia;
        if (text.Contains("advanced micro devices", StringComparison.Ordinal) || text.Contains("amd", StringComparison.Ordinal) || text.Contains("radeon", StringComparison.Ordinal)) return Amd;
        if (text.Contains("intel", StringComparison.Ordinal)) return Intel;
        return null;
    }

    public static string GpuDriverPageName(GpuVendorInfo vendor) => vendor.Name + " driver page";

    /// <summary>Maps a snapshot motherboard string to a vendor support URL; unknown vendors fall back to a fixed Bing search.</summary>
    public static BoardVendorInfo BoardVendorFor(string? motherboard)
    {
        var raw = (motherboard ?? string.Empty).Trim();
        var lower = raw.ToLowerInvariant();
        if (lower.Length > 0)
        {
            foreach (var (needle, name, url) in BoardVendors)
            {
                if (needle == "msi" || needle == "asus")
                {
                    // Short names must be a token, so "asus" does not match inside an unrelated word.
                    if (!ContainsToken(lower, needle)) continue;
                }
                else if (!lower.Contains(needle, StringComparison.Ordinal))
                {
                    continue;
                }
                return new BoardVendorInfo(name, url, true);
            }
        }
        var first = raw.Split('·', 2)[0].Trim();
        if (first.Length == 0) first = "your motherboard";
        var query = raw.Length > 0 ? raw + " BIOS support" : "motherboard BIOS update support";
        return new BoardVendorInfo(first, SearchPrefix + Uri.EscapeDataString(query), false);
    }

    public static string BoardSupportLinkName(BoardVendorInfo vendor) =>
        vendor.IsKnownVendor ? vendor.Name + " support page" : "Search for motherboard support";

    private static bool ContainsToken(string text, string token)
    {
        var index = 0;
        while ((index = text.IndexOf(token, index, StringComparison.Ordinal)) >= 0)
        {
            var before = index == 0 || !char.IsLetterOrDigit(text[index - 1]);
            var after = index + token.Length >= text.Length || !char.IsLetterOrDigit(text[index + token.Length]);
            if (before && after) return true;
            index += token.Length;
        }
        return false;
    }

    public static bool IsAllowedTarget(string? target)
    {
        if (string.IsNullOrWhiteSpace(target)) return false;
        var value = target.Trim();
        if (string.Equals(value, WindowsUpdateUri, StringComparison.OrdinalIgnoreCase)) return true;
        if (FixedUrls.Contains(value)) return true;
        if (value.StartsWith(SearchPrefix, StringComparison.Ordinal))
            return value.Length > SearchPrefix.Length && value.Length <= 512;
        return false;
    }

    /// <summary>Dry-run mode for quiet harnesses: only logs OPEN_URL_DRY_RUN url=... and never opens a browser/settings page.</summary>
    public static bool IsDryRun
    {
        get
        {
            try
            {
                return UiTestMode.Quiet ||
                       string.Equals(Environment.GetEnvironmentVariable(OpenUrlDryRunEnv), "1", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return true;
            }
        }
    }

    /// <summary>Opens an allowlisted link (or ms-settings:windowsupdate), or logs it in dry-run mode. Never throws.</summary>
    public static bool TryOpen(string? target, out string error)
    {
        error = string.Empty;
        var value = (target ?? string.Empty).Trim();
        if (!IsAllowedTarget(value))
        {
            error = "That link isn't allowlisted.";
            return false;
        }
        if (IsDryRun)
        {
            try { AppLog.Info(OpenUrlDryRunLogPrefix + value); } catch { }
            return true;
        }
        try
        {
            Process.Start(new ProcessStartInfo(value) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            error = "Couldn't open the link: " + Shorten(ex.Message, 120);
            return false;
        }
    }

    private static string Shorten(string? text, int max)
    {
        var value = (text ?? string.Empty).Trim();
        if (value.Length <= max) return value;
        return value[..(max - 1)] + "\u2026";
    }
}
