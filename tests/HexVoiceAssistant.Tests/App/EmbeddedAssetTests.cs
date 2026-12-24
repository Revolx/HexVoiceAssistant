using System.Text;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class EmbeddedAssetTests
{
    [Fact]
    public void EmbeddedLicense_IsThePolyFormShieldBasedCommercialLicense2()
    {
        var text = ReadResource("HexVoiceAssistant.LICENSE");

        Assert.StartsWith("# Hex Voice Assistant License 2.0.0", text);
        Assert.Contains("Required Notice: Copyright (c) 2026 Revolx", text);
        Assert.Contains("PolyForm Shield License 1.0.0", text);
        Assert.Contains("https://polyformproject.org/licenses/shield/1.0.0", text);
        Assert.Contains("Noncompete", text);
        Assert.Contains("Commercial use is permitted.", text);
        Assert.Contains("Competing use is prohibited.", text);
        Assert.Contains("Hex Voice Assistant Pro / Store Terms", text);
        Assert.Contains("Do not circumvent entitlement.", text);
        Assert.Contains("Microsoft handles payment, billing, taxes and refunds", text);
        Assert.Contains("No separate Hex account is created.", text);
        Assert.Contains("not affiliated with, endorsed by, or sponsored by Hex", text);
        Assert.Contains("No Liability", text);
        Assert.Contains("source-available", text);
        Assert.Contains("not an OSI-approved open-source license", text);
        Assert.Contains("entire Hex Voice Assistant project, including its source code, tests, documentation, release assets", text);
        Assert.DoesNotContain("Noncommercial License 1.0.0", text);
        Assert.DoesNotContain("No-Company and No-Sale", text);
        Assert.DoesNotContain("No commercial use.", text);
        Assert.DoesNotContain("Permission is hereby granted, free of charge", text, StringComparison.OrdinalIgnoreCase);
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
