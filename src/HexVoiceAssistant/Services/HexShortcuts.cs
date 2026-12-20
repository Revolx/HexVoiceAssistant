using System.Text;
using System.Text.Json;

namespace HexVoiceAssistant;

public sealed record HexShortcutConflict(string Key, string Binding, string? Replacement, string Label);

public sealed class HexShortcutConflictException : Exception
{
    public HexShortcutConflictException(string message) : base(message) { }
    public HexShortcutConflictException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>
/// Keeps Hex's own dictation shortcuts out of the way of the app's push-to-talk chord (Ctrl + Alt by default,
/// or the shortcut chosen in Settings). Hex and the app use different triggers by design (the app calls the
/// Hex CLI); the Settings page keeps Hex's dictation_hotkey different from push-to-talk, never writing the
/// same chord to both. If a Hex shortcut still overlaps the app chord (for example after an external edit),
/// pressing the app chord would trigger Hex natively as well. On PTT start any conflicting Hex shortcuts are
/// moved to safe bindings (a free F-key, or off for optional extras) and restored when the assistant stops.
/// A small backup file allows recovery if the app exits unexpectedly.
/// </summary>
public static class HexShortcuts
{
    public const string DictationKey = "dictation_hotkey";
    /// <summary>Hex's factory dictation shortcut (Left Alt). Used by "Use Hex default (Left Alt)".</summary>
    public const string DefaultDictationBinding = "left-option";
    public const string RawKey = "raw_dictation_hotkey";
    public const string SecondKey = "second_dictation_hotkey";
    public const string TerminalKey = "terminal_paste_hotkey";
    public const string PasteLastKey = "paste_last_hotkey";
    private static readonly string[] Keys = { DictationKey, RawKey, SecondKey, TerminalKey, PasteLastKey };
    private static readonly string[] SafeDictationCandidates = { "f18", "f19", "f20", "f21", "f22", "f23" };

    /// <summary>True when a Hex shortcut would also fire for the default push-to-talk chord (Ctrl + Alt).</summary>
    public static bool ConflictsWithPushToTalk(string? binding) => ConflictsWithPushToTalk(binding, HotkeyChord.Default);

    /// <summary>True when a Hex shortcut would also fire when the chosen push-to-talk chord is pressed.</summary>
    public static bool ConflictsWithPushToTalk(string? binding, HotkeyChord chord) => chord.ConflictsWithHexBinding(binding);

    public static IReadOnlyList<HexShortcutConflict> FindConflicts(IReadOnlyDictionary<string, string?> bindings) =>
        FindConflicts(bindings, HotkeyChord.Default);

    public static IReadOnlyList<HexShortcutConflict> FindConflicts(IReadOnlyDictionary<string, string?> bindings, HotkeyChord chord)
    {
        var conflicts = new List<HexShortcutConflict>();
        if (!bindings.TryGetValue(DictationKey, out var dictation) || !chord.ConflictsWithHexBinding(dictation)) dictation = null;
        if (dictation is not null) conflicts.Add(new HexShortcutConflict(DictationKey, dictation, ChooseSafeDictation(bindings, chord), "Hex's dictation shortcut"));
        foreach (var (key, label, replacement) in new[]
        {
            (RawKey, "Hex's raw dictation shortcut", (string?)null),
            (SecondKey, "Hex's second dictation shortcut", (string?)null),
            (TerminalKey, "Hex's terminal dictation shortcut", (string?)null),
            (PasteLastKey, "Hex's Paste Last shortcut", (string?)null),
        })
        {
            if (bindings.TryGetValue(key, out var binding) && chord.ConflictsWithHexBinding(binding)) conflicts.Add(new HexShortcutConflict(key, binding!, replacement, label));
        }
        return conflicts;
    }

    /// <summary>
    /// Reads Hex's current dictation_hotkey through "hex settings get". Returns null only when Hex reports it
    /// as "none"; throws InvalidOperationException when Hex is missing/refuses/times out so callers can show it.
    /// </summary>
    internal static async Task<string?> ReadDictationBindingAsync(HexCli hex, CancellationToken cancellationToken)
    {
        var result = await hex.RunAsync(new[] { "settings", "get", DictationKey, "--json" }, TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);
        if (result.TimedOut) throw new InvalidOperationException("Hex did not answer while reading its dictation shortcut.");
        if (result.ExitCode != 0) throw new InvalidOperationException("Could not read Hex's dictation shortcut. " + Describe(result));
        return ParseHotkey(result.StandardOutput);
    }


    /// <summary>Reads Hex's shortcut_mode choice ("hold" or "toggle"); unknown/failure defaults to "hold".</summary>
    internal static async Task<string> ReadShortcutModeAsync(HexCli hex, CancellationToken cancellationToken)
    {
        try
        {
            var result = await hex.RunAsync(new[] { "settings", "get", "shortcut_mode", "--json" }, TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);
            if (result.TimedOut || result.ExitCode != 0) return "hold";
            return ParseSettingValue(result.StandardOutput, "shortcut_mode") ?? "hold";
        }
        catch (HexCliException)
        {
            return "hold";
        }
    }

    /// <summary>Extracts one setting's string value from a "hex settings get" reply (JSON or plain text).</summary>
    internal static string? ParseSettingValue(string? output, string key)
    {
        var text = (output ?? string.Empty).Trim();
        if (text.Length == 0) return null;
        if (text.StartsWith("{", StringComparison.Ordinal))
        {
            try
            {
                using var document = JsonDocument.Parse(text);
                if (document.RootElement.TryGetProperty("settings", out var settings) && settings.ValueKind == JsonValueKind.Array)
                {
                    foreach (var entry in settings.EnumerateArray())
                    {
                        if (!entry.TryGetProperty("key", out var name) || name.ValueKind != JsonValueKind.String) continue;
                        if (!string.Equals(name.GetString(), key, StringComparison.OrdinalIgnoreCase)) continue;
                        if (!entry.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.String) return null;
                        var setting = value.GetString();
                        return string.IsNullOrWhiteSpace(setting) || setting.Trim().Equals("none", StringComparison.OrdinalIgnoreCase) ? null : setting.Trim();
                    }
                }
                return null;
            }
            catch (JsonException)
            {
                // fall through to the plain-text form
            }
        }
        return text.Equals("none", StringComparison.OrdinalIgnoreCase) ? null : text;
    }

    /// <summary>
    /// True when "hex status --json" reports capture.state=idle and pending_jobs=0 (Hex is not recording or
    /// transcribing anything). Used to wait for Hex's native dictation to finish selecting/pasting after stop.
    /// </summary>
    internal static bool TryParseCaptureIdle(string? json, out bool idle)
    {
        idle = false;
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;
            if (!root.TryGetProperty("capture", out var capture) || capture.ValueKind != JsonValueKind.Object) return false;
            if (!capture.TryGetProperty("state", out var state) || state.ValueKind != JsonValueKind.String) return false;
            var text = state.GetString();
            if (text is null) return false;
            var pending = 0;
            if (capture.TryGetProperty("pending_jobs", out var pendingElement) && pendingElement.ValueKind == JsonValueKind.Number) pendingElement.TryGetInt32(out pending);
            idle = string.Equals(text, "idle", StringComparison.OrdinalIgnoreCase) && pending == 0;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    internal static async Task<Dictionary<string, string?>> ReadBindingsAsync(HexCli hex, CancellationToken cancellationToken)
    {
        var bindings = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var key in Keys)
        {
            var result = await hex.RunAsync(new[] { "settings", "get", key, "--json" }, TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);
            if (result.TimedOut || result.ExitCode != 0)
            {
                if (key == DictationKey)
                    throw new InvalidOperationException("Could not read Hex's dictation shortcut. " + Describe(result));
                bindings[key] = null;
                continue;
            }
            bindings[key] = ParseHotkey(result.StandardOutput);
        }
        return bindings;
    }

    internal static string? ParseHotkey(string? output)
    {
        var text = (output ?? string.Empty).Trim();
        if (text.Length == 0) return null;
        if (text.StartsWith("{", StringComparison.Ordinal))
        {
            try
            {
                using var document = JsonDocument.Parse(text);
                if (document.RootElement.TryGetProperty("settings", out var settings) && settings.ValueKind == JsonValueKind.Array)
                {
                    foreach (var entry in settings.EnumerateArray())
                    {
                        if (!entry.TryGetProperty("key", out var key) || !string.Equals(key.GetString(), DictationKey, StringComparison.OrdinalIgnoreCase) && !Keys.Contains(key.GetString() ?? string.Empty, StringComparer.OrdinalIgnoreCase)) continue;
                        if (entry.TryGetProperty("value", out var value))
                        {
                            if (value.ValueKind == JsonValueKind.Null) return null;
                            if (value.ValueKind == JsonValueKind.String)
                            {
                                var name = value.GetString();
                                return string.IsNullOrWhiteSpace(name) || string.Equals(name.Trim(), "none", StringComparison.OrdinalIgnoreCase) ? null : name.Trim();
                            }
                        }
                        return null;
                    }
                }
            }
            catch (JsonException)
            {
            }
        }
        return string.Equals(text, "none", StringComparison.OrdinalIgnoreCase) ? null : text;
    }

    internal static string ChooseSafeDictation(IReadOnlyDictionary<string, string?> bindings, HotkeyChord chord)
    {
        var used = bindings.Values.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value!.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in SafeDictationCandidates)
        {
            if (used.Contains(candidate)) continue;
            if (chord.ConflictsWithHexBinding(candidate)) continue;
            return candidate;
        }
        foreach (var candidate in SafeDictationCandidates)
        {
            if (!chord.ConflictsWithHexBinding(candidate)) return candidate;
        }
        return SafeDictationCandidates[0];
    }

    private static string Describe(HexRunResult result)
    {
        var text = result.CombinedOutput.Replace("\r", " ").Replace("\n", " ").Trim();
        if (text.Length == 0) return "Hex exited with code " + result.ExitCode + ".";
        return text.Length <= 180 ? text : text[..177] + "...";
    }
}

/// <summary>Per-run guard that temporarily rebinds conflicting Hex shortcuts and restores them on stop (with crash backup).</summary>
public sealed class HexShortcutGuard
{
    private sealed record BackupEntry(string? Original, string? Temporary);

    private readonly HexCli _hex;
    private readonly HotkeyChord _pushToTalkChord;
    private Dictionary<string, string?> _originals = new(StringComparer.Ordinal);
    private bool _applied;

    public IReadOnlyList<HexShortcutConflict> Conflicts { get; private set; } = Array.Empty<HexShortcutConflict>();
    public bool Applied => _applied;

    public HexShortcutGuard(HexCli hex) : this(hex, HotkeyChord.Default)
    {
    }

    public HexShortcutGuard(HexCli hex, HotkeyChord? pushToTalkChord)
    {
        _hex = hex;
        _pushToTalkChord = pushToTalkChord ?? HotkeyChord.Default;
    }

    public async Task ApplyAsync(CancellationToken cancellationToken)
    {
        await RecoverStaleAsync(_hex, cancellationToken).ConfigureAwait(false);
        var bindings = await HexShortcuts.ReadBindingsAsync(_hex, cancellationToken).ConfigureAwait(false);
        var conflicts = HexShortcuts.FindConflicts(bindings, _pushToTalkChord);
        if (conflicts.Count == 0) return;

        var backup = conflicts.ToDictionary(
            conflict => conflict.Key,
            conflict => new BackupEntry(bindings.TryGetValue(conflict.Key, out var original) ? original : null, conflict.Replacement),
            StringComparer.Ordinal);
        WriteBackup(backup);
        var payload = conflicts.ToDictionary(conflict => conflict.Key, conflict => conflict.Replacement, StringComparer.Ordinal);
        try
        {
            await ApplySettingsAsync(_hex, payload, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            TryDeleteBackup();
            if (ex is OperationCanceledException) throw;
            var safe = HexShortcuts.ChooseSafeDictation(bindings, _pushToTalkChord).ToUpperInvariant();
            throw new HexShortcutConflictException(
                "Hex's dictation shortcut collides with " + _pushToTalkChord.Display + " and could not be adjusted automatically. Set Hex's dictation shortcut to " + safe +
                " (or any shortcut other than " + _pushToTalkChord.Display + ") in Hex, then try again. " + ex.Message, ex);
        }

        _originals = backup.ToDictionary(entry => entry.Key, entry => entry.Value.Original, StringComparer.Ordinal);
        Conflicts = conflicts;
        _applied = true;
        AppLog.Info("HEX_HOTKEY_TEMP_REBIND: " + string.Join("; ", conflicts.Select(conflict => conflict.Key + "=" + conflict.Binding + " -> " + (conflict.Replacement ?? "none"))));
    }

    public async Task RestoreAsync()
    {
        if (!_applied && _originals.Count == 0) return;
        try
        {
            await ApplySettingsAsync(_hex, _originals, CancellationToken.None).ConfigureAwait(false);
            AppLog.Info("HEX_HOTKEY_RESTORED: " + string.Join("; ", _originals.Select(pair => pair.Key + "=" + (pair.Value ?? "none"))));
            TryDeleteBackup();
            _originals = new Dictionary<string, string?>(StringComparer.Ordinal);
            Conflicts = Array.Empty<HexShortcutConflict>();
            _applied = false;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            AppLog.Error("HEX_HOTKEY_RESTORE_FAILED: " + ex.Message);
            throw;
        }
    }

    /// <summary>Restores a backup left by a previous run that exited before it could restore Hex's shortcuts.</summary>
    public static async Task RecoverStaleAsync(HexCli hex, CancellationToken cancellationToken)
    {
        var path = BackupPath;
        if (!File.Exists(path)) return;
        Dictionary<string, BackupEntry> backup;
        try
        {
            backup = JsonSerializer.Deserialize<Dictionary<string, BackupEntry>>(File.ReadAllText(path)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            AppLog.Warn("HEX_HOTKEY_BACKUP_UNREADABLE: " + ex.Message);
            TryDeleteBackup();
            return;
        }
        if (backup.Count == 0)
        {
            TryDeleteBackup();
            return;
        }
        try
        {
            var current = await HexShortcuts.ReadBindingsAsync(hex, cancellationToken).ConfigureAwait(false);
            var restore = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var (key, entry) in backup)
            {
                if (!current.TryGetValue(key, out var value)) continue;
                var sameTemporary = string.Equals(value ?? string.Empty, entry.Temporary ?? string.Empty, StringComparison.OrdinalIgnoreCase);
                if (sameTemporary) restore[key] = entry.Original;
            }
            if (restore.Count > 0)
            {
                await ApplySettingsAsync(hex, restore, cancellationToken).ConfigureAwait(false);
                AppLog.Info("HEX_HOTKEY_RECOVERED: " + string.Join("; ", restore.Select(pair => pair.Key + "=" + (pair.Value ?? "none"))));
            }
            TryDeleteBackup();
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("HEX_HOTKEY_RECOVERY_FAILED: " + ex.Message);
        }
    }

    private static string BackupPath => Path.Combine(AppPaths.DataRoot, "hex-shortcut-backup.json");

    private static void WriteBackup(Dictionary<string, BackupEntry> backup)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataRoot);
            var json = JsonSerializer.Serialize(backup, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(BackupPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("HEX_HOTKEY_BACKUP_FAILED: " + ex.Message);
        }
    }

    internal static void TryDeleteBackup()
    {
        try { if (File.Exists(BackupPath)) File.Delete(BackupPath); } catch { }
    }

    internal static async Task ApplySettingsAsync(HexCli hex, IReadOnlyDictionary<string, string?> values, CancellationToken cancellationToken)
    {
        var temporary = Path.Combine(Path.GetTempPath(), "HexVoiceAssistant-hotkeys-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var json = JsonSerializer.Serialize(values);
            File.WriteAllText(temporary, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            var result = await hex.RunAsync(new[] { "settings", "apply", temporary, "--json" }, TimeSpan.FromSeconds(12), cancellationToken).ConfigureAwait(false);
            if (result.TimedOut) throw new InvalidOperationException("Hex did not answer while changing its shortcuts.");
            if (result.ExitCode != 0) throw new InvalidOperationException("Hex refused the shortcut change: " + HexShortcutGuard.Describe(result));
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); } catch { }
        }
    }

    private static string Describe(HexRunResult result)
    {
        var text = result.CombinedOutput.Replace("\r", " ").Replace("\n", " ").Trim();
        if (text.Length == 0) return "exit code " + result.ExitCode;
        return text.Length <= 180 ? text : text[..177] + "...";
    }
}
