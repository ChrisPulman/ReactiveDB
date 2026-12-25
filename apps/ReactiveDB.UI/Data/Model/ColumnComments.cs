// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Reads the comments of columns from the servers that store them.</summary>
internal static class ColumnComments
{
    /// <summary>Query for PostgreSQL.</summary>
    private const string PostgreSql = """
        SELECT n.nspname, c.relname, a.attname, d.description
        FROM pg_catalog.pg_description d
          JOIN pg_catalog.pg_class c ON c.oid = d.objoid AND d.classoid = 'pg_catalog.pg_class'::pg_catalog.regclass
          JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
          JOIN pg_catalog.pg_attribute a ON a.attrelid = c.oid AND a.attnum = d.objsubid
        WHERE d.objsubid > 0 AND n.nspname NOT IN ('pg_catalog', 'information_schema')
        """;

    /// <summary>Query for MySQL and MariaDB.</summary>
    private const string MySql = """
        SELECT table_schema, table_name, column_name, column_comment
        FROM information_schema.columns
        WHERE column_comment <> '' AND table_schema NOT IN ('mysql', 'sys', 'information_schema', 'performance_schema')
        """;

    /// <summary>Query for SQL Server, where tools store descriptions as a property.</summary>
    private const string SqlServer = """
        SELECT s.name, o.name, c.name, CAST(p.value AS nvarchar(max))
        FROM sys.extended_properties p
          JOIN sys.objects o ON o.object_id = p.major_id
          JOIN sys.schemas s ON s.schema_id = o.schema_id
          JOIN sys.columns c ON c.object_id = p.major_id AND c.column_id = p.minor_id
        WHERE p.class = 1 AND p.name = 'MS_Description'
        """;

    /// <summary>Reads all comments.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Comments by schema, table and column. It is empty for sources without comments.</returns>
    internal static async Task<IReadOnlyDictionary<(string Schema, string Table, string Column), string>> ReadAsync(IDataSession session, CancellationToken cancellationToken)
    {
        var comments = new Dictionary<(string Schema, string Table, string Column), string>();
        if (QueryOf(session.Dialect) is not { } query)
        {
            return comments;
        }

        var result = await session.ExecuteAsync(query, cancellationToken).ConfigureAwait(false);
        await foreach (var row in result.Rows!.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (row is [string schema, string table, string column, string comment])
            {
                comments[(schema, table, column)] = comment;
            }
        }

        return comments;
    }

    /// <summary>Selects the query of a source.</summary>
    /// <param name="dialect">Dialect of the source.</param>
    /// <returns>Query, or null when the source has no comments.</returns>
    private static string? QueryOf(ISqlDialect dialect)
    {
        if (dialect == SqlDialects.PostgreSql)
        {
            return PostgreSql;
        }

        if (dialect == SqlDialects.MySql)
        {
            return MySql;
        }

        return dialect == SqlDialects.SqlServer ? SqlServer : null;
    }
}
