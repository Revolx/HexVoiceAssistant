using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace HexVoiceAssistant;

public sealed record MicrophoneInputDevice(int Index, string Name);

/// <summary>Stage of one hear-yourself-back microphone test.</summary>
public enum MicrophoneTestStage
{
    Starting,
    Recording,
    RecordingPaused,
    Playing,
    PlaybackPaused,
    Finished,
    Stopped,
}

public enum MicrophoneTestOutcome
{
    Finished,
    Stopped,
}

/// <summary>
/// One progress snapshot from a <see cref="MicrophoneTestSession"/>. Levels are 0..1 display values; elapsed
/// seconds count only active (unpaused) time for the current stage and duration is that stage's full length.
/// </summary>
public readonly record struct MicrophoneTestProgress(
    MicrophoneTestStage Stage,
    double InputLevel,
    double PlaybackLevel,
    double ElapsedSeconds,
    double DurationSeconds);

/// <summary>
/// Records a short microphone sample and plays it back through the default output so the user can hear
/// themselves and verify the selected source. Uses Windows Multimedia (winmm) capture + playback; no audio is
/// saved to disk, logged, or sent anywhere. This is a local test only: Hex still owns the microphone for
/// dictation and hands-free.
/// </summary>
public static class MicrophoneTest
{
    internal const int SampleRate = 44100;
    internal const int Channels = 1;
    internal const int BitsPerSample = 16;
    internal const int BlockAlign = Channels * (BitsPerSample / 8);
    internal const int AvgBytesPerSec = SampleRate * BlockAlign;
    internal const uint WaveMapper = unchecked((uint)-1);
    private const int MaxSecondsLimit = 15;
    /// <summary>Default fake recording length; tests may lengthen it via HEXVOICE_MIC_TEST_FAKE_SECONDS (1-15 s) to absorb UIA polling latency.</summary>
    internal static double FakeRecordingSeconds => double.TryParse(Environment.GetEnvironmentVariable("HEXVOICE_MIC_TEST_FAKE_SECONDS"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds) ? Math.Clamp(seconds, 1d, 15d) : 4.5d;

    public static bool IsFake => string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_MIC_TEST_FAKE"), "1", StringComparison.Ordinal);

    /// <summary>Input devices visible to Windows Multimedia, used to find the source for the local test.</summary>
    public static IReadOnlyList<MicrophoneInputDevice> ListInputDevices()
    {
        if (IsFake) return new[] { new MicrophoneInputDevice(0, "Fake Microphone") };
        var count = waveInGetNumDevs();
        var devices = new List<MicrophoneInputDevice>();
        for (uint i = 0; i < count; i++)
        {
            if (waveInGetDevCapsW((UIntPtr)i, out var caps, (uint)Marshal.SizeOf<WaveInCaps>()) != 0) continue;
            var name = (caps.szPname ?? string.Empty).Trim();
            if (name.Length > 0) devices.Add(new MicrophoneInputDevice((int)i, name));
        }
        return devices;
    }

    /// <summary>
    /// Finds the Multimedia device index for a Hex device name. Returns null for system default (WAVE_MAPPER).
    /// Hex/WASAPI endpoint names can be longer than the 31-character Multimedia name, so a truncated-prefix match
    /// is accepted; no fuzzy matching beyond that.
    /// </summary>
    public static int? MatchDeviceIndex(string? hexDeviceName, IReadOnlyList<MicrophoneInputDevice> devices)
    {
        if (HexMicrophone.IsDefault(hexDeviceName)) return null;
        var wanted = hexDeviceName!.Trim();
        if (IsFake) return devices.Count > 0 ? devices[0].Index : null;
        foreach (var device in devices)
        {
            if (string.Equals(device.Name, wanted, StringComparison.OrdinalIgnoreCase)) return device.Index;
        }
        foreach (var device in devices)
        {
            if (wanted.StartsWith(device.Name, StringComparison.OrdinalIgnoreCase) || device.Name.StartsWith(wanted, StringComparison.OrdinalIgnoreCase))
                return device.Index;
        }
        return null;
    }

    /// <summary>
    /// Fake speech-like display envelope (0..1) used only when HEXVOICE_MIC_TEST_FAKE=1 so the harness sees a
    /// moving input meter during fake recording and a moving playback meter during simulated playback.
    /// </summary>
    internal static double FakeInputLevel(double seconds)
    {
        if (seconds < 0) seconds = 0;
        var level = 0.16 + (0.50 * Math.Abs(Math.Sin(seconds * 5.2))) + (0.14 * Math.Abs(Math.Sin((seconds * 12.7) + 0.6)));
        return Math.Clamp(level, 0.06, 0.94);
    }

    /// <summary>
    /// Fake in-memory PCM for the fake test flow: a 220 Hz tone whose amplitude follows <see cref="FakeInputLevel"/>
    /// so the same playback-level code path as real audio drives the playback meter.
    /// </summary>
    internal static byte[] BuildFakePcm(double seconds)
    {
        var samples = Math.Max(0, (int)Math.Round(Math.Max(0, seconds) * SampleRate));
        var pcm = new byte[samples * BlockAlign];
        for (var i = 0; i < samples; i++)
        {
            var t = i / (double)SampleRate;
            // Encode the fake envelope on the same dBFS display curve the real capture uses, so the playback
            // meter reports the same percentages as the recording meter for the same tone.
            var dbfs = InputDisplayFloorDb + (InputDisplayRangeDb * FakeInputLevel(t));
            var amplitude = 32767d * Math.Pow(10d, dbfs / 20d);
            var sample = (short)Math.Round(Math.Sin(2 * Math.PI * 220 * t) * amplitude);
            pcm[i * 2] = (byte)(sample & 0xFF);
            pcm[(i * 2) + 1] = (byte)((sample >> 8) & 0xFF);
        }
        return pcm;
    }

    // The old linear RMS gain (x5) put ordinary speech at ~2% while playback looked loud at 60-80%. A dBFS curve
    // is what a level meter should use: quiet room noise sits near the bottom, normal speech fills the middle and
    // peaks approach the top. Both the live input and playback meters use this same display mapping.
    internal const double InputDisplayFloorDb = -64d;
    internal const double InputDisplayRangeDb = 50d;

    /// <summary>dBFS display level (0..1) for a PCM window: -64 dBFS is 0% and -14 dBFS or louder is 100%.</summary>
    internal static double ComputeDisplayLevel(ReadOnlySpan<byte> pcm)
    {
        var samples = pcm.Length / 2;
        if (samples <= 0) return 0d;
        double sum = 0;
        for (var i = 0; i < samples; i++)
        {
            var sample = BinaryPrimitives.ReadInt16LittleEndian(pcm.Slice(i * 2, 2));
            sum += (double)sample * sample;
        }
        var rms = Math.Sqrt(sum / samples);
        if (rms < 0.5d) return 0d;
        var dbfs = 20d * Math.Log10(rms / 32768d);
        return Math.Clamp((dbfs - InputDisplayFloorDb) / InputDisplayRangeDb, 0d, 1d);
    }

    /// <summary>
    /// Display level of the 100 ms window around the playback playhead, so the playback meter reflects what
    /// is being heard right now. Positions outside the recording are clamped to the nearest window.
    /// </summary>
    internal static double ComputePlaybackLevel(ReadOnlySpan<byte> pcm, double positionSeconds)
    {
        if (pcm.Length < BlockAlign) return 0d;
        var duration = pcm.Length / (double)AvgBytesPerSec;
        var windowBytes = Math.Max(BlockAlign * 32, AvgBytesPerSec / 10);
        var positionBytes = (int)Math.Round(Math.Clamp(positionSeconds, 0d, duration) * AvgBytesPerSec);
        var start = Math.Clamp(positionBytes - (windowBytes / 2), 0, Math.Max(0, pcm.Length - windowBytes));
        var length = Math.Min(windowBytes, pcm.Length - start);
        length -= length % BlockAlign;
        return length < BlockAlign ? 0d : ComputeDisplayLevel(pcm.Slice(start, length));
    }

    internal static byte[] BuildWav(byte[] pcm)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
        writer.Write(36 + pcm.Length);
        writer.Write(new[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E' });
        writer.Write(new[] { (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)Channels);
        writer.Write(SampleRate);
        writer.Write(AvgBytesPerSec);
        writer.Write((short)BlockAlign);
        writer.Write((short)BitsPerSample);
        writer.Write(new[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' });
        writer.Write(pcm.Length);
        writer.Write(pcm);
        writer.Flush();
        return stream.ToArray();
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct WaveFormatEx
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct WaveHdr
    {
        public IntPtr lpData;
        public uint dwBufferLength;
        public uint dwBytesRecorded;
        public IntPtr dwUser;
        public uint dwFlags;
        public uint dwLoops;
        public IntPtr lpNext;
        public IntPtr reserved;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WaveInCaps
    {
        public ushort wMid;
        public ushort wPid;
        public uint vDriverVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szPname;
        public uint dwFormats;
        public ushort wChannels;
        public ushort wReserved1;
    }

    internal delegate void WaveInProc(IntPtr hwi, uint uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2);

    [DllImport("winmm.dll")]
    internal static extern uint waveInGetNumDevs();

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern uint waveInGetDevCapsW(UIntPtr uDeviceID, out WaveInCaps caps, uint cbCaps);

    [DllImport("winmm.dll")]
    internal static extern uint waveInOpen(out IntPtr hwi, UIntPtr uDeviceID, ref WaveFormatEx format, WaveInProc callback, IntPtr dwInstance, uint fdwOpen);

    [DllImport("winmm.dll")]
    internal static extern uint waveInPrepareHeader(IntPtr hwi, IntPtr header, uint cbHeader);

    [DllImport("winmm.dll")]
    internal static extern uint waveInUnprepareHeader(IntPtr hwi, IntPtr header, uint cbHeader);

    [DllImport("winmm.dll")]
    internal static extern uint waveInAddBuffer(IntPtr hwi, IntPtr header, uint cbBuffer);

    [DllImport("winmm.dll")]
    internal static extern uint waveInStart(IntPtr hwi);

    [DllImport("winmm.dll")]
    internal static extern uint waveInStop(IntPtr hwi);

    [DllImport("winmm.dll")]
    internal static extern uint waveInReset(IntPtr hwi);

    [DllImport("winmm.dll")]
    internal static extern uint waveInClose(IntPtr hwi);
}

/// <summary>
/// One hear-yourself-back test run. <see cref="RunAsync"/> records and then plays back; Pause/Resume hold the
/// current stage without advancing its clock; FinishRecording ends recording early and plays what was captured;
/// Stop ends the whole test immediately (no playback while recording, playback stops while playing). Progress is
/// reported through one callback, can arrive on a background thread, and all state is per-instance.
/// </summary>
public sealed class MicrophoneTestSession : IDisposable
{
    private const int TickMilliseconds = 33;
    private const int MaxSecondsLimit = 15;

    private readonly string? _hexDeviceName;
    private readonly int _maxSeconds;
    private readonly Action<MicrophoneTestProgress>? _onProgress;
    private readonly bool _fake;
    private readonly double _fakeRecordingSeconds;
    private readonly double? _fakePlaybackSeconds;
    private CancellationTokenSource? _stopCts = new();
    private int _paused;
    private int _finishRecording;
    private int _runStarted;
    private volatile bool _running;

    public MicrophoneTestSession(string? hexDeviceName, int maxSeconds, Action<MicrophoneTestProgress>? onProgress = null)
        : this(hexDeviceName, maxSeconds, onProgress, MicrophoneTest.IsFake, MicrophoneTest.FakeRecordingSeconds)
    {
    }

    /// <summary>
    /// Test seam: runs the fake record/playback flow with caller-chosen durations. When
    /// <paramref name="fakePlaybackSeconds"/> is null the fake playback lasts as long as the fake recording.
    /// </summary>
    internal MicrophoneTestSession(string? hexDeviceName, int maxSeconds, Action<MicrophoneTestProgress>? onProgress, bool fake, double fakeRecordingSeconds, double? fakePlaybackSeconds = null)
    {
        _hexDeviceName = hexDeviceName;
        _maxSeconds = Math.Clamp(maxSeconds, 1, MaxSecondsLimit);
        _onProgress = onProgress;
        _fake = fake;
        _fakeRecordingSeconds = Math.Clamp(fakeRecordingSeconds, 0.05, MaxSecondsLimit);
        _fakePlaybackSeconds = fakePlaybackSeconds is null ? null : Math.Clamp(fakePlaybackSeconds.Value, 0.05, MaxSecondsLimit);
    }

    public bool IsPaused => Volatile.Read(ref _paused) != 0;

    public bool IsActive => _running;

    /// <summary>Runs one recording + playback pass. Throws for device/capture/playback errors, never for Stop.</summary>
    public Task<MicrophoneTestOutcome> RunAsync(CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref _runStarted, 1) != 0)
            throw new InvalidOperationException("This microphone test has already been started.");
        return RunCoreAsync(cancellationToken);
    }

    /// <summary>Pauses the active stage (recording or playback). Safe to call at any time; ignored when inactive.</summary>
    public void Pause()
    {
        if (_running) Volatile.Write(ref _paused, 1);
    }

    /// <summary>Resumes a paused recording or playback. Safe to call at any time.</summary>
    public void Resume()
    {
        Volatile.Write(ref _paused, 0);
    }

    /// <summary>Ends recording early and plays back what was captured so far (the legacy "Stop and play back").</summary>
    public void FinishRecording()
    {
        if (!_running) return;
        // Finish immediately even when paused: the captured audio starts playing without another click.
        Volatile.Write(ref _paused, 0);
        Volatile.Write(ref _finishRecording, 1);
    }

    /// <summary>Stops the whole test immediately: no playback is started and any playback stops.</summary>
    public void Stop()
    {
        var cts = Volatile.Read(ref _stopCts);
        if (cts is null) return;
        try { cts.Cancel(); } catch (ObjectDisposedException) { }
    }

    /// <summary>Cancels a run that is still active and releases its cancellation source.</summary>
    public void Dispose()
    {
        Stop();
        var cts = Interlocked.Exchange(ref _stopCts, null);
        cts?.Dispose();
    }

    private async Task<MicrophoneTestOutcome> RunCoreAsync(CancellationToken cancellationToken)
    {
        var stopCts = Volatile.Read(ref _stopCts) ?? throw new ObjectDisposedException(nameof(MicrophoneTestSession));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, stopCts.Token);
        var ct = linked.Token;
        _running = true;
        Volatile.Write(ref _paused, 0);
        Volatile.Write(ref _finishRecording, 0);
        try
        {
            Emit(MicrophoneTestStage.Starting, 0, 0, 0, _maxSeconds);
            return _fake
                ? await RunFakeAsync(ct).ConfigureAwait(false)
                : await RunRealAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            Emit(MicrophoneTestStage.Stopped, 0, 0, 0, 0);
            return MicrophoneTestOutcome.Stopped;
        }
        finally
        {
            _running = false;
            var cts = Interlocked.Exchange(ref _stopCts, null);
            cts?.Dispose();
        }
    }

    private async Task<MicrophoneTestOutcome> RunFakeAsync(CancellationToken ct)
    {
        var recordingSeconds = _fakeRecordingSeconds;
        var clock = new ActiveTimer();
        clock.Resume();
        try
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var paused = Volatile.Read(ref _paused) != 0;
                var finish = Volatile.Read(ref _finishRecording) != 0;
                if (paused) clock.Pause(); else clock.Resume();
                var elapsed = Math.Min(clock.Elapsed, recordingSeconds);
                Emit(paused ? MicrophoneTestStage.RecordingPaused : MicrophoneTestStage.Recording,
                    paused ? 0 : MicrophoneTest.FakeInputLevel(elapsed), 0, elapsed, recordingSeconds);
                if (finish || (!paused && clock.Elapsed >= recordingSeconds)) break;
                await Task.Delay(TickMilliseconds, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            clock.Pause();
        }
        var recordedSeconds = Math.Max(0.05, Math.Min(clock.Elapsed, recordingSeconds));
        var playbackSeconds = _fakePlaybackSeconds ?? recordedSeconds;
        return await PlayCoreAsync(MicrophoneTest.BuildFakePcm(playbackSeconds), ct, player: null).ConfigureAwait(false);
    }

    private async Task<MicrophoneTestOutcome> RunRealAsync(CancellationToken ct)
    {
        var deviceIndex = MicrophoneTest.MatchDeviceIndex(_hexDeviceName, MicrophoneTest.ListInputDevices());
        if (deviceIndex is null && !HexMicrophone.IsDefault(_hexDeviceName))
            throw new InvalidOperationException("Windows did not list \"" + _hexDeviceName + "\" as a recording device. Refresh the list, pick System default, or check that the microphone is connected.");

        byte[] recorded;
        using (var recorder = new WaveInRecorder(deviceIndex, () => Volatile.Read(ref _paused) == 0))
        {
            try
            {
                recorder.Start();
                var maxSeconds = (double)_maxSeconds;
                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    var paused = Volatile.Read(ref _paused) != 0;
                    var finish = Volatile.Read(ref _finishRecording) != 0;
                    var elapsed = Math.Min(recorder.CapturedSeconds, maxSeconds);
                    Emit(paused ? MicrophoneTestStage.RecordingPaused : MicrophoneTestStage.Recording,
                        paused ? 0 : recorder.Level, 0, elapsed, maxSeconds);
                    if (finish || (!paused && recorder.CapturedSeconds >= maxSeconds)) break;
                    await Task.Delay(TickMilliseconds, ct).ConfigureAwait(false);
                }
            }
            finally
            {
                recorded = recorder.Stop();
            }
        }

        var maxBytes = _maxSeconds * MicrophoneTest.AvgBytesPerSec;
        if (recorded.Length > maxBytes) recorded = recorded[..maxBytes];
        if (recorded.Length < MicrophoneTest.BlockAlign * 4)
            throw new InvalidOperationException("No audio was captured from the microphone. Check that it is connected and not muted, then try again.");

        using var player = new WaveOutPlayer(recorded);
        player.Start();
        return await PlayCoreAsync(recorded, ct, player).ConfigureAwait(false);
    }

    private async Task<MicrophoneTestOutcome> PlayCoreAsync(byte[] pcm, CancellationToken ct, WaveOutPlayer? player)
    {
        var duration = Math.Max(0.05, pcm.Length / (double)MicrophoneTest.AvgBytesPerSec);
        var clock = new ActiveTimer();
        clock.Resume();
        var pausedShown = false;
        var first = true;
        try
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var paused = Volatile.Read(ref _paused) != 0;
                if (paused != pausedShown || first)
                {
                    pausedShown = paused;
                    first = false;
                    if (paused)
                    {
                        player?.Pause();
                        clock.Pause();
                    }
                    else
                    {
                        player?.Resume();
                        clock.Resume();
                    }
                }
                var elapsed = Math.Min(clock.Elapsed, duration);
                Emit(paused ? MicrophoneTestStage.PlaybackPaused : MicrophoneTestStage.Playing,
                    0, paused ? 0 : MicrophoneTest.ComputePlaybackLevel(pcm, elapsed), elapsed, duration);
                if (!paused && player is { IsDone: true }) break;
                if (!paused && clock.Elapsed >= duration)
                {
                    if (player is not null)
                    {
                        try { await player.WaitForDoneAsync(TimeSpan.FromMilliseconds(1500), ct).ConfigureAwait(false); }
                        catch (TimeoutException) { }
                    }
                    break;
                }
                await Task.Delay(TickMilliseconds, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            player?.Dispose();
        }
        Emit(MicrophoneTestStage.Finished, 0, 0, duration, duration);
        return MicrophoneTestOutcome.Finished;
    }

    private void Emit(MicrophoneTestStage stage, double inputLevel, double playbackLevel, double elapsedSeconds, double durationSeconds)
    {
        if (_onProgress is null) return;
        try
        {
            _onProgress(new MicrophoneTestProgress(
                stage,
                Math.Clamp(inputLevel, 0d, 1d),
                Math.Clamp(playbackLevel, 0d, 1d),
                Math.Max(0d, elapsedSeconds),
                Math.Max(0d, durationSeconds)));
        }
        catch
        {
            // A progress observer must never break recording or cleanup.
        }
    }

    /// <summary>Stopwatch that only advances while running, used to freeze recording/playback progress on Pause.</summary>
    private sealed class ActiveTimer
    {
        private readonly Stopwatch _stopwatch = new();
        private double _accumulated;
        private bool _running;

        public void Resume()
        {
            if (_running) return;
            _stopwatch.Restart();
            _running = true;
        }

        public void Pause()
        {
            if (!_running) return;
            _stopwatch.Stop();
            _accumulated += _stopwatch.Elapsed.TotalSeconds;
            _running = false;
        }

        public double Elapsed => _accumulated + (_running ? _stopwatch.Elapsed.TotalSeconds : 0d);
    }

    /// <summary>
    /// Small queued-buffer winmm recorder: 4 x 100 ms buffers provide live RMS levels while capturing and make
    /// stopping (including the final partial buffer) deterministic. Paused buffers are discarded, never stored.
    /// </summary>
    private sealed class WaveInRecorder : IDisposable
    {
        private const int BufferMilliseconds = 100;
        private const int BufferCount = 4;
        private const int BufferBytes = (MicrophoneTest.SampleRate * MicrophoneTest.BlockAlign * BufferMilliseconds) / 1000;
        private const uint CallbackFunction = 0x00030000;
        private const int WimData = 0x3C0;

        private readonly int? _deviceIndex;
        private readonly Func<bool> _acceptSamples;
        private readonly object _gate = new();
        private readonly MemoryStream _pcm = new();
        private readonly IntPtr[] _headers = new IntPtr[BufferCount];
        private readonly IntPtr[] _buffers = new IntPtr[BufferCount];
        private readonly bool[] _prepared = new bool[BufferCount];
        private readonly TaskCompletionSource _drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private IntPtr _waveIn;
        private MicrophoneTest.WaveInProc? _callback;
        private int _queued;
        private long _capturedBytes;
        private double _level;
        private bool _started;
        private bool _stopping;
        private bool _stopped;

        public WaveInRecorder(int? deviceIndex, Func<bool> acceptSamples)
        {
            _deviceIndex = deviceIndex;
            _acceptSamples = acceptSamples;
        }

        public double Level
        {
            get { lock (_gate) return _level; }
        }

        public double CapturedSeconds => Interlocked.Read(ref _capturedBytes) / (double)MicrophoneTest.AvgBytesPerSec;

        public void Start()
        {
            var format = new MicrophoneTest.WaveFormatEx
            {
                wFormatTag = 1,
                nChannels = MicrophoneTest.Channels,
                nSamplesPerSec = MicrophoneTest.SampleRate,
                nAvgBytesPerSec = MicrophoneTest.AvgBytesPerSec,
                nBlockAlign = MicrophoneTest.BlockAlign,
                wBitsPerSample = MicrophoneTest.BitsPerSample,
                cbSize = 0,
            };
            var callback = new MicrophoneTest.WaveInProc(OnWaveInProc);
            var open = MicrophoneTest.waveInOpen(out _waveIn, _deviceIndex is null ? (UIntPtr)MicrophoneTest.WaveMapper : (UIntPtr)_deviceIndex.Value, ref format, callback, IntPtr.Zero, CallbackFunction);
            if (open != 0) throw new InvalidOperationException("Could not open the selected microphone for the test (Windows error " + open + "). It may be in use or unavailable.");
            _callback = callback;
            try
            {
                var headerSize = (uint)Marshal.SizeOf<MicrophoneTest.WaveHdr>();
                for (var i = 0; i < BufferCount; i++)
                {
                    _buffers[i] = Marshal.AllocHGlobal(BufferBytes);
                    _headers[i] = Marshal.AllocHGlobal((int)headerSize);
                    var header = new MicrophoneTest.WaveHdr { lpData = _buffers[i], dwBufferLength = (uint)BufferBytes };
                    Marshal.StructureToPtr(header, _headers[i], false);
                    var prepare = MicrophoneTest.waveInPrepareHeader(_waveIn, _headers[i], headerSize);
                    if (prepare != 0) throw new InvalidOperationException("Could not prepare microphone recording (Windows error " + prepare + ").");
                    _prepared[i] = true;
                    var add = MicrophoneTest.waveInAddBuffer(_waveIn, _headers[i], headerSize);
                    if (add != 0) throw new InvalidOperationException("Could not start microphone recording (Windows error " + add + ").");
                    _queued++;
                }
                var start = MicrophoneTest.waveInStart(_waveIn);
                if (start != 0) throw new InvalidOperationException("Could not start microphone recording (Windows error " + start + ").");
                _started = true;
            }
            catch
            {
                Stop();
                throw;
            }
        }

        private void OnWaveInProc(IntPtr hwi, uint message, IntPtr instance, IntPtr param1, IntPtr param2)
        {
            if (message != WimData || param1 == IntPtr.Zero) return;
            try
            {
                var drained = false;
                lock (_gate)
                {
                    if (_stopped) return;
                    if (_queued > 0) _queued--;
                    var header = Marshal.PtrToStructure<MicrophoneTest.WaveHdr>(param1);
                    var length = (int)Math.Min(header.dwBytesRecorded, (uint)BufferBytes);
                    if (length > 0 && header.lpData != IntPtr.Zero && _acceptSamples())
                    {
                        var chunk = new byte[length];
                        Marshal.Copy(header.lpData, chunk, 0, length);
                        _pcm.Write(chunk, 0, length);
                        _capturedBytes += length;
                        _level = MicrophoneTest.ComputeDisplayLevel(chunk);
                    }
                    if (!_stopping)
                    {
                        if (_waveIn != IntPtr.Zero && MicrophoneTest.waveInAddBuffer(_waveIn, param1, (uint)Marshal.SizeOf<MicrophoneTest.WaveHdr>()) == 0) _queued++;
                    }
                    else if (_queued <= 0)
                    {
                        drained = true;
                    }
                }
                if (drained) _drained.TrySetResult();
            }
            catch
            {
                // Capture is best-effort; callback errors must never escape into winmm or the UI.
            }
        }

        /// <summary>Stops capture, drains queued buffers (including the final partial one) and returns the PCM.</summary>
        public byte[] Stop()
        {
            bool waitForDrain;
            lock (_gate)
            {
                if (_stopped) return _pcm.ToArray();
                _stopping = true;
                waitForDrain = _started && _queued > 0;
            }
            var waveIn = _waveIn;
            if (waveIn != IntPtr.Zero)
            {
                try { MicrophoneTest.waveInStop(waveIn); } catch { }
                try { MicrophoneTest.waveInReset(waveIn); } catch { }
            }
            if (waitForDrain)
            {
                try { _drained.Task.Wait(TimeSpan.FromSeconds(3)); } catch { }
            }
            byte[] data;
            lock (_gate) { data = _pcm.ToArray(); }
            Cleanup();
            return data;
        }

        private void Cleanup()
        {
            lock (_gate)
            {
                if (_stopped) return;
                _stopped = true;
                var waveIn = _waveIn;
                _waveIn = IntPtr.Zero;
                if (waveIn != IntPtr.Zero)
                {
                    var headerSize = (uint)Marshal.SizeOf<MicrophoneTest.WaveHdr>();
                    for (var i = 0; i < BufferCount; i++)
                    {
                        if (!_prepared[i]) continue;
                        try { MicrophoneTest.waveInUnprepareHeader(waveIn, _headers[i], headerSize); } catch { }
                        _prepared[i] = false;
                    }
                    try { MicrophoneTest.waveInClose(waveIn); } catch { }
                }
                for (var i = 0; i < BufferCount; i++)
                {
                    if (_headers[i] != IntPtr.Zero) { Marshal.FreeHGlobal(_headers[i]); _headers[i] = IntPtr.Zero; }
                    if (_buffers[i] != IntPtr.Zero) { Marshal.FreeHGlobal(_buffers[i]); _buffers[i] = IntPtr.Zero; }
                }
                GC.KeepAlive(_callback);
                _callback = null;
            }
        }

        public void Dispose()
        {
            try { Stop(); } catch { }
        }
    }

    /// <summary>
    /// Single-buffer winmm playback with real pause/resume (<c>waveOutPause</c>/<c>waveOutRestart</c>) and
    /// immediate stop (<c>waveOutReset</c>). Replaces SoundPlayer, which cannot pause.
    /// </summary>
    private sealed class WaveOutPlayer : IDisposable
    {
        private const uint WaveMapper = unchecked((uint)-1);
        private const uint CallbackFunction = 0x00030000;
        private const int WomDone = 0x3BD;

        private readonly byte[] _pcm;
        private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private IntPtr _waveOut;
        private IntPtr _headerPtr;
        private GCHandle _pin;
        private WaveOutProc? _callback;
        private bool _prepared;
        private bool _paused;
        private bool _disposed;

        public WaveOutPlayer(byte[] pcm)
        {
            _pcm = pcm;
        }

        public bool IsDone => _done.Task.IsCompleted;

        public void Start()
        {
            var format = new MicrophoneTest.WaveFormatEx
            {
                wFormatTag = 1,
                nChannels = MicrophoneTest.Channels,
                nSamplesPerSec = MicrophoneTest.SampleRate,
                nAvgBytesPerSec = MicrophoneTest.AvgBytesPerSec,
                nBlockAlign = MicrophoneTest.BlockAlign,
                wBitsPerSample = MicrophoneTest.BitsPerSample,
                cbSize = 0,
            };
            _callback = new WaveOutProc(OnWaveOutProc);
            var open = waveOutOpen(out _waveOut, (UIntPtr)WaveMapper, ref format, _callback, IntPtr.Zero, CallbackFunction);
            if (open != 0) throw new InvalidOperationException("Could not play the recording through the default speakers (Windows error " + open + ").");
            try
            {
                _pin = GCHandle.Alloc(_pcm, GCHandleType.Pinned);
                _headerPtr = Marshal.AllocHGlobal(Marshal.SizeOf<MicrophoneTest.WaveHdr>());
                var headerSize = (uint)Marshal.SizeOf<MicrophoneTest.WaveHdr>();
                var header = new MicrophoneTest.WaveHdr { lpData = _pin.AddrOfPinnedObject(), dwBufferLength = (uint)_pcm.Length };
                Marshal.StructureToPtr(header, _headerPtr, false);
                var prepare = waveOutPrepareHeader(_waveOut, _headerPtr, headerSize);
                if (prepare != 0) throw new InvalidOperationException("Could not prepare playback through the default speakers (Windows error " + prepare + ").");
                _prepared = true;
                var write = waveOutWrite(_waveOut, _headerPtr, headerSize);
                if (write != 0) throw new InvalidOperationException("Could not start playback through the default speakers (Windows error " + write + ").");
            }
            catch
            {
                Cleanup();
                throw;
            }
        }

        public void Pause()
        {
            if (_waveOut == IntPtr.Zero || _paused) return;
            _paused = true;
            try { waveOutPause(_waveOut); } catch { }
        }

        public void Resume()
        {
            if (_waveOut == IntPtr.Zero || !_paused) return;
            _paused = false;
            try { waveOutRestart(_waveOut); } catch { }
        }

        public async Task WaitForDoneAsync(TimeSpan timeout, CancellationToken cancellationToken)
        {
            await _done.Task.WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
        }

        private void OnWaveOutProc(IntPtr hwo, uint message, IntPtr instance, IntPtr param1, IntPtr param2)
        {
            if (message == WomDone) _done.TrySetResult();
        }

        private void Cleanup()
        {
            if (_disposed) return;
            _disposed = true;
            var waveOut = _waveOut;
            _waveOut = IntPtr.Zero;
            if (waveOut != IntPtr.Zero)
            {
                try { waveOutReset(waveOut); } catch { }
                try { _done.Task.Wait(TimeSpan.FromMilliseconds(1000)); } catch { }
                if (_prepared)
                {
                    try { waveOutUnprepareHeader(waveOut, _headerPtr, (uint)Marshal.SizeOf<MicrophoneTest.WaveHdr>()); } catch { }
                    _prepared = false;
                }
                try { waveOutClose(waveOut); } catch { }
            }
            if (_headerPtr != IntPtr.Zero) { Marshal.FreeHGlobal(_headerPtr); _headerPtr = IntPtr.Zero; }
            if (_pin.IsAllocated) _pin.Free();
            GC.KeepAlive(_callback);
            _callback = null;
        }

        public void Dispose()
        {
            Cleanup();
        }

        private delegate void WaveOutProc(IntPtr hwo, uint uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2);

        [DllImport("winmm.dll")]
        private static extern uint waveOutOpen(out IntPtr hwo, UIntPtr uDeviceID, ref MicrophoneTest.WaveFormatEx format, WaveOutProc callback, IntPtr dwInstance, uint fdwOpen);

        [DllImport("winmm.dll")]
        private static extern uint waveOutPrepareHeader(IntPtr hwo, IntPtr header, uint cbHeader);

        [DllImport("winmm.dll")]
        private static extern uint waveOutUnprepareHeader(IntPtr hwo, IntPtr header, uint cbHeader);

        [DllImport("winmm.dll")]
        private static extern uint waveOutWrite(IntPtr hwo, IntPtr header, uint cbBuffer);

        [DllImport("winmm.dll")]
        private static extern uint waveOutPause(IntPtr hwo);

        [DllImport("winmm.dll")]
        private static extern uint waveOutRestart(IntPtr hwo);

        [DllImport("winmm.dll")]
        private static extern uint waveOutReset(IntPtr hwo);

        [DllImport("winmm.dll")]
        private static extern uint waveOutClose(IntPtr hwo);
    }
}