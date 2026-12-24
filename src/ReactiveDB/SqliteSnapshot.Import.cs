// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Streams declaration-ordered values and storage profiles for snapshot imports.</summary>
public sealed partial class SqliteSnapshot
{
    /// <summary>Profiles actual logical storage classes without allocating projected row arrays.</summary>
    /// <param name="root">Validated table root page.</param>
    /// <param name="info">Validated column layout.</param>
    /// <param name="readers">Logical readers shared between profiling and insertion.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>One mutable storage profile per declared column.</returns>
    internal async ValueTask<SqliteStorageProfile[]> ProfileAsync(
        uint root,
        SqliteTableInfo info,
        Func<SqliteLogicalRow, object?>[]? readers,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var profiles = new SqliteStorageProfile[info.Columns.Count];
        var cursor = ReadLogicalRowsAsync(root, info, token).GetAsyncEnumerator(token);
        try
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                var row = cursor.Current;
                token.ThrowIfCancellationRequested();
                for (var index = 0; index < profiles.Length; index++)
                {
                    var value = readers is null ? row.Read(info.Columns[index]) : readers[index](row);
                    profiles[index].Observe(value);
                }
            }
        }
        finally
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
        }

        return profiles;
    }

    /// <summary>Streams logical field values in declaration order for import.</summary>
    /// <param name="root">Validated table root page.</param>
    /// <param name="info">Validated column layout.</param>
    /// <param name="readers">Logical readers shared between profiling and insertion.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>One declaration-ordered array per logical row.</returns>
    internal async IAsyncEnumerable<object?[]> ReadImportRowsAsync(
        uint root,
        SqliteTableInfo info,
        Func<SqliteLogicalRow, object?>[]? readers,
        [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await foreach (var row in ReadLogicalRowsAsync(root, info, token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var values = new object?[info.Columns.Count];
            for (var index = 0; index < values.Length; index++)
            {
                values[index] = readers is null ? row.Read(info.Columns[index]) : readers[index](row);
            }

            yield return values;
        }
    }
}
