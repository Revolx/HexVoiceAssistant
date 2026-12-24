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
/// download and no Hex install; on first use each is extracted once to <see cref="AppPaths.SpeechModelsDirectory"/>
/// and verified by size and SHA-256. Only metadata is logged (never audio or transcript text).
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
