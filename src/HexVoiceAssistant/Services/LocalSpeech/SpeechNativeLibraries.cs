using System.Diagnostics;
using System.Security.Cryptography;
using Whisper.net.LibraryLoader;

namespace HexVoiceAssistant;

/// <summary>One Whisper.net native library embedded in the app (win-x64, Whisper.net.Runtime 1.9.6, MIT).</summary>
public sealed record SpeechNativeLibraryFile(string FileName, long SizeBytes, string Sha256, string ResourceName);

/// <summary>
/// The four win-x64 whisper.cpp native libraries bundled with Whisper.net.Runtime 1.9.6. They are embedded in the
/// application and extracted on first use to <see cref="AppPaths.SpeechNativeDirectory"/> under
/// runtimes\win-x64 (~2.1 MiB) so Whisper.net can load them through RuntimeOptions.LibraryPath. Earlier releases
/// let the single-file host extract every bundled native library (all win-arm64/x64/x86 copies, ~5.9 MiB) to
/// %TEMP%\.net on demand instead. Only metadata is logged, never file contents.
/// </summary>
public static class SpeechNativeLibraries
{
    public static IReadOnlyList<SpeechNativeLibraryFile> Files { get; } = new[]
    {
        new SpeechNativeLibraryFile("whisper.dll", 488_448, "0058BC8ADAEDFE007AB91BC9900AB62630B5C3B6ED278331EE80E02396A2B388", "HexVoiceAssistant.Speech.Native.whisper.dll"),
        new SpeechNativeLibraryFile("ggml-whisper.dll", 60_928, "036C54A30F328AE56E8101D407E505616E4F4EDEB27B908601BD04F8A28D6A99", "HexVoiceAssistant.Speech.Native.ggml-whisper.dll"),
        new SpeechNativeLibraryFile("ggml-base-whisper.dll", 697_344, "B98E1F869D020146A5135265133E82CFCF12C651E414349A72B95496CB3A1E78", "HexVoiceAssistant.Speech.Native.ggml-base-whisper.dll"),
        new SpeechNativeLibraryFile("ggml-cpu-whisper.dll", 978_944, "ED7D9DB2D2759BAF364E7727D29B0900786665F7EB2F290DFB4BC85FA2944616", "HexVoiceAssistant.Speech.Native.ggml-cpu-whisper.dll"),
    };

    private static readonly object Gate = new();

    /// <summary>Stable app-data folder the four native libraries are extracted to (under <see cref="AppPaths.DataRoot"/>).</summary>
    public static string Directory => AppPaths.SpeechNativeDirectory;

    /// <summary>Exact folder Whisper.net's loader looks for: &lt;data root&gt;\speech-native\runtimes\win-x64.</summary>
    public static string RuntimeDirectory => Path.Combine(Directory, "runtimes", "win-x64");

    public static long TotalBytes => Files.Sum(file => file.SizeBytes);

    /// <summary>
    /// Ensures the four embedded win-x64 native libraries exist under <see cref="RuntimeDirectory"/> with the
    /// expected size and SHA-256, extracting only the missing or mismatched files. Safe to call from any thread;
    /// blocking file I/O. Returns the number of files extracted. Metadata-only log (SPEECH_NATIVE_READY).
    /// </summary>
    public static int EnsureExtracted() => EnsureExtracted(Directory, Files, OpenEmbeddedResource, AppLog.Info);

    /// <summary>
    /// Points Whisper.net at the extracted native directory. Whisper.net 1.9.6 treats RuntimeOptions.LibraryPath
    /// as a file path, takes its directory and then looks for runtimes\win-x64 beneath it, so the trailing
    /// directory separator is deliberate. Must run before the first WhisperFactory is created in the process.
    /// </summary>
    public static void ApplyWhisperLibraryPath() => RuntimeOptions.LibraryPath = Directory + Path.DirectorySeparatorChar;

    /// <summary>
    /// Testable extraction core. Validates an existing file by exact size and SHA-256; otherwise copies the
    /// resource to a temporary file, verifies it, and atomically replaces the target. A process-wide lock stops
    /// two local sessions extracting at once; a racing process is handled by the atomic overwrite.
    /// </summary>
    internal static int EnsureExtracted(string directory, IReadOnlyList<SpeechNativeLibraryFile> files, Func<SpeechNativeLibraryFile, Stream> openResource, Action<string>? log = null)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(openResource);
        if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("A native library directory is required.", nameof(directory));

        var runtimeDirectory = Path.Combine(directory, "runtimes", "win-x64");
        lock (Gate)
        {
            var started = Stopwatch.StartNew();
            System.IO.Directory.CreateDirectory(runtimeDirectory);
            var extracted = 0;
            var reused = 0;
            long bytes = 0;
            foreach (var file in files)
            {
                bytes += file.SizeBytes;
                var target = Path.Combine(runtimeDirectory, file.FileName);
                if (IsValidExisting(target, file))
                {
                    reused++;
                    continue;
                }

                var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    using (var source = openResource(file))
                    using (var destination = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20))
                    {
                        source.CopyTo(destination, 1 << 20);
                    }
                    var length = new FileInfo(temp).Length;
                    if (length != file.SizeBytes || !HashMatches(temp, file.Sha256))
                        throw new InvalidDataException("The embedded Whisper native library '" + file.FileName + "' is missing or corrupt (expected " + file.SizeBytes + " bytes, SHA-256 " + file.Sha256 + ").");
                    File.Move(temp, target, overwrite: true);
                    extracted++;
                }
                finally
                {
                    try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            }

            log?.Invoke("SPEECH_NATIVE_READY files=" + files.Count + "; bytes=" + bytes + "; extracted=" + extracted + "; reused=" + reused + "; elapsedMs=" + started.ElapsedMilliseconds);
            return extracted;
        }
    }

    private static bool IsValidExisting(string path, SpeechNativeLibraryFile file)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length != file.SizeBytes) return false;
            return HashMatches(path, file.Sha256);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    private static bool HashMatches(string path, string expectedSha256)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
            var hash = Convert.ToHexString(SHA256.HashData(stream));
            return string.Equals(hash, expectedSha256, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static Stream OpenEmbeddedResource(SpeechNativeLibraryFile file)
    {
        var assembly = typeof(SpeechNativeLibraries).Assembly;
        return assembly.GetManifestResourceStream(file.ResourceName)
            ?? throw new InvalidOperationException("The embedded Whisper native library '" + file.FileName + "' is missing from the application build.");
    }
}
