using System.Security.Cryptography;
using System.Text;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SpeechModelsTests
{
    private static readonly byte[] Synthetic = Encoding.UTF8.GetBytes("hex-voice-assistant synthetic model payload 0123456789");

    private static SpeechModelDefinition SyntheticDefinition(string fileName = "synthetic.bin") => new(
        SpeechModelKind.TinyEnglish,
        "test-model",
        fileName,
        Synthetic.Length,
        Convert.ToHexString(SHA256.HashData(Synthetic)),
        "HexVoiceAssistant.Tests.synthetic");

    private sealed class TempDir : IDisposable
    {
        public TempDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hexvoice-model-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try { Directory.Delete(Path, recursive: true); } catch { }
        }
    }

    private static Func<Stream> CountingResource(int[] counter) => () =>
    {
        Interlocked.Increment(ref counter[0]);
        return new MemoryStream(Synthetic, writable: false);
    };

    // ---------------------------------------------------------------- manifest / embedded data

    [Fact]
    public void Manifest_MatchesTheBundledModelFiles()
    {
        Assert.Equal(32_166_155L, SpeechModels.TinyEnglishSizeBytes);
        Assert.Equal(59_721_011L, SpeechModels.BaseEnglishSizeBytes);
        Assert.Equal(64, SpeechModels.TinyEnglishSha256.Length);
        Assert.Equal(64, SpeechModels.BaseEnglishSha256.Length);
        Assert.NotEqual(SpeechModels.TinyEnglishSha256, SpeechModels.BaseEnglishSha256);

        Assert.Equal("tiny.en", SpeechModels.TinyEnglish.Id);
        Assert.Equal("base.en", SpeechModels.BaseEnglish.Id);
        Assert.Equal("ggml-tiny.en-q5_1.bin", SpeechModels.TinyEnglish.FileName);
        Assert.Equal("ggml-base.en-q5_1.bin", SpeechModels.BaseEnglish.FileName);
        Assert.Equal("HexVoiceAssistant.Speech.Models.ggml-tiny.en-q5_1.bin", SpeechModels.TinyEnglish.ResourceName);
        Assert.Equal("HexVoiceAssistant.Speech.Models.ggml-base.en-q5_1.bin", SpeechModels.BaseEnglish.ResourceName);
        Assert.Equal(2, SpeechModels.All.Count);
        Assert.Same(SpeechModels.BaseEnglish, SpeechModels.Get(SpeechModelKind.BaseEnglish));
        Assert.Same(SpeechModels.TinyEnglish, SpeechModels.Get(SpeechModelKind.TinyEnglish));
    }

    [Fact]
    public void EmbeddedResources_HaveTheManifestSizesAndSha256()
    {
        var assembly = typeof(SpeechModels).Assembly;
        foreach (var definition in SpeechModels.All)
        {
            using var stream = assembly.GetManifestResourceStream(definition.ResourceName);
            Assert.NotNull(stream);
            Assert.Equal(definition.SizeBytes, stream!.Length);
            var hash = Convert.ToHexString(SHA256.HashData(stream));
            Assert.Equal(definition.Sha256, hash, ignoreCase: true);
        }
    }

    [Fact]
    public void GetModelPath_UsesTheSpeechModelsDirectoryUnderAppPaths()
    {
        Assert.Equal(System.IO.Path.Combine(AppPaths.DataRoot, "speech-models"), AppPaths.SpeechModelsDirectory);
        Assert.Equal(System.IO.Path.Combine(AppPaths.SpeechModelsDirectory, "ggml-tiny.en-q5_1.bin"), SpeechModels.GetModelPath(SpeechModels.TinyEnglish));
        Assert.Equal(System.IO.Path.Combine(AppPaths.SpeechModelsDirectory, "ggml-base.en-q5_1.bin"), SpeechModels.GetModelPath(SpeechModelKind.BaseEnglish));
        Assert.Equal(AppPaths.SpeechModelsDirectory, SpeechModels.Directory);
    }

    // ---------------------------------------------------------------- extraction decision / caching

    [Fact]
    public void EnsureExtracted_ExtractsOnce_LogsMetadataOnly_ThenReusesTheVerifiedFile()
    {
        using var temp = new TempDir();
        var dir = System.IO.Path.Combine(temp.Path, "nested", "speech-models");
        var openCount = new int[1];
        var log = new List<string>();
        var definition = SyntheticDefinition();

        var first = SpeechModels.EnsureExtracted(definition, dir, CountingResource(openCount), log.Add);

        Assert.Equal(System.IO.Path.Combine(dir, "synthetic.bin"), first);
        Assert.Equal(Synthetic, File.ReadAllBytes(first));
        Assert.Equal(1, openCount[0]);
        var ready = Assert.Single(log);
        Assert.StartsWith("SPEECH_MODEL_READY ", ready);
        Assert.Contains("model=test-model", ready);
        Assert.Contains("bytes=" + Synthetic.Length, ready);
        Assert.Contains("sha256=" + definition.Sha256, ready);
        Assert.Contains("source=embedded", ready);
        Assert.Contains("extracted=true", ready);
        Assert.DoesNotContain("synthetic model payload", ready);

        var second = SpeechModels.EnsureExtracted(definition, dir, CountingResource(openCount), log.Add);

        Assert.Equal(first, second);
        Assert.Equal(1, openCount[0]);
        Assert.Equal(2, log.Count);
        Assert.Contains("extracted=false", log[1]);
        Assert.DoesNotContain("synthetic model payload", log[1]);
        // No staging files are left behind.
        Assert.Equal(new[] { "synthetic.bin" }, Directory.GetFiles(dir).Select(System.IO.Path.GetFileName).ToArray());
    }

    [Fact]
    public void EnsureExtracted_ReusesAValidExistingFile_WithoutOpeningTheResource()
    {
        using var temp = new TempDir();
        var definition = SyntheticDefinition();
        var target = System.IO.Path.Combine(temp.Path, definition.FileName);
        File.WriteAllBytes(target, Synthetic);
        var log = new List<string>();
        Func<Stream> open = () => throw new InvalidOperationException("resource should not be opened when the extracted model is valid");

        var path = SpeechModels.EnsureExtracted(definition, temp.Path, open, log.Add);

        Assert.Equal(target, path);
        Assert.Contains("extracted=false", Assert.Single(log));
        Assert.Equal(Synthetic, File.ReadAllBytes(target));
    }

    [Fact]
    public void EnsureExtracted_ReplacesASameLengthFileWithTheWrongHash()
    {
        using var temp = new TempDir();
        var definition = SyntheticDefinition();
        var target = System.IO.Path.Combine(temp.Path, definition.FileName);
        var corrupt = (byte[])Synthetic.Clone();
        corrupt[0] ^= 0xFF; // same length, wrong content
        File.WriteAllBytes(target, corrupt);
        var openCount = new int[1];
        var log = new List<string>();

        var path = SpeechModels.EnsureExtracted(definition, temp.Path, CountingResource(openCount), log.Add);

        Assert.Equal(target, path);
        Assert.Equal(1, openCount[0]);
        Assert.Equal(Synthetic, File.ReadAllBytes(target));
        Assert.Contains("extracted=true", Assert.Single(log));
    }

    [Fact]
    public void EnsureExtracted_RejectsACorruptResource_AndLeavesNoTargetOrStagingFile()
    {
        using var temp = new TempDir();
        var definition = SyntheticDefinition();
        var corrupt = new byte[Synthetic.Length];
        Func<Stream> open = () => new MemoryStream(corrupt, writable: false);
        var log = new List<string>();

        var error = Assert.Throws<InvalidDataException>(() => SpeechModels.EnsureExtracted(definition, temp.Path, open, log.Add));

        Assert.Contains("corrupt", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(log);
        Assert.Empty(Directory.GetFiles(temp.Path));
    }

    [Fact]
    public void EnsureExtracted_FailsClearly_WhenTheResourceStreamIsMissing()
    {
        using var temp = new TempDir();
        var definition = SyntheticDefinition();
        Func<Stream> open = () => throw new InvalidOperationException("missing resource");

        var error = Assert.Throws<InvalidOperationException>(() => SpeechModels.EnsureExtracted(definition, temp.Path, open));

        Assert.Contains("missing resource", error.Message);
        Assert.Empty(Directory.GetFiles(temp.Path));
    }

    [Fact]
    public async Task EnsureExtracted_ConcurrentCalls_ExtractOnlyOnce()
    {
        using var temp = new TempDir();
        var definition = SyntheticDefinition();
        var openCount = new int[1];
        var entries = new System.Collections.Concurrent.ConcurrentBag<string>();
        var start = new ManualResetEventSlim(false);

        var tasks = Enumerable.Range(0, 6).Select(_ => Task.Run(() =>
        {
            start.Wait();
            return SpeechModels.EnsureExtracted(definition, temp.Path, CountingResource(openCount), entries.Add);
        })).ToArray();
        start.Set();
        var paths = await Task.WhenAll(tasks);

        Assert.Equal(1, openCount[0]);
        Assert.All(paths, path => Assert.Equal(paths[0], path));
        Assert.Equal(Synthetic, File.ReadAllBytes(paths[0]));
        Assert.Equal(6, entries.Count);
        Assert.Equal(1, entries.Count(entry => entry.Contains("extracted=true")));
        Assert.Equal(5, entries.Count(entry => entry.Contains("extracted=false")));
    }
}
