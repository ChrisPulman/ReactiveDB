// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Copies rows from a source into arrays in the column order of a table model, whatever order and extra columns the source returns.</summary>
internal sealed class RowProjector
{
    /// <summary>Column names in model order.</summary>
    private readonly string[] _names;

    /// <summary>Reads one value of a record, which adapters can replace for types that need special care.</summary>
    private readonly Func<IDataRecord, int, object?> _cell;

    /// <summary>Record position of each column, found once for each statement.</summary>
    private int[]? _ordinals;

    /// <summary>Initializes a new instance of the <see cref="RowProjector"/> class for one statement.</summary>
    /// <param name="columns">Columns in model order.</param>
    /// <param name="cell">Reads one value, or null to use the driver.</param>
    internal RowProjector(IReadOnlyList<ColumnModel> columns, Func<IDataRecord, int, object?>? cell = null)
    {
        _names = Names(columns);
        _cell = cell ?? Cell;
    }

    /// <summary>Lists column names.</summary>
    /// <param name="columns">Columns in model order.</param>
    /// <returns>Their exact names.</returns>
    internal static string[] Names(IReadOnlyList<ColumnModel> columns)
    {
        var names = new string[columns.Count];
        for (var index = 0; index < names.Length; index++)
        {
            names[index] = columns[index].Name;
        }

        return names;
    }

    /// <summary>Copies a named row.</summary>
    /// <param name="row">Values by name.</param>
    /// <returns>Values in model order. A missing column is null.</returns>
    internal object?[] FromNamed(IReadOnlyDictionary<string, object?> row)
    {
        var values = new object?[_names.Length];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = row.GetValueOrDefault(_names[index]);
        }

        return values;
    }

    /// <summary>Copies a record before the reader advances.</summary>
    /// <param name="record">Current record.</param>
    /// <returns>Values in model order.</returns>
    internal object?[] FromRecord(IDataRecord record)
    {
        _ordinals ??= Match(record);
        var values = new object?[_names.Length];
        for (var index = 0; index < values.Length; index++)
        {
            var ordinal = _ordinals[index];
            values[index] = ordinal < 0 || record.IsDBNull(ordinal) ? null : _cell(record, ordinal);
        }

        return values;
    }

    /// <summary>Reorders a positional row.</summary>
    /// <param name="names">Column names of the row, which irregular files extend while they are read.</param>
    /// <param name="row">Values in that order.</param>
    /// <returns>Values in model order.</returns>
    internal object?[] FromPositional(string[] names, object?[] row)
    {
        if (row.Length == _names.Length && names.AsSpan().SequenceEqual(_names))
        {
            return row;
        }

        var values = new object?[_names.Length];
        for (var index = 0; index < values.Length; index++)
        {
            var ordinal = index < names.Length && names[index] == _names[index] ? index : Array.IndexOf(names, _names[index]);
            values[index] = ordinal >= 0 && ordinal < row.Length ? row[ordinal] : null;
        }

        return values;
    }

    /// <summary>Reads one value with the driver.</summary>
    /// <param name="record">Current record.</param>
    /// <param name="ordinal">Position in the record.</param>
    /// <returns>The value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static object Cell(IDataRecord record, int ordinal) => record.GetValue(ordinal);

    /// <summary>Finds one column in a record.</summary>
    /// <param name="record">First record.</param>
    /// <param name="name">Exact name.</param>
    /// <returns>The position, or minus one.</returns>
    private static int Find(IDataRecord record, string name)
    {
        for (var index = 0; index < record.FieldCount; index++)
        {
            if (record.GetName(index) == name)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Finds each column in a record.</summary>
    /// <param name="record">First record.</param>
    /// <returns>Positions in model order, or minus one for a missing column.</returns>
    private int[] Match(IDataRecord record)
    {
        var ordinals = new int[_names.Length];
        for (var index = 0; index < ordinals.Length; index++)
        {
            ordinals[index] = Find(record, _names[index]);

            // SQLite reports a row identifier under the name of the column that stores it.
            if (ordinals[index] < 0 && record.FieldCount == _names.Length)
            {
                ordinals[index] = index;
            }
        }

        return ordinals;
    }
}
