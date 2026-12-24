using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class LicenseTextTests
{
    private const string License2Fingerprint = "901d1cbab585d9b7658f516aeaab41cd610575886ac1a1ee47d2c8de178191bc";
    private const string Noncommercial1Fingerprint = "4d7b323e2cc4f1295187bd43f8823694a1d4547d12cc8960d65fb7ffdcd600b1";

    [Fact]
    public void Version_IsReadFromTheLicenseHeading()
    {
        Assert.Equal("2.0.0", LicenseText.Version);
    }

    [Fact]
    public void Fingerprint_IsASha256AndMatchesOnlyTheCurrentLicense()
    {
        Assert.Matches("^[0-9a-f]{64}$", LicenseText.Fingerprint);
        Assert.Equal(License2Fingerprint, LicenseText.Fingerprint);
        Assert.True(LicenseText.IsAccepted(LicenseText.Fingerprint));
        Assert.True(LicenseText.IsAccepted(LicenseText.Fingerprint.ToUpperInvariant()));
        Assert.True(LicenseText.IsAccepted("  " + LicenseText.Fingerprint + "  "));
        Assert.False(LicenseText.IsAccepted(null));
        Assert.False(LicenseText.IsAccepted(string.Empty));
        Assert.False(LicenseText.IsAccepted("not-a-fingerprint"));
    }

    [Fact]
    public void OldNoncommercialLicenseAcceptance_NoLongerCounts()
    {
        // License 2.0.0 is a new agreement: acceptance saved for the Noncommercial 1.0.0 text must not count.
        Assert.NotEqual(Noncommercial1Fingerprint, LicenseText.Fingerprint);
        Assert.False(LicenseText.IsAccepted(Noncommercial1Fingerprint));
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

        Assert.Contains("Hex Voice Assistant License 2.0.0", text);
        Assert.Contains("Required Notice: Copyright (c) 2026 Revolx", text);
        Assert.Contains("PolyForm Shield License 1.0.0", text);
        Assert.Contains("source-available", text);
        Assert.Contains("not an OSI-approved open-source license", text);
        Assert.Contains("Commercial use is permitted.", text);
        Assert.Contains("Competing use is prohibited.", text);
        Assert.Contains("Forks and new works.", text);
        Assert.Contains("Part C — Hex Voice Assistant Pro / Store Terms", text);
        Assert.Contains("Do not circumvent entitlement.", text);
        Assert.Contains("No Liability", text);
        Assert.DoesNotContain("Noncommercial", text);
        Assert.DoesNotContain("**", text);
        Assert.DoesNotContain("\n# ", text);
        Assert.DoesNotContain("# Hex", text);
    }
}
