using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Channels;

namespace HexVoiceAssistant;

/// <summary>
/// Fully local hands-free dictation client: implements the existing <see cref="IHexDictationClient"/> contract
/// on top of the bundled Whisper models and NAudio WASAPI capture. No Hex, no HTTP, no cloud calls.
/// <para>
/// A session opens the selected microphone and emits <see cref="HexLevelEvent"/> at ~20 Hz (RMS/peak dBFS),
/// <see cref="HexPartialEvent"/> snapshots from the tiny model every ~650 ms (stable="", tentative=full
/// current transcript), and returns the final base.en transcript from FinishAsync. CancelAsync discards.
/// Normal finish/cancel emits <see cref="HexSessionEndedEvent"/> after FinishAsync/CancelAsync has been
/// called; an unexpected capture loss emits it with error code <c>microphone-lost</c> while listening.
/// </para>
/// <para>
/// Test-only: <see cref="LocalSpeechOptions.ScriptedHandsFreeScript"/> (or
/// <c>HEXVOICE_E2E_LOCAL_SPEECH_HANDSFREE_SCRIPT</c>) replaces the microphone + Whisper with a timed
/// script, and is inert unless set. Errors that the runner understands use <see cref="HexLocalApiException"/>:
/// <c>microphone-unavailable</c>, <c>microphone-lost</c>, <c>transcription-failed</c>, <c>e2e-script-invalid</c>.
/// </para>
/// </summary>
public sealed class LocalDictationClient : IHexDictationClient, IDisposable
{
    private static long _nextSessionId;

    private readonly LocalSpeechRuntime _runtime;
    private readonly bool _ownsRuntime;
    private readonly LocalSpeechOptions _options;
    private readonly string? _microphoneDeviceId;
    private readonly object _gate = new();
    private LocalSpeechScript? _script;
    private int _scriptSessionsStarted;
    private bool _disposed;

    /// <summary>
    /// Creates the local hands-free client. <paramref name="options"/> defaults to
    /// <see cref="LocalSpeechOptions.FromEnvironment"/> (so the test-only script environment variables are
    /// honoured); <paramref name="runtime"/> may be shared with <see cref="LocalSpeechEngine"/> so both
    /// modes reuse loaded models and never run Whisper concurrently; <paramref name="microphoneDeviceId"/>
    /// overrides the persisted <see cref="AppSettings.SpeechMicrophoneDevice"/> when non-null.
    /// </summary>
    public LocalDictationClient(LocalSpeechOptions? options = null, LocalSpeechRuntime? runtime = null, string? microphoneDeviceId = null)
    {
        _options = options ?? LocalSpeechOptions.FromEnvironment();
        _runtime = runtime ?? new LocalSpeechRuntime(_options);
        _ownsRuntime = runtime is null;
        _microphoneDeviceId = microphoneDeviceId;
    }

    public LocalSpeechOptions Options => _options;

    /// <summary>Local stack capabilities: own capture, live partials, streams and control are all available.</summary>
    public Task<HexApiCapabilities> GetCapabilitiesAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ThrowIfDisposed();
        return Task.FromResult(new HexApiCapabilities(ServiceCapture: true, DictationPartials: true, Streams: true, Control: true));
    }

    /// <summary>Starts a local dictation session: opens the microphone (or the scripted test session) and returns immediately.</summary>
    public Task<IHexDictationSession> StartDictationAsync(string source, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(source)) throw new ArgumentException("A non-empty dictation source is required.", nameof(source));
        ct.ThrowIfCancellationRequested();
        ThrowIfDisposed();
        if (_options.ScriptedHandsFreeScript is not null)
            return Task.FromResult<IHexDictationSession>(StartScriptedSession());

        string? deviceId;
        try
        {
            deviceId = _microphoneDeviceId ?? SpeechMicrophones.LoadSelectedDeviceId();
        }
        catch (Exception ex)
        {
            AppLog.Warn("SPEECH_MIC_SETTING_READ_FAILED: " + ex.GetType().Name);
            deviceId = null;
        }
        try
        {
            var session = new LocalDictationSession(Interlocked.Increment(ref _nextSessionId), _runtime, _options, deviceId);
            return Task.FromResult<IHexDictationSession>(session);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not HexLocalApiException)
        {
            AppLog.Error("SPEECH_MIC_OPEN_FAILED: " + ex.GetType().Name + ": " + ex.Message);
            throw new HexLocalApiException("microphone-unavailable", "The microphone could not be opened. Check that it is connected and allowed, then try again.", ex);
        }
    }

    private IHexDictationSession StartScriptedSession()
    {
        LocalSpeechScript script;
        try
        {
            script = _script ??= LocalSpeechScript.Load(_options.ScriptedHandsFreeScript!);
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            AppLog.Error("HANDSFREE_SCRIPT_INVALID: " + ex.Message);
            throw new HexLocalApiException("e2e-script-invalid", "Scripted hands-free speech is misconfigured: " + ex.Message, ex);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Error("HANDSFREE_SCRIPT_INVALID: " + ex.GetType().Name);
            throw new HexLocalApiException("e2e-script-invalid", "Scripted hands-free speech is misconfigured: " + ex.Message, ex);
        }
        var index = Interlocked.Increment(ref _scriptSessionsStarted) - 1;
        var session = index < script.Sessions.Count ? script.Sessions[index] : null;
        return new ScriptedDictationSession(Interlocked.Increment(ref _nextSessionId), session);
    }

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(LocalDictationClient));
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
        }
        if (_ownsRuntime) _runtime.Dispose();
    }
}

/// <summary>
/// One real local hands-free session. Owns a WASAPI microphone capture and two background loops: a 20 Hz
/// level pump and a single tiny-model partial worker. The utterance buffer keeps at most ~30 s of audio;
/// partials transcribe only the most recent 12 s so they stay timely. FinishAsync stops capture, waits for
/// any in-flight partial to finish (the shared runtime also serialises Whisper), then transcribes the
/// utterance with base.en on a thread-pool task. Audio never leaves memory and is never written to disk.
/// </summary>
internal sealed class LocalDictationSession : IHexDictationSession
{
    private const int LevelTickMilliseconds = 50;
    private const int PartialPollMilliseconds = 50;
    private const int PartialTailVoiceMilliseconds = 80;

    private readonly LocalSpeechRuntime _runtime;
    private readonly LocalSpeechOptions _options;
    private readonly Channel<HexDictationEvent> _events = Channel.CreateUnbounded<HexDictationEvent>(new UnboundedChannelOptions
    {
        SingleReader = true,
        SingleWriter = false,
        AllowSynchronousContinuations = false,
    });
    private readonly MicrophoneCapture _capture;
    private readonly CancellationTokenSource _loopCts = new();
    private readonly Task _levelLoop;
    private readonly Task _partialLoop;
    private readonly object _audioGate = new();
    private readonly object _finishGate = new();
    private readonly object _stopGate = new();
    private readonly List<float> _pending = new();
    private readonly List<float> _utterance = new();
    private readonly int _preRollSamples;
    private readonly int _maxUtteranceSamples;
    private readonly int _utteranceCapacitySamples;
    private readonly int _partialWindowSamples;
    private readonly int _partialMinimumSamples;
    private readonly int _partialIntervalMs;
    private readonly int _partialTailMs;
    private readonly int _partialPadSamples;
    private Task<string>? _finishTask;
    private Task? _stopTask;
    private long _totalSamples;
    private long _utteranceOffset;
    private long _lastVoiceSampleIndex;
    private long _lastVoiceTimestamp;
    private long _lastPartialStartedTimestamp;
    private bool _everVoice;
    private bool _voiceActive;
    private bool _partialStarted;
    private string _lastPartialText = string.Empty;
    private int _finishStarted;
    private int _cancelled;
    private int _disposed;

    public LocalDictationSession(long id, LocalSpeechRuntime runtime, LocalSpeechOptions options, string? microphoneDeviceId)
    {
        Id = id;
        _runtime = runtime;
        _options = options;
        _preRollSamples = SampleRate * Math.Max(0, options.VoicePreRollMilliseconds) / 1000;
        _maxUtteranceSamples = SampleRate * Math.Max(1, options.MaxUtteranceSeconds);
        _utteranceCapacitySamples = _maxUtteranceSamples + _preRollSamples + SampleRate;
        _partialWindowSamples = SampleRate * Math.Max(1, options.PartialWindowSeconds);
        _partialMinimumSamples = SampleRate * Math.Max(50, options.PartialMinimumMilliseconds) / 1000;
        _partialIntervalMs = Math.Max(100, options.PartialIntervalMilliseconds);
        _partialTailMs = Math.Max(0, options.PartialTailMilliseconds);
        _partialPadSamples = SampleRate * Math.Max(0, options.PartialTrailingPadMilliseconds) / 1000;

        // Open the microphone before returning from StartDictationAsync so a missing/busy device fails fast.
        _capture = MicrophoneCapture.Start(microphoneDeviceId, OnSamples, OnCaptureStopped, message => AppLog.Warn(message));
        _levelLoop = Task.Run(() => LevelLoopAsync(_loopCts.Token));
        _partialLoop = Task.Run(() => PartialLoopAsync(_loopCts.Token));
    }

    private static int SampleRate => SpeechAudioMath.SampleRate;

    public long Id { get; }

    public ChannelReader<HexDictationEvent> Events => _events.Reader;

    private void OnSamples(float[] samples)
    {
        if (samples.Length == 0) return;
        lock (_audioGate)
        {
            _pending.AddRange(samples);
            _utterance.AddRange(samples);
            var overflow = _utterance.Count - _utteranceCapacitySamples;
            if (overflow > 0)
            {
                _utterance.RemoveRange(0, overflow);
                _utteranceOffset += overflow;
            }
            _totalSamples += samples.Length;
        }
    }

    private void OnCaptureStopped(Exception ex)
    {
        if (Volatile.Read(ref _cancelled) != 0 || Volatile.Read(ref _finishStarted) != 0 || Volatile.Read(ref _disposed) != 0) return;
        AppLog.Error("SPEECH_MIC_LOST: " + ex.GetType().Name + ": " + ex.Message);
        _events.Writer.TryWrite(new HexSessionEndedEvent("microphone-lost"));
    }

    private async Task LevelLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                float[] tick;
                lock (_audioGate)
                {
                    if (_pending.Count == 0)
                    {
                        tick = Array.Empty<float>();
                    }
                    else
                    {
                        tick = _pending.ToArray();
                        _pending.Clear();
                    }
                }
                var (rms, peak) = SpeechAudioMath.Levels(tick);
                _events.Writer.TryWrite(new HexLevelEvent(rms, peak));
                var now = Stopwatch.GetTimestamp();
                var voice = SpeechAudioMath.IsVoice(rms, peak, _options.VoiceRmsDb, _options.VoicePeakDb);
                lock (_audioGate)
                {
                    if (voice)
                    {
                        _everVoice = true;
                        _voiceActive = true;
                        _lastVoiceTimestamp = now;
                        _lastVoiceSampleIndex = _totalSamples;
                    }
                    else if (_voiceActive && Stopwatch.GetElapsedTime(_lastVoiceTimestamp, now) >= TimeSpan.FromMilliseconds(Math.Max(1, _options.VoiceHangoverMilliseconds)))
                    {
                        _voiceActive = false;
                    }

                    // Before the first voice frame only pre-roll is kept, so leading silence never bloats the utterance.
                    if (!_everVoice && _utterance.Count > _preRollSamples)
                    {
                        var trim = _utterance.Count - _preRollSamples;
                        _utterance.RemoveRange(0, trim);
                        _utteranceOffset += trim;
                    }
                }
                await Task.Delay(LevelTickMilliseconds, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            AppLog.Error("SPEECH_LEVEL_LOOP_FAILED: " + ex.GetType().Name);
        }
    }

    private async Task PartialLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(PartialPollMilliseconds, ct).ConfigureAwait(false);
                float[] snapshot;
                var now = Stopwatch.GetTimestamp();
                lock (_audioGate)
                {
                    if (!_everVoice || _utterance.Count == 0 || _lastVoiceTimestamp == 0) continue;
                    var sinceVoiceMs = Stopwatch.GetElapsedTime(_lastVoiceTimestamp, now).TotalMilliseconds;
                    if (sinceVoiceMs > _partialTailMs) continue;
                    if (_partialStarted)
                    {
                        if (Stopwatch.GetElapsedTime(_lastPartialStartedTimestamp, now).TotalMilliseconds < _partialIntervalMs) continue;
                    }
                    else if (_utterance.Count < _partialMinimumSamples)
                    {
                        continue;
                    }
                    snapshot = BuildPartialWindowLocked();
                }
                if (snapshot.Length == 0) continue;
                _partialStarted = true;
                _lastPartialStartedTimestamp = Stopwatch.GetTimestamp();
                string text;
                try
                {
                    text = await _runtime.TranscribeAsync(SpeechModelKind.TinyEnglish, snapshot, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    AppLog.Error("SPEECH_PARTIAL_FAILED: " + ex.GetType().Name + ": " + ex.Message);
                    continue;
                }
                if (text.Length == 0 || string.Equals(text, _lastPartialText, StringComparison.Ordinal)) continue;
                _lastPartialText = text;
                _events.Writer.TryWrite(new HexPartialEvent(string.Empty, text));
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            AppLog.Error("SPEECH_PARTIAL_LOOP_FAILED: " + ex.GetType().Name);
        }
    }

    private float[] BuildPartialWindowLocked()
    {
        var end = _utterance.Count;
        var lastVoiceEnd = _lastVoiceSampleIndex - _utteranceOffset;
        if (lastVoiceEnd > 0)
            end = (int)Math.Min(end, lastVoiceEnd + (SampleRate * PartialTailVoiceMilliseconds / 1000));
        end = Math.Clamp(end, 0, _utterance.Count);
        var start = Math.Max(0, end - _partialWindowSamples);
        if (end <= start) return Array.Empty<float>();
        var maxSamples = (end - start) + _partialPadSamples;
        return SpeechAudioMath.PadWindow(CollectionsMarshal.AsSpan(_utterance), start, end, 0, _options.PartialTrailingPadMilliseconds, maxSamples);
    }

    public Task<string> FinishAsync(CancellationToken ct)
    {
        lock (_finishGate) return _finishTask ??= FinishCoreAsync(ct);
    }

    private async Task<string> FinishCoreAsync(CancellationToken ct)
    {
        if (Volatile.Read(ref _cancelled) != 0) return string.Empty;
        Interlocked.Exchange(ref _finishStarted, 1);
        await StopCaptureAndLoopsAsync().ConfigureAwait(false);

        float[] audio;
        bool hadVoice;
        long lastVoiceEnd;
        lock (_audioGate)
        {
            hadVoice = _everVoice;
            audio = _utterance.ToArray();
            lastVoiceEnd = _lastVoiceSampleIndex - _utteranceOffset;
        }
        if (!hadVoice || audio.Length == 0)
        {
            AppLog.Info("SPEECH_HANDSFREE_FINAL: reason=no-speech; audioMs=0; chars=0");
            _events.Writer.TryWrite(new HexSessionEndedEvent(null));
            _events.Writer.TryComplete();
            return string.Empty;
        }

        if (lastVoiceEnd <= 0 || lastVoiceEnd > audio.Length) lastVoiceEnd = audio.Length;
        var postRoll = SampleRate * Math.Max(0, _options.VoicePostRollMilliseconds) / 1000;
        var end = (int)Math.Clamp(lastVoiceEnd + postRoll, 1, audio.Length);
        var start = Math.Max(0, end - _maxUtteranceSamples);
        var leadingPad = SampleRate * Math.Max(0, _options.LeadingSilencePadMilliseconds) / 1000;
        var trailingPad = SampleRate * Math.Max(0, _options.TrailingSilencePadMilliseconds) / 1000;
        var prepared = SpeechAudioMath.PadWindow(audio, start, end, _options.LeadingSilencePadMilliseconds, _options.TrailingSilencePadMilliseconds, _maxUtteranceSamples + leadingPad + trailingPad);
        var audioMs = audio.Length * 1000 / SampleRate;
        if (prepared.Length == 0)
        {
            AppLog.Info("SPEECH_HANDSFREE_FINAL: reason=empty-window; audioMs=" + audioMs + "; chars=0");
            _events.Writer.TryWrite(new HexSessionEndedEvent(null));
            _events.Writer.TryComplete();
            return string.Empty;
        }

        var started = Stopwatch.StartNew();
        try
        {
            var text = await _runtime.TranscribeAsync(SpeechModelKind.BaseEnglish, prepared, ct).ConfigureAwait(false);
            AppLog.Info("SPEECH_HANDSFREE_FINAL: model=base.en; audioMs=" + audioMs + "; sentMs=" + (prepared.Length * 1000 / SampleRate) + "; inferMs=" + started.ElapsedMilliseconds + "; chars=" + text.Length);
            _events.Writer.TryWrite(new HexSessionEndedEvent(null));
            _events.Writer.TryComplete();
            return text;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            AppLog.Error("SPEECH_HANDSFREE_FINAL_FAILED: " + ex.GetType().Name + ": " + ex.Message);
            throw new HexLocalApiException("transcription-failed", "Local transcription failed. Check the activity log.", ex);
        }
    }

    public async Task CancelAsync(CancellationToken ct)
    {
        if (Interlocked.Exchange(ref _cancelled, 1) != 0) return;
        await StopCaptureAndLoopsAsync().ConfigureAwait(false);
        lock (_audioGate)
        {
            _pending.Clear();
            _utterance.Clear();
        }
        _events.Writer.TryWrite(new HexSessionEndedEvent("cancelled"));
        _events.Writer.TryComplete();
    }

    private Task StopCaptureAndLoopsAsync()
    {
        lock (_stopGate) return _stopTask ??= StopCoreAsync();
    }

    private async Task StopCoreAsync()
    {
        try { _capture.Dispose(); } catch (Exception ex) { AppLog.Warn("SPEECH_MIC_STOP_FAILED: " + ex.GetType().Name); }
        try { _loopCts.Cancel(); } catch (ObjectDisposedException) { }
        try { await Task.WhenAll(_levelLoop, _partialLoop).ConfigureAwait(false); } catch { }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        await StopCaptureAndLoopsAsync().ConfigureAwait(false);
        _events.Writer.TryComplete();
        try { _loopCts.Dispose(); } catch { }
    }
}
