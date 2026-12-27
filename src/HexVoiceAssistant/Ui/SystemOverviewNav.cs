using System.Globalization;

namespace HexVoiceAssistant;

/// <summary>
/// 0.55: pure planning helpers for the clickable Live overview. Keeps the tile-to-section mapping, the
/// "scroll the section near the top" arithmetic and the metadata-only jump log formats unit-testable without
/// building the page.
/// </summary>
internal static class SystemOverviewNav
{
    public const string SystemPage = "System";
    public const string CpuSource = "cpu";
    public const string MemorySource = "memory";
    public const string GpuSource = "gpu";
    public const string DiskSource = "disk";
    public const string BrightnessSource = "brightness";
    public const string QuickControlsTarget = "Quick controls";

    /// <summary>Vertical inset (px) that keeps a jumped-to card just below the top edge so it is clearly in view.</summary>
    public const int SectionTopPadding = 10;

    /// <summary>
    /// Maps a Live overview KPI caption to its jump source key. "Disk activity" is the painted tile caption; "Disk"
    /// is accepted as well so the helper stays forgiving for callers and tests.
    /// </summary>
    public static string SourceForCaption(string? caption) => (caption ?? string.Empty).Trim() switch
    {
        "CPU" => CpuSource,
        "Memory" => MemorySource,
        "GPU" => GpuSource,
        "Disk" or "Disk activity" => DiskSource,
        _ => string.Empty,
    };

    /// <summary>Log/readable target name for a jump source; mirrors the required SYSTEM_JUMP target field.</summary>
    public static string TargetForSource(string? source) => (source ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        CpuSource => "CPU",
        MemorySource => "Memory",
        GpuSource => "GPU",
        DiskSource => "Disk",
        BrightnessSource => QuickControlsTarget,
        _ => string.Empty,
    };

    public static string TargetForCaption(string? caption) => TargetForSource(SourceForCaption(caption));

    /// <summary>Accessible action hint appended to a KPI tile's description, e.g. " Opens the CPU section.".</summary>
    public static string DescribeAction(string? caption)
    {
        var target = TargetForCaption(caption);
        return target.Length == 0 ? string.Empty : " Opens the " + target + " section.";
    }

    /// <summary>
    /// Scroll destination that puts <paramref name="cardContentTop"/> near the top of the viewport (10 px inset),
    /// clamped to the page's scrollable range. Clicking a tile always brings its section near the top, not only when
    /// the card is completely off-screen.
    /// </summary>
    public static int JumpScrollTarget(int cardContentTop, int contentHeight, int viewportHeight)
    {
        var maxScroll = Math.Max(0, contentHeight - Math.Max(0, viewportHeight));
        return Math.Clamp(cardContentTop - SectionTopPadding, 0, maxScroll);
    }

    /// <summary>The required jump log line. Metadata only (targets/offsets), never readings or addresses.</summary>
    public static string BuildJumpLog(string source, int fromOffset, int toOffset)
    {
        var key = (source ?? string.Empty).Trim().ToLowerInvariant();
        var target = TargetForSource(key);
        return "SYSTEM_JUMP: source=" + key + "; target=" + target + "; from=" + fromOffset.ToString(CultureInfo.InvariantCulture) +
               "; to=" + toOffset.ToString(CultureInfo.InvariantCulture) + "; page=" + SystemPage;
    }

    /// <summary>Metadata-only companion log confirming which card received the short accent highlight.</summary>
    public static string BuildHighlightLog(string target, int durationMs) =>
        "SYSTEM_JUMP_HIGHLIGHT: target=" + target + "; durationMs=" + durationMs.ToString(CultureInfo.InvariantCulture);
}
