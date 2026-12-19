using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace HexVoiceAssistant;

/// <summary>Capabilities reported by Hex's local API.</summary>
public sealed record HexApiCapabilities(bool ServiceCapture, bool DictationPartials, bool Streams, bool Control);

/// <summary>An event observed while a programmatic dictation is running.</summary>
public abstract record HexDictationEvent;

/// <summary>Text so far: <paramref name="Stable"/> will not be revised, <paramref name="Tentative"/> may change.</summary>
public sealed record HexPartialEvent(string Stable, string Tentative) : HexDictationEvent;

/// <summary>Microphone level for one observation window, in decibels.</summary>
public sealed record HexLevelEvent(double RmsDb, double PeakDb) : HexDictationEvent;

/// <summary>Final event on the session channel. <paramref name="ErrorCode"/> is null when capture ended normally.</summary>
public sealed record HexSessionEndedEvent(string? ErrorCode) : HexDictationEvent;

/// <summary>One running dictation started by <see cref="IHexDictationClient.StartDictationAsync"/>.</summary>
public interface IHexDictationSession : IAsyncDisposable
{
    /// <summary>The numeric id Hex assigned to this dictation.</summary>
    long Id { get; }

    /// <summary>Levels, partials and a final <see cref="HexSessionEndedEvent"/>; completes after that event.</summary>
    ChannelReader<HexDictationEvent> Events { get; }

    /// <summary>Finishes the dictation and returns its transcript. The transcript may be empty.</summary>
    Task<string> FinishAsync(CancellationToken ct);

    /// <summary>Cancels the dictation and discards its audio. Calling it again is a no-op.</summary>
    Task CancelAsync(CancellationToken ct);
}

/// <summary>The subset of Hex 3.9.0's local API needed for programmatic dictation.</summary>
public interface IHexDictationClient
{
    Task<HexApiCapabilities> GetCapabilitiesAsync(CancellationToken ct);

    /// <summary>Starts a dictation recorded with Hex's own microphone. Check <see cref="HexApiCapabilities.ServiceCapture"/> first.</summary>
    Task<IHexDictationSession> StartDictationAsync(string source, CancellationToken ct);
}

/// <summary>
/// A local API failure. <see cref="Code"/> is the server's error code when it supplied one, otherwise a
/// stable client code such as <c>timeout</c>, <c>network-error</c> or <c>discovery-not-found</c>.
/// Messages never contain the API token or a dictation owner token.
/// </summary>
public sealed class HexLocalApiException : Exception
{
    public string Code { get; }

    /// <summary>The HTTP status code when the failure came from an HTTP response.</summary>
    public int? StatusCode { get; }

    public HexLocalApiException(string code, string message) : this(code, message, null, null) { }

    public HexLocalApiException(string code, string message, Exception? innerException) : this(code, message, null, innerException) { }

    public HexLocalApiException(string code, string message, int statusCode, Exception? innerException = null)
        : this(code, message, (int?)statusCode, innerException) { }

    private HexLocalApiException(string code, string message, int? statusCode, Exception? innerException)
        : base(message, innerException)
    {
        if (string.IsNullOrWhiteSpace(code)) throw new ArgumentException("An error code is required.", nameof(code));
        Code = code;
        StatusCode = statusCode;
    }
}

/// <summary>Per-operation limits for <see cref="HexLocalApiClient"/>. The defaults match Hex's own limits.</summary>
public sealed record HexLocalApiOptions
{
    public static HexLocalApiOptions Default { get; } = new();

    /// <summary>Timeout for capabilities, cancel and (when it is not overridden) other short requests.</summary>
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Timeout for POST /dictations plus opening both SSE streams; Hex waits up to ~2 s for the microphone.</summary>
    public TimeSpan StartTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>How long FinishAsync waits for Hex to transcribe.</summary>
    public TimeSpan FinishTimeout { get; init; } = TimeSpan.FromSeconds(120);

    /// <summary>Heartbeat period; Hex's lease is 10 seconds and expires without renewal.</summary>
    public TimeSpan HeartbeatInterval { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>Timeout for one heartbeat request; a failed or timed-out heartbeat ends the session.</summary>
    public TimeSpan HeartbeatTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Maximum characters accepted on one SSE line; a longer line ends the stream with <c>stream-error</c>.</summary>
    public int MaxSseLineLength { get; init; } = 1024 * 1024;
}

/// <summary>
/// A production client for the programmatic dictation endpoints of Hex 3.9.0's loopback local API.
/// Discovery is re-read for each capabilities/start request so a restarted Hex is picked up.
/// </summary>
public sealed class HexLocalApiClient : IHexDictationClient, IDisposable
{
    private const string ConfigEnv = "HEXVOICE_HEX_API_CONFIG";
    private const string SupportDirEnv = "HEX_APPLICATION_SUPPORT_DIR";
    private const string DefaultFolder = "hex";
    private const string DiscoveryFileName = "local-api.json";
    private const string LoopbackHost = "127.0.0.1";

    private readonly HexLocalApiOptions _options;
    private readonly HttpClient _http;
    private readonly object _sessionsGate = new();
    private readonly List<HexDictationSession> _sessions = new();
    private readonly CancellationTokenSource _disposeCts = new();
    private int _disposed;

    /// <summary>The resolved discovery file path, or null when no data folder could be determined.</summary>
    public string? DiscoveryPath { get; }

    public HexLocalApiClient(string? discoveryPath = null) : this(discoveryPath, HexLocalApiOptions.Default) { }

    /// <summary>Creates a client with explicit limits. Intended for tests and hosts that need tighter timeouts.</summary>
    public HexLocalApiClient(string? discoveryPath, HexLocalApiOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateOptions(options);
        _options = options;
        DiscoveryPath = ResolveDiscoveryPath(discoveryPath);

        var handler = new HttpClientHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.None,
        };
        _http = new HttpClient(handler, disposeHandler: true)
        {
            // Every request gets its own linked timeout; a long dictation stream must not hit the default 100 s cap.
            Timeout = Timeout.InfiniteTimeSpan,
        };
    }

    internal bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    public async Task<HexApiCapabilities> GetCapabilitiesAsync(CancellationToken ct)
    {
        CheckDisposed();
        ct.ThrowIfCancellationRequested();

        var discovery = ReadDiscovery();
        var baseUri = CreateLoopbackBaseUri(discovery.Port);
        using var request = CreateRequest(HttpMethod.Get, EndpointUri(baseUri, "capabilities"), discovery.Token);
        using var requestCts = CreateOperationCts(ct, _disposeCts.Token, _options.RequestTimeout);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, requestCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (ct.IsCancellationRequested)
        {
            throw new OperationCanceledException("The capabilities request was cancelled.", ex, ct);
        }
        catch (OperationCanceledException) when (IsDisposed)
        {
            throw new ObjectDisposedException(nameof(HexLocalApiClient), "The Hex local API client was disposed.");
        }
        catch (OperationCanceledException)
        {
            throw TimeoutError("capabilities request", _options.RequestTimeout);
        }
        catch (HttpRequestException)
        {
            throw NetworkError("capabilities request", discovery.Port);
        }
        catch (ObjectDisposedException)
        {
            throw new ObjectDisposedException(nameof(HexLocalApiClient), "The Hex local API client was disposed.");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw await CreateStatusExceptionAsync(response, "capabilities request", CancellationToken.None, discovery.Token).ConfigureAwait(false);
            }
            var body = await ReadBufferedBodyAsync(response, "capabilities request").ConfigureAwait(false);
            return ParseCapabilities(body);
        }
    }

    public async Task<IHexDictationSession> StartDictationAsync(string source, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(source)) throw new ArgumentException("A non-empty dictation source is required.", nameof(source));
        CheckDisposed();
        ct.ThrowIfCancellationRequested();

        var discovery = ReadDiscovery();
        var baseUri = CreateLoopbackBaseUri(discovery.Port);

        // One deadline covers the start POST (Hex waits for the microphone) and opening both SSE streams.
        using var startCts = CreateOperationCts(ct, _disposeCts.Token, _options.StartTimeout);

        long id;
        string ownerToken;
        var payload = JsonSerializer.Serialize(new { source, partials = true });
        using (var request = CreateRequest(HttpMethod.Post, EndpointUri(baseUri, "dictations"), discovery.Token, content: CreateJsonContent(payload)))
        {
            HttpResponseMessage response;
            try
            {
                response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, startCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException ex) when (ct.IsCancellationRequested)
            {
                throw new OperationCanceledException("The start dictation request was cancelled.", ex, ct);
            }
            catch (OperationCanceledException) when (IsDisposed)
            {
                throw new ObjectDisposedException(nameof(HexLocalApiClient), "The Hex local API client was disposed.");
            }
            catch (OperationCanceledException)
            {
                throw TimeoutError("start dictation request", _options.StartTimeout);
            }
            catch (HttpRequestException)
            {
                throw NetworkError("start dictation request", discovery.Port);
            }
            catch (ObjectDisposedException)
            {
                throw new ObjectDisposedException(nameof(HexLocalApiClient), "The Hex local API client was disposed.");
            }

            using (response)
            {
                if (!response.IsSuccessStatusCode)
                {
                    throw await CreateStatusExceptionAsync(response, "start dictation request", CancellationToken.None, discovery.Token).ConfigureAwait(false);
                }
                var body = await ReadBufferedBodyAsync(response, "start dictation request").ConfigureAwait(false);
                (id, ownerToken) = ParseStartResponse(body);
            }
        }

        var session = new HexDictationSession(this, _http, baseUri, discovery.Token, ownerToken, id, _options);
        try
        {
            await session.ConnectStreamsAsync(startCts.Token, ct).ConfigureAwait(false);
            if (!TryRegisterSession(session))
            {
                throw new ObjectDisposedException(nameof(HexLocalApiClient), "The Hex local API client was disposed.");
            }
            return session;
        }
        catch
        {
            await session.AbortStartAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Cancels any active dictations and releases the HTTP client. Safe to call more than once.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        try { _disposeCts.Cancel(); } catch (ObjectDisposedException) { }

        List<HexDictationSession> sessions;
        lock (_sessionsGate)
        {
            sessions = _sessions.ToList();
            _sessions.Clear();
        }
        foreach (var session in sessions)
        {
            try
            {
                // Sessions use ConfigureAwait(false) throughout, so blocking here cannot deadlock a UI thread.
                session.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            catch
            {
                // Disposal is best-effort; a failed cancel still releases local resources.
            }
        }

        _http.Dispose();
        try { _disposeCts.Dispose(); } catch (ObjectDisposedException) { }
    }

    // ----- discovery -----

    private HexApiDiscovery ReadDiscovery()
    {
        var path = DiscoveryPath;
        if (string.IsNullOrEmpty(path))
        {
            throw new HexLocalApiException(
                "discovery-not-found",
                "Could not locate Hex's local API discovery file. Set HEXVOICE_HEX_API_CONFIG or HEX_APPLICATION_SUPPORT_DIR, or start Hex.");
        }

        string text;
        try
        {
            text = File.ReadAllText(path, Encoding.UTF8);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new HexLocalApiException("discovery-not-found", "Hex's local API discovery file was not found at '" + path + "'. Start Hex and try again.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException or ArgumentException)
        {
            throw new HexLocalApiException("discovery-unreadable", "Could not read Hex's local API discovery file at '" + path + "'.");
        }

        return HexApiDiscovery.Parse(text, path);
    }

    private static string? ResolveDiscoveryPath(string? explicitPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath)) return Path.GetFullPath(explicitPath);

        var fileOverride = Environment.GetEnvironmentVariable(ConfigEnv);
        if (!string.IsNullOrWhiteSpace(fileOverride))
        {
            try { return Path.GetFullPath(fileOverride); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or System.Security.SecurityException) { }
        }

        var supportDir = Environment.GetEnvironmentVariable(SupportDirEnv);
        if (!string.IsNullOrWhiteSpace(supportDir))
        {
            try { return Path.Combine(Path.GetFullPath(supportDir), DiscoveryFileName); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or System.Security.SecurityException) { }
        }

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(appData)) return null;
        return Path.Combine(appData, DefaultFolder, DiscoveryFileName);
    }

    private static Uri CreateLoopbackBaseUri(int port)
    {
        if (port < 1 || port > 65535)
        {
            throw new HexLocalApiException("discovery-invalid", "Hex's local API port is out of range.");
        }
        var uri = new Uri("http://" + LoopbackHost + ":" + port.ToString(CultureInfo.InvariantCulture) + "/", UriKind.Absolute);
        EnsureLoopback(uri);
        return uri;
    }

    private static void EnsureLoopback(Uri uri)
    {
        // The discovery document only carries a port; the token is always sent to 127.0.0.1, never to a host from the file.
        if (!uri.IsLoopback || !string.Equals(uri.Host, LoopbackHost, StringComparison.Ordinal) || !string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal))
        {
            throw new HexLocalApiException("invalid-endpoint", "Refusing to send Hex's local API token to an address that is not loopback.");
        }
    }

    // ----- HTTP plumbing (shared with sessions) -----

    internal static Uri EndpointUri(Uri baseUri, string relativePath) => new(baseUri, relativePath);

    internal static HttpRequestMessage CreateRequest(HttpMethod method, Uri uri, string token, string? ownerToken = null, HttpContent? content = null)
    {
        EnsureLoopback(uri);
        var request = new HttpRequestMessage(method, uri)
        {
            Content = content,
            Version = HttpVersion.Version11,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
        };
        // Tokens are validated printable ASCII before they reach a header; the API never sends them anywhere but loopback.
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        if (ownerToken is not null) request.Headers.TryAddWithoutValidation("X-Hex-Dictation-Token", ownerToken);
        request.Headers.ExpectContinue = false;
        return request;
    }

    private static ByteArrayContent CreateJsonContent(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        content.Headers.ContentLength = bytes.Length;
        return content;
    }

    internal static ByteArrayContent CreateEmptyContent()
    {
        // Hex's bodyless POST routes must not receive a "{}" body; send an explicit zero-length body.
        var content = new ByteArrayContent(Array.Empty<byte>());
        content.Headers.ContentLength = 0;
        return content;
    }

    internal static CancellationTokenSource CreateOperationCts(CancellationToken caller, CancellationToken extra, TimeSpan timeout)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(caller, extra);
        cts.CancelAfter(timeout);
        return cts;
    }

    internal static HexLocalApiException TimeoutError(string operation, TimeSpan timeout)
    {
        var seconds = timeout.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);
        return new HexLocalApiException("timeout", "Hex did not answer the " + operation + " within " + seconds + " seconds.");
    }

    internal static HexLocalApiException NetworkError(string operation, int port)
    {
        return new HexLocalApiException(
            "network-error",
            "Could not reach Hex's local API on " + LoopbackHost + ":" + port.ToString(CultureInfo.InvariantCulture) + " during the " + operation + ". Hex may not be running.");
    }

    internal static HexLocalApiException InvalidResponse(string operation)
    {
        return new HexLocalApiException("invalid-response", "Hex returned an invalid " + operation + " response.");
    }

    internal static async Task<string> ReadBufferedBodyAsync(HttpResponseMessage response, string operation)
    {
        try
        {
            // The response was read with ResponseContentRead, so this does not touch the network.
            return await response.Content.ReadAsStringAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or ObjectDisposedException or InvalidOperationException)
        {
            throw new HexLocalApiException("network-error", "Could not read Hex's response during the " + operation + ".");
        }
    }

    internal static async Task<HexLocalApiException> CreateStatusExceptionAsync(HttpResponseMessage response, string operation, CancellationToken readToken, params string?[] secrets)
    {
        var status = (int)response.StatusCode;
        string? rawCode = null;
        try
        {
            var body = await response.Content.ReadAsStringAsync(readToken).ConfigureAwait(false);
            rawCode = ExtractErrorCode(body);
        }
        catch (Exception)
        {
            // An unreadable error body must not hide the HTTP status and must never leak body content.
        }

        var code = SanitizeErrorCode(rawCode, secrets) ?? FallbackCode(status);
        var message = "Hex local API " + operation + " failed with HTTP " + status.ToString(CultureInfo.InvariantCulture) + " (" + code + ").";
        return new HexLocalApiException(code, message, status);
    }

    private static string? ExtractErrorCode(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            foreach (var property in doc.RootElement.EnumerateObject())
            {
                if (string.Equals(property.Name, "code", StringComparison.OrdinalIgnoreCase))
                {
                    if (property.Value.ValueKind == JsonValueKind.String) return property.Value.GetString();
                    if (property.Value.ValueKind == JsonValueKind.Object && TryGetProperty(property.Value, "code", out var nested) && nested.ValueKind == JsonValueKind.String)
                    {
                        return nested.GetString();
                    }
                }
                else if (string.Equals(property.Name, "error", StringComparison.OrdinalIgnoreCase))
                {
                    if (property.Value.ValueKind == JsonValueKind.String) return property.Value.GetString();
                    if (property.Value.ValueKind == JsonValueKind.Object && TryGetProperty(property.Value, "code", out var nested) && nested.ValueKind == JsonValueKind.String)
                    {
                        return nested.GetString();
                    }
                }
            }
        }
        catch (JsonException)
        {
            // Not JSON; fall back to the status code.
        }
        return null;
    }

    private static string? SanitizeErrorCode(string? raw, params string?[] secrets)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var value = raw.Trim();
        foreach (var secret in secrets)
        {
            if (string.IsNullOrEmpty(secret)) continue;
            if (value.Equals(secret, StringComparison.OrdinalIgnoreCase)) return null;
            // Filter every secret substring, even a short token, so a crafted error code cannot echo it.
            if (value.Contains(secret, StringComparison.OrdinalIgnoreCase)) return null;
        }
        if (HexTokenPattern.IsMatch(value)) return null;
        if (value.Length > 64) return null;
        foreach (var c in value)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')) return null;
        }
        return value;
    }

    private static string FallbackCode(int status)
    {
        return status switch
        {
            400 => "invalid-request",
            401 => "unauthorized",
            403 => "forbidden",
            404 => "not-found",
            405 => "method-not-allowed",
            408 => "request-timeout",
            409 => "conflict",
            411 => "length-required",
            413 => "resource-exhausted",
            415 => "unsupported-content-type",
            429 => "rate-limited",
            500 => "internal-error",
            502 => "bad-gateway",
            503 => "unavailable",
            504 => "gateway-timeout",
            _ => "http-" + status.ToString(CultureInfo.InvariantCulture),
        };
    }

    internal static bool TryGetProperty(JsonElement obj, string name, out JsonElement value)
    {
        if (obj.TryGetProperty(name, out value)) return true;
        foreach (var property in obj.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }
        value = default;
        return false;
    }

    private static readonly Regex HexTokenPattern = new(@"hex_[0-9a-fA-F]{16,}", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // ----- response parsing -----

    private static HexApiCapabilities ParseCapabilities(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) throw InvalidResponse("capabilities");
            var root = doc.RootElement;
            return new HexApiCapabilities(
                ReadCapability(root, "serviceCapture"),
                ReadCapability(root, "dictationPartials"),
                ReadCapability(root, "streams"),
                ReadCapability(root, "control"));
        }
        catch (JsonException)
        {
            throw InvalidResponse("capabilities");
        }
    }

    private static bool ReadCapability(JsonElement root, string name)
    {
        if (!TryGetProperty(root, name, out var value)) return false;
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw InvalidResponse("capabilities"),
        };
    }

    private static (long Id, string OwnerToken) ParseStartResponse(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) throw InvalidResponse("dictation start");
            var root = doc.RootElement;
            if (!TryGetProperty(root, "id", out var idElement) || idElement.ValueKind != JsonValueKind.Number || !idElement.TryGetInt64(out var id) || id < 0)
            {
                throw InvalidResponse("dictation start");
            }
            if (!TryGetProperty(root, "ownerToken", out var ownerElement) || ownerElement.ValueKind != JsonValueKind.String)
            {
                throw InvalidResponse("dictation start");
            }
            var ownerToken = ownerElement.GetString();
            if (string.IsNullOrEmpty(ownerToken) || ownerToken.Length > 4096 || !IsHeaderSafe(ownerToken))
            {
                throw InvalidResponse("dictation start");
            }
            return (id, ownerToken);
        }
        catch (JsonException)
        {
            throw InvalidResponse("dictation start");
        }
    }

    internal static string ParseFinishResponse(string body, long id)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !TryGetProperty(doc.RootElement, "transcript", out var transcriptElement) || transcriptElement.ValueKind != JsonValueKind.String)
            {
                throw InvalidResponse("dictation finish");
            }
            return transcriptElement.GetString() ?? string.Empty;
        }
        catch (JsonException)
        {
            throw InvalidResponse("dictation finish");
        }
    }

    private static bool IsHeaderSafe(string value)
    {
        foreach (var c in value)
        {
            if (c < 0x20 || c > 0x7E) return false;
        }
        return true;
    }

    // ----- constructor helpers / registry -----

    private static void ValidateOptions(HexLocalApiOptions options)
    {
        if (options.RequestTimeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(options), "RequestTimeout must be positive.");
        if (options.StartTimeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(options), "StartTimeout must be positive.");
        if (options.FinishTimeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(options), "FinishTimeout must be positive.");
        if (options.HeartbeatInterval <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(options), "HeartbeatInterval must be positive.");
        if (options.HeartbeatTimeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(options), "HeartbeatTimeout must be positive.");
        if (options.MaxSseLineLength < 16) throw new ArgumentOutOfRangeException(nameof(options), "MaxSseLineLength must be at least 16 characters.");
    }

    private void CheckDisposed()
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(HexLocalApiClient), "The Hex local API client was disposed.");
    }

    private bool TryRegisterSession(HexDictationSession session)
    {
        lock (_sessionsGate)
        {
            if (IsDisposed) return false;
            _sessions.Add(session);
            return true;
        }
    }

    internal void UnregisterSession(HexDictationSession session)
    {
        lock (_sessionsGate)
        {
            _sessions.Remove(session);
        }
    }
}

/// <summary>Validated contents of Hex's local-api.json discovery document.</summary>
internal sealed record HexApiDiscovery(int Port, string Token, int ApiVersion, int? Pid)
{
    private const int SupportedApiVersion = 2;

    public static HexApiDiscovery Parse(string json, string path)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip,
            });
        }
        catch (JsonException)
        {
            throw Invalid(path, "it is not valid JSON");
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw Invalid(path, "the root value is not an object");

            if (!HexLocalApiClient.TryGetProperty(root, "port", out var portElement)
                || portElement.ValueKind != JsonValueKind.Number
                || !portElement.TryGetInt32(out var port)
                || port < 1
                || port > 65535)
            {
                throw Invalid(path, "port must be an integer between 1 and 65535");
            }

            if (!HexLocalApiClient.TryGetProperty(root, "token", out var tokenElement) || tokenElement.ValueKind != JsonValueKind.String)
            {
                throw Invalid(path, "token must be a non-empty string");
            }
            var token = tokenElement.GetString();
            if (string.IsNullOrWhiteSpace(token) || token.Length > 4096 || !IsTokenSafe(token))
            {
                throw Invalid(path, "token must be a non-empty printable ASCII string");
            }

            if (!HexLocalApiClient.TryGetProperty(root, "apiVersion", out var versionElement))
            {
                throw Invalid(path, "apiVersion is missing");
            }
            int? version = versionElement.ValueKind switch
            {
                JsonValueKind.Number when versionElement.TryGetInt32(out var numericVersion) => numericVersion,
                JsonValueKind.String when int.TryParse(versionElement.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var stringVersion) => stringVersion,
                _ => null,
            };
            if (version != SupportedApiVersion)
            {
                // Never echo the file's value: it is untrusted content and may contain anything.
                throw new HexLocalApiException(
                    "unsupported-api-version",
                    "Hex's local API version is not supported (expected version " + SupportedApiVersion.ToString(CultureInfo.InvariantCulture) + "). Update Hex or this app.");
            }

            int? pid = null;
            if (HexLocalApiClient.TryGetProperty(root, "pid", out var pidElement))
            {
                if (pidElement.ValueKind == JsonValueKind.Number && pidElement.TryGetInt32(out var parsedPid) && parsedPid >= 0)
                {
                    pid = parsedPid;
                }
                else
                {
                    throw Invalid(path, "pid must be a non-negative integer");
                }
            }

            return new HexApiDiscovery(port, token, SupportedApiVersion, pid);
        }
    }

    private static bool IsTokenSafe(string token)
    {
        foreach (var c in token)
        {
            if (c < 0x20 || c > 0x7E) return false;
        }
        return true;
    }

    private static HexLocalApiException Invalid(string path, string reason)
    {
        return new HexLocalApiException("discovery-invalid", "Hex's local API discovery file at '" + path + "' is invalid: " + reason + ".");
    }
}

internal enum TerminalState
{
    None,
    Finishing,
    Finished,
    Cancelling,
    Cancelled,
}

internal enum SseStreamKind
{
    Levels,
    Partials,
}

/// <summary>One running programmatic dictation: SSE readers, heartbeat and terminal operations.</summary>
internal sealed class HexDictationSession : IHexDictationSession
{
    private readonly HexLocalApiClient _client;
    private readonly HttpClient _http;
    private readonly Uri _baseUri;
    private readonly string _apiToken;
    private readonly string _ownerToken;
    private readonly HexLocalApiOptions _options;
    private readonly Channel<HexDictationEvent> _channel;
    private readonly CancellationTokenSource _sessionCts = new();
    private readonly CancellationTokenSource _heartbeatCts;
    private readonly CancellationTokenSource _disposeCts = new();
    private readonly object _gate = new();
    private readonly object _eventGate = new();

    private Task? _levelsTask;
    private Task? _partialsTask;
    private Task? _heartbeatTask;
    private Task<string>? _finishTask;
    private Task? _cancelTask;
    private TerminalState _state = TerminalState.None;
    private string? _finishResult;
    private bool _ended;
    private bool _disposed;
    private int _disposeStarted;
    private int _resourcesDisposed;

    public long Id { get; }

    public ChannelReader<HexDictationEvent> Events => _channel.Reader;

    public HexDictationSession(HexLocalApiClient client, HttpClient http, Uri baseUri, string apiToken, string ownerToken, long id, HexLocalApiOptions options)
    {
        _client = client;
        _http = http;
        _baseUri = baseUri;
        _apiToken = apiToken;
        _ownerToken = ownerToken;
        _options = options;
        Id = id;
        _channel = Channel.CreateUnbounded<HexDictationEvent>(new UnboundedChannelOptions
        {
            SingleReader = false,
            SingleWriter = false,
            AllowSynchronousContinuations = false,
        });
        _heartbeatCts = CancellationTokenSource.CreateLinkedTokenSource(_sessionCts.Token);
    }

    /// <summary>Opens both one-shot SSE streams and starts their pumps plus the heartbeat. Called by the client before it returns the session.</summary>
    public async Task ConnectStreamsAsync(CancellationToken connectToken, CancellationToken callerToken)
    {
        HttpResponseMessage? levels = null;
        HttpResponseMessage? partials = null;
        try
        {
            levels = await ConnectStreamAsync("levels", connectToken, callerToken).ConfigureAwait(false);
            partials = await ConnectStreamAsync("partials", connectToken, callerToken).ConfigureAwait(false);

            var levelsTask = PumpStreamAsync(levels, SseStreamKind.Levels, _sessionCts.Token);
            var partialsTask = PumpStreamAsync(partials, SseStreamKind.Partials, _sessionCts.Token);
            var heartbeatTask = HeartbeatLoopAsync(_heartbeatCts.Token);
            lock (_gate)
            {
                _levelsTask = levelsTask;
                _partialsTask = partialsTask;
                _heartbeatTask = heartbeatTask;
            }
            levels = null;
            partials = null;
        }
        finally
        {
            levels?.Dispose();
            partials?.Dispose();
        }
    }

    private async Task<HttpResponseMessage> ConnectStreamAsync(string action, CancellationToken connectToken, CancellationToken callerToken)
    {
        using var request = HexLocalApiClient.CreateRequest(HttpMethod.Get, new Uri(_baseUri, DictationPath(action)), _apiToken, _ownerToken);
        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, connectToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (callerToken.IsCancellationRequested)
        {
            throw new OperationCanceledException("The start dictation request was cancelled.", ex, callerToken);
        }
        catch (OperationCanceledException) when (_client.IsDisposed)
        {
            throw new ObjectDisposedException(nameof(HexLocalApiClient), "The Hex local API client was disposed.");
        }
        catch (OperationCanceledException)
        {
            throw HexLocalApiClient.TimeoutError("start dictation request", _options.StartTimeout);
        }
        catch (HttpRequestException)
        {
            throw HexLocalApiClient.NetworkError("start dictation request", _baseUri.Port);
        }
        catch (ObjectDisposedException)
        {
            throw new ObjectDisposedException(nameof(HexLocalApiClient), "The Hex local API client was disposed.");
        }

        if (!response.IsSuccessStatusCode)
        {
            try
            {
                throw await HexLocalApiClient.CreateStatusExceptionAsync(response, "start dictation request", connectToken, _apiToken, _ownerToken).ConfigureAwait(false);
            }
            finally
            {
                response.Dispose();
            }
        }
        return response;
    }

    /// <summary>Best-effort cleanup when StartDictationAsync fails after POST /dictations already created the dictation.</summary>
    public async Task AbortStartAsync()
    {
        try
        {
            using var cts = new CancellationTokenSource(AbortTimeout);
            using var request = HexLocalApiClient.CreateRequest(HttpMethod.Post, new Uri(_baseUri, DictationPath("cancel")), _apiToken, _ownerToken, HexLocalApiClient.CreateEmptyContent());
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, cts.Token).ConfigureAwait(false);
        }
        catch
        {
            // The caller is already receiving the original start failure; cleanup is best-effort.
        }
        finally
        {
            lock (_gate) { _disposed = true; }
            await StopBackgroundAsync().ConfigureAwait(false);
            PublishEnded("cancelled");
            DisposeSessionResources();
        }
    }

    public async Task<string> FinishAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        Task<string> operation;
        lock (_gate)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(HexDictationSession), "The dictation session was disposed.");
            if (_state == TerminalState.Cancelled) throw new HexLocalApiException("cancelled", "The dictation was cancelled.");
            if (_state == TerminalState.Finished) return _finishResult ?? string.Empty;
            if (_finishTask is not null)
            {
                operation = _finishTask;
            }
            else
            {
                _state = TerminalState.Finishing;
                operation = _finishTask = RunFinishAsync(ct);
            }
        }

        try
        {
            return await operation.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw new OperationCanceledException("The finish operation was cancelled.", ct);
        }
    }

    public async Task CancelAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        while (true)
        {
            Task? cancelTask = null;
            Task<string>? finishTask = null;
            lock (_gate)
            {
                if (_disposed)
                {
                    if (_state is TerminalState.Cancelled or TerminalState.Finished) return;
                    throw new ObjectDisposedException(nameof(HexDictationSession), "The dictation session was disposed.");
                }
                if (_state is TerminalState.Cancelled or TerminalState.Finished) return;
                if (_state == TerminalState.Cancelling)
                {
                    cancelTask = _cancelTask;
                }
                else if (_state == TerminalState.Finishing)
                {
                    finishTask = _finishTask;
                }
                else
                {
                    _state = TerminalState.Cancelling;
                    cancelTask = _cancelTask = RunCancelAsync(ct);
                }
            }

            if (finishTask is not null)
            {
                // Hex refuses cancel while a finish is in flight; wait for the finish and only cancel if it failed.
                try
                {
                    await finishTask.WaitAsync(ct).ConfigureAwait(false);
                    return;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw new OperationCanceledException("The cancel operation was cancelled.", ct);
                }
                catch (HexLocalApiException)
                {
                }
                catch (OperationCanceledException)
                {
                }
                continue;
            }

            if (cancelTask is null) continue;
            try
            {
                await cancelTask.WaitAsync(ct).ConfigureAwait(false);
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw new OperationCanceledException("The cancel operation was cancelled.", ct);
            }
            catch (OperationCanceledException)
            {
                // Another caller's token aborted the shared cancel; retry with ours.
                continue;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposeStarted, 1) != 0) return;

        try
        {
            Task? waitTask = null;
            Task<string>? finishTask = null;
            lock (_gate)
            {
                _disposed = true;
                switch (_state)
                {
                    case TerminalState.None:
                        _state = TerminalState.Cancelling;
                        _cancelTask = waitTask = RunCancelAsync(CancellationToken.None);
                        break;
                    case TerminalState.Cancelling:
                        waitTask = _cancelTask;
                        break;
                    case TerminalState.Finishing:
                        finishTask = _finishTask;
                        break;
                }
            }

            if (finishTask is not null)
            {
                // Abort an in-flight finish request; do not block a UI thread for the 120 s finish budget.
                try { _disposeCts.Cancel(); } catch (ObjectDisposedException) { }
                try { await finishTask.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); } catch { }
            }
            else if (waitTask is not null)
            {
                // RunCancelAsync has its own RequestTimeout; give it a moment longer to report back.
                try { await waitTask.WaitAsync(_options.RequestTimeout + TimeSpan.FromSeconds(1)).ConfigureAwait(false); } catch { }
            }
        }
        catch
        {
            // IAsyncDisposable must stay safe even when the cancel request fails.
        }
        finally
        {
            try { _disposeCts.Cancel(); } catch (ObjectDisposedException) { }
            await StopBackgroundAsync().ConfigureAwait(false);
            PublishEnded("cancelled");
            _client.UnregisterSession(this);
            DisposeSessionResources();
        }
    }

    // ----- terminal operations -----

    private async Task<string> RunFinishAsync(CancellationToken callerToken)
    {
        using var finishCts = CancellationTokenSource.CreateLinkedTokenSource(callerToken, _disposeCts.Token);
        finishCts.CancelAfter(_options.FinishTimeout);

        string? endedCode = null;
        string? transcript = null;
        var succeeded = false;
        try
        {
            // Stop renewing the lease, but keep the SSE readers alive so final partials/levels can arrive while Hex finishes.
            CancelHeartbeat();

            using var request = HexLocalApiClient.CreateRequest(HttpMethod.Post, new Uri(_baseUri, DictationPath("finish")), _apiToken, _ownerToken, HexLocalApiClient.CreateEmptyContent());
            HttpResponseMessage response;
            try
            {
                response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, finishCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException ex) when (callerToken.IsCancellationRequested)
            {
                endedCode = "cancelled";
                throw new OperationCanceledException("The finish operation was cancelled.", ex, callerToken);
            }
            catch (OperationCanceledException) when (_disposeCts.IsCancellationRequested)
            {
                endedCode = "cancelled";
                throw new HexLocalApiException("cancelled", "The dictation session was disposed before finishing completed.");
            }
            catch (OperationCanceledException)
            {
                endedCode = "timeout";
                throw HexLocalApiClient.TimeoutError("dictation finish", _options.FinishTimeout);
            }
            catch (HttpRequestException)
            {
                endedCode = "network-error";
                throw HexLocalApiClient.NetworkError("dictation finish", _baseUri.Port);
            }
            catch (ObjectDisposedException)
            {
                endedCode = "disposed";
                throw new ObjectDisposedException(nameof(HexDictationSession), "The dictation session was disposed.");
            }

            using (response)
            {
                if (!response.IsSuccessStatusCode)
                {
                    var failure = await HexLocalApiClient.CreateStatusExceptionAsync(response, "dictation finish", CancellationToken.None, _apiToken, _ownerToken).ConfigureAwait(false);
                    endedCode = failure.Code;
                    throw failure;
                }
                var body = await HexLocalApiClient.ReadBufferedBodyAsync(response, "dictation finish").ConfigureAwait(false);
                transcript = HexLocalApiClient.ParseFinishResponse(body, Id);
                succeeded = true;
                return transcript;
            }
        }
        catch (HexLocalApiException ex)
        {
            endedCode ??= ex.Code;
            throw;
        }
        catch (OperationCanceledException)
        {
            endedCode ??= "cancelled";
            throw;
        }
        finally
        {
            await StopBackgroundAsync().ConfigureAwait(false);
            PublishEnded(succeeded ? null : (endedCode ?? "finish-failed"));
            lock (_gate)
            {
                if (succeeded)
                {
                    _state = TerminalState.Finished;
                    _finishResult = transcript ?? string.Empty;
                }
                else
                {
                    _state = TerminalState.None;
                    _finishTask = null;
                }
            }
        }
    }

    private async Task RunCancelAsync(CancellationToken callerToken)
    {
        using var cancelCts = CancellationTokenSource.CreateLinkedTokenSource(callerToken, _disposeCts.Token);
        cancelCts.CancelAfter(_options.RequestTimeout);

        string? endedCode = null;
        var succeeded = false;
        try
        {
            CancelHeartbeat();

            using var request = HexLocalApiClient.CreateRequest(HttpMethod.Post, new Uri(_baseUri, DictationPath("cancel")), _apiToken, _ownerToken, HexLocalApiClient.CreateEmptyContent());
            HttpResponseMessage response;
            try
            {
                response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancelCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException ex) when (callerToken.IsCancellationRequested)
            {
                endedCode = "cancelled";
                throw new OperationCanceledException("The cancel operation was cancelled.", ex, callerToken);
            }
            catch (OperationCanceledException) when (_disposeCts.IsCancellationRequested)
            {
                endedCode = "cancelled";
                throw new HexLocalApiException("cancelled", "The dictation session was disposed before cancelling completed.");
            }
            catch (OperationCanceledException)
            {
                endedCode = "timeout";
                throw HexLocalApiClient.TimeoutError("dictation cancel", _options.RequestTimeout);
            }
            catch (HttpRequestException)
            {
                endedCode = "network-error";
                throw HexLocalApiClient.NetworkError("dictation cancel", _baseUri.Port);
            }
            catch (ObjectDisposedException)
            {
                endedCode = "disposed";
                throw new ObjectDisposedException(nameof(HexDictationSession), "The dictation session was disposed.");
            }

            using (response)
            {
                if (!response.IsSuccessStatusCode)
                {
                    var failure = await HexLocalApiClient.CreateStatusExceptionAsync(response, "dictation cancel", CancellationToken.None, _apiToken, _ownerToken).ConfigureAwait(false);
                    endedCode = failure.Code;
                    throw failure;
                }
                succeeded = true;
            }
        }
        catch (HexLocalApiException ex)
        {
            endedCode ??= ex.Code;
            throw;
        }
        catch (OperationCanceledException)
        {
            endedCode ??= "cancelled";
            throw;
        }
        finally
        {
            await StopBackgroundAsync().ConfigureAwait(false);
            PublishEnded(succeeded ? "cancelled" : (endedCode ?? "cancelled"));
            lock (_gate)
            {
                if (succeeded)
                {
                    _state = TerminalState.Cancelled;
                }
                else
                {
                    _state = TerminalState.None;
                    _cancelTask = null;
                }
            }
        }
    }

    // ----- SSE pumps and heartbeat -----

    private async Task PumpStreamAsync(HttpResponseMessage response, SseStreamKind kind, CancellationToken ct)
    {
        try
        {
            using (response)
            using (ct.Register(static state =>
            {
                try { ((HttpResponseMessage)state!).Dispose(); }
                catch { /* Best-effort wake-up for a read blocked on the socket. */ }
            }, response))
            {
                using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                using var reader = new HexSseLineReader(stream, _options.MaxSseLineLength);
                var parser = new HexSseParser();
                while (true)
                {
                    var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                    if (line is null) break;
                    var payload = parser.ProcessLine(line);
                    if (payload is null) continue;
                    var evt = ParseSseEvent(kind, payload);
                    if (evt is not null && !Publish(evt)) return;
                }
            }

            // A clean end of either one-shot stream means capture ended.
            SignalEnded(null);
        }
        catch (Exception) when (ct.IsCancellationRequested)
        {
            // The session ended elsewhere (finish, cancel, heartbeat failure, other stream or dispose).
        }
        catch (Exception)
        {
            SignalEnded("stream-error");
        }
    }

    private static HexDictationEvent? ParseSseEvent(SseStreamKind kind, string payload)
    {
        if (string.IsNullOrWhiteSpace(payload)) return null;
        try
        {
            using var doc = JsonDocument.Parse(payload);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            if (kind == SseStreamKind.Levels)
            {
                if (!HexLocalApiClient.TryGetProperty(root, "rmsDb", out var rmsElement) || !rmsElement.TryGetDouble(out var rms)) return null;
                if (!HexLocalApiClient.TryGetProperty(root, "peakDb", out var peakElement) || !peakElement.TryGetDouble(out var peak)) return null;
                if (!double.IsFinite(rms) || !double.IsFinite(peak)) return null;
                return new HexLevelEvent(rms, peak);
            }

            if (!HexLocalApiClient.TryGetProperty(root, "stable", out var stableElement) || stableElement.ValueKind != JsonValueKind.String) return null;
            if (!HexLocalApiClient.TryGetProperty(root, "tentative", out var tentativeElement) || tentativeElement.ValueKind != JsonValueKind.String) return null;
            return new HexPartialEvent(stableElement.GetString() ?? string.Empty, tentativeElement.GetString() ?? string.Empty);
        }
        catch (JsonException)
        {
            // Unknown or malformed observations are skipped; the stream remains usable.
            return null;
        }
    }

    private async Task HeartbeatLoopAsync(CancellationToken ct)
    {
        try
        {
            while (true)
            {
                await Task.Delay(_options.HeartbeatInterval, ct).ConfigureAwait(false);
                try
                {
                    await SendHeartbeatAsync(ct).ConfigureAwait(false);
                }
                catch (HexLocalApiException ex)
                {
                    SignalEnded(ex.Code);
                    return;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception)
                {
                    SignalEnded("heartbeat-failed");
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Session ended, finished, cancelled or disposed.
        }
        catch (Exception)
        {
            SignalEnded("heartbeat-failed");
        }
    }

    private async Task SendHeartbeatAsync(CancellationToken heartbeatToken)
    {
        using var heartbeatCts = CancellationTokenSource.CreateLinkedTokenSource(heartbeatToken, _disposeCts.Token);
        heartbeatCts.CancelAfter(_options.HeartbeatTimeout);

        using var request = HexLocalApiClient.CreateRequest(HttpMethod.Post, new Uri(_baseUri, DictationPath("heartbeat")), _apiToken, _ownerToken, HexLocalApiClient.CreateEmptyContent());
        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, heartbeatCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (heartbeatToken.IsCancellationRequested)
        {
            throw new OperationCanceledException("The heartbeat was cancelled.", ex, heartbeatToken);
        }
        catch (OperationCanceledException) when (_disposeCts.IsCancellationRequested)
        {
            throw new HexLocalApiException("cancelled", "The dictation session was disposed.");
        }
        catch (OperationCanceledException)
        {
            throw HexLocalApiClient.TimeoutError("dictation heartbeat", _options.HeartbeatTimeout);
        }
        catch (HttpRequestException)
        {
            throw HexLocalApiClient.NetworkError("dictation heartbeat", _baseUri.Port);
        }
        catch (ObjectDisposedException)
        {
            throw new HexLocalApiException("disposed", "The dictation session was disposed.");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw await HexLocalApiClient.CreateStatusExceptionAsync(response, "dictation heartbeat", CancellationToken.None, _apiToken, _ownerToken).ConfigureAwait(false);
            }
        }
    }

    // ----- event channel and teardown -----

    private bool Publish(HexDictationEvent evt)
    {
        lock (_eventGate)
        {
            if (_ended) return false;
            _channel.Writer.TryWrite(evt);
            return true;
        }
    }

    private bool PublishEnded(string? errorCode)
    {
        lock (_eventGate)
        {
            if (_ended) return false;
            _ended = true;
            _channel.Writer.TryWrite(new HexSessionEndedEvent(errorCode));
            _channel.Writer.TryComplete();
            return true;
        }
    }

    private void SignalEnded(string? errorCode)
    {
        PublishEnded(errorCode);
        CancelHeartbeat();
        try { _sessionCts.Cancel(); } catch (ObjectDisposedException) { }
    }

    private void CancelHeartbeat()
    {
        try { _heartbeatCts.Cancel(); } catch (ObjectDisposedException) { }
    }

    private async Task StopBackgroundAsync()
    {
        CancelHeartbeat();
        try { _sessionCts.Cancel(); } catch (ObjectDisposedException) { }

        var tasks = new List<Task>(3);
        lock (_gate)
        {
            if (_levelsTask is not null) tasks.Add(_levelsTask);
            if (_partialsTask is not null) tasks.Add(_partialsTask);
            if (_heartbeatTask is not null) tasks.Add(_heartbeatTask);
        }
        if (tasks.Count == 0) return;

        try
        {
            await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
        }
        catch
        {
            // Bounded wait; a stuck socket must not wedge finish, cancel or dispose.
        }
    }

    private void DisposeSessionResources()
    {
        if (Interlocked.Exchange(ref _resourcesDisposed, 1) != 0) return;
        try { _sessionCts.Dispose(); } catch (ObjectDisposedException) { }
        try { _heartbeatCts.Dispose(); } catch (ObjectDisposedException) { }
        try { _disposeCts.Dispose(); } catch (ObjectDisposedException) { }
    }

    private string DictationPath(string action) => "dictations/" + Id.ToString(CultureInfo.InvariantCulture) + "/" + action;

    private TimeSpan AbortTimeout => _options.RequestTimeout < TimeSpan.FromSeconds(1) ? _options.RequestTimeout : TimeSpan.FromSeconds(1);
}

/// <summary>Incremental SSE line splitter over UTF-8 text. Handles LF, CRLF and lone CR, including split chunks.</summary>
internal sealed class HexSseLineReader : IDisposable
{
    private readonly StreamReader _reader;
    private readonly char[] _buffer = new char[4096];
    private readonly StringBuilder _line = new();
    private readonly int _maxLineLength;
    private int _pos;
    private int _len;
    private bool _eof;
    private bool _pendingCr;

    public HexSseLineReader(Stream stream, int maxLineLength)
    {
        _reader = new StreamReader(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), detectEncodingFromByteOrderMarks: true, bufferSize: 4096, leaveOpen: true);
        _maxLineLength = maxLineLength;
    }

    public async ValueTask<string?> ReadLineAsync(CancellationToken ct)
    {
        _line.Clear();

        if (_pendingCr)
        {
            _pendingCr = false;
            if (_pos >= _len && !_eof) await RefillAsync(ct).ConfigureAwait(false);
            if (_pos < _len && _buffer[_pos] == '\n') _pos++;
            if (_pos >= _len && _eof) return null;
        }

        while (true)
        {
            if (_pos >= _len)
            {
                if (_eof) return _line.Length > 0 ? _line.ToString() : null;
                await RefillAsync(ct).ConfigureAwait(false);
                if (_pos >= _len) return _line.Length > 0 ? _line.ToString() : null;
            }

            var c = _buffer[_pos++];
            if (c == '\n') return _line.ToString();
            if (c == '\r')
            {
                _pendingCr = true;
                return _line.ToString();
            }
            if (_line.Length >= _maxLineLength) throw new HexSseLineTooLongException();
            _line.Append(c);
        }
    }

    private async ValueTask RefillAsync(CancellationToken ct)
    {
        _len = await _reader.ReadAsync(_buffer.AsMemory(), ct).ConfigureAwait(false);
        _pos = 0;
        if (_len == 0) _eof = true;
    }

    public void Dispose() => _reader.Dispose();
}

internal sealed class HexSseLineTooLongException : Exception
{
    public HexSseLineTooLongException() : base("An SSE line exceeded the configured maximum length.") { }
}

/// <summary>Minimal SSE parser: collects data fields across lines and dispatches on a blank line.</summary>
internal sealed class HexSseParser
{
    private readonly StringBuilder _data = new();
    private bool _hasData;

    /// <summary>Feeds one line without its terminator. Returns the event payload when a blank line dispatches one.</summary>
    public string? ProcessLine(string line)
    {
        if (line.Length > 0 && line[0] == '\uFEFF') line = line.Substring(1);

        if (line.Length == 0)
        {
            if (!_hasData) return null;
            var payload = _data.ToString();
            _data.Clear();
            _hasData = false;
            return payload;
        }

        // Comment / keep-alive line.
        if (line[0] == ':') return null;

        var colon = line.IndexOf(':');
        string field;
        string value;
        if (colon < 0)
        {
            field = line;
            value = string.Empty;
        }
        else
        {
            field = line.Substring(0, colon);
            value = line.Substring(colon + 1);
            if (value.Length > 0 && value[0] == ' ') value = value.Substring(1);
        }

        if (field == "data")
        {
            if (_hasData) _data.Append('\n');
            _data.Append(value);
            _hasData = true;
        }
        // event, id and retry fields and unknown fields are ignored: dictation streams carry only data.
        return null;
    }
}
