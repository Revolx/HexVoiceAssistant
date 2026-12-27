using System.Globalization;
using System.Runtime.InteropServices;

namespace HexVoiceAssistant;

/// <summary>
/// Pure, time-driven gate for the speaker playback echo guard. It turns raw speaker-output peak samples
/// (0..1; since 0.54 the max across all active render endpoints; polled about every 100 ms by
/// <see cref="HandsFreeRunner"/>, and force-read before every partial and base-final check) into a "speaker audio
/// is audible" state. Since 0.49 the gate opens IMMEDIATELY on any sample
/// at or above <see cref="DefaultThreshold"/> - there is no attack delay, because an audible onset coinciding with
/// a wake partial must suppress that partial at once - and stays open until <see cref="DefaultHold"/> (600 ms) has
/// passed since the last audible sample. A single audible sample therefore suppresses wake detection for the hold
/// window (previously it needed ~100 ms of sustained audio). No I/O, no audio capture; unit-tested with fake
/// peaks/times.
/// </summary>
public sealed class SpeakerActivityGate
{
    /// <summary>Peak threshold (0..1) at or above which speaker output counts as audible (~0.02).</summary>
    public const double DefaultThreshold = 0.02;
    /// <summary>How long the gate stays open after the last audible peak (600 ms).</summary>
    public static readonly TimeSpan DefaultHold = TimeSpan.FromMilliseconds(600);

    private readonly double _threshold;
    private readonly TimeSpan _hold;
    private DateTimeOffset _lastAboveAt;

    public SpeakerActivityGate(double threshold = DefaultThreshold, TimeSpan? hold = null)
    {
        if (!double.IsFinite(threshold) || threshold < 0d) throw new ArgumentOutOfRangeException(nameof(threshold));
        var holdValue = hold ?? DefaultHold;
        if (holdValue <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(hold));
        _threshold = threshold;
        _hold = holdValue;
    }

    public double Threshold => _threshold;
    public TimeSpan Hold => _hold;

    /// <summary>True while speaker audio is considered audible (any audible sample in the last hold window).</summary>
    public bool IsActive { get; private set; }

    /// <summary>
    /// Feeds one peak sample (0..1; null/NaN/infinity = no reading) at <paramref name="nowUtc"/> and returns the
    /// resulting active state. ANY audible sample opens the gate immediately (0.49: no attack delay); it stays open
    /// until the hold time has passed since the last audible sample. Null/invalid samples count as non-audible but
    /// do not clear an open gate before the hold expires (the runner keeps retrying a missing meter for a grace).
    /// </summary>
    public bool Update(double? peak, DateTimeOffset nowUtc)
    {
        if (peak is { } value && double.IsFinite(value) && value >= _threshold)
        {
            _lastAboveAt = nowUtc;
            IsActive = true;
            return true;
        }

        if (IsActive && nowUtc - _lastAboveAt >= _hold) IsActive = false;
        return IsActive;
    }

    /// <summary>Drops the gate back to inactive (meter became unavailable past the retry grace, runner restarted, ...).</summary>
    public void Reset()
    {
        IsActive = false;
        _lastAboveAt = default;
    }
}

/// <summary>
/// Pure aggregation and fallback policy for <see cref="SpeakerPlaybackGuard"/>. No COM, no I/O: the guard hands in
/// the per-endpoint readings it managed to take (null entries mean an endpoint had no readable meter), so unit tests
/// can fake multi-endpoint values, per-endpoint failures and the default-endpoint fallback. Since 0.54 the speaker
/// guard reads every ACTIVE render output endpoint and keeps the loudest readable peak, so audio on headphones/second
/// output or after a default-device switch is still detected. The default endpoint is consulted only when enumeration
/// fails (null readings) or no active endpoint yields a meter.
/// </summary>
internal static class SpeakerPeakAggregation
{
    /// <summary>Largest finite reading, or null when none is readable (null/NaN/infinity entries are ignored).</summary>
    public static double? MaxReadablePeak(IEnumerable<double?> peaks)
    {
        ArgumentNullException.ThrowIfNull(peaks);
        double? best = null;
        foreach (var reading in peaks)
        {
            if (reading is not { } value || !double.IsFinite(value)) continue;
            if (best is null || value > best.Value) best = value;
        }
        return best;
    }

    /// <summary>
    /// Reads one peak per active endpoint. An endpoint whose reader throws counts as having no meter (null) and
    /// never stops the remaining endpoints from being read.
    /// </summary>
    public static IReadOnlyList<double?> ReadEndpointPeaks(int endpointCount, Func<int, double?> readEndpointPeak)
    {
        ArgumentNullException.ThrowIfNull(readEndpointPeak);
        if (endpointCount <= 0) return Array.Empty<double?>();
        var readings = new double?[endpointCount];
        for (var index = 0; index < endpointCount; index++)
        {
            try { readings[index] = readEndpointPeak(index); }
            catch (Exception) { readings[index] = null; }
        }
        return readings;
    }

    /// <summary>
    /// Aggregation + fallback over the per-endpoint readings taken from an active-render enumeration. The maximum
    /// readable peak wins, and a readable 0 peak is still a successful read (so the fallback is not consulted).
    /// Only when enumeration fails (null <paramref name="activeEndpointPeaks"/>) or no active endpoint is readable
    /// does <paramref name="readDefaultEndpointPeak"/> supply the peak. Returns false and 0 only when no meter at
    /// all was readable; never throws; clamps a successful peak to 0..1.
    /// </summary>
    public static bool TryReadPeak(
        IReadOnlyList<double?>? activeEndpointPeaks,
        Func<double?> readDefaultEndpointPeak,
        out double peak)
    {
        ArgumentNullException.ThrowIfNull(readDefaultEndpointPeak);
        peak = 0d;
        double? best = null;
        if (activeEndpointPeaks is not null)
        {
            try { best = MaxReadablePeak(activeEndpointPeaks); }
            catch (Exception) { best = null; }
        }

        if (best is null)
        {
            try
            {
                if (readDefaultEndpointPeak() is { } fallback && double.IsFinite(fallback)) best = fallback;
            }
            catch (Exception)
            {
                best = null;
            }
        }

        if (best is null) return false;
        peak = Math.Clamp(best.Value, 0d, 1d);
        return true;
    }
}

/// <summary>
/// Speaker playback peak source for the echo guard: Core Audio IAudioMeterInformation
/// (GUID C02216F6-8C67-4B5B-9D00-D008E73E0064). Since 0.54 the shipped provider enumerates every ACTIVE render
/// output endpoint (IMMDeviceEnumerator.EnumAudioEndpoints on eRender with DEVICE_STATE_ACTIVE) and returns the
/// MAX peak across them, so audio on headphones/second output or after a default-device switch still suppresses
/// wake. Endpoints without a readable meter are skipped individually; the default console-role endpoint is used
/// only as a fallback when enumeration fails or no active endpoint yields a meter (TryReadDefaultRenderPeak
/// remains for compatibility and that fallback). No NuGet, no audio capture - only the OS peak meter.
///
/// Raw COM is deliberate: this file already owns the minimal IMMDeviceEnumerator/IMMDevice definitions (mirroring
/// SystemActions.cs) and now adds IMMDeviceCollection. NAudio 2.2.1 is already referenced and its
/// MMDeviceEnumerator.EnumerateAudioEndPoints / MMDevice.AudioMeterInformation would enumerate the same endpoints,
/// but its MMDeviceCollection is not IDisposable (no deterministic per-poll release), and its meter access throws
/// instead of returning per-endpoint HRESULTs. Keeping raw COM gives explicit release of every endpoint/meter and
/// cheap, exception-free skipping of a broken endpoint at the ~100 ms poll; no new package either way.
///
/// The test-only seam HEXVOICE_E2E_SPEAKER_PEAK can hold a fixed 0..1 peak or a path to a text file containing
/// one; a numeric value keeps the harness deterministic, a file lets it change over time. The seam is compiled in
/// ONLY for harness builds (E2eTestHooks=true -> HEXVOICE_E2E_TEST_HOOKS, the same pattern as HEXVOICE_E2E_PRO);
/// shipped Release/Store/CI builds ignore the variable and read the real meter. Unit tests inject a provider
/// through the HandsFreeRunner constructor instead of using the environment.
/// </summary>
internal static class SpeakerPlaybackGuard
{
    public const string FakePeakEnvironmentVariable = "HEXVOICE_E2E_SPEAKER_PEAK";
    private const uint ClsCtxAll = 23;
    private const uint DeviceStateActive = 0x00000001;
    private const uint MaxActiveRenderEndpoints = 256;
    public const string UnavailableLog = "SPEAKER_GUARD: unavailable; reason=no-meter; action=listen-without-guard";

    private enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
    private enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(EDataFlow dataFlow, uint dwStateMask, out IMMDeviceCollection? devices);
        [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice? device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice? device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport]
    [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        // IMMDeviceCollection vtable: GetCount and Item are the first two methods after IUnknown.
        [PreserveSig] int GetCount(out uint deviceCount);
        [PreserveSig] int Item(uint index, out IMMDevice? device);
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

    /// <summary>True when at least one active render endpoint's peak meter (or the default fallback) could be read.</summary>
    public static bool IsMeterAvailable() => TryReadActiveRenderPeak(out _);

    /// <summary>
    /// Builds the peak provider the runner polls while the guard is enabled. The E2E seam wins when set (fixed
    /// number, or a text-file path read on every poll); otherwise this reads the maximum IAudioMeterInformation
    /// peak across all active render endpoints (with the default-endpoint fallback). A null return from the
    /// provider means no meter is available.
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
        // Shipped Release/Store/CI builds: always the real Core Audio meters - the max peak across all active
        // render endpoints (default-endpoint fallback); the E2E seam is not compiled in and can never suppress
        // wake detection.
        return () => TryReadActiveRenderPeak(out var peak) ? peak : (double?)null;
#endif
    }

    /// <summary>
    /// Reads the maximum peak (0..1) across all ACTIVE render output endpoints; falls back to
    /// <see cref="TryReadDefaultRenderPeak"/> only when enumeration fails or no active endpoint yields a meter.
    /// Endpoints without a readable meter are ignored individually. Never throws; false means no usable meter was
    /// readable anywhere. Each poll creates, enumerates and releases its own COM objects (about 10 polls per second
    /// while listening).
    /// </summary>
    public static bool TryReadActiveRenderPeak(out double peak)
    {
        double result = 0d;
        try
        {
            return SpeakerPeakAggregation.TryReadPeak(ReadActiveRenderEndpointPeaks(), ReadDefaultRenderPeak, out result);
        }
        catch (Exception)
        {
            // Defensive only: enumeration already catches failures and the pure policy catches everything else; a
            // broken meter must never throw into the wake loop.
            return false;
        }
        finally
        {
            peak = Math.Clamp(result, 0d, 1d);
        }
    }

    /// <summary>
    /// Read-only enumeration of every ACTIVE render output endpoint (eRender, DEVICE_STATE_ACTIVE) with one peak per
    /// endpoint in collection order. Each endpoint is activated, read and released independently: an endpoint whose
    /// meter cannot be read shows up as null without affecting the others. Returns null when enumeration itself
    /// fails (the caller may then use the default-endpoint fallback), or an empty list when there are no active render
    /// endpoints. Never throws. Internal for the opt-in host probe and unit tests.
    /// </summary>
    internal static IReadOnlyList<double?>? ReadActiveRenderEndpointPeaks()
    {
        object? enumeratorObject = null;
        IMMDeviceCollection? collection = null;
        try
        {
            var enumeratorType = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
            if (enumeratorType is null) return null;
            enumeratorObject = Activator.CreateInstance(enumeratorType);
            if (enumeratorObject is not IMMDeviceEnumerator enumerator) return null;
            if (enumerator.EnumAudioEndpoints(EDataFlow.eRender, DeviceStateActive, out var devices) < 0 || devices is null)
                return null;
            collection = devices;
            if (collection.GetCount(out var count) < 0) return null;
            // A corrupt count must not turn the ~100 ms poll into an unbounded loop: real machines have a handful of
            // render endpoints, so above this cap treat enumeration as failed and let the default fallback run.
            if (count > MaxActiveRenderEndpoints) return null;
            if (count == 0) return Array.Empty<double?>();
            return SpeakerPeakAggregation.ReadEndpointPeaks(
                endpointCount: (int)count,
                readEndpointPeak: index => TryReadCollectionEndpointPeak(collection!, (uint)index));
        }
        catch (Exception)
        {
            return null; // Enumeration failed: only the default-endpoint fallback may supply a reading.
        }
        finally
        {
            ReleaseComObject(collection);
            ReleaseComObject(enumeratorObject);
        }
    }

    /// <summary>Adapts the default-endpoint compatibility reader to the pure aggregation/fallback policy.</summary>
    private static double? ReadDefaultRenderPeak() => TryReadDefaultRenderPeak(out var peak) ? peak : (double?)null;

    /// <summary>
    /// Reads one item of the active-render collection through its own IAudioMeterInformation instance. Returns null
    /// (never throws) when that endpoint has no usable meter, so the other endpoints still count.
    /// </summary>
    private static double? TryReadCollectionEndpointPeak(IMMDeviceCollection collection, uint index)
    {
        object? deviceObject = null;
        try
        {
            if (collection.Item(index, out var device) < 0 || device is null) return null;
            deviceObject = device;
            return TryReadMeterPeak(device, out var peak) ? peak : (double?)null;
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            ReleaseComObject(deviceObject);
        }
    }

    /// <summary>
    /// Reads the default render endpoint's (eRender/eConsole) peak (0..1). Kept for compatibility and as the
    /// fallback of <see cref="TryReadActiveRenderPeak"/>. Never throws; false means no usable meter.
    /// </summary>
    public static bool TryReadDefaultRenderPeak(out double peak)
    {
        double result = 0d;
        object? enumeratorObject = null;
        object? deviceObject = null;
        try
        {
            var enumeratorType = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
            if (enumeratorType is null) return false;
            enumeratorObject = Activator.CreateInstance(enumeratorType);
            if (enumeratorObject is not IMMDeviceEnumerator enumerator) return false;
            if (enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole, out var device) < 0 || device is null)
                return false;
            deviceObject = device;
            return TryReadMeterPeak(device, out result);
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            ReleaseComObject(deviceObject);
            ReleaseComObject(enumeratorObject);
            peak = Math.Clamp(result, 0d, 1d);
        }
    }

    /// <summary>Reads one endpoint device's IAudioMeterInformation peak (0..1). Never throws; false = no usable meter.</summary>
    private static bool TryReadMeterPeak(IMMDevice device, out double peak)
    {
        double result = 0d;
        object? meterObject = null;
        try
        {
            var iid = typeof(IAudioMeterInformation).GUID;
            var hr = device.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out var activated);
            if (hr < 0 || activated is null) return false;
            meterObject = activated;
            if (activated is not IAudioMeterInformation meter) return false;
            if (meter.GetPeakValue(out var value) < 0 || !float.IsFinite(value)) return false;
            result = value;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            ReleaseComObject(meterObject);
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
