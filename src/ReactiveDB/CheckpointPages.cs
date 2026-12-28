// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace ReactiveDB;

/// <summary>Encodes version-one fixed-size checkpoint pages.</summary>
internal static class CheckpointPages
{
    /// <summary>Header field offset.</summary>
    internal const int VersionOffset = 8;

    /// <summary>Header field offset.</summary>
    internal const int IndexOffset = 12;

    /// <summary>Header field offset.</summary>
    internal const int CountOffset = 16;

    /// <summary>Header field offset.</summary>
    internal const int TotalOffset = 20;

    /// <summary>Header field offset.</summary>
    internal const int LengthOffset = 28;

    /// <summary>Physical page size.</summary>
    internal const int PageSize = 4096;

    /// <summary>Bytes reserved for framing.</summary>
    internal const int HeaderSize = 32;

    /// <summary>Bytes authenticated on every page.</summary>
    internal const int SignedSize = PageSize - SHA256.HashSizeInBytes;

    /// <summary>Maximum payload per page.</summary>
    internal const int Capacity = SignedSize - HeaderSize;

    /// <summary>Version of the RDBPAGE1 physical page header.</summary>
    private const int PageVersion = 1;

    /// <summary>Recognizes the paged file representation.</summary>
    /// <param name="prefix">Initial file bytes.</param>
    /// <returns>Whether the file has the page magic.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsPaged(ReadOnlySpan<byte> prefix) => prefix.SequenceEqual("RDBPAGE1"u8);

    /// <summary>Writes authenticated pages sequentially to an unpublished destination.</summary>
    /// <param name="path">Destination path.</param>
    /// <param name="payload">Serialized checkpoint.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Completion of durable output.</returns>
    internal static async ValueTask WriteAsync(string path, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        _ = PageCount(payload.Length);
        var digest = await JournalRecoveryWork.HashAsync(payload, cancellationToken).ConfigureAwait(false);
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, PageSize, FileOptions.Asynchronous | FileOptions.SequentialScan | FileOptions.WriteThrough);
        await WriteAsync(stream, payload, digest, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Writes checksummed pages sequentially to an open destination.</summary>
    /// <param name="stream">Empty destination.</param>
    /// <param name="payload">Serialized checkpoint.</param>
    /// <param name="digest">Payload digest.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Completion of flushed output.</returns>
    internal static async ValueTask WriteAsync(Stream stream, ReadOnlyMemory<byte> payload, byte[] digest, CancellationToken cancellationToken)
    {
        var totalLength = (long)payload.Length + SHA256.HashSizeInBytes;
        var count = PageCount(payload.Length);
        var page = new byte[PageSize];
        for (var index = 0; index < count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Array.Clear(page);
            "RDBPAGE1"u8.CopyTo(page);
            BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(VersionOffset), PageVersion);
            BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(IndexOffset), index);
            BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(CountOffset), count);
            BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(TotalOffset), totalLength);
            var offset = index * Capacity;
            var length = (int)Math.Min(Capacity, totalLength - offset);
            BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(LengthOffset), length);
            if (index == 0)
            {
                digest.CopyTo(page.AsSpan(HeaderSize));
                payload.Span[..(length - SHA256.HashSizeInBytes)].CopyTo(page.AsSpan(HeaderSize + SHA256.HashSizeInBytes));
            }
            else
            {
                payload.Span.Slice(offset - SHA256.HashSizeInBytes, length).CopyTo(page.AsSpan(HeaderSize));
            }

            _ = SHA256.HashData(page.AsSpan(0, SignedSize), page.AsSpan(SignedSize));
            await stream.WriteAsync(page, cancellationToken).ConfigureAwait(false);
        }

        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Counts the pages for a payload and checks the resulting file length.</summary>
    /// <param name="length">Payload length.</param>
    /// <returns>Page count.</returns>
    internal static int PageCount(int length)
    {
        var count = checked((int)(((long)length + SHA256.HashSizeInBytes + Capacity - 1) / Capacity));
        _ = JournalFiles.ValidateLength((long)count * PageSize);
        return count;
    }

    /// <summary>Reads and validates every page before returning the reconstructed checkpoint.</summary>
    /// <param name="stream">Opened file positioned at zero.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Validated JSON payload bytes.</returns>
    /// <exception cref="InvalidDataException">Invalid framing or integrity.</exception>
    internal static async ValueTask<ReadOnlyMemory<byte>> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        if (stream.Length % PageSize != 0)
        {
            throw new InvalidDataException("Truncated checkpoint page.");
        }

        var page = new byte[PageSize];
        byte[] payload = [];
        var count = stream.Length / PageSize;
        for (var index = 0; index < count; index++)
        {
            await stream.ReadExactlyAsync(page, cancellationToken).ConfigureAwait(false);
            var total = BinaryPrimitives.ReadInt64LittleEndian(page.AsSpan(TotalOffset));
            ValidatePage(page, index, count, total);

            if (index == 0)
            {
                payload = new byte[(int)total];
            }

            var offset = index * Capacity;
            var length = Math.Min(Capacity, payload.Length - offset);
            if (total != payload.Length || BinaryPrimitives.ReadInt32LittleEndian(page.AsSpan(LengthOffset)) != length)
            {
                throw new InvalidDataException("Inconsistent checkpoint page payload length.");
            }

            page.AsSpan(HeaderSize, length).CopyTo(payload.AsSpan(offset));
        }

        if (payload.Length <= SHA256.HashSizeInBytes
            || !(await JournalRecoveryWork.HashAsync(payload.AsMemory(SHA256.HashSizeInBytes), cancellationToken).ConfigureAwait(false))
                .AsSpan().SequenceEqual(payload.AsSpan(0, SHA256.HashSizeInBytes)))
        {
            throw new InvalidDataException("Invalid checkpoint image checksum.");
        }

        return payload.AsMemory(SHA256.HashSizeInBytes);
    }

    /// <summary>Validates authenticated framing against the physical position.</summary>
    /// <param name="page">Page bytes.</param>
    /// <param name="index">Expected ordinal.</param>
    /// <param name="count">Physical count.</param>
    /// <param name="total">Declared payload size.</param>
    /// <exception cref="InvalidDataException">Invalid framing or integrity.</exception>
    internal static void ValidatePage(byte[] page, int index, long count, long total)
    {
        if (!IsPaged(page.AsSpan(0, VersionOffset)) || BinaryPrimitives.ReadInt32LittleEndian(page.AsSpan(VersionOffset)) != PageVersion
            || BinaryPrimitives.ReadInt32LittleEndian(page.AsSpan(IndexOffset)) != index
            || BinaryPrimitives.ReadInt32LittleEndian(page.AsSpan(CountOffset)) != count
            || total <= 0 || total > Array.MaxLength || ((total + Capacity - 1) / Capacity) != count
            || !SHA256.HashData(page.AsSpan(0, SignedSize)).AsSpan().SequenceEqual(page.AsSpan(SignedSize)))
        {
            throw new InvalidDataException("Invalid checkpoint page framing or checksum.");
        }
    }
}
