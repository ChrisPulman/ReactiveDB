// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Measures checkpoint file length and published journal storage without decoding table values.</summary>
internal static class SqlStorageFiles
{
    /// <summary>Measures file length, database blocks and physical journal bytes.</summary>
    /// <param name="path">Checkpoint path.</param>
    /// <param name="token">Cancels discovery and header reads.</param>
    /// <returns>Checkpoint bytes, block size, block count, journal bytes and format.</returns>
    internal static async ValueTask<(long Bytes, long BlockSize, long Blocks, long WalBytes, string Format)> MeasureAsync(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var checkpoint = new FileInfo(path);
        var modified = checkpoint.LastWriteTimeUtc;
        var bytes = checkpoint.Exists ? checkpoint.Length : 0;
        var (size, format) = checkpoint.Exists ? await HeaderAsync(path, bytes, token).ConfigureAwait(false) : (0L, "Empty");
        var files = await JournalRecoveryWork.DiscoverAsync(path, token).ConfigureAwait(false);
        var wal = 0L;
        foreach (var file in files.Values)
        {
            token.ThrowIfCancellationRequested();
            wal = checked(wal + new FileInfo(file).Length);
        }

        var current = await JournalRecoveryWork.DiscoverAsync(path, token).ConfigureAwait(false);
        ValidateCapture(checkpoint, modified, bytes, files.Keys.SequenceEqual(current.Keys));
        return (bytes, size, size == 0 ? 0 : bytes / size, wal, format);
    }

    /// <summary>Rejects mixed publication boundaries instead of reporting inconsistent totals.</summary>
    /// <param name="checkpoint">Checkpoint directory entry.</param>
    /// <param name="modified">Original last-write stamp.</param>
    /// <param name="bytes">Original length.</param>
    /// <param name="sameJournal">Whether the same commits are still present.</param>
    /// <exception cref="IOException">A storage publication changed the sampled files.</exception>
    internal static void ValidateCapture(FileInfo checkpoint, DateTime modified, long bytes, bool sameJournal)
    {
        checkpoint.Refresh();
        if (!sameJournal || checkpoint.LastWriteTimeUtc != modified || (checkpoint.Exists ? checkpoint.Length : 0) != bytes)
        {
            throw new IOException("Storage changed during inspection.");
        }
    }

    /// <summary>Reads only the framing required for physical block accounting.</summary>
    /// <param name="path">Checkpoint location.</param>
    /// <param name="bytes">Observed file length.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Block size and format.</returns>
    /// <exception cref="InvalidDataException">The checkpoint is truncated or has invalid framing.</exception>
    private static async ValueTask<(long Size, string Format)> HeaderAsync(string path, long bytes, CancellationToken token)
    {
        if (bytes <= System.Security.Cryptography.SHA256.HashSizeInBytes)
        {
            throw new InvalidDataException("Truncated checkpoint header.");
        }

        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.Asynchronous | FileOptions.RandomAccess);
        var head = new byte[sizeof(long) + sizeof(ushort)];
        await stream.ReadExactlyAsync(head, token).ConfigureAwait(false);
        if (ProtectedHead.IsProtected(head))
        {
            return (CheckpointPageFile.PageSize, "Encrypted");
        }

        var prefix = head[..sizeof(long)];
        if (CheckpointPages.IsPaged(prefix))
        {
            await ValidatePageAsync(stream, bytes, token).ConfigureAwait(false);
            return (CheckpointPages.PageSize, "RDBPAGE1");
        }

        if (CheckpointPageFile.IsFormat3(prefix) || await CheckpointPageFile.HasSecondarySuperblockAsync(stream, token).ConfigureAwait(false))
        {
            _ = await CheckpointPageFile.ReadRootsAsync(stream, token).ConfigureAwait(false);
            return (CheckpointPageFile.PageSize, "RDBRX003");
        }

        return (bytes, "Legacy");
    }

    /// <summary>Checks that the paged checkpoint's first header describes the sampled length.</summary>
    /// <param name="stream">Checkpoint stream.</param>
    /// <param name="bytes">Observed checkpoint length.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Completion of the header check.</returns>
    /// <exception cref="InvalidDataException">A page is incomplete or has invalid framing.</exception>
    private static async ValueTask ValidatePageAsync(FileStream stream, long bytes, CancellationToken token)
    {
        if (bytes % CheckpointPages.PageSize != 0)
        {
            throw new InvalidDataException("Truncated checkpoint page.");
        }

        var page = new byte[CheckpointPages.PageSize];
        stream.Position = 0;
        await stream.ReadExactlyAsync(page, token).ConfigureAwait(false);
        var total = BinaryPrimitives.ReadInt64LittleEndian(page.AsSpan(CheckpointPages.TotalOffset));
        CheckpointPages.ValidatePage(page, 0, bytes / CheckpointPages.PageSize, total);
        if (BinaryPrimitives.ReadInt32LittleEndian(page.AsSpan(CheckpointPages.LengthOffset)) != Math.Min(total, CheckpointPages.Capacity))
        {
            throw new InvalidDataException("Inconsistent checkpoint page payload length.");
        }
    }
}
