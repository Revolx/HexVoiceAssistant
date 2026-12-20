using System.Drawing;

namespace HexVoiceAssistant;

/// <summary>Six screen corners/edges for the floating listening indicator on the active display's working area.</summary>
public static class OverlayPosition
{
    public const string TopLeft = "TopLeft";
    public const string TopMiddle = "TopMiddle";
    public const string TopRight = "TopRight";
    public const string BottomLeft = "BottomLeft";
    public const string BottomMiddle = "BottomMiddle";
    public const string BottomRight = "BottomRight";
    public const string Default = BottomRight;

    public static readonly string[] All = { TopLeft, TopMiddle, TopRight, BottomLeft, BottomMiddle, BottomRight };
    public static readonly string[] Labels = { "Top left", "Top middle", "Top right", "Bottom left", "Bottom middle", "Bottom right" };

    public static string Normalize(string? value)
    {
        var key = new string((value ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        return key switch
        {
            "topleft" => TopLeft,
            "topmiddle" or "topcenter" => TopMiddle,
            "topright" => TopRight,
            "bottomleft" => BottomLeft,
            "bottommiddle" or "bottomcenter" => BottomMiddle,
            "bottomright" => BottomRight,
            _ => Default,
        };
    }

    public static string DisplayName(string? value) => Labels[Array.IndexOf(All, Normalize(value))];

    /// <summary>Places a window of <paramref name="size"/> inside the working area with a 24 px (scaled) margin.</summary>
    public static Point Compute(Rectangle workingArea, Size size, float scale, string? position)
    {
        var pos = Normalize(position);
        var margin = (int)Math.Round(24 * Math.Max(0.5f, scale));
        var left = pos is TopLeft or BottomLeft;
        var middle = pos is TopMiddle or BottomMiddle;
        var right = pos is TopRight or BottomRight;
        var x = left ? workingArea.Left + margin
            : middle ? workingArea.Left + ((workingArea.Width - size.Width) / 2)
            : workingArea.Right - size.Width - margin;
        var y = pos.StartsWith("Top", StringComparison.Ordinal) ? workingArea.Top + margin : workingArea.Bottom - size.Height - margin;
        var maxX = Math.Max(workingArea.Left, workingArea.Right - size.Width);
        var maxY = Math.Max(workingArea.Top, workingArea.Bottom - size.Height);
        x = Math.Clamp(x, workingArea.Left, maxX);
        y = Math.Clamp(y, workingArea.Top, maxY);
        return new Point(x, y);
    }
}
