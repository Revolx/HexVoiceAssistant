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

    [Theory]
    [InlineData(null, "local")]
    [InlineData("", "local")]
    [InlineData("   ", "local")]
    [InlineData("local", "local")]
    [InlineData("LOCAL", "local")]
    [InlineData("bogus", "local")]
    [InlineData("hex", "hex")]
    [InlineData("Hex", "hex")]
    [InlineData("  HEX  ", "hex")]
    public void NormalizePreference_OnlyHexSelectsHex_EverythingElseIsLocal(string? value, string expected)
    {
        Assert.Equal(expected, SpeechEnginePolicy.NormalizePreference(value));
    }

    [Theory]
    // No overrides: the saved preference only selects Hex when Hex is installed; default/unknown is local.
    [InlineData(null, null, null, true, SpeechEngineMode.Local)]
    [InlineData(null, null, null, false, SpeechEngineMode.Local)]
    [InlineData(null, null, "local", true, SpeechEngineMode.Local)]
    [InlineData(null, null, "bogus", true, SpeechEngineMode.Local)]
    [InlineData(null, null, "hex", true, SpeechEngineMode.Hex)]
    [InlineData(null, null, " HEX ", true, SpeechEngineMode.Hex)]
    [InlineData(null, null, "hex", false, SpeechEngineMode.Local)] // graceful fallback when Hex is not installed
    // Environment/test overrides still win over the saved preference.
    [InlineData(null, "hex", "local", false, SpeechEngineMode.Hex)]
    [InlineData(null, "local", "hex", true, SpeechEngineMode.Local)]
    [InlineData(null, "local", "hex", false, SpeechEngineMode.Local)]
    [InlineData("C:\\hex\\hex.com", null, "local", false, SpeechEngineMode.Hex)]
    [InlineData("C:\\hex\\hex.com", "local", "hex", true, SpeechEngineMode.Local)]
    [InlineData("C:\\hex\\hex.com", "bogus", "local", true, SpeechEngineMode.Hex)]
    public void Resolve_OverridesWin_ThenHexPath_ThenSavedPreferenceWhenHexInstalled(
        string? hexPath, string? engineOverride, string? enginePreference, bool hexInstalled, SpeechEngineMode expected)
    {
        Assert.Equal(expected, SpeechEnginePolicy.Resolve(hexPath, engineOverride, enginePreference, hexInstalled));
    }

    [Fact]
    public void Resolve_ReadsTheEnvironment_AndDefaultsToLocalWithNoHexPathOrOverride()
    {
        var oldPath = Environment.GetEnvironmentVariable(SpeechEnginePolicy.HexPathEnvironmentVariable);
        var oldOverride = Environment.GetEnvironmentVariable(SpeechEnginePolicy.EngineOverrideEnvironmentVariable);
        var oldData = Environment.GetEnvironmentVariable("HEXVOICE_DATA_ROOT");
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-engine-env-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            // Isolate from the real profile's saved SpeechEngine preference: an empty settings root means local default.
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", root);
            Environment.SetEnvironmentVariable(SpeechEnginePolicy.HexPathEnvironmentVariable, null);
            Environment.SetEnvironmentVariable(SpeechEnginePolicy.EngineOverrideEnvironmentVariable, null);
            SpeechEnginePolicy.ResetStartupPreferenceForTests();
            Assert.Equal(SpeechEngineMode.Local, SpeechEnginePolicy.Resolve());
            Assert.False(SpeechEnginePolicy.UsesLegacyHex);

            Environment.SetEnvironmentVariable(SpeechEnginePolicy.HexPathEnvironmentVariable, @"C:\fake-hex\hex.com");
            Assert.Equal(SpeechEngineMode.Hex, SpeechEnginePolicy.Resolve());
            Assert.True(SpeechEnginePolicy.UsesLegacyHex);
            Assert.True(SpeechEnginePolicy.HasEnvironmentOverride());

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
            SpeechEnginePolicy.ResetStartupPreferenceForTests();
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", oldData);
            Environment.SetEnvironmentVariable(SpeechEnginePolicy.HexPathEnvironmentVariable, oldPath);
            Environment.SetEnvironmentVariable(SpeechEnginePolicy.EngineOverrideEnvironmentVariable, oldOverride);
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void Resolve_ReadsTheSavedPreferenceOncePerRun_AndFallsBackToLocalWhenHexIsMissing()
    {
        var oldPath = Environment.GetEnvironmentVariable(SpeechEnginePolicy.HexPathEnvironmentVariable);
        var oldOverride = Environment.GetEnvironmentVariable(SpeechEnginePolicy.EngineOverrideEnvironmentVariable);
        var oldData = Environment.GetEnvironmentVariable("HEXVOICE_DATA_ROOT");
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-engine-pref-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", root);
            Environment.SetEnvironmentVariable(SpeechEnginePolicy.HexPathEnvironmentVariable, null);
            Environment.SetEnvironmentVariable(SpeechEnginePolicy.EngineOverrideEnvironmentVariable, null);
            SpeechEnginePolicy.ResetStartupPreferenceForTests();

            // No SpeechEngine key in old settings: local default.
            Assert.Equal("local", SpeechEnginePolicy.StartupPreference);
            Assert.Equal("local", SpeechEnginePolicy.LoadPreference());
            Assert.Equal(SpeechEngineMode.Local, SpeechEnginePolicy.Resolve());

            // Saved "hex": Hex when Hex is installed on this host, otherwise the graceful local fallback.
            SettingsStore.Save(new AppSettings { SpeechEngine = "hex" });
            SpeechEnginePolicy.ResetStartupPreferenceForTests();
            Assert.Equal("hex", SpeechEnginePolicy.StartupPreference);
            Assert.Equal(SpeechEnginePolicy.HexInstalled() ? SpeechEngineMode.Hex : SpeechEngineMode.Local, SpeechEnginePolicy.Resolve());

            // The preference is read once per app run: saving a new value does not flip this run's engine...
            SettingsStore.Save(new AppSettings { SpeechEngine = "local" });
            Assert.Equal("hex", SpeechEnginePolicy.StartupPreference);
            Assert.Equal(SpeechEnginePolicy.HexInstalled() ? SpeechEngineMode.Hex : SpeechEngineMode.Local, SpeechEnginePolicy.Resolve());

            // ...it applies on the next app start (cache reset = fresh process).
            SpeechEnginePolicy.ResetStartupPreferenceForTests();
            Assert.Equal("local", SpeechEnginePolicy.StartupPreference);
            Assert.Equal(SpeechEngineMode.Local, SpeechEnginePolicy.Resolve());
        }
        finally
        {
            SpeechEnginePolicy.ResetStartupPreferenceForTests();
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", oldData);
            Environment.SetEnvironmentVariable(SpeechEnginePolicy.HexPathEnvironmentVariable, oldPath);
            Environment.SetEnvironmentVariable(SpeechEnginePolicy.EngineOverrideEnvironmentVariable, oldOverride);
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void SetStartupPreference_UpdatesTheCachedPreferenceForThisRun_WithoutRewritingSettings()
    {
        var oldPath = Environment.GetEnvironmentVariable(SpeechEnginePolicy.HexPathEnvironmentVariable);
        var oldOverride = Environment.GetEnvironmentVariable(SpeechEnginePolicy.EngineOverrideEnvironmentVariable);
        var oldData = Environment.GetEnvironmentVariable("HEXVOICE_DATA_ROOT");
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-engine-cache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", root);
            Environment.SetEnvironmentVariable(SpeechEnginePolicy.HexPathEnvironmentVariable, null);
            Environment.SetEnvironmentVariable(SpeechEnginePolicy.EngineOverrideEnvironmentVariable, null);
            SpeechEnginePolicy.ResetStartupPreferenceForTests();

            SettingsStore.Save(new AppSettings { SpeechEngine = "hex" });
            Assert.Equal("hex", SpeechEnginePolicy.StartupPreference);
            Assert.Equal(SpeechEnginePolicy.HexInstalled() ? SpeechEngineMode.Hex : SpeechEngineMode.Local, SpeechEnginePolicy.Resolve());

            // 0.55: the fallback updates the cached preference for this run and leaves the saved setting alone.
            SpeechEnginePolicy.SetStartupPreference(SpeechEnginePolicy.LocalValue);
            Assert.Equal("local", SpeechEnginePolicy.StartupPreference);
            Assert.Equal(SpeechEngineMode.Local, SpeechEnginePolicy.Resolve());
            Assert.Equal("hex", SpeechEnginePolicy.LoadPreference());

            // Only Hex selects Hex; everything else normalizes to local.
            SpeechEnginePolicy.SetStartupPreference(SpeechEnginePolicy.HexValue);
            Assert.Equal("hex", SpeechEnginePolicy.StartupPreference);
            SpeechEnginePolicy.SetStartupPreference("bogus");
            Assert.Equal("local", SpeechEnginePolicy.StartupPreference);
        }
        finally
        {
            SpeechEnginePolicy.ResetStartupPreferenceForTests();
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", oldData);
            Environment.SetEnvironmentVariable(SpeechEnginePolicy.HexPathEnvironmentVariable, oldPath);
            Environment.SetEnvironmentVariable(SpeechEnginePolicy.EngineOverrideEnvironmentVariable, oldOverride);
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void PersistFallbackPreference_SavesSpeechEngineLocal_AndKeepsOtherSettings()
    {
        var oldData = Environment.GetEnvironmentVariable("HEXVOICE_DATA_ROOT");
        var oldPath = Environment.GetEnvironmentVariable(SpeechEnginePolicy.HexPathEnvironmentVariable);
        var oldOverride = Environment.GetEnvironmentVariable(SpeechEnginePolicy.EngineOverrideEnvironmentVariable);
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-engine-fallback-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", root);
            Environment.SetEnvironmentVariable(SpeechEnginePolicy.HexPathEnvironmentVariable, null);
            Environment.SetEnvironmentVariable(SpeechEnginePolicy.EngineOverrideEnvironmentVariable, null);
            SpeechEnginePolicy.ResetStartupPreferenceForTests();
            SettingsStore.Save(new AppSettings
            {
                SpeechEngine = "hex",
                WakePhrase = "hey custom",
                ActivationMode = HandsFreeSettings.OpenMic,
            });
            SpeechEnginePolicy.ResetStartupPreferenceForTests();
            Assert.Equal("hex", SpeechEnginePolicy.StartupPreference);

            Assert.True(SpeechEnginePolicy.PersistFallbackPreference());

            var saved = SettingsStore.Load();
            Assert.Equal("local", saved.SpeechEngine);
            Assert.Equal("hey custom", saved.WakePhrase);
            Assert.Equal(HandsFreeSettings.OpenMic, saved.ActivationMode);
            Assert.Equal("local", SpeechEnginePolicy.LoadPreference());
            // The current run's cache is updated by SetStartupPreference; a fresh cache (next launch) loads local.
            Assert.Equal("hex", SpeechEnginePolicy.StartupPreference);
            SpeechEnginePolicy.ResetStartupPreferenceForTests();
            Assert.Equal("local", SpeechEnginePolicy.StartupPreference);
        }
        finally
        {
            SpeechEnginePolicy.ResetStartupPreferenceForTests();
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", oldData);
            Environment.SetEnvironmentVariable(SpeechEnginePolicy.HexPathEnvironmentVariable, oldPath);
            Environment.SetEnvironmentVariable(SpeechEnginePolicy.EngineOverrideEnvironmentVariable, oldOverride);
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }
}
