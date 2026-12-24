using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

[Collection(SettingsStoreCollection.Name)]
public class SpeechEnginePolicyTests
{
    [Theory]
    [InlineData(null, null, SpeechEngineMode.Local)]
    [InlineData("", null, SpeechEngineMode.Local)]
    [InlineData("   ", null, SpeechEngineMode.Local)]
    [InlineData(null, "", SpeechEngineMode.Local)]
    [InlineData(null, "   ", SpeechEngineMode.Local)]
    [InlineData(null, "other", SpeechEngineMode.Local)]
    [InlineData("C:\\hex\\hex.com", null, SpeechEngineMode.Hex)]
    [InlineData("C:\\hex\\hex.com", "", SpeechEngineMode.Hex)]
    [InlineData("C:\\hex\\hex.com", "hex", SpeechEngineMode.Hex)]
    [InlineData("C:\\hex\\hex.com", " HEX ", SpeechEngineMode.Hex)]
    [InlineData(null, "hex", SpeechEngineMode.Hex)]
    [InlineData("C:\\hex\\hex.com", "local", SpeechEngineMode.Local)]
    [InlineData("C:\\hex\\hex.com", " LOCAL ", SpeechEngineMode.Local)]
    [InlineData(null, "local", SpeechEngineMode.Local)]
    [InlineData("C:\\hex\\hex.com", "bogus", SpeechEngineMode.Hex)]
    public void Resolve_DefaultsToLocal_AndOnlyUsesHexWhenOptedIn(string? hexPath, string? engineOverride, SpeechEngineMode expected)
    {
        Assert.Equal(expected, SpeechEnginePolicy.Resolve(hexPath, engineOverride));
    }

    [Fact]
    public void Describe_NamesTheEngine_WithoutSecrets()
    {
        Assert.Contains("engine=local", SpeechEnginePolicy.Describe(SpeechEngineMode.Local));
        Assert.Contains("engine=hex", SpeechEnginePolicy.Describe(SpeechEngineMode.Hex));
    }

    [Fact]
    public void Resolve_ReadsTheEnvironment_AndDefaultsToLocalWithNoHexPathOrOverride()
    {
        var oldPath = Environment.GetEnvironmentVariable(SpeechEnginePolicy.HexPathEnvironmentVariable);
        var oldOverride = Environment.GetEnvironmentVariable(SpeechEnginePolicy.EngineOverrideEnvironmentVariable);
        try
        {
            Environment.SetEnvironmentVariable(SpeechEnginePolicy.HexPathEnvironmentVariable, null);
            Environment.SetEnvironmentVariable(SpeechEnginePolicy.EngineOverrideEnvironmentVariable, null);
            Assert.Equal(SpeechEngineMode.Local, SpeechEnginePolicy.Resolve());
            Assert.False(SpeechEnginePolicy.UsesLegacyHex);

            Environment.SetEnvironmentVariable(SpeechEnginePolicy.HexPathEnvironmentVariable, @"C:\fake-hex\hex.com");
            Assert.Equal(SpeechEngineMode.Hex, SpeechEnginePolicy.Resolve());
            Assert.True(SpeechEnginePolicy.UsesLegacyHex);

            Environment.SetEnvironmentVariable(SpeechEnginePolicy.EngineOverrideEnvironmentVariable, "local");
            Assert.Equal(SpeechEngineMode.Local, SpeechEnginePolicy.Resolve());
            Assert.False(SpeechEnginePolicy.UsesLegacyHex);

            Environment.SetEnvironmentVariable(SpeechEnginePolicy.HexPathEnvironmentVariable, null);
            Environment.SetEnvironmentVariable(SpeechEnginePolicy.EngineOverrideEnvironmentVariable, "hex");
            Assert.Equal(SpeechEngineMode.Hex, SpeechEnginePolicy.Resolve());
            Assert.True(SpeechEnginePolicy.UsesLegacyHex);
        }
        finally
        {
            Environment.SetEnvironmentVariable(SpeechEnginePolicy.HexPathEnvironmentVariable, oldPath);
            Environment.SetEnvironmentVariable(SpeechEnginePolicy.EngineOverrideEnvironmentVariable, oldOverride);
        }
    }
}
