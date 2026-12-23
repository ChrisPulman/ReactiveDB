// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Checks for incomplete gzip members without buffering decompressed payloads.</summary>
/// <param name="source">Caller-owned gzip input.</param>
/// <remarks>
/// GZipStream treats physical EOF as success even inside a trailer. Supply a single
/// non-magic byte at the boundary instead. After a complete trailer the decoder
/// stops at this byte because it cannot start another member. An incomplete
/// member either fails validation or asks for more data, which is an error.
/// </remarks>
internal sealed class GzipFrameSource(Stream source) : Stream
{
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

    /// <summary>Gets a value indicating whether the physical end was reached.</summary>
    internal bool Ended { get; private set; }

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
    public override int Read(Span<byte> buffer) => Check(buffer, source.Read(buffer));

    /// <inheritdoc/>
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var count = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        return Check(buffer.Span, count);
    }

    /// <summary>Provides one end marker for the member decoder.</summary>
    /// <param name="buffer">Requested bytes.</param>
    /// <param name="count">Physical read count.</param>
    /// <returns>Bytes provided to the decoder.</returns>
    /// <exception cref="InvalidDataException">A member is incomplete.</exception>
    private int Check(Span<byte> buffer, int count)
    {
        if (count != 0 || buffer.IsEmpty)
        {
            return count;
        }

        if (Ended)
        {
            throw new InvalidDataException("Truncated gzip member.");
        }

        Ended = true;
        buffer[0] = 0;
        return 1;
    }
}
