// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Binds schema discovery statements without enumerating the described query.</summary>
internal static class SqlDescribe
{
    /// <summary>One catalog object or a query after the description keyword.</summary>
    private static readonly Regex Command = new(
        @"\A\s*(?:(?<list>SHOW\s+TABLES)|(?:SHOW|DESC|DESCRIBE)\s+(?:(?<query>(?:SELECT|WITH|VALUES|PIVOT(?:_WIDER)?|UNPIVOT|FROM)\s+[\s\S]+)|(?<name>\w+)))\s*;?\s*\z",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Public output layout for DESCRIBE.</summary>
    private static readonly SqlMetadata Fields = new("column_name column_type null key default extra");

    /// <summary>Describes a catalog item, query or list of tables.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="resolve">Captured catalog lookup.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Schema result or null for a regular query.</returns>
    /// <exception cref="FormatException">Malformed description.</exception>
    internal static SqlResult? Bind(string sql, Func<string, ISqlSource> resolve, CancellationToken token)
    {
        var text = sql.AsSpan().TrimStart();
        if (!text.StartsWith("SHOW", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("DESC", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var match = Command.Match(sql);
        if (!match.Success)
        {
            throw new FormatException("Expected a table, view or query to describe.");
        }

        if (match.Groups["list"].Success)
        {
            return CatalogQuery.Execute("SELECT table_name AS name FROM information_schema.tables ORDER BY name", resolve, token);
        }

        var query = match.Groups["query"];
        if (!query.Success)
        {
            return Describe(Definition((ITableState)resolve(match.Groups["name"].Value), resolve));
        }

        var input = CatalogQuery.Execute(query.Value, resolve, token);
        return input.Rows is SqlDeferred pending ? pending.Then(result => Describe(Projection(result))) : Describe(Projection(input));

        SqlResult Describe(IEnumerable<object?[]> rows) => Fields.Bind(rows, SqlGrammar.Parse("SELECT * FROM description"), token);
    }

    /// <summary>Reads column types without copying source constraints to a projection.</summary>
    /// <param name="input">Bound query.</param>
    /// <returns>One row per output field.</returns>
    private static IEnumerable<object?[]> Projection(SqlResult input)
    {
        var types = SqlTableSource.DeclaredTypes(input.Names.Length, input.Origin);
        for (var index = 0; index < types.Length; index++)
        {
            var type = (input.Origin?.ArrayTypes?[index] ?? types[index]) is { } declaration ? SqlTypeInfo.Describe(declaration).Name : null;
            yield return [input.Names[index], type, SqlInformation.Yes, null, null, null];
        }
    }

    /// <summary>Reads primary and single-column unique key declarations.</summary>
    /// <param name="entry">Table or view.</param>
    /// <param name="resolve">Underlying view source lookup.</param>
    /// <returns>Ordered schema rows.</returns>
    private static IEnumerable<object?[]> Definition(ITableState entry, Func<string, ISqlSource> resolve)
    {
        var layout = (entry as SqlTable)?.Layout;
        var types = (entry as SqlView)?.DeclaredTypes(resolve);
        var index = 0;
        foreach (var field in entry.ColumnNames)
        {
            var column = layout?.Columns[index];
            var primary = layout?.KeyColumns.Contains(field) == true;
            var nullable = Nullability(primary, column);
            var type = SqlTypeInfo.Field(column, types, index).Name;
            var key = primary ? "PRI" : Unique(layout, index);
            yield return [field, type, nullable, key, column?.DefaultLiteral, null];
            index++;
        }
    }

    /// <summary>Applies null restrictions to primary and required columns.</summary>
    /// <param name="primary">Primary key membership.</param>
    /// <param name="column">Declared column.</param>
    /// <returns>SQL nullability flag.</returns>
    private static string Nullability(bool primary, SqlColumn? column) => primary || column?.Required == true ? SqlInformation.No : SqlInformation.Yes;

    /// <summary>Checks single-column uniqueness without treating a composite key as individual constraints.</summary>
    /// <param name="layout">Table schema when declared in SQL.</param>
    /// <param name="index">Column offset.</param>
    /// <returns>Key label or null.</returns>
    private static string? Unique(SqlLayout? layout, int index)
    {
        if (layout is null)
        {
            return null;
        }

        foreach (var key in layout.EmptyIndexes)
        {
            if (key.Positions.Length == 1 && key.Positions[0] == index)
            {
                return "UNI";
            }
        }

        return null;
    }
}
