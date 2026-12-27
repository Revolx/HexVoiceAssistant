using System.Diagnostics;
using System.Text;
using Whisper.net;

namespace HexVoiceAssistant;

/// <summary>
/// Owns the Whisper.net CPU processors for the bundled models and serialises inference. Models are loaded
/// lazily on first use (streamed from the embedded resources off the UI thread, with no model copy written to
/// disk); one shared runtime can be reused by push-to-talk and hands-free so the base model is not reloaded on
/// every press. Only the tiny and base English models are supported; audio is 16 kHz mono float samples
/// supplied in memory.
/// </summary>
public sealed class LocalSpeechRuntime : IDisposable
{
    private sealed class LoadedModel
    {
        public required WhisperFactory Factory { get; init; }
        public required WhisperProcessor Processor { get; init; }
    }

    private readonly SemaphoreSlim _inferenceGate = new(1, 1);
    private readonly Dictionary<SpeechModelKind, LoadedModel> _models = new();
    private readonly object _gate = new();
    private readonly int _threads;
    private bool _disposed;

    public LocalSpeechRuntime(LocalSpeechOptions? options = null)
    {
        Options = options ?? LocalSpeechOptions.Default;
        _threads = Options.Threads > 0 ? Math.Clamp(Options.Threads, 1, 16) : Math.Clamp(Environment.ProcessorCount / 2, 2, 8);
    }

    public LocalSpeechOptions Options { get; }

    /// <summary>The thread count Whisper will use for inference (metadata for diagnostics).</summary>
    public int Threads => _threads;

    public bool IsModelLoaded(SpeechModelKind model)
    {
        lock (_gate) return _models.ContainsKey(model);
    }

    /// <summary>
    /// Transcribes 16 kHz mono float samples with the selected bundled model. All Whisper runs on this runtime
    /// (partials and finals) are serialised so two native transcriptions never overlap. Returns trimmed text
    /// (empty string when the model produced nothing). Cancellation is observed while waiting and during inference.
    /// </summary>
    public async Task<string> TranscribeAsync(SpeechModelKind model, ReadOnlyMemory<float> samples, CancellationToken ct = default)
    {
        if (samples.Length == 0) return string.Empty;
        ct.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _inferenceGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var loaded = await GetOrLoadModelAsync(model, ct).ConfigureAwait(false);
            var text = new StringBuilder();
            await foreach (var segment in loaded.Processor.ProcessAsync(samples, ct).ConfigureAwait(false))
            {
                text.Append(segment.Text);
            }
            return NormalizeTranscript(text.ToString());
        }
        finally
        {
            _inferenceGate.Release();
        }
    }

    /// <summary>
    /// Loads <paramref name="model"/> without transcribing, so the first real partial/final does not pay the
    /// native-library extraction + embedded-model load cost. Safe to call repeatedly (already-loaded models return at once);
    /// serialized with transcription through the same inference gate. Metadata only in the activity log.
    /// </summary>
    public async Task WarmAsync(SpeechModelKind model, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _inferenceGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            await GetOrLoadModelAsync(model, ct).ConfigureAwait(false);
        }
        finally
        {
            _inferenceGate.Release();
        }
    }

    /// <summary>Collapses whitespace/newlines from Whisper segments to single spaces and trims the result.</summary>
    public static string NormalizeTranscript(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var builder = new StringBuilder(text.Length);
        var pendingSpace = false;
        foreach (var ch in text.Trim())
        {
            if (char.IsWhiteSpace(ch))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }
            if (pendingSpace)
            {
                builder.Append(" ");
                pendingSpace = false;
            }
            builder.Append(ch);
        }
        return builder.ToString();
    }

    private async Task<LoadedModel> GetOrLoadModelAsync(SpeechModelKind model, CancellationToken ct)
    {
        lock (_gate)
        {
            if (_models.TryGetValue(model, out var existing)) return existing;
        }

        // First-use native-library extraction, legacy model cleanup and the embedded WhisperFactory load are
        // blocking file/CPU work; keep them off the caller's thread (typically a UI/runner loop). The inference
        // gate is already held so only one load can run.
        var loaded = await Task.Run(() => LoadModel(model), ct).ConfigureAwait(false);
        lock (_gate)
        {
            if (_disposed)
            {
                DisposeModel(loaded);
                throw new ObjectDisposedException(nameof(LocalSpeechRuntime));
            }
            if (_models.TryGetValue(model, out var raced))
            {
                DisposeModel(loaded);
                return raced;
            }
            _models[model] = loaded;
            return loaded;
        }
    }

    private LoadedModel LoadModel(SpeechModelKind model)
    {
        var definition = SpeechModels.Get(model);
        var started = Stopwatch.StartNew();

        // 0.57: the win-x64 Whisper native libraries are embedded in the app and extracted (~2.1 MiB) to appdata,
        // and the model is streamed straight from the embedded resource into Whisper.net, so no speech-models
        // copy and no %TEMP%\.net runtime extraction is needed. Legacy extracted model copies are removed here.
        SpeechModels.CleanupLegacyExtractions();
        SpeechNativeLibraries.EnsureExtracted();
        SpeechNativeLibraries.ApplyWhisperLibraryPath();

        // The factory takes ownership of the manifest resource stream (leaveOpen: false) and disposes it when the
        // factory is disposed. The model is loaded eagerly here; nothing is written to disk.
        var stream = SpeechModels.OpenEmbedded(definition);
        WhisperFactory factory;
        try
        {
            factory = WhisperFactory.FromStream(stream, leaveOpen: false);
        }
        catch
        {
            try { stream.Dispose(); } catch { }
            throw;
        }
        try
        {
            var processor = factory.CreateBuilder()
                .WithLanguage("en")
                .WithThreads(_threads)
                .WithNoContext()
                .Build();
            AppLog.Info(SpeechModels.FormatInMemoryReady(definition, started.ElapsedMilliseconds));
            AppLog.Info("SPEECH_MODEL_LOADED model=" + definition.Id + "; threads=" + _threads +
                "; source=embedded; mode=memory; loadMs=" + started.ElapsedMilliseconds);
            return new LoadedModel { Factory = factory, Processor = processor };
        }
        catch
        {
            try { factory.Dispose(); } catch { }
            throw;
        }
    }

    public void Dispose()
    {
        LoadedModel[] loaded;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            loaded = _models.Values.ToArray();
            _models.Clear();
        }
        foreach (var model in loaded) DisposeModel(model);
        _inferenceGate.Dispose();
    }

    private static void DisposeModel(LoadedModel model)
    {
        try { model.Processor.Dispose(); } catch { }
        try { model.Factory.Dispose(); } catch { }
    }
}
