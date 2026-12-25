// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>A table that can be filled with sample data.</summary>
/// <param name="Table">Definition.</param>
/// <param name="Columns">Columns with the first suggestions, without computed ones.</param>
/// <param name="Keys">Columns whose combined values must differ.</param>
internal sealed record SampleTable(TableModel Table, IReadOnlyList<SampleColumn> Columns, IReadOnlyList<SampleKey> Keys)
{
    /// <summary>Most keys that are read from a table.</summary>
    private const int KeyRows = 200_000;

    /// <summary>Reads a table, the keys that it refers to and its own keys.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Table.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    /// <returns>The table.</returns>
    internal static async Task<SampleTable> ReadAsync(IDataSession session, CatalogItem item, CancellationToken cancellationToken)
    {
        var table = await session.Catalog!.DescribeAsync(item, cancellationToken).ConfigureAwait(false);
        var today = DateOnly.FromDateTime(TimeProvider.System.GetLocalNow().Date);
        var references = await ReferencesAsync(session, table, cancellationToken).ConfigureAwait(false);
        var types = await TypeDefinitions.ReadAsync(session, [table], cancellationToken).ConfigureAwait(false);
        var columns = new List<SampleColumn>(table.Columns.Count);
        foreach (var column in table.Columns)
        {
            if (column.Computed is not null)
            {
                continue;
            }

            var described = await DescribeAsync(session, table, column, references, cancellationToken).ConfigureAwait(false);
            var sample = described with { Values = ValuesOf(types, column.Type) };
            columns.Add(sample with { Suggestion = SampleSuggestion.Select(table, sample, today) });
        }

        var keys = await KeysAsync(session, table, columns, cancellationToken).ConfigureAwait(false);
        foreach (var key in keys)
        {
            if (key.Columns is not [var position] || columns[position] is not { Reference: not null } column)
            {
                continue;
            }

            var free = column with { Parents = Unused(column, key) };
            columns[position] = free with { Suggestion = SampleSuggestion.Select(table, free, today) };
        }

        return new(table, columns, keys);
    }

    /// <summary>Finds the values that a type allows.</summary>
    /// <param name="types">Types that users defined.</param>
    /// <param name="name">Name of the type.</param>
    /// <returns>The values, or null when the type does not list them.</returns>
    private static IReadOnlyList<string>? ValuesOf(IReadOnlyList<(string Name, string? Sql, IReadOnlyList<string>? Values)> types, string name)
    {
        foreach (var type in types)
        {
            if (type.Name == name)
            {
                return type.Values;
            }
        }

        return null;
    }

    /// <summary>Selects the referenced rows that a unique column does not use yet.</summary>
    /// <param name="column">Column.</param>
    /// <param name="key">Its key with the stored values.</param>
    /// <returns>Keys of the referenced table.</returns>
    private static List<object?[]> Unused(SampleColumn column, SampleKey key)
    {
        var unused = new List<object?[]>(column.Parents.Count);
        foreach (var parent in column.Parents)
        {
            if (SampleKey.Write([parent[column.ReferencePart]]) is { } value && !key.Used.Contains(value))
            {
                unused.Add(parent);
            }
        }

        return unused;
    }

    /// <summary>Reads the keys of all referenced tables.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    /// <returns>Keys in the order of the references.</returns>
    private static async Task<List<object?[]>[]> ReferencesAsync(IDataSession session, TableModel table, CancellationToken cancellationToken)
    {
        var references = new List<object?[]>[table.ForeignKeys.Count];
        for (var index = 0; index < references.Length; index++)
        {
            var key = table.ForeignKeys[index];
            var target = key.Target with { Schema = key.Target.Schema ?? table.Item.Schema };
            references[index] = await ReadAsync(session, target, key.TargetColumns, cancellationToken).ConfigureAwait(false);
        }

        return references;
    }

    /// <summary>Reads the first different values of columns that belong together.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table.</param>
    /// <param name="columns">Columns.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Values without missing ones.</returns>
    private static async Task<List<object?[]>> ReadAsync(IDataSession session, CatalogItem table, IReadOnlyList<string> columns, CancellationToken cancellationToken)
    {
        var dialect = session.Dialect;
        var names = SqlList.Join(columns, dialect.Column);
        var result = await session.ExecuteAsync($"SELECT DISTINCT {names} FROM {dialect.Relation(table)}", cancellationToken).ConfigureAwait(false);
        var rows = new List<object?[]>();
        await foreach (var row in result.Rows!.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (Array.Exists(row, static value => value is null))
            {
                continue;
            }

            rows.Add(row);
            if (rows.Count == KeyRows)
            {
                break;
            }
        }

        return rows;
    }

    /// <summary>Describes a column.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table.</param>
    /// <param name="column">Column.</param>
    /// <param name="references">Keys of the referenced tables.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The column without a suggestion.</returns>
    private static async Task<SampleColumn> DescribeAsync(IDataSession session, TableModel table, ColumnModel column, List<object?[]>[] references, CancellationToken cancellationToken)
    {
        var isUnique = IsUnique(table, column.Name);
        var sample = new SampleColumn(column, ColumnTypes.ShapeOf(session.Dialect, column.Type))
        {
            IsUnique = isUnique,
            IsAutomatic = PortableDefault.IsAutomatic(table, column),
            IsRequired = column.Required || (table.Keys is [{ IsPrimary: true } key, ..] && NameList.Contains(key.Columns, column.Name)),
        };
        for (var index = 0; index < references.Length; index++)
        {
            var part = SqlList.IndexOf(table.ForeignKeys[index].Columns, column.Name, StringComparer.Ordinal);
            if (part >= 0)
            {
                return sample with { Reference = table.ForeignKeys[index], ReferenceNumber = index, ReferencePart = part, Parents = references[index] };
            }
        }

        return isUnique && !sample.IsAutomatic ? sample with { Next = await NextAsync(session, table, sample, cancellationToken).ConfigureAwait(false) } : sample;
    }

    /// <summary>Reads the column of an index part.</summary>
    /// <param name="part">Column name, which can be quoted, a function of a column, or another expression.</param>
    /// <returns>The name without quotes, or the expression.</returns>
    private static string NameOf(string part)
    {
        if (IndexFunction.Parse(part) is { } function)
        {
            return function.Column;
        }

        var tokens = new SqlTokens(part);
        return tokens.MoveNext() && tokens.IsLast ? tokens.Name : part;
    }

    /// <summary>Reports whether a column alone is a key.</summary>
    /// <param name="table">Table.</param>
    /// <param name="column">Column name.</param>
    /// <returns>Whether its values differ in every row.</returns>
    private static bool IsUnique(TableModel table, string column)
    {
        foreach (var key in table.Keys)
        {
            if (key.Columns is [var name] && name == column)
            {
                return true;
            }
        }

        foreach (var index in table.Indexes)
        {
            if (index is { IsUnique: true, Parts: [var part] } && NameOf(part) == column)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Finds a number that follows the stored ones.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table.</param>
    /// <param name="column">Column.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The number after the largest one, or after the number of rows for texts.</returns>
    private static async Task<long> NextAsync(IDataSession session, TableModel table, SampleColumn column, CancellationToken cancellationToken)
    {
        var dialect = session.Dialect;
        var value = column.Shape.Family is TypeFamily.Integer or TypeFamily.Decimal or TypeFamily.Real ? $"max({dialect.Column(column.Column.Name)})" : "count(*)";
        var result = await session.ExecuteAsync($"SELECT {value} AS largest FROM {dialect.Relation(table.Item)}", cancellationToken).ConfigureAwait(false);
        var next = 1L;
        await foreach (var row in result.Rows!.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            next = decimal.TryParse(CellText.Format(row[0]), NumberStyles.Float, CultureInfo.InvariantCulture, out var largest) && largest < long.MaxValue ? (long)decimal.Floor(largest) + 1 : next;
        }

        return next;
    }

    /// <summary>Reads the keys whose values can appear twice by accident.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table.</param>
    /// <param name="columns">Columns.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    /// <returns>The keys.</returns>
    private static async Task<List<SampleKey>> KeysAsync(IDataSession session, TableModel table, List<SampleColumn> columns, CancellationToken cancellationToken)
    {
        var lists = new List<IReadOnlyList<string>>();
        foreach (var key in table.Keys)
        {
            lists.Add(key.Columns);
        }

        foreach (var index in table.Indexes)
        {
            if (index.IsUnique)
            {
                // Values that differ in every row also differ in the rows of a condition.
                lists.Add(SqlList.Map(index.Parts, NameOf));
            }
        }

        var keys = new List<SampleKey>();
        foreach (var names in lists)
        {
            var positions = SqlList.Map(names, name => columns.FindIndex(column => column.Column.Name == name));
            if (Array.Exists(positions, static position => position < 0))
            {
                continue;
            }

            var used = new HashSet<string>();
            foreach (var row in await ReadAsync(session, table.Item, names, cancellationToken).ConfigureAwait(false))
            {
                _ = used.Add(SampleKey.Write(row)!);
            }

            keys.Add(new(positions, used));
        }

        return keys;
    }
}
