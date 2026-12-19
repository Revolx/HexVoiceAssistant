using System.Drawing;
using System.Windows.Forms;
using Xunit;

namespace HexVoiceAssistant.Tests.Ui;

public sealed class ModernInputsTests
{
    [Fact]
    public void TextBoxShellForwardsTextAndAccessibilityToItsNativeEditor()
    {
        using var box = new ModernTextBox();
        box.AccessibleName = "Search commands";
        box.PlaceholderText = "Search commands by phrase";
        box.MaxLength = 80;
        box.Text = "chrome";

        Assert.Equal("Search commands", box.Editor.AccessibleName);
        Assert.Equal("chrome", box.Editor.Text);
        Assert.Equal("Search commands by phrase", box.Editor.PlaceholderText);
        Assert.Equal(80, box.Editor.MaxLength);
        Assert.Equal("chrome", box.Text);

        var changes = 0;
        box.TextChanged += (_, _) => changes++;
        box.Text = "steam";
        Assert.Equal(1, changes);
        Assert.Equal("steam", box.Editor.Text);
    }

    [Fact]
    public void TextBoxShellThemeKeepsTheEditorOnTheSameFillAndPropagatesEnabled()
    {
        using var box = new ModernTextBox();
        var palette = ThemeCatalog.Resolve("Dark", true);
        box.ApplyTheme(palette, palette.CardBackground);

        Assert.NotEqual(palette.CardBackground, box.Editor.BackColor);
        Assert.Equal(palette.TextPrimary, box.Editor.ForeColor);
        Assert.Equal(palette.CardBackground, box.BackColor);

        box.Enabled = false;
        Assert.False(box.Editor.Enabled);
        box.Enabled = true;
        Assert.True(box.Editor.Enabled);
    }

    [Fact]
    public void SelectCanFindAndPickItemsByTheirDisplayLabel()
    {
        using var combo = new ModernComboBox();
        combo.Items.AddRange(new object[] { "System default", "Fake USB Microphone", "Fake Headset Microphone" });
        combo.SelectedIndex = 1;

        Assert.Equal(1, combo.IndexOfLabel("Fake USB Microphone"));
        Assert.Equal(-1, combo.IndexOfLabel("Missing microphone"));
        Assert.False(combo.IsOpen);

        var changes = 0;
        combo.SelectedIndexChanged += (_, _) => changes++;
        Assert.True(combo.SelectLabel("Fake Headset Microphone"));
        Assert.Equal(2, combo.SelectedIndex);
        Assert.True(combo.SelectLabel("Fake Headset Microphone"));
        Assert.Equal(1, changes);
        Assert.False(combo.SelectLabel("Missing microphone"));
        Assert.Equal(2, combo.SelectedIndex);
    }
}
