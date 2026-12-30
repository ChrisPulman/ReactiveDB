// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Exercises transport policy using real loopback HTTP and TLS peers.</summary>
[NotInParallel]
public sealed class DatabaseLinkWebSocketPolicyTests
{
    /// <summary>Redirects cannot change either a development endpoint or a private identity endpoint.</summary>
    /// <param name="secure">Whether the endpoint uses a private client certificate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RefusesRedirect(bool secure)
    {
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(TestHangGuard.Seconds));
        using var origin = Listen();
        using var target = Listen();
        var location = new UriBuilder(Address(target, secure)) { Scheme = secure ? "https" : "http" }.Uri;
        var token = lifetime.Token;
        var targetRequest = AnswerAsync(target.AcceptTcpClientAsync(token), secure, "HTTP/1.1 401 Unauthorized\r\nContent-Length: 0\r\nConnection: close\r\n\r\n", token);
        var originRequest = AnswerAsync(origin.AcceptTcpClientAsync(token), secure, $"HTTP/1.1 302 Found\r\nLocation: {location}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n", token);
        try
        {
            await Assert.That(async () => await ConnectAsync(Address(origin, secure), secure, token)).Throws<WebSocketException>();
        }
        finally
        {
            await lifetime.CancelAsync();
            _ = await Task.WhenAll(targetRequest, originRequest);
        }

        await Assert.That(await originRequest).IsNotNull();
        await Assert.That(await targetRequest).IsNull();
    }

    /// <summary>Explicit loopback and private certificate transports ignore the system proxy.</summary>
    /// <param name="secure">Whether the endpoint uses a private client certificate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DirectEndpointsIgnoreProxy(bool secure)
    {
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(TestHangGuard.Seconds));
        using var origin = Listen();
        using var proxy = Listen();
        var previous = HttpClient.DefaultProxy;
        var token = lifetime.Token;
        var originRequest = AnswerAsync(origin.AcceptTcpClientAsync(token), secure, "HTTP/1.1 401 Unauthorized\r\nContent-Length: 0\r\nConnection: close\r\n\r\n", token);
        var proxyRequest = AnswerAsync(proxy.AcceptTcpClientAsync(token), false, "HTTP/1.1 403 Forbidden\r\nContent-Length: 0\r\nConnection: close\r\n\r\n", token);
        HttpClient.DefaultProxy = new ForcedProxy(new($"http://127.0.0.1:{Port(proxy)}"), Port(origin));
        try
        {
            await Assert.That(async () => await ConnectAsync(Address(origin, secure), secure, token)).Throws<WebSocketException>();
        }
        finally
        {
            HttpClient.DefaultProxy = previous;
            await lifetime.CancelAsync();
            _ = await Task.WhenAll(originRequest, proxyRequest);
        }

        await Assert.That(await originRequest).IsNotNull();
        await Assert.That(await proxyRequest).IsNull();
    }

    /// <summary>Platform TLS keeps proxy support and recognizes an actual nested CONNECT refusal as final.</summary>
    /// <param name="status">Proxy refusal status.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(HttpStatusCode.Forbidden)]
    [Arguments(HttpStatusCode.ProxyAuthenticationRequired)]
    public async Task ProxyRefusalIsFinal(HttpStatusCode status)
    {
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(TestHangGuard.Seconds));
        using var proxy = Listen();
        var previous = HttpClient.DefaultProxy;
        var token = lifetime.Token;
        var destination = new Uri("wss://localhost:1/link");
        var proxyRequest = AnswerAsync(proxy.AcceptTcpClientAsync(token), false, $"HTTP/1.1 {(int)status} Refused\r\nContent-Length: 0\r\nConnection: close\r\n\r\n", token);
        HttpClient.DefaultProxy = new ForcedProxy(new($"http://127.0.0.1:{Port(proxy)}"), destination.Port);
        try
        {
            var attempts = 0;
            await using var link = new ReconnectingDatabaseLink(token =>
            {
                if (Interlocked.Increment(ref attempts) != 1)
                {
                    throw new InvalidOperationException("The proxy refusal was retried.");
                }

                return DatabaseLinkClient.ConnectWebSocketAsync(destination, token);
            });
            await Assert.That(async () => await link.ExecuteAsync("read", token)).Throws<WebSocketException>();
            await Assert.That(attempts).IsEqualTo(1);
        }
        finally
        {
            HttpClient.DefaultProxy = previous;
            await lifetime.CancelAsync();
            _ = await proxyRequest;
        }

        await Assert.That(await proxyRequest).Contains("CONNECT localhost:1");
    }

    /// <summary>Nested refusal statuses take precedence over generic transport wrappers.</summary>
    /// <param name="status">Nested HTTP status.</param>
    /// <param name="temporary">Expected reconnect policy.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(HttpStatusCode.Unauthorized, false)]
    [Arguments(HttpStatusCode.ProxyAuthenticationRequired, false)]
    [Arguments(HttpStatusCode.ServiceUnavailable, true)]
    public async Task ClassifiesNestedHttpStatus(HttpStatusCode status, bool temporary)
    {
        var refusal = new HttpRequestException("HTTP response", null, status);
        var wrapper = new HttpRequestException(HttpRequestError.ConnectionError, "Transport", refusal);
        var failure = new WebSocketException(WebSocketError.Faulted, "Upgrade", wrapper);
        await Assert.That(DatabaseLinkClient.IsWebSocketTransportFailure(failure, 0, false)).IsEqualTo(temporary);
        await Assert.That(DatabaseLinkClient.IsWebSocketTransportFailure(failure, HttpStatusCode.Forbidden, false)).IsFalse();
    }

    /// <summary>Arbitrarily deep exception wrappers cannot cause an unbounded traversal.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BoundsExceptionTraversal()
    {
        const int wrapperCount = 40;
        Exception nested = new HttpRequestException(HttpRequestError.ConnectionError);
        for (var depth = 0; depth < wrapperCount; depth++)
        {
            nested = new IOException("Wrapper", nested);
        }

        var transportError = new HttpRequestException(HttpRequestError.ConnectionError, "Transport", nested);
        await Assert.That(DatabaseLinkClient.IsWebSocketTransportFailure(new(WebSocketError.Faulted, "Upgrade", transportError), 0, false)).IsFalse();
    }

    /// <summary>A private WebSocket upgrade requires a TLS session captured during authentication.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsMissingTlsSession() =>
        await Assert.That(static () => DatabaseLinkClient.RequireWebSocketTlsSession(null)).Throws<AuthenticationException>();

    /// <summary>Starts a listener on a port held for the whole test.</summary>
    /// <returns>The started listener.</returns>
    private static TcpListener Listen()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return listener;
    }

    /// <summary>Gets the assigned port.</summary>
    /// <param name="listener">Started listener.</param>
    /// <returns>The port.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Port(TcpListener listener) => ((IPEndPoint)listener.LocalEndpoint).Port;

    /// <summary>Gets an endpoint address.</summary>
    /// <param name="listener">Started listener.</param>
    /// <param name="secure">Whether to use TLS.</param>
    /// <returns>The endpoint.</returns>
    private static Uri Address(TcpListener listener, bool secure) => new($"{(secure ? "wss" : "ws")}://localhost:{Port(listener)}/link");

    /// <summary>Opens the corresponding public API.</summary>
    /// <param name="address">Endpoint.</param>
    /// <param name="secure">Whether to use private client identity.</param>
    /// <param name="token">Deadline.</param>
    /// <returns>The opening client.</returns>
    private static Task<DatabaseLinkClient> ConnectAsync(Uri address, bool secure, CancellationToken token)
    {
        var certificates = SharedLinkCertificates.Value;
        return secure
            ? DatabaseLinkClient.ConnectWebSocketAsync(address, certificates.Client, [certificates.Root], X509RevocationMode.NoCheck, token)
            : DatabaseLinkClient.ConnectWebSocketAsync(address, true, token);
    }

    /// <summary>Answers at most one HTTP request; cancellation explicitly ends an unused endpoint.</summary>
    /// <param name="accepting">Pending accept on the test endpoint.</param>
    /// <param name="secure">Whether to authenticate TLS first.</param>
    /// <param name="response">Complete response.</param>
    /// <param name="token">Test lifetime.</param>
    /// <returns>The received header, or null when the endpoint was unused.</returns>
    private static async Task<string?> AnswerAsync(ValueTask<TcpClient> accepting, bool secure, string response, CancellationToken token)
    {
        TcpClient connection;
        try
        {
            connection = await accepting;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return null;
        }

        using (connection)
        {
            Stream stream = secure
                ? await DatabaseLinkTls.AcceptAsync(connection.GetStream(), SharedLinkCertificates.Value.Server, [SharedLinkCertificates.Value.Root], X509RevocationMode.NoCheck, token)
                : connection.GetStream();
            var peer = (stream as SslStream)?.RemoteCertificate;
            try
            {
                return await RespondAsync(stream, response, token);
            }
            finally
            {
                await stream.DisposeAsync();
                peer?.Dispose();
            }
        }
    }

    /// <summary>Reads a bounded HTTP header and writes one response.</summary>
    /// <param name="stream">Accepted transport.</param>
    /// <param name="response">Complete HTTP response.</param>
    /// <param name="token">Test lifetime.</param>
    /// <returns>The request header.</returns>
    /// <exception cref="EndOfStreamException">The peer ended an incomplete request.</exception>
    private static async Task<string> RespondAsync(Stream stream, string response, CancellationToken token)
    {
        var header = new StringBuilder();
        var single = new byte[1];
        const int maximumHeaderLength = 16_384;
        while (header.Length < maximumHeaderLength && !header.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
        {
            if (await stream.ReadAsync(single, token) == 0)
            {
                throw new EndOfStreamException("HTTP header ended early.");
            }

            _ = header.Append((char)single[0]);
        }

        await stream.WriteAsync(Encoding.ASCII.GetBytes(response), token);
        return header.ToString();
    }

    /// <summary>Routes only the tested endpoint to the proxy.</summary>
    /// <param name="address">Local proxy address.</param>
    /// <param name="destinationPort">Port of the test endpoint.</param>
    private sealed class ForcedProxy(Uri address, int destinationPort) : IWebProxy
    {
        /// <inheritdoc/>
        public ICredentials? Credentials { get; set; }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Uri GetProxy(Uri destination) => address;

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool IsBypassed(Uri host) => !host.IsLoopback || host.Port != destinationPort;
    }
}
