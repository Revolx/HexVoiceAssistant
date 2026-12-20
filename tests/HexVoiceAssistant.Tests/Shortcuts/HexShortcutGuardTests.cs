using System.Text.Json;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// Exercises the real shortcut guard against a tiny stand-in for hex.exe (HexCliStub) that implements only
/// settings get/apply on a JSON state file. All paths are temp and all environment overrides are restored;
/// nothing here touches a real Hex installation or the user's app data.
/// </summary>
[Collection(SettingsStoreCollection.Name)]
public sealed class HexShortcutGuardTests : IDisposable
{
    private const string StubFileName = "HexCliStub.exe";

    private readonly string _root;
    private readonly string _statePath;
    private readonly string _logPath;
    private readonly string? _oldDataRoot;
    private readonly string? _oldState;
    private readonly string? _oldLog;
    private readonly string? _oldFail;
    private readonly HexCli _hex;

    public HexShortcutGuardTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "hexvoice-shortcut-guard-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _statePath = Path.Combine(_root, "hex-state.json");
        _logPath = Path.Combine(_root, "cli.log");

        _oldDataRoot = Environment.GetEnvironmentVariable("HEXVOICE_DATA_ROOT");
        _oldState = Environment.GetEnvironmentVariable("HEXVOICE_TEST_CLI_STATE");
        _oldLog = Environment.GetEnvironmentVariable("HEXVOICE_TEST_CLI_LOG");
        _oldFail = Environment.GetEnvironmentVariable("HEXVOICE_TEST_CLI_FAIL_APPLY");

        Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", _root);
        Environment.SetEnvironmentVariable("HEXVOICE_TEST_CLI_STATE", _statePath);
        Environment.SetEnvironmentVariable("HEXVOICE_TEST_CLI_LOG", _logPath);
        Environment.SetEnvironmentVariable("HEXVOICE_TEST_CLI_FAIL_APPLY", null);

        var stubPath = Path.Combine(AppContext.BaseDirectory, StubFileName);
        Assert.True(File.Exists(stubPath), "HexCliStub.exe was not copied next to the tests: " + stubPath);
        _hex = new HexCli(stubPath);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", _oldDataRoot);
        Environment.SetEnvironmentVariable("HEXVOICE_TEST_CLI_STATE", _oldState);
        Environment.SetEnvironmentVariable("HEXVOICE_TEST_CLI_LOG", _oldLog);
        Environment.SetEnvironmentVariable("HEXVOICE_TEST_CLI_FAIL_APPLY", _oldFail);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private string BackupPath => Path.Combine(_root, "hex-shortcut-backup.json");

    private void WriteState(Dictionary<string, string?> state) => File.WriteAllText(_statePath, JsonSerializer.Serialize(state));

    private Dictionary<string, string?> ReadState() =>
        JsonSerializer.Deserialize<Dictionary<string, string?>>(File.ReadAllText(_statePath))!;

    private static Dictionary<string, string?> Bindings(
        string? dictation = null,
        string? raw = null,
        string? second = null,
        string? terminal = null,
        string? pasteLast = null) => new(StringComparer.Ordinal)
    {
        [HexShortcuts.DictationKey] = dictation,
        [HexShortcuts.RawKey] = raw,
        [HexShortcuts.SecondKey] = second,
        [HexShortcuts.TerminalKey] = terminal,
        [HexShortcuts.PasteLastKey] = pasteLast,
    };

    private string[] CliLog() => File.Exists(_logPath) ? File.ReadAllLines(_logPath) : Array.Empty<string>();

    [Fact]
    public async Task Guard_WithChosenKeyChord_MovesConflictsAndRestoresThemOnStop()
    {
        var original = Bindings(
            dictation: "control+shift+space",
            second: "control+left-shift+space",
            pasteLast: "control+option+v");
        WriteState(original);
        var chord = HotkeyChord.ParseOrDefault("ctrl+shift+space");
        var guard = new HexShortcutGuard(_hex, chord);

        await guard.ApplyAsync(CancellationToken.None);

        Assert.True(guard.Applied);
        Assert.Equal(new[] { HexShortcuts.DictationKey, HexShortcuts.SecondKey }, guard.Conflicts.Select(c => c.Key).ToArray());
        var dictation = guard.Conflicts.Single(c => c.Key == HexShortcuts.DictationKey);
        Assert.Equal("control+shift+space", dictation.Binding);
        Assert.NotNull(dictation.Replacement);
        Assert.StartsWith("f", dictation.Replacement!, StringComparison.Ordinal);
        Assert.False(chord.ConflictsWithHexBinding(dictation.Replacement));
        Assert.Null(guard.Conflicts.Single(c => c.Key == HexShortcuts.SecondKey).Replacement);

        var running = ReadState();
        Assert.Equal(dictation.Replacement, running[HexShortcuts.DictationKey]);
        Assert.Null(running[HexShortcuts.SecondKey]);
        Assert.Equal("control+option+v", running[HexShortcuts.PasteLastKey]);
        Assert.True(File.Exists(BackupPath), "The crash-recovery backup should exist while the guard is applied.");
        var log = CliLog();
        Assert.Contains(log, line => line.StartsWith("settings get dictation_hotkey --json", StringComparison.Ordinal));
        Assert.Contains(log, line => line.StartsWith("settings apply ", StringComparison.Ordinal));

        await guard.RestoreAsync();

        var restored = ReadState();
        Assert.Equal(original, restored);
        Assert.False(File.Exists(BackupPath));
        Assert.False(guard.Applied);
        Assert.Empty(guard.Conflicts);
    }

    [Fact]
    public async Task Guard_WithDefaultChord_KeepsLegacyConflictsAndLeavesOthersAlone()
    {
        var original = Bindings(
            dictation: "control+option",
            raw: "control+option+v",
            pasteLast: "control+option");
        WriteState(original);
        var guard = new HexShortcutGuard(_hex);
        Assert.Empty(guard.Conflicts);

        await guard.ApplyAsync(CancellationToken.None);

        Assert.True(guard.Applied);
        Assert.Equal(new[] { HexShortcuts.DictationKey, HexShortcuts.PasteLastKey }, guard.Conflicts.Select(c => c.Key).ToArray());
        var running = ReadState();
        Assert.Equal("f18", running[HexShortcuts.DictationKey]);
        Assert.Null(running[HexShortcuts.PasteLastKey]);
        Assert.Equal("control+option+v", running[HexShortcuts.RawKey]);

        await guard.RestoreAsync();

        Assert.Equal(original, ReadState());
        Assert.False(File.Exists(BackupPath));
    }

    [Fact]
    public async Task Guard_WhenTheChosenChordIsF18_DoesNotParkDictationOnF18()
    {
        WriteState(Bindings(dictation: "f18"));
        var chord = HotkeyChord.ParseOrDefault("f18");
        var guard = new HexShortcutGuard(_hex, chord);

        await guard.ApplyAsync(CancellationToken.None);

        var conflict = Assert.Single(guard.Conflicts);
        Assert.Equal(HexShortcuts.DictationKey, conflict.Key);
        Assert.NotEqual("f18", conflict.Replacement);
        Assert.False(chord.ConflictsWithHexBinding(conflict.Replacement));
        var running = ReadState();
        Assert.Equal(conflict.Replacement, running[HexShortcuts.DictationKey]);

        await guard.RestoreAsync();

        Assert.Equal("f18", ReadState()[HexShortcuts.DictationKey]);
    }

    [Fact]
    public async Task Guard_WithAnyAltChord_DetectsSidedAndPlainHexBindings()
    {
        var original = Bindings(
            dictation: "control+right-option+space",
            raw: "control+left-option+space",
            second: "control+option+space",
            pasteLast: "control+option+v");
        WriteState(original);
        var chord = HotkeyChord.ParseOrDefault("ctrl+alt+space");
        var guard = new HexShortcutGuard(_hex, chord);

        await guard.ApplyAsync(CancellationToken.None);

        Assert.Equal(
            new[] { HexShortcuts.DictationKey, HexShortcuts.RawKey, HexShortcuts.SecondKey },
            guard.Conflicts.Select(c => c.Key).ToArray());
        var running = ReadState();
        Assert.Equal("f18", running[HexShortcuts.DictationKey]);
        Assert.Null(running[HexShortcuts.RawKey]);
        Assert.Null(running[HexShortcuts.SecondKey]);
        Assert.Equal("control+option+v", running[HexShortcuts.PasteLastKey]);

        await guard.RestoreAsync();

        Assert.Equal(original, ReadState());
    }

    [Fact]
    public async Task Guard_NonConflictingChosenChord_LeavesHexWithoutWritingABackup()
    {
        var original = Bindings(dictation: "f18", raw: "control+option", pasteLast: "control+option+v");
        WriteState(original);
        var chord = HotkeyChord.ParseOrDefault("ctrl+shift+space");
        var guard = new HexShortcutGuard(_hex, chord);

        await guard.ApplyAsync(CancellationToken.None);

        Assert.False(guard.Applied);
        Assert.Empty(guard.Conflicts);
        Assert.Equal(original, ReadState());
        Assert.False(File.Exists(BackupPath));
        Assert.DoesNotContain(CliLog(), line => line.StartsWith("settings apply", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Guard_WithSyncedDictationBinding_MovesItAsideThenRestoresTheChosenChord()
    {
        // Simulates the optional Hex sync: Hex's dictation_hotkey was set to the chosen chord when idle.
        var chord = HotkeyChord.ParseOrDefault("ctrl+left-alt+space");
        var hexBinding = chord.ToHexBinding();
        Assert.Equal("control+option+space", hexBinding);
        WriteState(Bindings(dictation: hexBinding, pasteLast: "control+option+v"));
        var guard = new HexShortcutGuard(_hex, chord);

        await guard.ApplyAsync(CancellationToken.None);

        var conflict = Assert.Single(guard.Conflicts);
        Assert.Equal(HexShortcuts.DictationKey, conflict.Key);
        Assert.Equal("f18", ReadState()[HexShortcuts.DictationKey]);

        await guard.RestoreAsync();

        Assert.Equal(hexBinding, ReadState()[HexShortcuts.DictationKey]);
    }

    [Fact]
    public async Task Guard_WhenHexRefusesTheTemporaryChange_ThrowsWithTheChosenChordAndLeavesNoBackup()
    {
        var original = Bindings(dictation: "control+shift+space");
        WriteState(original);
        Environment.SetEnvironmentVariable("HEXVOICE_TEST_CLI_FAIL_APPLY", "1");
        var chord = HotkeyChord.ParseOrDefault("ctrl+shift+space");
        var guard = new HexShortcutGuard(_hex, chord);

        var error = await Assert.ThrowsAsync<HexShortcutConflictException>(() => guard.ApplyAsync(CancellationToken.None));

        Assert.Contains("Ctrl + Shift + Space", error.Message);
        Assert.Contains("F18", error.Message);
        Assert.False(guard.Applied);
        Assert.False(File.Exists(BackupPath));
        Assert.Equal(original, ReadState());
    }

    [Fact]
    public async Task RecoverStale_WithChosenChordRestoresTheOriginalBackup()
    {
        WriteState(Bindings(dictation: "f18", pasteLast: "control+option"));
        File.WriteAllText(BackupPath, "{\"dictation_hotkey\":{\"Original\":\"control+shift+space\",\"Temporary\":\"f18\"}}");

        await HexShortcutGuard.RecoverStaleAsync(_hex, CancellationToken.None);

        Assert.Equal("control+shift+space", ReadState()[HexShortcuts.DictationKey]);
        Assert.False(File.Exists(BackupPath));
    }

    [Fact]
    public async Task ApplySettingsAsync_WritesTheSyncedHexBindingAndReportsRefusal()
    {
        WriteState(Bindings(dictation: "left-option"));
        var chord = HotkeyChord.ParseOrDefault("ctrl+shift+space");

        await HexShortcutGuard.ApplySettingsAsync(
            _hex,
            new Dictionary<string, string?> { [HexShortcuts.DictationKey] = chord.ToHexBinding() },
            CancellationToken.None);

        Assert.Equal("control+shift+space", ReadState()[HexShortcuts.DictationKey]);

        Environment.SetEnvironmentVariable("HEXVOICE_TEST_CLI_FAIL_APPLY", "1");
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => HexShortcutGuard.ApplySettingsAsync(
            _hex,
            new Dictionary<string, string?> { [HexShortcuts.DictationKey] = "control+option" },
            CancellationToken.None));
        Assert.Contains("Hex refused the shortcut change", error.Message);
        Assert.Contains("simulated", error.Message);
        Assert.Equal("control+shift+space", ReadState()[HexShortcuts.DictationKey]);
    }

    [Fact]
    public void FindConflicts_UsesTheChosenChordAndNeverSuggestsTheChosenKey()
    {
        var bindings = Bindings(
            dictation: "control+shift+space",
            raw: "control+option+space",
            second: "control+right-option+space",
            pasteLast: "control+option");
        var chord = HotkeyChord.ParseOrDefault("ctrl+shift+space");

        var conflicts = HexShortcuts.FindConflicts(bindings, chord);

        var conflict = Assert.Single(conflicts);
        Assert.Equal(HexShortcuts.DictationKey, conflict.Key);
        Assert.NotNull(conflict.Replacement);
        Assert.StartsWith("f", conflict.Replacement!, StringComparison.Ordinal);
        Assert.False(chord.ConflictsWithHexBinding(conflict.Replacement));

        var f18 = HotkeyChord.ParseOrDefault("f18");
        var f18Conflict = Assert.Single(HexShortcuts.FindConflicts(Bindings(dictation: "f18"), f18));
        Assert.NotEqual("f18", f18Conflict.Replacement);
        Assert.False(f18.ConflictsWithHexBinding(f18Conflict.Replacement));
    }
}
