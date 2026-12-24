// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Tracks integer set columns and promotes state when another value type appears.</summary>
/// <param name="names">The projected column names in key order.</param>
/// <param name="operation">The set operation to perform.</param>
/// <param name="comparer">The row comparer used after promotion.</param>
internal sealed class SqlIntegerSetColumns(string[] names, IntegerSetOperation operation, IEqualityComparer<Row> comparer) : ISqlIntegerSetTracker
{
    /// <summary>Reusable storage for an integer key probe.</summary>
    private readonly long[] _scratch = new long[names.Length];

    /// <summary>Integer keys and nulls before promotion.</summary>
    private IntegerSetIndex? _integers = new(operation);

    /// <summary>Full comparison state after a runtime type change.</summary>
    private SetKeyState<Row>? _rows;

    /// <summary>Adds a right operand row to the operation state.</summary>
    /// <param name="row">The right operand row.</param>
    public void AddRight(Row row)
    {
        if (_rows is { } rows)
        {
            rows.AddRight(row);
            return;
        }

        if (TryReadKey(row))
        {
            _integers!.AddRight(_scratch);
            return;
        }

        Promote().AddRight(row);
    }

    /// <summary>Determines whether an input row belongs in the result and updates operation state.</summary>
    /// <param name="row">The input row.</param>
    /// <returns>Whether to emit the row.</returns>
    public bool Accept(Row row)
    {
        if (_rows is { } rows)
        {
            return rows.Accept(row);
        }

        return TryReadKey(row) ? _integers!.Accept(_scratch) : Promote().Accept(row);
    }

    /// <summary>Copies supported column values into the reusable integer key.</summary>
    /// <param name="row">The row to inspect.</param>
    /// <returns>Whether every key column contains an integer or null.</returns>
    private bool TryReadKey(Row row)
    {
        for (var i = 0; i < names.Length; i++)
        {
            var value = row[names[i]];
            if (value is int integer)
            {
                _scratch[i] = integer;
            }
            else if (value is null)
            {
                _scratch[i] = long.MinValue;
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Transfers all remaining integer counts to the general row representation.</summary>
    /// <returns>The permanently promoted operation state.</returns>
    private SetKeyState<Row> Promote()
    {
        var rows = new SetKeyState<Row>(operation, comparer);
        foreach (var pair in _integers!.Counts)
        {
            var row = new Dictionary<string, object?>(names.Length);
            for (var i = 0; i < names.Length; i++)
            {
                row.Add(names[i], pair.Key[i] == long.MinValue ? null : (int)pair.Key[i]);
            }

            rows.Counts.Add(row, pair.Value);
        }

        _integers = null;
        _rows = rows;
        return rows;
    }
}
