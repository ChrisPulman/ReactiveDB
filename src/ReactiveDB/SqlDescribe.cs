// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Binds schema discovery statements without enumerating the described query.</summary>
internal static class SqlDescribe
{
    /// <summary>One ordinary or escaped quoted identifier.</summary>
    internal const string Identifier = """(?:\w+|"(?:[^"]|"")+")""";

    /// <summary>One catalog object or a query after the description keyword.</summary>
    internal static readonly Regex Command = new(
        @"\A\s*(?:SHOW(?<list>(?:\s+TABLES(?:\s+FROM\s+"
        + $@"(?:(?<catalog>{Identifier})\s*\.\s*)?(?<scope>{Identifier}))?)?)"
        + """|SHOW\s+(?:(?<all>ALL\s+TABLES)|(?<databases>DATABASES)|(?<schemas>SCHEMAS)(?:\s+FROM\s+(?<database>\w+|"(?:[^"]|"")+"))?)"""
        + @"|(?:SHOW|DESC|DESCRIBE)\s+(?:(?<query>(?:SELECT|WITH|VALUES|PIVOT(?:_WIDER)?|UNPIVOT|FROM)\s+[\s\S]+)|(?<name>" + Identifier + @")))\s*;?\s*\z",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);

    /// <summary>Public output layout for DESCRIBE.</summary>
    private static readonly SqlMetadata Fields = new("column_name column_type null key default extra");

    /// <summary>Visible relations with parallel lists of field names and types.</summary>
    private static readonly string[] Relations = ["database", "schema", "name", "column_names", "column_types", "temporary"];

    /// <summary>Available database names.</summary>
    private static readonly string[] Databases = ["database_name"];

    /// <summary>Describes a catalog item, query or list of tables.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="resolve">Captured catalog lookup.</param>
    /// <param name="token">Query cancellation.</param>
    /// <param name="bindings">Captured extension services.</param>
    /// <returns>Schema result or null for a regular query.</returns>
    /// <exception cref="FormatException">Malformed description.</exception>
    internal static SqlResult? Bind(string sql, Func<string, ISqlSource> resolve, CancellationToken token, SqlStatementBindings? bindings = null)
    {
        var text = sql.AsSpan().TrimStart();
        if (!text.StartsWith("SHOW", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("DESC", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var match = Command.Match(sql.TrimEnd());
        if (!match.Success)
        {
            throw new FormatException("Expected a table, view or query to describe.");
        }

        if (match.Groups["list"].Success)
        {
            return ListTables(match.Groups["scope"].Value, match.Groups["catalog"].Value, resolve, token);
        }

        if (match.Groups["all"].Success)
        {
            var catalog = (SqlInformation)resolve("information_schema.tables");
            return new SqlResult(Relations, new SqlCatalogRows(Relations, catalog.AllTables(), token));
        }

        if (match.Groups["databases"].Success)
        {
            return new SqlResult(Databases, new SqlCatalogRows(Databases, [[SqlInformation.Catalog]], token));
        }

        if (match.Groups["schemas"].Success)
        {
            return ListSchemas(match.Groups["database"].Value, resolve, token);
        }

        var query = match.Groups["query"];
        if (!query.Success)
        {
            return Describe(Relation(SqlIdentifier.Decode(match.Groups["name"].Value), resolve));
        }

        var input = CatalogQuery.Execute(query.Value, new(resolve, 0, Bindings: bindings), token);
        return input.Rows is SqlDeferred pending ? pending.Then(result => Describe(Projection(result))) : Describe(Projection(input));

        SqlResult Describe(IEnumerable<object?[]> rows) => Fields.Bind(rows, SqlGrammar.Parse("SELECT * FROM description"), token);
    }

    /// <summary>Wraps captured database or expanded relation rows in the standard listing layout.</summary>
    /// <param name="rows">Captured metadata.</param>
    /// <param name="expanded">Whether to report expanded relation rows.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>The catalog listing.</returns>
    internal static SqlResult CatalogListing(IEnumerable<object?[]> rows, bool expanded, CancellationToken token)
    {
        var fields = expanded ? Relations : Databases;
        return new(fields, new SqlCatalogRows(fields, rows, token));
    }

    /// <summary>Reads primary and single-column unique key declarations.</summary>
    /// <param name="entry">Table or view.</param>
    /// <param name="resolve">Underlying view source lookup.</param>
    /// <returns>Ordered schema rows.</returns>
    internal static IEnumerable<object?[]> Definition(ITableState entry, Func<string, ISqlSource> resolve)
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
            yield return [SqlQuotedNames.Decode(field), type, nullable, key, column?.DefaultLiteral, null];
            index++;
        }
    }

    /// <summary>Restricts table listings to a visible database or schema.</summary>
    /// <param name="scope">Optional FROM name.</param>
    /// <param name="database">Optional catalog qualifier.</param>
    /// <param name="resolve">Captured catalog.</param>
    /// <param name="token">Query cancellation.</param>
    /// <param name="defaultSchema">Active schema when FROM is absent.</param>
    /// <returns>Sorted user relations in the requested namespace.</returns>
    /// <exception cref="KeyNotFoundException">Unknown namespace.</exception>
    internal static SqlResult ListTables(string scope, string database, Func<string, ISqlSource> resolve, CancellationToken token, string defaultSchema = SqlInformation.Schema)
    {
        const string catalog = SqlInformation.Catalog;
        const string schema = SqlInformation.Schema;
        database = SqlIdentifier.Decode(database);
        if (database.Length != 0 && !database.Equals(catalog, StringComparison.OrdinalIgnoreCase))
        {
            throw new KeyNotFoundException($"Unknown catalog '{database}'.");
        }

        var information = (SqlInformation)resolve("information_schema.tables");
        var decoded = SqlIdentifier.Decode(scope);
        var name = decoded.ToLowerInvariant() switch
        {
            "" => defaultSchema,
            catalog when database.Length == 0 => schema,
            "information_schema" => "information_schema",
            SqlSchemaNames.Temporary => SqlSchemaNames.Temporary,
            var other when information.HasSchema(other) => decoded,
            _ => throw new KeyNotFoundException($"Unknown catalog or schema '{decoded}'."),
        };
        string[] fields = ["name"];
        return new(fields, new SqlCatalogRows(fields, information.TableNames(name, decoded.Length == 0), token));
    }

    /// <summary>Lists schemas in the current database or validates an explicit database name.</summary>
    /// <param name="scope">Optional database identifier.</param>
    /// <param name="resolve">Captured catalog.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Sorted schema names.</returns>
    /// <exception cref="KeyNotFoundException">Unknown database.</exception>
    internal static SqlResult ListSchemas(string scope, Func<string, ISqlSource> resolve, CancellationToken token)
    {
        var database = SqlIdentifier.Decode(scope);
        if (database.Length != 0 && !database.Equals(SqlInformation.Catalog, StringComparison.OrdinalIgnoreCase))
        {
            throw new KeyNotFoundException($"Unknown database '{database}'.");
        }

        return CatalogQuery.Execute("SELECT CAST(schema_name AS VARCHAR) AS schema_name FROM information_schema.schemata ORDER BY schema_name", new(resolve, 0), token);
    }

    /// <summary>Reads column types without copying source constraints to a projection.</summary>
    /// <param name="input">Bound query.</param>
    /// <returns>One row per output field.</returns>
    internal static IEnumerable<object?[]> Projection(SqlResult input)
    {
        var types = SqlTableSource.DeclaredTypes(input.Names.Length, input.Origin);
        for (var index = 0; index < types.Length; index++)
        {
            var type = (input.Origin?.Declaration(index) ?? types[index]) is { } declaration ? SqlTypeInfo.Describe(declaration).Name : null;
            yield return [SqlQuotedNames.Decode(input.Names[index]), type, input.Origin?.Nullable?[index] == false ? SqlInformation.No : SqlInformation.Yes, null, null, null];
        }
    }

    /// <summary>Resolves a single description operand against its owning catalog.</summary>
    /// <param name="name">Decoded catalog key.</param>
    /// <param name="resolve">Captured relation lookup.</param>
    /// <returns>Metadata rows for the relation.</returns>
    /// <exception cref="KeyNotFoundException">The name is not a relation.</exception>
    private static IEnumerable<object?[]> Relation(string name, Func<string, ISqlSource> resolve) =>
        resolve(name) switch
        {
            SqlAttachedSource attached => attached.Definition(),
            SqlApplicationTableSource live => Definition(live.Describe(), resolve),
            ITableState table => Definition(table, resolve),
            _ => throw new KeyNotFoundException($"Unknown relation '{SqlSchemaNames.Display(name)}'."),
        };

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
