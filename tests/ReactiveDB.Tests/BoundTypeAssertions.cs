// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compares created table types for empty, all-null and populated sources.</summary>
internal static class BoundTypeAssertions
{
    /// <summary>Result table created from the populated source.</summary>
    internal const string Populated = "populated";

    /// <summary>Columns shared by the three sources.</summary>
    private const string Columns = "id INTEGER, i INTEGER, b BIGINT, h HUGEINT, g BIGNUM, d DECIMAL(9,2), f DOUBLE, dt DATE, ts TIMESTAMP, tm TIME, "
        + "s VARCHAR, bo BOOLEAN, l INTEGER[], lb BIGINT[], ls VARCHAR[], l3 INTEGER[3], st STRUCT(a BIGINT, b VARCHAR), m MAP(VARCHAR, BIGINT), "
        + "un UNION(n INTEGER, t VARCHAR), op VARCHAR, doc VARCHAR, sch VARCHAR, p VARCHAR, ps VARCHAR[]";

    /// <summary>Two rows whose dynamic operands select different result types.</summary>
    private const string Rows = "(1, 1, 10, 100, 1000, 1.25, 1.5, DATE '2024-01-01', TIMESTAMP '2024-01-01 01:02:03', TIME '01:02:03', "
        + "'x', true, [1, 2], [1, 2], ['a', 'b'], [1, 2, 3], {'a': 1, 'b': 'q'}, MAP {'k': 1}, "
        + "union_value(n := 1), 'sum', '{\"a\":\"2\",\"b\":[1]}', '{\"a\":\"INTEGER\"}', '$', ['$']), "
        + "(2, 2, 20, 200, 2000, 2.25, 2.5, DATE '2024-01-02', TIMESTAMP '2024-01-02 01:02:03', TIME '02:02:03', "
        + "'y', false, [3], [3], ['c'], [4, 5, 6], {'a': 2, 'b': 'w'}, MAP {'k': 2}, "
        + "union_value(n := 2), 'list', '{\"a\":\"2\",\"b\":[1]}', '{\"b\":[\"BIGINT\"]}', '$.*', ['$.*'])";

    /// <summary>Creates one table from each source and checks the persisted type.</summary>
    /// <param name="expression">Projected expression.</param>
    /// <param name="type">Expected declaration for every source.</param>
    /// <returns>The populated database, with the results in table <see cref="Populated"/>.</returns>
    internal static async Task<Database> CheckAsync(string expression, string type)
    {
        var token = CancellationToken.None;
        var database = await SourceAsync();
        foreach (var (table, source) in new[] { ("no_rows", "blank"), ("all_null", "nulls"), (Populated, "t") })
        {
            _ = await database.ExecuteSqlAsync($"CREATE TABLE {table} AS SELECT id, {expression} AS v FROM {source}", token);
            var column = await database.Current.QuerySql($"SELECT type FROM pragma_table_info('{table}') WHERE name = 'v'", token).SingleAsync();
            await Assert.That(column["type"]).IsEqualTo(type).Because(table);
        }

        return database;
    }

    /// <summary>Creates the empty, all-null and populated sources.</summary>
    /// <returns>Database with tables <c>blank</c>, <c>nulls</c> and <c>t</c>.</returns>
    internal static async Task<Database> SourceAsync()
    {
        var token = CancellationToken.None;
        var database = new Database();
        foreach (var table in new[] { "blank", "nulls", "t" })
        {
            _ = await database.ExecuteSqlAsync($"CREATE TABLE {table} ({Columns})", token);
        }

        // The aggregate name stays set because a null name is an error for every list, including a null list.
        _ = await database.ExecuteSqlAsync("INSERT INTO nulls (id, op) VALUES (1, 'sum'), (2, 'list')", token);
        _ = await database.ExecuteSqlAsync($"INSERT INTO t VALUES {Rows}", token);
        return database;
    }

    /// <summary>Reads one text column in row order.</summary>
    /// <param name="database">Database to query.</param>
    /// <param name="expression">Text expression over the source.</param>
    /// <param name="source">Table or derived query.</param>
    /// <returns>Values separated by a vertical bar.</returns>
    internal static async Task<string> TextAsync(Database database, string expression, string source)
    {
        var rows = await database.Current.QuerySql($"SELECT id, {expression} AS v FROM {source} ORDER BY id", CancellationToken.None).ToArrayAsync();
        return string.Join('|', Array.ConvertAll(rows, static row => row["v"] ?? "null"));
    }
}
