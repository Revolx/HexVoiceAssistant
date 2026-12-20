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
    private readonly string? _oldFailGet;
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
        _oldFailGet = Environment.GetEnvironmentVariable("HEXVOICE_TEST_CLI_FAIL_GET");

        Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", _root);
        Environment.SetEnvironmentVariable("HEXVOICE_TEST_CLI_STATE", _statePath);
        Environment.SetEnvironmentVariable("HEXVOICE_TEST_CLI_LOG", _logPath);
        Environment.SetEnvironmentVariable("HEXVOICE_TEST_CLI_FAIL_APPLY", null);
        Environment.SetEnvironmentVariable("HEXVOICE_TEST_CLI_FAIL_GET", null);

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
        Environment.SetEnvironmentVariable("HEXVOICE_TEST_CLI_FAIL_GET", _oldFailGet);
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
    public async Task Guard_WhenHexDictationEqualsChosenChord_MovesItAsideThenRestoresTheChosenChord()
    {
        // The app never sets Hex's dictation to the same chord; if it is equal anyway (external edit or a 0.23.0
        // same-chord sync), the guard still parks it while running and restores the chosen chord on stop.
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
    public async Task ApplySettingsAsync_WritesTheDictationBindingAndReportsRefusal()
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

    [Fact]
    public void FindConflicts_DefaultCtrlAlt_ConflictsWithEitherAlt_ButNotHexDefaultLeftAlt()
    {
        // Hex's factory default is Left Alt alone: it never collides with the Ctrl + Alt push-to-talk chord.
        var defaults = Bindings(dictation: "left-option", pasteLast: "control+option+v");
        Assert.Empty(HexShortcuts.FindConflicts(defaults));

        // Ctrl + Alt (either Alt) collides with any of these modifier-only Ctrl+Alt-equivalent Hex bindings.
        foreach (var binding in new[] { "control+left-option", "control+right-option", "control+option", "control+left-option+right-option" })
        {
            var conflict = Assert.Single(HexShortcuts.FindConflicts(Bindings(dictation: binding)));
            Assert.Equal(HexShortcuts.DictationKey, conflict.Key);
            Assert.False(HotkeyChord.Default.ConflictsWithHexBinding(conflict.Replacement));
        }

        // A Hex chord with an extra key or a different modifier set is not a collision.
        Assert.Empty(HexShortcuts.FindConflicts(Bindings(dictation: "control+option+v")));
        Assert.Empty(HexShortcuts.FindConflicts(Bindings(dictation: "control+shift+option")));
        Assert.Empty(HexShortcuts.FindConflicts(Bindings(dictation: "control+shift")));
        Assert.Empty(HexShortcuts.FindConflicts(Bindings(dictation: null)));
    }

    [Fact]
    public void DefaultPushToTalk_AndHexDefaultDictation_AreDifferent()
    {
        // The correction's central rule: the recommended app shortcut and Hex's default dictation must not overlap.
        Assert.Equal("ctrl+alt", HotkeyChord.Default.Canonical);
        Assert.Equal("left-option", HexShortcuts.DefaultDictationBinding);
        Assert.False(HotkeyChord.Default.ConflictsWithHexBinding(HexShortcuts.DefaultDictationBinding));
        Assert.Equal("Left Alt", HotkeyChord.DescribeHexBinding(HexShortcuts.DefaultDictationBinding));

        // Every candidate Hex shortcut that equals the push-to-talk chord is rejected by the same overlap check.
        Assert.True(HotkeyChord.Default.ConflictsWithHexBinding("control+option"));
        Assert.False(HotkeyChord.ParseOrDefault("ctrl+shift+space").ConflictsWithHexBinding("left-option"));
        Assert.False(HotkeyChord.ParseOrDefault("ctrl+alt+space").ConflictsWithHexBinding("left-option"));
        Assert.True(HotkeyChord.ParseOrDefault("ctrl+shift+space").ConflictsWithHexBinding("control+shift+space"));
    }

    [Fact]
    public async Task ReadDictationBindingAsync_ReadsHexDictationAndReportsUnavailable()
    {
        WriteState(Bindings(dictation: "left-option", pasteLast: "control+option+v"));
        Assert.Equal("left-option", await HexShortcuts.ReadDictationBindingAsync(_hex, CancellationToken.None));

        WriteState(Bindings(dictation: "control+shift+space"));
        Assert.Equal("control+shift+space", await HexShortcuts.ReadDictationBindingAsync(_hex, CancellationToken.None));

        WriteState(Bindings(dictation: null));
        Assert.Null(await HexShortcuts.ReadDictationBindingAsync(_hex, CancellationToken.None));

        // Missing dictation_hotkey in Hex's state: "Could not read Hex's dictation shortcut."
        WriteState(new Dictionary<string, string?>(StringComparer.Ordinal));
        var missing = await Assert.ThrowsAsync<InvalidOperationException>(() => HexShortcuts.ReadDictationBindingAsync(_hex, CancellationToken.None));
        Assert.Contains("Could not read Hex's dictation shortcut", missing.Message);
        Assert.Contains("missing from state", missing.Message);

        // Hex unavailable / refusing get: same friendly failure (the Settings card shows "Hex unavailable").
        WriteState(Bindings(dictation: "left-option"));
        Environment.SetEnvironmentVariable("HEXVOICE_TEST_CLI_FAIL_GET", "1");
        var unavailable = await Assert.ThrowsAsync<InvalidOperationException>(() => HexShortcuts.ReadDictationBindingAsync(_hex, CancellationToken.None));
        Assert.Contains("Could not read Hex's dictation shortcut", unavailable.Message);
        Assert.Contains("simulated", unavailable.Message);
    }
}
