namespace HexVoiceAssistant;

internal static class WindowChrome
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeFallback = 19;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;
    private const int DwmWindowCornerRound = 2;

    public static void Apply(IntPtr handle, ThemePalette palette)
    {
        if (handle == IntPtr.Zero) return;

        try
        {
            var dark = palette.IsDark ? 1 : 0;
            if (NativeMethods.DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int)) != 0)
            {
                var fallback = palette.IsDark ? 1 : 0;
                NativeMethods.DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkModeFallback, ref fallback, sizeof(int));
            }

            // Windows 11: rounded window corners in step with the pill buttons and 20px cards. Older Windows ignores this.
            var corner = DwmWindowCornerRound;
            NativeMethods.DwmSetWindowAttribute(handle, DwmwaWindowCornerPreference, ref corner, sizeof(int));

            // The caption mirrors the window canvas so the title bar and page read as one near-black (or bright) frame.
            var caption = UiDrawing.ToColorRef(palette.WindowBackground);
            NativeMethods.DwmSetWindowAttribute(handle, DwmwaCaptionColor, ref caption, sizeof(int));
            var text = UiDrawing.ToColorRef(palette.TextPrimary);
            NativeMethods.DwmSetWindowAttribute(handle, DwmwaTextColor, ref text, sizeof(int));
            var border = UiDrawing.ToColorRef(palette.CardBorder);
            NativeMethods.DwmSetWindowAttribute(handle, DwmwaBorderColor, ref border, sizeof(int));
        }
        catch
        {
            // Older Windows versions may not support all title-bar attributes.
        }
    }
}