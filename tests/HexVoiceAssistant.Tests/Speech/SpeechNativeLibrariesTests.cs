using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using HexVoiceAssistant;
using Whisper.net.LibraryLoader;
using Xunit;

namespace HexVoiceAssistant.Tests;

[Collection(SettingsStoreCollection.Name)]
public class SpeechNativeLibrariesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "hexvoice-native-" + Guid.NewGuid().ToString("N"));

    public SpeechNativeLibrariesTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); } catch { }
    }

    private static byte[] Payload(string name) => Encoding.UTF8.GetBytes("hex synthetic native payload for " + name + " 0123456789");

    private static SpeechNativeLibraryFile Definition(string name, byte[]? payload = null)
    {
        payload ??= Payload(name);
        return new SpeechNativeLibraryFile(name, payload.Length, Convert.ToHexString(SHA256.HashData(payload)), "Test." + name);
    }

    private static Func<SpeechNativeLibraryFile, Stream> Openers(IReadOnlyDictionary<string, byte[]> payloads, int[] opens) => file =>
    {
        Interlocked.Increment(ref opens[0]);
        return new MemoryStream(payloads[file.FileName], writable: false);
    };

    private static string RuntimeDir(string dir) => Path.Combine(dir, "runtimes", "win-x64");

    // ---------------------------------------------------------------- manifest / embedded data

    [Fact]
    public void Manifest_MatchesTheFourEmbeddedWinX64WhisperLibraries()
    {
        Assert.Equal(4, SpeechNativeLibraries.Files.Count);
        Assert.Equal(
            new[] { "whisper.dll", "ggml-whisper.dll", "ggml-base-whisper.dll", "ggml-cpu-whisper.dll" },
            SpeechNativeLibraries.Files.Select(f => f.FileName).ToArray());
        Assert.Equal(2_225_664L, SpeechNativeLibraries.TotalBytes);
        Assert.Equal(488_448L, SpeechNativeLibraries.Files[0].SizeBytes);

        var assembly = typeof(SpeechNativeLibraries).Assembly;
        foreach (var file in SpeechNativeLibraries.Files)
        {
            using var stream = assembly.GetManifestResourceStream(file.ResourceName);
            Assert.NotNull(stream);
            Assert.Equal(file.SizeBytes, stream!.Length);
            Assert.Equal(file.Sha256, Convert.ToHexString(SHA256.HashData(stream)), ignoreCase: true);
        }
    }

    [Fact]
    public void Paths_UseTheSpeechNativeDirectoryUnderAppPaths_WithRuntimesWinX64Layout()
    {
        Assert.Equal(AppPaths.SpeechNativeDirectory, SpeechNativeLibraries.Directory);
        Assert.Equal(Path.Combine(AppPaths.DataRoot, "speech-native"), SpeechNativeLibraries.Directory);
        Assert.Equal(Path.Combine(SpeechNativeLibraries.Directory, "runtimes", "win-x64"), SpeechNativeLibraries.RuntimeDirectory);
        Assert.Equal(Path.Combine(SpeechNativeLibraries.Directory, "runtimes", "win-x64"), RuntimeDir(SpeechNativeLibraries.Directory));
    }

    [Fact]
    public void ApplyWhisperLibraryPath_PointsWhisperNetAtTheSpeechNativeDirectoryThatContainsRuntimesWinX64()
    {
        var previous = RuntimeOptions.LibraryPath;
        try
        {
            SpeechNativeLibraries.ApplyWhisperLibraryPath();

            // Whisper.net 1.9.6 takes Path.GetDirectoryName(LibraryPath) and looks for runtimes\win-x64 beneath it,
            // so the trailing separator makes the extracted folder itself that directory.
            Assert.Equal(SpeechNativeLibraries.Directory + Path.DirectorySeparatorChar, RuntimeOptions.LibraryPath);
            Assert.Equal(SpeechNativeLibraries.Directory, Path.GetDirectoryName(RuntimeOptions.LibraryPath));
            Assert.Equal(SpeechNativeLibraries.RuntimeDirectory, Path.Combine(Path.GetDirectoryName(RuntimeOptions.LibraryPath)!, "runtimes", "win-x64"));
        }
        finally
        {
            RuntimeOptions.LibraryPath = previous;
        }
    }

    // ---------------------------------------------------------------- extraction / reuse

    [Fact]
    public void EnsureExtracted_WritesTheDllsUnderRuntimesWinX64_ThenReusesValidFilesWithoutReopeningResources()
    {
        var files = new[]
        {
            Definition("whisper.dll"), Definition("ggml-whisper.dll"),
            Definition("ggml-base-whisper.dll"), Definition("ggml-cpu-whisper.dll"),
        };
        var payloads = files.ToDictionary(f => f.FileName, f => Payload(f.FileName));
        var opens = new int[1];
        var log = new List<string>();
        var dir = Path.Combine(_root, "speech-native");

        var first = SpeechNativeLibraries.EnsureExtracted(dir, files, Openers(payloads, opens), log.Add);

        Assert.Equal(4, first);
        Assert.Equal(4, opens[0]);
        foreach (var file in files)
        {
            var path = Path.Combine(RuntimeDir(dir), file.FileName);
            Assert.True(File.Exists(path));
            Assert.Equal(payloads[file.FileName], File.ReadAllBytes(path));
        }
        Assert.Equal(
            new[] { "ggml-base-whisper.dll", "ggml-cpu-whisper.dll", "ggml-whisper.dll", "whisper.dll" },
            Directory.GetFiles(RuntimeDir(dir)).Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal).ToArray());
        var ready = Assert.Single(log);
        Assert.StartsWith("SPEECH_NATIVE_READY files=4; bytes=", ready);
        Assert.Contains("extracted=4; reused=0", ready);
        Assert.DoesNotContain("synthetic native payload", ready);

        var second = SpeechNativeLibraries.EnsureExtracted(dir, files, Openers(payloads, opens), log.Add);

        Assert.Equal(0, second);
        Assert.Equal(4, opens[0]); // valid files are hashed and reused; resources are not opened or rewritten
        Assert.Equal(2, log.Count);
        Assert.Contains("extracted=0; reused=4", log[1]);
    }

    [Fact]
    public void EnsureExtracted_ReplacesASameLengthWrongHashFile_WithoutReopeningTheValidOne()
    {
        var files = new[] { Definition("whisper.dll"), Definition("ggml-cpu-whisper.dll") };
        var payloads = files.ToDictionary(f => f.FileName, f => Payload(f.FileName));
        var dir = Path.Combine(_root, "speech-native");
        Directory.CreateDirectory(RuntimeDir(dir));
        var corrupt = (byte[])payloads["whisper.dll"].Clone();
        corrupt[0] ^= 0xFF; // same length, wrong content
        File.WriteAllBytes(Path.Combine(RuntimeDir(dir), "whisper.dll"), corrupt);
        File.WriteAllBytes(Path.Combine(RuntimeDir(dir), "ggml-cpu-whisper.dll"), payloads["ggml-cpu-whisper.dll"]);
        var opens = new int[1];
        var log = new List<string>();

        var extracted = SpeechNativeLibraries.EnsureExtracted(dir, files, Openers(payloads, opens), log.Add);

        Assert.Equal(1, extracted);
        Assert.Equal(1, opens[0]);
        Assert.Equal(payloads["whisper.dll"], File.ReadAllBytes(Path.Combine(RuntimeDir(dir), "whisper.dll")));
        Assert.Contains("extracted=1; reused=1", Assert.Single(log));
    }

    [Fact]
    public void EnsureExtracted_RejectsACorruptEmbeddedResource_AndLeavesNoTargetOrStagingFile()
    {
        var expected = Payload("whisper.dll");
        var file = new SpeechNativeLibraryFile("whisper.dll", expected.Length, Convert.ToHexString(SHA256.HashData(expected)), "Test.whisper.dll");
        var corrupt = new byte[expected.Length];
        var log = new List<string>();

        var error = Assert.Throws<InvalidDataException>(() =>
            SpeechNativeLibraries.EnsureExtracted(_root, new[] { file }, _ => new MemoryStream(corrupt, writable: false), log.Add));

        Assert.Contains("corrupt", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(log);
        Assert.Empty(Directory.GetFiles(RuntimeDir(_root)));
    }

    [Fact]
    public void EnsureExtracted_FailsClearly_WhenTheResourceStreamIsMissing()
    {
        var file = Definition("whisper.dll");
        Func<SpeechNativeLibraryFile, Stream> open = _ => throw new InvalidOperationException("missing resource");

        var error = Assert.Throws<InvalidOperationException>(() => SpeechNativeLibraries.EnsureExtracted(_root, new[] { file }, open));

        Assert.Contains("missing resource", error.Message);
        Assert.Empty(Directory.GetFiles(RuntimeDir(_root)));
    }

    [Fact]
    public async Task EnsureExtracted_ConcurrentCalls_ExtractOnlyOnce()
    {
        var files = new[] { Definition("whisper.dll"), Definition("ggml-whisper.dll") };
        var payloads = files.ToDictionary(f => f.FileName, f => Payload(f.FileName));
        var opens = new int[1];
        var entries = new ConcurrentBag<string>();
        var start = new ManualResetEventSlim(false);

        var tasks = Enumerable.Range(0, 6).Select(_ => Task.Run(() =>
        {
            start.Wait();
            return SpeechNativeLibraries.EnsureExtracted(_root, files, Openers(payloads, opens), entries.Add);
        })).ToArray();
        start.Set();
        var results = await Task.WhenAll(tasks);

        Assert.Equal(2, opens[0]);
        Assert.Equal(6, entries.Count);
        Assert.Equal(1, entries.Count(entry => entry.Contains("extracted=2")));
        Assert.Equal(5, entries.Count(entry => entry.Contains("extracted=0; reused=2")));
        Assert.Contains(2, results);
        Assert.All(files, file => Assert.Equal(payloads[file.FileName], File.ReadAllBytes(Path.Combine(RuntimeDir(_root), file.FileName))));
    }
}
