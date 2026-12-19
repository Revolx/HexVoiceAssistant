using System.Text;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class MicrophoneTests
{
    [Fact]
    public void ParseConfigured_ReadsJsonNullAndDeviceName()
    {
        const string defaultJson = "{\"version\":6,\"status\":\"settings\",\"settings\":[{\"key\":\"microphone\",\"value\":null,\"kind\":\"text\"}]}";
        const string deviceJson = "{\"settings\":[{\"key\":\"microphone\",\"value\":\"Mic In (2- Elgato Wave:XLR)\"}]}";
        Assert.Null(HexMicrophone.ParseConfigured(defaultJson));
        Assert.Equal("Mic In (2- Elgato Wave:XLR)", HexMicrophone.ParseConfigured(deviceJson));
        Assert.Null(HexMicrophone.ParseConfigured("none"));
        Assert.Null(HexMicrophone.ParseConfigured("System default"));
        Assert.Null(HexMicrophone.ParseConfigured(""));
        Assert.Equal("Personal Mix (Elgato Virtual Audio)", HexMicrophone.ParseConfigured("Personal Mix (Elgato Virtual Audio)"));
        Assert.Equal("Fake USB Microphone", HexMicrophone.ParseConfigured("{\"settings\":[{\"key\":\"microphone\",\"value\":\"Fake USB Microphone\"}]}"));
    }

    [Fact]
    public void ParseDevices_TrimsDeduplicatesAndIgnoresChatter()
    {
        var devices = HexMicrophone.ParseDevices("Game Capture HD60 S Audio (Game Capture HD60 S)\r\nMic In (2- Elgato Wave:XLR)\n\nmic in (2- elgato wave:xlr)\nwarning: ignored\nStream Mix (Elgato Virtual Audio)\n");
        Assert.Equal(new[] { "Game Capture HD60 S Audio (Game Capture HD60 S)", "Mic In (2- Elgato Wave:XLR)", "Stream Mix (Elgato Virtual Audio)" }, devices);
    }

    [Fact]
    public void DisplayName_DefaultsForNullNoneAndSystemDefault()
    {
        Assert.Equal("System default", HexMicrophone.DisplayName(null));
        Assert.Equal("System default", HexMicrophone.DisplayName("none"));
        Assert.Equal("System default", HexMicrophone.DisplayName("  "));
        Assert.Equal("Fake USB Microphone", HexMicrophone.DisplayName(" Fake USB Microphone "));
    }

    [Fact]
    public void MatchDeviceIndex_HandlesDefaultExactTruncatedAndUnknownNames()
    {
        var devices = new[]
        {
            new MicrophoneInputDevice(0, "Mic In (2- Elgato Wave:XLR)"),
            new MicrophoneInputDevice(1, "Personal Mix (Elgato Virtual Audi"),
            new MicrophoneInputDevice(2, "Game Capture HD60 S Audio (Game"),
        };
        Assert.Null(MicrophoneTest.MatchDeviceIndex(null, devices));
        Assert.Null(MicrophoneTest.MatchDeviceIndex("none", devices));
        Assert.Equal(0, MicrophoneTest.MatchDeviceIndex("Mic In (2- Elgato Wave:XLR)", devices));
        Assert.Equal(1, MicrophoneTest.MatchDeviceIndex("Personal Mix (Elgato Virtual Audio)", devices)); // 31-char Multimedia truncation
        Assert.Equal(2, MicrophoneTest.MatchDeviceIndex("game capture hd60 s audio (game capture hd60 s)", devices));
        Assert.Null(MicrophoneTest.MatchDeviceIndex("Unplugged USB Mic", devices));
    }

    [Fact]
    public void LevelMonitor_ComputeLevel_ReturnsRmsBasedDisplayLevel()
    {
        Assert.Equal(0d, MicrophoneLevelMonitor.ComputeLevel(Array.Empty<byte>()));
        Assert.Equal(0d, MicrophoneLevelMonitor.ComputeLevel(new byte[] { 0, 0, 0, 0, 0, 0, 0, 0 }));
        // 1000 / 32768 * 5.0 = ~0.1526; 6000 / 32768 * 5.0 = ~0.9155; clipping clamps at 1.
        Assert.InRange(MicrophoneLevelMonitor.ComputeLevel(TestPcm(1000, 160)), 0.14, 0.17);
        Assert.InRange(MicrophoneLevelMonitor.ComputeLevel(TestPcm(6000, 160)), 0.90, 0.93);
        Assert.Equal(1d, MicrophoneLevelMonitor.ComputeLevel(TestPcm(short.MaxValue, 160)));
        Assert.Equal(1d, MicrophoneLevelMonitor.ComputeLevel(TestPcm(short.MinValue, 160)));
        // A single loud sample in a quiet buffer barely moves the RMS level.
        var oneSpike = TestPcm(0, 1600);
        oneSpike[0] = 0xFF; oneSpike[1] = 0x7F;
        Assert.InRange(MicrophoneLevelMonitor.ComputeLevel(oneSpike), 0.10, 0.15);
    }

    private static byte[] TestPcm(short amplitude, int samples)
    {
        var bytes = new byte[samples * 2];
        for (var i = 0; i < samples; i++)
        {
            bytes[i * 2] = (byte)(amplitude & 0xFF);
            bytes[i * 2 + 1] = (byte)((amplitude >> 8) & 0xFF);
        }
        return bytes;
    }

    [Fact]
    public void BuildWav_WritesPcmHeaderAndData()
    {
        var pcm = new byte[] { 1, 2, 3, 4, 5, 6 };
        var wav = MicrophoneTest.BuildWav(pcm);
        Assert.Equal(44 + pcm.Length, wav.Length);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVE", Encoding.ASCII.GetString(wav, 8, 4));
        Assert.Equal("fmt ", Encoding.ASCII.GetString(wav, 12, 4));
        Assert.Equal("data", Encoding.ASCII.GetString(wav, 36, 4));
        Assert.Equal(1, BitConverter.ToInt16(wav, 20)); // PCM
        Assert.Equal(1, BitConverter.ToInt16(wav, 22)); // mono
        Assert.Equal(44100, BitConverter.ToInt32(wav, 24));
        Assert.Equal(16, BitConverter.ToInt16(wav, 34));
        Assert.Equal(pcm.Length, BitConverter.ToInt32(wav, 40));
        Assert.Equal(pcm, wav[44..]);
    }
}
