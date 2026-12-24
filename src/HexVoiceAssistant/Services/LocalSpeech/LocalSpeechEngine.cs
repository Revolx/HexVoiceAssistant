using System.Diagnostics;

namespace HexVoiceAssistant;

/// <summary>
/// Push-to-talk entry point for the bundled local speech stack. Owns a <see cref="LocalSpeechRuntime"/>
/// (unless one is shared in) so the base.en model is loaded once and reused across presses, and creates a
/// <see cref="LocalPushToTalkSession"/> per press. The session opens the selected microphone (or the
/// test-only scripted text when <c>HEXVOICE_E2E_LOCAL_SPEECH_PTT_TEXT</c> is set), records 16 kHz mono audio
/// in memory, and on stop transcribes with base.en. No Hex, no network, no audio written to disk.
/// </summary>
public sealed class LocalSpeechEngine : IDisposable
{
    private readonly LocalSpeechRuntime _runtime;
    private readonly bool _ownsRuntime;
    private readonly LocalSpeechOptions _options;
    private bool _disposed;

    /// <summary>
    /// <paramref name="options"/> defaults to <see cref="LocalSpeechOptions.FromEnvironment"/> (so the
    /// test-only scripted environment variables are honoured). Pass a shared <paramref name="runtime"/> to
    /// reuse loaded models and serialise Whisper with a <see cref="LocalDictationClient"/>.
    /// </summary>
    public LocalSpeechEngine(LocalSpeechOptions? options = null, LocalSpeechRuntime? runtime = null)
    {
        _options = options ?? LocalSpeechOptions.FromEnvironment();
        _runtime = runtime ?? new LocalSpeechRuntime(_options);
        _ownsRuntime = runtime is null;
    }

    public LocalSpeechOptions Options => _options;

    public LocalSpeechRuntime Runtime => _runtime;

    /// <summary>
    /// Starts a push-to-talk recording and returns the session (microphone already open). Call
    /// <see cref="LocalPushToTalkSession.StopAndTranscribeAsync"/> on key release, or
    /// <see cref="LocalPushToTalkSession.CancelAsync"/> to discard. <paramref name="microphoneDeviceId"/>
    /// overrides the persisted <see cref="AppSettings.SpeechMicrophoneDevice"/> when non-null; the default
    /// (null) applies the saved selection, which is null for the system default microphone.
    /// </summary>
    /// <exception cref="InvalidOperationException">The microphone could not be opened.</exception>
    public LocalPushToTalkSession StartPushToTalk(string? microphoneDeviceId = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var session = new LocalPushToTalkSession(_options, _runtime, microphoneDeviceId);
        try
        {
            session.Start();
            return session;
        }
        catch
        {
            try { session.DisposeAsync().AsTask().GetAwaiter().GetResult(); } catch { }
            throw;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_ownsRuntime) _runtime.Dispose();
    }
}

/// <summary>
/// One push-to-talk recording. Construct directly and call <see cref="Start"/> (or use
/// <see cref="LocalSpeechEngine.StartPushToTalk"/>) on key down; on key up call
/// <see cref="StopAndTranscribeAsync"/>, which stops capture and returns the base.en transcript, or null
/// for silence/empty speech. <see cref="CancelAsync"/> discards the recording. Dispose to release the
/// microphone if neither stop nor cancel ran. Audio is held only in memory and capped at
/// <see cref="LocalSpeechOptions.PushToTalkMaxSeconds"/> (default 60 s); only metadata is logged.
/// </summary>
public sealed class LocalPushToTalkSession : IAsyncDisposable
{
    private readonly LocalSpeechRuntime _runtime;
    private readonly bool _ownsRuntime;
    private readonly LocalSpeechOptions _options;
    private readonly string? _microphoneDeviceId;
    private readonly string? _scriptedText;
    private readonly int _maxSamples;
    private readonly List<float> _audio = new();
    private readonly object _gate = new();
    private readonly CancellationTokenSource _cts = new();
    private MicrophoneCapture? _capture;
    private Task<string?>? _transcribeTask;
    private int _started;
    private int _stopped;
    private int _cancelled;
    private int _disposed;
    private int _maxLengthLogged;
    private volatile bool _captureLost;

    /// <summary>
    /// <paramref name="options"/> defaults to <see cref="LocalSpeechOptions.FromEnvironment"/>;
    /// <paramref name="microphoneDeviceId"/> null applies the persisted selection; a shared
    /// <paramref name="runtime"/> is not disposed with the session.
    /// </summary>
    public LocalPushToTalkSession(LocalSpeechOptions? options = null, LocalSpeechRuntime? runtime = null, string? microphoneDeviceId = null)
    {
        _options = options ?? LocalSpeechOptions.FromEnvironment();
        _runtime = runtime ?? new LocalSpeechRuntime(_options);
        _ownsRuntime = runtime is null;
        _microphoneDeviceId = microphoneDeviceId;
        _scriptedText = _options.ScriptedPushToTalkText;
        _maxSamples = SpeechAudioMath.SampleRate * Math.Max(1, _options.PushToTalkMaxSeconds);
    }

    /// <summary>True from <see cref="Start"/> until stop/cancel (or an unexpected microphone loss).</summary>
    public bool IsRecording => Volatile.Read(ref _started) != 0 && Volatile.Read(ref _stopped) == 0 &&
        Volatile.Read(ref _cancelled) == 0 && !_captureLost;

    /// <summary>
    /// Opens the selected microphone and starts recording (16 kHz mono in memory). With the test-only
    /// scripted text configured this does not touch any audio hardware. Safe to call once; calling again is a no-op.
    /// </summary>
    /// <exception cref="InvalidOperationException">The microphone could not be opened.</exception>
    public void Start()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (Interlocked.Exchange(ref _started, 1) != 0) return;
        if (_scriptedText is not null) return;

        string? deviceId;
        try { deviceId = _microphoneDeviceId ?? SpeechMicrophones.LoadSelectedDeviceId(); }
        catch (Exception ex)
        {
            AppLog.Warn("SPEECH_PTT_SETTING_READ_FAILED: " + ex.GetType().Name);
            deviceId = null;
        }
        try
        {
            _capture = MicrophoneCapture.Start(deviceId, OnSamples, OnCaptureStopped, message => AppLog.Warn(message));
        }
        catch (Exception ex)
        {
            Interlocked.Exchange(ref _started, 0); // a failed open may be retried with Start()
            AppLog.Error("SPEECH_PTT_MIC_OPEN_FAILED: " + ex.GetType().Name + ": " + ex.Message);
            throw new InvalidOperationException("Could not open the microphone: " + ex.Message, ex);
        }
    }

    /// <summary>Asynchronous convenience wrapper around <see cref="Start"/>.</summary>
    public Task StartAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        Start();
        return Task.CompletedTask;
    }

    private void OnSamples(float[] samples)
    {
        if (samples.Length == 0) return;
        lock (_gate)
        {
            if (Volatile.Read(ref _stopped) != 0 || Volatile.Read(ref _cancelled) != 0) return;
            var remaining = _maxSamples - _audio.Count;
            if (remaining <= 0)
            {
                LogMaxLengthOnce();
                return;
            }
            if (samples.Length <= remaining)
            {
                _audio.AddRange(samples);
            }
            else
            {
                _audio.AddRange(samples.AsSpan(0, remaining).ToArray());
                LogMaxLengthOnce();
            }
        }
    }

    private void LogMaxLengthOnce()
    {
        if (Interlocked.Exchange(ref _maxLengthLogged, 1) == 0)
            AppLog.Warn("SPEECH_PTT_MAX_LENGTH: limitSeconds=" + _options.PushToTalkMaxSeconds);
    }

    private void OnCaptureStopped(Exception ex)
    {
        if (Volatile.Read(ref _stopped) != 0 || Volatile.Read(ref _cancelled) != 0 || Volatile.Read(ref _disposed) != 0) return;
        _captureLost = true;
        AppLog.Warn("SPEECH_PTT_MIC_LOST: " + ex.GetType().Name + ": " + ex.Message);
    }

    /// <summary>
    /// Stops capture and transcribes the recording with base.en on a thread-pool task. Returns the trimmed
    /// transcript, or null when the recording held no speech (or the model returned nothing). Calls share one
    /// result. Throws <see cref="OperationCanceledException"/> when cancelled and <see cref="InvalidOperationException"/>
    /// when transcription fails. The transcript is never logged here; the caller logs HEARD.
    /// </summary>
    public Task<string?> StopAndTranscribeAsync(CancellationToken ct = default)
    {
        lock (_gate)
        {
            if (_transcribeTask is not null) return _transcribeTask;
        }
        // A stop before Start is a usage error: return a faulted task without caching it, so a later Start + stop works.
        if (Volatile.Read(ref _started) == 0 && Volatile.Read(ref _cancelled) == 0)
            return Task.FromException<string?>(new InvalidOperationException("Start() must be called before StopAndTranscribeAsync()."));
        lock (_gate) return _transcribeTask ??= StopAndTranscribeCoreAsync(ct);
    }

    private async Task<string?> StopAndTranscribeCoreAsync(CancellationToken ct)
    {
        if (Volatile.Read(ref _cancelled) != 0) return null;
        if (Volatile.Read(ref _started) == 0) throw new InvalidOperationException("Start() must be called before StopAndTranscribeAsync().");
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        Interlocked.Exchange(ref _stopped, 1);
        try { _capture?.Dispose(); } catch (Exception ex) { AppLog.Warn("SPEECH_PTT_STOP_FAILED: " + ex.GetType().Name); }
        _capture = null;

        if (_scriptedText is not null)
        {
            await Task.Yield();
            return string.IsNullOrWhiteSpace(_scriptedText) ? null : _scriptedText.Trim();
        }

        float[] audio;
        lock (_gate) audio = _audio.ToArray();
        var sampleRate = SpeechAudioMath.SampleRate;
        var audioMs = audio.Length * 1000 / sampleRate;
        var leadingPad = sampleRate * Math.Max(0, _options.LeadingSilencePadMilliseconds) / 1000;
        var trailingPad = sampleRate * Math.Max(0, _options.TrailingSilencePadMilliseconds) / 1000;
        var prepared = SpeechAudioMath.PrepareForWhisper(
            audio,
            _options.VoiceRmsDb,
            _options.VoicePeakDb,
            _options.VoicePreRollMilliseconds,
            _options.VoicePostRollMilliseconds,
            _options.LeadingSilencePadMilliseconds,
            _options.TrailingSilencePadMilliseconds,
            _maxSamples + leadingPad + trailingPad);
        if (prepared.Length == 0)
        {
            AppLog.Info("SPEECH_PTT_RESULT: reason=no-speech; audioMs=" + audioMs + "; chars=0");
            return null;
        }

        var started = Stopwatch.StartNew();
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _cts.Token);
            var text = await _runtime.TranscribeAsync(SpeechModelKind.BaseEnglish, prepared, linked.Token).ConfigureAwait(false);
            AppLog.Info("SPEECH_PTT_RESULT: model=base.en; audioMs=" + audioMs + "; sentMs=" + (prepared.Length * 1000 / sampleRate) + "; inferMs=" + started.ElapsedMilliseconds + "; chars=" + text.Length);
            return text.Length == 0 ? null : text;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            AppLog.Error("SPEECH_PTT_TRANSCRIBE_FAILED: " + ex.GetType().Name + ": " + ex.Message);
            throw new InvalidOperationException("Local transcription failed: " + ex.Message, ex);
        }
    }

    /// <summary>Stops capture, discards all recorded audio and cancels an in-flight transcription. Idempotent.</summary>
    public async Task CancelAsync(CancellationToken ct = default)
    {
        if (Interlocked.Exchange(ref _cancelled, 1) != 0) return;
        try { _cts.Cancel(); } catch (ObjectDisposedException) { }
        Interlocked.Exchange(ref _stopped, 1);
        var capture = _capture;
        _capture = null;
        try { capture?.Dispose(); } catch { }
        Task<string?>? pending;
        lock (_gate)
        {
            _audio.Clear();
            pending = _transcribeTask;
        }
        if (pending is not null)
        {
            try { await pending.ConfigureAwait(false); } catch { }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        Task<string?>? pending = null;
        try { await CancelAsync().ConfigureAwait(false); }
        catch { }
        lock (_gate) pending = _transcribeTask;
        if (pending is not null)
        {
            try { await pending.ConfigureAwait(false); } catch { }
        }
        try { _cts.Dispose(); } catch { }
        if (_ownsRuntime) _runtime.Dispose();
    }
}
