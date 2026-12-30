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

    /// <summary>Supplies connection deadlines.</summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>Serializes request/response pairs.</summary>
    private readonly SemaphoreSlim _gate = new(1);

    /// <summary>Initializes a new instance of the <see cref="DatabaseLinkClient"/> class.</summary>
    /// <param name="stream">Owned stream.</param>
    /// <param name="timeProvider">Connection clock, or null for system time.</param>
    private DatabaseLinkClient(Stream stream, TimeProvider? timeProvider = null)
    {
        _stream = stream;
        _timeProvider = timeProvider ?? TimeProvider.System;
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
        OpenSequential(await DatabaseLinkTls.ConnectAsync(transport, targetHost, certificate, trustedRoots, revocationMode, cancellationToken).ConfigureAwait(false));

    /// <summary>Executes a registered name. SQL text and parameters are never accepted on the wire.</summary>
    /// <param name="operation">Allowlisted operation name.</param>
    /// <param name="cancellationToken">Request deadline/cancellation.</param>
    /// <returns>UTF-8 JSON rows (scalar values preserve JSON types; bytes use base64) or affected-row count.</returns>
    /// <exception cref="UnauthorizedAccessException">Operation is denied.</exception>
    /// <exception cref="OperationCanceledException">The caller stopped waiting. The message says when the operation was already sent, because it may have completed then.</exception>
    /// <exception cref="IOException">The connection was lost. The message says when the operation was already sent, because it may have completed then.</exception>
    /// <exception cref="InvalidDataException">The server sent an invalid answer, so the outcome of the operation is unknown.</exception>
    public async Task<byte[]> ExecuteAsync(string operation, CancellationToken cancellationToken)
    {
        if (_reactive)
        {
            return await ExecuteReactiveAsync(operation, cancellationToken).ConfigureAwait(false);
        }

        var request = DatabaseLinkFrame.Request(operation);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        LeaveWhenCancelled(cancellationToken);
        var completed = false;
        try
        {
            await DatabaseLinkFrame.WriteAsync(_stream, request, cancellationToken).ConfigureAwait(false);
            var response = await DatabaseLinkFrame.ReadAsync(_stream, DatabaseLinkFrame.MaximumLength, cancellationToken).ConfigureAwait(false);
            if (response[0] == 1)
            {
                throw new UnauthorizedAccessException("Link operation denied.");
            }

            if (response[0] != 0)
            {
                throw new InvalidDataException("Invalid link operation status.");
            }

            var payload = response[1..];
            completed = true;
            return payload;
        }
        catch (OperationCanceledException error)
        {
            throw Abandoned(error, cancellationToken);
        }
        catch (IOException error)
        {
            throw LostConnection($" {Uncertainty}", error);
        }
        catch (InvalidDataException error)
        {
            throw InvalidAnswer($" {Uncertainty}", error);
        }
        finally
        {
            try
            {
                if (!completed)
                {
                    await CloseTransportAsync(graceful: false).ConfigureAwait(false);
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

    /// <summary>Uses an already authenticated owned transport for one operation after another.</summary>
    /// <param name="stream">Authenticated owned stream.</param>
    /// <returns>The sequential client.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static DatabaseLinkClient OpenSequential(Stream stream) => new(stream);

    /// <summary>Gives the writer gate back when the caller cancelled at the moment the gate became free, so nothing is sent.</summary>
    /// <param name="cancellationToken">Caller cancellation.</param>
    /// <exception cref="OperationCanceledException">The caller stopped waiting before anything was sent.</exception>
    private void LeaveWhenCancelled(CancellationToken cancellationToken)
    {
        if (!cancellationToken.IsCancellationRequested)
        {
            return;
        }

        _ = _gate.Release();
        throw new OperationCanceledException(cancellationToken);
    }
}
