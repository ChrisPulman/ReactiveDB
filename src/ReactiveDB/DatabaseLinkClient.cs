// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography.X509Certificates;

namespace ReactiveDB;

/// <summary>Named operations and optional reactive subscriptions on an authenticated V1 connection.</summary>
[System.Diagnostics.DebuggerDisplay("Reactive = {_reactive}")]
public sealed partial class DatabaseLinkClient : IAsyncDisposable
{
    /// <summary>Owned authenticated transport.</summary>
    private readonly Stream _stream;

    /// <summary>Serializes request/response pairs.</summary>
    private readonly SemaphoreSlim _gate = new(1);

    /// <summary>Initializes a new instance of the <see cref="DatabaseLinkClient"/> class.</summary>
    /// <param name="stream">Owned stream.</param>
    private DatabaseLinkClient(Stream stream)
    {
        _stream = stream;
        _lifetimeToken = _lifetime.Token;
    }

    /// <summary>Connects over an owned transport using strict TLS validation.</summary>
    /// <param name="transport">Connected duplex stream.</param>
    /// <param name="targetHost">Expected server hostname.</param>
    /// <param name="certificate">Client certificate with private key.</param>
    /// <param name="trustedRoots">Optional private trust roots.</param>
    /// <param name="cancellationToken">Handshake deadline/cancellation.</param>
    /// <returns>Client owning the transport.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task<DatabaseLinkClient> ConnectAsync(
        Stream transport,
        string targetHost,
        X509Certificate2 certificate,
        X509Certificate2Collection? trustedRoots,
        CancellationToken cancellationToken) =>
        ConnectAsync(transport, targetHost, certificate, trustedRoots, X509RevocationMode.Online, cancellationToken);

    /// <summary>Connects over an owned transport using strict TLS validation.</summary>
    /// <param name="transport">Connected duplex stream.</param>
    /// <param name="targetHost">Expected server hostname.</param>
    /// <param name="certificate">Client certificate with private key.</param>
    /// <param name="trustedRoots">Optional private trust roots.</param>
    /// <param name="revocationMode">Online by default.</param>
    /// <param name="cancellationToken">Handshake deadline/cancellation.</param>
    /// <returns>Client owning the transport.</returns>
    public static async Task<DatabaseLinkClient> ConnectAsync(
        Stream transport,
        string targetHost,
        X509Certificate2 certificate,
        X509Certificate2Collection? trustedRoots,
        X509RevocationMode revocationMode,
        CancellationToken cancellationToken) =>
        new(await DatabaseLinkTls.ConnectAsync(transport, targetHost, certificate, trustedRoots, revocationMode, cancellationToken).ConfigureAwait(false));

    /// <summary>Executes a registered name. SQL text and parameters are never accepted on the wire.</summary>
    /// <param name="operation">Allowlisted operation name.</param>
    /// <param name="cancellationToken">Request deadline/cancellation.</param>
    /// <returns>UTF-8 JSON rows (scalar values preserve JSON types; bytes use base64) or affected-row count.</returns>
    /// <exception cref="UnauthorizedAccessException">Operation is denied.</exception>
    public async Task<byte[]> ExecuteAsync(string operation, CancellationToken cancellationToken)
    {
        if (_reactive)
        {
            return await ExecuteReactiveAsync(operation, cancellationToken).ConfigureAwait(false);
        }

        var request = DatabaseLinkFrame.Request(operation);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        var completed = false;
        try
        {
            await DatabaseLinkFrame.WriteAsync(_stream, request, cancellationToken).ConfigureAwait(false);
            var response = await DatabaseLinkFrame.ReadAsync(_stream, DatabaseLinkFrame.MaximumLength, cancellationToken).ConfigureAwait(false);
            if (response[0] != 0)
            {
                throw new UnauthorizedAccessException("Link operation denied.");
            }

            var payload = response[1..];
            completed = true;
            return payload;
        }
        finally
        {
            try
            {
                if (!completed)
                {
                    await _stream.DisposeAsync().ConfigureAwait(false);
                }
            }
            finally
            {
                _ = _gate.Release();
            }
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync() => await CloseAsync().ConfigureAwait(false);
}
