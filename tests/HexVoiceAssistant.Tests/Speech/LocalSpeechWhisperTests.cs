using System.Diagnostics;
using System.Text;
using HexVoiceAssistant;
using Xunit;
using Xunit.Abstractions;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// Real in-process Whisper.net transcription on net8.0-windows using the bundled q5_1 models and short
/// TTS fixture WAVs (Open Notepad / Take a screenshot). This is the only suite that loads the real models;
/// it isolates HEXVOICE_DATA_ROOT so the four extracted Whisper native libraries (and any legacy model
/// cleanup) land in a temp folder that is removed afterwards. 0.57 streams the models from the embedded
/// resources: no speech-models copies are created.
/// </summary>
[Collection(SettingsStoreCollection.Name)]
public class LocalSpeechWhisperTests : IDisposable
{
    private const string OpenNotepadFixture = "cmd1-open-notepad.wav";
    private const string ScreenshotFixture = "cmd3-take-screenshot.wav";

    private readonly ITestOutputHelper _output;
    private readonly DataRoot _data = new();

    public LocalSpeechWhisperTests(ITestOutputHelper output)
    {
        _output = output;
    }

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task RealWhisper_TinyThenBase_TranscribeBundledSpeech_LazilyWithMetadataOnlyLogs()
    {
        var samples = LoadWavMono16k(OpenNotepadFixture);
        Assert.Equal(27_120, samples.Length); // 1.695 s of 16 kHz mono PCM16
        var prepared = SpeechAudioMath.PrepareForWhisper(samples);
        Assert.NotEmpty(prepared);
        Assert.InRange(prepared.Length, 16_000, 3 * SpeechAudioMath.SampleRate);

        // 0.57 never extracts the models to speech-models, and the native libraries are only extracted on first use.
        Assert.False(Directory.Exists(AppPaths.SpeechModelsDirectory), "0.57 must not create speech-models copies");
        Assert.False(Directory.Exists(SpeechNativeLibraries.RuntimeDirectory), "native libraries are extracted lazily on first model load");

        using var runtime = new LocalSpeechRuntime();
        Assert.False(runtime.IsModelLoaded(SpeechModelKind.TinyEnglish));
        Assert.False(runtime.IsModelLoaded(SpeechModelKind.BaseEnglish));

        var tinyWatch = Stopwatch.StartNew();
        var tiny = await runtime.TranscribeAsync(SpeechModelKind.TinyEnglish, prepared);
        tinyWatch.Stop();
        Assert.Contains("notepad", tiny, StringComparison.OrdinalIgnoreCase);
        Assert.True(runtime.IsModelLoaded(SpeechModelKind.TinyEnglish));
        Assert.False(runtime.IsModelLoaded(SpeechModelKind.BaseEnglish));
        Assert.False(Directory.Exists(AppPaths.SpeechModelsDirectory), "loading tiny.en must not extract it to speech-models");
        Assert.Equal(4, Directory.GetFiles(SpeechNativeLibraries.RuntimeDirectory).Length);
        foreach (var native in SpeechNativeLibraries.Files)
            Assert.True(File.Exists(Path.Combine(SpeechNativeLibraries.RuntimeDirectory, native.FileName)), "missing extracted native " + native.FileName);

        var baseWatch = Stopwatch.StartNew();
        var final = await runtime.TranscribeAsync(SpeechModelKind.BaseEnglish, prepared);
        baseWatch.Stop();
        Assert.Contains("notepad", final, StringComparison.OrdinalIgnoreCase);
        Assert.True(runtime.IsModelLoaded(SpeechModelKind.BaseEnglish));
        Assert.False(Directory.Exists(AppPaths.SpeechModelsDirectory), "loading base.en must not extract it to speech-models either");

        // Second fixture and a warm tiny pass (model already loaded) for a less pessimistic timing.
        var screenshotSamples = LoadWavMono16k(ScreenshotFixture);
        var screenshotPrepared = SpeechAudioMath.PrepareForWhisper(screenshotSamples);
        Assert.NotEmpty(screenshotPrepared);
        var screenshotWatch = Stopwatch.StartNew();
        var screenshot = await runtime.TranscribeAsync(SpeechModelKind.BaseEnglish, screenshotPrepared);
        screenshotWatch.Stop();
        Assert.Contains("screenshot", screenshot, StringComparison.OrdinalIgnoreCase);

        var warmWatch = Stopwatch.StartNew();
        var warm = await runtime.TranscribeAsync(SpeechModelKind.TinyEnglish, prepared);
        warmWatch.Stop();
        Assert.Contains("notepad", warm, StringComparison.OrdinalIgnoreCase);

        _output.WriteLine("tiny.en  open-notepad   : " + tinyWatch.ElapsedMilliseconds + " ms (cold: native extraction + embedded load + inference) -> " + tiny);
        _output.WriteLine("base.en  open-notepad   : " + baseWatch.ElapsedMilliseconds + " ms (cold: embedded load + inference) -> " + final);
        _output.WriteLine("base.en  take-screenshot: " + screenshotWatch.ElapsedMilliseconds + " ms (warm model) -> " + screenshot);
        _output.WriteLine("tiny.en  open-notepad   : " + warmWatch.ElapsedMilliseconds + " ms (warm model) -> " + warm);

        // Privacy: the activity log records model metadata only, never transcript text.
        var log = File.ReadAllText(AppPaths.ActivityLogPath);
        Assert.Contains("SPEECH_MODEL_READY model=tiny.en", log);
        Assert.Contains("SPEECH_MODEL_READY model=base.en", log);
        Assert.Contains("source=embedded", log);
        Assert.Contains("mode=memory", log);
        Assert.Contains("sha256=" + SpeechModels.TinyEnglishSha256, log);
        Assert.Contains("SPEECH_MODEL_LOADED model=tiny.en", log);
        Assert.Contains("SPEECH_MODEL_LOADED model=base.en", log);
        Assert.Contains("SPEECH_NATIVE_READY files=4; bytes=" + SpeechNativeLibraries.TotalBytes + "; extracted=4; reused=0", log);
        Assert.Contains("SPEECH_NATIVE_READY files=4; bytes=" + SpeechNativeLibraries.TotalBytes + "; extracted=0; reused=4", log);
        Assert.DoesNotContain("notepad", log, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("screenshot", log, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task WarmAsync_LoadsTinyWithoutTranscribing_AndDoesNotLoadBase()
    {
        using var runtime = new LocalSpeechRuntime();
        Assert.False(runtime.IsModelLoaded(SpeechModelKind.TinyEnglish));
        Assert.False(runtime.IsModelLoaded(SpeechModelKind.BaseEnglish));

        await runtime.WarmAsync(SpeechModelKind.TinyEnglish);

        Assert.True(runtime.IsModelLoaded(SpeechModelKind.TinyEnglish));
        Assert.False(runtime.IsModelLoaded(SpeechModelKind.BaseEnglish));
        Assert.False(Directory.Exists(AppPaths.SpeechModelsDirectory), "warm-up must not extract a model copy to speech-models");
        var log = File.ReadAllText(AppPaths.ActivityLogPath);
        Assert.Contains("SPEECH_MODEL_LOADED model=tiny.en", log);
        Assert.DoesNotContain("SPEECH_MODEL_LOADED model=base.en", log);

        // A pre-warmed model still transcribes exactly as before.
        var prepared = SpeechAudioMath.PrepareForWhisper(LoadWavMono16k(OpenNotepadFixture));
        var warm = await runtime.TranscribeAsync(SpeechModelKind.TinyEnglish, prepared);
        Assert.Contains("notepad", warm, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TranscribeAsync_EmptySamples_ReturnsEmpty_WithoutLoadingAModel()
    {
        using var runtime = new LocalSpeechRuntime();
        Assert.Equal(string.Empty, await runtime.TranscribeAsync(SpeechModelKind.TinyEnglish, ReadOnlyMemory<float>.Empty));
        Assert.False(runtime.IsModelLoaded(SpeechModelKind.TinyEnglish));
        Assert.False(Directory.Exists(AppPaths.SpeechModelsDirectory));
        Assert.False(Directory.Exists(SpeechNativeLibraries.RuntimeDirectory), "no native extraction without a model load");
    }

    [Fact]
    public async Task TranscribeAsync_CancelledBeforeStart_Throws_WithoutLoadingAModel()
    {
        using var runtime = new LocalSpeechRuntime();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runtime.TranscribeAsync(SpeechModelKind.TinyEnglish, new float[1600], cts.Token));
        Assert.False(runtime.IsModelLoaded(SpeechModelKind.TinyEnglish));
        Assert.False(Directory.Exists(SpeechNativeLibraries.RuntimeDirectory), "no native extraction when cancelled before start");
    }

    [Fact]
    public async Task FirstModelLoad_RemovesLegacyExtractedModelCopies_AndNeverRecreatesThem()
    {
        var legacyDir = AppPaths.SpeechModelsDirectory;
        Directory.CreateDirectory(legacyDir);
        var staleTiny = Path.Combine(legacyDir, SpeechModels.TinyEnglish.FileName);
        var staleStaging = Path.Combine(legacyDir, SpeechModels.BaseEnglish.FileName + ".old.tmp");
        var unrelated = Path.Combine(legacyDir, "keep.txt");
        File.WriteAllBytes(staleTiny, new byte[123]);
        File.WriteAllBytes(staleStaging, new byte[7]);
        File.WriteAllText(unrelated, "user file");

        using var runtime = new LocalSpeechRuntime();
        var prepared = SpeechAudioMath.PrepareForWhisper(LoadWavMono16k(OpenNotepadFixture));
        var text = await runtime.TranscribeAsync(SpeechModelKind.TinyEnglish, prepared);

        Assert.Contains("notepad", text, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(staleTiny));
        Assert.False(File.Exists(staleStaging));
        Assert.True(File.Exists(unrelated), "only legacy model files are removed; unrelated files keep the folder");
        Assert.False(File.Exists(Path.Combine(legacyDir, SpeechModels.BaseEnglish.FileName)));
        var log = File.ReadAllText(AppPaths.ActivityLogPath);
        Assert.Contains("SPEECH_MODEL_LEGACY_CLEANED: files=2; bytes=130", log);
        Assert.DoesNotContain("notepad", log, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("keep.txt", log, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NormalizeTranscript_CollapsesWhitespaceAndTrims_WithoutChangingWords()
    {
        Assert.Equal(string.Empty, LocalSpeechRuntime.NormalizeTranscript(null));
        Assert.Equal(string.Empty, LocalSpeechRuntime.NormalizeTranscript("  \r\n\t "));
        Assert.Equal("Open Notepad.", LocalSpeechRuntime.NormalizeTranscript("  Open   Notepad.\n"));
        Assert.Equal("Hey, computer! Open notepad.", LocalSpeechRuntime.NormalizeTranscript("Hey,\tcomputer!  Open\r\nnotepad."));
    }

    // ---------------------------------------------------------------- fixture helpers

    private static float[] LoadWavMono16k(string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Speech", "Fixtures", fileName);
        Assert.True(File.Exists(path), "Missing WAV fixture: " + path);
        var bytes = File.ReadAllBytes(path);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.Equal("WAVE", Encoding.ASCII.GetString(bytes, 8, 4));

        int channels = -1, rate = -1, bits = -1, dataOffset = -1, dataLength = 0;
        var offset = 12;
        while (offset + 8 <= bytes.Length)
        {
            var id = Encoding.ASCII.GetString(bytes, offset, 4);
            var size = BitConverter.ToInt32(bytes, offset + 4);
            if (id == "fmt ")
            {
                channels = BitConverter.ToInt16(bytes, offset + 10);
                rate = BitConverter.ToInt32(bytes, offset + 12);
                bits = BitConverter.ToInt16(bytes, offset + 22);
            }
            else if (id == "data")
            {
                dataOffset = offset + 8;
                dataLength = Math.Min(size, bytes.Length - dataOffset);
                break;
            }
            offset += 8 + size + (size & 1);
        }
        Assert.Equal(1, channels);
        Assert.Equal(16_000, rate);
        Assert.Equal(16, bits);
        Assert.True(dataOffset > 0 && dataLength > 0);
        return SpeechAudioMath.Pcm16ToFloat(bytes.AsSpan(dataOffset, dataLength));
    }

    private sealed class DataRoot : IDisposable
    {
        private readonly string? _previous;

        public DataRoot()
        {
            Root = Path.Combine(Path.GetTempPath(), "hexvoice-whisper-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
            _previous = Environment.GetEnvironmentVariable("HEXVOICE_DATA_ROOT");
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", Root);
        }

        public string Root { get; }

        public void Dispose()
        {
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", _previous);
            try { Directory.Delete(Root, recursive: true); } catch { }
        }
    }
}
