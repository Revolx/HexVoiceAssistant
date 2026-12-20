using System.Drawing.Drawing2D;

namespace HexVoiceAssistant;

internal static class UiDrawing
{
    public static GraphicsPath RoundedRect(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        var diameter = Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height));
        if (diameter <= 0.1f)
        {
            path.AddRectangle(bounds);
            return path;
        }

        var arc = new RectangleF(bounds.X, bounds.Y, diameter, diameter);
        path.AddArc(arc, 180, 90);
        arc.X = bounds.Right - diameter;
        path.AddArc(arc, 270, 90);
        arc.Y = bounds.Bottom - diameter;
        path.AddArc(arc, 0, 90);
        arc.X = bounds.X;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void FillRounded(Graphics graphics, RectangleF bounds, Color color, float radius)
    {
        using var path = RoundedRect(bounds, radius);
        using var brush = new SolidBrush(color);
        graphics.FillPath(brush, path);
    }

    public static void DrawRounded(Graphics graphics, RectangleF bounds, Color color, float radius, float width = 1f)
    {
        using var path = RoundedRect(bounds, radius);
        using var pen = new Pen(color, width);
        graphics.DrawPath(pen, path);
    }

    /// <summary>Pill radius: the largest radius that still yields a fully rounded end for a control of this height.</summary>
    public static float PillRadius(float height) => Math.Max(0f, height / 2f);

    /// <summary>
    /// Fills a rounded shape with a gentle top-to-bottom wash. Used by pill primary buttons so the airy accent
    /// reads as a soft surface instead of a hard flat block.
    /// </summary>
    public static void FillRoundedGradient(Graphics graphics, RectangleF bounds, Color top, Color bottom, float radius, LinearGradientMode mode = LinearGradientMode.Vertical)
    {
        if (bounds.Width <= 0f || bounds.Height <= 0f) return;
        using var path = RoundedRect(bounds, radius);
        using var brush = new LinearGradientBrush(bounds, top, bottom, mode);
        graphics.FillPath(brush, path);
    }

    /// <summary>
    /// Paints the elevated "hero" surface: a soft vertical wash plus one restrained accent bloom in the top-right
    /// corner. The glow is clipped to the rounded card so it reads as a glassy surface, never as a neon halo.
    /// </summary>
    public static void FillHeroSurface(Graphics graphics, RectangleF bounds, ThemePalette palette, float radius)
    {
        if (bounds.Width <= 0f || bounds.Height <= 0f) return;
        var gradient = palette.HasAccentGradient;
        Color top;
        Color bottom;
        var mode = LinearGradientMode.Vertical;
        if (gradient)
        {
            // The custom gradient is visible in the hero: the chosen start colour washes in from the top-left and
            // the end colour settles towards the bottom-right. Amounts are capped so secondary copy and the
            // accent-tagged hero hint both stay readable on top of the wash.
            var desired = palette.IsDark ? 0.18 : 0.10;
            var startAmount = Math.Min(
                ThemeColor.MaxSafeBlendAmount(palette.HeroBackground, palette.Accent, desired, palette.TextSecondary, 4.5d),
                ThemeColor.MaxSafeBlendAmount(palette.HeroBackground, palette.Accent, desired, palette.Accent, 3.0d));
            var endAmount = Math.Min(
                ThemeColor.MaxSafeBlendAmount(palette.HeroBackground, palette.AccentGradient, desired, palette.TextSecondary, 4.5d),
                ThemeColor.MaxSafeBlendAmount(palette.HeroBackground, palette.AccentGradient, desired, palette.Accent, 3.0d));
            top = Blend(palette.HeroBackground, palette.Accent, startAmount);
            bottom = Blend(palette.HeroBackground, palette.AccentGradient, endAmount);
            mode = LinearGradientMode.ForwardDiagonal;
        }
        else
        {
            top = palette.IsDark
                ? Blend(palette.HeroBackground, palette.Accent, 0.12)
                : Blend(palette.HeroBackground, Color.White, 0.45);
            bottom = palette.IsDark
                ? Blend(palette.HeroBackground, palette.WindowBackground, 0.35)
                : palette.HeroBackground;
        }

        using var path = RoundedRect(bounds, radius);
        using (var wash = new LinearGradientBrush(bounds, top, bottom, mode))
        {
            graphics.FillPath(wash, path);
        }

        var state = graphics.Save();
        try
        {
            graphics.SetClip(path, CombineMode.Intersect);
            var glowRect = new RectangleF(
                bounds.X + bounds.Width * 0.48f,
                bounds.Y - bounds.Height * 0.95f,
                bounds.Width * 0.84f,
                bounds.Height * 1.9f);
            var centerAlpha = palette.IsDark ? 44 : 28;
            var glowColor = gradient ? palette.AccentGradient : palette.Accent;
            if (gradient)
            {
                // Keep the bloom subtle when the chosen colour is very bright on a dark base (or very dark on a
                // light base) so it cannot wash out the hero copy sitting on the left.
                var glowAmount = ThemeColor.MaxSafeBlendAmount(palette.HeroBackground, glowColor, centerAlpha / 255d, palette.TextSecondary, 4.5d);
                centerAlpha = (int)Math.Round(Math.Clamp(glowAmount, 0d, centerAlpha / 255d) * 255d);
            }
            using var glowPath = new GraphicsPath();
            glowPath.AddEllipse(glowRect);
            using var glow = new PathGradientBrush(glowPath)
            {
                CenterColor = Color.FromArgb(centerAlpha, glowColor),
                SurroundColors = new[] { Color.FromArgb(0, glowColor) },
            };
            graphics.FillPath(glow, glowPath);
        }
        finally
        {
            graphics.Restore(state);
        }
    }

    public static Color Blend(Color from, Color to, double amount)
    {
        amount = Math.Clamp(amount, 0d, 1d);
        return Color.FromArgb(
            from.A,
            (int)Math.Round(from.R + ((to.R - from.R) * amount)),
            (int)Math.Round(from.G + ((to.G - from.G) * amount)),
            (int)Math.Round(from.B + ((to.B - from.B) * amount)));
    }

    public static int ToColorRef(Color color) => color.R | (color.G << 8) | (color.B << 16);
}
