using System.Media;
using System.Runtime.InteropServices;

namespace HexVoiceAssistant;

public sealed record MicrophoneInputDevice(int Index, string Name);

/// <summary>
/// Records a short microphone sample and plays it back through the default output so the user can hear
/// themselves and verify the selected source. Uses Windows Multimedia (winmm) capture + SoundPlayer playback;
/// no audio is saved to disk, logged, or sent anywhere. This is a local test only: Hex still owns the
/// microphone for dictation and hands-free.
/// </summary>
public static class MicrophoneTest
{
    private const int SampleRate = 44100;
    private const int Channels = 1;
    private const int BitsPerSample = 16;
    private const int BlockAlign = Channels * (BitsPerSample / 8);
    private const int AvgBytesPerSec = SampleRate * BlockAlign;
    private const uint WaveMapper = unchecked((uint)-1);
    private const uint CallbackFunction = 0x00030000;
    private const int WimData = 0x3C0;
    private const int MaxSecondsLimit = 15;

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
    /// Records up to <paramref name="maxSeconds"/> from the selected source, then plays it back through the default
    /// output. Cancelling <paramref name="stopRecording"/> ends recording early and still plays what was captured.
    /// </summary>
    public static async Task RunAsync(string? hexDeviceName, int maxSeconds, Action<string> status, CancellationToken stopRecording)
    {
        maxSeconds = Math.Clamp(maxSeconds, 1, MaxSecondsLimit);
        if (IsFake)
        {
            await RunFakeAsync(maxSeconds, status, stopRecording).ConfigureAwait(false);
            return;
        }

        var deviceIndex = MatchDeviceIndex(hexDeviceName, ListInputDevices());
        if (deviceIndex is null && !HexMicrophone.IsDefault(hexDeviceName))
            throw new InvalidOperationException("Windows did not list \"" + hexDeviceName + "\" as a recording device. Refresh the list, pick System default, or check that the microphone is connected.");

        var recorded = await RecordAsync(deviceIndex, maxSeconds, status, stopRecording).ConfigureAwait(false);
        if (recorded.Length < BlockAlign * 4)
            throw new InvalidOperationException("No audio was captured from the microphone. Check that it is connected and not muted, then try again.");

        status("Playing back...");
        await PlayAsync(recorded).ConfigureAwait(false);
        status("Playback finished.");
    }

    private static async Task RunFakeAsync(int maxSeconds, Action<string> status, CancellationToken stopRecording)
    {
        status("Recording... speak now (up to " + maxSeconds + " s).");
        try { await Task.Delay(2200, stopRecording).ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        status("Playing back...");
        await Task.Delay(800).ConfigureAwait(false);
        status("Playback finished.");
    }

    private static async Task<byte[]> RecordAsync(int? deviceIndex, int maxSeconds, Action<string> status, CancellationToken stopRecording)
    {
        var maxBytes = SampleRate * BlockAlign * maxSeconds;
        var format = new WaveFormatEx
        {
            wFormatTag = 1,
            nChannels = Channels,
            nSamplesPerSec = SampleRate,
            nAvgBytesPerSec = AvgBytesPerSec,
            nBlockAlign = BlockAlign,
            wBitsPerSample = BitsPerSample,
            cbSize = 0,
        };
        IntPtr waveIn = IntPtr.Zero;
        IntPtr buffer = IntPtr.Zero;
        IntPtr headerPtr = IntPtr.Zero;
        var prepared = false;
        var added = false;
        WaveInProc? callback = null;
        var done = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            buffer = Marshal.AllocHGlobal(maxBytes);
            headerPtr = Marshal.AllocHGlobal(Marshal.SizeOf<WaveHdr>());
            var header = new WaveHdr { lpData = buffer, dwBufferLength = (uint)maxBytes };
            Marshal.StructureToPtr(header, headerPtr, false);

            callback = (handle, message, instance, param1, param2) =>
            {
                if (message != WimData || param1 == IntPtr.Zero) return;
                try
                {
                    var completed = Marshal.PtrToStructure<WaveHdr>(param1);
                    var length = (int)Math.Min(completed.dwBytesRecorded, (uint)maxBytes);
                    var data = new byte[length];
                    if (length > 0) Marshal.Copy(buffer, data, 0, length);
                    done.TrySetResult(data);
                }
                catch (Exception ex)
                {
                    done.TrySetException(ex);
                }
            };

            var openResult = waveInOpen(out waveIn, deviceIndex is null ? (UIntPtr)WaveMapper : (UIntPtr)deviceIndex.Value, ref format, callback, IntPtr.Zero, CallbackFunction);
            if (openResult != 0) throw new InvalidOperationException("Could not open the selected microphone for the test (Windows error " + openResult + "). It may be in use or unavailable.");
            var prepareResult = waveInPrepareHeader(waveIn, headerPtr, (uint)Marshal.SizeOf<WaveHdr>());
            if (prepareResult != 0) throw new InvalidOperationException("Could not prepare microphone recording (Windows error " + prepareResult + ").");
            prepared = true;
            var addResult = waveInAddBuffer(waveIn, headerPtr, (uint)Marshal.SizeOf<WaveHdr>());
            if (addResult != 0) throw new InvalidOperationException("Could not start microphone recording (Windows error " + addResult + ").");
            added = true;
            var startResult = waveInStart(waveIn);
            if (startResult != 0) throw new InvalidOperationException("Could not start microphone recording (Windows error " + startResult + ").");

            status("Recording... speak now (up to " + maxSeconds + " s).");
            try { await Task.Delay(maxSeconds * 1000, stopRecording).ConfigureAwait(false); }
            catch (OperationCanceledException) { }

            waveInStop(waveIn);
            waveInReset(waveIn);
            var data = await done.Task.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            return data;
        }
        finally
        {
            if (waveIn != IntPtr.Zero)
            {
                try
                {
                    if (added) waveInUnprepareHeader(waveIn, headerPtr, (uint)Marshal.SizeOf<WaveHdr>());
                    else if (prepared) waveInUnprepareHeader(waveIn, headerPtr, (uint)Marshal.SizeOf<WaveHdr>());
                }
                catch { }
                try { waveInClose(waveIn); } catch { }
            }
            if (headerPtr != IntPtr.Zero) Marshal.FreeHGlobal(headerPtr);
            if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
            GC.KeepAlive(callback);
        }
    }

    private static async Task PlayAsync(byte[] pcm)
    {
        using var stream = new MemoryStream(BuildWav(pcm));
        using var player = new SoundPlayer(stream);
        player.Load();
        await Task.Run(() => player.PlaySync()).ConfigureAwait(false);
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

    private delegate void WaveInProc(IntPtr hwi, uint uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2);

    [DllImport("winmm.dll")]
    private static extern uint waveInGetNumDevs();

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern uint waveInGetDevCapsW(UIntPtr uDeviceID, out WaveInCaps caps, uint cbCaps);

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
