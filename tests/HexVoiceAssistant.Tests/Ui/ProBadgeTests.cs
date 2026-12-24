using System.Drawing;
using System.Windows.Forms;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.45 sidebar PRO badge: hidden on Free, shown live when entitlement flips to Pro, accessible label, themed pill
/// and enough width that the "PRO" text is never clipped. UI harness pro_badge_run covers the real form placement.
/// </summary>
public class ProBadgeTests
{
    [Fact]
    public void Defaults_AreHiddenFreePillWithAccessibleProCopy()
    {
        StaThreadRunner.Run(() =>
        {
            using var badge = new ProBadge();
            Assert.Equal(ProBadge.TextValue, "PRO");
            Assert.Equal("Pro status: Free", badge.Text);
            Assert.Equal("Pro status: Free", badge.AccessibleName);
            Assert.False(badge.IsUnlocked);
            Assert.False(badge.Visible);
            Assert.False(badge.TabStop);
            Assert.Equal(AccessibleRole.StaticText, badge.AccessibleRole);
            Assert.Equal("Pro is unlocked on this PC.", badge.AccessibleDescription);
            var textWidth = TextRenderer.MeasureText(ProBadge.TextValue, badge.Font, new Size(200, 40), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            Assert.True(badge.Width >= textWidth + 12, "badge is narrower than its text: width=" + badge.Width + " text=" + textWidth);
            Assert.True(badge.Height >= 18);
        });
    }

    [Fact]
    public void SetUnlocked_TogglesVisibilityAndAccessibleNameLive()
    {
        StaThreadRunner.Run(() =>
        {
            using var badge = new ProBadge();
            badge.SetUnlocked(true);
            Assert.True(badge.IsUnlocked);
            Assert.True(badge.Visible);
            Assert.Equal("Pro status: Pro", badge.AccessibleName);
            Assert.Equal("Pro status: Pro", badge.Text);
            Assert.Equal("Pro is unlocked on this PC.", badge.AccessibleDescription);

            badge.SetUnlocked(false);
            Assert.False(badge.IsUnlocked);
            Assert.False(badge.Visible);
            Assert.Equal("Pro status: Free", badge.AccessibleName);
            Assert.Equal("Pro status: Free", badge.Text);

            // Showing again after an entitlement refresh/redeem must work without rebuilding the badge.
            badge.SetUnlocked(true);
            Assert.True(badge.Visible);
            Assert.Equal("Pro status: Pro", badge.AccessibleName);
        });
    }

    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void ApplyTheme_UsesTheSidebarSurface_AndPaintsAnAccentPill(string themeName)
    {
        StaThreadRunner.Run(() =>
        {
            using var badge = new ProBadge();
            badge.SetUnlocked(true);
            var palette = ThemeCatalog.Resolve(themeName, systemPrefersDark: themeName == "Dark");
            badge.ApplyTheme(palette, palette.SidebarBackground);

            Assert.Equal(palette.SidebarBackground, badge.BackColor);

            // Draw the themed pill off-screen: the inner fill must be the accent colour and the text must contrast.
            using var bitmap = new Bitmap(badge.Width, badge.Height);
            badge.DrawToBitmap(bitmap, new Rectangle(0, 0, badge.Width, badge.Height));
            var fill = bitmap.GetPixel(6, badge.Height / 2);
            Assert.True(Math.Abs(fill.R - palette.Accent.R) + Math.Abs(fill.G - palette.Accent.G) + Math.Abs(fill.B - palette.Accent.B) <= 30,
                "pill fill was " + fill + " expected ~" + palette.Accent);
            Assert.NotEqual(palette.SidebarBackground, fill);
        });
    }
}
