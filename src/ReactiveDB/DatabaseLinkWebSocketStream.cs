// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net.WebSockets;

namespace ReactiveDB;

/// <summary>Adapts owned binary WebSocket messages to the existing bounded V1 byte stream.</summary>
/// <param name="socket">Owned open WebSocket.</param>
internal sealed class DatabaseLinkWebSocketStream(WebSocket socket) : Stream
{
    /// <summary>Bounds one WebSocket message, including the V1 length prefix.</summary>
    private const int MaximumMessageLength = DatabaseLinkFrame.MaximumLength + sizeof(int);

    /// <summary>Bytes consumed in the current fragmented message.</summary>
    private int _messageLength;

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

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            socket.Abort();
            socket.Dispose();
        }

        base.Dispose(disposing);
    }
}
