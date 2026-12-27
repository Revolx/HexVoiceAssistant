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

    // ---------------------------------------------------------------- in-memory loading and legacy cleanup

    [Fact]
    public void OpenEmbedded_ReturnsTheBundledBytes_WithTheManifestLength()
    {
        using var stream = SpeechModels.OpenEmbedded(SpeechModels.TinyEnglish);
        Assert.NotNull(stream);
        Assert.Equal(SpeechModels.TinyEnglishSizeBytes, stream.Length);
        var hash = Convert.ToHexString(SHA256.HashData(stream));
        Assert.Equal(SpeechModels.TinyEnglishSha256, hash, ignoreCase: true);

        using var byKind = SpeechModels.OpenEmbedded(SpeechModelKind.BaseEnglish);
        Assert.Equal(SpeechModels.BaseEnglishSizeBytes, byKind.Length);
    }

    [Fact]
    public void OpenEmbedded_FailsClearly_WhenTheResourceIsMissing()
    {
        var missing = new SpeechModelDefinition(
            SpeechModelKind.TinyEnglish, "missing", "missing.bin", Synthetic.Length,
            Convert.ToHexString(SHA256.HashData(Synthetic)), "HexVoiceAssistant.Tests.does-not-exist");

        var error = Assert.Throws<InvalidOperationException>(() => SpeechModels.OpenEmbedded(missing));

        Assert.Contains("missing", error.Message);
    }

    [Fact]
    public void VerifyEmbedded_AcceptsTheBundledModels()
    {
        SpeechModels.VerifyEmbedded(SpeechModels.TinyEnglish);
        SpeechModels.VerifyEmbedded(SpeechModels.BaseEnglish);
    }

    [Fact]
    public async Task VerifyEmbeddedAsync_AcceptsTheBundledBaseModel()
    {
        await SpeechModels.VerifyEmbeddedAsync(SpeechModelKind.BaseEnglish);
    }

    [Fact]
    public void VerifyEmbedded_RejectsWrongLengthAndWrongHash()
    {
        var wrongLength = new SpeechModelDefinition(
            SpeechModelKind.TinyEnglish, "test", "test.bin", 1, new string('0', 64), "HexVoiceAssistant.LICENSE");
        var lengthError = Assert.Throws<InvalidDataException>(() => SpeechModels.VerifyEmbedded(wrongLength));
        Assert.Contains("corrupt", lengthError.Message, StringComparison.OrdinalIgnoreCase);

        long resourceLength;
        using (var stream = typeof(SpeechModels).Assembly.GetManifestResourceStream("HexVoiceAssistant.LICENSE")!)
            resourceLength = stream.Length;
        var wrongHash = new SpeechModelDefinition(
            SpeechModelKind.TinyEnglish, "test", "test.bin", resourceLength, new string('0', 64), "HexVoiceAssistant.LICENSE");
        var hashError = Assert.Throws<InvalidDataException>(() => SpeechModels.VerifyEmbedded(wrongHash));
        Assert.Contains("corrupt", hashError.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CleanupLegacyExtractions_RemovesKnownModelsAndStagingFiles_ButKeepsUnrelatedFilesAndFolder()
    {
        using var temp = new TempDir();
        var tinyPath = System.IO.Path.Combine(temp.Path, SpeechModels.TinyEnglish.FileName);
        var basePath = System.IO.Path.Combine(temp.Path, SpeechModels.BaseEnglish.FileName);
        var stagingPath = System.IO.Path.Combine(temp.Path, SpeechModels.TinyEnglish.FileName + ".0123456789abcdef.tmp");
        var unrelatedPath = System.IO.Path.Combine(temp.Path, "keep.txt");
        File.WriteAllBytes(tinyPath, Synthetic);
        File.WriteAllBytes(basePath, Synthetic);
        File.WriteAllBytes(stagingPath, Synthetic);
        File.WriteAllText(unrelatedPath, "keep");
        var log = new List<string>();

        var removed = SpeechModels.CleanupLegacyExtractions(temp.Path, log.Add);

        Assert.Equal(3, removed);
        Assert.False(File.Exists(tinyPath));
        Assert.False(File.Exists(basePath));
        Assert.False(File.Exists(stagingPath));
        Assert.True(File.Exists(unrelatedPath));
        Assert.True(Directory.Exists(temp.Path));
        var line = Assert.Single(log);
        Assert.StartsWith("SPEECH_MODEL_LEGACY_CLEANED: files=3; bytes=", line);
        Assert.DoesNotContain("synthetic model payload", line);

        Assert.Equal(0, SpeechModels.CleanupLegacyExtractions(temp.Path, log.Add));
        Assert.Single(log);
    }

    [Fact]
    public void CleanupLegacyExtractions_RemovesTheFolderWhenItOnlyHeldLegacyModels()
    {
        using var temp = new TempDir();
        var dir = System.IO.Path.Combine(temp.Path, "speech-models");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(System.IO.Path.Combine(dir, SpeechModels.BaseEnglish.FileName), Synthetic);

        Assert.Equal(1, SpeechModels.CleanupLegacyExtractions(dir));

        Assert.False(Directory.Exists(dir));
        Assert.True(Directory.Exists(temp.Path));
    }

    [Fact]
    public void CleanupLegacyExtractions_IsSafeWhenTheFolderIsMissing_OrTheFolderIsNull()
    {
        using var temp = new TempDir();
        var log = new List<string>();

        Assert.Equal(0, SpeechModels.CleanupLegacyExtractions(System.IO.Path.Combine(temp.Path, "speech-models"), log.Add));
        Assert.Equal(0, SpeechModels.CleanupLegacyExtractions(string.Empty, log.Add));
        Assert.Empty(log);
    }

    [Fact]
    public void CleanupLegacyExtractions_SkipsLockedModelFiles()
    {
        using var temp = new TempDir();
        var lockedPath = System.IO.Path.Combine(temp.Path, SpeechModels.TinyEnglish.FileName);
        var basePath = System.IO.Path.Combine(temp.Path, SpeechModels.BaseEnglish.FileName);
        File.WriteAllBytes(lockedPath, Synthetic);
        File.WriteAllBytes(basePath, Synthetic);
        var log = new List<string>();

        using (var hold = new FileStream(lockedPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var removed = SpeechModels.CleanupLegacyExtractions(temp.Path, log.Add);
            Assert.Equal(1, removed);
            Assert.True(File.Exists(lockedPath));
            Assert.False(File.Exists(basePath));
            Assert.StartsWith("SPEECH_MODEL_LEGACY_CLEANED: files=1; bytes=", Assert.Single(log));
            Assert.True(Directory.Exists(temp.Path));
        }

        Assert.Equal(1, SpeechModels.CleanupLegacyExtractions(temp.Path, log.Add));
        Assert.False(Directory.Exists(temp.Path));
    }
}
