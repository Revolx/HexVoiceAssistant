using System.Text;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class EmbeddedAssetTests
{
    [Fact]
    public void EmbeddedLicense_IsTheNoncommercialNoCompanyLicense()
    {
        var text = ReadResource("HexVoiceAssistant.LICENSE");

        Assert.Contains("Hex Voice Assistant Noncommercial License 1.0.0", text);
        Assert.Contains("Required Notice: Copyright (c) 2026 Revolx", text);
        Assert.Contains("No-Company and No-Sale", text);
        Assert.Contains("No commercial use.", text);
        Assert.Contains("No company or commercial business use.", text);
        Assert.Contains("No sale, resale, sublicense, or paid distribution.", text);
        Assert.Contains("No Liability", text);
        Assert.Contains("source-available license, not an OSI-approved open-source license", text);
        Assert.Contains("entire Hex Voice Assistant project, including its source code, tests, documentation, release assets", text);
        Assert.DoesNotContain("MIT License", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Permission is hereby granted, free of charge", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("PolyForm", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("polyformproject.org", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EmbeddedAppIcon_IsThePngSharedWithTheDocumentation()
    {
        using var stream = typeof(AppInfo).Assembly.GetManifestResourceStream("HexVoiceAssistant.Assets.icon.png");
        Assert.NotNull(stream);
        var signature = new byte[8];
        Assert.Equal(8, stream!.Read(signature, 0, signature.Length));
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, signature);
    }

    private static string ReadResource(string name)
    {
        using var stream = typeof(AppInfo).Assembly.GetManifestResourceStream(name);
        Assert.NotNull(stream);
        using var reader = new StreamReader(stream!, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
