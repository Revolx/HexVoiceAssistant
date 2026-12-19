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

    [Fact]
    public void SearchBoxKeepsTheEditContractButUsesACustomPlaceholder()
    {
        using var box = new ModernSearchBox();
        box.AccessibleName = "Search commands";
        box.PlaceholderText = "Search commands by phrase, target, alias, or close process";
        box.Text = "chrome";

        Assert.Equal("Search commands", box.Editor.AccessibleName);
        Assert.Equal("chrome", box.Editor.Text);
        // The native cue banner is intentionally never used for search fields.
        Assert.Equal(string.Empty, box.Editor.PlaceholderText);
        Assert.Equal("Search commands by phrase, target, alias, or close process", box.Editor.AccessibleDescription);
        Assert.Equal("Search commands by phrase, target, alias, or close process", box.PlaceholderText);
        Assert.True(box.HasText);

        var changes = 0;
        box.TextChanged += (_, _) => changes++;
        box.Text = "steam";
        Assert.Equal(1, changes);
        Assert.Equal("steam", box.Editor.Text);
    }

    [Fact]
    public void SearchClearButtonShowsOnlyWithTextAndClearsIt()
    {
        using var box = new ModernSearchBox();
        var changes = 0;
        box.TextChanged += (_, _) => changes++;

        Assert.False(box.HasText);
        Assert.False(box.ClearButton.Visible);
        Assert.Equal("Clear search", box.ClearButton.AccessibleName);
        Assert.IsAssignableFrom<Button>(box.ClearButton);
        Assert.False(box.ClearButton.TabStop);

        box.Text = "brave";
        Assert.True(box.HasText);
        Assert.True(box.ClearButton.Visible);
        Assert.Equal(1, changes);

        box.ClearButton.PerformClick();
        Assert.Equal(string.Empty, box.Text);
        Assert.False(box.HasText);
        Assert.False(box.ClearButton.Visible);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void SearchBoxClearMethodRaisesTextChangedAndThemeKeepsTheEditorOnTheSurface()
    {
        using var box = new ModernSearchBox();
        var palette = ThemeCatalog.Resolve("Dark", true);
        box.ApplyTheme(palette, palette.CardBackground);
        Assert.NotEqual(palette.CardBackground, box.Editor.BackColor);
        Assert.Equal(palette.CardBackground, box.BackColor);

        var changes = 0;
        box.TextChanged += (_, _) => changes++;
        box.Text = "chrome";
        box.Clear();
        Assert.Equal(string.Empty, box.Text);
        Assert.False(box.HasText);
        Assert.Equal(2, changes);

        box.Clear();
        Assert.Equal(2, changes);
    }

    [Fact]
    public void ThemeTraversalCannotRepaintTheEditorsWithTheCardSurface()
    {
        var palette = ThemeCatalog.Resolve("Dark", true);

        using var box = new ModernTextBox();
        box.ApplyTheme(palette, palette.CardBackground);
        var boxFill = box.Editor.BackColor;
        Assert.NotEqual(palette.CardBackground, boxFill);
        // MainForm.ApplyThemeToControl assigns every TextBox the card surface; the shell must keep its fill.
        box.Editor.BackColor = palette.CardBackground;
        Assert.Equal(boxFill, box.Editor.BackColor);

        using var search = new ModernSearchBox();
        search.ApplyTheme(palette, palette.CardBackground);
        var searchFill = search.Editor.BackColor;
        Assert.NotEqual(palette.CardBackground, searchFill);
        search.Editor.BackColor = palette.CardBackground;
        Assert.Equal(searchFill, search.Editor.BackColor);
        search.Enabled = false;
        Assert.NotEqual(palette.TextPrimary, search.Editor.BackColor);
        search.Enabled = true;
        Assert.Equal(searchFill, search.Editor.BackColor);
    }
}
