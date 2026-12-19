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
        new ThemeInfo("Dark", "Calm near-black focus"),
        new ThemeInfo("Midnight", "Deep navy focus"),
        new ThemeInfo("Ocean", "Cool teal glow"),
        new ThemeInfo("Forest", "Calm woodland green"),
        new ThemeInfo("Blossom", "Warm rose and plum"),
    };

    private static readonly ThemePalette LightPalette = new()
    {
        Name = "Light",
        IsDark = false,
        WindowBackground = Hex(0xF4F5F7),
        SidebarBackground = Hex(0xFCFCFD),
        CardBackground = Hex(0xFFFFFF),
        CardBorder = Hex(0xE4E6EA),
        TextPrimary = Hex(0x17181B),
        TextSecondary = Hex(0x5F636C),
        Accent = Hex(0x2F66E0),
        AccentHover = Hex(0x295CD0),
        AccentPressed = Hex(0x234EB8),
        AccentText = Hex(0xFFFFFF),
        HeroBackground = Hex(0xF0F5FF),
        HeroBorder = Hex(0xD6E2FA),
        HoverBackground = Hex(0xF0F2F5),
        SelectedBackground = Hex(0xEAF1FF),
        Success = Hex(0x157F55),
        Warning = Hex(0x9A5B00),
        Danger = Hex(0xC63C3C),
        Divider = Hex(0xE9EBEF),
        SecondaryButtonBackground = Hex(0xF1F2F4),
        SecondaryButtonHover = Hex(0xE5E7EB),
        SecondaryButtonText = Hex(0x24262B),
        SwitchOff = Hex(0xC8CBD2),
        DisabledText = Hex(0x8D919B),
    };

    // The default dark palette: near-black neutral surfaces stacked in soft elevation steps, hairline
    // borders, one airy blue accent (used for primary actions, focus, and soft selection tints only).
    private static readonly ThemePalette DarkPalette = new()
    {
        Name = "Dark",
        IsDark = true,
        WindowBackground = Hex(0x0E0F12),
        SidebarBackground = Hex(0x121316),
        CardBackground = Hex(0x18191D),
        CardBorder = Hex(0x282A30),
        TextPrimary = Hex(0xF3F4F6),
        TextSecondary = Hex(0xA4A8B2),
        Accent = Hex(0x7FAEFF),
        AccentHover = Hex(0x94BCFF),
        AccentPressed = Hex(0x6B9CF5),
        AccentText = Hex(0x0B1424),
        HeroBackground = Hex(0x151A24),
        HeroBorder = Hex(0x2A3446),
        HoverBackground = Hex(0x1E2025),
        SelectedBackground = Hex(0x1D2A3D),
        Success = Hex(0x5CD69E),
        Warning = Hex(0xF0BC68),
        Danger = Hex(0xF47F7F),
        Divider = Hex(0x23252B),
        SecondaryButtonBackground = Hex(0x212329),
        SecondaryButtonHover = Hex(0x2C2F36),
        SecondaryButtonText = Hex(0xEEF0F3),
        SwitchOff = Hex(0x3A3D45),
        DisabledText = Hex(0x70747E),
    };

    private static readonly ThemePalette MidnightPalette = new()
    {
        Name = "Midnight",
        IsDark = true,
        WindowBackground = Hex(0x080D17),
        SidebarBackground = Hex(0x0B1220),
        CardBackground = Hex(0x111A2B),
        CardBorder = Hex(0x1F2D47),
        TextPrimary = Hex(0xEDF2FB),
        TextSecondary = Hex(0x9AAACA),
        Accent = Hex(0x74B6FF),
        AccentHover = Hex(0x8AC4FF),
        AccentPressed = Hex(0x5CA3F2),
        AccentText = Hex(0x06111F),
        HeroBackground = Hex(0x0F1D34),
        HeroBorder = Hex(0x223A60),
        HoverBackground = Hex(0x17233A),
        SelectedBackground = Hex(0x1A2C4A),
        Success = Hex(0x57D9A9),
        Warning = Hex(0xF5C96A),
        Danger = Hex(0xFF8B8B),
        Divider = Hex(0x1B2A43),
        SecondaryButtonBackground = Hex(0x1A283F),
        SecondaryButtonHover = Hex(0x233552),
        SecondaryButtonText = Hex(0xDDE9FA),
        SwitchOff = Hex(0x324663),
        DisabledText = Hex(0x6C80A0),
    };

    private static readonly ThemePalette OceanPalette = new()
    {
        Name = "Ocean",
        IsDark = true,
        WindowBackground = Hex(0x061B21),
        SidebarBackground = Hex(0x08232B),
        CardBackground = Hex(0x0C2B34),
        CardBorder = Hex(0x17414C),
        TextPrimary = Hex(0xE8F7F5),
        TextSecondary = Hex(0x92B9B8),
        Accent = Hex(0x4ED7CB),
        AccentHover = Hex(0x6CE3D8),
        AccentPressed = Hex(0x3EC3B8),
        AccentText = Hex(0x04201E),
        HeroBackground = Hex(0x0C303A),
        HeroBorder = Hex(0x1D4E5A),
        HoverBackground = Hex(0x0E3540),
        SelectedBackground = Hex(0x12414B),
        Success = Hex(0x5CE0AC),
        Warning = Hex(0xF2CA72),
        Danger = Hex(0xFF8C8C),
        Divider = Hex(0x123A44),
        SecondaryButtonBackground = Hex(0x123640),
        SecondaryButtonHover = Hex(0x1A4651),
        SecondaryButtonText = Hex(0xE1F3F1),
        SwitchOff = Hex(0x2A5661),
        DisabledText = Hex(0x6E9296),
    };

    private static readonly ThemePalette ForestPalette = new()
    {
        Name = "Forest",
        IsDark = true,
        WindowBackground = Hex(0x0B1610),
        SidebarBackground = Hex(0x0F1F16),
        CardBackground = Hex(0x14271B),
        CardBorder = Hex(0x223C2B),
        TextPrimary = Hex(0xEEF7ED),
        TextSecondary = Hex(0x9DB6A4),
        Accent = Hex(0x86D07B),
        AccentHover = Hex(0x9ADF90),
        AccentPressed = Hex(0x72BC69),
        AccentText = Hex(0x0A190A),
        HeroBackground = Hex(0x163021),
        HeroBorder = Hex(0x2A4D35),
        HoverBackground = Hex(0x183021),
        SelectedBackground = Hex(0x1D3A26),
        Success = Hex(0x8FE188),
        Warning = Hex(0xF2CA70),
        Danger = Hex(0xFF9292),
        Divider = Hex(0x21392A),
        SecondaryButtonBackground = Hex(0x1B3222),
        SecondaryButtonHover = Hex(0x243F2C),
        SecondaryButtonText = Hex(0xE8F5E6),
        SwitchOff = Hex(0x385640),
        DisabledText = Hex(0x738B7B),
    };

    private static readonly ThemePalette BlossomPalette = new()
    {
        Name = "Blossom",
        IsDark = true,
        WindowBackground = Hex(0x171017),
        SidebarBackground = Hex(0x1E131D),
        CardBackground = Hex(0x281924),
        CardBorder = Hex(0x3B2737),
        TextPrimary = Hex(0xFBEEF6),
        TextSecondary = Hex(0xC5A6BA),
        Accent = Hex(0xF58BBC),
        AccentHover = Hex(0xFFA2CA),
        AccentPressed = Hex(0xE477A8),
        AccentText = Hex(0x2A0B19),
        HeroBackground = Hex(0x34192B),
        HeroBorder = Hex(0x543047),
        HoverBackground = Hex(0x35212F),
        SelectedBackground = Hex(0x3C2336),
        Success = Hex(0x82DDB9),
        Warning = Hex(0xF5CD7E),
        Danger = Hex(0xFF909F),
        Divider = Hex(0x382635),
        SecondaryButtonBackground = Hex(0x32202D),
        SecondaryButtonHover = Hex(0x3E2938),
        SecondaryButtonText = Hex(0xFAE8F2),
        SwitchOff = Hex(0x513649),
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