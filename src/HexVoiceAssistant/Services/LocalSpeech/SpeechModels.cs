using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;

namespace HexVoiceAssistant;

/// <summary>The two bundled English Whisper models: tiny for live partials, base for final transcripts.</summary>
public enum SpeechModelKind
{
    TinyEnglish,
    BaseEnglish,
}

/// <summary>One immutable, integrity-checked speech model definition.</summary>
public sealed record SpeechModelDefinition(
    SpeechModelKind Kind,
    string Id,
    string FileName,
    long SizeBytes,
    string Sha256,
    string ResourceName);

/// <summary>
/// The bundled Whisper models (OpenAI Whisper weights, MIT; q5_1 quantisation from ggerganov/whisper.cpp
/// on Hugging Face). They are embedded in the application assembly so a single-file publish needs no
/// download and no Hex install. From 0.57 <see cref="LocalSpeechRuntime"/> streams the embedded resource
/// directly into Whisper.net (<see cref="OpenEmbedded"/>), so no copy is written to
/// <see cref="AppPaths.SpeechModelsDirectory"/>; the legacy extraction helper (<see cref="Ensure"/>) and the
/// cleanup of copies left by 0.56 and earlier are kept for compatibility. Only metadata is logged
/// (never audio or transcript text).
/// </summary>
public static class SpeechModels
{
    public const string TinyEnglishId = "tiny.en";
    public const string BaseEnglishId = "base.en";
    public const long TinyEnglishSizeBytes = 32_166_155;
    public const long BaseEnglishSizeBytes = 59_721_011;
    public const string TinyEnglishSha256 = "C77C5766F1CEF09B6B7D47F21B546CBDDD4157886B3B5D6D4F709E91E66C7C2B";
    public const string BaseEnglishSha256 = "4BAF70DD0D7C4247BA2B81FAFD9C01005AC77C2F9EF064E00DCF195D0E2FDD2F";

    public static SpeechModelDefinition TinyEnglish { get; } = new(
        SpeechModelKind.TinyEnglish,
        TinyEnglishId,
        "ggml-tiny.en-q5_1.bin",
        TinyEnglishSizeBytes,
        TinyEnglishSha256,
        "HexVoiceAssistant.Speech.Models.ggml-tiny.en-q5_1.bin");

    public static SpeechModelDefinition BaseEnglish { get; } = new(
        SpeechModelKind.BaseEnglish,
        BaseEnglishId,
        "ggml-base.en-q5_1.bin",
        BaseEnglishSizeBytes,
        BaseEnglishSha256,
        "HexVoiceAssistant.Speech.Models.ggml-base.en-q5_1.bin");

    public static IReadOnlyList<SpeechModelDefinition> All { get; } = new[] { TinyEnglish, BaseEnglish };

    private static readonly object Gate = new();

    /// <summary>Folder where bundled models are lazily extracted; lives under the app data root.</summary>
    public static string Directory => AppPaths.SpeechModelsDirectory;

    public static SpeechModelDefinition Get(SpeechModelKind kind) => kind switch
    {
        SpeechModelKind.TinyEnglish => TinyEnglish,
        SpeechModelKind.BaseEnglish => BaseEnglish,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>The expected on-disk path of a bundled model (after extraction).</summary>
    public static string GetModelPath(SpeechModelDefinition model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return Path.Combine(Directory, model.FileName);
    }

    public static string GetModelPath(SpeechModelKind kind) => GetModelPath(Get(kind));

    /// <summary>Ensures the model is extracted and verified. Safe to call from any thread; blocking file I/O.</summary>
    public static string Ensure(SpeechModelKind kind) => Ensure(Get(kind));

    /// <summary>Ensures the model is extracted and verified. Safe to call from any thread; blocking file I/O.</summary>
    public static string Ensure(SpeechModelDefinition model) =>
        EnsureExtracted(model, Directory, () => OpenEmbeddedResource(model), AppLog.Info);

    /// <summary>Background-friendly wrapper around <see cref="Ensure(SpeechModelKind)"/>.</summary>
    public static Task<string> EnsureAsync(SpeechModelKind kind, CancellationToken ct = default) =>
        Task.Run(() => Ensure(kind), ct);

    /// <summary>
    /// Opens the embedded model resource for in-memory loading (no disk extraction). The caller owns the stream;
    /// its length is checked against the manifest before it is returned.
    /// </summary>
    public static Stream OpenEmbedded(SpeechModelDefinition model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var stream = OpenEmbeddedResource(model);
        if (stream.Length != model.SizeBytes)
        {
            stream.Dispose();
            throw new InvalidDataException("The bundled speech model '" + model.FileName + "' is missing or corrupt (expected " + model.SizeBytes + " bytes, SHA-256 " + model.Sha256 + ").");
        }
        return stream;
    }

    /// <summary>Opens the embedded model resource for in-memory loading (no disk extraction).</summary>
    public static Stream OpenEmbedded(SpeechModelKind kind) => OpenEmbedded(Get(kind));

    /// <summary>
    /// Verifies the embedded model resource (size and SHA-256) without extracting it to disk; used by the
    /// assistant start preflight. Safe to call from any thread; blocking I/O runs on the thread pool.
    /// </summary>
    public static Task VerifyEmbeddedAsync(SpeechModelKind kind, CancellationToken ct = default) =>
        Task.Run(() => VerifyEmbedded(Get(kind), ct), ct);

    internal static void VerifyEmbedded(SpeechModelDefinition model, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        using var stream = OpenEmbeddedResource(model);
        ct.ThrowIfCancellationRequested();
        if (stream.Length != model.SizeBytes)
            throw new InvalidDataException("The bundled speech model '" + model.FileName + "' is missing or corrupt (expected " + model.SizeBytes + " bytes, SHA-256 " + model.Sha256 + ").");
        var hash = Convert.ToHexString(SHA256.HashData(stream));
        if (!string.Equals(hash, model.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The bundled speech model '" + model.FileName + "' is missing or corrupt (expected " + model.SizeBytes + " bytes, SHA-256 " + model.Sha256 + ").");
    }

    /// <summary>Metadata-only log line for a model served from the embedded resource (no disk copy).</summary>
    internal static string FormatInMemoryReady(SpeechModelDefinition model, long elapsedMs) =>
        "SPEECH_MODEL_READY model=" + model.Id + "; file=" + model.FileName + "; bytes=" + model.SizeBytes +
        "; sha256=" + model.Sha256 + "; source=embedded; extracted=false; mode=memory; elapsedMs=" + elapsedMs;

    /// <summary>
    /// Deletes copies of the bundled models that 0.56 and earlier extracted to
    /// <see cref="AppPaths.SpeechModelsDirectory"/> (plus stale staging files), then removes the folder if empty.
    /// 0.57 loads the embedded models directly, so those files are dead weight. Missing folders are ignored and
    /// locked files are skipped. Only counts are logged (SPEECH_MODEL_LEGACY_CLEANED), never file contents.
    /// </summary>
    public static int CleanupLegacyExtractions() => CleanupLegacyExtractions(Directory, AppLog.Info);

    internal static int CleanupLegacyExtractions(string directory, Action<string>? log = null)
    {
        if (string.IsNullOrWhiteSpace(directory)) return 0;
        var removed = 0;
        long bytes = 0;
        try
        {
            if (!System.IO.Directory.Exists(directory)) return 0;
            foreach (var path in System.IO.Directory.EnumerateFiles(directory))
            {
                if (!IsLegacyExtractionArtifact(System.IO.Path.GetFileName(path))) continue;
                try
                {
                    var length = new FileInfo(path).Length;
                    File.Delete(path);
                    removed++;
                    bytes += length;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // A locked copy is left for the next launch; 0.57 never reads it.
                }
            }
            if (removed > 0)
            {
                try
                {
                    if (!System.IO.Directory.EnumerateFileSystemEntries(directory).Any()) System.IO.Directory.Delete(directory);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                log?.Invoke("SPEECH_MODEL_LEGACY_CLEANED: files=" + removed + "; bytes=" + bytes);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
        }
        return removed;
    }

    private static bool IsLegacyExtractionArtifact(string fileName)
    {
        foreach (var model in All)
        {
            if (string.Equals(fileName, model.FileName, StringComparison.OrdinalIgnoreCase)) return true;
            // Staging files written by EnsureExtracted: <model>.<guid>.tmp
            if (fileName.StartsWith(model.FileName + ".", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>
    /// Testable extraction core. Validates an existing file by exact size and SHA-256; otherwise copies the
    /// resource to a temporary file, verifies it, and atomically replaces the target. A single process-wide
    /// lock prevents two sessions from extracting the same model at once.
    /// </summary>
    internal static string EnsureExtracted(SpeechModelDefinition model, string directory, Func<Stream> openResource, Action<string>? log = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(openResource);
        if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("A model directory is required.", nameof(directory));

        var target = Path.Combine(directory, model.FileName);
        lock (Gate)
        {
            var started = Stopwatch.StartNew();
            if (IsValidExisting(target, model))
            {
                log?.Invoke(FormatReady(model, target, extracted: false, started.ElapsedMilliseconds));
                return target;
            }

            System.IO.Directory.CreateDirectory(directory);
            var temp = Path.Combine(directory, model.FileName + "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var source = openResource())
                using (var destination = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20))
                {
                    source.CopyTo(destination, 1 << 20);
                }
                var length = new FileInfo(temp).Length;
                if (length != model.SizeBytes || !HashMatches(temp, model.Sha256))
                    throw new InvalidDataException("The bundled speech model '" + model.FileName + "' is missing or corrupt (expected " + model.SizeBytes + " bytes, SHA-256 " + model.Sha256 + ").");
                File.Move(temp, target, overwrite: true);
                log?.Invoke(FormatReady(model, target, extracted: true, started.ElapsedMilliseconds));
                return target;
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }

    private static bool IsValidExisting(string path, SpeechModelDefinition model)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length != model.SizeBytes) return false;
            return HashMatches(path, model.Sha256);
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

    private static string FormatReady(SpeechModelDefinition model, string path, bool extracted, long elapsedMs) =>
        "SPEECH_MODEL_READY model=" + model.Id + "; file=" + model.FileName + "; bytes=" + model.SizeBytes +
        "; sha256=" + model.Sha256 + "; source=embedded; extracted=" + (extracted ? "true" : "false") +
        "; elapsedMs=" + elapsedMs + "; path=" + path;

    private static Stream OpenEmbeddedResource(SpeechModelDefinition model)
    {
        var assembly = typeof(SpeechModels).Assembly;
        return assembly.GetManifestResourceStream(model.ResourceName)
            ?? throw new InvalidOperationException("The embedded speech model resource '" + model.ResourceName + "' is missing from the application build.");
    }
}
