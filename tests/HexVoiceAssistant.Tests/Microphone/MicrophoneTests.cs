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

    [Fact]
    public void ComputePlaybackLevel_UsesTheWindowAroundThePlayhead()
    {
        var silence = new byte[MicrophoneTest.AvgBytesPerSec / 2];
        var loud = TestPcm(6000, MicrophoneTest.SampleRate / 2);
        var pcm = new byte[silence.Length + loud.Length];
        Buffer.BlockCopy(silence, 0, pcm, 0, silence.Length);
        Buffer.BlockCopy(loud, 0, pcm, silence.Length, loud.Length);

        Assert.Equal(0d, MicrophoneTest.ComputePlaybackLevel(pcm, 0.1));
        Assert.InRange(MicrophoneTest.ComputePlaybackLevel(pcm, 0.75), 0.97, 1.0);
        Assert.InRange(MicrophoneTest.ComputePlaybackLevel(pcm, 100.0), 0.97, 1.0); // clamped to the final window
        Assert.Equal(0d, MicrophoneTest.ComputePlaybackLevel(Array.Empty<byte>(), 0));
    }

    [Fact]
    public void ComputeDisplayLevel_UsesADbCurveSoQuietSpeechIsVisible()
    {
        // ~2% on the old linear x5 scale was ~-48 dBFS. The dBFS meter shows it around a third of the bar, while
        // normal speech (-35..-25 dBFS) fills the middle and peaks reach the top. Playback uses the same curve.
        Assert.Equal(0d, MicrophoneTest.ComputeDisplayLevel(Array.Empty<byte>()));
        Assert.Equal(0d, MicrophoneTest.ComputeDisplayLevel(new byte[200]));
        var quiet = MicrophoneTest.ComputeDisplayLevel(TestPcm(130, 160)); // -48 dBFS RMS
        Assert.InRange(quiet, 0.28, 0.38);
        var speech = MicrophoneTest.ComputeDisplayLevel(TestPcm(740, 160)); // -33 dBFS RMS
        Assert.InRange(speech, 0.58, 0.68);
        var loud = MicrophoneTest.ComputeDisplayLevel(TestPcm(3650, 160)); // -19 dBFS RMS
        Assert.InRange(loud, 0.88, 0.94);
        Assert.Equal(1d, MicrophoneTest.ComputeDisplayLevel(TestPcm(short.MaxValue, 160)));
    }

    [Fact]
    public void FakeInputAndPlaybackMetersMatchForTheSameTone()
    {
        var pcm = MicrophoneTest.BuildFakePcm(0.5);
        foreach (var t in new[] { 0.05, 0.2, 0.35, 0.45 })
        {
            var expected = MicrophoneTest.FakeInputLevel(t);
            var playback = MicrophoneTest.ComputePlaybackLevel(pcm, t);
            Assert.InRange(Math.Abs(playback - expected), 0d, 0.10);
        }
    }

    [Fact]
    public void BuildFakePcm_MatchesRequestedDurationAndCarriesTheFakeEnvelope()
    {
        var pcm = MicrophoneTest.BuildFakePcm(0.5);
        Assert.Equal(MicrophoneTest.SampleRate / 2 * MicrophoneTest.BlockAlign, pcm.Length);
        Assert.InRange(MicrophoneTest.ComputePlaybackLevel(pcm, 0.25), 0.10, 0.95);
        Assert.Empty(MicrophoneTest.BuildFakePcm(0));
        Assert.InRange(MicrophoneTest.FakeInputLevel(0.3), 0.06, 0.94);
        Assert.NotEqual(MicrophoneTest.FakeInputLevel(0.1), MicrophoneTest.FakeInputLevel(0.3));
    }

    [Fact]
    public async Task Session_FakeRun_ReportsLiveInputThenPlaybackLevels()
    {
        var log = new ProgressLog();
        using var session = new MicrophoneTestSession(null, 5, log.Add, fake: true, fakeRecordingSeconds: 0.45);
        var outcome = await session.RunAsync().WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(MicrophoneTestOutcome.Finished, outcome);
        var seen = log.Snapshot();
        Assert.Contains(seen, p => p.Stage == MicrophoneTestStage.Recording && p.InputLevel > 0.05 && p.PlaybackLevel == 0d);
        Assert.Contains(seen, p => p.Stage == MicrophoneTestStage.Playing && p.PlaybackLevel > 0.05 && p.InputLevel == 0d);
        Assert.Equal(MicrophoneTestStage.Finished, seen[^1].Stage);
        Assert.DoesNotContain(seen, p => p.Stage == MicrophoneTestStage.Stopped);
        Assert.InRange(seen.Where(p => p.Stage == MicrophoneTestStage.Recording).Max(p => p.ElapsedSeconds), 0.35, 5.0);
    }

    [Fact]
    public async Task Session_PauseDuringRecording_FreezesProgressThenResumeContinues()
    {
        var log = new ProgressLog();
        using var session = new MicrophoneTestSession(null, 5, log.Add, fake: true, fakeRecordingSeconds: 0.8, fakePlaybackSeconds: 0.6);
        var run = session.RunAsync();
        await WaitUntilAsync(() => log.Any(p => p.Stage == MicrophoneTestStage.Recording));
        session.Pause();
        await WaitUntilAsync(() => log.Any(p => p.Stage == MicrophoneTestStage.RecordingPaused));
        var paused = log.Last(p => p.Stage == MicrophoneTestStage.RecordingPaused)!.Value;
        Assert.True(session.IsPaused);

        await Task.Delay(900);
        var seen = log.Snapshot();
        Assert.DoesNotContain(seen, p => p.Stage is MicrophoneTestStage.Playing or MicrophoneTestStage.Finished or MicrophoneTestStage.Stopped);
        var frozen = log.Last(p => p.Stage == MicrophoneTestStage.RecordingPaused)!.Value;
        Assert.Equal(paused.ElapsedSeconds, frozen.ElapsedSeconds, 3);
        Assert.Equal(0d, frozen.InputLevel);
        Assert.False(run.IsCompleted);

        session.Resume();
        await WaitUntilAsync(() => log.Any(p => p.Stage == MicrophoneTestStage.Playing), 8000);
        var outcome = await run.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(MicrophoneTestOutcome.Finished, outcome);
        Assert.Contains(log.Snapshot(), p => p.Stage == MicrophoneTestStage.Finished);
    }

    [Fact]
    public async Task Session_PauseDuringPlayback_FreezesProgressThenResumeFinishes()
    {
        var log = new ProgressLog();
        using var session = new MicrophoneTestSession(null, 5, log.Add, fake: true, fakeRecordingSeconds: 0.3, fakePlaybackSeconds: 1.2);
        var run = session.RunAsync();
        await WaitUntilAsync(() => log.Any(p => p.Stage == MicrophoneTestStage.Playing), 8000);
        session.Pause();
        await WaitUntilAsync(() => log.Any(p => p.Stage == MicrophoneTestStage.PlaybackPaused));
        var paused = log.Last(p => p.Stage == MicrophoneTestStage.PlaybackPaused)!.Value;

        await Task.Delay(500);
        var seen = log.Snapshot();
        Assert.DoesNotContain(seen, p => p.Stage is MicrophoneTestStage.Finished or MicrophoneTestStage.Stopped);
        var frozen = log.Last(p => p.Stage == MicrophoneTestStage.PlaybackPaused)!.Value;
        Assert.Equal(paused.ElapsedSeconds, frozen.ElapsedSeconds, 3);
        Assert.Equal(0d, frozen.PlaybackLevel);
        Assert.False(run.IsCompleted);

        session.Resume();
        var outcome = await run.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(MicrophoneTestOutcome.Finished, outcome);
        Assert.Contains(log.Snapshot(), p => p.Stage == MicrophoneTestStage.Finished);
    }

    [Fact]
    public async Task Session_StopDuringRecording_ReturnsStoppedWithoutPlayback()
    {
        var log = new ProgressLog();
        using var session = new MicrophoneTestSession(null, 5, log.Add, fake: true, fakeRecordingSeconds: 2.0);
        var run = session.RunAsync();
        await WaitUntilAsync(() => log.Any(p => p.Stage == MicrophoneTestStage.Recording));
        session.Stop();
        var outcome = await run.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(MicrophoneTestOutcome.Stopped, outcome);
        var seen = log.Snapshot();
        Assert.DoesNotContain(seen, p => p.Stage is MicrophoneTestStage.Playing or MicrophoneTestStage.Finished);
        Assert.Equal(MicrophoneTestStage.Stopped, seen[^1].Stage);
        Assert.False(session.IsActive);
    }

    [Fact]
    public async Task Session_StopDuringPlayback_ReturnsStoppedWithoutFinish()
    {
        var log = new ProgressLog();
        using var session = new MicrophoneTestSession(null, 5, log.Add, fake: true, fakeRecordingSeconds: 0.3, fakePlaybackSeconds: 2.0);
        var run = session.RunAsync();
        await WaitUntilAsync(() => log.Any(p => p.Stage == MicrophoneTestStage.Playing), 8000);
        session.Stop();
        var outcome = await run.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(MicrophoneTestOutcome.Stopped, outcome);
        var seen = log.Snapshot();
        Assert.DoesNotContain(seen, p => p.Stage == MicrophoneTestStage.Finished);
        Assert.Equal(MicrophoneTestStage.Stopped, seen[^1].Stage);
    }

    [Fact]
    public async Task Session_FinishRecording_PlaysTheCapturedPartAndFinishes()
    {
        var log = new ProgressLog();
        using var session = new MicrophoneTestSession(null, 5, log.Add, fake: true, fakeRecordingSeconds: 2.0);
        var run = session.RunAsync();
        await WaitUntilAsync(() => log.Any(p => p.Stage == MicrophoneTestStage.Recording));
        await Task.Delay(120);
        session.FinishRecording();
        var outcome = await run.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(MicrophoneTestOutcome.Finished, outcome);
        var seen = log.Snapshot();
        var playing = seen.First(p => p.Stage == MicrophoneTestStage.Playing);
        Assert.InRange(playing.DurationSeconds, 0.05, 1.0); // ended early, not the full 2 s
        Assert.Contains(seen, p => p.Stage == MicrophoneTestStage.Finished);
        Assert.DoesNotContain(seen, p => p.Stage == MicrophoneTestStage.Stopped);
    }

    [Fact]
    public async Task Session_FinishRecordingWhilePaused_PlaysWithoutWaitingForResume()
    {
        var log = new ProgressLog();
        using var session = new MicrophoneTestSession(null, 5, log.Add, fake: true, fakeRecordingSeconds: 2.0);
        var run = session.RunAsync();
        await WaitUntilAsync(() => log.Any(p => p.Stage == MicrophoneTestStage.Recording));
        await Task.Delay(120);
        session.Pause();
        await WaitUntilAsync(() => log.Any(p => p.Stage == MicrophoneTestStage.RecordingPaused));
        var paused = log.Last(p => p.Stage == MicrophoneTestStage.RecordingPaused)!.Value;
        await Task.Delay(200);
        session.FinishRecording();
        var outcome = await run.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(MicrophoneTestOutcome.Finished, outcome);
        var seen = log.Snapshot();
        var playing = seen.First(p => p.Stage == MicrophoneTestStage.Playing);
        Assert.InRange(playing.DurationSeconds, Math.Max(0.05, paused.ElapsedSeconds - 0.02), paused.ElapsedSeconds + 0.25);
        Assert.DoesNotContain(seen, p => p.Stage == MicrophoneTestStage.PlaybackPaused);
        Assert.Contains(seen, p => p.Stage == MicrophoneTestStage.Finished);
    }

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMilliseconds = 5000)
    {
        var deadline = Environment.TickCount64 + timeoutMilliseconds;
        while (!condition())
        {
            if (Environment.TickCount64 >= deadline) throw new TimeoutException("Timed out waiting for a microphone test stage.");
            await Task.Delay(15).ConfigureAwait(false);
        }
    }

    private sealed class ProgressLog
    {
        private readonly List<MicrophoneTestProgress> _items = new();

        public void Add(MicrophoneTestProgress progress)
        {
            lock (_items) _items.Add(progress);
        }

        public MicrophoneTestProgress[] Snapshot()
        {
            lock (_items) return _items.ToArray();
        }

        public bool Any(Func<MicrophoneTestProgress, bool> predicate)
        {
            lock (_items) return _items.Any(predicate);
        }

        public MicrophoneTestProgress? Last(Func<MicrophoneTestProgress, bool> predicate)
        {
            lock (_items)
            {
                for (var i = _items.Count - 1; i >= 0; i--)
                    if (predicate(_items[i])) return _items[i];
                return null;
            }
        }
    }
}
