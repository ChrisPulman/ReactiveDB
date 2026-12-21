// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Opens an immutable database and its matching write-ahead log.</summary>
public sealed partial class SqliteSnapshot
{
    /// <summary>Reads the last committed snapshot from an immutable SQLite database and WAL pair.</summary>
    /// <param name="database">Readable, seekable database copy in WAL mode.</param>
    /// <param name="wal">Matching readable, seekable log copy.</param>
    /// <param name="leaveOpen">Whether disposal leaves both streams open.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The snapshot reader. Failed opens leave both streams with the caller.</returns>
    /// <exception cref="ArgumentException">The two inputs refer to the same stream.</exception>
    /// <exception cref="InvalidDataException">The log changes the database page layout.</exception>
    /// <remarks>Capture both files together offline. SQLite does not provide a database identity in the log.
    /// An incomplete or invalid trailing frame ends replay at the preceding valid commit.</remarks>
    public static async ValueTask<SqliteSnapshot> OpenWalAsync(Stream database, Stream wal, bool leaveOpen, CancellationToken cancellationToken)
    {
        const byte walVersion = 2;
        RequireSnapshotStream(database);
        RequireSnapshotStream(wal);
        if (ReferenceEquals(database, wal))
        {
            throw new ArgumentException("The WAL must be a separate stream.", nameof(wal));
        }

        var header = await ReadHeaderAsync(database, cancellationToken).ConfigureAwait(false);
        var size = ValidateLayout(header, walVersion);
        var pages = ValidateLength(header, database.Length, size);
        var index = await SqliteWalReader.ReadAsync(wal, size, pages, cancellationToken).ConfigureAwait(false);
        if (index.TryGetOffset(1, out var offset))
        {
            var reserved = header[ReservedOffset];
            wal.Position = offset;
            await wal.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
            if (ValidateLayout(header, walVersion) != size || header[ReservedOffset] != reserved)
            {
                throw new InvalidDataException("The WAL changes the SQLite page layout.");
            }
        }

        _ = ValidateLength(header, (long)index.PageCount * size, size);
        return new(database, leaveOpen, size, index.PageCount, header[ReservedOffset], ReadEncoding(header), (wal, index));
    }

    /// <summary>Checks the capabilities required for random access.</summary>
    /// <param name="stream">Database or log stream.</param>
    /// <exception cref="ArgumentException">The stream does not support random reads.</exception>
    private static void RequireSnapshotStream(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead || !stream.CanSeek)
        {
            throw new ArgumentException("A readable, seekable snapshot stream is required.", nameof(stream));
        }
    }

    /// <summary>Reads the physical database header.</summary>
    /// <param name="stream">Database stream.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The fixed-size header.</returns>
    /// <exception cref="InvalidDataException">The header is incomplete.</exception>
    private static async ValueTask<byte[]> ReadHeaderAsync(Stream stream, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var header = new byte[HeaderBytes];
        stream.Position = 0;
        try
        {
            await stream.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
        }
        catch (EndOfStreamException ex)
        {
            throw new InvalidDataException("Truncated SQLite header.", ex);
        }

        return header;
    }
}
