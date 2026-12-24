using System.Security.Cryptography;
using System.Text;

namespace HexVoiceAssistant;

/// <summary>
/// 0.44 free-tier state that must survive an edit of app-settings.json. The authoritative System Detailed-view
/// preview counter lives in a small checksummed binary file next to the settings (AppPaths.DataRoot, so every
/// data root - a real install, a test or a harness phase - has its own state and a fresh data root starts at 0).
/// The effective count is max(app-settings.json value, protected value), so lowering or deleting
/// AppSettings.SystemDetailedPreviewUses cannot grant extra previews. A missing state file counts as 0; a damaged
/// or unreadable one counts as exhausted so tampering cannot unlock previews. This is a casual-edit barrier, not a
/// cryptographic licence: a determined local user can always delete local state.
/// </summary>
internal static class FreeTierState
{
    internal const string FileName = "free-tier-state.dat";
    private const byte FileVersion = 1;
    private const int HeaderLength = 6; // magic + version + uses
    private const int ChecksumLength = 32;
    private const int FileLength = HeaderLength + ChecksumLength;
    private static readonly byte[] Magic = { (byte)'H', (byte)'X', (byte)'F', (byte)'T' };
    private static readonly byte[] ChecksumKey = Encoding.ASCII.GetBytes("HexVoiceAssistant.FreeTierState.v1");

    /// <summary>The protected counter file for the current data root (honours HEXVOICE_DATA_ROOT).</summary>
    internal static string StatePath => Path.Combine(AppPaths.DataRoot, FileName);

    /// <summary>Reads the protected counter: missing = 0, valid = stored uses, damaged/unreadable = exhausted (2).</summary>
    internal static int ReadDetailedPreviewUses()
    {
        var bytes = TryReadState();
        if (bytes is null) return 0;
        if (!TryDecode(bytes, out var uses))
        {
            AppLog.Warn("FREE_TIER_STATE_INVALID: the saved free-tier state is damaged or unreadable; treating free Detailed previews as used up.");
            return FreeTierPolicy.FreeDetailedSystemPreviewLimit;
        }
        return uses;
    }

    /// <summary>Effective uses = larger of the app-settings.json value and the protected counter, in 0..2.</summary>
    internal static int EffectiveDetailedPreviewUses(int settingsUses)
    {
        var fromSettings = FreeTierPolicy.NormalizeDetailedPreviewUses(settingsUses);
        return Math.Max(fromSettings, ReadDetailedPreviewUses());
    }

    /// <summary>
    /// Mirrors a consumed preview count into the protected state. Monotonic: an existing higher value (or a damaged
    /// state) is never lowered. Never throws; a write failure is logged and the app-settings.json value still applies.
    /// </summary>
    internal static bool RecordDetailedPreviewUses(int uses)
    {
        var normalized = FreeTierPolicy.NormalizeDetailedPreviewUses(uses);
        var value = Math.Max(normalized, ReadDetailedPreviewUses());
        var path = StatePath;
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            try
            {
                File.WriteAllBytes(temp, Encode(value));
                File.Move(temp, path, overwrite: true);
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            }
            AppLog.Info("FREE_TIER_STATE_SAVED uses=" + value);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
        {
            AppLog.Warn("FREE_TIER_STATE_SAVE_FAILED: " + ex.GetType().Name + ": " + ex.Message);
            return false;
        }
    }

    /// <summary>Null = no state file yet (fresh data root). An unreadable file returns an empty array (= damaged).</summary>
    private static byte[]? TryReadState()
    {
        try
        {
            var path = StatePath;
            if (!File.Exists(path)) return null;
            return File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
        {
            AppLog.Warn("FREE_TIER_STATE_UNREADABLE: " + ex.GetType().Name + ": " + ex.Message);
            return Array.Empty<byte>();
        }
    }

    private static byte[] Encode(int uses)
    {
        var bytes = new byte[FileLength];
        Magic.CopyTo(bytes, 0);
        bytes[4] = FileVersion;
        bytes[5] = (byte)FreeTierPolicy.NormalizeDetailedPreviewUses(uses);
        Checksum(bytes.AsSpan(0, HeaderLength)).CopyTo(bytes.AsSpan(HeaderLength));
        return bytes;
    }

    private static bool TryDecode(byte[] bytes, out int uses)
    {
        uses = FreeTierPolicy.FreeDetailedSystemPreviewLimit;
        if (bytes.Length != FileLength) return false;
        if (!bytes.AsSpan(0, Magic.Length).SequenceEqual(Magic)) return false;
        if (bytes[4] != FileVersion) return false;
        var expected = Checksum(bytes.AsSpan(0, HeaderLength));
        if (!CryptographicOperations.FixedTimeEquals(expected, bytes.AsSpan(HeaderLength, ChecksumLength))) return false;
        if (bytes[5] > FreeTierPolicy.FreeDetailedSystemPreviewLimit) return false;
        uses = bytes[5];
        return true;
    }

    private static byte[] Checksum(ReadOnlySpan<byte> header)
    {
        var buffer = new byte[ChecksumKey.Length + header.Length];
        ChecksumKey.CopyTo(buffer, 0);
        header.CopyTo(buffer.AsSpan(ChecksumKey.Length));
        return SHA256.HashData(buffer);
    }
}
