// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.InteropServices;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Chooses the rows of a script that has only some of them. A row that refers to a row which the script leaves out is left out too, so that the script still runs.</summary>
internal sealed class LimitedRows
{
    /// <summary>Column lists that other tables refer to, by schema and table.</summary>
    private readonly Dictionary<(string? Schema, string Name), List<IReadOnlyList<string>>> _referenced = [];

    /// <summary>Written values of referenced columns, for tables that have more rows than the script.</summary>
    private readonly Dictionary<(string? Schema, string Name, string Columns), HashSet<string>> _written = [];

    /// <summary>Definitions by schema and table.</summary>
    private readonly Dictionary<(string? Schema, string Name), TableModel> _tables = [];

    /// <summary>Initializes a new instance of the <see cref="LimitedRows"/> class.</summary>
    /// <param name="tables">Tables of the script.</param>
    internal LimitedRows(IReadOnlyList<ScriptTable> tables)
    {
        foreach (var table in tables)
        {
            _tables.Add((table.Stored.Item.Schema, table.Stored.Item.Name), table.Stored);
        }

        foreach (var table in _tables.Values)
        {
            foreach (var key in table.ForeignKeys)
            {
                var name = Target(table, key);
                var columns = TargetColumns(name, key);
                ref var lists = ref CollectionsMarshal.GetValueRefOrAddDefault(_referenced, name, out _);
                lists ??= [];
                if (!lists.Exists(list => SqlList.Same(list, columns, StringComparer.Ordinal)))
                {
                    lists.Add(columns);
                }
            }
        }
    }

    /// <summary>Reports whether a table refers to itself, so that its rows can refer to later ones.</summary>
    /// <param name="table">Definition in the source.</param>
    /// <returns>Whether it does.</returns>
    internal static bool RefersToItself(TableModel table)
    {
        foreach (var key in table.ForeignKeys)
        {
            if (Target(table, key) == (table.Item.Schema, table.Item.Name))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Starts a table.</summary>
    /// <param name="table">Definition in the source.</param>
    /// <param name="isCut">Whether it is known that the table has more rows than the script. References to the table itself are only followed then.</param>
    /// <returns>Decides whether the next row can be written, and remembers it.</returns>
    internal Func<object?[], bool> Start(TableModel table, bool isCut)
    {
        var name = (table.Item.Schema, table.Item.Name);
        var own = new List<(int[] Positions, HashSet<string> Values)>();
        foreach (var columns in _referenced.GetValueOrDefault(name) ?? [])
        {
            var values = new HashSet<string>(StringComparer.Ordinal);
            _written[(name.Schema, name.Name, Join(columns))] = values;
            own.Add((Positions(table, columns), values));
        }

        var needed = new List<(int[] Positions, HashSet<string> Values, int[]? Own)>();
        foreach (var key in table.ForeignKeys)
        {
            var target = Target(table, key);
            var columns = TargetColumns(target, key);
            var isSelf = target == name;
            if ((!isSelf || isCut) && _written.TryGetValue((target.Schema, target.Name, Join(columns)), out var values))
            {
                needed.Add((Positions(table, key.Columns), values, isSelf ? Positions(table, columns) : null));
            }
        }

        return Accept;

        bool Accept(object?[] row)
        {
            foreach (var (positions, values, self) in needed)
            {
                if (Text(row, positions) is { } text && !values.Contains(text) && (self is null || Text(row, self) != text))
                {
                    return false;
                }
            }

            foreach (var (positions, values) in own)
            {
                _ = Text(row, positions) is { } text && values.Add(text);
            }

            return true;
        }
    }

    /// <summary>Finishes a table. References to a complete table need no check.</summary>
    /// <param name="table">Definition in the source.</param>
    /// <param name="isCut">Whether the table has more rows than the script.</param>
    internal void Finish(TableModel table, bool isCut)
    {
        if (isCut)
        {
            return;
        }

        foreach (var columns in _referenced.GetValueOrDefault((table.Item.Schema, table.Item.Name)) ?? [])
        {
            _ = _written.Remove((table.Item.Schema, table.Item.Name, Join(columns)));
        }
    }

    /// <summary>Finds the table that a reference points to.</summary>
    /// <param name="table">Referring table.</param>
    /// <param name="key">Reference.</param>
    /// <returns>Schema and name.</returns>
    private static (string? Schema, string Name) Target(TableModel table, ForeignKeyModel key) => (key.Target.Schema ?? table.Item.Schema, key.Target.Name);

    /// <summary>Joins column names to a key of the dictionaries.</summary>
    /// <param name="columns">Names.</param>
    /// <returns>One text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Join(IReadOnlyList<string> columns) => string.Join('\n', columns);

    /// <summary>Finds columns.</summary>
    /// <param name="table">Table.</param>
    /// <param name="columns">Column names.</param>
    /// <returns>Their positions.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int[] Positions(TableModel table, IReadOnlyList<string> columns) =>
        SqlList.Map(columns, name => Position(table, name));

    /// <summary>Finds a column.</summary>
    /// <param name="table">Table.</param>
    /// <param name="name">Column name.</param>
    /// <returns>Its position, or -1.</returns>
    private static int Position(TableModel table, string name)
    {
        for (var index = 0; index < table.Columns.Count; index++)
        {
            if (table.Columns[index].Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Writes the values of some columns as one text.</summary>
    /// <param name="row">Row.</param>
    /// <param name="positions">Positions of the columns.</param>
    /// <returns>The text, or null when a value is missing, because such a row refers to nothing.</returns>
    private static string? Text(object?[] row, int[] positions)
    {
        var parts = new string[positions.Length];
        for (var index = 0; index < parts.Length; index++)
        {
            if (positions[index] < 0 || positions[index] >= row.Length || row[positions[index]] is not { } value)
            {
                return null;
            }

            parts[index] = value is byte[] bytes ? Convert.ToHexString(bytes) : Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
        }

        return string.Join('\n', parts);
    }

    /// <summary>Lists the referenced columns. A reference without columns means the primary key.</summary>
    /// <param name="target">Referenced table.</param>
    /// <param name="key">Reference.</param>
    /// <returns>Column names.</returns>
    private IReadOnlyList<string> TargetColumns((string? Schema, string Name) target, ForeignKeyModel key)
    {
        if (key.TargetColumns.Count != 0 || !_tables.TryGetValue(target, out var table))
        {
            return key.TargetColumns;
        }

        foreach (var other in table.Keys)
        {
            if (other.IsPrimary)
            {
                return other.Columns;
            }
        }

        return key.TargetColumns;
    }
}
