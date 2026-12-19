using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace HexVoiceAssistant;

/// <summary>
/// Lightweight microphone level monitor for push-to-talk visualization: opens the selected input through Windows
/// Multimedia, computes only the RMS level of each ~40 ms buffer in memory, and discards the samples. No audio is
/// written to disk, logged, or sent anywhere. It exists because the Hex CLI does not expose live input levels;
/// hands-free uses Hex's own local API levels instead. If the device cannot be opened the service falls back to a
/// gentle synthetic animation. Set HEXVOICE_MIC_LEVEL_FAKE=1 in isolated tests to avoid touching audio hardware.
/// </summary>
internal sealed class MicrophoneLevelMonitor : IDisposable
{
    private const int SampleRate = 16000;
    private const int Channels = 1;
    private const int BitsPerSample = 16;
    private const int BlockAlign = Channels * (BitsPerSample / 8);
    private const int AvgBytesPerSec = SampleRate * BlockAlign;
    private const int BufferMilliseconds = 40;
    private const int BufferCount = 4;
    private const int BufferBytes = (SampleRate * BlockAlign * BufferMilliseconds) / 1000;
    private const uint WaveMapper = unchecked((uint)-1);
    private const uint CallbackFunction = 0x00030000;
    private const int WimData = 0x3C0;
    private const double RmsGain = 5.0;

    private readonly string? _hexDeviceName;
    private readonly Action<double> _onLevel;
    private readonly bool _fake;
    private readonly object _gate = new();
    private IntPtr _waveIn;
    private readonly IntPtr[] _headers = new IntPtr[BufferCount];
    private readonly IntPtr[] _buffers = new IntPtr[BufferCount];
    private WaveInProc? _callback;
    private Thread? _fakeThread;
    private volatile bool _running;
    private bool _disposed;

    public MicrophoneLevelMonitor(string? hexDeviceName, Action<double> onLevel)
    {
        _hexDeviceName = hexDeviceName;
        _onLevel = onLevel ?? throw new ArgumentNullException(nameof(onLevel));
        _fake = string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_MIC_LEVEL_FAKE"), "1", StringComparison.Ordinal);
    }

    public bool IsFake => _fake;

    public static bool FakeRequested => string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_MIC_LEVEL_FAKE"), "1", StringComparison.Ordinal);

    /// <summary>Starts capturing levels. Throws when the selected and default devices cannot be opened.</summary>
    public void Start()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(MicrophoneLevelMonitor));
        if (_running) return;
        if (_fake)
        {
            _running = true;
            _fakeThread = new Thread(FakeLoop) { IsBackground = true, Name = "HexVoiceAssistant fake mic level" };
            _fakeThread.Start();
            return;
        }

        int? explicitIndex = null;
        if (!HexMicrophone.IsDefault(_hexDeviceName))
        {
            explicitIndex = MicrophoneTest.MatchDeviceIndex(_hexDeviceName, MicrophoneTest.ListInputDevices());
        }
        try
        {
            Open(explicitIndex);
        }
        catch when (explicitIndex is not null)
        {
            // The configured Hex device may be held exclusively or exposed under another name; try the default input.
            CleanupReal();
            Open(null);
        }
        _running = true;
    }

    private void Open(int? deviceIndex)
    {
        var format = new WaveFormatEx { wFormatTag = 1, nChannels = Channels, nSamplesPerSec = SampleRate, nAvgBytesPerSec = AvgBytesPerSec, nBlockAlign = BlockAlign, wBitsPerSample = BitsPerSample, cbSize = 0 };
        var callback = new WaveInProc(OnWaveInProc);
        var result = waveInOpen(out _waveIn, deviceIndex is null ? (UIntPtr)WaveMapper : (UIntPtr)deviceIndex.Value, ref format, callback, IntPtr.Zero, CallbackFunction);
        if (result != 0) throw new InvalidOperationException("Could not open microphone for live levels (Windows error " + result + ").");
        _callback = callback;
        var headerSize = (uint)Marshal.SizeOf<WaveHdr>();
        for (var i = 0; i < BufferCount; i++)
        {
            _buffers[i] = Marshal.AllocHGlobal(BufferBytes);
            _headers[i] = Marshal.AllocHGlobal((int)headerSize);
            var header = new WaveHdr { lpData = _buffers[i], dwBufferLength = (uint)BufferBytes };
            Marshal.StructureToPtr(header, _headers[i], false);
            var prepare = waveInPrepareHeader(_waveIn, _headers[i], headerSize);
            if (prepare != 0) throw new InvalidOperationException("Could not prepare microphone level capture (Windows error " + prepare + ").");
            var add = waveInAddBuffer(_waveIn, _headers[i], headerSize);
            if (add != 0) throw new InvalidOperationException("Could not queue microphone level capture (Windows error " + add + ").");
        }
        var start = waveInStart(_waveIn);
        if (start != 0) throw new InvalidOperationException("Could not start microphone level capture (Windows error " + start + ").");
    }

    private void OnWaveInProc(IntPtr hwi, uint message, IntPtr instance, IntPtr param1, IntPtr param2)
    {
        if (message != WimData || param1 == IntPtr.Zero || !_running) return;
        try
        {
            var header = Marshal.PtrToStructure<WaveHdr>(param1);
            if (header.dwBytesRecorded > 0 && header.lpData != IntPtr.Zero)
            {
                var bytes = new byte[(int)Math.Min(header.dwBytesRecorded, (uint)BufferBytes)];
                Marshal.Copy(header.lpData, bytes, 0, bytes.Length);
                var level = ComputeLevel(bytes);
                try { _onLevel(level); } catch { }
            }
            if (_running) waveInAddBuffer(_waveIn, param1, (uint)Marshal.SizeOf<WaveHdr>());
        }
        catch
        {
            // Capture is best-effort; stop errors must never affect recording or the assistant.
        }
    }

    private void FakeLoop()
    {
        var started = Environment.TickCount64;
        while (_running)
        {
            var t = (Environment.TickCount64 - started) / 1000.0;
            var level = Math.Clamp(0.16 + (0.52 * Math.Abs(Math.Sin(t * 4.6))) + (0.14 * Math.Sin(t * 11.3)), 0.06, 0.94);
            try { _onLevel(level); } catch { }
            Thread.Sleep(BufferMilliseconds);
        }
    }

    /// <summary>Converts 16-bit little-endian mono PCM to a 0..1 display level from its RMS amplitude.</summary>
    internal static double ComputeLevel(ReadOnlySpan<byte> pcm)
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
        return Math.Clamp((rms / 32768d) * RmsGain, 0d, 1d);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _running = false;
        if (_fake)
        {
            try { _fakeThread?.Join(500); } catch { }
            _fakeThread = null;
            return;
        }
        CleanupReal();
    }

    private void CleanupReal()
    {
        var waveIn = _waveIn;
        _waveIn = IntPtr.Zero;
        if (waveIn != IntPtr.Zero)
        {
            try { waveInStop(waveIn); } catch { }
            try { waveInReset(waveIn); } catch { }
            for (var i = 0; i < BufferCount; i++)
            {
                if (_headers[i] != IntPtr.Zero)
                {
                    try { waveInUnprepareHeader(waveIn, _headers[i], (uint)Marshal.SizeOf<WaveHdr>()); } catch { }
                }
            }
            try { waveInClose(waveIn); } catch { }
        }
        for (var i = 0; i < BufferCount; i++)
        {
            if (_headers[i] != IntPtr.Zero) { Marshal.FreeHGlobal(_headers[i]); _headers[i] = IntPtr.Zero; }
            if (_buffers[i] != IntPtr.Zero) { Marshal.FreeHGlobal(_buffers[i]); _buffers[i] = IntPtr.Zero; }
        }
        GC.KeepAlive(_callback);
        _callback = null;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct WaveFormatEx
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
    private struct WaveHdr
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

    private delegate void WaveInProc(IntPtr hwi, uint uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2);

    [DllImport("winmm.dll")]
    private static extern uint waveInOpen(out IntPtr hwi, UIntPtr uDeviceID, ref WaveFormatEx format, WaveInProc callback, IntPtr dwInstance, uint fdwOpen);

    [DllImport("winmm.dll")]
    private static extern uint waveInPrepareHeader(IntPtr hwi, IntPtr header, uint cbHeader);

    [DllImport("winmm.dll")]
    private static extern uint waveInUnprepareHeader(IntPtr hwi, IntPtr header, uint cbHeader);

    [DllImport("winmm.dll")]
    private static extern uint waveInAddBuffer(IntPtr hwi, IntPtr header, uint cbBuffer);

    [DllImport("winmm.dll")]
    private static extern uint waveInStart(IntPtr hwi);

    [DllImport("winmm.dll")]
    private static extern uint waveInStop(IntPtr hwi);

    [DllImport("winmm.dll")]
    private static extern uint waveInReset(IntPtr hwi);

    [DllImport("winmm.dll")]
    private static extern uint waveInClose(IntPtr hwi);
}
