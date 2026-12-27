// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ReactiveDB;

namespace FactoryFlows;

/// <summary>Pairs real TCP connections on loopback so the sample needs no installed certificate or fixed port.</summary>
internal sealed class DemoNetwork : IAsyncDisposable
{
    /// <summary>Private identities for this run only.</summary>
    private readonly DemoCertificates _keys = new();

    /// <summary>Cancels the server side of each connection.</summary>
    private readonly CancellationTokenSource _stop = new();

    /// <summary>Owns sockets and server tasks through shutdown.</summary>
    private readonly List<(TcpClient Client, TcpClient Host, Task Serving)> _sessions = [];

    /// <summary>Gets the first client identity.</summary>
    internal string A => _keys.ClientA.GetCertHashString(HashAlgorithmName.SHA256);

    /// <summary>Gets the second client identity.</summary>
    internal string B => _keys.ClientB.GetCertHashString(HashAlgorithmName.SHA256);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        foreach (var (client, host, _) in _sessions)
        {
            client.Dispose();
            host.Dispose();
        }

        try
        {
            var tasks = new List<Task>();
            foreach (var session in _sessions)
            {
                tasks.Add(session.Serving);
            }

            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        finally
        {
            _stop.Dispose();
            _keys.Dispose();
        }
    }

    /// <summary>Opens a fresh connection as the requested client.</summary>
    /// <param name="server">Operations registered by the host.</param>
    /// <param name="identity">Client fingerprint.</param>
    /// <param name="token">Connection deadline.</param>
    /// <returns>Client owning the negotiated V1 session.</returns>
    /// <exception cref="ArgumentException">Unknown client.</exception>
    internal async Task<DatabaseLinkClient> ConnectAsync(DatabaseLinkServer server, string identity, CancellationToken token)
    {
        if (identity != A && identity != B)
        {
            throw new ArgumentException("Unknown client.", nameof(identity));
        }

        var certificate = identity == A ? _keys.ClientA : _keys.ClientB;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var client = new TcpClient();
        try
        {
            await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, token).ConfigureAwait(false);
            var host = await listener.AcceptTcpClientAsync(token).ConfigureAwait(false);
            Track(server, client, host);
            return await DatabaseLinkClient.ConnectReactiveAsync(
                client.GetStream(),
                "localhost",
                certificate,
                [_keys.Root],
                X509RevocationMode.NoCheck,
                token).ConfigureAwait(false);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    /// <summary>Simulates loss of the first connection while its host keeps working.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Disconnect() => _sessions[0].Host.Dispose();

    /// <summary>Transfers the socket pair to the network for the lifetime of this session.</summary>
    /// <param name="server">Host operations.</param>
    /// <param name="client">Remote side.</param>
    /// <param name="host">Accepted side.</param>
    private void Track(DatabaseLinkServer server, TcpClient client, TcpClient host)
    {
        var serving = ServeAsync(server, host);
        _sessions.Add((client, host, serving));
    }

    /// <summary>Serves one authenticated connection until the client leaves or the demo ends.</summary>
    /// <param name="server">Host operations.</param>
    /// <param name="host">Server socket.</param>
    /// <returns>Session completion.</returns>
    private async Task ServeAsync(DatabaseLinkServer server, TcpClient host)
    {
        try
        {
            await server.ServeAsync(host.GetStream(), _keys.Server, [_keys.Root], X509RevocationMode.NoCheck, _stop.Token).ConfigureAwait(false);
        }
        catch (EndOfStreamException)
        {
            // The client ended its session.
        }
        catch (Exception error) when ((_stop.IsCancellationRequested || !host.Connected) && error is IOException or ObjectDisposedException or OperationCanceledException)
        {
            // The sample closed the socket during a read.
        }
    }
}
