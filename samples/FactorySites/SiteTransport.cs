// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using ReactiveDB;

namespace FactorySites;

/// <summary>Owns the site's TLS identities and bounded TCP listener.</summary>
internal sealed class SiteTransport : IDisposable
{
    /// <summary>Maximum simultaneous authenticated or negotiating sessions.</summary>
    private const int MaximumSessions = 32;

    /// <summary>Trust for the clients that connect to this site.</summary>
    private readonly X509Certificate2Collection _clients = [];

    /// <summary>Trust for the server of each peer, indexed by role.</summary>
    private readonly Dictionary<string, X509Certificate2Collection> _servers = [];

    /// <summary>Inbound server identity.</summary>
    private readonly X509Certificate2 _server;

    /// <summary>Outbound client identity.</summary>
    private readonly X509Certificate2 _client;

    /// <summary>Deployment-selected revocation policy.</summary>
    private readonly X509RevocationMode _mode;

    /// <summary>Initializes a new instance of the <see cref="SiteTransport"/> class.</summary>
    /// <param name="directory">Directory containing server.pfx, client.pfx and, for sites that share a root, root.cer.</param>
    /// <param name="password">Password protecting the private identities.</param>
    /// <param name="peers">Permitted peers with their imported certificates, if any.</param>
    /// <param name="mode">Certificate revocation policy.</param>
    internal SiteTransport(string directory, string password, Peer[] peers, X509RevocationMode mode)
    {
        _mode = mode;
        _server = X509CertificateLoader.LoadPkcs12FromFile(Path.Combine(directory, Provision.ServerFile), password);
        try
        {
            _client = X509CertificateLoader.LoadPkcs12FromFile(Path.Combine(directory, Provision.ClientFile), password);
            try
            {
                LoadTrust(directory, peers);
            }
            catch
            {
                DisposeTrust();
                _client.Dispose();
                throw;
            }
        }
        catch
        {
            _server.Dispose();
            throw;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _client.Dispose();
        _server.Dispose();
        DisposeTrust();
    }

    /// <summary>Serves a bounded set of sessions and drains them when stopped.</summary>
    /// <param name="server">Site operations and authorization.</param>
    /// <param name="bind">Local listening endpoint.</param>
    /// <param name="token">Listener and session lifetime.</param>
    /// <returns>Completion after all accepted connections close.</returns>
    internal async Task ListenAsync(Func<Action, DatabaseLinkServer> server, IPEndPoint bind, CancellationToken token)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var listener = new TcpListener(bind);
        var sessions = new List<Task>();
        var sessionToken = lifetime.Token;
        listener.Start(MaximumSessions);
        try
        {
            while (true)
            {
                for (var index = sessions.Count - 1; index >= 0; index--)
                {
                    if (!sessions[index].IsCompleted)
                    {
                        continue;
                    }

                    await sessions[index].ConfigureAwait(false);
                    sessions.RemoveAt(index);
                }

                if (sessions.Count >= MaximumSessions)
                {
                    await Task.WhenAny(sessions).WaitAsync(lifetime.Token).ConfigureAwait(false);
                    continue;
                }

                var socket = await listener.AcceptTcpClientAsync(lifetime.Token).ConfigureAwait(false);
                Track(sessions, server, socket, sessionToken);
            }
        }
        finally
        {
            listener.Stop();
            await lifetime.CancelAsync().ConfigureAwait(false);
            await Task.WhenAll(sessions).ConfigureAwait(false);
        }
    }

    /// <summary>Connects and negotiates TLS and the reactive protocol within a deadline.</summary>
    /// <param name="peer">Destination, whose host is also the expected name in the server certificate.</param>
    /// <param name="token">Connection cancellation.</param>
    /// <returns>A client owning its connected transport.</returns>
    /// <exception cref="IOException">The connection deadline expired.</exception>
    internal async Task<DatabaseLinkClient> ConnectAsync(Peer peer, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        const int connectSeconds = 15;
        deadline.CancelAfter(TimeSpan.FromSeconds(connectSeconds));
        var socket = new TcpClient();
        try
        {
            await socket.ConnectAsync(peer.Host, peer.Port, deadline.Token).ConfigureAwait(false);
            return await DatabaseLinkClient.ConnectReactiveAsync(socket.GetStream(), peer.Host, _client, _servers[peer.Role], _mode, deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException error) when (!token.IsCancellationRequested)
        {
            socket.Dispose();
            throw new IOException("The site connection or TLS negotiation timed out.", error);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>Trusts each imported peer by its own certificates only, or all peers by the shared root.</summary>
    /// <param name="directory">Local site directory.</param>
    /// <param name="peers">Permitted peers.</param>
    private void LoadTrust(string directory, Peer[] peers)
    {
        foreach (var peer in peers)
        {
            if (peer is { ServerCertificate: { } server, ClientCertificate: { } client })
            {
                _servers.Add(peer.Role, [X509CertificateLoader.LoadCertificate(Convert.FromBase64String(server))]);
                _ = _clients.Add(X509CertificateLoader.LoadCertificate(Convert.FromBase64String(client)));
                continue;
            }

            if (_clients.Count == 0)
            {
                _ = _clients.Add(X509CertificateLoader.LoadCertificateFromFile(Path.Combine(directory, Provision.RootFile)));
            }

            _servers.Add(peer.Role, _clients);
        }
    }

    /// <summary>Releases the certificates of the peers.</summary>
    private void DisposeTrust()
    {
        foreach (var trust in _servers.Values)
        {
            foreach (var certificate in trust)
            {
                certificate.Dispose();
            }
        }

        foreach (var certificate in _clients)
        {
            certificate.Dispose();
        }
    }

    /// <summary>Transfers ownership of an accepted socket to a tracked session.</summary>
    /// <param name="sessions">Tasks joined during shutdown.</param>
    /// <param name="server">Published operations.</param>
    /// <param name="socket">Accepted socket.</param>
    /// <param name="token">Listener cancellation.</param>
    private void Track(List<Task> sessions, Func<Action, DatabaseLinkServer> server, TcpClient socket, CancellationToken token)
    {
        var session = ServeAsync(server, socket, token);
        sessions.Add(session);
    }

    /// <summary>Isolates a peer's transport or authentication failure from other sessions.</summary>
    /// <param name="server">Site operations.</param>
    /// <param name="socket">Owned accepted socket.</param>
    /// <param name="token">Session lifetime.</param>
    /// <returns>Completion when the peer leaves or shutdown finishes.</returns>
    private async Task ServeAsync(Func<Action, DatabaseLinkServer> server, TcpClient socket, CancellationToken token)
    {
        using (socket)
        await using (token.UnsafeRegister(static state => ((TcpClient)state!).Dispose(), socket))
        {
            try
            {
                // The link server handles TLS and capability negotiation internally. Its first
                // authorized site request proves both have succeeded on this connection.
                using var session = CancellationTokenSource.CreateLinkedTokenSource(token);
                const int startupSeconds = 15;
                session.CancelAfter(TimeSpan.FromSeconds(startupSeconds));
                var endpoint = server(() => session.CancelAfter(Timeout.InfiniteTimeSpan));
                await endpoint.ServeAsync(socket.GetStream(), _server, _clients, _mode, session.Token).ConfigureAwait(false);
            }
            catch (Exception error) when (error is IOException or SocketException or AuthenticationException or InvalidDataException or OperationCanceledException
                || (token.IsCancellationRequested && error is ObjectDisposedException))
            {
                if (token.IsCancellationRequested)
                {
                    return;
                }

                // A malformed frame or an idle peer's read deadline ends only this session.
                await Console.Error.WriteLineAsync($"Site connection closed: {error.Message}".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            }
        }
    }
}
