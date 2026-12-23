// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Tracks a single integer set column and promotes state when another value type appears.</summary>
/// <param name="name">The projected column name.</param>
/// <param name="operation">The set operation to perform.</param>
/// <param name="comparer">The row comparer used after promotion.</param>
internal sealed class SqlIntegerSetState(string name, IntegerSetOperation operation, IEqualityComparer<Row> comparer) : ISqlIntegerSetTracker
{
    /// <summary>Integer keys and nulls before promotion.</summary>
    private readonly SetKeyState<long> _integers = new(operation, null);

    /// <summary>Full comparison state after a runtime type change.</summary>
    private SetKeyState<Row>? _rows;

    /// <summary>Adds a right operand row to the operation state.</summary>
    /// <param name="row">The right operand row.</param>
    public void AddRight(Row row)
    {
        if (operation == IntegerSetOperation.UnionAll)
        {
            return;
        }

        if (_rows is { } rows)
        {
            rows.AddRight(row);
            return;
        }

        var value = row[name];
        if (value is null or int)
        {
            _integers.AddRight(value is int integer ? integer : long.MinValue);
            return;
        }

        Promote().AddRight(row);
    }

    /// <summary>Determines whether an input row belongs in the result and updates operation state.</summary>
    /// <param name="row">The input row.</param>
    /// <returns>Whether to emit the row.</returns>
    public bool Accept(Row row)
    {
        if (operation == IntegerSetOperation.UnionAll)
        {
            return true;
        }

        if (_rows is { } rows)
        {
            return rows.Accept(row);
        }

        var value = row[name];
        if (value is null or int)
        {
            return _integers.Accept(value is int integer ? integer : long.MinValue);
        }

        return Promote().Accept(row);
    }

    /// <summary>Transfers integer counts to the general row representation.</summary>
    /// <returns>The promoted operation state.</returns>
    private SetKeyState<Row> Promote()
    {
        var rows = new SetKeyState<Row>(operation, comparer);
        foreach (var pair in _integers.Counts)
        {
            Row row = new Dictionary<string, object?> { [name] = pair.Key == long.MinValue ? null : (int)pair.Key };
            rows.Counts.Add(row, pair.Value);
        }

        _integers.Counts.Clear();
        _rows = rows;
        return rows;
    }
}
