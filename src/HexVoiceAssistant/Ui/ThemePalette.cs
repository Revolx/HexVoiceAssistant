using System.Drawing;
using Microsoft.Win32;

namespace HexVoiceAssistant;

public sealed record ThemeInfo(string Name, string Description, bool IsSystem = false, bool IsCustom = false);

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

    /// <summary>True for the custom accent theme when two chosen colours are blended across fills.</summary>
    public bool HasAccentGradient { get; init; }

    /// <summary>End colour of the custom accent gradient (unused on the named palettes and single-colour mode).</summary>
    public Color AccentGradient { get; init; }
    public Color AccentGradientHover { get; init; }
    public Color AccentGradientPressed { get; init; }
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
        new ThemeInfo("Custom", "Your colour, single or gradient", IsCustom: true),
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

    public const string CustomThemeName = "Custom";
    public const string DefaultCustomBase = "Dark";

    /// <summary>0.46: the Custom theme (colour wheel, gradient, base) is a Pro appearance feature.</summary>
    public static bool IsThemeAvailable(string? name, bool isPro) =>
        isPro || !string.Equals(NormalizeName(name), CustomThemeName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Built-in theme shown while a saved Custom choice is locked behind Pro: its saved base (Dark/Light).</summary>
    public static string FallbackThemeName(AppSettings? settings) =>
        string.Equals(NormalizeCustomBase(settings?.CustomThemeBase), "Light", StringComparison.OrdinalIgnoreCase) ? "Light" : "Dark";

    /// <summary>
    /// The theme the app should actually draw for the current entitlement: the requested theme for Pro or any built-in
    /// choice, and the saved custom base's built-in fallback (Dark/Light) while a free user has Custom saved. The saved
    /// Theme and custom colours are never mutated here, so unlocking Pro restores Custom exactly.
    /// </summary>
    public static string EffectiveThemeName(AppSettings? settings, bool isPro)
    {
        var requested = NormalizeName(settings?.Theme);
        if (string.Equals(requested, CustomThemeName, StringComparison.OrdinalIgnoreCase) && !isPro) return FallbackThemeName(settings);
        return requested;
    }

    /// <summary>Tier-aware palette: <see cref="Resolve(AppSettings)"/> with the free Custom fallback applied.</summary>
    public static ThemePalette ResolveForTier(AppSettings settings, bool isPro) =>
        Resolve(EffectiveThemeName(settings, isPro), SystemPrefersDark(), settings);

    /// <summary>Normalises the custom theme base selection to "Dark" or "Light" (anything else is Dark).</summary>
    public static string NormalizeCustomBase(string? baseName) =>
        string.Equals(baseName?.Trim(), "Light", StringComparison.OrdinalIgnoreCase) ? "Light" : "Dark";

    public static ThemePalette Resolve(string? name, bool systemPrefersDark) => Resolve(name, systemPrefersDark, settings: null);

    /// <summary>
    /// Resolves the requested theme stored in settings, including the user's custom accent colours/base. This is the
    /// raw palette (used for the Custom tile preview and existing pure callers); user-facing theming should use
    /// <see cref="ResolveForTier"/> so a free user with Custom saved gets the built-in fallback instead.
    /// </summary>
    public static ThemePalette Resolve(AppSettings settings) => Resolve(settings.Theme, SystemPrefersDark(), settings);

    public static ThemePalette Resolve(string? name, bool systemPrefersDark, AppSettings? settings)
    {
        return NormalizeName(name) switch
        {
            "Light" => LightPalette,
            "Dark" => DarkPalette,
            "Midnight" => MidnightPalette,
            "Ocean" => OceanPalette,
            "Forest" => ForestPalette,
            "Blossom" => BlossomPalette,
            "Custom" => ResolveCustom(settings),
            _ => systemPrefersDark ? DarkPalette : LightPalette,
        };
    }

    /// <summary>
    /// Resolves the stored custom accent settings into a readable palette. Missing or invalid values fall back
    /// to the safe defaults, so a hand-edited settings file can never break the custom theme.
    /// </summary>
    public static ThemePalette ResolveCustom(AppSettings? settings)
    {
        var accentHex = ThemeColor.NormalizeHex(settings?.CustomAccentColor, ThemeColor.DefaultAccentHex);
        var gradientHex = ThemeColor.NormalizeHex(settings?.CustomAccentGradientColor, ThemeColor.DefaultGradientEndHex);
        var gradient = settings?.CustomAccentGradient ?? false;
        var lightBase = string.Equals(NormalizeCustomBase(settings?.CustomThemeBase), "Light", StringComparison.OrdinalIgnoreCase);
        return BuildCustomPalette(accentHex, gradientHex, gradient, lightBase);
    }

    /// <summary>Builds the full custom ThemePalette from hex accent strings, a gradient flag and a base choice.</summary>
    public static ThemePalette BuildCustomPalette(string accentHex, string gradientHex, bool useGradient, bool lightBase)
    {
        var accent = ThemeColor.ParseHex(accentHex, ThemeColor.DefaultAccentHex);
        var gradientEnd = ThemeColor.ParseHex(gradientHex, ThemeColor.DefaultGradientEndHex);
        return BuildCustomPalette(accent, gradientEnd, useGradient, lightBase);
    }

    /// <summary>
    /// Derives a complete readable palette from the Light or Dark base surfaces plus the chosen accent(s):
    /// accent/hover/pressed keep their contrast against the surfaces and the chosen text ink, and hero, selected,
    /// hover and border tints are blended gently enough that primary/secondary text stays legible.
    /// </summary>
    public static ThemePalette BuildCustomPalette(Color accent, Color gradientEnd, bool useGradient, bool lightBase)
    {
        var basePalette = lightBase ? LightPalette : DarkPalette;
        var isDark = basePalette.IsDark;

        // The accent doubles as link/icon text on card surfaces, so keep it readable against the page and card
        // backgrounds (and the Home hero, where accent-tagged hints sit). Chosen colours that already pass are
        // never changed; only the narrow band where neither white nor dark ink reaches 4.5:1 is nudged.
        Color MakeReadable(Color value)
        {
            value = ThemeColor.EnsureContrast(value, basePalette.CardBackground, 4.5d);
            value = ThemeColor.EnsureContrast(value, basePalette.WindowBackground, 4.5d);
            return ThemeColor.EnsureContrast(value, basePalette.HeroBackground, 4.0d);
        }

        var readableAccent = MakeReadable(accent);
        var accentInk = ThemeColor.ChooseInk(readableAccent);
        if (ThemeColor.ContrastRatio(readableAccent, accentInk) < 4.5d)
        {
            readableAccent = MakeReadable(ThemeColor.EnsureContrast(readableAccent, accentInk, 4.5d));
            accentInk = ThemeColor.ChooseInk(readableAccent);
        }

        // A gradient end is a fill colour, not body text: keep the chosen end unless it would make the shared
        // button ink unreadable, in which case pull it just far enough towards safety.
        var gradient = readableAccent;
        if (useGradient)
        {
            gradient = gradientEnd;
            if (ThemeColor.ContrastRatio(gradient, accentInk) < 4.5d)
                gradient = ThemeColor.EnsureContrast(gradient, accentInk, 4.5d);
        }

        Color hover = isDark ? ThemeColor.Blend(readableAccent, Color.White, 0.16d) : ThemeColor.Blend(readableAccent, Color.Black, 0.10d);
        Color pressed = isDark ? ThemeColor.Blend(readableAccent, Color.Black, 0.10d) : ThemeColor.Blend(readableAccent, Color.Black, 0.20d);
        hover = KeepReadable(hover, accentInk, basePalette.CardBackground, 4.5d);
        pressed = KeepReadable(pressed, accentInk, basePalette.CardBackground, 4.5d);

        Color gradientHover = hover;
        Color gradientPressed = pressed;
        if (useGradient)
        {
            gradientHover = isDark ? ThemeColor.Blend(gradient, Color.White, 0.14d) : ThemeColor.Blend(gradient, Color.Black, 0.08d);
            gradientPressed = isDark ? ThemeColor.Blend(gradient, Color.Black, 0.08d) : ThemeColor.Blend(gradient, Color.Black, 0.18d);
            gradientHover = ThemeColor.EnsureContrast(gradientHover, accentInk, 4.5d);
            gradientPressed = ThemeColor.EnsureContrast(gradientPressed, accentInk, 4.5d);
        }

        var accentMid = useGradient ? ThemeColor.Blend(readableAccent, gradient, 0.5d) : readableAccent;

        var sidebarBackground = TintReadable(basePalette.SidebarBackground, readableAccent, isDark ? 0.035d : 0.02d, basePalette.TextSecondary, 7.0d);
        var cardBorder = ThemeColor.Blend(basePalette.CardBorder, accentMid, isDark ? 0.18d : 0.16d);
        var heroBackground = TintReadable(basePalette.HeroBackground, accentMid, isDark ? 0.10d : 0.08d, basePalette.TextSecondary, 6.0d);
        var heroBorder = ThemeColor.Blend(basePalette.HeroBorder, accentMid, isDark ? 0.38d : 0.32d);
        // Hover and selected rows carry both primary and secondary copy, so cap the tint against the quieter ink.
        var hoverBackground = TintReadable(basePalette.HoverBackground, accentMid, isDark ? 0.12d : 0.06d, basePalette.TextSecondary, 4.5d);
        var selectedBackground = TintReadable(basePalette.SelectedBackground, accentMid, isDark ? 0.32d : 0.22d, basePalette.TextSecondary, 4.5d);
        var divider = ThemeColor.Blend(basePalette.Divider, accentMid, 0.10d);
        var secondaryBackground = TintReadable(basePalette.SecondaryButtonBackground, accentMid, isDark ? 0.06d : 0.03d, basePalette.SecondaryButtonText, 7.0d);
        var secondaryHover = TintReadable(basePalette.SecondaryButtonHover, accentMid, isDark ? 0.09d : 0.05d, basePalette.SecondaryButtonText, 7.0d);

        return new ThemePalette
        {
            Name = CustomThemeName,
            IsDark = isDark,
            WindowBackground = basePalette.WindowBackground,
            SidebarBackground = sidebarBackground,
            CardBackground = basePalette.CardBackground,
            CardBorder = cardBorder,
            TextPrimary = basePalette.TextPrimary,
            TextSecondary = basePalette.TextSecondary,
            Accent = readableAccent,
            AccentHover = hover,
            AccentPressed = pressed,
            AccentText = accentInk,
            HeroBackground = heroBackground,
            HeroBorder = heroBorder,
            HoverBackground = hoverBackground,
            SelectedBackground = selectedBackground,
            Success = basePalette.Success,
            Warning = basePalette.Warning,
            Danger = basePalette.Danger,
            Divider = divider,
            SecondaryButtonBackground = secondaryBackground,
            SecondaryButtonHover = secondaryHover,
            SecondaryButtonText = basePalette.SecondaryButtonText,
            SwitchOff = basePalette.SwitchOff,
            DisabledText = basePalette.DisabledText,
            HasAccentGradient = useGradient,
            AccentGradient = gradient,
            AccentGradientHover = gradientHover,
            AccentGradientPressed = gradientPressed,
        };
    }

    private static Color KeepReadable(Color color, Color text, Color surface, double minContrast)
    {
        color = ThemeColor.EnsureContrast(color, text, minContrast);
        return ThemeColor.EnsureContrast(color, surface, minContrast);
    }

    private static Color TintReadable(Color surface, Color accent, double amount, Color foreground, double minContrast)
    {
        return ThemeColor.Blend(surface, accent, ThemeColor.MaxSafeBlendAmount(surface, accent, amount, foreground, minContrast));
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
