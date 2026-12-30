// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Security.Claims;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Verifies WebSocket adaptation, authentication and current operation grants.</summary>
public sealed class DatabaseLinkWebSocketTests
{
    /// <summary>Test connection deadline.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Authenticated fixture identity.</summary>
    private const string BrowserIdentity = "browser-user";

    /// <summary>Registered constant query.</summary>
    private const string ConstantQuery = "SELECT 1 AS id";

    /// <summary>Answer of the constant query.</summary>
    private const string ConstantRows = "[{\"id\":1}]";

    /// <summary>Message of a failed upgrade.</summary>
    private const string FailedUpgrade = "Connection failed.";

    /// <summary>Loopback endpoint used by URI policy and cancellation checks.</summary>
    private const string LoopbackEndpoint = "ws://localhost/link";

    /// <summary>Trusted browser application origin.</summary>
    private const string ApplicationOrigin = "https://app.example.com";

    /// <summary>Reactive V1 acknowledgement.</summary>
    private static readonly byte[] Accepted = [0, 1];

    /// <summary>Rejects insecure remote endpoints and credentials before connecting.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsUnsafeEndpoints()
    {
        await Assert.That(static () => DatabaseLinkClient.ValidateWebSocketEndpoint(null!, false)).Throws<ArgumentNullException>();
        await Assert.That(static () => DatabaseLinkClient.ValidateWebSocketEndpoint(new("/link", UriKind.Relative), false)).Throws<ArgumentException>();
        await Assert.That(static () => DatabaseLinkClient.ValidateWebSocketEndpoint(new("wss://example.com/link#secret"), false)).Throws<ArgumentException>();
        await Assert.That(static () => DatabaseLinkClient.ValidateWebSocketEndpoint(new("ws://example.com/link"), true)).Throws<ArgumentException>();
        await Assert.That(static () => DatabaseLinkClient.ValidateWebSocketEndpoint(new(LoopbackEndpoint), false)).Throws<ArgumentException>();
        await Assert.That(static () => DatabaseLinkClient.ValidateWebSocketEndpoint(new("wss://example.com/link?token=secret"), false)).Throws<ArgumentException>();
        await Assert.That(static () => DatabaseLinkClient.ValidateWebSocketEndpoint(new("wss://user:secret@example.com/link"), false)).Throws<ArgumentException>();
        DatabaseLinkClient.ValidateWebSocketEndpoint(new("wss://example.com/link"), false);
        DatabaseLinkClient.ValidateWebSocketEndpoint(new(LoopbackEndpoint), true);
    }

    /// <summary>Matches exact canonical origins while retaining scheme and port restrictions.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ValidatesBrowserOrigins()
    {
        Uri[] allowed = [new(ApplicationOrigin), new("http://localhost:8080")];
        DatabaseLinkServer.ValidateWebSocketOrigin("https://APP.EXAMPLE.COM:443", allowed);
        DatabaseLinkServer.ValidateWebSocketOrigin("https://app.example.com/", allowed);
        DatabaseLinkServer.ValidateWebSocketOrigin("http://localhost:8080", allowed);
        foreach (var origin in new[]
        {
            null, "null", "relative", "https://other.example.com", "http://app.example.com", "https://app.example.com:8443",
            "https://app.example.com/path", "https://app.example.com/path/..", " https://app.example.com", "https://app.example.com\\",
            "https://user@app.example.com", "https://app.example.com?q=1", "https://app.example.com#fragment", "wss://app.example.com",
        })
        {
            await Assert.That(() => DatabaseLinkServer.ValidateWebSocketOrigin(origin, allowed)).Throws<UnauthorizedAccessException>();
        }

        await Assert.That(static () => DatabaseLinkServer.ValidateWebSocketOrigin(ApplicationOrigin, [])).Throws<UnauthorizedAccessException>();
        await Assert.That(static () => DatabaseLinkServer.ValidateWebSocketOrigin(ApplicationOrigin, null!)).Throws<ArgumentNullException>();
        foreach (var invalid in new Uri[]
        {
            null!, new("relative", UriKind.Relative), new("ftp://example.com"), new("https://user@example.com"),
            new("https://example.com/path"), new("https://example.com?q=1"), new("https://example.com#fragment"),
        })
        {
            await Assert.That(() => DatabaseLinkServer.ValidateWebSocketOrigin(ApplicationOrigin, [invalid])).Throws<ArgumentException>();
        }
    }

    /// <summary>Rejects a disallowed Origin before reading the accepted socket and relinquishes its resources.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task OriginAwareSessionOwnsRejectedSocket()
    {
        var endpoint = new DatabaseLinkServer(new Database(), new Dictionary<string, string>(), new Dictionary<string, string>());
        using var socket = new ScriptedWebSocket();
        await Assert.That(async () => await endpoint.ServeWebSocketAsync(
            socket,
            new(),
            "https://other.example.com",
            [new(ApplicationOrigin)],
            CancellationToken.None)).Throws<UnauthorizedAccessException>();
        await Assert.That(socket.Aborted).IsTrue();
        await Assert.That(socket.Disposed).IsTrue();
        await Assert.That(async () => await endpoint.ServeWebSocketAsync(null!, new(), null, [], CancellationToken.None)).Throws<ArgumentNullException>();
        using var allowedSocket = new ScriptedWebSocket();
        await Assert.That(async () => await endpoint.ServeWebSocketAsync(
            allowedSocket,
            new(),
            ApplicationOrigin,
            [new(ApplicationOrigin)],
            CancellationToken.None)).Throws<UnauthorizedAccessException>();
        await Assert.That(allowedSocket.Disposed).IsTrue();
    }

    /// <summary>Requires both authentication and a usable name from the trusted HTTP identity.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsMissingOrUnauthenticatedNames()
    {
        var endpoint = new DatabaseLinkServer(new Database(), new Dictionary<string, string>(), new Dictionary<string, string>());
        foreach (var identity in new ClaimsIdentity[] { new(), new([new Claim(ClaimTypes.Name, BrowserIdentity)]), new([], "host"), new([new Claim(ClaimTypes.Name, " ")], "host") })
        {
            using var socket = new ScriptedWebSocket();
            await Assert.That(async () => await endpoint.ServeWebSocketAsync(socket, new(identity), CancellationToken.None)).Throws<UnauthorizedAccessException>();
            await Assert.That(socket.Disposed).IsTrue();
        }

        using var nullPrincipalSocket = new ScriptedWebSocket();
        await Assert.That(async () => await endpoint.ServeWebSocketAsync(nullPrincipalSocket, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(nullPrincipalSocket.Disposed).IsTrue();
        await Assert.That(async () => await endpoint.ServeWebSocketAsync(null!, new(), CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Resets fragmented-message accounting at the exact limit and treats peer close as EOF.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EnforcesFragmentedMessageLimitAndClose()
    {
        const int maximum = DatabaseLinkFrame.MaximumLength + sizeof(int);
        var buffer = new byte[maximum];
        using var socket = new ScriptedWebSocket();
        socket.Receives.Enqueue(new(0, WebSocketMessageType.Binary, false));
        socket.Receives.Enqueue(new(maximum, WebSocketMessageType.Binary, true));
        socket.Receives.Enqueue(new(1, WebSocketMessageType.Binary, true));
        socket.Receives.Enqueue(new(0, WebSocketMessageType.Close, true));
        await using var stream = new DatabaseLinkWebSocketStream(socket);
        await Assert.That(await stream.ReadAsync(buffer)).IsEqualTo(maximum);
        await Assert.That(await stream.ReadAsync(buffer)).IsEqualTo(1);
        await Assert.That(await stream.ReadAsync(buffer)).IsEqualTo(0);
        await stream.WriteAsync(buffer);
        await Assert.That(socket.SentLength).IsEqualTo(maximum);
        await Assert.That(socket.SentType).IsEqualTo(WebSocketMessageType.Binary);
        await Assert.That(socket.SentEndOfMessage).IsTrue();
        socket.Receives.Enqueue(new(maximum, WebSocketMessageType.Binary, false));
        socket.Receives.Enqueue(new(1, WebSocketMessageType.Binary, true));
        await Assert.That(await stream.ReadAsync(buffer)).IsEqualTo(maximum);
        await Assert.That(async () => await stream.ReadAsync(buffer)).Throws<InvalidDataException>();
    }

    /// <summary>Wraps transport errors consistently and propagates cancellation to receive and send.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PropagatesStreamErrorsAndCancellation()
    {
        using var socket = new ScriptedWebSocket { Failure = new() };
        await using var stream = new DatabaseLinkWebSocketStream(socket);
        await Assert.That(async () => await stream.ReadAsync(new byte[1])).Throws<IOException>();
        await Assert.That(async () => await stream.WriteAsync(new byte[1])).Throws<IOException>();
        socket.Failure = null;
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await stream.ReadAsync(new byte[1], cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(async () => await stream.WriteAsync(new byte[1], cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Rejects anonymous identity before reading protocol bytes.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsAnonymousPrincipal()
    {
        var endpoint = new DatabaseLinkServer(new Database(), new Dictionary<string, string>(), new Dictionary<string, string>());
        using var socket = new ClientWebSocket();
        await Assert.That(async () => await endpoint.ServeWebSocketAsync(socket, new(), CancellationToken.None)).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Uses existing operations and snapshot decoding while checking grants after revocation.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MultiplexesOperationsAndWatchWithRevocation()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE websocket_items (id INTEGER PRIMARY KEY)", deadline.Token);
        var allowed = true;
        var endpoint = new DatabaseLinkServer(
            database,
            new Dictionary<string, string> { ["read"] = "SELECT id FROM websocket_items" },
            new Dictionary<string, string> { ["write"] = "INSERT INTO websocket_items VALUES (1)" },
            (identity, _, _) => ValueTask.FromResult(identity == BrowserIdentity && Volatile.Read(ref allowed)),
            ["read"]);
        await using var host = new Loopback(endpoint);
        await using var client = await host.ConnectAsync(deadline.Token);
        await using var watch = client.WatchQueryAsync("read", deadline.Token).GetAsyncEnumerator(deadline.Token);
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        await Assert.That(watch.Current.Rows.Length).IsEqualTo(0);
        await Assert.That(Encoding.UTF8.GetString(await client.ExecuteAsync("write", deadline.Token))).IsEqualTo("1");
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        await Assert.That(watch.Current.Rows.Length).IsEqualTo(1);
        await Assert.That(watch.Current.Version).IsEqualTo(database.Current.Version);
        await Assert.That(async () => await client.ExecuteAsync("unregistered", deadline.Token)).Throws<UnauthorizedAccessException>();
        Volatile.Write(ref allowed, false);
        await Assert.That(async () => await client.ExecuteAsync("read", deadline.Token)).Throws<UnauthorizedAccessException>();
        _ = await database.ExecuteSqlAsync("DELETE FROM websocket_items", deadline.Token);
        await Assert.That(async () => await watch.MoveNextAsync()).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Restores a WebSocket watch with a fresh snapshot after transport loss.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReconnectsWebSocketWatch()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE websocket_items (id INTEGER PRIMARY KEY)", deadline.Token);
        var endpoint = new DatabaseLinkServer(
            database,
            new Dictionary<string, string> { ["read"] = "SELECT id FROM websocket_items" },
            new Dictionary<string, string>(),
            static (_, _, _) => ValueTask.FromResult(true),
            ["read"]);
        await using var host = new Loopback(endpoint);
        await using var link = new ReconnectingDatabaseLink(host.ConnectAsync);
        await using var watch = link.WatchQueryAsync("read", deadline.Token).GetAsyncEnumerator(deadline.Token);
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        await Assert.That(watch.Current.Rows.Length).IsEqualTo(0);
        host.Disconnect();
        _ = await database.ExecuteSqlAsync("INSERT INTO websocket_items VALUES (1)", deadline.Token);
        do
        {
            await Assert.That(await watch.MoveNextAsync()).IsTrue();
        }
        while (watch.Current.Version < database.Current.Version);

        await Assert.That(watch.Current.Rows.Length).IsEqualTo(1);
        await Assert.That(watch.Current.Version).IsEqualTo(database.Current.Version);
    }

    /// <summary>Rejects text messages instead of treating them as V1 bytes.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsTextMessages()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var endpoint = new DatabaseLinkServer(new Database(), new Dictionary<string, string>(), new Dictionary<string, string>());
        await using var host = new Loopback(endpoint);
        using var socket = await host.ConnectSocketAsync(deadline.Token);
        await socket.SendAsync("invalid"u8.ToArray().AsMemory(), WebSocketMessageType.Text, true, deadline.Token);
        var completion = host.TakeCompletion();
        await Assert.That(async () => await completion.WaitAsync(deadline.Token)).Throws<InvalidDataException>();
    }

    /// <summary>Reassembles WebSocket fragments while retaining the existing V1 length prefix.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task NegotiatesAcrossBinaryFragments()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var endpoint = new DatabaseLinkServer(new Database(), new Dictionary<string, string>(), new Dictionary<string, string>());
        await using var host = new Loopback(endpoint);
        var socket = await host.ConnectSocketAsync(deadline.Token);
        await using var stream = new DatabaseLinkWebSocketStream(socket);
        await using var encoded = new MemoryStream();
        await DatabaseLinkFrame.WriteAsync(encoded, DatabaseLinkFrame.Request("reactivedb.subscribe"), deadline.Token);
        var bytes = encoded.ToArray();
        await socket.SendAsync(bytes.AsMemory(0, 1), WebSocketMessageType.Binary, false, deadline.Token);
        await socket.SendAsync(bytes.AsMemory(1), WebSocketMessageType.Binary, true, deadline.Token);
        var accepted = await DatabaseLinkFrame.ReadAsync(stream, DatabaseLinkFrame.MaximumLength, deadline.Token);
        await Assert.That(accepted.SequenceEqual(Accepted)).IsTrue();
    }

    /// <summary>Exposes asynchronous duplex capability while rejecting seek and synchronous IO.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EnforcesStreamContract()
    {
        await using var stream = new DatabaseLinkWebSocketStream(new ClientWebSocket());
        await Assert.That(stream.CanRead).IsTrue();
        await Assert.That(stream.CanWrite).IsTrue();
        await Assert.That(stream.CanSeek).IsFalse();
        await Assert.That(() => stream.Length).Throws<NotSupportedException>();
        await Assert.That(() => stream.Position).Throws<NotSupportedException>();
        await Assert.That(() => stream.Position = 0).Throws<NotSupportedException>();
        await Assert.That(() => stream.Seek(0, SeekOrigin.Begin)).Throws<NotSupportedException>();
        await Assert.That(() => stream.SetLength(0)).Throws<NotSupportedException>();
        await Assert.That(() => stream.Read([], 0, 0)).Throws<NotSupportedException>();
        await Assert.That(() => stream.Write([], 0, 0)).Throws<NotSupportedException>();
        await Assert.That(await stream.ReadAsync(Memory<byte>.Empty)).IsEqualTo(0);
        await Assert.That(async () => await stream.WriteAsync(new byte[DatabaseLinkFrame.MaximumLength + sizeof(int) + 1])).Throws<InvalidDataException>();
        await stream.FlushAsync(CancellationToken.None);
        FlushSynchronously(stream);
    }

    /// <summary>Rejects a host-supplied authenticated identity if its socket is not open.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsClosedAuthenticatedSocket()
    {
        var endpoint = new DatabaseLinkServer(new Database(), new Dictionary<string, string>(), new Dictionary<string, string>());
        using var socket = new ClientWebSocket();
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, BrowserIdentity)], "test-host"));
        await Assert.That(async () => await endpoint.ServeWebSocketAsync(socket, principal, CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Requires explicit reactive V1 negotiation on WebSocket links.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsOtherNegotiation()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var endpoint = new DatabaseLinkServer(new Database(), new Dictionary<string, string>(), new Dictionary<string, string>());
        await using var host = new Loopback(endpoint);
        await using var stream = new DatabaseLinkWebSocketStream(await host.ConnectSocketAsync(deadline.Token));
        await DatabaseLinkFrame.WriteAsync(stream, DatabaseLinkFrame.Request("read"), deadline.Token);
        var completion = host.TakeCompletion();
        await Assert.That(async () => await completion.WaitAsync(deadline.Token)).Throws<InvalidDataException>();
    }

    /// <summary>Applies secure endpoint validation through the public connection API.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public async Task PublicConnectRejectsInsecureEndpoint() =>
        await Assert.That(static async () => await DatabaseLinkClient.ConnectWebSocketAsync(new("ws://example.com/link"), CancellationToken.None)).Throws<ArgumentException>();

    /// <summary>Disposes failed WebSocket connections when negotiation is canceled.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CancelsPublicConnect()
    {
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(async () => await DatabaseLinkClient.ConnectWebSocketAsync(new(LoopbackEndpoint), true, canceled.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Authenticated principals receive no grants when the host omits authorization.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DefaultsToDeny()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var endpoint = new DatabaseLinkServer(new Database(), new Dictionary<string, string> { ["read"] = ConstantQuery }, new Dictionary<string, string>());
        await using var host = new Loopback(endpoint);
        await using var client = await host.ConnectAsync(deadline.Token);
        await Assert.That(async () => await client.ExecuteAsync("read", deadline.Token)).Throws<UnauthorizedAccessException>();
        await using var watch = client.WatchQueryAsync("read", deadline.Token).GetAsyncEnumerator(deadline.Token);
        await Assert.That(async () => await watch.MoveNextAsync()).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Negotiates a real HTTP upgrade for an authenticated native client without an Origin header.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ConnectsNativeClientThroughHttpUpgradeWithoutOrigin()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var endpoint = new DatabaseLinkServer(
            new Database(),
            new Dictionary<string, string> { ["read"] = ConstantQuery },
            new Dictionary<string, string>(),
            static (identity, _, _) => ValueTask.FromResult(identity == BrowserIdentity),
            ["read"]);
        await using var host = new Loopback(endpoint, false);
        await using var client = await host.ConnectPublicAsync(deadline.Token);
        await Assert.That(Encoding.UTF8.GetString(await client.ExecuteAsync("read", deadline.Token))).IsEqualTo(ConstantRows);
        await using var watch = client.WatchQueryAsync("read", deadline.Token).GetAsyncEnumerator(deadline.Token);
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        await Assert.That(watch.Current.Rows.Length).IsEqualTo(1);
    }

    /// <summary>Retries a refused public WebSocket connection before establishing a real HTTP upgrade.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RetriesPublicWebSocketTransportFailure()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        const int expectedAttempts = 2;
        var endpoint = new DatabaseLinkServer(
            new Database(),
            new Dictionary<string, string> { ["read"] = ConstantQuery },
            new Dictionary<string, string>(),
            static (_, _, _) => ValueTask.FromResult(true),
            ["read"]);
        await using var host = new Loopback(endpoint, false);

        // The socket keeps the port and never listens, so every connection is refused and no other test can get the port.
        using var reservation = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        reservation.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        var port = ((IPEndPoint)reservation.LocalEndPoint!).Port;
        var attempts = 0;
        await using var link = new ReconnectingDatabaseLink(token => Interlocked.Increment(ref attempts) == 1
            ? DatabaseLinkClient.ConnectWebSocketAsync(new($"ws://localhost:{port}/link/"), true, token)
            : host.ConnectPublicAsync(token));
        await Assert.That(Encoding.UTF8.GetString(await link.ExecuteAsync("read", deadline.Token))).IsEqualTo(ConstantRows);
        await Assert.That(attempts).IsEqualTo(expectedAttempts);
    }

    /// <summary>Keeps HTTP authentication and upgrade policy rejection final in reconnect supervision.</summary>
    /// <param name="status">Rejected HTTP response status.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(401)]
    [Arguments(403)]
    [Arguments(400)]
    public async Task DoesNotRetryRejectedHttpUpgrade(int status)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        using var listener = Listen(out var port);
        var attempts = 0;
        await using var link = new ReconnectingDatabaseLink(token =>
        {
            _ = Interlocked.Increment(ref attempts);
            return DatabaseLinkClient.ConnectWebSocketAsync(new($"ws://localhost:{port}/link/"), true, token);
        });
        var context = await listener.GetContextAsync().WaitAsync(deadline.Token);
        context.Response.StatusCode = status;
        context.Response.Close();
        await Assert.That(async () => await link.ExecuteAsync("read", deadline.Token)).Throws<WebSocketException>();
        await Assert.That(attempts).IsEqualTo(1);
    }

    /// <summary>Keeps TLS identity failures final with both standard and nested authentication diagnostics.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DoesNotRetryUntrustedTlsIdentity()
    {
        var authentication = new AuthenticationException("Untrusted TLS identity.");
        var secure = new HttpRequestException(HttpRequestError.SecureConnectionError, "TLS failed.", authentication);
        var nested = new HttpRequestException(HttpRequestError.Unknown, "TLS failed.", authentication);
        await Assert.That(DatabaseLinkClient.IsWebSocketTransportFailure(new(WebSocketError.Faulted, FailedUpgrade, secure), 0, false)).IsFalse();
        await Assert.That(DatabaseLinkClient.IsWebSocketTransportFailure(new(WebSocketError.Faulted, FailedUpgrade, nested), 0, false)).IsFalse();
    }

    /// <summary>A browser hides why an upgrade failed, so every failure counts as temporary there. Elsewhere the answer of the host decides.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ClassifiesUpgradeFailures()
    {
        var failure = new WebSocketException(WebSocketError.Faulted, FailedUpgrade);
        await Assert.That(DatabaseLinkClient.IsWebSocketTransportFailure(failure, 0, true)).IsTrue();
        await Assert.That(DatabaseLinkClient.IsWebSocketTransportFailure(failure, 0, false)).IsFalse();
        await Assert.That(DatabaseLinkClient.IsWebSocketTransportFailure(failure, HttpStatusCode.Unauthorized, false)).IsFalse();
        await Assert.That(DatabaseLinkClient.IsWebSocketTransportFailure(new(WebSocketError.Faulted, "Offline.", new HttpRequestException(HttpRequestError.ConnectionError)), 0, false)).IsTrue();
    }

    /// <summary>A proxy that is overloaded or has no host for a moment is asked again.</summary>
    /// <param name="status">Temporary HTTP answer.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(408)]
    [Arguments(429)]
    [Arguments(502)]
    [Arguments(503)]
    [Arguments(504)]
    public async Task RetriesTemporaryHttpAnswer(int status)
    {
        const int expectedAttempts = 2;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var endpoint = new DatabaseLinkServer(
            new Database(),
            new Dictionary<string, string> { ["read"] = ConstantQuery },
            new Dictionary<string, string>(),
            static (_, _, _) => ValueTask.FromResult(true),
            ["read"]);
        await using var host = new Loopback(endpoint, false);
        using var listener = Listen(out var port);
        var attempts = 0;
        await using var link = new ReconnectingDatabaseLink(token => Interlocked.Increment(ref attempts) == 1
            ? DatabaseLinkClient.ConnectWebSocketAsync(new($"ws://localhost:{port}/link/"), true, token)
            : host.ConnectPublicAsync(token));
        var context = await listener.GetContextAsync().WaitAsync(deadline.Token);
        context.Response.StatusCode = status;
        context.Response.Close();
        await Assert.That(Encoding.UTF8.GetString(await link.ExecuteAsync("read", deadline.Token))).IsEqualTo(ConstantRows);
        await Assert.That(attempts).IsEqualTo(expectedAttempts);
    }

    /// <summary>A client that ends properly sends a close message, so the host sees no failure.</summary>
    /// <param name="isUpgraded">Whether the connection is a real HTTP upgrade.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ClientDisposalCompletesServer(bool isUpgraded)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var endpoint = new DatabaseLinkServer(
            new Database(),
            new Dictionary<string, string> { ["read"] = ConstantQuery },
            new Dictionary<string, string>(),
            static (_, _, _) => ValueTask.FromResult(true),
            ["read"]);
        await using var host = new Loopback(endpoint, false);
        var client = isUpgraded ? await host.ConnectPublicAsync(deadline.Token) : await host.ConnectAsync(deadline.Token);
        await using var watch = client.WatchQueryAsync("read", deadline.Token).GetAsyncEnumerator(deadline.Token);
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        var completion = host.TakeCompletion();
        await client.DisposeAsync();
        await completion.WaitAsync(deadline.Token);
        await Assert.That(client.Completion.IsCompletedSuccessfully).IsTrue();
        await Assert.That(await watch.MoveNextAsync()).IsFalse();
    }

    /// <summary>A host that does not answer the close message, or does not even read, cannot delay the client for long.</summary>
    /// <param name="isStalled">Whether the host has stopped reading while a command is written.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ClientDisposalIsBounded(bool isStalled)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var clock = new DatabaseLinkCorrelationTests.DeadlineClock();
        await using var transport = new ControlledLinkStream();
        await using var peer = new DatabaseLinkWebSocketStream(WebSocket.CreateFromStream(new Duplex(transport.PeerInput, transport.PeerOutput), true, null, Timeout.InfiniteTimeSpan));
        var opening = DatabaseLinkClient.OpenReactiveAsync(
            new DatabaseLinkWebSocketStream(WebSocket.CreateFromStream(transport, false, null, Timeout.InfiniteTimeSpan)),
            TimeSpan.FromDays(1),
            TimeSpan.FromDays(1),
            deadline.Token,
            clock);
        _ = await DatabaseLinkFrame.ReadAsync(peer, DatabaseLinkFrame.MaximumRequestLength, deadline.Token);
        await DatabaseLinkFrame.WriteAsync(peer, Accepted, deadline.Token);
        var client = await opening;
        Task<byte[]>? command = null;
        if (isStalled)
        {
            transport.Stall();
            command = client.ExecuteAsync("read", deadline.Token);
            await transport.Waiting.WaitAsync(deadline.Token);
        }

        var closing = client.DisposeAsync().AsTask();
        await clock.TimerRegistered.WaitAsync(deadline.Token);
        await Assert.That(clock.TimerCount).IsEqualTo(1);
        if (!isStalled)
        {
            await Assert.That(await peer.ReadAsync(new byte[1], deadline.Token)).IsEqualTo(0);
        }

        clock.Advance(TimeSpan.FromSeconds(1));
        await Assert.That(closing.IsCompleted).IsFalse();
        clock.Advance(TimeSpan.FromSeconds(1));
        await closing.WaitAsync(deadline.Token);
        if (command is not null)
        {
            await Assert.That(async () => await command).Throws<ObjectDisposedException>();
        }
    }

    /// <summary>Ends the close attempt even when the asynchronous send ignores cancellation.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CloseSendCannotExtendDeadline()
    {
        const int closeSeconds = 2;
        var clock = new DatabaseLinkCorrelationTests.DeadlineClock();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(closeSeconds), clock);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var socket = new ScriptedWebSocket { CloseOutput = CloseOutputAsync };
        await using var stream = new DatabaseLinkWebSocketStream(socket);
        try
        {
            var closing = stream.FinishAsync(limit.Token);
            await started.Task.WaitAsync(timeout.Token);
            clock.Advance(TimeSpan.FromSeconds(closeSeconds));
            await closing.WaitAsync(timeout.Token);
            await Assert.That(blocked.Task.IsCompleted).IsFalse();
        }
        finally
        {
            _ = blocked.TrySetResult();
        }

        Task CloseOutputAsync()
        {
            _ = started.TrySetResult();
            return blocked.Task;
        }
    }

    /// <summary>The stream answers a close message once, also when the peer has gone, and does not abort a complete close.</summary>
    /// <param name="isGone">Whether the answer cannot be sent.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AnswersCloseMessage(bool isGone)
    {
        using var socket = new ScriptedWebSocket { CurrentState = WebSocketState.CloseReceived, Failure = isGone ? new() : null };
        using var owner = new SocketTransportOwner(socket);
        var stream = new DatabaseLinkWebSocketStream(socket, owner);
        await stream.DisposeAsync();
        await stream.DisposeAsync();
        await Assert.That(socket.CloseMessages).IsEqualTo(1);
        await Assert.That(socket.Aborted).IsEqualTo(isGone);
        await Assert.That(socket.Disposed).IsTrue();
        await Assert.That(owner.DisposalCount).IsEqualTo(1);
        await Assert.That(owner.SocketWasDisposed).IsTrue();
    }

    /// <summary>A custom host must supply every part of its endpoint, and the socket is released without them.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CustomHostRequiresCallbacks()
    {
        Func<string, string, bool, CancellationToken, ValueTask<bool>> authorize = static (_, _, _, _) => ValueTask.FromResult(true);
        Func<string, CancellationToken, Task<byte[]>> execute = static (_, _) => throw new NotSupportedException();
        Func<string, CancellationToken, IAsyncEnumerable<DatabaseLinkUpdate>> watch = static (_, _) => throw new NotSupportedException();
        foreach (var missing in new[] { "authorize", "execute", "watch" })
        {
            using var socket = new ScriptedWebSocket();
            await Assert.That(async () => await DatabaseLinkServer.ServeReactiveWebSocketAsync(
                socket,
                new(),
                missing == "authorize" ? null! : authorize,
                missing == "execute" ? null! : execute,
                missing == "watch" ? null! : watch,
                CancellationToken.None)).Throws<ArgumentNullException>();
            await Assert.That(socket.Disposed).IsTrue();
        }
    }

    /// <summary>A browser connection uses no setting that browsers refuse, and does not depend on the HTTP answer that they hide.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task BrowserRetriesHiddenRejection()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        using var listener = Listen(out var port);
        var connecting = DatabaseLinkClient.UpgradeAsync(new($"ws://localhost:{port}/link/"), null, true, deadline.Token);
        var context = await listener.GetContextAsync().WaitAsync(deadline.Token);
        context.Response.StatusCode = (int)HttpStatusCode.Unauthorized;
        context.Response.Close();
        await Assert.That(async () => await connecting).Throws<IOException>();
    }

    /// <summary>Completes both serving overloads after a negotiated peer closes cleanly.</summary>
    /// <param name="validateOrigin">Whether to enforce browser Origin.</param>
    /// <param name="closeStatus">Peer close reason.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(true, WebSocketCloseStatus.NormalClosure)]
    [Arguments(false, WebSocketCloseStatus.NormalClosure)]
    [Arguments(true, WebSocketCloseStatus.EndpointUnavailable)]
    public async Task CompletesServerAfterPeerClose(bool validateOrigin, WebSocketCloseStatus closeStatus)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var endpoint = new DatabaseLinkServer(new Database(), new Dictionary<string, string>(), new Dictionary<string, string>());
        await using var host = new Loopback(endpoint, validateOrigin);
        var socket = await host.ConnectSocketAsync(deadline.Token);
        await using var stream = new DatabaseLinkWebSocketStream(socket);
        await DatabaseLinkFrame.WriteAsync(stream, DatabaseLinkFrame.Request("reactivedb.subscribe"), deadline.Token);
        await Assert.That((await DatabaseLinkFrame.ReadAsync(stream, DatabaseLinkFrame.MaximumLength, deadline.Token)).SequenceEqual(Accepted)).IsTrue();
        await socket.CloseOutputAsync(closeStatus, null, deadline.Token);
        var completion = host.TakeCompletion();
        if (closeStatus == WebSocketCloseStatus.NormalClosure)
        {
            await completion.WaitAsync(deadline.Token);
        }
        else
        {
            await Assert.That(async () => await completion.WaitAsync(deadline.Token)).Throws<EndOfStreamException>();
        }
    }

    /// <summary>Retains host cancellation after negotiation instead of reporting clean peer shutdown.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CancelsNegotiatedServerSession()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var endpoint = new DatabaseLinkServer(new Database(), new Dictionary<string, string>(), new Dictionary<string, string>());
        await using var host = new Loopback(endpoint);
        await using var client = await host.ConnectAsync(deadline.Token);
        var completion = host.TakeCompletion();
        await host.StopAsync();
        await Assert.That(async () => await completion.WaitAsync(deadline.Token)).Throws<TaskCanceledException>();
    }

    /// <summary>Starts an HTTP listener on a free loopback port.</summary>
    /// <param name="port">Its port.</param>
    /// <returns>Started listener.</returns>
    /// <exception cref="InvalidOperationException">Every port was taken.</exception>
    private static HttpListener Listen(out int port)
    {
        // HTTP listeners cannot choose a port. Another program can take a free one before the listener starts, and the next one is tried then.
        const int candidates = 100;
        for (var candidate = 0; candidate < candidates; candidate++)
        {
            using (var reservation = new TcpListener(IPAddress.Loopback, 0))
            {
                reservation.Start();
                port = ((IPEndPoint)reservation.LocalEndpoint).Port;
            }

            var listener = new HttpListener();
            listener.Prefixes.Add($"http://localhost:{port}/link/");
            try
            {
                listener.Start();
                return listener;
            }
            catch (HttpListenerException)
            {
                listener.Close();
            }
        }

        throw new InvalidOperationException("No loopback port is free.");
    }

    /// <summary>Exercises the required synchronous Stream flush contract.</summary>
    /// <param name="stream">Stream whose synchronous flush is under test.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void FlushSynchronously(DatabaseLinkWebSocketStream stream) => stream.Flush();

    /// <summary>Joins the two directions of a controlled transport.</summary>
    /// <param name="input">Received bytes.</param>
    /// <param name="output">Sent bytes.</param>
    private sealed class Duplex(Stream input, Stream output) : MemoryStream
    {
        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => input.ReadAsync(buffer, cancellationToken);

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => output.WriteAsync(buffer, cancellationToken);
    }

    /// <summary>Records when the transport resources are released.</summary>
    /// <param name="socket">Socket using the resources.</param>
    private sealed class SocketTransportOwner(ScriptedWebSocket socket) : IDisposable
    {
        /// <summary>Gets the number of times the owner has been disposed.</summary>
        internal int DisposalCount { get; private set; }

        /// <summary>Gets a value indicating whether the socket had been disposed first.</summary>
        internal bool SocketWasDisposed { get; private set; }

        /// <inheritdoc/>
        public void Dispose()
        {
            DisposalCount++;
            SocketWasDisposed = socket.Disposed;
        }
    }

    /// <summary>Supplies deterministic WebSocket boundary results without network timing.</summary>
    private sealed class ScriptedWebSocket : WebSocket
    {
        /// <inheritdoc/>
        public override WebSocketCloseStatus? CloseStatus => null;

        /// <inheritdoc/>
        public override string? CloseStatusDescription => null;

        /// <inheritdoc/>
        public override WebSocketState State => CurrentState;

        /// <inheritdoc/>
        public override string? SubProtocol => null;

        /// <summary>Gets or sets the reported state.</summary>
        internal WebSocketState CurrentState { get; set; } = WebSocketState.Open;

        /// <summary>Gets the number of attempts to send a close message.</summary>
        internal int CloseMessages { get; private set; }

        /// <summary>Gets or sets the scripted asynchronous close output.</summary>
        internal Func<Task>? CloseOutput { get; set; }

        /// <summary>Gets ordered receive results.</summary>
        internal Queue<ValueWebSocketReceiveResult> Receives { get; } = new();

        /// <summary>Gets or sets the optional transport failure.</summary>
        internal WebSocketException? Failure { get; set; }

        /// <summary>Gets a value indicating whether ownership cleanup aborted the socket.</summary>
        internal bool Aborted { get; private set; }

        /// <summary>Gets a value indicating whether ownership cleanup disposed the socket.</summary>
        internal bool Disposed { get; private set; }

        /// <summary>Gets the most recent send length.</summary>
        internal int SentLength { get; private set; }

        /// <summary>Gets the most recent send type.</summary>
        internal WebSocketMessageType SentType { get; private set; }

        /// <summary>Gets a value indicating whether the most recent send ends the message.</summary>
        internal bool SentEndOfMessage { get; private set; }

        /// <inheritdoc/>
        public override void Abort() => Aborted = true;

        /// <inheritdoc/>
        public override void Dispose() => Disposed = true;

        /// <inheritdoc/>
        public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
        {
            CloseMessages++;
            if (CloseOutput is { } close)
            {
                return close();
            }

            if (Failure is { } failure)
            {
                throw failure;
            }

            CurrentState = WebSocketState.Closed;
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override ValueTask<ValueWebSocketReceiveResult> ReceiveAsync(Memory<byte> buffer, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Failure is { } failure)
            {
                throw failure;
            }

            return ValueTask.FromResult(Receives.Dequeue());
        }

        /// <inheritdoc/>
        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override ValueTask SendAsync(ReadOnlyMemory<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Failure is { } failure)
            {
                throw failure;
            }

            SentLength = buffer.Length;
            SentType = messageType;
            SentEndOfMessage = endOfMessage;
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>Owns paired real WebSockets without requiring an HTTP framework in the database library.</summary>
    /// <param name="endpoint">Authenticated named operation endpoint.</param>
    /// <param name="validateOrigin">Whether the test host uses the browser Origin-aware entry point.</param>
    private sealed class Loopback(DatabaseLinkServer endpoint, bool validateOrigin = true) : IAsyncDisposable
    {
        /// <summary>Server lifetime.</summary>
        private readonly CancellationTokenSource _shutdown = new();

        /// <summary>Owned TCP transports.</summary>
        private readonly List<TcpClient> _sockets = [];

        /// <summary>Observed server tasks.</summary>
        private readonly List<Task> _servers = [];

        /// <summary>Owned HTTP upgrade listeners.</summary>
        private readonly List<HttpListener> _listeners = [];

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public ValueTask DisposeAsync() => DisposeCoreAsync();

        /// <summary>Cancels the host while retaining the peer transport for cancellation verification.</summary>
        /// <returns>Cancellation completion.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal Task StopAsync() => _shutdown.CancelAsync();

        /// <summary>Transfers ownership of the newest serve task to a protocol rejection assertion.</summary>
        /// <returns>The serve task whose failure the caller must observe.</returns>
        internal Task TakeCompletion()
        {
            var task = _servers[^1];
            _servers.RemoveAt(_servers.Count - 1);
            return task;
        }

        /// <summary>Interrupts established transports while allowing new connections.</summary>
        internal void Disconnect()
        {
            foreach (var socket in _sockets.ToArray())
            {
                socket.Dispose();
            }
        }

        /// <summary>Connects a client using the same browser-compatible framing.</summary>
        /// <param name="token">Connection deadline.</param>
        /// <returns>A negotiated client.</returns>
        internal async Task<DatabaseLinkClient> ConnectAsync(CancellationToken token)
        {
            var socket = await ConnectSocketAsync(token);
            return await DatabaseLinkClient.OpenReactiveAsync(new DatabaseLinkWebSocketStream(socket), token);
        }

        /// <summary>Connects through a real HTTP upgrade using the public ClientWebSocket API.</summary>
        /// <param name="token">Handshake deadline.</param>
        /// <returns>Negotiated V1 client.</returns>
        internal async Task<DatabaseLinkClient> ConnectPublicAsync(CancellationToken token)
        {
            var listener = Listen(out var port);
            _listeners.Add(listener);
            var accepted = listener.GetContextAsync();
            var connecting = DatabaseLinkClient.ConnectWebSocketAsync(new($"ws://localhost:{port}/link/"), true, token);
            var context = await accepted.WaitAsync(token);
            await Assert.That(context.Request.Headers["Origin"]).IsNull();
            var upgraded = await context.AcceptWebSocketAsync(null);
            StartServer(upgraded.WebSocket);
            return await connecting;
        }

        /// <summary>Connects paired WebSockets before V1 capability negotiation.</summary>
        /// <param name="token">Connection deadline.</param>
        /// <returns>The raw client WebSocket.</returns>
        internal async Task<WebSocket> ConnectSocketAsync(CancellationToken token)
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var client = new TcpClient();
            _sockets.Add(client);
            await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, token);
            var server = await listener.AcceptTcpClientAsync(token);
            _sockets.Add(server);
            var serverSocket = WebSocket.CreateFromStream(server.GetStream(), true, null, Timeout.InfiniteTimeSpan);
            var clientSocket = WebSocket.CreateFromStream(client.GetStream(), false, null, Timeout.InfiniteTimeSpan);
            StartServer(serverSocket);
            return clientSocket;
        }

        /// <summary>Joins all server tasks during host disposal.</summary>
        /// <returns>Shutdown completion.</returns>
        private async ValueTask DisposeCoreAsync()
        {
            await _shutdown.CancelAsync();
            foreach (var socket in _sockets)
            {
                socket.Dispose();
            }

            foreach (var listener in _listeners)
            {
                listener.Close();
            }

            foreach (var server in _servers)
            {
                try
                {
                    await server;
                }
                catch (IOException)
                {
                    // Disposing the test transport intentionally ends the serve loop.
                }
                catch (OperationCanceledException)
                {
                    // Host shutdown cancels pending receive operations.
                }
                catch (ObjectDisposedException)
                {
                    // Disposal may race a canceled transport read.
                }
            }

            _shutdown.Dispose();
        }

        /// <summary>Starts serving a socket whose ownership transfers to the endpoint.</summary>
        /// <param name="socket">Owned accepted WebSocket.</param>
        private void StartServer(WebSocket socket)
        {
            var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, BrowserIdentity)], "test-host"));
            _servers.Add(validateOrigin
                ? endpoint.ServeWebSocketAsync(socket, principal, ApplicationOrigin, [new(ApplicationOrigin)], _shutdown.Token)
                : endpoint.ServeWebSocketAsync(socket, principal, _shutdown.Token));
        }
    }
}
