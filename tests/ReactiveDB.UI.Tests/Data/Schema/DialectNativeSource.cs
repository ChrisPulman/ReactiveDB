// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Runs generated statements on an in-memory ReactiveDB database.</summary>
internal static class DialectNativeSource
{
    /// <summary>Second schema.</summary>
    private const string Other = "archive";

    /// <summary>Columns of the constraint catalog.</summary>
    private const string ConstraintColumns = "constraint_type, constraint_name, expression, constraint_column_names, referenced_table, referenced_column_names";

    /// <summary>Opens an empty database.</summary>
    /// <param name="use">Uses the database.</param>
    /// <returns>Completion.</returns>
    internal static async Task OpenAsync(Func<DialectSource, Task> use)
    {
        await using var session = SourceFactory.CreateMemory(1);
        await RunAsync(session, $"CREATE SCHEMA {Other}");
        var source = new DialectSource(session.Dialect, "main", sql => RunAsync(session, sql), sql => QueryAsync(session, sql), item => ReadAsync(session, item));
        await use(source with { OtherSchema = Other, HasCheckNames = false });
    }

    /// <summary>Runs a query.</summary>
    /// <param name="session">Open session.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Its rows.</returns>
    internal static async Task<List<object?[]>> QueryAsync(IDataSession session, string sql)
    {
        var result = await session.ExecuteAsync(sql, CancellationToken.None);
        var rows = new List<object?[]>();
        await foreach (var row in result.Rows!.Rows)
        {
            rows.Add(row);
        }

        return rows;
    }

    /// <summary>Runs a script.</summary>
    /// <param name="session">Open session.</param>
    /// <param name="sql">Script.</param>
    /// <returns>Completion.</returns>
    internal static async Task RunAsync(IDataSession session, string sql) => _ = await session.ExecuteAsync(sql, CancellationToken.None);

    /// <summary>Reads a table from the catalog.</summary>
    /// <param name="session">Open session.</param>
    /// <param name="item">Table.</param>
    /// <returns>The definition, or null when it does not exist.</returns>
    private static async Task<TableModel?> ReadAsync(IDataSession session, CatalogItem item)
    {
        var filter = $"WHERE schema_name = '{item.Schema}' AND table_name = '{item.Name}'";
        var columns = await QueryAsync(session, $"SELECT column_name, data_type, is_nullable, column_default FROM reactivedb_columns() {filter} ORDER BY column_index");
        if (columns.Count == 0)
        {
            return null;
        }

        var result = new TableModel(item, columns.ConvertAll(static row => new ColumnModel((string)row[0]!, (string)row[1]!, !(bool)row[2]!, Optional(row[3]))), [], [], [], []);
        foreach (var row in await QueryAsync(session, $"SELECT {ConstraintColumns} FROM reactivedb_constraints() {filter} ORDER BY constraint_type, constraint_index"))
        {
            result = await AddAsync(session, result, row);
        }

        var indexes = await QueryAsync(session, $"SELECT index_name, is_unique, expressions, sql FROM reactivedb_indexes() {filter} AND index_name IS NOT NULL");
        return result with
        {
            Indexes = indexes.ConvertAll(static row =>
                new IndexModel((string)row[0]!, (bool)row[1]!, ((string)row[2]!).Split(", "), null, new IndexText((string)row[3]!).Filter, (string)row[3]!)),
        };
    }

    /// <summary>Adds a constraint to a definition.</summary>
    /// <param name="session">Open session.</param>
    /// <param name="table">Definition.</param>
    /// <param name="row">Constraint.</param>
    /// <returns>The extended definition.</returns>
    private static async Task<TableModel> AddAsync(IDataSession session, TableModel table, object?[] row)
    {
        var name = (string)row[1]!;
        switch (row[0])
        {
            case "PRIMARY KEY" or "UNIQUE":
            {
                return table with { Keys = [.. table.Keys, new(NativeNames.IsGenerated(name, table.Item.Name) ? null : name, row[0] is "PRIMARY KEY", Names(row[3]))] };
            }

            case "FOREIGN KEY":
            {
                var filter = $"schema_name = '{table.Item.Schema}' AND object_name = '{table.Item.Name}' AND referenced_object_name = '{row[4]}'";
                var schemas = await QueryAsync(session, $"SELECT referenced_schema_name FROM reactivedb_dependencies() WHERE {filter}");
                var target = new CatalogItem(CatalogKind.Table, (string)row[4]!, (string)schemas[0][0]!);
                return table with { ForeignKeys = [.. table.ForeignKeys, new(name, Names(row[3]), target, Names(row[5]))] };
            }

            default:
            {
                var isRequirement = name.EndsWith("_not_null", StringComparison.Ordinal);
                return isRequirement ? table : table with { Checks = [.. table.Checks, new(name, (string)row[2]!)] };
            }
        }
    }

    /// <summary>Reads a default that the catalog may write as a missing value.</summary>
    /// <param name="value">Catalog value.</param>
    /// <returns>The default, or null.</returns>
    private static string? Optional(object? value) => value is string text and not "NULL" ? text : null;

    /// <summary>Reads a list of names.</summary>
    /// <param name="value">List value.</param>
    /// <returns>The names.</returns>
    private static List<string> Names(object? value)
    {
        var names = new List<string>();
        foreach (var name in value as IEnumerable ?? Array.Empty<object>())
        {
            names.Add((string)name);
        }

        return names;
    }
}
