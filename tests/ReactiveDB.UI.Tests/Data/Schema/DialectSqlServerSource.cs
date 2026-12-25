// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Data.SqlClient;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Runs generated statements on a SQL Server.</summary>
internal static class DialectSqlServerSource
{
    /// <summary>Joins the columns of a key or index in their order.</summary>
    private const string KeyColumns = """
        (SELECT STRING_AGG(CONVERT(nvarchar(max), c.name), N',') WITHIN GROUP (ORDER BY x.key_ordinal) FROM sys.index_columns AS x
            JOIN sys.columns AS c ON c.object_id = x.object_id AND c.column_id = x.column_id WHERE x.object_id = i.object_id AND x.index_id = i.index_id AND x.key_ordinal > 0)
        """;

    /// <summary>Position of the default of a column, of the table that a reference points to, and of the filter of an index.</summary>
    private const int Value = 3;

    /// <summary>Position of the numbering of a column, and of the column that a reference points to.</summary>
    private const int Extra = 4;

    /// <summary>Creates a function that opens empty databases on a server.</summary>
    /// <param name="server">Connection text.</param>
    /// <param name="use">Uses the database.</param>
    /// <returns>Completion.</returns>
    internal static async Task OpenAsync(string server, Func<DialectSource, Task> use)
    {
        var administrator = ProviderDialect.SqlServer.Connect(server);
        var name = DialectServer.CreateName();
        await DialectConnection.RunAsync(administrator, $"CREATE DATABASE {name}");
        var text = new SqlConnectionStringBuilder(server) { InitialCatalog = name }.ConnectionString;
        try
        {
            var database = ProviderDialect.SqlServer.Connect(text);
            await DialectConnection.RunAsync(database, "CREATE SCHEMA first");
            await DialectConnection.RunAsync(database, "CREATE SCHEMA other");
            await use(Create(database) with { OtherSchema = "other" });
        }
        finally
        {
            await ProviderConnection.ClearPoolAsync(ProviderDialect.SqlServer, text);
            await DialectConnection.RunAsync(administrator, ServerSql.RemoveDatabase(name));
        }
    }

    /// <summary>Creates the test access to a database.</summary>
    /// <param name="database">Database.</param>
    /// <returns>The source.</returns>
    private static DialectSource Create(RelationalDatabase database) => new(
        SqlDialects.SqlServer,
        "first",
        sql => DialectConnection.RunAsync(database, sql),
        sql => DialectConnection.QueryAsync(database, sql),
        item => ReadAsync(database, item)) { Integer = "int", Text = "nvarchar", Timestamp = "datetime2(7)", Boolean = "bit" };

    /// <summary>Reads a table from the catalog.</summary>
    /// <param name="database">Database.</param>
    /// <param name="item">Table.</param>
    /// <returns>The definition, or null when it does not exist.</returns>
    private static async Task<TableModel?> ReadAsync(RelationalDatabase database, CatalogItem item)
    {
        var id = $"OBJECT_ID(N'{SqlDialects.SqlServer.Relation(item)}')";
        var columns = await DialectConnection.QueryAsync(database, $"""
            SELECT c.name, CONCAT(y.name, CASE WHEN y.name IN ('nvarchar', 'nchar') THEN CONCAT('(', IIF(c.max_length < 0, 'max', CONVERT(varchar(10), c.max_length / 2)), ')')
                WHEN y.name IN ('varchar', 'char', 'varbinary', 'binary') THEN CONCAT('(', IIF(c.max_length < 0, 'max', CONVERT(varchar(10), c.max_length)), ')')
                WHEN y.name IN ('decimal', 'numeric') THEN CONCAT('(', c.precision, ',', c.scale, ')') WHEN y.name IN ('datetime2', 'datetimeoffset', 'time') THEN CONCAT('(', c.scale, ')') END),
                CONVERT(bit, 1 - c.is_nullable), d.definition, c.is_identity, g.definition
            FROM sys.columns AS c JOIN sys.types AS y ON y.user_type_id = c.user_type_id LEFT JOIN sys.default_constraints AS d ON d.object_id = c.default_object_id
                LEFT JOIN sys.computed_columns AS g ON g.object_id = c.object_id AND g.column_id = c.column_id
            WHERE c.object_id = {id} ORDER BY c.column_id
            """);
        if (columns.Count == 0)
        {
            return null;
        }

        var checks = await DialectConnection.QueryAsync(database, $"SELECT name, definition FROM sys.check_constraints WHERE parent_object_id = {id} ORDER BY name");
        var table = new TableModel(item, columns.ConvertAll(Column), [], [], checks.ConvertAll(static row => new CheckModel((string)row[0]!, (string)row[1]!)), []);
        var indexes = await DialectConnection.QueryAsync(database, $"""
            SELECT i.name, i.is_unique, {KeyColumns}, i.filter_definition, i.is_primary_key, i.is_unique_constraint FROM sys.indexes AS i WHERE i.object_id = {id} AND i.type > 0 ORDER BY i.name
            """);
        foreach (var row in indexes)
        {
            table = Add(table, row);
        }

        var references = await DialectConnection.QueryAsync(database, $"""
            SELECT f.name, c.name, SCHEMA_NAME(r.schema_id), r.name, d.name, f.delete_referential_action_desc
            FROM sys.foreign_keys AS f JOIN sys.foreign_key_columns AS x ON x.constraint_object_id = f.object_id JOIN sys.tables AS r ON r.object_id = f.referenced_object_id
                JOIN sys.columns AS c ON c.object_id = x.parent_object_id AND c.column_id = x.parent_column_id
                JOIN sys.columns AS d ON d.object_id = x.referenced_object_id AND d.column_id = x.referenced_column_id
            WHERE f.parent_object_id = {id} ORDER BY f.name
            """);
        return table with { ForeignKeys = references.ConvertAll(Reference) };
    }

    /// <summary>Reads a column.</summary>
    /// <param name="row">Catalog row.</param>
    /// <returns>The column.</returns>
    private static ColumnModel Column(object?[] row) => new((string)row[0]!, (string)row[1]!, (bool)row[2]!, row[Value] as string, (bool)row[Extra]!, row[^1] as string);

    /// <summary>Adds a key or an index.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="row">Catalog row.</param>
    /// <returns>The extended definition.</returns>
    private static TableModel Add(TableModel table, object?[] row)
    {
        var (name, columns, isPrimary) = ((string)row[0]!, ((string)row[2]!).Split(','), row[Extra] is true);
        return isPrimary || row[^1] is true
            ? table with { Keys = isPrimary ? [new(name, true, columns), .. table.Keys] : [.. table.Keys, new(name, false, columns)] }
            : table with { Indexes = [.. table.Indexes, new(name, row[1] is true, columns, Filter: row[Value] as string)] };
    }

    /// <summary>Reads a reference.</summary>
    /// <param name="row">Catalog row.</param>
    /// <returns>The reference.</returns>
    private static ForeignKeyModel Reference(object?[] row) =>
        new((string)row[0]!, [(string)row[1]!], new(CatalogKind.Table, (string)row[Value]!, (string)row[2]!), [(string)row[Extra]!], ((string)row[^1]!).Replace('_', ' '));
}
