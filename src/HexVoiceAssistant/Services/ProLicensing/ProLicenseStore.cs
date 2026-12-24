using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace HexVoiceAssistant;

internal enum ProLicenseState
{
    Missing,
    Valid,
    Invalid,
}

/// <summary>Result of re-reading and re-verifying the local redeemed-licence file. Metadata only: never the code.</summary>
internal sealed class ProLicenseCheck
{
    public ProLicenseState State { get; init; } = ProLicenseState.Missing;
    public string Reason { get; init; } = "missing";
    public string Message { get; init; } = string.Empty;
    public string CodeId { get; init; } = string.Empty;
    public string DeviceShort { get; init; } = string.Empty;
    public ProCodeStatus CodeStatus { get; init; } = ProCodeStatus.Missing;
    public DateOnly? IssuedOn { get; init; }
    public bool IsValid => State == ProLicenseState.Valid;
}

internal enum ProRedeemOutcome { Redeemed, Rejected, SaveFailed }

/// <summary>Result of a redeem attempt. Message is always safe to show inline in the dialog.</summary>
internal sealed class ProRedeemResult
{
    public ProRedeemOutcome Outcome { get; init; }
    public bool Success => Outcome == ProRedeemOutcome.Redeemed;
    public string Message { get; init; } = string.Empty;
    public ProCodeValidation Validation { get; init; } = new();
    public string CodeId => Validation.CodeId;
}

/// <summary>
/// 0.43 local redeemed Pro entitlement: reads and writes pro-license.json under <see cref="AppPaths.DataRoot"/>
/// (so HEXVOICE_DATA_ROOT is respected). The file only stores the signed code; every load re-verifies the ECDSA
/// signature against the embedded owner public key AND that the code's device binding matches this PC. A missing,
/// damaged, tampered or other-PC licence never grants Pro. The code itself is device-bound and not a secret, so
/// the file is plain JSON; the full code is never written to the activity log.
/// </summary>
internal sealed class ProLicenseStore
{
    public const string FileName = "pro-license.json";
    public const string FileFormat = "hexvoice-pro-license";
    public const int FileVersion = 1;

    private const string UnreadableMessage = "The saved Pro licence on this PC could not be read. You can redeem a new code.";
    private const string InvalidFileMessage = "The saved Pro licence on this PC isn't valid. Redeem a new code, or contact the owner.";
    private const string SaveFailedMessage = "Could not save the Pro licence on this PC. Check that the Hex Voice Assistant data folder is writable and try again.";

    private readonly string _path;
    private readonly Func<string> _deviceId;
    private readonly ECDsa? _publicKey;
    private readonly Func<DateTime> _utcNow;

    /// <summary>
    /// Creates a store. Production callers use the parameterless form (data root pro-license.json, embedded public
    /// key, real device id, system clock). Tests can inject a temp path, an ephemeral public key, a device id and a clock.
    /// </summary>
    public ProLicenseStore(string? path = null, string? deviceId = null, ECDsa? publicKey = null, Func<DateTime>? utcNow = null)
    {
        _path = path ?? DefaultFilePath;
        _deviceId = deviceId is not null ? () => deviceId : ProDeviceIdentity.GetDeviceId;
        _publicKey = publicKey;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
    }

    /// <summary>The default licence path under the current data root (HEXVOICE_DATA_ROOT aware).</summary>
    public static string DefaultFilePath => Path.Combine(AppPaths.DataRoot, FileName);

    public string FilePath => _path;

    /// <summary>The device id this store binds codes to (shown in the redeem dialog).</summary>
    public string DeviceId => _deviceId();

    /// <summary>
    /// Reads and fully re-verifies the licence. Never throws and never trusts the file's own metadata: the signed
    /// code is re-checked against the embedded key and this PC's device id on every call.
    /// </summary>
    public ProLicenseCheck LoadValidated()
    {
        try
        {
            if (!File.Exists(_path))
                return new ProLicenseCheck { State = ProLicenseState.Missing, Reason = "missing", CodeStatus = ProCodeStatus.Missing };

            string json;
            try
            {
                json = File.ReadAllText(_path, Encoding.UTF8);
            }
            catch (Exception ex) when (IsStorageException(ex))
            {
                return InvalidCheck("unreadable", ProCodeStatus.Missing, UnreadableMessage);
            }

            if (string.IsNullOrWhiteSpace(json)) return InvalidCheck("malformed_file", ProCodeStatus.Malformed, InvalidFileMessage);

            string? code;
            try
            {
                using var document = JsonDocument.Parse(json);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object ||
                    !root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.String || !string.Equals(format.GetString(), FileFormat, StringComparison.Ordinal) ||
                    !root.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var versionNumber) || versionNumber != FileVersion ||
                    !root.TryGetProperty("code", out var codeElement) || codeElement.ValueKind != JsonValueKind.String)
                    return InvalidCheck("malformed_file", ProCodeStatus.Malformed, InvalidFileMessage);
                code = codeElement.GetString();
            }
            catch (JsonException)
            {
                return InvalidCheck("malformed_file", ProCodeStatus.Malformed, InvalidFileMessage);
            }

            var validation = VerifyCode(code);
            if (validation.IsValid)
            {
                return new ProLicenseCheck
                {
                    State = ProLicenseState.Valid,
                    Reason = "valid",
                    Message = validation.Message,
                    CodeId = validation.CodeId,
                    DeviceShort = validation.DeviceShort,
                    CodeStatus = validation.Status,
                    IssuedOn = validation.IssuedOn,
                };
            }

            var message = validation.Status == ProCodeStatus.WrongDevice ? validation.Message : InvalidFileMessage;
            return InvalidCheck(validation.Reason, validation.Status, message, validation.CodeId, validation.DeviceShort, validation.IssuedOn);
        }
        catch (Exception ex) when (IsStorageException(ex) || ex is CryptographicException)
        {
            return InvalidCheck("unreadable", ProCodeStatus.Missing, UnreadableMessage);
        }
    }

    /// <summary>
    /// Validates a redeem code for this PC and, only when the ECDSA signature and device binding are both valid,
    /// atomically writes pro-license.json. Invalid codes leave any existing licence untouched. Never throws.
    /// </summary>
    public ProRedeemResult Redeem(string? code, DateTime? utcNow = null)
    {
        ProCodeValidation validation;
        try
        {
            validation = VerifyCode(code);
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException or InvalidOperationException or PlatformNotSupportedException)
        {
            validation = new ProCodeValidation { Status = ProCodeStatus.BadSignature, Reason = "verify_failed", Message = "This Pro code couldn't be verified on this PC. Try again in a moment." };
        }

        if (!validation.IsValid)
        {
            AppLog.Warn("PRO_REDEEM_REJECTED reason=" + validation.Reason + Metadata(validation.CodeId, validation.DeviceShort));
            return new ProRedeemResult { Outcome = ProRedeemOutcome.Rejected, Message = validation.Message, Validation = validation };
        }

        var canonical = ProCodeCodec.Canonicalize(code);
        var redeemedAt = (utcNow ?? _utcNow()).ToUniversalTime();
        string json;
        try
        {
            json = BuildDocument(canonical, validation, redeemedAt);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            AppLog.Warn("PRO_REDEEM_SAVE_FAILED type=" + ex.GetType().Name);
            return new ProRedeemResult { Outcome = ProRedeemOutcome.SaveFailed, Message = SaveFailedMessage, Validation = validation };
        }

        try
        {
            WriteAtomic(json);
        }
        catch (Exception ex) when (IsStorageException(ex))
        {
            AppLog.Warn("PRO_REDEEM_SAVE_FAILED type=" + ex.GetType().Name + ": " + ex.Message);
            return new ProRedeemResult { Outcome = ProRedeemOutcome.SaveFailed, Message = SaveFailedMessage, Validation = validation };
        }

        AppLog.Info("PRO_REDEEM_ACCEPTED codeId=" + validation.CodeId + " device=" + validation.DeviceShort + " key=" + ProCodeKeys.FingerprintShort);
        return new ProRedeemResult { Outcome = ProRedeemOutcome.Redeemed, Message = validation.Message, Validation = validation };
    }

    private ProCodeValidation VerifyCode(string? code)
    {
        using var owned = _publicKey is null ? ProCodeKeys.CreatePublicKey() : null;
        return ProCodeCodec.Verify(code, _deviceId(), _publicKey ?? owned!);
    }

    private string BuildDocument(string canonicalCode, ProCodeValidation validation, DateTime redeemedAtUtc)
    {
        var document = new Dictionary<string, object?>
        {
            ["format"] = FileFormat,
            ["version"] = FileVersion,
            ["code"] = canonicalCode,
            ["codeId"] = validation.CodeId,
            ["deviceId"] = _deviceId(),
            ["keyFingerprint"] = ProCodeKeys.FingerprintShort,
            ["issuedOn"] = validation.IssuedOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["redeemedAtUtc"] = redeemedAtUtc.ToString("O", CultureInfo.InvariantCulture),
            ["note"] = "Redeemed Pro code for this PC. Verified offline on every launch; do not edit - changes make the licence invalid.",
        };
        return JsonSerializer.Serialize(document, new JsonSerializerOptions { WriteIndented = true });
    }

    private void WriteAtomic(string json)
    {
        var full = Path.GetFullPath(_path);
        var directory = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var temp = full + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temp, full, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
        }
    }

    private static ProLicenseCheck InvalidCheck(string reason, ProCodeStatus status, string message, string codeId = "", string deviceShort = "", DateOnly? issuedOn = null) =>
        new() { State = ProLicenseState.Invalid, Reason = reason, Message = message, CodeStatus = status, CodeId = codeId, DeviceShort = deviceShort, IssuedOn = issuedOn };

    private static string Metadata(string codeId, string deviceShort) =>
        (codeId.Length > 0 ? " codeId=" + codeId : string.Empty) + (deviceShort.Length > 0 ? " device=" + deviceShort : string.Empty);

    private static bool IsStorageException(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException;
}
