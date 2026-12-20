using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class LicenseTextTests
{
    [Fact]
    public void Version_IsReadFromTheLicenseHeading()
    {
        Assert.Equal("1.0.0", LicenseText.Version);
    }

    [Fact]
    public void Fingerprint_IsASha256AndMatchesOnlyTheCurrentLicense()
    {
        Assert.Matches("^[0-9a-f]{64}$", LicenseText.Fingerprint);
        Assert.True(LicenseText.IsAccepted(LicenseText.Fingerprint));
        Assert.True(LicenseText.IsAccepted(LicenseText.Fingerprint.ToUpperInvariant()));
        Assert.True(LicenseText.IsAccepted("  " + LicenseText.Fingerprint + "  "));
        Assert.False(LicenseText.IsAccepted(null));
        Assert.False(LicenseText.IsAccepted(string.Empty));
        Assert.False(LicenseText.IsAccepted("not-a-fingerprint"));
    }

    [Fact]
    public void Normalize_IsStableAcrossLineEndingsAndTrim()
    {
        Assert.Equal("a\nb\nc", LicenseText.Normalize(" a\r\nb\rc\n "));
        Assert.Equal(LicenseText.Normalize("one\r\ntwo"), LicenseText.Normalize("one\ntwo"));
    }

    [Fact]
    public void DisplayText_IsThePlainTextLicense()
    {
        var text = LicenseText.DisplayText;

        Assert.Contains("Hex Voice Assistant Noncommercial License 1.0.0", text);
        Assert.Contains("entire Hex Voice Assistant project, including its source code, tests, documentation, release assets", text);
        Assert.Contains("Required Notice: Copyright (c) 2026 Revolx", text);
        Assert.Contains("No-Company and No-Sale", text);
        Assert.Contains("No commercial use.", text);
        Assert.Contains("No company or commercial business use.", text);
        Assert.Contains("No Liability", text);
        Assert.DoesNotContain("**", text);
        Assert.DoesNotContain("\n# ", text);
        Assert.DoesNotContain("# Hex", text);
        Assert.DoesNotContain("PolyForm", text, StringComparison.OrdinalIgnoreCase);
    }
}
