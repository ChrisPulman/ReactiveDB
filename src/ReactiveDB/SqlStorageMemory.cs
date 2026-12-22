// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Estimates logical row slot storage from catalog metadata.</summary>
internal static class SqlStorageMemory
{
    /// <summary>Counts pointer-sized column slots in physical tables, excluding views.</summary>
    /// <param name="tables">Captured table catalog.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Estimated logical row slot bytes.</returns>
    internal static long Estimate(ImmutableDictionary<string, ITableState> tables, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        long total = 0;
        foreach (var table in tables.Values)
        {
            token.ThrowIfCancellationRequested();
            if (table.RowCount is not { } rows)
            {
                continue;
            }

            total = checked(total + (rows * table.ColumnNames.LongCount() * IntPtr.Size));
        }

        return total;
    }
}
