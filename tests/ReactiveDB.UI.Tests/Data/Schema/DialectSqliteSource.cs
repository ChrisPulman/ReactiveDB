// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Data.Sqlite;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Runs generated statements on a SQLite file.</summary>
internal static class DialectSqliteSource
{
    /// <summary>Schema of the file.</summary>
    private const string Main = "main";

    /// <summary>Opens an empty database.</summary>
    /// <param name="use">Uses the database.</param>
    /// <returns>Completion.</returns>
    internal static async Task OpenAsync(Func<DialectSource, Task> use)
    {
        using var directory = new TemporaryDirectory();
        var text = $"Data Source={directory.File("design.db")}";
        try
        {
            await use(Create(ProviderDialect.Sqlite.Connect(text)));
        }
        finally
        {
            // Pooled handles would keep the deleted file locked on Windows.
            await using var connection = new SqliteConnection(text);
            SqliteConnection.ClearPool(connection);
        }
    }

    /// <summary>Creates the test access to a database.</summary>
    /// <param name="database">Database.</param>
    /// <returns>The source.</returns>
    internal static DialectSource Create(RelationalDatabase database)
    {
        var source = new DialectSource(
            SqlDialects.Sqlite,
            Main,
            sql => DialectConnection.RunAsync(database, sql),
            sql => DialectConnection.QueryAsync(database, sql),
            item => ReadAsync(database, item));
        return source with { HasKeyNames = false, HasCheckNames = false };
    }

    /// <summary>Reads a table from the catalog.</summary>
    /// <param name="database">Database.</param>
    /// <param name="item">Table.</param>
    /// <returns>The definition, or null when it does not exist.</returns>
    private static async Task<TableModel?> ReadAsync(RelationalDatabase database, CatalogItem item)
    {
        var objects = await DialectConnection.QueryAsync(database, $"SELECT type, name, sql FROM main.sqlite_schema WHERE tbl_name = '{item.Name}' AND sql IS NOT NULL ORDER BY name");
        var definition = objects.Find(static row => row[0] is "table");
        if (definition is null)
        {
            return null;
        }

        var sql = (string)definition[2]!;
        var stored = new SqlDefinition(sql);
        var columns = new List<ColumnModel>();
        var primary = new SortedList<long, string>();
        foreach (var row in await DialectConnection.QueryAsync(database, $"SELECT name, type, \"notnull\", CAST(dflt_value AS TEXT), pk, hidden FROM pragma_table_xinfo('{item.Name}') ORDER BY cid"))
        {
            var name = (string)row[0]!;
            var computed = (long)row[5]! == 0 ? null : stored.After(name, "AS");
            columns.Add(new(name, (string)row[1]!, (long)row[2]! != 0, row[3] as string, stored.Has(name, "AUTOINCREMENT"), computed));
            if ((long)row[4]! != 0)
            {
                primary.Add((long)row[4]!, name);
            }
        }

        var table = new TableModel(item, columns, primary.Count == 0 ? [] : [new(null, true, [.. primary.Values])], [], Checks(sql), []) { Definition = sql };
        table = await AddIndexesAsync(database, table, objects);
        table = table with { Triggers = objects.FindAll(static row => row[0] is "trigger").ConvertAll(static row => new TriggerModel((string)row[1]!, string.Empty, (string)row[2]!)) };
        return await AddReferencesAsync(database, table);
    }

    /// <summary>Adds unique keys and indexes.</summary>
    /// <param name="database">Database.</param>
    /// <param name="table">Definition.</param>
    /// <param name="objects">Stored statements.</param>
    /// <returns>The extended definition.</returns>
    private static async Task<TableModel> AddIndexesAsync(RelationalDatabase database, TableModel table, List<object?[]> objects)
    {
        var indexes = await DialectConnection.QueryAsync(database, $"SELECT name, \"unique\", origin FROM pragma_index_list('{table.Item.Name}') WHERE origin <> 'pk' ORDER BY name");
        foreach (var index in indexes)
        {
            var name = (string)index[0]!;
            var parts = (await DialectConnection.QueryAsync(database, $"SELECT name FROM pragma_index_info('{name}') ORDER BY seqno")).ConvertAll(static row => row[0] as string);
            if (index[2] is "u")
            {
                table = table with { Keys = [.. table.Keys, new(name, false, parts.ConvertAll(static part => part!))] };
                continue;
            }

            var sql = (string)objects.Find(row => row[1] as string == name)![2]!;
            var condition = sql.IndexOf(" WHERE ", StringComparison.Ordinal);
            var filter = condition < 0 ? null : sql[(condition + " WHERE ".Length)..];
            var columns = parts.Contains(null) ? Expressions(sql) : parts.ConvertAll(static part => part!);
            table = table with { Indexes = [.. table.Indexes, new(name, (long)index[1]! != 0, columns, Filter: filter, Definition: sql)] };
        }

        return table;
    }

    /// <summary>Adds references.</summary>
    /// <param name="database">Database.</param>
    /// <param name="table">Definition.</param>
    /// <returns>The extended definition.</returns>
    private static async Task<TableModel> AddReferencesAsync(RelationalDatabase database, TableModel table)
    {
        var sql = $"SELECT id, \"table\", \"from\", \"to\", on_delete FROM pragma_foreign_key_list('{table.Item.Name}') ORDER BY id DESC, seq";
        foreach (var row in await DialectConnection.QueryAsync(database, sql))
        {
            var key = new ForeignKeyModel($"fk{row[0]}", [(string)row[2]!], new(CatalogKind.Table, (string)row[1]!, Main), [(string)row[3]!], (string)row[4]!);
            table = table with { ForeignKeys = [.. table.ForeignKeys, key] };
        }

        return table;
    }

    /// <summary>Reads the parts of an index that is not made of columns only.</summary>
    /// <param name="sql">CREATE INDEX statement.</param>
    /// <returns>The parts.</returns>
    private static List<string> Expressions(string sql)
    {
        var parts = new List<string>();
        var tokens = new SqlTokens(sql);
        while (tokens.MoveNext() && !tokens.Is("("))
        {
            _ = tokens.End;
        }

        var start = tokens.End;
        while (tokens.MoveNext())
        {
            if (tokens.Depth == 0)
            {
                parts.Add(sql[start..tokens.Start].Trim());
                break;
            }

            if (tokens.Depth != 1 || !tokens.Is(","))
            {
                continue;
            }

            parts.Add(sql[start..tokens.Start].Trim());
            start = tokens.End;
        }

        return parts;
    }

    /// <summary>Reads the row conditions, which only the statement contains.</summary>
    /// <param name="sql">CREATE statement.</param>
    /// <returns>The conditions with their names.</returns>
    private static List<CheckModel> Checks(string sql)
    {
        var checks = new List<CheckModel>();
        var tokens = new SqlTokens(sql);
        string? name = null;
        while (tokens.MoveNext())
        {
            if (tokens.Is("CONSTRAINT"))
            {
                _ = tokens.MoveNext();
                name = tokens.Name;
            }
            else if (tokens.Is("CHECK"))
            {
                _ = tokens.MoveNext();
                var (start, depth) = (tokens.End, tokens.Depth);
                while (tokens.MoveNext() && tokens.Depth != depth)
                {
                    _ = tokens.End;
                }

                checks.Add(new(name, sql[start..tokens.Start]));
                name = null;
            }
        }

        return checks;
    }
}
