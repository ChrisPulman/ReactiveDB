// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Scans valid WAL frames and retains the last committed snapshot.</summary>
internal static class SqliteWalReader
{
    /// <summary>Reads a WAL from its beginning without retaining page payloads.</summary>
    /// <param name="wal">The readable, seekable WAL stream.</param>
    /// <param name="pageSize">The database page size.</param>
    /// <param name="basePages">The database size before replay.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The committed page payload offsets.</returns>
    /// <exception cref="InvalidDataException">The log header is incomplete.</exception>
    internal static async ValueTask<SqliteWalIndex> ReadAsync(Stream wal, int pageSize, uint basePages, CancellationToken cancellationToken)
    {
        const int headerSize = 32;
        const int frameHeaderSize = 24;
        const int checksumOffset = 16;
        const int pairSize = 8;
        const int wordSize = 4;
        const uint lockByte = 1U << 30;
        cancellationToken.ThrowIfCancellationRequested();
        wal.Position = 0;
        var index = new SqliteWalIndex(basePages, (lockByte / (uint)pageSize) + 1);
        var headerBytes = new byte[headerSize];
        var headerLength = await wal.ReadAtLeastAsync(headerBytes, headerBytes.Length, false, cancellationToken).ConfigureAwait(false);
        if (headerLength == 0)
        {
            index.Finish();
            return index;
        }

        if (headerLength != headerBytes.Length)
        {
            throw new InvalidDataException("The SQLite WAL header is incomplete.");
        }

        var header = SqliteWalHeader.Parse(headerBytes, pageSize);
        var checksum = header.Checksum;
        var frame = new byte[checked(pageSize + frameHeaderSize)];
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var payloadOffset = checked(wal.Position + frameHeaderSize);
            var frameLength = await wal.ReadAtLeastAsync(frame, frame.Length, false, cancellationToken).ConfigureAwait(false);
            if (frameLength != frame.Length)
            {
                break;
            }

            var page = BinaryPrimitives.ReadUInt32BigEndian(frame);
            if (page == 0 || BinaryPrimitives.ReadUInt64BigEndian(frame.AsSpan(pairSize, pairSize)) != header.Salt)
            {
                break;
            }

            checksum.Append(frame.AsSpan(0, pairSize), header.BigEndian);
            checksum.Append(frame.AsSpan(frameHeaderSize), header.BigEndian);
            if (!checksum.Matches(frame.AsSpan(checksumOffset, pairSize)))
            {
                break;
            }

            index.Add(page, BinaryPrimitives.ReadUInt32BigEndian(frame.AsSpan(wordSize, wordSize)), payloadOffset);
        }

        index.Finish();
        return index;
    }
}
