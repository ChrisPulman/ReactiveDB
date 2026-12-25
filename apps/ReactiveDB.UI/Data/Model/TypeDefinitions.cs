// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Reads the types that users of PostgreSQL and SQL Server defined, because tables cannot be created without them.</summary>
internal static class TypeDefinitions
{
    /// <summary>End of the type of a list.</summary>
    private const string ListMark = "[]";

    /// <summary>Lists the types of SQL Server with their base, which is missing for types of a .NET library.</summary>
    private const string SqlServer = """
        SELECT CONCAT(QUOTENAME(s.name), N'.', QUOTENAME(t.name)), s.name, t.name, N'a',
          CASE WHEN t.is_assembly_type = 0 THEN CONCAT(b.name,
            CASE WHEN b.name IN (N'nvarchar', N'nchar', N'varchar', N'char', N'varbinary', N'binary')
                THEN CONCAT(N'(', CASE t.max_length WHEN -1 THEN N'max' ELSE CAST(t.max_length / CASE WHEN b.name LIKE N'n%' THEN 2 ELSE 1 END AS nvarchar(10)) END, N')')
              WHEN b.name IN (N'decimal', N'numeric') THEN CONCAT(N'(', t.precision, N',', t.scale, N')')
              WHEN b.name IN (N'datetime2', N'datetimeoffset', N'time') THEN CONCAT(N'(', t.scale, N')') END,
            CASE t.is_nullable WHEN 0 THEN N' NOT NULL' END) END
        FROM sys.types AS t JOIN sys.schemas AS s ON s.schema_id = t.schema_id LEFT JOIN sys.types AS b ON b.user_type_id = t.system_type_id
        WHERE t.is_user_defined = 1 AND t.is_table_type = 0
        ORDER BY 1
        """;

    /// <summary>Lists the types of PostgreSQL with their definition, which is missing for types with several fields and for ranges.</summary>
    private const string PostgreSql = """
        SELECT pg_catalog.format_type(t.oid, NULL), n.nspname, t.typname, t.typtype::text,
          CASE t.typtype
            WHEN 'e' THEN (SELECT string_agg(pg_catalog.quote_literal(e.enumlabel), ', ' ORDER BY e.enumsortorder) FROM pg_catalog.pg_enum e WHERE e.enumtypid = t.oid)
            WHEN 'd' THEN pg_catalog.format_type(t.typbasetype, t.typtypmod) || CASE WHEN t.typnotnull THEN ' NOT NULL' ELSE '' END || COALESCE(' DEFAULT ' || t.typdefault, '')
              || COALESCE((SELECT string_agg(' CONSTRAINT ' || pg_catalog.quote_ident(c.conname) || ' ' || pg_catalog.pg_get_constraintdef(c.oid), '' ORDER BY c.conname)
                FROM pg_catalog.pg_constraint c WHERE c.contypid = t.oid AND c.contype = 'c'), '')
          END
        FROM pg_catalog.pg_type t
          JOIN pg_catalog.pg_namespace n ON n.oid = t.typnamespace
          LEFT JOIN pg_catalog.pg_class r ON r.oid = t.typrelid
        WHERE n.nspname NOT IN ('pg_catalog', 'information_schema') AND (t.typtype IN ('e', 'd', 'r') OR r.relkind = 'c')
        ORDER BY t.typtype DESC, 1
        """;

    /// <summary>Reads the types that columns use.</summary>
    /// <param name="session">Source.</param>
    /// <param name="tables">Tables.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Type names with the statement that creates a missing type, or null when the statement is unknown, and the allowed values of a list.</returns>
    internal static async Task<IReadOnlyList<(string Name, string? Sql, IReadOnlyList<string>? Values)>> ReadAsync(
        IDataSession session,
        IReadOnlyList<TableModel> tables,
        CancellationToken cancellationToken)
    {
        var types = new List<(string Name, string? Sql, IReadOnlyList<string>? Values)>();
        var isPostgreSql = session.Dialect == SqlDialects.PostgreSql;
        if (!isPostgreSql && session.Dialect != SqlDialects.SqlServer)
        {
            return types;
        }

        var used = Used(tables);
        var result = await session.ExecuteAsync(isPostgreSql ? PostgreSql : SqlServer, cancellationToken).ConfigureAwait(false);
        await foreach (var row in result.Rows!.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (row is not [string type, string schema, string name, string kind, var definition] || !used.Contains(type))
            {
                continue;
            }

            var isList = kind is "e";
            var relation = session.Dialect.Relation(new(CatalogKind.Table, name, schema));
            types.Add(definition is string text
                ? (type, isPostgreSql ? Create(relation, isList, text) : Name(relation, text), isList ? SampleLimits.Constants(text, 0) : null)
                : (type, null, null));
        }

        return types;
    }

    /// <summary>Lists the types that tables use.</summary>
    /// <param name="tables">Tables.</param>
    /// <returns>Type names without the mark of a list.</returns>
    private static HashSet<string> Used(IReadOnlyList<TableModel> tables)
    {
        var used = new HashSet<string>();
        foreach (var table in tables)
        {
            foreach (var column in table.Columns)
            {
                _ = used.Add(column.Type.Replace(ListMark, string.Empty, StringComparison.Ordinal));
            }
        }

        return used;
    }

    /// <summary>Writes the statement that gives a type of SQL Server another name.</summary>
    /// <param name="name">Quoted name.</param>
    /// <param name="definition">The type below it.</param>
    /// <returns>The statement.</returns>
    private static string Name(string name, string definition) => $"IF TYPE_ID({SqlServerLiteral.National(name)}) IS NULL CREATE TYPE {name} FROM {definition}";

    /// <summary>Writes the statement that creates a type. PostgreSQL has no other way to skip an existing one.</summary>
    /// <param name="name">Quoted name.</param>
    /// <param name="isList">Whether the type is a list of allowed values.</param>
    /// <param name="definition">Allowed values, or the type and its conditions.</param>
    /// <returns>The statement.</returns>
    private static string Create(string name, bool isList, string definition)
    {
        var create = isList ? $"CREATE TYPE {name} AS ENUM ({definition})" : $"CREATE DOMAIN {name} AS {definition}";
        return $"DO {SqlName.Literal($"BEGIN {create}; EXCEPTION WHEN duplicate_object THEN NULL; END")}";
    }
}
