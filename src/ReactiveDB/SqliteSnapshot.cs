// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB;

/// <summary>Reads immutable SQLite format 3 snapshots without native code.</summary>
/// <remarks>Use OpenWalAsync for a matching immutable database and WAL pair.
/// The caller must supply a consistent snapshot and keep a supplied stream immutable until disposal.</remarks>
[DebuggerDisplay("Pages = {PageCount}, PageSize = {PageSize}")]
public sealed partial class SqliteSnapshot : IAsyncDisposable
{
    /// <summary>Maximum permitted record allocation (64 MiB).</summary>
    private const int MaximumRecordBytes = 67_108_864;

    /// <summary>Immutable snapshot stream.</summary>
    private readonly Stream _stream;

    /// <summary>Optional log stream and committed page locations.</summary>
    private readonly (Stream Log, SqliteWalIndex Index)? _overlay;

    /// <summary>Whether the caller retains stream ownership.</summary>
    private readonly bool _leaveOpen;

    /// <summary>Serializes stream positioning and reads.</summary>
    private readonly SemaphoreSlim _readGate = new(1, 1);

    /// <summary>Strict text decoder selected by the header.</summary>
    private readonly Encoding _encoding;

    /// <summary>Usable bytes per page.</summary>
    private readonly int _usable;

    /// <summary>Whether the schema predates descending index support.</summary>
    private readonly bool _legacyIndexOrder;

    /// <summary>Atomic disposal latch.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the SqliteSnapshot class from validated metadata.</summary>
    /// <param name="stream">Stream input.</param>
    /// <param name="leaveOpen">LeaveOpen input.</param>
    /// <param name="pageSize">PageSize input.</param>
    /// <param name="pageCount">PageCount input.</param>
    /// <param name="reserved">Reserved input.</param>
    /// <param name="encoding">Encoding input.</param>
    /// <param name="overlay">Optional immutable log and page offsets.</param>
    private SqliteSnapshot(Stream stream, bool leaveOpen, int pageSize, uint pageCount, int reserved, (Encoding Text, bool Legacy) encoding, (Stream Log, SqliteWalIndex Index)? overlay = null)
    {
        _stream = stream;
        _overlay = overlay;
        _leaveOpen = leaveOpen;
        PageSize = pageSize;
        PageCount = pageCount;
        _usable = pageSize - reserved;
        (_encoding, _legacyIndexOrder) = encoding;
    }

    /// <summary>Gets the page size in bytes.</summary>
    public int PageSize { get; }

    /// <summary>Gets the number of pages in the snapshot.</summary>
    public uint PageCount { get; }

    /// <summary>Opens a standalone snapshot file, denying write sharing and rejecting journal sidecars.</summary>
    /// <param name="path">Snapshot path.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The reader owning the file.</returns>
    public static async ValueTask<SqliteSnapshot> OpenAsync(string path, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        path = Path.GetFullPath(path);
        RejectSidecars(path);
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, DefaultBufferSize, FileOptions.Asynchronous | FileOptions.RandomAccess);
        try
        {
            RejectSidecars(path);
            return await OpenAsync(stream, false, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            CloseFailedOpen(stream);
            throw;
        }
    }

    /// <summary>Opens a readable, seekable immutable snapshot stream.</summary>
    /// <param name="stream">Caller-provided standalone database snapshot.</param>
    /// <param name="leaveOpen">Whether disposal leaves the stream open.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The snapshot reader. Failed opens leave ownership with the caller.</returns>
    /// <exception cref="ArgumentException">The stream cannot provide seekable reads.</exception>
    /// <exception cref="InvalidDataException">The snapshot header is malformed or truncated.</exception>
    public static async ValueTask<SqliteSnapshot> OpenAsync(Stream stream, bool leaveOpen, CancellationToken cancellationToken)
    {
        RequireSnapshotStream(stream);
        var header = await ReadHeaderAsync(stream, cancellationToken).ConfigureAwait(false);
        var pageSize = ValidateLayout(header);
        var pages = ValidateLength(header, stream.Length, pageSize);
        var encoding = ReadEncoding(header);
        return new(stream, leaveOpen, pageSize, pages, header[ReservedOffset], encoding);
    }

    /// <summary>Enumerates the sqlite_schema catalog.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Catalog entries.</returns>
    public async IAsyncEnumerable<SqliteSchemaEntry> ReadSchemaAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var row in ReadTreeAsync(1, cancellationToken).ConfigureAwait(false))
        {
            yield return DecodeSchema(row);
        }
    }

    /// <summary>Streams physical records of a rowid table in rowid order.</summary>
    /// <param name="tableName">Table name, matched without case sensitivity.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Table records.</returns>
    /// <exception cref="ArgumentException">The table name is empty.</exception>
    public IAsyncEnumerable<SqliteRow> ReadTableAsync(string tableName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        return ReadTableCoreAsync(tableName, null, cancellationToken);
    }

    /// <summary>Streams WITHOUT ROWID records in primary-key order with primary-key fields first.</summary>
    /// <param name="tableName">Table name, matched without case sensitivity.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Physical key-first records.</returns>
    /// <exception cref="ArgumentException">The name is empty or does not identify a table.</exception>
    /// <exception cref="NotSupportedException">The table does not have index-tree storage.</exception>
    public IAsyncEnumerable<IReadOnlyList<object?>> ReadWithoutRowIdAsync(string tableName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        return ReadIndexTreeAsync(tableName, cancellationToken);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        try
        {
            if (!_leaveOpen)
            {
                await _stream.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            _readGate.Dispose();
            if (!_leaveOpen && _overlay is { } overlay)
            {
                await overlay.Log.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>Closes a read-only file after header validation fails.</summary>
    /// <param name="stream">Untransferred snapshot file.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void CloseFailedOpen(FileStream stream) => stream.Dispose();

    /// <summary>Rejects snapshots accompanied by transaction state.</summary>
    /// <param name="path">Path input.</param>
    /// <exception cref="NotSupportedException">The storage layout is unsupported.</exception>
    private static void RejectSidecars(string path)
    {
        if (File.Exists($"{path}-wal") || File.Exists($"{path}-journal") || File.Exists($"{path}-shm"))
        {
            throw new NotSupportedException("SQLite sidecars require recovery or checkpointing before snapshot export.");
        }
    }

    /// <summary>Looks up a table and enumerates its tree.</summary>
    /// <param name="tableName">TableName input.</param>
    /// <param name="range">Optional inclusive rowid bounds.</param>
    /// <param name="cancellationToken">CancellationToken input.</param>
    /// <returns>Physical table records.</returns>
    /// <exception cref="ArgumentException">The requested name does not identify readable table storage.</exception>
    /// <exception cref="NotSupportedException">The storage layout is unsupported.</exception>
    private async IAsyncEnumerable<SqliteRow> ReadTableCoreAsync(string tableName, RowRange? range, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var root = await ResolveTableAsync(tableName, cancellationToken).ConfigureAwait(false);
        await foreach (var row in ReadTreeAsync(root.RootPage, cancellationToken, range).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Resolves shared table storage metadata.</summary>
    /// <param name="tableName">Requested table name.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The physical table entry.</returns>
    /// <exception cref="ArgumentException">The table was not found.</exception>
    /// <exception cref="NotSupportedException">The table has no physical storage.</exception>
    private async ValueTask<SqliteSchemaEntry> ResolveTableAsync(string tableName, CancellationToken cancellationToken)
    {
        SqliteSchemaEntry? table = null;
        var cursor = ReadSchemaAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);
        try
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                var entry = cursor.Current;
                if (entry.Type == "table" && string.Equals(entry.Name, tableName, StringComparison.OrdinalIgnoreCase))
                {
                    table = entry;
                }
            }
        }
        finally
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
        }

        if (table is null)
        {
            throw new ArgumentException("SQLite table was not found.", nameof(tableName));
        }

        if (table.RootPage == 0)
        {
            throw new NotSupportedException("Virtual tables do not have readable physical storage.");
        }

        return table;
    }

    /// <summary>Validates one catalog record.</summary>
    /// <param name="row">Row input.</param>
    /// <returns>Validated catalog entry.</returns>
    /// <exception cref="InvalidDataException">Snapshot fields or record boundaries are invalid.</exception>
    private SqliteSchemaEntry DecodeSchema(SqliteRow row)
    {
        var v = row.Values;
        if (v.Count != SchemaColumnCount || v[0] is not string type || v[1] is not string name || v[SchemaTableNameIndex] is not string table)
        {
            throw new InvalidDataException("Invalid SQLite schema names.");
        }

        var root = ValidateSchemaStorage(v);
        return new(type, name, table, root, (string?)v[SchemaSqlIndex]);
    }

    /// <summary>Checks catalog storage metadata.</summary>
    /// <param name="values">Catalog field values.</param>
    /// <returns>Validated root page.</returns>
    /// <exception cref="InvalidDataException">Snapshot fields or record boundaries are invalid.</exception>
    private uint ValidateSchemaStorage(IReadOnlyList<object?> values)
    {
        if (values[SchemaRootIndex] is not long root || root < 0 || root > PageCount)
        {
            throw new InvalidDataException("Invalid SQLite schema root.");
        }

        if (values[SchemaSqlIndex] is not null && values[SchemaSqlIndex] is not string)
        {
            throw new InvalidDataException("Invalid SQLite schema SQL field.");
        }

        return (uint)root;
    }

    /// <summary>Reads exactly one validated page under the stream gate.</summary>
    /// <param name="number">Number input.</param>
    /// <param name="cancellationToken">CancellationToken input.</param>
    /// <returns>Complete page bytes.</returns>
    /// <exception cref="InvalidDataException">Snapshot fields or record boundaries are invalid.</exception>
    private async ValueTask<byte[]> ReadPageAsync(uint number, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (number == 0 || number > PageCount)
        {
            throw new InvalidDataException("SQLite page reference is out of range.");
        }

        var page = new byte[PageSize];
        await _readGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var source = _stream;
            if (_overlay is { } overlay && overlay.Index.TryGetOffset(number, out var offset))
            {
                source = overlay.Log;
                source.Position = offset;
            }
            else
            {
                source.Position = ((long)number - 1) * PageSize;
            }

            await source.ReadExactlyAsync(page, cancellationToken).ConfigureAwait(false);
        }
        catch (EndOfStreamException ex)
        {
            throw new InvalidDataException("Truncated SQLite page.", ex);
        }
        finally
        {
            _ = _readGate.Release();
        }

        return page;
    }
}
