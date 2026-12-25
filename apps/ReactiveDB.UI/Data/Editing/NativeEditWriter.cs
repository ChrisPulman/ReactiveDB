// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>
/// Stores planned changes of one ReactiveDB table in groups. UPDATE and DELETE read the whole table for each statement,
/// but an INSERT with ON CONFLICT finds its rows by key, so changed rows are written as complete rows.
/// </summary>
internal sealed class NativeEditWriter
{
    /// <summary>Rows in one statement.</summary>
    private const int GroupRows = 200;

    /// <summary>Values in one statement.</summary>
    private const int GroupValues = 4000;

    /// <summary>Values in one statement when rows exchange unique values, which works only within a statement.</summary>
    private const int LargestGroup = 12_000;

    /// <summary>Transaction that stages the changes.</summary>
    private readonly DatabaseTransaction _transaction;

    /// <summary>Writes names and literals.</summary>
    private readonly ISqlDialect _dialect;

    /// <summary>Changes to store.</summary>
    private readonly ChangePlan _plan;

    /// <summary>Finds rows.</summary>
    private readonly NativeKeys _keys;

    /// <summary>Table name.</summary>
    private readonly string _name;

    /// <summary>Whether a column holds lists, structures, maps or unions, whose stored values cannot always be bound again.</summary>
    private readonly bool _hasNested;

    /// <summary>Initializes a new instance of the <see cref="NativeEditWriter"/> class.</summary>
    /// <param name="transaction">Transaction.</param>
    /// <param name="dialect">Writes names and literals.</param>
    /// <param name="plan">Changes.</param>
    internal NativeEditWriter(DatabaseTransaction transaction, ISqlDialect dialect, ChangePlan plan)
    {
        _transaction = transaction;
        _dialect = dialect;
        _plan = plan;
        _keys = new(dialect, plan.Table, plan.Key);
        _name = dialect.Relation(plan.Table.Item);
        foreach (var column in plan.Table.Columns)
        {
            _hasNested |= ColumnFormats.For(null, column.Type).Kind is ValueKind.Nested or ValueKind.Fixed;
        }
    }

    /// <summary>Gets the stored keys of new rows.</summary>
    internal List<object?[]?> InsertedKeys { get; } = [];

    /// <summary>Gets the list that collects refused changes, or null to stop at the first one.</summary>
    internal List<WaitingGroup>? Waiting { get; init; }

    /// <summary>Stores every change.</summary>
    /// <param name="cancellationToken">Stops between statements.</param>
    /// <returns>The number of changed rows.</returns>
    /// <exception cref="RowChangeException">The table refused a change.</exception>
    internal async ValueTask<long> ApplyAsync(CancellationToken cancellationToken)
    {
        await DeleteAsync(cancellationToken).ConfigureAwait(false);
        return _plan.Deletes.Count + await StoreAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Removes the deleted rows.</summary>
    /// <param name="cancellationToken">Stops between statements.</param>
    /// <returns>Completion of the removal.</returns>
    /// <exception cref="RowChangeException">Another table still uses a row.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask DeleteAsync(CancellationToken cancellationToken) => RunAsync(_plan.Deletes, GroupRows, DeleteAsync, cancellationToken);

    /// <summary>Stores the changed and new rows.</summary>
    /// <param name="cancellationToken">Stops between statements.</param>
    /// <returns>The number of changed and new rows.</returns>
    /// <exception cref="RowChangeException">The table refused a change.</exception>
    internal async ValueTask<long> StoreAsync(CancellationToken cancellationToken)
    {
        var changed = _plan.Updates.FindAll(static change => change.Values.Length != 0);
        await MoveAsync(changed.FindAll(ChangesKey), cancellationToken).ConfigureAwait(false);
        var rest = changed.FindAll(change => !ChangesKey(change) || IsMovedFirst(change));
        var unique = UniqueColumns();
        var width = _plan.Table.Columns.Count;
        await RunAsync(rest.FindAll(change => ChangesAny(change, unique)), Math.Max(LargestGroup / width, 1), StoreAsync, cancellationToken).ConfigureAwait(false);
        await RunAsync(rest.FindAll(change => !ChangesAny(change, unique)), Fitting(width), StoreAsync, cancellationToken).ConfigureAwait(false);
        await InsertAsync(cancellationToken).ConfigureAwait(false);
        return changed.Count + _plan.Inserts.Count;
    }

    /// <summary>Runs refused changes again, first together and then one by one. Those that are refused again return to the list.</summary>
    /// <param name="group">Refused changes.</param>
    /// <param name="cancellationToken">Stops between statements.</param>
    /// <returns>Completion of the attempt.</returns>
    internal async ValueTask RetryAsync(WaitingGroup group, CancellationToken cancellationToken)
    {
        if (await TryAsync(group.Changes, group.Run, cancellationToken).ConfigureAwait(false) is not { } error)
        {
            return;
        }

        var refused = new List<PlannedChange>();
        foreach (var change in group.Changes)
        {
            if (group.Changes.Count == 1 || await TryAsync([change], group.Run, cancellationToken).ConfigureAwait(false) is not null)
            {
                refused.Add(change);
            }
        }

        if (refused.Count != 0)
        {
            Waiting?.Add(group with { Changes = refused, Error = error });
        }
    }

    /// <summary>Empties unique values of rows that wait for their removal, because new rows can need the same values.</summary>
    /// <param name="group">Rows to remove.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>Whether values were released.</returns>
    internal async ValueTask<bool> VacateAsync(List<PlannedChange> group, CancellationToken cancellationToken)
    {
        var assignments = new List<string>();
        foreach (var index in UniqueColumns())
        {
            var column = _plan.Table.Columns[index];
            if (!column.Required && Array.IndexOf(_plan.Key, index) < 0)
            {
                assignments.Add($"{Assigned(column.Name)} = NULL");
            }
        }

        return assignments.Count != 0 && await TryAsync(group, EmptyAsync, cancellationToken).ConfigureAwait(false) is null;

        ValueTask<long> EmptyAsync(List<PlannedChange> changes, CancellationToken token) => _keys
            .AppendMatch(new($"UPDATE {_name} SET {string.Join(", ", assignments)}"), changes.ConvertAll(static change => change.Key))
            .ExecuteAsync(_transaction, token);
    }

    /// <summary>Explains why a change was refused.</summary>
    /// <param name="group">Refused changes.</param>
    /// <returns>The exception for the first of them.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal RowChangeException Explain(WaitingGroup group) => NativeErrors.Explain(group.Error, _plan.Table, group.Changes[0].Index);

    /// <summary>Selects the number of rows for a statement.</summary>
    /// <param name="width">Values in a row.</param>
    /// <returns>Rows in a group.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int Fitting(int width) => Math.Clamp(GroupValues / Math.Max(width, 1), 1, GroupRows);

    /// <summary>Reports whether a change sets one of several columns.</summary>
    /// <param name="change">Change.</param>
    /// <param name="columns">Column positions.</param>
    /// <returns>Whether a column is set.</returns>
    private static bool ChangesAny(PlannedChange change, IReadOnlyCollection<int> columns)
    {
        foreach (var column in columns)
        {
            if (change.Sets(column))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Checks that a statement changed every row of its group.</summary>
    /// <param name="affected">Affected rows.</param>
    /// <param name="group">Changes.</param>
    /// <exception cref="RowChangeException">A row was not found or found more than once.</exception>
    private static void Confirm(long affected, List<PlannedChange> group)
    {
        if (affected != group.Count)
        {
            throw new RowChangeException($"The change matched {StatusText.Rows(affected)} instead of {group.Count:N0}. Nothing was saved.") { Index = group[0].Index };
        }
    }

    /// <summary>Runs one statement, which changes either all rows of the group or none.</summary>
    /// <param name="group">Changes.</param>
    /// <param name="run">Stores the changes.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>The reason why the table refused the changes, or null.</returns>
    private static async ValueTask<Exception?> TryAsync(List<PlannedChange> group, Func<List<PlannedChange>, CancellationToken, ValueTask<long>> run, CancellationToken cancellationToken)
    {
        try
        {
            Confirm(await run(group, cancellationToken).ConfigureAwait(false), group);
            return null;
        }
        catch (Exception error) when (NativeErrors.IsRejection(error))
        {
            return error;
        }
    }

    /// <summary>Writes the name of a column that receives a value.</summary>
    /// <param name="name">Column name.</param>
    /// <returns>The SQL name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private string Assigned(string name) => AssignedName.Write(name, _dialect, null);

    /// <summary>Reports whether a change replaces a key value.</summary>
    /// <param name="change">Change.</param>
    /// <returns>Whether the row gets another key.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool ChangesKey(PlannedChange change) => ChangesAny(change, _plan.Key);

    /// <summary>Reports whether a row with a new key still needs its other values.</summary>
    /// <param name="change">Change with a new key.</param>
    /// <returns>Whether the row was only moved to its new key.</returns>
    private bool IsMovedFirst(PlannedChange change) => MovesInPlace() && change.Values.Length > 1;

    /// <summary>Reports whether keys can be replaced without writing the whole row. The engine reads a key named like a clause as that clause.</summary>
    /// <returns>Whether one ordinary column is the key.</returns>
    private bool MovesInPlace() => _keys.Columns is [{ Name: var name }] && !name.Equals("from", StringComparison.OrdinalIgnoreCase) && !name.Equals("where", StringComparison.OrdinalIgnoreCase);

    /// <summary>Lists the columns that a unique constraint or index covers.</summary>
    /// <returns>Column positions.</returns>
    private HashSet<int> UniqueColumns()
    {
        var ordinals = ChangePlan.Ordinals(_plan.Table);
        var columns = new HashSet<int>();
        foreach (var key in _plan.Table.Keys)
        {
            foreach (var name in key.Columns)
            {
                _ = columns.Add(ordinals[name]);
            }
        }

        foreach (var index in _plan.Table.Indexes)
        {
            foreach (var part in index.IsUnique ? index.Parts : [])
            {
                if (ordinals.TryGetValue(IndexFunction.Parse(part)?.Column ?? part, out var column))
                {
                    _ = columns.Add(column);
                }
            }
        }

        return columns;
    }

    /// <summary>Runs changes in groups. When a group is refused, its changes run again one by one to find the reason.</summary>
    /// <param name="changes">Changes.</param>
    /// <param name="size">Changes in one statement.</param>
    /// <param name="run">Stores a group and returns the affected rows.</param>
    /// <param name="cancellationToken">Stops between statements.</param>
    /// <returns>Completion of the changes.</returns>
    /// <exception cref="RowChangeException">The table refused a change.</exception>
    private async ValueTask RunAsync(
        List<PlannedChange> changes,
        int size,
        Func<List<PlannedChange>, CancellationToken, ValueTask<long>> run,
        CancellationToken cancellationToken)
    {
        for (var start = 0; start < changes.Count; start += size)
        {
            var group = changes.GetRange(start, Math.Min(size, changes.Count - start));
            if (await TryAsync(group, run, cancellationToken).ConfigureAwait(false) is not { } error)
            {
                continue;
            }

            if (Waiting is null)
            {
                throw await FindAsync(group, run, error, cancellationToken).ConfigureAwait(false);
            }

            Waiting.Add(new(this, group, run, error));
        }
    }

    /// <summary>Finds the change that a group failed on.</summary>
    /// <param name="group">Refused changes.</param>
    /// <param name="run">Stores changes.</param>
    /// <param name="error">Failure of the group.</param>
    /// <param name="cancellationToken">Stops between statements.</param>
    /// <returns>The explained failure.</returns>
    private async ValueTask<RowChangeException> FindAsync(
        List<PlannedChange> group,
        Func<List<PlannedChange>, CancellationToken, ValueTask<long>> run,
        Exception error,
        CancellationToken cancellationToken)
    {
        if (group.Count != 1)
        {
            foreach (var change in group)
            {
                if (await TryAsync([change], run, cancellationToken).ConfigureAwait(false) is { } single)
                {
                    return NativeErrors.Explain(single, _plan.Table, change.Index);
                }
            }
        }

        return NativeErrors.Explain(error, _plan.Table, group[0].Index);
    }

    /// <summary>Removes rows.</summary>
    /// <param name="group">Rows.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>Affected rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private ValueTask<long> DeleteAsync(List<PlannedChange> group, CancellationToken cancellationToken) =>
        _keys.AppendMatch(new($"DELETE FROM {_name}"), group.ConvertAll(static change => change.Key)).ExecuteAsync(_transaction, cancellationToken);

    /// <summary>Gives rows their new keys, so that two rows can exchange them.</summary>
    /// <param name="changes">Rows with new keys.</param>
    /// <param name="cancellationToken">Stops between statements.</param>
    /// <returns>Completion of the changes.</returns>
    /// <exception cref="RowChangeException">The rows hold values that cannot be written again.</exception>
    private async ValueTask MoveAsync(List<PlannedChange> changes, CancellationToken cancellationToken)
    {
        if (changes.Count == 0)
        {
            return;
        }

        if (MovesInPlace())
        {
            await RunAsync(changes, LargestGroup / (1 + 1), RenameAsync, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (Array.Exists([.. _plan.Table.Columns], static column => ColumnFormats.For(null, column.Type).Kind is ValueKind.Fixed))
        {
            throw new RowChangeException("The key of a row with a union column cannot be changed here. Change it with SQL.") { Index = changes[0].Index };
        }

        await RunAsync(changes, GroupRows, DeleteAsync, cancellationToken).ConfigureAwait(false);
        await RunAsync(changes, Fitting(_plan.Table.Columns.Count), WriteAsync, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Replaces single keys in one statement.</summary>
    /// <param name="group">Rows with new keys.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>Affected rows.</returns>
    private ValueTask<long> RenameAsync(List<PlannedChange> group, CancellationToken cancellationToken)
    {
        var column = _keys.Columns[0].Name;
        var pairs = group.ConvertAll(change => new[] { change.Key.Values[0], change.After(_plan.Table.Columns.Count)[_plan.Key[0]] });
        return new BoundStatement($"UPDATE {_name} AS t SET {Assigned(column)} = s.b FROM (VALUES ")
            .AppendRows(pairs)
            .Append($") AS s(a, b) WHERE t.{_dialect.Column(column)} = s.a")
            .ExecuteAsync(_transaction, cancellationToken);
    }

    /// <summary>Writes the new values of rows whose keys are already right.</summary>
    /// <param name="group">Changed rows.</param>
    /// <param name="cancellationToken">Stops between statements.</param>
    /// <returns>Affected rows.</returns>
    private async ValueTask<long> StoreAsync(List<PlannedChange> group, CancellationToken cancellationToken)
    {
        if (!_hasNested)
        {
            return await Upsert(group).ExecuteAsync(_transaction, cancellationToken).ConfigureAwait(false);
        }

        long affected = 0;
        foreach (var change in group)
        {
            affected += await ReplaceValues(change).ExecuteAsync(_transaction, cancellationToken).ConfigureAwait(false);
        }

        return affected;
    }

    /// <summary>Writes complete rows that do not exist.</summary>
    /// <param name="group">Rows.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>Affected rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private ValueTask<long> WriteAsync(List<PlannedChange> group, CancellationToken cancellationToken) =>
        Rows(group).ExecuteAsync(_transaction, cancellationToken);

    /// <summary>Creates a statement with complete rows.</summary>
    /// <param name="group">Rows.</param>
    /// <returns>The statement.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private BoundStatement Rows(List<PlannedChange> group) => new BoundStatement($"INSERT INTO {_name} (")
        .AppendList(_plan.Table.Columns, Assigned)
        .Append(") VALUES ")
        .AppendRows(group.ConvertAll(change => change.After(_plan.Table.Columns.Count)));

    /// <summary>Creates a statement that replaces complete rows and names only the columns that change.</summary>
    /// <param name="group">Rows.</param>
    /// <returns>The statement.</returns>
    private BoundStatement Upsert(List<PlannedChange> group)
    {
        var statement = Rows(group).Append(" ON CONFLICT (").AppendList(_keys.Columns, Assigned).Append(") DO UPDATE SET ");
        var separator = string.Empty;
        for (var index = 0; index < _plan.Table.Columns.Count; index++)
        {
            if (Array.IndexOf(_plan.Key, index) >= 0 || !group.Exists(change => change.Sets(index)))
            {
                continue;
            }

            var name = _plan.Table.Columns[index].Name;
            _ = statement.Append($"{separator}{Assigned(name)} = excluded.{_dialect.Column(name)}");
            separator = ", ";
        }

        return statement;
    }

    /// <summary>Creates a statement that copies a row onto itself with a few new values, so that nested values stay as they are stored.</summary>
    /// <param name="change">Changed row.</param>
    /// <returns>The statement.</returns>
    private BoundStatement ReplaceValues(PlannedChange change)
    {
        var after = change.After(_plan.Table.Columns.Count);
        var statement = new BoundStatement($"INSERT INTO {_name} SELECT * REPLACE (");
        var assignments = new List<string>();
        foreach (var (column, value) in change.Values)
        {
            if (Array.IndexOf(_plan.Key, column) >= 0)
            {
                continue;
            }

            var model = _plan.Table.Columns[column];
            _ = statement.Append(assignments.Count == 0 ? string.Empty : ", ");

            // DEFAULT is allowed only in a list of values, so the expression takes its place.
            _ = value is DefaultValue ? statement.Append(model.Default ?? "NULL") : statement.AppendValue(value);
            _ = statement.Append($" AS {Assigned(model.Name)}");
            assignments.Add($"{Assigned(model.Name)} = excluded.{_dialect.Column(model.Name)}");
        }

        return _keys.AppendSeek(statement.Append($") FROM {_name}"), [RowKey.Of(after, _plan.Key)])
            .Append(" ON CONFLICT (")
            .AppendList(_keys.Columns, Assigned)
            .Append($") DO UPDATE SET {string.Join(", ", assignments)}");
    }

    /// <summary>Stores new rows. Consecutive rows with values for the same columns share a statement.</summary>
    /// <param name="cancellationToken">Stops between statements.</param>
    /// <returns>Completion of the changes.</returns>
    private async ValueTask InsertAsync(CancellationToken cancellationToken)
    {
        var start = 0;
        while (start < _plan.Inserts.Count)
        {
            var first = _plan.Inserts[start];
            var hasKey = Array.TrueForAll(_plan.Key, column => Array.Exists(first.Values, value => value.Column == column && value.Value is not DefaultValue));
            var length = 1;
            while (hasKey && length < Fitting(first.Values.Length) && start + length < _plan.Inserts.Count && HasSameColumns(first, _plan.Inserts[start + length]))
            {
                length++;
            }

            var group = _plan.Inserts.GetRange(start, length);
            await RunAsync(group, length, hasKey ? InsertValuesAsync : InsertReturningAsync, cancellationToken).ConfigureAwait(false);
            if (hasKey)
            {
                InsertedKeys.AddRange(group.ConvertAll(change => RowKey.Of(change.After(_plan.Table.Columns.Count), _plan.Key).Values));
            }

            start += length;
        }
    }

    /// <summary>Reports whether two new rows set the same columns and leave the same ones to their defaults.</summary>
    /// <param name="left">First row.</param>
    /// <param name="right">Second row.</param>
    /// <returns>Whether one statement can store both.</returns>
    private bool HasSameColumns(PlannedChange left, PlannedChange right)
    {
        if (left.Values.Length != right.Values.Length)
        {
            return false;
        }

        for (var index = 0; index < left.Values.Length; index++)
        {
            var (column, value) = right.Values[index];
            if (left.Values[index].Column != column || (value is DefaultValue && Array.IndexOf(_plan.Key, column) >= 0))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Stores new rows with known keys.</summary>
    /// <param name="group">Rows with values for the same columns.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>Affected rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private ValueTask<long> InsertValuesAsync(List<PlannedChange> group, CancellationToken cancellationToken) =>
        InsertInto(group[0])
            .Append(" VALUES ")
            .AppendRows(group.ConvertAll(static change => Array.ConvertAll(change.Values, static value => value.Value)))
            .ExecuteAsync(_transaction, cancellationToken);

    /// <summary>Stores one new row and reads the key that the database assigned.</summary>
    /// <param name="group">One row.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>Affected rows.</returns>
    private async ValueTask<long> InsertReturningAsync(List<PlannedChange> group, CancellationToken cancellationToken)
    {
        var change = group[0];
        if (Array.Exists(change.Values, static value => value.Value is System.Collections.IEnumerable and not (string or byte[])))
        {
            // RETURNING accepts no bound values, and nested values cannot be written as literals.
            var affected = await InsertValuesAsync(group, cancellationToken).ConfigureAwait(false);
            InsertedKeys.Add(null);
            return affected;
        }

        var names = string.Join(", ", Array.ConvertAll(change.Values, value => Assigned(Column(value.Column).Name)));
        var content = names.Length == 0 ? "DEFAULT VALUES" : $"({names}) VALUES ({string.Join(", ", Array.ConvertAll(change.Values, Literal))})";
        var key = string.Join(", ", Array.ConvertAll(_keys.Columns, column => _dialect.Column(column.Name)));
        var rows = await _transaction.ExecuteReturningAsync($"INSERT INTO {_name} {content} RETURNING {key}", cancellationToken).ConfigureAwait(false);
        InsertedKeys.Add(rows.Count == 1 ? new RowProjector(_keys.Columns).FromNamed(rows[0]) : null);
        return rows.Count;
    }

    /// <summary>Starts a statement for new rows.</summary>
    /// <param name="change">Row whose columns are named.</param>
    /// <returns>The statement up to the values.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private BoundStatement InsertInto(PlannedChange change) => new BoundStatement($"INSERT INTO {_name} (")
        .AppendList(Array.ConvertAll(change.Values, value => Column(value.Column)), Assigned)
        .Append(")");

    /// <summary>Gets a column.</summary>
    /// <param name="index">Position.</param>
    /// <returns>The column.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private ColumnModel Column(int index) => _plan.Table.Columns[index];

    /// <summary>Writes a value as a literal.</summary>
    /// <param name="value">Column position and value.</param>
    /// <returns>SQL.</returns>
    private string Literal((int Column, object? Value) value) => value.Value is DefaultValue ? "DEFAULT" : _dialect.Literal(value.Value, Column(value.Column).Type);
}
