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
        var plans = new Dictionary<string, SqliteImportPlan>(entries.Length, StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            token.ThrowIfCancellationRequested();
            plans.Add(entry.Name, new(entry));
        }

        var targets = new Dictionary<string, (SqlTable Table, HashSet<string>? NonBinary)>(entries.Length, StringComparer.OrdinalIgnoreCase);
        long rows = 0;
        long batches = 0;
        for (var i = 0; i < entries.Length; i++)
        {
            var result = await SqliteTableLoader.LoadAsync(source, entries[i], plans, batchRows, token).ConfigureAwait(false);
            targets.Add(entries[i].Name, (result.Table, plans[entries[i].Name].NonBinary));
            rows = checked(rows + result.Rows);
            batches = checked(batches + result.Batches);
        }

        await SqliteImportIndexes.ApplyAsync(source, targets, token).ConfigureAwait(false);
        var relations = await RestoreAsync(targets, token).ConfigureAwait(false);
        var version = await write(
            (transaction, cancellation) =>
            {
                foreach (var (name, target) in targets)
                {
                    cancellation.ThrowIfCancellationRequested();
                    transaction.StageSqliteTable(name, target.Table);
                }

                transaction.Relations = transaction.Relations.AddRange(relations);
                return ValueTask.CompletedTask;
            },
            token).ConfigureAwait(false);
        return new(rows, batches, version, true);
    }

    /// <summary>Checks every imported foreign key and rebuilds child counts against the detached catalog.</summary>
    /// <param name="targets">Loaded tables, including all unique indexes.</param>
    /// <param name="token">Cancellation between rows and declarations.</param>
    /// <returns>Validated relations ready for publication.</returns>
    private static async ValueTask<List<SqlRelation>> RestoreAsync(Dictionary<string, (SqlTable Table, HashSet<string>? NonBinary)> targets, CancellationToken token)
    {
        var work = new RelationRecoveryWork(null, token);
        var relations = new List<SqlRelation>();
        foreach (var (name, target) in targets)
        {
            foreach (var reference in target.Table.Layout.References)
            {
                await work.CheckpointAsync().ConfigureAwait(false);
                var parent = targets[reference.Parent].Table;
                var relation = SqlRelation.Bind(name, target.Table.Layout, reference, parent.Layout);
                relations.Add(await relation.RestoreAsync(target.Table, parent, work).ConfigureAwait(false));
            }
        }

        return relations;
    }
}
