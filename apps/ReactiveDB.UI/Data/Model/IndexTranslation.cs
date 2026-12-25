// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Writes the parts and the condition of an index for a copy of its table, which can belong to another engine.</summary>
/// <param name="source">Table of the index.</param>
/// <param name="target">Rules of the destination.</param>
/// <param name="names">New names of the columns by their names in the source.</param>
internal sealed class IndexTranslation(TableModel source, ISqlDialect target, IReadOnlyDictionary<string, string> names)
{
    /// <summary>Function by which PostgreSQL names what others call TRIM.</summary>
    private const string PostgreSqlTrim = "BTRIM";

    /// <summary>Function that removes spaces on both sides.</summary>
    private const string Trim = "TRIM";

    /// <summary>Follows renamed columns.</summary>
    private readonly SqlRename _rename = new(Changed(names), target.Column);

    /// <summary>Writes an index for a table of the same engine, which can have everything that the source has.</summary>
    /// <param name="index">Index.</param>
    /// <param name="problem">Receives why the table cannot have the index, or an empty string.</param>
    /// <returns>The index with the new names of its columns, or null.</returns>
    internal IndexModel? Move(IndexModel index, out string problem)
    {
        foreach (var column in source.Columns)
        {
            if (names.ContainsKey(column.Name) || !Array.Exists([.. index.Parts, index.Filter ?? string.Empty], part => Uses(part, column.Name)))
            {
                continue;
            }

            problem = $"the column {column.Name} is left out";
            return null;
        }

        problem = string.Empty;
        return index with { Parts = SqlList.Map(index.Parts, _rename.Part), Filter = _rename.Optional(index.Filter), Definition = null };
    }

    /// <summary>Writes an index for a table of any engine. Columns, functions of text and conditions with one column mean the same in several engines.</summary>
    /// <param name="index">Index.</param>
    /// <param name="table">New table with its columns.</param>
    /// <param name="problem">Receives why the table cannot have the index, or an empty string.</param>
    /// <returns>The index without what belongs only to the source, such as its method and directions, or null.</returns>
    internal IndexModel? Convert(IndexModel index, TableModel table, out string problem)
    {
        var parts = new string[index.Parts.Count];
        for (var place = 0; place < parts.Length; place++)
        {
            if (Convert(IndexPart.Parse(index.Parts[place]).Expression, table) is not { } part)
            {
                problem = $"the new table cannot have an index on {index.Parts[place]}";
                return null;
            }

            parts[place] = part;
        }

        var filter = ConvertFilter(index.Filter, table);
        var isWhole = filter is not null || string.IsNullOrWhiteSpace(index.Filter);
        if (!isWhole || (target == SqlDialects.Native && (NativeIndex.PartsProblem(table, parts) ?? NativeIndex.FilterProblem(table, filter)) is not null))
        {
            problem = isWhole ? "the new table cannot have an index on these columns" : $"the new table cannot have an index with the condition {index.Filter}";
            return null;
        }

        problem = string.Empty;
        return new(index.Name, index.IsUnique, parts, Filter: filter);
    }

    /// <summary>Selects the columns that get another name.</summary>
    /// <param name="names">New names of the columns by their names in the source.</param>
    /// <returns>The names that differ.</returns>
    private static Dictionary<string, string> Changed(IReadOnlyDictionary<string, string> names)
    {
        var changed = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, current) in names)
        {
            if (name != current)
            {
                changed.Add(name, current);
            }
        }

        return changed;
    }

    /// <summary>Reports whether a part of an index uses a column.</summary>
    /// <param name="part">Column, expression or condition.</param>
    /// <param name="column">Column name.</param>
    /// <returns>Whether it does.</returns>
    private static bool Uses(string part, string column) => IndexPart.Parse(part).Expression == column || SqlExpression.Mentions(part, column);

    /// <summary>Converts a part of an index.</summary>
    /// <param name="part">Column or expression of the source.</param>
    /// <param name="table">New table.</param>
    /// <returns>The part for the destination, or null.</returns>
    private string? Convert(string part, TableModel table)
    {
        if (names.TryGetValue(part, out var name))
        {
            return name;
        }

        if (IndexFunction.Parse(part) is not { } function || Function(function.Name) is not { } written || !names.TryGetValue(function.Column, out var column))
        {
            return null;
        }

        return Family(table, column) is TypeFamily.Text ? new IndexFunction(written, column).Write(target.Column(column)) : null;
    }

    /// <summary>Converts a condition.</summary>
    /// <param name="filter">Condition of the source, or null.</param>
    /// <param name="table">New table.</param>
    /// <returns>The condition for the destination, or null when there is none or the destination cannot use it.</returns>
    private string? ConvertFilter(string? filter, TableModel table)
    {
        var isKnown = (target.Features & DialectFeatures.PartialIndexes) != 0;
        if (!isKnown || IndexCondition.Parse(filter) is not { } condition || !names.TryGetValue(condition.Column, out var column))
        {
            return null;
        }

        return condition.Number is null || Family(table, column) is TypeFamily.Integer ? condition.Write(target.Column(column)) : null;
    }

    /// <summary>Finds the name of a text function in the destination.</summary>
    /// <param name="name">Name in the source, in capitals.</param>
    /// <returns>The name, or null when the destination has no index on this function.</returns>
    private string? Function(string name)
    {
        var plain = name.StartsWith(NativeIndex.SqlitePrefix, StringComparison.Ordinal) ? name[NativeIndex.SqlitePrefix.Length..] : name;
        plain = plain is PostgreSqlTrim ? Trim : plain;
        if (!NativeIndex.IsFunction(plain))
        {
            return null;
        }

        return target switch
        {
            _ when target == SqlDialects.Native => plain,
            _ when target == SqlDialects.Sqlite => plain.ToLowerInvariant(),
            _ when target == SqlDialects.PostgreSql => (plain is Trim ? PostgreSqlTrim : plain).ToLowerInvariant(),
            _ => null,
        };
    }

    /// <summary>Finds the kind of values of a new column.</summary>
    /// <param name="table">New table.</param>
    /// <param name="column">Column name.</param>
    /// <returns>The kind.</returns>
    private TypeFamily Family(TableModel table, string column) => table.Column(column) is { } found ? ColumnTypes.ShapeOf(target, found.Type).Family : TypeFamily.Other;
}
