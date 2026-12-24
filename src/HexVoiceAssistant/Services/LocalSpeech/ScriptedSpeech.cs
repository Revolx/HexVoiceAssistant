using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Threading.Channels;

namespace HexVoiceAssistant;

/// <summary>One timed event in a scripted hands-free session (test-only).</summary>
public sealed record LocalSpeechScriptStep(
    long AtMs,
    double RmsDb,
    double PeakDb,
    string Stable,
    string Tentative,
    bool HasPartial);

/// <summary>One scripted hands-free session: timed levels/partial snapshots and the final transcript.</summary>
public sealed record LocalSpeechScriptSession(
    string FinalText,
    IReadOnlyList<LocalSpeechScriptStep> Steps,
    int FinalDelayMilliseconds = 0);

/// <summary>
/// Test-only hands-free speech script used by <see cref="LocalDictationClient"/> when
/// <c>HEXVOICE_E2E_LOCAL_SPEECH_HANDSFREE_SCRIPT</c> is set (path to a JSON file, or inline JSON).
/// It drives the real <see cref="HandsFreePolicy"/> deterministically without a microphone: synthetic
/// RMS/peak levels (dBFS) at ~20 Hz plus timed partial snapshots and a final transcript.
/// <para>
/// JSON shape: <c>{ "final": "hey computer open notepad", "steps": [ { "atMs": 0, "rmsDb": -90,
/// "peakDb": -90 }, { "atMs": 300, "rmsDb": -30, "peakDb": -15, "partial": "hey computer" } ] }</c>.
/// A top-level <c>sessions</c> array (or a bare array) runs one scripted session per hands-free session;
/// sessions beyond the script stay silent. Without <c>sessions</c>, only the first session is scripted.
/// <c>atMs</c> is elapsed milliseconds since the session started; omitted levels inherit the previous step.
/// <c>partial</c> is shorthand for stable="" and tentative=that text; <c>stable</c>/<c>tentative</c> may be
/// given separately. <c>final</c> is returned by FinishAsync; optional <c>finalDelayMs</c> delays it.
/// </para>
/// </summary>
public sealed class LocalSpeechScript
{
    public LocalSpeechScript(IReadOnlyList<LocalSpeechScriptSession> sessions)
    {
        Sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
    }

    public IReadOnlyList<LocalSpeechScriptSession> Sessions { get; }

    /// <summary>Loads a script from inline JSON (starts with { or [) or from a JSON file path.</summary>
    public static LocalSpeechScript Load(string value)
    {
        var text = value?.Trim() ?? string.Empty;
        if (text.Length == 0) throw new FormatException("The hands-free speech script is empty.");
        if (text.StartsWith("{", StringComparison.Ordinal) || text.StartsWith("[", StringComparison.Ordinal))
            return Parse(text);
        if (!File.Exists(text)) throw new FileNotFoundException("The hands-free speech script file was not found: " + text, text);
        return Parse(File.ReadAllText(text));
    }

    /// <summary>Parses script JSON. Throws <see cref="FormatException"/> with a readable reason on bad input.</summary>
    public static LocalSpeechScript Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) throw new FormatException("The hands-free speech script is empty.");
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        }
        catch (JsonException ex)
        {
            throw new FormatException("The hands-free speech script is not valid JSON: " + ex.Message, ex);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Array)
            {
                var sessions = new List<LocalSpeechScriptSession>();
                foreach (var element in root.EnumerateArray()) sessions.Add(ParseSession(element));
                return new LocalSpeechScript(sessions);
            }
            if (root.ValueKind != JsonValueKind.Object)
                throw new FormatException("The hands-free speech script must be a JSON object or array.");
            if (root.TryGetProperty("sessions", out var sessionsElement) && sessionsElement.ValueKind != JsonValueKind.Null)
            {
                if (sessionsElement.ValueKind != JsonValueKind.Array)
                    throw new FormatException("'sessions' must be an array of session objects.");
                var sessions = new List<LocalSpeechScriptSession>();
                foreach (var element in sessionsElement.EnumerateArray()) sessions.Add(ParseSession(element));
                return new LocalSpeechScript(sessions);
            }
            return new LocalSpeechScript(new[] { ParseSession(root) });
        }
    }

    private static LocalSpeechScriptSession ParseSession(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new FormatException("Each hands-free speech script session must be a JSON object.");

        var steps = new List<LocalSpeechScriptStep>();
        var rms = SpeechAudioMath.SilenceFloorDb;
        var peak = SpeechAudioMath.SilenceFloorDb;
        long previousAt = 0;
        if (element.TryGetProperty("steps", out var stepsElement) && stepsElement.ValueKind != JsonValueKind.Null)
        {
            if (stepsElement.ValueKind != JsonValueKind.Array)
                throw new FormatException("'steps' must be an array of timed step objects.");
            foreach (var stepElement in stepsElement.EnumerateArray())
            {
                if (stepElement.ValueKind != JsonValueKind.Object)
                    throw new FormatException("Each hands-free speech script step must be a JSON object.");
                var atMs = previousAt;
                if (stepElement.TryGetProperty("atMs", out var atElement))
                {
                    if (atElement.ValueKind != JsonValueKind.Number || !atElement.TryGetInt64(out atMs) || atMs < 0 || atMs > 3_600_000)
                        throw new FormatException("'atMs' must be a non-negative integer number of milliseconds (max 3600000).");
                }
                previousAt = atMs;
                rms = ReadLevel(stepElement, "rmsDb", rms);
                peak = ReadLevel(stepElement, "peakDb", peak);

                var hasPartial = false;
                var stable = string.Empty;
                var tentative = string.Empty;
                if (stepElement.TryGetProperty("partial", out var partialElement) && partialElement.ValueKind != JsonValueKind.Null)
                {
                    if (partialElement.ValueKind != JsonValueKind.String) throw new FormatException("'partial' must be a string.");
                    hasPartial = true;
                    tentative = partialElement.GetString() ?? string.Empty;
                    if (stepElement.TryGetProperty("stable", out var stableElement) && stableElement.ValueKind == JsonValueKind.String)
                        stable = stableElement.GetString() ?? string.Empty;
                }
                else
                {
                    if (stepElement.TryGetProperty("stable", out var stableElement) && stableElement.ValueKind == JsonValueKind.String)
                    {
                        stable = stableElement.GetString() ?? string.Empty;
                        hasPartial = true;
                    }
                    if (stepElement.TryGetProperty("tentative", out var tentativeElement) && tentativeElement.ValueKind == JsonValueKind.String)
                    {
                        tentative = tentativeElement.GetString() ?? string.Empty;
                        hasPartial = true;
                    }
                }
                steps.Add(new LocalSpeechScriptStep(atMs, rms, peak, stable, tentative, hasPartial));
            }
        }

        var finalText = string.Empty;
        if (element.TryGetProperty("final", out var finalElement) && finalElement.ValueKind != JsonValueKind.Null)
        {
            if (finalElement.ValueKind != JsonValueKind.String) throw new FormatException("'final' must be a string.");
            finalText = finalElement.GetString() ?? string.Empty;
        }
        var finalDelay = 0;
        if (element.TryGetProperty("finalDelayMs", out var delayElement) && delayElement.ValueKind != JsonValueKind.Null)
        {
            if (delayElement.ValueKind != JsonValueKind.Number || !delayElement.TryGetInt32(out finalDelay) || finalDelay < 0 || finalDelay > 60_000)
                throw new FormatException("'finalDelayMs' must be an integer between 0 and 60000.");
        }

        var ordered = steps.OrderBy(step => step.AtMs).ToList();
        return new LocalSpeechScriptSession(finalText, ordered, finalDelay);
    }

    private static double ReadLevel(JsonElement step, string name, double fallback)
    {
        if (!step.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null) return fallback;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var db) || !double.IsFinite(db))
            throw new FormatException("'" + name + "' must be a finite number of dBFS.");
        return Math.Clamp(db, -120d, 0d);
    }
}

/// <summary>
/// Test-only <see cref="IHexDictationSession"/> that replays a <see cref="LocalSpeechScriptSession"/>
/// (levels at ~20 Hz, timed partial snapshots, final text on FinishAsync) without touching a microphone
/// or Whisper. A null session emits only silence levels and finishes with an empty transcript.
/// </summary>
internal sealed class ScriptedDictationSession : IHexDictationSession
{
    private const int TickMilliseconds = 50;

    private readonly Channel<HexDictationEvent> _events = Channel.CreateUnbounded<HexDictationEvent>(new UnboundedChannelOptions
    {
        SingleReader = true,
        SingleWriter = false,
        AllowSynchronousContinuations = false,
    });
    private readonly CancellationTokenSource _cts = new();
    private readonly LocalSpeechScriptSession? _script;
    private readonly Task _loop;
    private readonly object _gate = new();
    private Task<string>? _finishTask;
    private Task? _stopTask;
    private int _cancelled;
    private int _disposed;

    public ScriptedDictationSession(long id, LocalSpeechScriptSession? script)
    {
        Id = id;
        _script = script;
        _loop = Task.Run(() => EmitLoopAsync(_cts.Token));
    }

    public long Id { get; }

    public ChannelReader<HexDictationEvent> Events => _events.Reader;

    private async Task EmitLoopAsync(CancellationToken ct)
    {
        var steps = _script?.Steps ?? Array.Empty<LocalSpeechScriptStep>();
        var rms = SpeechAudioMath.SilenceFloorDb;
        var peak = SpeechAudioMath.SilenceFloorDb;
        var stopwatch = Stopwatch.StartNew();
        var index = 0;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var elapsed = stopwatch.ElapsedMilliseconds;
                var emitted = false;
                while (index < steps.Count && steps[index].AtMs <= elapsed)
                {
                    var step = steps[index++];
                    rms = step.RmsDb;
                    peak = step.PeakDb;
                    _events.Writer.TryWrite(new HexLevelEvent(rms, peak));
                    if (step.HasPartial) _events.Writer.TryWrite(new HexPartialEvent(step.Stable, step.Tentative));
                    emitted = true;
                }
                if (!emitted) _events.Writer.TryWrite(new HexLevelEvent(rms, peak));
                var delayMs = TickMilliseconds;
                if (index < steps.Count)
                {
                    var remaining = steps[index].AtMs - stopwatch.ElapsedMilliseconds;
                    if (remaining > 0) delayMs = (int)Math.Min(delayMs, remaining);
                }
                await Task.Delay(Math.Max(1, delayMs), ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            AppLog.Error("HANDSFREE_SCRIPT_ERROR: " + ex.GetType().Name);
            _events.Writer.TryWrite(new HexSessionEndedEvent("script-error"));
        }
    }

    public Task<string> FinishAsync(CancellationToken ct)
    {
        lock (_gate) return _finishTask ??= FinishCoreAsync(ct);
    }

    private async Task<string> FinishCoreAsync(CancellationToken ct)
    {
        var script = _script;
        var final = script?.FinalText ?? string.Empty;
        if (script is { FinalDelayMilliseconds: > 0 })
            await Task.Delay(script.FinalDelayMilliseconds, ct).ConfigureAwait(false);
        await StopLoopAsync().ConfigureAwait(false);
        if (Volatile.Read(ref _cancelled) != 0) return string.Empty;
        _events.Writer.TryWrite(new HexSessionEndedEvent(null));
        _events.Writer.TryComplete();
        return final;
    }

    public async Task CancelAsync(CancellationToken ct)
    {
        if (Interlocked.Exchange(ref _cancelled, 1) != 0) return;
        await StopLoopAsync().ConfigureAwait(false);
        _events.Writer.TryWrite(new HexSessionEndedEvent("cancelled"));
        _events.Writer.TryComplete();
    }

    private Task StopLoopAsync()
    {
        lock (_gate) return _stopTask ??= StopLoopCoreAsync();
    }

    private async Task StopLoopCoreAsync()
    {
        try { _cts.Cancel(); } catch (ObjectDisposedException) { }
        try { await _loop.ConfigureAwait(false); } catch { }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        Interlocked.Exchange(ref _cancelled, 1);
        await StopLoopAsync().ConfigureAwait(false);
        _events.Writer.TryComplete();
        try { _cts.Dispose(); } catch { }
    }
}
