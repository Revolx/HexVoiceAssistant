using System.Drawing;
using Microsoft.Win32;

namespace HexVoiceAssistant;

public sealed record ThemeInfo(string Name, string Description, bool IsSystem = false);

public sealed class ThemePalette
{
    public required string Name { get; init; }
    public required bool IsDark { get; init; }
    public required Color WindowBackground { get; init; }
    public required Color SidebarBackground { get; init; }
    public required Color CardBackground { get; init; }
    public required Color CardBorder { get; init; }
    public required Color TextPrimary { get; init; }
    public required Color TextSecondary { get; init; }
    public required Color Accent { get; init; }
    public required Color AccentHover { get; init; }
    public required Color AccentPressed { get; init; }
    public required Color AccentText { get; init; }
    public required Color HeroBackground { get; init; }
    public required Color HeroBorder { get; init; }
    public required Color HoverBackground { get; init; }
    public required Color SelectedBackground { get; init; }
    public required Color Success { get; init; }
    public required Color Warning { get; init; }
    public required Color Danger { get; init; }
    public required Color Divider { get; init; }
    public required Color SecondaryButtonBackground { get; init; }
    public required Color SecondaryButtonHover { get; init; }
    public required Color SecondaryButtonText { get; init; }
    public required Color SwitchOff { get; init; }
    public required Color DisabledText { get; init; }
}

public static class ThemeCatalog
{
    private static Color Hex(int rgb) => Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);

    public static IReadOnlyList<ThemeInfo> Themes { get; } = new[]
    {
        new ThemeInfo("System", "Follows Windows", true),
        new ThemeInfo("Light", "Bright, clean, and clear"),
        new ThemeInfo("Dark", "Comfortable graphite"),
        new ThemeInfo("Midnight", "Deep navy focus"),
        new ThemeInfo("Ocean", "Cool teal glow"),
        new ThemeInfo("Forest", "Calm woodland green"),
        new ThemeInfo("Blossom", "Warm rose and plum"),
    };

    private static readonly ThemePalette LightPalette = new()
    {
        Name = "Light",
        IsDark = false,
        WindowBackground = Hex(0xF3F5FA),
        SidebarBackground = Hex(0xFFFFFF),
        CardBackground = Hex(0xFFFFFF),
        CardBorder = Hex(0xE2E7F1),
        TextPrimary = Hex(0x182234),
        TextSecondary = Hex(0x657187),
        Accent = Hex(0x3568E8),
        AccentHover = Hex(0x2B5AD4),
        AccentPressed = Hex(0x234CB8),
        AccentText = Hex(0xFFFFFF),
        HeroBackground = Hex(0xEAF1FF),
        HeroBorder = Hex(0xC8D8FF),
        HoverBackground = Hex(0xEEF3FB),
        SelectedBackground = Hex(0xE4ECFF),
        Success = Hex(0x1A9B63),
        Warning = Hex(0xA65E00),
        Danger = Hex(0xD14343),
        Divider = Hex(0xE6EBF3),
        SecondaryButtonBackground = Hex(0xEEF2F8),
        SecondaryButtonHover = Hex(0xE2E8F2),
        SecondaryButtonText = Hex(0x2C374B),
        SwitchOff = Hex(0xBEC8D9),
        DisabledText = Hex(0x9AA5B8),
    };

    private static readonly ThemePalette DarkPalette = new()
    {
        Name = "Dark",
        IsDark = true,
        WindowBackground = Hex(0x14171D),
        SidebarBackground = Hex(0x181C24),
        CardBackground = Hex(0x1F242E),
        CardBorder = Hex(0x2D3543),
        TextPrimary = Hex(0xF1F4FA),
        TextSecondary = Hex(0x9EA9BC),
        Accent = Hex(0x7E97FF),
        AccentHover = Hex(0x8EA6FF),
        AccentPressed = Hex(0x6B86F2),
        AccentText = Hex(0x0C1322),
        HeroBackground = Hex(0x1E2A42),
        HeroBorder = Hex(0x354A72),
        HoverBackground = Hex(0x252C38),
        SelectedBackground = Hex(0x2B3756),
        Success = Hex(0x4BD18E),
        Warning = Hex(0xFFB454),
        Danger = Hex(0xFF7D7D),
        Divider = Hex(0x2A303B),
        SecondaryButtonBackground = Hex(0x2A303B),
        SecondaryButtonHover = Hex(0x353C49),
        SecondaryButtonText = Hex(0xE7EDF9),
        SwitchOff = Hex(0x3B4453),
        DisabledText = Hex(0x6C7688),
    };

    private static readonly ThemePalette MidnightPalette = new()
    {
        Name = "Midnight",
        IsDark = true,
        WindowBackground = Hex(0x091323),
        SidebarBackground = Hex(0x0C172B),
        CardBackground = Hex(0x101D36),
        CardBorder = Hex(0x1E3155),
        TextPrimary = Hex(0xEDF4FF),
        TextSecondary = Hex(0x90A7CB),
        Accent = Hex(0x5CA9FF),
        AccentHover = Hex(0x75B7FF),
        AccentPressed = Hex(0x4793EC),
        AccentText = Hex(0x061425),
        HeroBackground = Hex(0x0F2748),
        HeroBorder = Hex(0x22477B),
        HoverBackground = Hex(0x14233E),
        SelectedBackground = Hex(0x19345E),
        Success = Hex(0x48D7A5),
        Warning = Hex(0xFFC857),
        Danger = Hex(0xFF8181),
        Divider = Hex(0x1B2A45),
        SecondaryButtonBackground = Hex(0x15243D),
        SecondaryButtonHover = Hex(0x1C304F),
        SecondaryButtonText = Hex(0xDCEAFF),
        SwitchOff = Hex(0x314869),
        DisabledText = Hex(0x667FA1),
    };

    private static readonly ThemePalette OceanPalette = new()
    {
        Name = "Ocean",
        IsDark = true,
        WindowBackground = Hex(0x06212A),
        SidebarBackground = Hex(0x082832),
        CardBackground = Hex(0x0B303B),
        CardBorder = Hex(0x174757),
        TextPrimary = Hex(0xE7F9F7),
        TextSecondary = Hex(0x8EB9B7),
        Accent = Hex(0x3DD4C6),
        AccentHover = Hex(0x57E1D4),
        AccentPressed = Hex(0x2DBEB1),
        AccentText = Hex(0x03201D),
        HeroBackground = Hex(0x0C3944),
        HeroBorder = Hex(0x1F5C69),
        HoverBackground = Hex(0x0D3641),
        SelectedBackground = Hex(0x10434C),
        Success = Hex(0x53E1A8),
        Warning = Hex(0xF4CA6D),
        Danger = Hex(0xFF8585),
        Divider = Hex(0x123F4B),
        SecondaryButtonBackground = Hex(0x0F3A45),
        SecondaryButtonHover = Hex(0x154753),
        SecondaryButtonText = Hex(0xDDF4F1),
        SwitchOff = Hex(0x2A5A66),
        DisabledText = Hex(0x6A9497),
    };

    private static readonly ThemePalette ForestPalette = new()
    {
        Name = "Forest",
        IsDark = true,
        WindowBackground = Hex(0x0D1A12),
        SidebarBackground = Hex(0x112218),
        CardBackground = Hex(0x15291D),
        CardBorder = Hex(0x243E2C),
        TextPrimary = Hex(0xEEF8ED),
        TextSecondary = Hex(0x9BB4A2),
        Accent = Hex(0x7CCA70),
        AccentHover = Hex(0x90DA85),
        AccentPressed = Hex(0x68B55D),
        AccentText = Hex(0x0B1A0B),
        HeroBackground = Hex(0x1A3323),
        HeroBorder = Hex(0x2E543A),
        HoverBackground = Hex(0x1A3022),
        SelectedBackground = Hex(0x1F3B28),
        Success = Hex(0x90E489),
        Warning = Hex(0xF3CD6F),
        Danger = Hex(0xFF8D8D),
        Divider = Hex(0x223A2B),
        SecondaryButtonBackground = Hex(0x1D3324),
        SecondaryButtonHover = Hex(0x253F2D),
        SecondaryButtonText = Hex(0xE6F6E4),
        SwitchOff = Hex(0x3A5B44),
        DisabledText = Hex(0x6F8979),
    };

    private static readonly ThemePalette BlossomPalette = new()
    {
        Name = "Blossom",
        IsDark = true,
        WindowBackground = Hex(0x1B1118),
        SidebarBackground = Hex(0x23151F),
        CardBackground = Hex(0x2B1A26),
        CardBorder = Hex(0x3F2939),
        TextPrimary = Hex(0xFFF1F8),
        TextSecondary = Hex(0xC7A3BA),
        Accent = Hex(0xFF7EB6),
        AccentHover = Hex(0xFF95C5),
        AccentPressed = Hex(0xE969A2),
        AccentText = Hex(0x2A0B19),
        HeroBackground = Hex(0x3B1A30),
        HeroBorder = Hex(0x5B2D4C),
        HoverBackground = Hex(0x352131),
        SelectedBackground = Hex(0x3E2238),
        Success = Hex(0x80E1BA),
        Warning = Hex(0xFFD27A),
        Danger = Hex(0xFF8D9E),
        Divider = Hex(0x3B2739),
        SecondaryButtonBackground = Hex(0x34222F),
        SecondaryButtonHover = Hex(0x402A39),
        SecondaryButtonText = Hex(0xFCEAF4),
        SwitchOff = Hex(0x55384B),
        DisabledText = Hex(0x8B7385),
    };

    public static string NormalizeName(string? name)
    {
        var match = Themes.FirstOrDefault(theme => string.Equals(theme.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase));
        return match?.Name ?? "System";
    }

    public static ThemePalette Resolve(string? name, bool systemPrefersDark)
    {
        return NormalizeName(name) switch
        {
            "Light" => LightPalette,
            "Dark" => DarkPalette,
            "Midnight" => MidnightPalette,
            "Ocean" => OceanPalette,
            "Forest" => ForestPalette,
            "Blossom" => BlossomPalette,
            _ => systemPrefersDark ? DarkPalette : LightPalette,
        };
    }

    public static bool SystemPrefersDark()
    {
        try
        {
            var value = Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme",
                1);
            if (value is int intValue) return intValue == 0;
            return string.Equals(value?.ToString(), "0", StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }
}
