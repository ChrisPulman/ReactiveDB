// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Manages immutable commit files associated with one database checkpoint.</summary>
internal static class JournalFiles
{
    /// <summary>Creates the log directory and selects a fixed-width segment name.</summary>
    /// <param name="path">Database checkpoint.</param>
    /// <param name="version">New commit number.</param>
    /// <returns>Final segment path.</returns>
    internal static string Destination(string path, long version)
    {
        var directory = Directory.CreateDirectory($"{path}.wal");
        return Path.Combine(directory.FullName, $"{version:D20}.wal");
    }

    /// <summary>Recovers a contiguous sequence of fully published transactions.</summary>
    /// <param name="path">Database checkpoint.</param>
    /// <param name="schema">Registered codecs.</param>
    /// <param name="snapshot">Last checkpoint state.</param>
    /// <param name="protection">Keys of an encrypted database, or null.</param>
    /// <param name="pending">Receives every replayed segment, or null.</param>
    /// <param name="cancellationToken">Cancels recovery.</param>
    /// <returns>The final committed catalog.</returns>
    /// <exception cref="InvalidDataException">The journal has a gap or its checkpoint is missing.</exception>
    internal static async ValueTask<DatabaseSnapshot> RecoverAsync(
        string path,
        DatabaseSchema schema,
        DatabaseSnapshot snapshot,
        DatabaseProtection? protection,
        PendingSegments? pending,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        foreach (var (version, file) in await JournalRecoveryWork.DiscoverAsync(path, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (version <= snapshot.Version)
            {
                continue;
            }

            if (snapshot.Version == 0 || version != snapshot.Version + 1)
            {
                throw new InvalidDataException("Missing checkpoint or intermediate journal segment.");
            }

            using var document = protection is null
                ? await ReadAsync(file, cancellationToken).ConfigureAwait(false)
                : await protection.ReadSegmentAsync(file, version, cancellationToken).ConfigureAwait(false);
            snapshot = schema.Replay(document.RootElement, snapshot, cancellationToken);
            pending?.Add(version, new FileInfo(file).Length);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return snapshot;
    }

    /// <summary>Removes one bounded batch of captured segments covered by a published checkpoint.</summary>
    /// <param name="segments">Ordered discovery captured before checkpoint publication.</param>
    /// <param name="version">Highest checkpointed transaction.</param>
    /// <returns>Whether another batch may remain.</returns>
    internal static bool Prune(IEnumerator<KeyValuePair<long, string>> segments, long version)
    {
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentOutOfRangeException.ThrowIfNegative(version);
        const int batchSize = 64;
        for (var count = 0; count < batchSize; count++)
        {
            if (!segments.MoveNext() || segments.Current.Key > version)
            {
                return false;
            }

            File.Delete(segments.Current.Value);
        }

        return true;
    }

    /// <summary>Checks the entire file before invoking a codec.</summary>
    /// <param name="path">Journal segment or checkpoint.</param>
    /// <param name="cancellationToken">Cancels file input.</param>
    /// <returns>Owned JSON document with a verified payload.</returns>
    /// <exception cref="InvalidDataException">Truncated or corrupted file.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ValueTask<JsonDocument> ReadAsync(string path, CancellationToken cancellationToken) => ReadAsync(path, null, cancellationToken);

    /// <summary>Checks the entire file before invoking a codec.</summary>
    /// <param name="path">Journal segment or checkpoint.</param>
    /// <param name="identity">Receives a verified generation 3 superblock database identity; unchanged for other formats.</param>
    /// <param name="cancellationToken">Cancels file input.</param>
    /// <returns>Owned JSON document with a verified payload.</returns>
    /// <exception cref="InvalidDataException">Truncated or corrupted file.</exception>
    internal static async ValueTask<JsonDocument> ReadAsync(string path, StrongBox<Guid>? identity, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1, useAsync: true);
        _ = ValidateLength(stream.Length);
        var prefix = new byte[sizeof(long)];
        await stream.ReadExactlyAsync(prefix, cancellationToken).ConfigureAwait(false);
        stream.Position = 0;
        var paged = CheckpointPages.IsPaged(prefix);
        if (CheckpointPageFile.IsFormat3(prefix) || (!paged && await CheckpointPageFile.HasSecondarySuperblockAsync(stream, cancellationToken).ConfigureAwait(false)))
        {
            return await CheckpointPageFile.ReadAsync(stream, identity, cancellationToken).ConfigureAwait(false);
        }

        ReadOnlyMemory<byte> payload;
        if (paged)
        {
            payload = await CheckpointPages.ReadAsync(stream, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            var bytes = new byte[ValidateLength(stream.Length)];
            await stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
            const int size = SHA256.HashSizeInBytes;
            if (!(await JournalRecoveryWork.HashAsync(bytes.AsMemory(size), cancellationToken).ConfigureAwait(false)).AsSpan().SequenceEqual(bytes.AsSpan(0, size)))
            {
                throw new InvalidDataException("Incomplete or corrupt ReactiveDB checkpoint or journal segment.");
            }

            payload = bytes.AsMemory(size);
        }

        return await JournalRecoveryWork.ParseAsync(payload, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Checks the framing and runtime array limit before allocating a file buffer.</summary>
    /// <param name="length">Length of the opened file.</param>
    /// <returns>Safe buffer length.</returns>
    /// <exception cref="InvalidDataException">The file cannot contain a payload or fit in a byte array.</exception>
    internal static int ValidateLength(long length)
    {
        if (length <= SHA256.HashSizeInBytes || length > Array.MaxLength)
        {
            throw new InvalidDataException("Incomplete or oversized ReactiveDB checkpoint or journal segment.");
        }

        return (int)length;
    }
}
