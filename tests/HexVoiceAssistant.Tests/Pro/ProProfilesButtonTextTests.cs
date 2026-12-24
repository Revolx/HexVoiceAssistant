using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.46: ModernButton paints its Text with TextFormatFlags.NoPrefix, so "&amp;&amp;" used to render literally as two
/// ampersands on the Pro page. The profiles button now uses a single &amp; for both the visible label and its explicit
/// AccessibleName (keeping the UI Automation name stable for Find-Button / pro_run).
/// </summary>
public class ProProfilesButtonTextTests
{
    [Fact]
    public void ProfilesButtonLabel_HasASingleAmpersand_NotTheDoubleAmpersandMnemonic()
    {
        Assert.Equal("Manage profiles & backups...", MainForm.ProProfilesButtonText);
        Assert.DoesNotContain("&&", MainForm.ProProfilesButtonText);
        Assert.Contains(" & ", MainForm.ProProfilesButtonText);
    }
}
