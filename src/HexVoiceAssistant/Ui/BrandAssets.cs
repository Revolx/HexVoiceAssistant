using System.Drawing;

namespace HexVoiceAssistant;

/// <summary>Loads the embedded brand image and executable icon for dialogs.</summary>
internal static class BrandAssets
{
    public static Image? LoadBrandImage()
    {
        try
        {
            using var stream = typeof(BrandAssets).Assembly.GetManifestResourceStream("HexVoiceAssistant.Assets.icon.png");
            if (stream is null) return null;
            using var source = Image.FromStream(stream);
            return new Bitmap(source);
        }
        catch
        {
            return null;
        }
    }

    public static Icon? LoadAppIcon()
    {
        try { return Icon.ExtractAssociatedIcon(AppPaths.CurrentExecutablePath); }
        catch { return null; }
    }
}
