// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Read-only forward stream enforcing a cumulative decoded byte ceiling.</summary>
/// <param name="source">Owned decoder.</param>
/// <param name="maximum">Decoded byte budget.</param>
internal sealed class BoundedDecodedStream(Stream source, long maximum) : Stream
{
    /// <summary>Total decoded bytes consumed.</summary>
    private long _read;

    /// <inheritdoc/>
    public override bool CanRead => source.CanRead;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    /// <inheritdoc/>
    public override void Flush() => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        try
        {
            return buffer.IsEmpty ? 0 : Account(source.Read(buffer[..Allowed(buffer.Length)]));
        }
        catch (Exception exception) when (exception is ZstdSharp.ZstdException or EndOfStreamException)
        {
            throw new InvalidDataException("Invalid compressed input.", exception);
        }
    }

    /// <inheritdoc/>
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (buffer.IsEmpty)
            {
                return 0;
            }

            var count = await source.ReadAsync(buffer[..Allowed(buffer.Length)], cancellationToken).ConfigureAwait(false);
            return Account(count);
        }
        catch (Exception exception) when (exception is ZstdSharp.ZstdException or EndOfStreamException)
        {
            throw new InvalidDataException("Invalid compressed input.", exception);
        }
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            source.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>Limits each read to the remaining budget plus one overflow detection byte.</summary>
    /// <param name="requested">Requested bytes.</param>
    /// <returns>Bounded read size.</returns>
    private int Allowed(int requested)
    {
        var remaining = maximum - _read;
        return remaining >= requested ? requested : (int)Math.Max(1, remaining + 1);
    }

    /// <summary>Accounts for bytes consumed by every read entry point.</summary>
    /// <param name="count">Decoded bytes.</param>
    /// <returns>Read count.</returns>
    /// <exception cref="InvalidDataException">Decoded budget exceeded.</exception>
    private int Account(int count)
    {
        if (count == 0 && source is System.IO.Compression.GZipStream { BaseStream: GzipFrameSource { Ended: false } })
        {
            throw new InvalidDataException("Trailing data after gzip member.");
        }

        if (count > maximum - _read)
        {
            throw new InvalidDataException("Compressed input exceeds the decoded byte ceiling.");
        }

        _read += count;
        return count;
    }
}
