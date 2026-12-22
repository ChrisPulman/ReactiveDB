// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks JSON window aggregate declarations and values through CTAS.</summary>
public sealed class JsonWindowDeclarationTests
{
    /// <summary>Expected populated row count.</summary>
    private const int RowCount = 2;

    /// <summary>Populated and empty frames retain JSON declarations and their expected values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WindowAggregatesPersistJsonDeclarations()
    {
        var database = new Database();
        await database.ExecuteSqlAsync(
            "CREATE TABLE results AS SELECT id, "
            + "json_group_array(v) OVER populated AS a, json_group_object(k, v) OVER populated AS o, "
            + "json_group_structure(j) OVER populated AS s, "
            + "json_group_array(v) OVER empty_frame AS empty_a, json_group_object(k, v) OVER empty_frame AS empty_o, "
            + "json_group_structure(j) OVER empty_frame AS empty_s "
            + "FROM (VALUES (1, 'a', 1, '{\"x\":1}'), (2, 'b', 2, '{\"x\":2}')) t(id,k,v,j) "
            + "WINDOW populated AS (ORDER BY id ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW), "
            + "empty_frame AS (ORDER BY id ROWS BETWEEN CURRENT ROW AND CURRENT ROW EXCLUDE CURRENT ROW)",
            CancellationToken.None);

        var schema = await database.Current.QuerySql(
            "SELECT string_agg(type, ', ' ORDER BY cid) AS types FROM pragma_table_info('results') WHERE name <> 'id'",
            CancellationToken.None).SingleAsync();
        await Assert.That(schema["types"]).IsEqualTo("JSON, JSON, JSON, JSON, JSON, JSON");

        var rows = await database.Current.QuerySql("SELECT * FROM results ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["a"]).IsEqualTo("[1]");
        await Assert.That(rows[1]["a"]).IsEqualTo("[1,2]");
        await Assert.That(rows[0]["o"]).IsEqualTo("{\"a\":1}");
        await Assert.That(rows[1]["o"]).IsEqualTo("{\"a\":1,\"b\":2}");
        await Assert.That(rows[0]["s"]).IsEqualTo("{\"x\":\"UBIGINT\"}");
        await Assert.That(rows[1]["s"]).IsEqualTo("{\"x\":\"UBIGINT\"}");
        foreach (var row in rows)
        {
            await Assert.That(row["empty_a"]).IsNull();
            await Assert.That(row["empty_o"]).IsNull();
            await Assert.That(row["empty_s"]).IsNull();
        }
    }

    /// <summary>Empty input still produces JSON declarations for window aggregates.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyInputPersistsJsonDeclarations()
    {
        var database = new Database();
        await database.ExecuteSqlAsync(
            "CREATE TABLE results AS SELECT json_group_array(v) OVER () AS a, "
            + "json_group_object(k, v) OVER () AS o, json_group_structure(j) OVER () AS s "
            + "FROM (VALUES ('a', 1, '{\"x\":1}')) t(k,v,j) WHERE FALSE",
            CancellationToken.None);
        var schema = await database.Current.QuerySql(
            "SELECT string_agg(type, ', ' ORDER BY cid) AS types FROM pragma_table_info('results')",
            CancellationToken.None).SingleAsync();
        await Assert.That(schema["types"]).IsEqualTo("JSON, JSON, JSON");
        var rows = await database.Current.QuerySql("SELECT * FROM results", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
    }
}
