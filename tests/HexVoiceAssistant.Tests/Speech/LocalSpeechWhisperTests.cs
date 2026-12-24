using System.Diagnostics;
using System.Text;
using HexVoiceAssistant;
using Xunit;
using Xunit.Abstractions;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// Real in-process Whisper.net transcription on net8.0-windows using the bundled q5_1 models and short
/// TTS fixture WAVs (Open Notepad / Take a screenshot). This is the only suite that loads the real models;
/// it isolates HEXVOICE_DATA_ROOT so extraction lands in a temp folder that is removed afterwards.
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

        // Nothing is extracted until the first transcription needs a model.
        Assert.False(Directory.Exists(AppPaths.SpeechModelsDirectory), "models must be extracted lazily, not at startup");

        using var runtime = new LocalSpeechRuntime();
        Assert.False(runtime.IsModelLoaded(SpeechModelKind.TinyEnglish));
        Assert.False(runtime.IsModelLoaded(SpeechModelKind.BaseEnglish));

        var tinyWatch = Stopwatch.StartNew();
        var tiny = await runtime.TranscribeAsync(SpeechModelKind.TinyEnglish, prepared);
        tinyWatch.Stop();
        Assert.Contains("notepad", tiny, StringComparison.OrdinalIgnoreCase);
        Assert.True(runtime.IsModelLoaded(SpeechModelKind.TinyEnglish));
        Assert.False(runtime.IsModelLoaded(SpeechModelKind.BaseEnglish));
        Assert.True(File.Exists(SpeechModels.GetModelPath(SpeechModels.TinyEnglish)));
        Assert.False(File.Exists(SpeechModels.GetModelPath(SpeechModels.BaseEnglish)));

        var baseWatch = Stopwatch.StartNew();
        var final = await runtime.TranscribeAsync(SpeechModelKind.BaseEnglish, prepared);
        baseWatch.Stop();
        Assert.Contains("notepad", final, StringComparison.OrdinalIgnoreCase);
        Assert.True(runtime.IsModelLoaded(SpeechModelKind.BaseEnglish));
        Assert.True(File.Exists(SpeechModels.GetModelPath(SpeechModels.BaseEnglish)));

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

        _output.WriteLine("tiny.en  open-notepad   : " + tinyWatch.ElapsedMilliseconds + " ms (cold: extraction + load + inference) -> " + tiny);
        _output.WriteLine("base.en  open-notepad   : " + baseWatch.ElapsedMilliseconds + " ms (cold: extraction + load + inference) -> " + final);
        _output.WriteLine("base.en  take-screenshot: " + screenshotWatch.ElapsedMilliseconds + " ms (warm model) -> " + screenshot);
        _output.WriteLine("tiny.en  open-notepad   : " + warmWatch.ElapsedMilliseconds + " ms (warm model) -> " + warm);

        // Privacy: the activity log records model metadata only, never transcript text.
        var log = File.ReadAllText(AppPaths.ActivityLogPath);
        Assert.Contains("SPEECH_MODEL_READY model=tiny.en", log);
        Assert.Contains("SPEECH_MODEL_READY model=base.en", log);
        Assert.Contains("source=embedded", log);
        Assert.Contains("sha256=" + SpeechModels.TinyEnglishSha256, log);
        Assert.Contains("SPEECH_MODEL_LOADED model=tiny.en", log);
        Assert.Contains("SPEECH_MODEL_LOADED model=base.en", log);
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
    }

    [Fact]
    public async Task TranscribeAsync_CancelledBeforeStart_Throws_WithoutLoadingAModel()
    {
        using var runtime = new LocalSpeechRuntime();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runtime.TranscribeAsync(SpeechModelKind.TinyEnglish, new float[1600], cts.Token));
        Assert.False(runtime.IsModelLoaded(SpeechModelKind.TinyEnglish));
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
