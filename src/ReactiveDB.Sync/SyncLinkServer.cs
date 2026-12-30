// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ReactiveDB.Sync;

/// <summary>Serves the history of a store in pages over authenticated reactive V1 links. The host owns the store and stops all sessions before it.</summary>
[System.Diagnostics.DebuggerDisplay("Operation = {_operation}")]
public sealed class SyncLinkServer
{
    /// <summary>Separate limits for authentication and the complete V1 capability request.</summary>
    private static readonly TimeSpan SetupTimeout = TimeSpan.FromSeconds(15);

    /// <summary>Clock for the setup deadlines.</summary>
    private readonly TimeProvider _time;

    /// <summary>Served store.</summary>
    private readonly SyncStore _store;

    /// <summary>Base name of all operations.</summary>
    private readonly string _operation;

    /// <summary>Host authorization.</summary>
    private readonly Func<string, string, CancellationToken, ValueTask<bool>> _authorize;

    /// <summary>Initializes a new instance of the <see cref="SyncLinkServer"/> class.</summary>
    /// <param name="store">Host-owned store.</param>
    /// <param name="operation">Validated base name.</param>
    /// <param name="authorize">Host authorization.</param>
    /// <param name="time">Clock for connection setup.</param>
    internal SyncLinkServer(SyncStore store, string operation, Func<string, string, CancellationToken, ValueTask<bool>> authorize, TimeProvider time)
    {
        _time = time;
        _store = store;
        _operation = operation;
        _authorize = authorize;
    }

    /// <summary>Gets the only first message of a reactive V1 client: its length, the version and the capability name.</summary>
    private static ReadOnlySpan<byte> Negotiation => "\0\0\0\u0015\u0001reactivedb.subscribe"u8;

    /// <summary>Authenticates and serves one owned transport with an online revocation check.</summary>
    /// <param name="transport">Connected duplex stream.</param>
    /// <param name="certificate">Server certificate with private key.</param>
    /// <param name="trustedRoots">Optional private trust roots.</param>
    /// <param name="cancellationToken">Session lifetime.</param>
    /// <returns>Session completion. The end of the transport is a failure.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ServeAsync(Stream transport, X509Certificate2 certificate, X509Certificate2Collection? trustedRoots, CancellationToken cancellationToken) =>
        ServeAsync(transport, certificate, trustedRoots, X509RevocationMode.Online, cancellationToken);

    /// <summary>Authenticates and serves one owned transport.</summary>
    /// <param name="transport">Connected duplex stream.</param>
    /// <param name="certificate">Server certificate with private key.</param>
    /// <param name="trustedRoots">Optional private trust roots.</param>
    /// <param name="revocationMode">Certificate revocation policy.</param>
    /// <param name="cancellationToken">Session lifetime.</param>
    /// <returns>Session completion. The end of the transport is a failure.</returns>
    /// <exception cref="InvalidDataException">The client does not use the reactive V1 protocol.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ServeAsync(
        Stream transport,
        X509Certificate2 certificate,
        X509Certificate2Collection? trustedRoots,
        X509RevocationMode revocationMode,
        CancellationToken cancellationToken) =>
        ServeSessionAsync(AcceptAsync(transport, certificate, trustedRoots, revocationMode, cancellationToken), cancellationToken).Unwrap();

    /// <summary>Serves an owned WebSocket of an already authenticated HTTP principal.</summary>
    /// <param name="socket">Open owned WebSocket accepted by the HTTP host.</param>
    /// <param name="principal">Trusted authenticated HTTP identity. The authorization of the host receives its name.</param>
    /// <param name="cancellationToken">Session lifetime.</param>
    /// <returns>Session completion.</returns>
    /// <exception cref="UnauthorizedAccessException">The principal lacks an authenticated name.</exception>
    /// <exception cref="InvalidOperationException">The socket is not open.</exception>
    /// <exception cref="InvalidDataException">The client does not use the reactive V1 protocol.</exception>
    /// <remarks>
    /// The HTTP host must require HTTPS, authenticate, and check a browser Origin with
    /// <see cref="DatabaseLinkServer.ValidateWebSocketOrigin"/> before it accepts the upgrade.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ServeWebSocketAsync(WebSocket socket, ClaimsPrincipal principal, CancellationToken cancellationToken) =>
        DatabaseLinkServer.ServeReactiveWebSocketAsync(socket, principal, AuthorizeAsync, ExecuteAsync, WatchAsync, cancellationToken);

    /// <summary>Serves one session and releases its connection.</summary>
    /// <param name="connection">Pending server handshake.</param>
    /// <param name="cancellationToken">Session lifetime.</param>
    /// <returns>The ended session with its failure.</returns>
    internal async Task<Task> ServeSessionAsync(Task<System.Net.Security.SslStream> connection, CancellationToken cancellationToken)
    {
        var stream = await connection.ConfigureAwait(false);

        // The exposed certificate belongs to the caller. Release it after the stream.
        using var peer = stream.RemoteCertificate!;
        await using var session = stream.ConfigureAwait(false);
        var identity = peer.GetCertHashString(HashAlgorithmName.SHA256);
        await NegotiateAsync(stream, cancellationToken).ConfigureAwait(false);
        return await Task.WhenAny(DatabaseLinkServer.ServeReactiveAsync(
            stream,
            (name, observing, token) => AuthorizeAsync(identity, name, observing, token),
            ExecuteAsync,
            WatchAsync,
            cancellationToken)).ConfigureAwait(false);
    }

    /// <summary>Bounds TLS authentication independently of the lifetime of the resulting stream.</summary>
    /// <param name="transport">Owned connection.</param>
    /// <param name="certificate">Server certificate.</param>
    /// <param name="trustedRoots">Allowed roots.</param>
    /// <param name="revocationMode">Certificate revocation policy.</param>
    /// <param name="cancellationToken">Session lifetime.</param>
    /// <returns>Authenticated stream.</returns>
    private async Task<System.Net.Security.SslStream> AcceptAsync(
        Stream transport,
        X509Certificate2 certificate,
        X509Certificate2Collection? trustedRoots,
        X509RevocationMode revocationMode,
        CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(SetupTimeout, _time);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
        return await DatabaseLinkTls.AcceptAsync(transport, certificate, trustedRoots, revocationMode, deadline.Token).ConfigureAwait(false);
    }

    /// <summary>Requires the capability request of a reactive client.</summary>
    /// <param name="stream">Authenticated stream.</param>
    /// <param name="cancellationToken">Session lifetime.</param>
    /// <returns>Completion when the request was read.</returns>
    /// <exception cref="InvalidDataException">The first message is another one.</exception>
    private async Task NegotiateAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(SetupTimeout, _time);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);

        // Another request can be shorter. Reading the length first avoids waiting for bytes that never arrive.
        var request = new byte[Negotiation.Length];
        await stream.ReadExactlyAsync(request.AsMemory(0, sizeof(int)), deadline.Token).ConfigureAwait(false);
        if (Negotiation.StartsWith(request.AsSpan(0, sizeof(int))))
        {
            await stream.ReadExactlyAsync(request.AsMemory(sizeof(int)), deadline.Token).ConfigureAwait(false);
        }

        if (!Negotiation.SequenceEqual(request))
        {
            throw new InvalidDataException("Paged synchronization requires a reactive V1 client.");
        }
    }

    /// <summary>Asks the host once for the base name, whichever part of the transfer is requested.</summary>
    /// <param name="identity">Fingerprint of the client certificate, or name of the HTTP principal.</param>
    /// <param name="name">Requested name.</param>
    /// <param name="observing">Whether the client requests a subscription.</param>
    /// <param name="cancellationToken">Session cancellation.</param>
    /// <returns>Whether the request is allowed.</returns>
    private ValueTask<bool> AuthorizeAsync(string identity, string name, bool observing, CancellationToken cancellationToken)
    {
        var registered = name == _operation || (observing ? name == SyncPages.PositionsName(_operation) : SyncPages.ParsePage(_operation, name) is not null);
        return registered ? _authorize(identity, _operation, cancellationToken) : ValueTask.FromResult(false);
    }

    /// <summary>Answers a request for one page, or for the complete history.</summary>
    /// <param name="name">Authorized name.</param>
    /// <param name="cancellationToken">Session cancellation.</param>
    /// <returns>Encoded response.</returns>
    private async Task<byte[]> ExecuteAsync(string name, CancellationToken cancellationToken) => SyncPages.ParsePage(_operation, name) is { } page
        ? SyncPages.Encode(await _store.ReadPageAsync(page.Replica, page.Position, cancellationToken).ConfigureAwait(false))
        : _store.EncodeHistory();

    /// <summary>Observes the positions, or the complete history.</summary>
    /// <param name="name">Authorized name.</param>
    /// <param name="cancellationToken">Subscription cancellation.</param>
    /// <returns>Latest state after each commit.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private IAsyncEnumerable<DatabaseLinkUpdate> WatchAsync(string name, CancellationToken cancellationToken) =>
        _store.WatchAsync(name == _operation, cancellationToken);
}
