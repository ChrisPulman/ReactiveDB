// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Decides how the ReactiveDB engine searches and sorts a column.</summary>
internal static class NativeSearch
{
    /// <summary>Converts a column to searchable text.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The text expression, or null when the column holds no text.</returns>
    internal static string? Text(ColumnModel column)
    {
        var name = NativeNames.Column(column.Name);
        return NativeTypes.TryParse(column.Type) is { } type ? Text(name, type) : Cast(name);
    }

    /// <summary>Reports whether a column can be sorted.</summary>
    /// <param name="column">Column.</param>
    /// <returns>Whether its values have an order.</returns>
    internal static bool IsOrderable(ColumnModel column) =>
        NativeTypes.TryParse(column.Type) is { } type && !NativeTypes.IsNested(type) && type.BaseName is not ("BLOB" or "GEOMETRY" or "VARIANT" or "JSON");

    /// <summary>Selects the filters that an index answers when they are evaluated before the others.</summary>
    /// <param name="query">Rows to read.</param>
    /// <returns>Equality filters on every column of one index, or an empty list.</returns>
    internal static IReadOnlyList<ColumnFilter> Seek(TableQuery query)
    {
        var equalities = new Dictionary<string, ColumnFilter>(StringComparer.OrdinalIgnoreCase);
        foreach (var filter in query.Filters)
        {
            if (IsEquality(filter))
            {
                _ = equalities.TryAdd(filter.Column.Name, filter);
            }
        }

        IReadOnlyList<string> best = [];
        if (equalities.Count != 0)
        {
            foreach (var key in query.Table.Keys)
            {
                best = Longer(best, key.Columns, equalities);
            }

            foreach (var index in query.Table.Indexes)
            {
                // An index with a condition answers only queries that repeat the condition.
                best = index.Filter is null ? Longer(best, index.Parts, equalities) : best;
            }
        }

        return SqlList.Map(best, name => equalities[name]);
    }

    /// <summary>Converts a typed column to searchable text.</summary>
    /// <param name="name">Column in SQL.</param>
    /// <param name="type">Parsed type.</param>
    /// <returns>The text expression, or null when the column holds no text.</returns>
    private static string? Text(string name, SqlLogicalType type) => type.BaseName switch
    {
        NativeTypes.Text => name,
        "BLOB" or "GEOMETRY" => null,
        "MAP" => Joined(Nested($"map_keys({name})", type.Children[0]), Nested($"map_values({name})", type.Children[1])),
        "UNION" => $"coalesce({string.Join(SqlList.Comma, SqlList.Map(type.FieldNames, field => Cast($"union_extract({name}, {SqlName.Literal(field)})")))})",
        _ => NativeTypes.IsNested(type) ? Nested(name, type) : Cast(name),
    };

    /// <summary>Reports whether an index can answer a filter.</summary>
    /// <param name="filter">Filter.</param>
    /// <returns>Whether it compares the column with present values.</returns>
    private static bool IsEquality(ColumnFilter filter)
    {
        foreach (var value in filter.Values)
        {
            if (value is null)
            {
                return false;
            }
        }

        return filter.Values.Count != 0 && (filter.Operator is FilterOperator.Equal || filter.Operator is FilterOperator.OneOf);
    }

    /// <summary>Selects the index that uses more filters.</summary>
    /// <param name="best">Columns of the best index so far.</param>
    /// <param name="columns">Columns of another index.</param>
    /// <param name="equalities">Equality filters by column.</param>
    /// <returns>The better of both.</returns>
    private static IReadOnlyList<string> Longer(IReadOnlyList<string> best, IReadOnlyList<string> columns, Dictionary<string, ColumnFilter> equalities)
    {
        foreach (var column in columns)
        {
            if (!equalities.ContainsKey(column))
            {
                return best;
            }
        }

        return columns.Count > best.Count ? columns : best;
    }

    /// <summary>Converts a list or structure to text through the variant type, which spells its content.</summary>
    /// <param name="expression">Value.</param>
    /// <param name="type">Its type.</param>
    /// <returns>The text expression, or null when the variant type cannot hold the value.</returns>
    private static string? Nested(string expression, SqlLogicalType type) => IsPlain(type) ? Cast($"CAST({expression} AS VARIANT)") : null;

    /// <summary>Joins two texts when both exist.</summary>
    /// <param name="left">First text, or null.</param>
    /// <param name="right">Second text, or null.</param>
    /// <returns>The joined text, or null when neither exists.</returns>
    private static string? Joined(string? left, string? right) => (left, right) switch
    {
        (null, _) => right,
        (_, null) => left,
        _ => $"{left} || ' ' || {right}",
    };

    /// <summary>Reports whether the variant type can hold every part of a type.</summary>
    /// <param name="type">Type.</param>
    /// <returns>Whether it converts.</returns>
    private static bool IsPlain(SqlLogicalType type)
    {
        foreach (var child in type.Children)
        {
            if (!IsPlain(child))
            {
                return false;
            }
        }

        return type.BaseName is not ("MAP" or "UNION" or "INTERVAL" or "BIT" or "GEOMETRY" or "BLOB");
    }

    /// <summary>Converts a value to text.</summary>
    /// <param name="expression">Value.</param>
    /// <returns>The text expression.</returns>
    private static string Cast(string expression) => $"CAST({expression} AS VARCHAR)";
}
