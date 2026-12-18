// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;

using static ReactiveDB.CheckpointPages;

namespace ReactiveDB;

/// <summary>Provides bounded reads of individual checksummed checkpoint pages.</summary>
public static class DatabaseCheckpointPages
{
    /// <summary>Reads one page's checkpoint payload, excluding the image digest.</summary>
    /// <param name="stream">Caller-owned readable, seekable stream. Access must be exclusive during the read.</param>
    /// <param name="pageIndex">Zero-based physical page index.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The requested page's payload bytes.</returns>
    /// <exception cref="ArgumentNullException">The stream is null.</exception>
    /// <exception cref="ArgumentException">The stream cannot be read or sought.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The page index is outside the source.</exception>
    /// <exception cref="InvalidDataException">The source has invalid framing or checksums.</exception>
    /// <remarks>
    /// The stream remains open and its position changes. Checksums detect corruption; they do not authenticate sources.
    /// Whole-image integrity and consistent snapshots require external isolation.
    /// </remarks>
    public static async ValueTask<ReadOnlyMemory<byte>> ReadAsync(Stream stream, int pageIndex, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        if (!stream.CanRead || !stream.CanSeek)
        {
            throw new ArgumentException("A readable seekable stream is required.", nameof(stream));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var length = stream.Length;
        if (length == 0 || length % PageSize != 0)
        {
            throw new InvalidDataException("Invalid checkpoint page source length.");
        }

        var count = length / PageSize;
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((long)pageIndex, count);
        var page = new byte[PageSize];
        stream.Position = 0;
        await stream.ReadExactlyAsync(page, cancellationToken).ConfigureAwait(false);
        var total = BinaryPrimitives.ReadInt64LittleEndian(page.AsSpan(TotalOffset));
        CheckpointPages.ValidatePage(page, 0, count, total);
        if (!IsFirstPayloadValid(page, total))
        {
            throw new InvalidDataException("Invalid checkpoint payload length.");
        }

        if (pageIndex != 0)
        {
            stream.Position = (long)pageIndex * PageSize;
            await stream.ReadExactlyAsync(page, cancellationToken).ConfigureAwait(false);
            CheckpointPages.ValidatePage(page, pageIndex, count, total);
            if (BinaryPrimitives.ReadInt64LittleEndian(page.AsSpan(TotalOffset)) != total)
            {
                throw new InvalidDataException("Inconsistent checkpoint payload length.");
            }
        }

        var payloadLength = (int)Math.Min(Capacity, total - ((long)pageIndex * Capacity));
        if (BinaryPrimitives.ReadInt32LittleEndian(page.AsSpan(LengthOffset)) != payloadLength)
        {
            throw new InvalidDataException("Invalid checkpoint page payload length.");
        }

        var digestLength = pageIndex == 0 ? SHA256.HashSizeInBytes : 0;
        return page.AsMemory(HeaderSize + digestLength, payloadLength - digestLength).ToArray();
    }

    /// <summary>Checks first-page payload bounds.</summary>
    /// <param name="page">Page bytes.</param>
    /// <param name="total">Declared total.</param>
    /// <returns>Whether the first page has the expected payload length.</returns>
    private static bool IsFirstPayloadValid(byte[] page, long total) => total > SHA256.HashSizeInBytes
        && BinaryPrimitives.ReadInt32LittleEndian(page.AsSpan(LengthOffset)) == Math.Min(Capacity, total);
}
