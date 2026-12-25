// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Finds changes whose rows are no longer as they were read.</summary>
internal static class Conflicts
{
    /// <summary>Reads the stored rows of ReactiveDB changes and compares them with their values when they were read.</summary>
    /// <param name="transaction">Transaction.</param>
    /// <param name="dialect">Writes names and literals.</param>
    /// <param name="plan">Changes.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Every change whose row is different or gone.</returns>
    internal static async ValueTask<IReadOnlyList<RowConflict>> FindAsync(DatabaseTransaction transaction, ISqlDialect dialect, ChangePlan plan, CancellationToken cancellationToken)
    {
        var keys = plan.Existing().ConvertAll(static change => change.Key);
        return Find(plan, await ReadAsync(transaction, dialect, plan, keys, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Reads the stored rows of a ReactiveDB table with certain keys.</summary>
    /// <param name="transaction">Transaction.</param>
    /// <param name="dialect">Writes names and literals.</param>
    /// <param name="plan">Changes of the table.</param>
    /// <param name="wanted">Keys.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Rows by key.</returns>
    internal static async ValueTask<Dictionary<RowKey, object?[]>> ReadAsync(
        DatabaseTransaction transaction,
        ISqlDialect dialect,
        ChangePlan plan,
        List<RowKey> wanted,
        CancellationToken cancellationToken)
    {
        var keys = new NativeKeys(dialect, plan.Table, plan.Key);
        var projector = new RowProjector(plan.Table.Columns);
        var current = new Dictionary<RowKey, object?[]>(wanted.Count);
        foreach (var group in wanted.Chunk(NativeKeys.GroupSize))
        {
            var statement = keys.AppendSeek(new($"SELECT * FROM {dialect.Relation(plan.Table.Item)}"), group);
            await foreach (var row in statement.Query(transaction, cancellationToken).ConfigureAwait(false))
            {
                var values = projector.FromNamed(row);
                current[RowKey.Of(values, plan.Key)] = values;
            }
        }

        return current;
    }

    /// <summary>Compares the original values of changes with the stored rows.</summary>
    /// <param name="plan">Changes.</param>
    /// <param name="current">Stored rows by key.</param>
    /// <returns>Every change whose row is different or gone, in the order of the changes.</returns>
    internal static IReadOnlyList<RowConflict> Find(ChangePlan plan, Dictionary<RowKey, object?[]> current)
    {
        var conflicts = new List<RowConflict>();
        foreach (var change in plan.Existing())
        {
            var stored = current.GetValueOrDefault(change.Key);
            if (stored is null || !ValueComparer.SameRow(change.Original, stored, plan.Table.Columns.Count))
            {
                conflicts.Add(new(change.Index, stored));
            }
        }

        conflicts.Sort(static (left, right) => left.Index.CompareTo(right.Index));
        return conflicts;
    }
}
