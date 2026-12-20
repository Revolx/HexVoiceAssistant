using System.Text.Json;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

[Collection(SettingsStoreCollection.Name)]
public sealed class PttShortcutSettingsTests : IDisposable
{
    private readonly string _root;
    private readonly string? _oldDataRoot;

    public PttShortcutSettingsTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "hexvoice-ptt-settings-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _oldDataRoot = Environment.GetEnvironmentVariable("HEXVOICE_DATA_ROOT");
        Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", _root);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", _oldDataRoot);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [Fact]
    public void NewSettings_DefaultToCtrlLeftAltAndSyncOff()
    {
        var settings = new AppSettings();
        Assert.Equal("ctrl+left-alt", settings.PushToTalkShortcut);
        Assert.Equal(HotkeyChord.DefaultCanonical, settings.PushToTalkShortcut);
        Assert.False(settings.SyncHexDictationShortcut);
    }

    [Fact]
    public void SettingsStore_SavesCanonicalShortcutAndSyncFlag_AndNormalizesOnLoad()
    {
        var settings = new AppSettings
        {
            PushToTalkShortcut = "  Ctrl + Shift + Space ",
            SyncHexDictationShortcut = true,
        };

        SettingsStore.Save(settings);

        var json = File.ReadAllText(Path.Combine(_root, "app-settings.json"));
        using (var document = JsonDocument.Parse(json))
        {
            // The raw JSON writer may escape '+'; assert the canonical values, not the raw bytes.
            Assert.Equal("ctrl+shift+space", document.RootElement.GetProperty("PushToTalkShortcut").GetString());
            Assert.True(document.RootElement.GetProperty("SyncHexDictationShortcut").GetBoolean());
        }
        var loaded = SettingsStore.Load();
        Assert.Equal("ctrl+shift+space", loaded.PushToTalkShortcut);
        Assert.True(loaded.SyncHexDictationShortcut);
    }

    [Fact]
    public void SettingsStore_WithInvalidOrMissingShortcut_FallsBackToDefaultWithoutWipingOtherSettings()
    {
        File.WriteAllText(Path.Combine(_root, "app-settings.json"), "{\"PushToTalkShortcut\":\"not a chord\",\"SyncHexDictationShortcut\":true,\"MinimizeToTray\":false}");

        var loaded = SettingsStore.Load();

        Assert.Equal("ctrl+left-alt", loaded.PushToTalkShortcut);
        Assert.True(loaded.SyncHexDictationShortcut);
        Assert.False(loaded.MinimizeToTray);

        // An older settings file without the new properties keeps the safe defaults.
        File.WriteAllText(Path.Combine(_root, "app-settings.json"), "{\"Theme\":\"Dark\"}");
        var legacy = SettingsStore.Load();
        Assert.Equal("ctrl+left-alt", legacy.PushToTalkShortcut);
        Assert.False(legacy.SyncHexDictationShortcut);
        Assert.Equal("Dark", legacy.Theme);
    }
}
