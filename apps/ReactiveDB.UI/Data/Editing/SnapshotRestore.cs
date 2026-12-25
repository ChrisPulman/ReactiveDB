// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Returns the rows of ReactiveDB tables to an earlier state, unless somebody changed them again.</summary>
/// <param name="dialect">Writes names and literals.</param>
internal sealed class SnapshotRestore(ISqlDialect dialect)
{
    /// <summary>Lists the changes that turn one state of the tables into an earlier one.</summary>
    /// <param name="before">State to return to.</param>
    /// <param name="after">State to leave.</param>
    /// <param name="tables">Tables.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>Tables with changes, referenced tables first.</returns>
    /// <exception cref="InvalidOperationException">The structure of a table is different, or a value cannot be written again.</exception>
    internal async ValueTask<List<(TableModel Table, List<RowChange> Changes)>> FindAsync(
        DatabaseSnapshot before,
        DatabaseSnapshot after,
        IReadOnlyList<TableModel> tables,
        CancellationToken cancellationToken)
    {
        var found = new List<(TableModel Table, List<RowChange> Changes)>();
        foreach (var table in TableOrder.Sort(tables))
        {
            using var comparer = new RowComparer(
                CompareSide.FromNamed(table.Item.Name, table, dialect, before.QuerySql),
                CompareSide.FromNamed(table.Item.Name, table, dialect, after.QuerySql));
            var converter = new DifferenceChanges(comparer, table, true);
            var changes = new List<RowChange>();
            await foreach (var difference in comparer.CompareAsync(cancellationToken).ConfigureAwait(false))
            {
                var change = converter.Convert(difference);
                CheckValues(table, change);
                changes.Add(change);
            }

            if (changes.Count != 0)
            {
                found.Add((table, changes));
            }
        }

        return found;
    }

    /// <summary>Applies changes in one transaction.</summary>
    /// <param name="transaction">Transaction.</param>
    /// <param name="tables">Changes, referenced tables first.</param>
    /// <param name="policy">What happens to rows that were changed again.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The number of restored rows.</returns>
    /// <exception cref="UndoConflictException">Rows were changed again.</exception>
    /// <exception cref="RowChangeException">A constraint refuses an earlier row.</exception>
    internal async ValueTask<long> ApplyAsync(
        DatabaseTransaction transaction,
        List<(TableModel Table, List<RowChange> Changes)> tables,
        UndoConflictPolicy policy,
        CancellationToken cancellationToken)
    {
        var conflicts = new List<UndoConflict>();
        var waiting = new List<WaitingGroup>();
        var writers = new List<NativeEditWriter>();
        long restored = 0;
        foreach (var (table, changes) in tables)
        {
            var plan = await PlanAsync(transaction, table, changes, (policy, conflicts), cancellationToken).ConfigureAwait(false);
            restored += plan.Count;
            writers.Add(new(transaction, dialect, plan) { Waiting = waiting });
        }

        if (conflicts.Count != 0)
        {
            throw new UndoConflictException(conflicts);
        }

        for (var index = writers.Count - 1; index >= 0; index--)
        {
            await writers[index].DeleteAsync(cancellationToken).ConfigureAwait(false);
        }

        foreach (var writer in writers)
        {
            _ = await writer.StoreAsync(cancellationToken).ConfigureAwait(false);
        }

        await SettleAsync(waiting, cancellationToken).ConfigureAwait(false);
        return restored;
    }

    /// <summary>Repeats refused changes until all are stored. A row can need another one that comes later, for example a parent in the same table.</summary>
    /// <param name="waiting">Refused changes. The writers add changes that are refused again.</param>
    /// <param name="cancellationToken">Stops between statements.</param>
    /// <returns>Completion of the changes.</returns>
    /// <exception cref="RowChangeException">The rest cannot be stored in any order.</exception>
    private static async ValueTask SettleAsync(List<WaitingGroup> waiting, CancellationToken cancellationToken)
    {
        var isReleased = false;
        while (waiting.Count != 0)
        {
            var groups = waiting.ToArray();
            var before = Count(waiting);
            waiting.Clear();
            foreach (var group in groups)
            {
                await group.Writer.RetryAsync(group, cancellationToken).ConfigureAwait(false);
            }

            if (Count(waiting) != before)
            {
                continue;
            }

            if (isReleased || !await ReleaseAsync(waiting, cancellationToken).ConfigureAwait(false))
            {
                throw waiting[0].Writer.Explain(waiting[0]);
            }

            isReleased = true;
        }
    }

    /// <summary>Releases the unique values of rows that wait for their removal.</summary>
    /// <param name="waiting">Refused changes.</param>
    /// <param name="cancellationToken">Stops between statements.</param>
    /// <returns>Whether other changes can succeed now.</returns>
    private static async ValueTask<bool> ReleaseAsync(List<WaitingGroup> waiting, CancellationToken cancellationToken)
    {
        var isReleased = false;
        foreach (var group in waiting)
        {
            isReleased |= group.Changes[0].Kind is RowChangeKind.Delete && await group.Writer.VacateAsync(group.Changes, cancellationToken).ConfigureAwait(false);
        }

        return isReleased;
    }

    /// <summary>Counts refused changes.</summary>
    /// <param name="groups">Groups.</param>
    /// <returns>The number of changes.</returns>
    private static int Count(List<WaitingGroup> groups)
    {
        var count = 0;
        foreach (var group in groups)
        {
            count += group.Changes.Count;
        }

        return count;
    }

    /// <summary>Refuses values that no statement can write.</summary>
    /// <param name="table">Table.</param>
    /// <param name="change">Change.</param>
    /// <exception cref="InvalidOperationException">The change needs such a value.</exception>
    private static void CheckValues(TableModel table, RowChange change)
    {
        foreach (var (name, value) in change.Values)
        {
            if (value is not null && ColumnFormats.For(null, table.Column(name)!.Type).Kind is ValueKind.Fixed)
            {
                throw new InvalidOperationException($"'{name}' of {table.Item.Name} holds union values, which cannot be restored.");
            }
        }
    }

    /// <summary>Creates the change that turns the present state of a row into the earlier one, whatever happened to it.</summary>
    /// <param name="table">Table.</param>
    /// <param name="change">Planned change.</param>
    /// <param name="stored">Present values, or null when the row no longer exists.</param>
    /// <returns>The change.</returns>
    private static RowChange Overwrite(TableModel table, PlannedChange change, object?[]? stored)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (change.Kind is RowChangeKind.Delete)
        {
            return new(RowChangeKind.Delete, stored, values);
        }

        var earlier = change.After(table.Columns.Count);
        for (var column = 0; column < earlier.Length; column++)
        {
            if (table.Columns[column].Computed is null && (stored is null || !ValueComparer.Same(ValueComparer.At(stored, column), earlier[column])))
            {
                values.Add(table.Columns[column].Name, earlier[column]);
            }
        }

        return new(stored is null ? RowChangeKind.Insert : RowChangeKind.Update, stored, values);
    }

    /// <summary>Prepares the changes of one table and leaves out rows that already have their earlier values.</summary>
    /// <param name="transaction">Transaction.</param>
    /// <param name="table">Table.</param>
    /// <param name="changes">Changes.</param>
    /// <param name="disputed">What happens to rows that were changed again, and the list that receives them.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>The plan.</returns>
    private async ValueTask<ChangePlan> PlanAsync(
        DatabaseTransaction transaction,
        TableModel table,
        List<RowChange> changes,
        (UndoConflictPolicy Policy, List<UndoConflict> Conflicts) disputed,
        CancellationToken cancellationToken)
    {
        var plan = ChangePlan.Create(table, changes);
        var width = table.Columns.Count;
        PlannedChange[] planned = [.. plan.Existing(), .. plan.Inserts];
        var keys = Array.ConvertAll(planned, change => change.Kind is RowChangeKind.Insert ? RowKey.Of(change.After(width), plan.Key) : change.Key);
        var current = await Conflicts.ReadAsync(transaction, dialect, plan, [.. keys], cancellationToken).ConfigureAwait(false);
        var rest = new List<RowChange>(changes.Count);
        for (var index = 0; index < planned.Length; index++)
        {
            var change = planned[index];
            var stored = current.GetValueOrDefault(keys[index]);
            if (IsSame(stored, change.Kind is RowChangeKind.Insert ? null : change.Original, width))
            {
                rest.Add(changes[change.Index]);
            }
            else if (!IsSame(stored, change.Kind is RowChangeKind.Delete ? null : change.After(width), width))
            {
                switch (disputed.Policy)
                {
                    case UndoConflictPolicy.Overwrite:
                    {
                        rest.Add(Overwrite(table, change, stored));
                        break;
                    }

                    case UndoConflictPolicy.Report:
                    {
                        disputed.Conflicts.Add(new(table, changes[change.Index], stored));
                        break;
                    }

                    default:
                    {
                        break;
                    }
                }
            }
        }

        return rest.Count == changes.Count && disputed.Policy is not UndoConflictPolicy.Overwrite ? plan : ChangePlan.Create(table, rest);

        static bool IsSame(object?[]? left, object?[]? right, int width) => left is null || right is null ? ReferenceEquals(left, right) : ValueComparer.SameRow(left, right, width);
    }
}
