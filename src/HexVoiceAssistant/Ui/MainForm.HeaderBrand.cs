using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// 0.35 Task-Manager-like content header: the Hex logo mark sits to the left of the page title/subtitle on every
/// page (the sidebar brand mark stays). Only the shared header panel is touched; page switches keep the picture.
/// </summary>
internal sealed partial class MainForm
{
    private PictureBox _contentHeaderLogo = null!;

    private void AddContentHeaderLogo(Panel header)
    {
        _contentHeaderLogo = new PictureBox
        {
            Name = "HexHeaderLogo",
            Location = new Point(0, 12),
            Size = new Size(36, 36),
            SizeMode = PictureBoxSizeMode.Zoom,
            Image = _brandImage,
            BackColor = Color.Transparent,
            TabStop = false,
            AccessibleName = "Hex logo",
            AccessibleDescription = "Hex Voice Assistant logo",
            Margin = new Padding(0),
        };
        // Shift the page title/subtitle right of the mark; the mic chip and System view selector keep their right edge.
        _pageTitle.Location = new Point(46, 0);
        _pageSubtitle.Location = new Point(47, 34);
        header.Controls.Add(_contentHeaderLogo);
    }
}
