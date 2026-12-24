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
    /// <param name="indexMode">Policy for unsupported indexes.</param>
    /// <param name="token">Read and write cancellation.</param>
    /// <returns>Committed row and batch counts and the published version.</returns>
    internal static async ValueTask<SqliteMigrationResult> ImportAsync(
        Func<Func<DatabaseTransaction, CancellationToken, ValueTask>, CancellationToken, ValueTask<long>> write,
        SqliteSnapshot source,
        IReadOnlyList<string> tables,
        int batchRows,
        SqliteIndexImportMode indexMode,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(tables);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchRows);
        token.ThrowIfCancellationRequested();
        var functions = source.CaptureFunctions(token);
        var (entries, plans, indexes) = await SqliteImportIndexes.PlanAsync(source, tables, indexMode, token).ConfigureAwait(false);
        var targets = new Dictionary<string, SqlTable>(entries.Length, StringComparer.OrdinalIgnoreCase);
        long rows = 0;
        long batches = 0;
        for (var i = 0; i < entries.Length; i++)
        {
            var result = await SqliteTableLoader.LoadAsync(source, entries[i], plans, batchRows, functions, token).ConfigureAwait(false);
            targets.Add(entries[i].Name, result.Table);
            rows = checked(rows + result.Rows);
            batches = checked(batches + result.Batches);
        }

        SqliteImportIndexes.Apply(indexes, targets, token, indexMode);
        var relations = await RestoreAsync(targets, token).ConfigureAwait(false);
        var version = await write(
            (transaction, cancellation) =>
            {
                foreach (var (name, target) in targets)
                {
                    cancellation.ThrowIfCancellationRequested();
                    transaction.StageSqliteTable(name, target);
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
    private static async ValueTask<List<SqlRelation>> RestoreAsync(Dictionary<string, SqlTable> targets, CancellationToken token)
    {
        var work = new RelationRecoveryWork(null, token);
        var relations = new List<SqlRelation>();
        foreach (var (name, target) in targets)
        {
            foreach (var reference in target.Layout.References)
            {
                await work.CheckpointAsync().ConfigureAwait(false);
                var parent = targets[reference.Parent];
                var relation = SqlRelation.Bind(name, target.Layout, reference, parent.Layout);
                relations.Add(await relation.RestoreAsync(target, parent, work).ConfigureAwait(false));
            }
        }

        return relations;
    }
}
