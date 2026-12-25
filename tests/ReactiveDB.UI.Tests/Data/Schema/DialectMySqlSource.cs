// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Runs generated statements on a MariaDB server.</summary>
internal static class DialectMySqlSource
{
    /// <summary>Position of the default of a column, and of the table that a reference points to.</summary>
    private const int Value = 3;

    /// <summary>Position of the numbering of a column, and of the column that a reference points to.</summary>
    private const int Extra = 4;

    /// <summary>Creates a function that opens empty databases on a server.</summary>
    /// <param name="server">Connection text.</param>
    /// <param name="use">Uses the database.</param>
    /// <returns>Completion.</returns>
    internal static async Task OpenAsync(string server, Func<DialectSource, Task> use)
    {
        var database = ProviderDialect.MySql.Connect(server);
        var schema = DialectServer.CreateName();
        var other = DialectServer.CreateName();
        await DialectConnection.RunAsync(database, $"CREATE DATABASE {schema} CHARACTER SET utf8mb4; CREATE DATABASE {other} CHARACTER SET utf8mb4");
        try
        {
            await use(Create(database, schema) with { OtherSchema = other });
        }
        finally
        {
            await DialectConnection.RunAsync(database, $"SET foreign_key_checks = 0; DROP DATABASE {schema}; DROP DATABASE {other}");
        }
    }

    /// <summary>Creates the test access to a database.</summary>
    /// <param name="database">Database.</param>
    /// <param name="schema">Test database.</param>
    /// <returns>The source.</returns>
    private static DialectSource Create(RelationalDatabase database, string schema) => new(
        SqlDialects.MySql,
        schema,
        sql => DialectConnection.RunAsync(database, sql),
        sql => DialectConnection.QueryAsync(database, sql),
        item => ReadAsync(database, item)) { Integer = "int", Timestamp = "datetime(6)", HasPrimaryNames = false };

    /// <summary>Reads a table from the catalog.</summary>
    /// <param name="database">Database.</param>
    /// <param name="item">Table.</param>
    /// <returns>The definition, or null when it does not exist.</returns>
    private static async Task<TableModel?> ReadAsync(RelationalDatabase database, CatalogItem item)
    {
        var filter = $"TABLE_SCHEMA = '{item.Schema}' AND TABLE_NAME = '{item.Name}'";
        var columns = await DialectConnection.QueryAsync(database, $"""
            SELECT COLUMN_NAME, COLUMN_TYPE, IS_NULLABLE = 'NO', COLUMN_DEFAULT, EXTRA LIKE '%auto_increment%', GENERATION_EXPRESSION
            FROM information_schema.COLUMNS WHERE {filter} ORDER BY ORDINAL_POSITION
            """);
        if (columns.Count == 0)
        {
            return null;
        }

        var definition = await DialectConnection.QueryAsync(database, $"SHOW CREATE TABLE {SqlDialects.MySql.Relation(item)}");
        var checks = await DialectConnection.QueryAsync(database, $"""
            SELECT CONSTRAINT_NAME, CHECK_CLAUSE FROM information_schema.CHECK_CONSTRAINTS
            WHERE CONSTRAINT_SCHEMA = '{item.Schema}' AND TABLE_NAME = '{item.Name}' AND LEVEL = 'Table' ORDER BY 1
            """);
        var table = new TableModel(item, columns.ConvertAll(Column), [], [], checks.ConvertAll(static row => new CheckModel((string)row[0]!, (string)row[1]!)), [])
        {
            Definition = (string)definition[0][1]!,
        };
        table = await AddReferencesAsync(database, table);
        return await AddIndexesAsync(database, table);
    }

    /// <summary>Reads a column.</summary>
    /// <param name="row">Catalog row.</param>
    /// <returns>The column.</returns>
    private static ColumnModel Column(object?[] row)
    {
        var type = ((string)row[1]!).Replace("int(11)", "int", StringComparison.Ordinal).Replace("bigint(20)", "bigint", StringComparison.Ordinal);
        var value = row[Value] is string text and not "NULL" ? text : null;
        return new((string)row[0]!, type, Convert.ToBoolean(row[2], null), value, Convert.ToBoolean(row[Extra], null), row[^1] as string);
    }

    /// <summary>Adds references.</summary>
    /// <param name="database">Database.</param>
    /// <param name="table">Definition.</param>
    /// <returns>The extended definition.</returns>
    private static async Task<TableModel> AddReferencesAsync(RelationalDatabase database, TableModel table)
    {
        var rows = await DialectConnection.QueryAsync(database, $"""
            SELECT k.CONSTRAINT_NAME, k.COLUMN_NAME, k.REFERENCED_TABLE_SCHEMA, k.REFERENCED_TABLE_NAME, k.REFERENCED_COLUMN_NAME, r.DELETE_RULE
            FROM information_schema.KEY_COLUMN_USAGE k
            INNER JOIN information_schema.REFERENTIAL_CONSTRAINTS r ON r.CONSTRAINT_SCHEMA = k.CONSTRAINT_SCHEMA AND r.CONSTRAINT_NAME = k.CONSTRAINT_NAME AND r.TABLE_NAME = k.TABLE_NAME
            WHERE k.TABLE_SCHEMA = '{table.Item.Schema}' AND k.TABLE_NAME = '{table.Item.Name}' AND k.REFERENCED_TABLE_NAME IS NOT NULL ORDER BY 1
            """);
        foreach (var row in rows)
        {
            var target = new CatalogItem(CatalogKind.Table, (string)row[Value]!, (string)row[2]!);
            table = table with { ForeignKeys = [.. table.ForeignKeys, new((string)row[0]!, [(string)row[1]!], target, [(string)row[Extra]!], (string)row[^1]!)] };
        }

        return table;
    }

    /// <summary>Adds keys and indexes. The indexes that the server creates for references are left out.</summary>
    /// <param name="database">Database.</param>
    /// <param name="table">Definition.</param>
    /// <returns>The extended definition.</returns>
    private static async Task<TableModel> AddIndexesAsync(RelationalDatabase database, TableModel table)
    {
        var rows = await DialectConnection.QueryAsync(database, $"""
            SELECT INDEX_NAME, NON_UNIQUE = 0, GROUP_CONCAT(COLUMN_NAME ORDER BY SEQ_IN_INDEX)
            FROM information_schema.STATISTICS WHERE TABLE_SCHEMA = '{table.Item.Schema}' AND TABLE_NAME = '{table.Item.Name}' GROUP BY 1, 2 ORDER BY 1
            """);
        foreach (var row in rows)
        {
            var name = (string)row[0]!;
            var isUnique = Convert.ToBoolean(row[1], null);
            var isPrimary = name.Equals("PRIMARY", StringComparison.Ordinal);
            var columns = ((string)row[^1]!).Split(',');
            if (isPrimary || name.StartsWith("uq_", StringComparison.Ordinal))
            {
                table = table with { Keys = [.. table.Keys, new(isPrimary ? null : name, isPrimary, columns)] };
            }
            else if (!name.StartsWith("fk_", StringComparison.Ordinal))
            {
                table = table with { Indexes = [.. table.Indexes, new(name, isUnique, columns)] };
            }
        }

        return table;
    }
}
