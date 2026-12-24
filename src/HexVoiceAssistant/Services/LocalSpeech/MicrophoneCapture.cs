using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace HexVoiceAssistant;

/// <summary>
/// Own microphone capture for the local speech stack. Opens the selected WASAPI capture endpoint (or the
/// system default when none is selected / the saved endpoint is gone) and delivers 16 kHz mono float samples
/// to the caller. Format conversion, channel downmix and resampling happen here, so a device that only
/// offers 48 kHz stereo float still feeds the recogniser correctly. Call <see cref="Dispose"/> to release
/// the endpoint; one capture is created per push-to-talk press or hands-free session.
/// </summary>
internal sealed class MicrophoneCapture : IDisposable
{
    // WAVE_FORMAT_IEEE_FLOAT sub-format used by WAVE_FORMAT_EXTENSIBLE.
    private static readonly Guid SubtypeIeeeFloat = new("00000003-0000-0010-8000-00AA00389B71");

    private readonly WasapiCapture _capture;
    // WasapiCapture 2.2.1 only keeps the AudioClient and does not dispose the MMDevice, so the capture owns it.
    private readonly MMDevice _device;
    private readonly Action<float[]> _onSamples;
    private readonly Action<Exception> _onStopped;
    private readonly int _sourceRate;
    private readonly int _channels;
    private readonly int _bitsPerSample;
    private readonly bool _isFloat;
    private readonly object _gate = new();
    private bool _stopping;
    private bool _disposed;
    private bool _faulted;

    private MicrophoneCapture(WasapiCapture capture, MMDevice device, Action<float[]> onSamples, Action<Exception> onStopped)
    {
        _capture = capture;
        _device = device;
        _onSamples = onSamples;
        _onStopped = onStopped;
        var format = capture.WaveFormat;
        _sourceRate = format.SampleRate;
        _channels = format.Channels;
        _bitsPerSample = format.BitsPerSample;
        _isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat ||
            (format is WaveFormatExtensible extensible && extensible.SubFormat == SubtypeIeeeFloat);
    }

    /// <summary>
    /// Opens the microphone and starts delivering samples. <paramref name="deviceId"/> is a stable WASAPI
    /// endpoint id (null/blank = system default); a saved endpoint that is not active falls back to the
    /// system default. Throws when no capture endpoint can be opened.
    /// </summary>
    public static MicrophoneCapture Start(string? deviceId, Action<float[]> onSamples, Action<Exception> onStopped, Action<string>? log = null)
    {
        ArgumentNullException.ThrowIfNull(onSamples);
        ArgumentNullException.ThrowIfNull(onStopped);

        var normalized = SpeechMicrophones.NormalizeDeviceId(deviceId);
        using var enumerator = new MMDeviceEnumerator();
        MMDevice? device = null;
        if (normalized is not null)
        {
            try
            {
                var candidate = enumerator.GetDevice(normalized);
                if (candidate.State == DeviceState.Active) device = candidate;
                else candidate.Dispose();
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException or ArgumentException or UnauthorizedAccessException)
            {
                device = null;
            }
            if (device is null)
                log?.Invoke("SPEECH_MIC_FALLBACK: selected microphone is not available; using system default. id=" + normalized);
        }
        device ??= enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia);

        WasapiCapture? capture = null;
        try
        {
            capture = new WasapiCapture(device);
            var result = new MicrophoneCapture(capture, device, onSamples, onStopped);
            result.Begin();
            return result;
        }
        catch
        {
            try { capture?.Dispose(); } catch { }
            try { device.Dispose(); } catch { }
            throw;
        }
    }

    private void Begin()
    {
        _capture.DataAvailable += OnDataAvailable;
        _capture.RecordingStopped += OnRecordingStopped;
        _capture.StartRecording();
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded <= 0 || e.Buffer is null) return;
        try
        {
            var samples = SpeechAudioMath.DecodeToMono16k(
                e.Buffer.AsSpan(0, e.BytesRecorded), _sourceRate, _channels, _bitsPerSample, _isFloat);
            if (samples.Length == 0) return;
            bool notify = false;
            lock (_gate)
            {
                if (_disposed || _stopping) return;
                notify = true;
            }
            if (notify) _onSamples(samples);
        }
        catch (Exception ex)
        {
            // A malformed buffer or a conversion failure must never crash the capture thread; report it once.
            bool notify;
            lock (_gate)
            {
                notify = !_faulted && !_disposed && !_stopping;
                _faulted = true;
            }
            if (notify)
            {
                try { _onStopped(ex); } catch { }
            }
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        bool notify;
        lock (_gate) notify = !_stopping && !_disposed;
        if (!notify) return;
        var error = e.Exception ?? new InvalidOperationException("The microphone stopped unexpectedly.");
        try { _onStopped(error); } catch { }
    }

    /// <summary>Stops capture and releases the endpoint. Safe to call more than once.</summary>
    public void Dispose()
    {
        WasapiCapture capture;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _stopping = true;
            capture = _capture;
        }
        try { capture.DataAvailable -= OnDataAvailable; } catch { }
        try { capture.RecordingStopped -= OnRecordingStopped; } catch { }
        try { capture.StopRecording(); } catch { }
        try { capture.Dispose(); } catch { }
        try { _device.Dispose(); } catch { }
    }
}
