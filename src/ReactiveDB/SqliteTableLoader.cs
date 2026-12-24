// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Loads one SQLite table into a detached runtime SQL table using bounded insert batches.</summary>
internal static class SqliteTableLoader
{
    /// <summary>Profiles storage, binds a compatible schema and validates every imported logical row.</summary>
    /// <param name="source">Pinned SQLite snapshot.</param>
    /// <param name="entry">Source table schema entry.</param>
    /// <param name="plans">Selected source schemas and key constraints.</param>
    /// <param name="batchRows">Positive maximum number of records per insertion.</param>
    /// <param name="functions">Function registrations captured for this transfer.</param>
    /// <param name="token">Cancellation during profiling, reading and insertion.</param>
    /// <returns>The private loaded table and counts of imported rows and nonempty insertion batches.</returns>
    internal static async ValueTask<(SqlTable Table, long Rows, long Batches)> LoadAsync(
        SqliteSnapshot source,
        SqliteSchemaEntry entry,
        Dictionary<string, SqliteImportPlan> plans,
        int batchRows,
        SqliteFunctionScope functions,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var plan = plans[entry.Name];
        var info = plan.Info;
        var readers = SqliteGeneratedPlan.Bind(info, functions);
        var profiles = await source.ProfileAsync(entry.RootPage, info, readers, token).ConfigureAwait(false);
        var table = new SqlTable(plan.Declaration(profiles, plans));
        const int initialCapacity = 4096;
        var batch = new List<SqlRecord>(Math.Min(initialCapacity, batchRows));
        long rows = 0;
        long batches = 0;
        var cursor = source.ReadImportRowsAsync(entry.RootPage, info, readers, token).GetAsyncEnumerator(token);
        try
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                var values = cursor.Current;
                token.ThrowIfCancellationRequested();
                batch.Add(table.Layout.Build(values, null));
                rows = checked(rows + 1);
                if (batch.Count != batchRows)
                {
                    continue;
                }

                _ = await table.Data.InsertAsync(batch, token).ConfigureAwait(false);
                batches = checked(batches + 1);
                batch.Clear();
            }
        }
        finally
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
        }

        if (batch.Count != 0)
        {
            _ = await table.Data.InsertAsync(batch, token).ConfigureAwait(false);
            batches = checked(batches + 1);
        }

        // Bulk insertion bypasses SQL writers. Build declared unique indexes once before resolving foreign keys.
        if (table.Indexes.Length != 0)
        {
            table.RecoverIndexes(null, ((IDictionary<object, SqlRecord>)table.Data.Current.Rows).Keys, token);
        }

        return (table, rows, batches);
    }
}
