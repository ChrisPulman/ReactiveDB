// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using ReactiveDB.TwoComputers;

namespace ReactiveDB.Tests;

/// <summary>Accepts real mutual TLS connections on this computer, and serves each as a link or as a wss link.</summary>
internal sealed class SecureLinkHost : IAsyncDisposable
{
    /// <summary>Socket buffers of connections whose bounds are tested.</summary>
    private const int SmallBuffer = 8192;

    /// <summary>Serves an authenticated connection.</summary>
    private readonly Func<Stream, CancellationToken, Task> _serve;

    /// <summary>Loopback listener.</summary>
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

    /// <summary>Host lifetime.</summary>
    private readonly CancellationTokenSource _stopping = new();

    /// <summary>Accept loop.</summary>
    private readonly Task _accepting;

    /// <summary>Served connections in their order.</summary>
    private readonly List<Task> _sessions = [];

    /// <summary>Accepted connections, protected by the list of sessions.</summary>
    private readonly List<CuttableStream> _connections = [];

    /// <summary>Initializes a new instance of the <see cref="SecureLinkHost"/> class.</summary>
    /// <param name="serve">Serves one accepted transport.</param>
    private SecureLinkHost(Func<Stream, CancellationToken, Task> serve)
    {
        _serve = serve;
        _listener.Server.SendBufferSize = SmallBuffer;
        _listener.Start();
        _accepting = AcceptAsync();
    }

    /// <summary>Gets the TLS address with the name in the server certificate.</summary>
    internal Uri Address => new($"wss://localhost:{Port}/link");

    /// <summary>Gets the listening port.</summary>
    internal int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _stopping.CancelAsync();
        await _accepting;
        _listener.Dispose();
        CutConnections();
        foreach (var session in _sessions)
        {
            await session.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        _stopping.Dispose();
    }

    /// <summary>Serves reactive links over TLS.</summary>
    /// <param name="endpoint">Named operations.</param>
    /// <returns>The running host.</returns>
    internal static SecureLinkHost Start(DatabaseLinkServer endpoint) => new((transport, token) =>
        endpoint.ServeAsync(transport, SharedLinkCertificates.Value.Server, [SharedLinkCertificates.Value.Root], X509RevocationMode.NoCheck, token));

    /// <summary>Serves reactive links over wss.</summary>
    /// <param name="serve">Serves one upgraded socket and its principal.</param>
    /// <returns>The running host.</returns>
    internal static SecureLinkHost StartWebSocket(Func<System.Net.WebSockets.WebSocket, System.Security.Claims.ClaimsPrincipal, CancellationToken, Task> serve) => new(async (transport, token) =>
    {
        var (socket, principal, peer) = await WebSocketUpgrade.AcceptAsync(transport, SharedLinkCertificates.Value.Server, [SharedLinkCertificates.Value.Root], X509RevocationMode.NoCheck, token);

        // The session closes the socket. The certificate of the client follows it.
        using (peer)
        using (socket)
        {
            await serve(socket, principal, token);
        }
    });

    /// <summary>Accepts transports without a protocol of its own.</summary>
    /// <param name="serve">Serves one accepted transport.</param>
    /// <returns>The running host.</returns>
    internal static SecureLinkHost StartRaw(Func<Stream, CancellationToken, Task> serve) => new(serve);

    /// <summary>Connects with the shared client certificate.</summary>
    /// <param name="cancellationToken">Handshake deadline.</param>
    /// <returns>The authenticated stream, on which the test writes its own bytes.</returns>
    internal async Task<SslStream> ConnectTlsAsync(CancellationToken cancellationToken)
    {
        var certificates = SharedLinkCertificates.Value;
        var transport = await ConnectAsync(cancellationToken);
        return await DatabaseLinkTls.ConnectAsync(transport, Address.Host, certificates.Client, [certificates.Root], X509RevocationMode.NoCheck, cancellationToken);
    }

    /// <summary>Connects a reactive client with the shared client certificate.</summary>
    /// <param name="cancellationToken">Handshake deadline.</param>
    /// <returns>The client.</returns>
    internal async Task<DatabaseLinkClient> ConnectReactiveAsync(CancellationToken cancellationToken)
    {
        var certificates = SharedLinkCertificates.Value;
        var transport = await ConnectAsync(cancellationToken);
        return await DatabaseLinkClient.ConnectReactiveAsync(transport, Address.Host, certificates.Client, [certificates.Root], X509RevocationMode.NoCheck, cancellationToken);
    }

    /// <summary>Connects a wss client with the shared client certificate.</summary>
    /// <param name="cancellationToken">Handshake deadline.</param>
    /// <returns>The client.</returns>
    internal Task<DatabaseLinkClient> ConnectWebSocketAsync(CancellationToken cancellationToken)
    {
        var certificates = SharedLinkCertificates.Value;
        return DatabaseLinkClient.ConnectWebSocketAsync(Address, certificates.Client, [certificates.Root], X509RevocationMode.NoCheck, cancellationToken);
    }

    /// <summary>Gets a served connection.</summary>
    /// <param name="index">Position in the order of acceptance. Its client must be connected.</param>
    /// <returns>Completion of the session.</returns>
    internal Task Session(int index)
    {
        Task session;
        lock (_sessions)
        {
            session = _sessions[index];
        }

        return session;
    }

    /// <summary>Breaks all connections below TLS. Nothing that is written later reaches a client, and new connections remain possible.</summary>
    internal void CutConnections()
    {
        lock (_sessions)
        {
            foreach (var connection in _connections)
            {
                connection.Cut();
            }
        }
    }

    /// <summary>Accepts connections until the host stops.</summary>
    /// <returns>Accept completion.</returns>
    private async Task AcceptAsync()
    {
        try
        {
            while (true)
            {
                var connection = new CuttableStream(await _listener.AcceptSocketAsync(_stopping.Token));
                lock (_sessions)
                {
                    _connections.Add(connection);
                    _sessions.Add(Task.Run(() => _serve(connection, _stopping.Token)));
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The host stops.
        }
    }

    /// <summary>Opens a transport with a small receive buffer.</summary>
    /// <param name="cancellationToken">Connection deadline.</param>
    /// <returns>The transport, which owns its socket.</returns>
    private async Task<NetworkStream> ConnectAsync(CancellationToken cancellationToken)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { ReceiveBufferSize = SmallBuffer };
        try
        {
            await socket.ConnectAsync(IPAddress.Loopback, Port, cancellationToken);
            return new(socket, true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>A connection that the test can break at a known point.</summary>
    /// <param name="socket">Owned socket.</param>
    private sealed class CuttableStream(Socket socket) : NetworkStream(socket, true)
    {
        /// <summary>Whether the connection is broken.</summary>
        private volatile bool _isCut;

        /// <inheritdoc/>
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            _isCut ? ValueTask.FromException(new IOException("The test cut the connection.")) : base.WriteAsync(buffer, cancellationToken);

        /// <summary>Stops all output before the socket is closed.</summary>
        internal void Cut()
        {
            _isCut = true;
            Dispose();
        }
    }
}
