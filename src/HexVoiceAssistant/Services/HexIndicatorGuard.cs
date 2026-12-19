using System.Text;
using System.Text.Json;

namespace HexVoiceAssistant;

/// <summary>
/// Temporarily hides Hex's own recording HUD while Hex Voice Assistant is listening hands-free.
/// Hex shows its HUD whenever a dictation starts; with the assistant's on-screen bubble that produced a second
/// floating popup in the middle of the screen. We set Hex's documented indicator_position to hidden for the
/// duration of hands-free and restore the user's original value on stop or on the next launch (marker file).
/// Best-effort only: failures never block hands-free, and quiet tests leave Hex settings alone.
/// </summary>
internal sealed class HexIndicatorGuard
{
    private const string MarkerFileName = "hex-hud-restore.txt";
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _original;
    private bool _changed;

    private static string MarkerPath => Path.Combine(AppPaths.DataRoot, MarkerFileName);

    /// <summary>Reads Hex's indicator position from `hex settings get indicator_position --json`.</summary>
    internal static string? ParseIndicatorPosition(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return null;
            if (!document.RootElement.TryGetProperty("settings", out var settings) || settings.ValueKind != JsonValueKind.Array) return null;
            foreach (var item in settings.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                if (!item.TryGetProperty("key", out var key) || key.ValueKind != JsonValueKind.String) continue;
                if (!string.Equals(key.GetString(), "indicator_position", StringComparison.Ordinal)) continue;
                if (!item.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.String) return null;
                var position = value.GetString();
                return position is "top" or "bottom" or "hidden" ? position : null;
            }
        }
        catch (JsonException) { }
        return null;
    }

    /// <summary>Hides Hex's dictation HUD if the user currently has it at top/bottom. Returns true when changed.</summary>
    public async Task<bool> HideAsync(HexCli? hex, CancellationToken token)
    {
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (UiTestMode.Quiet || hex is null || _changed) return false;
            // Harnesses and fake-Hex tests set HEXVOICE_HEX_PATH; never change the real Hex setting from a test.
            if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("HEXVOICE_HEX_PATH"))) return false;
            HexRunResult read;
            try
            {
                read = await hex.RunAsync(new[] { "settings", "get", "indicator_position", "--json" }, TimeSpan.FromSeconds(4), token).ConfigureAwait(false);
            }
            catch (HexCliException ex)
            {
                AppLog.Warn("HUD_HIDE_SKIPPED: " + ex.Message);
                return false;
            }
            var original = read.ExitCode == 0 ? ParseIndicatorPosition(read.StandardOutput) : null;
            if (original is null)
            {
                AppLog.Warn("HUD_HIDE_SKIPPED: could not read Hex indicator position");
                return false;
            }
            if (original == "hidden") return false;
            try
            {
                Directory.CreateDirectory(AppPaths.DataRoot);
                await File.WriteAllTextAsync(MarkerPath, original, new UTF8Encoding(false), token).ConfigureAwait(false);
                var set = await hex.RunAsync(new[] { "settings", "set", "indicator_position", "hidden" }, TimeSpan.FromSeconds(4), token).ConfigureAwait(false);
                if (set.ExitCode != 0)
                {
                    TryDeleteMarker();
                    AppLog.Warn("HUD_HIDE_FAILED: settings set exit " + set.ExitCode);
                    return false;
                }
                _original = original;
                _changed = true;
                AppLog.Info("HUD_SUPPRESSED: Hex indicator hidden during hands-free");
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HexCliException)
            {
                TryDeleteMarker();
                AppLog.Warn("HUD_HIDE_FAILED: " + ex.GetType().Name + ": " + ex.Message);
                return false;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Restores the indicator position captured by HideAsync. Safe to call repeatedly and after failures.</summary>
    public async Task RestoreAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!_changed) return;
            var original = _original ?? "top";
            _changed = false;
            _original = null;
            var hex = HexCli.Locate();
            if (hex is null) return;
            try
            {
                var set = await hex.RunAsync(new[] { "settings", "set", "indicator_position", original }, TimeSpan.FromSeconds(4), CancellationToken.None).ConfigureAwait(false);
                if (set.ExitCode == 0)
                {
                    TryDeleteMarker();
                    AppLog.Info("HUD_RESTORED: " + original);
                }
                else
                {
                    AppLog.Warn("HUD_RESTORE_FAILED: settings set exit " + set.ExitCode);
                }
            }
            catch (HexCliException ex)
            {
                AppLog.Warn("HUD_RESTORE_FAILED: " + ex.Message);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>If a previous run left the marker behind (crash/kill), put Hex's indicator position back.</summary>
    public static async Task RestoreLeftoverAsync()
    {
        if (UiTestMode.Quiet) return;
        try
        {
            var marker = MarkerPath;
            if (!File.Exists(marker)) return;
            var original = (await File.ReadAllTextAsync(marker).ConfigureAwait(false)).Trim();
            if (original is not ("top" or "bottom")) { TryDeleteMarker(); return; }
            var hex = HexCli.Locate();
            if (hex is null) return;
            var set = await hex.RunAsync(new[] { "settings", "set", "indicator_position", original }, TimeSpan.FromSeconds(4), CancellationToken.None).ConfigureAwait(false);
            if (set.ExitCode == 0)
            {
                TryDeleteMarker();
                AppLog.Info("HUD_RESTORED_LEFTOVER: " + original);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HexCliException)
        {
            AppLog.Warn("HUD_RESTORE_LEFTOVER_FAILED: " + ex.Message);
        }
    }

    private static void TryDeleteMarker()
    {
        try { if (File.Exists(MarkerPath)) File.Delete(MarkerPath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
