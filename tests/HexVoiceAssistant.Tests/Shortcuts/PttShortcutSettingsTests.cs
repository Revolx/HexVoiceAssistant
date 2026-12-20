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
    public void NewSettings_DefaultToCtrlAlt_AndHaveNoSameChordSyncSetting()
    {
        var settings = new AppSettings();
        Assert.Equal("ctrl+alt", settings.PushToTalkShortcut);
        Assert.Equal(HotkeyChord.DefaultCanonical, settings.PushToTalkShortcut);
        Assert.Equal("Ctrl + Alt", HotkeyChord.Default.Display);
        // 0.23.0's "also set Hex to the same chord" setting is gone for good: Hex dictation is separate.
        Assert.Null(typeof(AppSettings).GetProperty("SyncHexDictationShortcut"));
    }

    [Fact]
    public void SettingsStore_SavesCanonicalShortcut_AndNoLongerWritesTheRemovedSyncFlag()
    {
        var settings = new AppSettings { PushToTalkShortcut = "  Ctrl + Shift + Space " };

        SettingsStore.Save(settings);

        var json = File.ReadAllText(Path.Combine(_root, "app-settings.json"));
        using (var document = JsonDocument.Parse(json))
        {
            // The raw JSON writer may escape '+'; assert the canonical value, not the raw bytes.
            Assert.Equal("ctrl+shift+space", document.RootElement.GetProperty("PushToTalkShortcut").GetString());
            Assert.False(document.RootElement.TryGetProperty("SyncHexDictationShortcut", out _));
        }
        var loaded = SettingsStore.Load();
        Assert.Equal("ctrl+shift+space", loaded.PushToTalkShortcut);
    }

    [Fact]
    public void SettingsStore_WithInvalidOrMissingShortcut_FallsBackToCtrlAltWithoutWipingOtherSettings()
    {
        File.WriteAllText(Path.Combine(_root, "app-settings.json"), "{\"PushToTalkShortcut\":\"not a chord\",\"MinimizeToTray\":false}");

        var loaded = SettingsStore.Load();

        Assert.Equal("ctrl+alt", loaded.PushToTalkShortcut);
        Assert.False(loaded.MinimizeToTray);

        // A settings file without the shortcut keeps the new recommended default.
        File.WriteAllText(Path.Combine(_root, "app-settings.json"), "{\"Theme\":\"Dark\"}");
        var legacy = SettingsStore.Load();
        Assert.Equal("ctrl+alt", legacy.PushToTalkShortcut);
        Assert.Equal("Dark", legacy.Theme);
    }

    [Fact]
    public void SettingsStore_MigratesTheLegacyCtrlLeftAltDefaultToCtrlAlt_AndIgnoresTheRemovedSyncFlag()
    {
        // 0.23.0 settings: the old default plus the removed opt-in same-chord sync flag.
        File.WriteAllText(
            Path.Combine(_root, "app-settings.json"),
            "{\"PushToTalkShortcut\":\"ctrl+left-alt\",\"SyncHexDictationShortcut\":true,\"MinimizeToTray\":false}");

        var loaded = SettingsStore.Load();

        Assert.Equal("ctrl+alt", loaded.PushToTalkShortcut);
        Assert.Equal("Ctrl + Alt", HotkeyChord.ParseOrDefault(loaded.PushToTalkShortcut).Display);
        Assert.False(loaded.MinimizeToTray);

        // Re-saving writes the migrated chord and drops the removed sync property.
        SettingsStore.Save(loaded);
        var json = File.ReadAllText(Path.Combine(_root, "app-settings.json"));
        using (var document = JsonDocument.Parse(json))
        {
            Assert.Equal("ctrl+alt", document.RootElement.GetProperty("PushToTalkShortcut").GetString());
            Assert.False(document.RootElement.TryGetProperty("SyncHexDictationShortcut", out _));
        }
    }

    [Fact]
    public void SettingsStore_MigratesOtherLegacyLeftAltVariantsToEitherAlt()
    {
        foreach (var legacy in new[] { "ctrl+left-alt", "CTRL + LEFT-ALT", "left-ctrl+left-alt", "control+left-option" })
        {
            File.WriteAllText(Path.Combine(_root, "app-settings.json"), "{\"PushToTalkShortcut\":\"" + legacy + "\"}");
            Assert.Equal("ctrl+alt", SettingsStore.Load().PushToTalkShortcut);
        }
    }
}
