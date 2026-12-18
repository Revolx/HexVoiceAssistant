namespace HexVoiceAssistant;

internal static class WindowChrome
{
    public static void Apply(IntPtr handle, ThemePalette palette)
    {
        if (handle == IntPtr.Zero) return;

        try
        {
            var dark = palette.IsDark ? 1 : 0;
            if (NativeMethods.DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int)) != 0)
            {
                var fallback = palette.IsDark ? 1 : 0;
                NativeMethods.DwmSetWindowAttribute(handle, 19, ref fallback, sizeof(int));
            }

            var caption = UiDrawing.ToColorRef(palette.SidebarBackground);
            NativeMethods.DwmSetWindowAttribute(handle, 35, ref caption, sizeof(int));
            var text = UiDrawing.ToColorRef(palette.TextPrimary);
            NativeMethods.DwmSetWindowAttribute(handle, 36, ref text, sizeof(int));
            var border = UiDrawing.ToColorRef(palette.CardBorder);
            NativeMethods.DwmSetWindowAttribute(handle, 34, ref border, sizeof(int));
        }
        catch
        {
            // Older Windows versions may not support all title-bar attributes.
        }
    }
}
