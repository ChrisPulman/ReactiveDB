// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Runs generated statements on a PostgreSQL server.</summary>
internal static class DialectPostgreSqlSource
{
    /// <summary>Columns of a stored constraint, with their names in order.</summary>
    private const string ConstraintSql = """
        SELECT c.conname::text, c.contype::text, pg_get_expr(c.conbin, c.conrelid), n.nspname::text, r.relname::text, c.confdeltype::text,
            ARRAY(SELECT a.attname::text FROM unnest(c.conkey) WITH ORDINALITY AS k(number, place) JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = k.number ORDER BY k.place),
            ARRAY(SELECT a.attname::text FROM unnest(c.confkey) WITH ORDINALITY AS k(number, place) JOIN pg_attribute a ON a.attrelid = c.confrelid AND a.attnum = k.number ORDER BY k.place)
        FROM pg_constraint c LEFT JOIN pg_class r ON r.oid = c.confrelid LEFT JOIN pg_namespace n ON n.oid = r.relnamespace
        """;

    /// <summary>Position of the columns of a constraint.</summary>
    private const int Columns = 6;

    /// <summary>Position of the columns that a constraint refers to.</summary>
    private const int Targets = 7;

    /// <summary>Position of the default or expression of a column, and of the statement of an index.</summary>
    private const int Value = 3;

    /// <summary>Position of the table that a constraint refers to, after its schema, and of the numbering of a column.</summary>
    private const int Table = 4;

    /// <summary>Position of the action of a constraint.</summary>
    private const int Action = 5;

    /// <summary>Creates a function that opens empty schemas on a server.</summary>
    /// <param name="server">Connection text.</param>
    /// <param name="use">Uses the database.</param>
    /// <returns>Completion.</returns>
    internal static async Task OpenAsync(string server, Func<DialectSource, Task> use)
    {
        var database = ProviderDialect.PostgreSql.Connect(server);
        var schema = DialectServer.CreateName();
        var other = DialectServer.CreateName();
        await DialectConnection.RunAsync(database, $"CREATE SCHEMA {schema}; CREATE SCHEMA {other}");
        try
        {
            await use(Create(database, schema) with { OtherSchema = other });
        }
        finally
        {
            await DialectConnection.RunAsync(database, $"DROP SCHEMA {schema} CASCADE; DROP SCHEMA {other} CASCADE");
        }
    }

    /// <summary>Creates the test access to a database.</summary>
    /// <param name="database">Database.</param>
    /// <param name="schema">Test schema.</param>
    /// <returns>The source.</returns>
    private static DialectSource Create(RelationalDatabase database, string schema) => new(
        SqlDialects.PostgreSql,
        schema,
        sql => DialectConnection.RunAsync(database, sql),
        sql => DialectConnection.QueryAsync(database, sql),
        item => ReadAsync(database, item)) { Integer = "integer", Text = "character varying", Price = "numeric(10,2)" };

    /// <summary>Reads a table from the catalog.</summary>
    /// <param name="database">Database.</param>
    /// <param name="item">Table.</param>
    /// <returns>The definition, or null when it does not exist.</returns>
    private static async Task<TableModel?> ReadAsync(RelationalDatabase database, CatalogItem item)
    {
        var id = $"to_regclass('{SqlDialects.PostgreSql.Relation(item)}')";
        var columns = await DialectConnection.QueryAsync(database, $"""
            SELECT a.attname::text, format_type(a.atttypid, a.atttypmod), a.attnotnull, pg_get_expr(d.adbin, d.adrelid), a.attidentity::text, a.attgenerated::text
            FROM pg_attribute a LEFT JOIN pg_attrdef d ON d.adrelid = a.attrelid AND d.adnum = a.attnum
            WHERE a.attrelid = {id} AND a.attnum > 0 AND NOT a.attisdropped ORDER BY a.attnum
            """);
        if (columns.Count == 0)
        {
            return null;
        }

        var table = new TableModel(item, columns.ConvertAll(Column), [], [], [], []);
        foreach (var row in await DialectConnection.QueryAsync(database, $"{ConstraintSql} WHERE c.conrelid = {id} ORDER BY c.contype, c.conname"))
        {
            table = Add(table, row);
        }

        var indexes = await DialectConnection.QueryAsync(database, $"""
            SELECT c.relname::text, i.indisunique, pg_get_expr(i.indpred, i.indrelid), pg_get_indexdef(i.indexrelid),
                ARRAY(SELECT pg_get_indexdef(i.indexrelid, k, true) FROM generate_series(1, i.indnkeyatts) AS k)
            FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid
            WHERE i.indrelid = {id} AND NOT EXISTS (SELECT 1 FROM pg_constraint o WHERE o.conindid = i.indexrelid AND o.contype IN ('p', 'u')) ORDER BY 1
            """);
        return table with
        {
            Indexes = indexes.ConvertAll(static row => new IndexModel((string)row[0]!, (bool)row[1]!, (string[])row[^1]!, Filter: row[2] as string, Definition: row[Value] as string)),
        };
    }

    /// <summary>Reads a column.</summary>
    /// <param name="row">Catalog row.</param>
    /// <returns>The column.</returns>
    private static ColumnModel Column(object?[] row)
    {
        var (value, identity, generated) = (row[Value] as string, row[Table] as string, row[^1] is "s");
        return new((string)row[0]!, (string)row[1]!, (bool)row[2]!, generated ? null : value, !string.IsNullOrEmpty(identity), generated ? value : null);
    }

    /// <summary>Adds a constraint to a definition.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="row">Catalog row.</param>
    /// <returns>The extended definition.</returns>
    private static TableModel Add(TableModel table, object?[] row)
    {
        var name = (string)row[0]!;
        var columns = (string[])row[Columns]!;
        return row[1] switch
        {
            "p" or "u" => table with { Keys = [.. table.Keys, new(name, row[1] is "p", columns)] },
            "c" => table with { Checks = [.. table.Checks, new(name, (string)row[2]!)] },
            "f" => table with { ForeignKeys = [.. table.ForeignKeys, new(name, columns, Target(row), (string[])row[Targets]!, row[Action] is "c" ? "CASCADE" : "NO ACTION")] },
            _ => table,
        };
    }

    /// <summary>Reads the table that a reference points to.</summary>
    /// <param name="row">Catalog row.</param>
    /// <returns>The table.</returns>
    private static CatalogItem Target(object?[] row) => new(CatalogKind.Table, (string)row[Table]!, (string)row[Table - 1]!);
}
