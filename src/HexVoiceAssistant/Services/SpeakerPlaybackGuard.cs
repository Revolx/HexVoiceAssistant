using System.Globalization;
using System.Runtime.InteropServices;

namespace HexVoiceAssistant;

/// <summary>
/// Pure, time-driven gate for the 0.48 speaker playback echo guard. It turns raw default-render-endpoint peak
/// samples (0..1, polled about every 100 ms by <see cref="HandsFreeRunner"/>) into a stable "speaker audio is
/// audible" state: the peak must stay at or above <see cref="DefaultThreshold"/> for the attack time before the
/// gate opens (so a single stray blip cannot suppress wake detection) and stays open for the hold time after the
/// last audible sample before it clears. No I/O, no audio capture; unit-tested with fake peaks/times.
/// </summary>
public sealed class SpeakerActivityGate
{
    /// <summary>Peak threshold (0..1) at or above which the default render endpoint counts as audible (~0.02).</summary>
    public const double DefaultThreshold = 0.02;
    /// <summary>How long the peak must stay audible before the gate opens (~100-150 ms; one stray blip is ignored).</summary>
    public static readonly TimeSpan DefaultAttack = TimeSpan.FromMilliseconds(100);
    /// <summary>How long the gate stays open after the last audible peak (~500-600 ms).</summary>
    public static readonly TimeSpan DefaultHold = TimeSpan.FromMilliseconds(600);

    private readonly double _threshold;
    private readonly TimeSpan _attack;
    private readonly TimeSpan _hold;
    private DateTimeOffset? _aboveSince;
    private DateTimeOffset _lastAboveAt;

    public SpeakerActivityGate(double threshold = DefaultThreshold, TimeSpan? attack = null, TimeSpan? hold = null)
    {
        if (!double.IsFinite(threshold) || threshold < 0d) throw new ArgumentOutOfRangeException(nameof(threshold));
        var attackValue = attack ?? DefaultAttack;
        var holdValue = hold ?? DefaultHold;
        if (attackValue < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(attack));
        if (holdValue <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(hold));
        _threshold = threshold;
        _attack = attackValue;
        _hold = holdValue;
    }

    public double Threshold => _threshold;
    public TimeSpan Attack => _attack;
    public TimeSpan Hold => _hold;

    /// <summary>True while speaker audio is considered audible (attacked and within the hold window).</summary>
    public bool IsActive { get; private set; }

    /// <summary>
    /// Feeds one peak sample (0..1; null/NaN/infinity = no reading) at <paramref name="nowUtc"/> and returns the
    /// resulting active state. A sustained audible peak opens the gate after the attack time; it stays open until
    /// the hold time has passed since the last audible sample.
    /// </summary>
    public bool Update(double? peak, DateTimeOffset nowUtc)
    {
        if (peak is not { } value || !double.IsFinite(value) || value < _threshold)
        {
            _aboveSince = null;
            if (IsActive && nowUtc - _lastAboveAt >= _hold) IsActive = false;
            return IsActive;
        }

        _lastAboveAt = nowUtc;
        if (IsActive) return true;
        _aboveSince ??= nowUtc;
        if (nowUtc - _aboveSince.Value >= _attack) IsActive = true;
        return IsActive;
    }

    /// <summary>Drops the gate back to inactive (meter became unavailable, runner restarted, ...).</summary>
    public void Reset()
    {
        IsActive = false;
        _aboveSince = null;
        _lastAboveAt = default;
    }
}

/// <summary>
/// Default-render-endpoint speaker peak source for the 0.48 echo guard: Core Audio IAudioMeterInformation
/// (GUID C02216F6-8C67-4B5B-9D00-D008E73E0064) on the default render endpoint (eRender/eConsole). No NuGet, no
/// audio capture - only the OS peak meter. The COM shape mirrors the IMMDeviceEnumerator/IMMDevice definitions
/// in SystemActions.cs. The test-only seam HEXVOICE_E2E_SPEAKER_PEAK can hold a fixed 0..1 peak or a path to a
/// text file containing one; a numeric value keeps the harness deterministic, a file lets it change over time.
/// The seam is compiled in ONLY for harness builds (E2eTestHooks=true -> HEXVOICE_E2E_TEST_HOOKS, the same
/// pattern as HEXVOICE_E2E_PRO); shipped Release/Store/CI builds ignore the variable and read the real meter.
/// Unit tests inject a provider through the HandsFreeRunner constructor instead of using the environment.
/// </summary>
internal static class SpeakerPlaybackGuard
{
    public const string FakePeakEnvironmentVariable = "HEXVOICE_E2E_SPEAKER_PEAK";
    private const uint ClsCtxAll = 23;
    public const string UnavailableLog = "SPEAKER_GUARD: unavailable; reason=no-meter; action=listen-without-guard";

    private enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
    private enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(EDataFlow dataFlow, uint dwStateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice? device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice? device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object? ppInterface);
        [PreserveSig] int OpenPropertyStore(uint stgmAccess, out IntPtr ppProperties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string? id);
        [PreserveSig] int GetState(out uint state);
    }

    [ComImport]
    [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        // IAudioMeterInformation vtable: GetPeakValue is the first method after IUnknown.
        [PreserveSig] int GetPeakValue(out float peak);
    }

    /// <summary>True when the guard is enabled and the OS peak meter could be read (kept for tests/probing).</summary>
    public static bool IsMeterAvailable() => TryReadDefaultRenderPeak(out _);

    /// <summary>
    /// Builds the peak provider the runner polls while the guard is enabled. The E2E seam wins when set (fixed
    /// number, or a text-file path read on every poll); otherwise this reads the default render endpoint's
    /// IAudioMeterInformation peak. A null return from the provider means the meter is unavailable.
    /// </summary>
    public static Func<double?> CreatePeakProvider()
    {
#if HEXVOICE_E2E_TEST_HOOKS
        var seam = Environment.GetEnvironmentVariable(FakePeakEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(seam))
        {
            var trimmed = seam.Trim();
            if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var fixedPeak) && double.IsFinite(fixedPeak))
            {
                var value = fixedPeak;
                return () => value;
            }
            if (File.Exists(trimmed))
            {
                return () =>
                {
                    try
                    {
                        var text = File.ReadAllText(trimmed).Trim();
                        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var filePeak) && double.IsFinite(filePeak)
                            ? filePeak
                            : (double?)null;
                    }
                    catch (Exception)
                    {
                        return null;
                    }
                };
            }
        }

        // Harness builds (E2eTestHooks) default the seam to a quiet 0 peak so every existing UI harness is
        // deterministic on a host that happens to be playing audio. Only the 0.48 guard harness sets a nonzero
        // numeric/file seam; the real Core Audio meter is used by shipped/Release/Store/CI builds below.
        return () => 0d;
#else
        // Shipped Release/Store/CI builds: always the real Core Audio default-render peak meter; the E2E seam is
        // not compiled in and can never suppress wake detection.
        return () => TryReadDefaultRenderPeak(out var peak) ? peak : (double?)null;
#endif
    }

    /// <summary>Reads the default render endpoint's peak (0..1). Never throws; false means no usable meter.</summary>
    public static bool TryReadDefaultRenderPeak(out double peak)
    {
        double result = 0d;
        object? enumeratorObject = null;
        object? deviceObject = null;
        object? meterObject = null;
        try
        {
            var enumeratorType = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
            if (enumeratorType is null) return false;
            enumeratorObject = Activator.CreateInstance(enumeratorType);
            if (enumeratorObject is not IMMDeviceEnumerator enumerator) return false;
            if (enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole, out var device) < 0 || device is null)
                return false;
            deviceObject = device;
            var iid = typeof(IAudioMeterInformation).GUID;
            var hr = device.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out var activated);
            if (hr < 0 || activated is null) return false;
            meterObject = activated;
            if (activated is not IAudioMeterInformation meter) return false;
            if (meter.GetPeakValue(out var value) < 0 || !float.IsFinite(value)) return false;
            result = value;
            return true;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or InvalidOperationException or
                                       EntryPointNotFoundException or DllNotFoundException or PlatformNotSupportedException or
                                       UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            ReleaseComObject(meterObject);
            ReleaseComObject(deviceObject);
            ReleaseComObject(enumeratorObject);
            peak = Math.Clamp(result, 0d, 1d);
        }
    }

    private static void ReleaseComObject(object? value)
    {
        if (value is null || !Marshal.IsComObject(value)) return;
        try { Marshal.ReleaseComObject(value); }
        catch (Exception) { }
    }
}
