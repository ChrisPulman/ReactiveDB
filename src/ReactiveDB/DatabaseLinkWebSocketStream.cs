// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net.WebSockets;

namespace ReactiveDB;

/// <summary>Adapts owned binary WebSocket messages to the existing bounded V1 byte stream.</summary>
/// <param name="socket">Owned open WebSocket.</param>
/// <param name="transportOwner">Optional resources to release after the socket.</param>
internal sealed class DatabaseLinkWebSocketStream(WebSocket socket, IDisposable? transportOwner = null) : Stream
{
    /// <summary>Bounds one WebSocket message, including the V1 length prefix.</summary>
    private const int MaximumMessageLength = DatabaseLinkFrame.MaximumLength + sizeof(int);

    /// <summary>Longest time in which the peer must accept the answer to its close message.</summary>
    private const int CloseTimeoutSeconds = 2;

    /// <summary>Bytes consumed in the current fragmented message.</summary>
    private int _messageLength;

    /// <summary>Claims socket disposal once.</summary>
    private int _disposed;

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => true;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    /// <summary>Gets a value indicating whether the peer is waiting for our close message.</summary>
    internal bool CloseReceived => socket.State == WebSocketState.CloseReceived;

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.IsEmpty)
        {
            return 0;
        }

        while (true)
        {
            ValueWebSocketReceiveResult result;
            try
            {
                result = await socket.ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
            }
            catch (WebSocketException error)
            {
                throw new IOException("WebSocket link receive failed.", error);
            }

            if (result.MessageType == WebSocketMessageType.Close)
            {
                return 0;
            }

            if (result.MessageType != WebSocketMessageType.Binary || result.Count > MaximumMessageLength - _messageLength)
            {
                throw new InvalidDataException("WebSocket links require bounded binary messages.");
            }

            _messageLength += result.Count;
            if (result.EndOfMessage)
            {
                _messageLength = 0;
            }

            if (result.Count != 0)
            {
                return result.Count;
            }
        }
    }

    /// <inheritdoc/>
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.Length > MaximumMessageLength)
        {
            throw new InvalidDataException("WebSocket link message exceeds the limit.");
        }

        try
        {
            await socket.SendAsync(buffer, WebSocketMessageType.Binary, true, cancellationToken).ConfigureAwait(false);
        }
        catch (WebSocketException error)
        {
            throw new IOException("WebSocket link send failed.", error);
        }
    }

    /// <inheritdoc/>
    public override void Flush() { }

    /// <inheritdoc/>
    public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <summary>Answers the close message of the peer, and then releases the socket. Any other connection is aborted.</summary>
    /// <returns>Completion when the socket is released.</returns>
    public override async ValueTask DisposeAsync()
    {
        try
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                try
                {
                    if (CloseReceived)
                    {
                        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(CloseTimeoutSeconds));
                        await FinishAsync(limit.Token).ConfigureAwait(false);
                    }
                }
                finally
                {
                    ReleaseSocket();
                }
            }
        }
        finally
        {
            await base.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Tries to send a normal close message behind the last complete frame.</summary>
    /// <param name="cancellationToken">Time limit.</param>
    /// <returns>Completion, which never fails. A peer that has gone cannot receive the message.</returns>
    internal async Task FinishAsync(CancellationToken cancellationToken)
    {
        var sending = Task.Run(() => socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, cancellationToken), CancellationToken.None);
        _ = ObserveCloseAsync(sending);
        await sending.WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    /// <summary>Releases the socket when the client has finished its close attempt.</summary>
    internal void ReleaseTransport()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            ReleaseSocket();
        }
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ReleaseTransport();
        }

        base.Dispose(disposing);
    }

    /// <summary>Observes a close send that may fail after the owner aborts.</summary>
    /// <param name="sending">Close send.</param>
    /// <returns>Completion when the send settles.</returns>
    private static async Task ObserveCloseAsync(Task sending) =>
        await sending.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

    /// <summary>Aborts an unfinished handshake and releases the owned transport.</summary>
    private void ReleaseSocket()
    {
        try
        {
            if (socket.State != WebSocketState.Closed)
            {
                // Aborting after a complete close handshake could discard the last message on its way to the peer.
                socket.Abort();
            }

            socket.Dispose();
        }
        finally
        {
            transportOwner?.Dispose();
        }
    }
}
