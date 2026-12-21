// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Builds detached SQL tables before opening a single destination write.</summary>
internal static class SqliteCatalogTransfer
{
    /// <summary>Loads a consistent snapshot and publishes all selected tables together.</summary>
    /// <param name="write">Destination transaction runner.</param>
    /// <param name="source">Caller-owned snapshot.</param>
    /// <param name="tables">Requested names or an empty list for all user tables.</param>
    /// <param name="batchRows">Maximum records per insertion.</param>
    /// <param name="token">Read and write cancellation.</param>
    /// <returns>Committed row and batch counts and the published version.</returns>
    internal static async ValueTask<SqliteMigrationResult> ImportAsync(
        Func<Func<DatabaseTransaction, CancellationToken, ValueTask>, CancellationToken, ValueTask<long>> write,
        SqliteSnapshot source,
        IReadOnlyList<string> tables,
        int batchRows,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(tables);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchRows);
        token.ThrowIfCancellationRequested();
        var entries = await SqliteImportCatalog.SelectAsync(source, tables, token).ConfigureAwait(false);
        var loaded = new SqlTable[entries.Length];
        var targets = new Dictionary<string, (SqlTable Table, HashSet<string>? NonBinary)>(entries.Length, StringComparer.OrdinalIgnoreCase);
        long rows = 0;
        long batches = 0;
        for (var i = 0; i < entries.Length; i++)
        {
            var result = await SqliteTableLoader.LoadAsync(source, entries[i], batchRows, token).ConfigureAwait(false);
            loaded[i] = result.Table;
            targets.Add(entries[i].Name, (result.Table, SqliteImportIndexes.NonBinaryColumns(result.Info)));
            rows = checked(rows + result.Rows);
            batches = checked(batches + result.Batches);
        }

        await SqliteImportIndexes.ApplyAsync(source, targets, token).ConfigureAwait(false);
        var version = await write(
            (transaction, cancellation) =>
            {
                for (var index = 0; index < loaded.Length; index++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    transaction.StageSqliteTable(entries[index].Name, loaded[index]);
                }

                return ValueTask.CompletedTask;
            },
            token).ConfigureAwait(false);
        return new(rows, batches, version, true);
    }
}
