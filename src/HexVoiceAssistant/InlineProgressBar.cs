using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>Slim themed progress bar used for in-app update download progress.</summary>
internal sealed class InlineProgressBar : Control, IThemedControl
{
    private int _value;
    private ThemePalette _palette = ThemeCatalog.Resolve("Dark", systemPrefersDark: true);

    public InlineProgressBar()
    {
        Height = 10;
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Text = "Update progress";
        AccessibleName = "Update progress";
        AccessibleRole = AccessibleRole.ProgressBar;
        TabStop = false;
    }

    /// <summary>0..100. Values are clamped; 0 shows an empty track.</summary>
    public int Value
    {
        get => _value;
        set
        {
            var clamped = Math.Clamp(value, 0, 100);
            if (_value == clamped) return;
            _value = clamped;
            AccessibleDescription = "Update progress: " + _value + "%";
            Invalidate();
        }
    }

    public void ApplyTheme(ThemePalette palette, Color surface)
    {
        _palette = palette;
        BackColor = surface;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var surface = new SolidBrush(BackColor)) g.FillRectangle(surface, ClientRectangle);
        var track = new RectangleF(0, 0, Math.Max(1, Width), Math.Max(1, Height));
        UiDrawing.FillRounded(g, track, _palette.SecondaryButtonBackground, Height / 2f);
        if (_value <= 0) return;
        var fillWidth = Math.Max(Height, Width * (_value / 100f));
        var fill = new RectangleF(0, 0, Math.Min(Width, fillWidth), Height);
        UiDrawing.FillRounded(g, fill, _value >= 100 ? _palette.Success : _palette.Accent, Height / 2f);
    }
}
