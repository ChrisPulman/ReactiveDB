// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Seeks physical rowid records without materializing skipped payloads.</summary>
public sealed partial class SqliteSnapshot
{
    /// <summary>Looks up one physical record by its signed SQLite rowid.</summary>
    /// <param name="tableName">Literal table name.</param>
    /// <param name="rowId">Signed row identifier.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>The physical row, or null if the key is absent.</returns>
    public async ValueTask<SqliteRow?> ReadRowAsync(string tableName, long rowId, CancellationToken cancellationToken)
    {
        await using var cursor = ReadRowRangeAsync(tableName, rowId, rowId, cancellationToken).GetAsyncEnumerator(cancellationToken);
        return await cursor.MoveNextAsync().ConfigureAwait(false) ? cursor.Current : null;
    }

    /// <summary>Streams an inclusive interval in signed rowid order.</summary>
    /// <param name="tableName">Literal table name.</param>
    /// <param name="minRowId">First rowid to include.</param>
    /// <param name="maxRowId">Last rowid to include.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Physical rows whose rowids fall within the interval.</returns>
    /// <exception cref="ArgumentException">The table name is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The upper bound precedes the lower bound.</exception>
    public IAsyncEnumerable<SqliteRow> ReadRowRangeAsync(string tableName, long minRowId, long maxRowId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxRowId, minRowId);
        return ReadTableCoreAsync(tableName, new(minRowId, maxRowId), cancellationToken);
    }

    /// <summary>Finds the first separator or leaf key greater than or equal to a signed target.</summary>
    /// <param name="page">Validated table page.</param>
    /// <param name="start">Page header offset.</param>
    /// <param name="count">Cell count.</param>
    /// <param name="target">Inclusive search key.</param>
    /// <returns>Cell slot or the count for the rightmost child or past the last record.</returns>
    private int LowerBound(byte[] page, int start, int count, long target)
    {
        var interior = page[start] == TableInterior;
        var header = interior ? InteriorHeaderBytes : LeafHeaderBytes;
        var content = CellContentStart(page, start);
        var low = 0;
        while (low < count)
        {
            var middle = low + ((count - low) >> 1);
            var offset = CellOffset(page, start + header + (middle * sizeof(ushort)), content);
            if (interior)
            {
                Require(offset, sizeof(uint), _usable);
                offset += sizeof(uint);
            }
            else
            {
                _ = ReadVarint(page, ref offset, _usable);
            }

            var key = unchecked((long)ReadVarint(page, ref offset, _usable));
            if (key < target)
            {
                low = middle + 1;
            }
            else
            {
                count = middle;
            }
        }

        return low;
    }

    /// <summary>Inclusive signed rowid bounds.</summary>
    /// <param name="Minimum">First key.</param>
    /// <param name="Maximum">Last key.</param>
    private readonly record struct RowRange(long Minimum, long Maximum);
}
