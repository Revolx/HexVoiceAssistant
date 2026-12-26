using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using HexVoiceAssistant;
using Xunit;
using Xunit.Sdk;

namespace HexVoiceAssistant.Tests;

public class HexLocalApiClientTests
{
    private const string ApiToken = "hex_0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string OwnerToken = "hex_fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";
    private const long DictationId = 7;

    private static readonly HexLocalApiOptions TestOptions = new()
    {
        // 0.48: 400 ms was too tight for loaded CI (malformed-body/read cases intermittently reported timeout);
        // the explicit timeout test still overrides this to 120 ms.
        RequestTimeout = TimeSpan.FromMilliseconds(1500),
        StartTimeout = TimeSpan.FromMilliseconds(800),
        FinishTimeout = TimeSpan.FromMilliseconds(800),
        HeartbeatInterval = TimeSpan.FromSeconds(30),
        HeartbeatTimeout = TimeSpan.FromMilliseconds(400),
        MaxSseLineLength = 4096,
    };

    private static HexLocalApiOptions HeartbeatOptions => TestOptions with
    {
        HeartbeatInterval = TimeSpan.FromMilliseconds(40),
        HeartbeatTimeout = TimeSpan.FromMilliseconds(250),
    };

    private static string DictationPath(string action) => "/dictations/" + DictationId.ToString(CultureInfo.InvariantCulture) + "/" + action;

    // ----- discovery tests -----

    [Fact]
    public async Task GetCapabilities_MissingDiscoveryFile_ReportsDiscoveryNotFound()
    {
        using var discovery = new TempDiscovery();
        using var client = new HexLocalApiClient(discovery.FilePath);

        var ex = await Assert.ThrowsAsync<HexLocalApiException>(() => client.GetCapabilitiesAsync(CancellationToken.None));

        Assert.Equal("discovery-not-found", ex.Code);
        Assert.Null(ex.StatusCode);
        Assert.Contains(discovery.FilePath, ex.Message);
        Assert.DoesNotContain(ApiToken, ex.ToString());
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("[1, 2, 3]")]
    [InlineData("\"just a string\"")]
    [InlineData("null")]
    public async Task GetCapabilities_InvalidDiscoveryJson_ReportsDiscoveryInvalid(string json)
    {
        using var discovery = new TempDiscovery();
        discovery.Write(json);
        using var client = new HexLocalApiClient(discovery.FilePath);

        var ex = await Assert.ThrowsAsync<HexLocalApiException>(() => client.GetCapabilitiesAsync(CancellationToken.None));

        Assert.Equal("discovery-invalid", ex.Code);
        Assert.DoesNotContain(ApiToken, ex.ToString());
    }

    [Theory]
    [InlineData("{\"token\":\"TOKEN\",\"apiVersion\":\"2\",\"pid\":1}")]
    [InlineData("{\"port\":0,\"token\":\"TOKEN\",\"apiVersion\":\"2\",\"pid\":1}")]
    [InlineData("{\"port\":-1,\"token\":\"TOKEN\",\"apiVersion\":\"2\",\"pid\":1}")]
    [InlineData("{\"port\":65536,\"token\":\"TOKEN\",\"apiVersion\":\"2\",\"pid\":1}")]
    [InlineData("{\"port\":\"1234\",\"token\":\"TOKEN\",\"apiVersion\":\"2\",\"pid\":1}")]
    [InlineData("{\"port\":1234,\"apiVersion\":\"2\",\"pid\":1}")]
    [InlineData("{\"port\":1234,\"token\":\"\",\"apiVersion\":\"2\",\"pid\":1}")]
    [InlineData("{\"port\":1234,\"token\":\"   \",\"apiVersion\":\"2\",\"pid\":1}")]
    [InlineData("{\"port\":1234,\"token\":\"bad\\ntoken\",\"apiVersion\":\"2\",\"pid\":1}")]
    [InlineData("{\"port\":1234,\"token\":\"TOKEN\"}")]
    [InlineData("{\"port\":1234,\"token\":\"TOKEN\",\"apiVersion\":\"2\",\"pid\":-2}")]
    [InlineData("{\"port\":1234,\"token\":\"TOKEN\",\"apiVersion\":\"2\",\"pid\":\"abc\"}")]
    public async Task GetCapabilities_InvalidDiscoveryFields_ReportsDiscoveryInvalidWithoutToken(string json)
    {
        using var discovery = new TempDiscovery();
        var withToken = json.Replace("TOKEN", ApiToken);
        discovery.Write(withToken);
        using var client = new HexLocalApiClient(discovery.FilePath);

        var ex = await Assert.ThrowsAsync<HexLocalApiException>(() => client.GetCapabilitiesAsync(CancellationToken.None));

        Assert.Equal("discovery-invalid", ex.Code);
        Assert.DoesNotContain(ApiToken, ex.ToString());
        Assert.DoesNotContain(ApiToken, ex.Message);
    }

    [Theory]
    [InlineData("3")]
    [InlineData("3.0")]
    [InlineData("\"3\"")]
    [InlineData("\"two\"")]
    [InlineData("true")]
    [InlineData("null")]
    public async Task GetCapabilities_UnsupportedApiVersion_IsRejected(string versionJson)
    {
        using var discovery = new TempDiscovery();
        discovery.Write("{\"port\":1234,\"token\":\"" + ApiToken + "\",\"apiVersion\":" + versionJson + ",\"pid\":1}");
        using var client = new HexLocalApiClient(discovery.FilePath);

        var ex = await Assert.ThrowsAsync<HexLocalApiException>(() => client.GetCapabilitiesAsync(CancellationToken.None));

        Assert.Equal("unsupported-api-version", ex.Code);
        Assert.DoesNotContain(ApiToken, ex.ToString());
    }

    [Theory]
    [InlineData("\"2\"")]
    [InlineData("2")]
    public async Task GetCapabilities_AcceptsStringOrNumericApiVersion2(string versionJson)
    {
        await using var server = new FakeHexServer();
        server.OnJson("GET", "/capabilities", 200, "{\"serviceCapture\":true,\"dictationPartials\":true,\"streams\":true,\"control\":true}");
        using var discovery = new TempDiscovery();
        discovery.Write("{\"port\":" + server.Port + ",\"token\":\"" + ApiToken + "\",\"apiVersion\":" + versionJson + ",\"pid\":4242}");
        using var client = new HexLocalApiClient(discovery.FilePath, TestOptions);

        var capabilities = await client.GetCapabilitiesAsync(CancellationToken.None);

        Assert.True(capabilities.ServiceCapture);
        var request = Assert.Single(server.Requests);
        Assert.Equal("127.0.0.1:" + server.Port.ToString(CultureInfo.InvariantCulture), request.Header("Host"));
    }

    [Fact]
    public async Task GetCapabilities_MissingPid_IsAccepted()
    {
        await using var server = new FakeHexServer();
        server.OnJson("GET", "/capabilities", 200, "{\"serviceCapture\":true}");
        using var discovery = new TempDiscovery();
        discovery.Write("{\"port\":" + server.Port + ",\"token\":\"" + ApiToken + "\",\"apiVersion\":\"2\"}");
        using var client = new HexLocalApiClient(discovery.FilePath, TestOptions);

        var capabilities = await client.GetCapabilitiesAsync(CancellationToken.None);

        Assert.True(capabilities.ServiceCapture);
        Assert.False(capabilities.DictationPartials);
        Assert.False(capabilities.Streams);
        Assert.False(capabilities.Control);
    }

    [Fact]
    public async Task Discovery_IgnoresHostAndUrlFields_AndAlwaysUsesLoopback()
    {
        await using var server = new FakeHexServer();
        server.OnJson("GET", "/capabilities", 200, "{\"serviceCapture\":true}");
        using var discovery = new TempDiscovery();
        discovery.Write(
            "{\"port\":" + server.Port + ",\"token\":\"" + ApiToken + "\",\"apiVersion\":\"2\",\"pid\":4242," +
            "\"host\":\"example.invalid\",\"url\":\"http://example.invalid:1/\",\"baseUrl\":\"http://example.invalid:1\",}");
        // The trailing comma is tolerated; the host/url fields must never be used for the request or the token.
        using var client = new HexLocalApiClient(discovery.FilePath, TestOptions);

        var capabilities = await client.GetCapabilitiesAsync(CancellationToken.None);

        Assert.True(capabilities.ServiceCapture);
        var request = Assert.Single(server.Requests);
        Assert.Equal("GET", request.Method);
        Assert.Equal("/capabilities", request.Path);
        Assert.Equal("127.0.0.1:" + server.Port.ToString(CultureInfo.InvariantCulture), request.Header("Host"));
        Assert.Equal("Bearer " + ApiToken, request.Header("Authorization"));
    }

    [Fact]
    public async Task GetCapabilities_DiscoveryPathPointingAtDirectory_ReportsDiscoveryUnreadable()
    {
        using var discovery = new TempDiscovery();
        using var client = new HexLocalApiClient(discovery.Directory);

        var ex = await Assert.ThrowsAsync<HexLocalApiException>(() => client.GetCapabilitiesAsync(CancellationToken.None));

        Assert.Equal("discovery-unreadable", ex.Code);
    }

    [Fact]
    public void Constructor_ExplicitDiscoveryPath_IsResolvedAndExposed()
    {
        using var discovery = new TempDiscovery();
        using var client = new HexLocalApiClient(discovery.FilePath);

        Assert.Equal(Path.GetFullPath(discovery.FilePath), client.DiscoveryPath);
    }

    [Fact]
    public async Task GetCapabilities_Timeout_ReportsTimeoutCode()
    {
        await using var server = new FakeHexServer();
        server.On("GET", "/capabilities", async (req, conn, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
            await conn.WriteJsonAsync(200, "{\"serviceCapture\":true}", ct);
        });
        using var discovery = new TempDiscovery();
        discovery.Write(DiscoveryJson(server.Port));
        using var client = new HexLocalApiClient(discovery.FilePath, TestOptions with { RequestTimeout = TimeSpan.FromMilliseconds(120) });

        var stopwatch = Stopwatch.StartNew();
        var ex = await Assert.ThrowsAsync<HexLocalApiException>(() => client.GetCapabilitiesAsync(CancellationToken.None));

        Assert.Equal("timeout", ex.Code);
        Assert.Null(ex.StatusCode);
        Assert.DoesNotContain(ApiToken, ex.ToString());
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(3), "Timeout took too long: " + stopwatch.Elapsed);
    }

    [Fact]
    public async Task GetCapabilities_CallerCancellation_PropagatesOperationCanceled()
    {
        await using var server = new FakeHexServer();
        server.On("GET", "/capabilities", async (req, conn, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
        });
        using var discovery = new TempDiscovery();
        discovery.Write(DiscoveryJson(server.Port));
        using var client = new HexLocalApiClient(discovery.FilePath, TestOptions);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(80));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetCapabilitiesAsync(cts.Token));
    }

    [Fact]
    public async Task GetCapabilities_ConnectionRefused_ReportsUnreachableError()
    {
        int closedPort;
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            closedPort = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
        }
        using var discovery = new TempDiscovery();
        discovery.Write(DiscoveryJson(closedPort));
        using var client = new HexLocalApiClient(discovery.FilePath, TestOptions);

        var ex = await Assert.ThrowsAsync<HexLocalApiException>(() => client.GetCapabilitiesAsync(CancellationToken.None));

        // Windows loopback may report a refused connection as a timeout before the OS fails the connect.
        Assert.True(ex.Code is "network-error" or "timeout", "Unexpected error code: " + ex.Code);
        Assert.DoesNotContain(ApiToken, ex.ToString());
    }

    // ----- capabilities tests -----

    [Fact]
    public async Task GetCapabilities_ParsesCamelCaseFieldsAndSendsBearerToken()
    {
        await using var server = new FakeHexServer();
        server.OnJson(
            "GET",
            "/capabilities",
            200,
            "{\"audioFormats\":[\"audio/wav\"],\"partialTranscripts\":false,\"serviceCapture\":true,\"dictationPartials\":true," +
            "\"streams\":false,\"outputProcessing\":false,\"developerControl\":false,\"control\":true}");
        using var discovery = new TempDiscovery();
        discovery.Write(DiscoveryJson(server.Port));
        using var client = new HexLocalApiClient(discovery.FilePath, TestOptions);

        var capabilities = await client.GetCapabilitiesAsync(CancellationToken.None);

        Assert.Equal(new HexApiCapabilities(ServiceCapture: true, DictationPartials: true, Streams: false, Control: true), capabilities);
        var request = Assert.Single(server.Requests);
        Assert.Equal("GET", request.Method);
        Assert.Equal("/capabilities", request.Path);
        Assert.Equal("Bearer " + ApiToken, request.Header("Authorization"));
        Assert.Null(request.Header("X-Hex-Dictation-Token"));
        Assert.Equal("127.0.0.1:" + server.Port.ToString(CultureInfo.InvariantCulture), request.Header("Host"));
        Assert.Null(request.Header("Proxy-Connection"));
    }

    [Fact]
    public async Task GetCapabilities_NonBooleanField_ReportsInvalidResponse()
    {
        await using var server = new FakeHexServer();
        server.OnJson("GET", "/capabilities", 200, "{\"serviceCapture\":\"yes\"}");
        using var discovery = new TempDiscovery();
        discovery.Write(DiscoveryJson(server.Port));
        using var client = new HexLocalApiClient(discovery.FilePath, TestOptions);

        var ex = await Assert.ThrowsAsync<HexLocalApiException>(() => client.GetCapabilitiesAsync(CancellationToken.None));

        Assert.Equal("invalid-response", ex.Code);
        Assert.DoesNotContain(ApiToken, ex.ToString());
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[true]")]
    [InlineData("\"capabilities\"")]
    public async Task GetCapabilities_MalformedBody_ReportsInvalidResponse(string body)
    {
        await using var server = new FakeHexServer();
        server.OnRaw("GET", "/capabilities", 200, "application/json", body);
        using var discovery = new TempDiscovery();
        discovery.Write(DiscoveryJson(server.Port));
        using var client = new HexLocalApiClient(discovery.FilePath, TestOptions);

        var ex = await Assert.ThrowsAsync<HexLocalApiException>(() => client.GetCapabilitiesAsync(CancellationToken.None));

        Assert.Equal("invalid-response", ex.Code);
        Assert.DoesNotContain(ApiToken, ex.ToString());
    }

    [Fact]
    public async Task GetCapabilities_Empty401_ReportsUnauthorizedWithoutToken()
    {
        await using var server = new FakeHexServer();
        server.OnRaw("GET", "/capabilities", 401, null, string.Empty);
        using var discovery = new TempDiscovery();
        discovery.Write(DiscoveryJson(server.Port));
        using var client = new HexLocalApiClient(discovery.FilePath, TestOptions);

        var ex = await Assert.ThrowsAsync<HexLocalApiException>(() => client.GetCapabilitiesAsync(CancellationToken.None));

        Assert.Equal("unauthorized", ex.Code);
        Assert.Equal(401, ex.StatusCode);
        Assert.Contains("401", ex.Message);
        Assert.DoesNotContain(ApiToken, ex.ToString());
    }

    // ----- temp discovery -----

    private static string DiscoveryJson(int port, string? apiVersion = "\"2\"", int? pid = 4242, string? token = null)
    {
        var builder = new StringBuilder();
        builder.Append("{\"port\":").Append(port.ToString(CultureInfo.InvariantCulture));
        builder.Append(",\"token\":\"").Append(token ?? ApiToken).Append('"');
        builder.Append(",\"apiVersion\":").Append(apiVersion ?? "\"2\"");
        if (pid is not null) builder.Append(",\"pid\":").Append(pid.Value.ToString(CultureInfo.InvariantCulture));
        builder.Append('}');
        return builder.ToString();
    }

    private static HexLocalApiClient CreateClient(TempDiscovery discovery, HexLocalApiOptions? options = null)
        => new(discovery.FilePath, options ?? TestOptions);

    private static TaskCompletionSource NewGate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static async Task WaitGateAsync(TaskCompletionSource gate, CancellationToken ct) => await gate.Task.WaitAsync(ct).ConfigureAwait(false);

    private static async Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout, string message)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline) throw new XunitException(message);
            await Task.Delay(10).ConfigureAwait(false);
        }
    }

    private static async Task<HexDictationEvent> ReadEventAsync(IHexDictationSession session, TimeSpan? timeout = null)
    {
        using var cts = new CancellationTokenSource(timeout ?? TimeSpan.FromSeconds(5));
        try
        {
            if (!await session.Events.WaitToReadAsync(cts.Token).ConfigureAwait(false))
            {
                throw new XunitException("Dictation event channel completed unexpectedly.");
            }
            if (!session.Events.TryRead(out var evt) || evt is null)
            {
                throw new XunitException("Could not read a dictation event after WaitToReadAsync succeeded.");
            }
            return evt;
        }
        catch (OperationCanceledException)
        {
            throw new XunitException("Timed out waiting for a dictation event.");
        }
    }

    private static async Task<List<HexDictationEvent>> ReadEventsUntilAsync(IHexDictationSession session, Func<List<HexDictationEvent>, bool> done, TimeSpan? timeout = null)
    {
        var events = new List<HexDictationEvent>();
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(5));
        while (!done(events))
        {
            var remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                throw new XunitException("Timed out reading dictation events; saw: " + string.Join(", ", events.Select(e => e.GetType().Name)));
            }
            using var cts = new CancellationTokenSource(remaining);
            bool available;
            try
            {
                available = await session.Events.WaitToReadAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw new XunitException("Timed out reading dictation events; saw: " + string.Join(", ", events.Select(e => e.GetType().Name)));
            }
            if (!available)
            {
                throw new XunitException("Dictation event channel completed before the expected events arrived; saw: " + string.Join(", ", events.Select(e => e.GetType().Name)));
            }
            while (session.Events.TryRead(out var evt)) events.Add(evt);
        }
        return events;
    }

    private static async Task<List<HexDictationEvent>> ReadUntilEndedAsync(IHexDictationSession session, TimeSpan? timeout = null)
    {
        var events = await ReadEventsUntilAsync(session, list => list.OfType<HexSessionEndedEvent>().Any(), timeout).ConfigureAwait(false);
        var ended = events.OfType<HexSessionEndedEvent>().ToList();
        if (ended.Count != 1) throw new XunitException("Expected exactly one HexSessionEndedEvent, saw " + ended.Count.ToString(CultureInfo.InvariantCulture) + ".");
        if (!ReferenceEquals(events[^1], ended[0])) throw new XunitException("HexSessionEndedEvent was not the last event.");
        return events;
    }

    private static async Task AssertChannelCompletedAsync(IHexDictationSession session)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try
        {
            while (await session.Events.WaitToReadAsync(cts.Token).ConfigureAwait(false))
            {
                while (session.Events.TryRead(out _)) { }
            }
        }
        catch (OperationCanceledException)
        {
            throw new XunitException("The dictation event channel did not complete.");
        }
    }

    // ----- test infrastructure -----

    private sealed class TempDiscovery : IDisposable
    {
        public string Directory { get; }
        public string FilePath { get; }

        public TempDiscovery()
        {
            Directory = Path.Combine(Path.GetTempPath(), "hexvoice-localapi-tests-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(Directory);
            FilePath = Path.Combine(Directory, "local-api.json");
        }

        public void Write(string json) => File.WriteAllText(FilePath, json, new UTF8Encoding(false));

        public void Dispose()
        {
            try { System.IO.Directory.Delete(Directory, recursive: true); }
            catch { }
        }
    }
}

internal sealed record FakeRequest(string Method, string Path, IReadOnlyDictionary<string, string> Headers, byte[] Body)
{
    public string BodyText => Encoding.UTF8.GetString(Body);

    public string? Header(string name) => Headers.TryGetValue(name, out var value) ? value : null;
}

internal sealed class FakeConnection
{
    private readonly NetworkStream _stream;

    public FakeConnection(NetworkStream stream)
    {
        _stream = stream;
    }

    public Task WriteJsonAsync(int status, string json, CancellationToken ct = default)
        => WriteRawAsync(status, "application/json", json, ct);

    public Task WriteEmptyAsync(int status, CancellationToken ct = default)
        => WriteRawAsync(status, null, string.Empty, ct);

    public async Task WriteRawAsync(int status, string? contentType, string body, CancellationToken ct = default)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        var builder = new StringBuilder();
        builder.Append("HTTP/1.1 ").Append(status.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(Reason(status)).Append("\r\n");
        if (contentType is not null) builder.Append("Content-Type: ").Append(contentType).Append("\r\n");
        builder.Append("Content-Length: ").Append(bytes.Length.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
        builder.Append("Cache-Control: no-store\r\n");
        builder.Append("Connection: close\r\n\r\n");
        await _stream.WriteAsync(Encoding.ASCII.GetBytes(builder.ToString()), ct).ConfigureAwait(false);
        if (bytes.Length > 0) await _stream.WriteAsync(bytes, ct).ConfigureAwait(false);
        await _stream.FlushAsync(ct).ConfigureAwait(false);
    }

    public async Task StartSseAsync(CancellationToken ct = default)
    {
        const string headers = "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nCache-Control: no-store\r\nConnection: close\r\nX-Content-Type-Options: nosniff\r\n\r\n";
        await _stream.WriteAsync(Encoding.ASCII.GetBytes(headers), ct).ConfigureAwait(false);
        await _stream.FlushAsync(ct).ConfigureAwait(false);
    }

    public async Task WriteSseRawAsync(string text, CancellationToken ct = default)
    {
        await _stream.WriteAsync(Encoding.UTF8.GetBytes(text), ct).ConfigureAwait(false);
        await _stream.FlushAsync(ct).ConfigureAwait(false);
    }

    public Task WriteSseEventAsync(string json, CancellationToken ct = default) => WriteSseRawAsync("data: " + json + "\n\n", ct);

    private static string Reason(int status) => status switch
    {
        200 => "OK",
        201 => "Created",
        204 => "No Content",
        400 => "Bad Request",
        401 => "Unauthorized",
        403 => "Forbidden",
        404 => "Not Found",
        409 => "Conflict",
        500 => "Internal Server Error",
        503 => "Service Unavailable",
        504 => "Gateway Timeout",
        _ => "Status",
    };
}

internal sealed class FakeHexServer : IAsyncDisposable
{
    private delegate Task Handler(FakeRequest request, FakeConnection connection, CancellationToken ct);

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _acceptLoop;
    private readonly ConcurrentQueue<FakeRequest> _requests = new();
    private readonly ConcurrentDictionary<string, Handler> _handlers = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<int, Task> _connections = new();
    private readonly ConcurrentQueue<Exception> _errors = new();
    private int _nextConnectionId;

    public FakeHexServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _acceptLoop = Task.Run(AcceptLoopAsync);
    }

    public int Port { get; }

    public IReadOnlyList<FakeRequest> Requests => _requests.ToArray();

    public IReadOnlyList<Exception> Errors => _errors.ToArray();

    public void On(string method, string path, Func<FakeRequest, FakeConnection, CancellationToken, Task> handler)
    {
        _handlers[method + " " + path] = (request, connection, ct) => handler(request, connection, ct);
    }

    public void OnJson(string method, string path, int status, string json)
    {
        _handlers[method + " " + path] = (_, connection, ct) => connection.WriteJsonAsync(status, json, ct);
    }

    public void OnEmpty(string method, string path, int status)
    {
        _handlers[method + " " + path] = (_, connection, ct) => connection.WriteEmptyAsync(status, ct);
    }

    public void OnRaw(string method, string path, int status, string? contentType, string body)
    {
        _handlers[method + " " + path] = (_, connection, ct) => connection.WriteRawAsync(status, contentType, body, ct);
    }

    public int CountRequests(string method, string path)
    {
        var count = 0;
        foreach (var request in _requests)
        {
            if (request.Method == method && request.Path == path) count++;
        }
        return count;
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        try { _listener.Stop(); } catch { }
        try { await _acceptLoop.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); } catch { }
        var pending = _connections.Values.ToArray();
        if (pending.Length > 0)
        {
            try { await Task.WhenAll(pending).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); } catch { }
        }
        _cts.Dispose();
    }

    private async Task AcceptLoopAsync()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync(_cts.Token).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException)
                {
                    break;
                }

                var id = Interlocked.Increment(ref _nextConnectionId);
                var task = HandleClientAsync(client, _cts.Token);
                _connections[id] = task;
                _ = task.ContinueWith(
                    completedTask =>
                    {
                        _ = completedTask.Exception;
                        _connections.TryRemove(id, out var _);
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }
        }
        catch (Exception ex)
        {
            _errors.Enqueue(ex);
        }
    }

    private async Task HandleClientAsync(TcpClient tcpClient, CancellationToken ct)
    {
        using (tcpClient)
        {
            try
            {
                tcpClient.NoDelay = true;
                var stream = tcpClient.GetStream();
                FakeRequest request;
                try
                {
                    request = await ReadRequestAsync(stream, ct).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or OperationCanceledException or EndOfStreamException or SocketException or ObjectDisposedException)
                {
                    return;
                }

                _requests.Enqueue(request);
                var connection = new FakeConnection(stream);
                try
                {
                    if (_handlers.TryGetValue(request.Method + " " + request.Path, out var handler))
                    {
                        await handler(request, connection, ct).ConfigureAwait(false);
                    }
                    else
                    {
                        await connection.WriteJsonAsync(404, "{\"code\":\"not_found\"}", ct).ConfigureAwait(false);
                    }
                }
                catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException or SocketException)
                {
                    // The client disconnected or the server is shutting down.
                }
                catch (Exception ex)
                {
                    _errors.Enqueue(ex);
                }
            }
            catch (Exception ex)
            {
                _errors.Enqueue(ex);
            }
        }
    }

    private static async Task<FakeRequest> ReadRequestAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[8192];
        using var headerBuffer = new MemoryStream();
        var headerEnd = -1;
        while (headerEnd < 0)
        {
            var read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false);
            if (read == 0) throw new EndOfStreamException();
            headerBuffer.Write(buffer, 0, read);
            if (headerBuffer.Length > 128 * 1024) throw new InvalidDataException("Request headers are too large.");
            headerEnd = FindHeaderEnd(headerBuffer.GetBuffer(), (int)headerBuffer.Length);
        }

        var raw = headerBuffer.ToArray();
        var headerText = Encoding.ASCII.GetString(raw, 0, headerEnd);
        var lines = headerText.Split("\r\n", StringSplitOptions.None);
        var requestLine = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (requestLine.Length < 2) throw new InvalidDataException("Malformed request line.");
        var method = requestLine[0];
        var target = requestLine[1];
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 1; i < lines.Length; i++)
        {
            var colon = lines[i].IndexOf(':');
            if (colon <= 0) continue;
            headers[lines[i][..colon].Trim()] = lines[i][(colon + 1)..].Trim();
        }

        var contentLength = 0;
        if (headers.TryGetValue("Content-Length", out var lengthHeader))
        {
            if (!int.TryParse(lengthHeader, NumberStyles.None, CultureInfo.InvariantCulture, out contentLength) || contentLength < 0)
            {
                throw new InvalidDataException("Invalid Content-Length.");
            }
        }

        var body = new byte[contentLength];
        var already = Math.Min(raw.Length - (headerEnd + 4), contentLength);
        if (already > 0) Array.Copy(raw, headerEnd + 4, body, 0, already);
        var offset = already;
        while (offset < contentLength)
        {
            var read = await stream.ReadAsync(body.AsMemory(offset), ct).ConfigureAwait(false);
            if (read == 0) throw new EndOfStreamException();
            offset += read;
        }

        return new FakeRequest(method, target, headers, body);
    }

    private static int FindHeaderEnd(byte[] data, int length)
    {
        for (var i = 0; i + 3 < length; i++)
        {
            if (data[i] == (byte)'\r' && data[i + 1] == (byte)'\n' && data[i + 2] == (byte)'\r' && data[i + 3] == (byte)'\n')
            {
                return i;
            }
        }
        return -1;
    }
}
