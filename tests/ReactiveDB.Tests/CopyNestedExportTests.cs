// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks JSON database export preserves nested SQL values and declarations.</summary>
public sealed class CopyNestedExportTests
{
    /// <summary>The expected populated row count.</summary>
    private const int RowCount = 3;

    /// <summary>The nested map payload value.</summary>
    private const int Seven = 7;

    /// <summary>Round trips nested lists, structure fields and map list values, including empty and null containers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task JsonDatabaseRoundTrip()
    {
        using var root = new TransferRoot();
        var db = root.Database;
        var token = CancellationToken.None;
        const string schema = "CREATE TABLE nested_data (id INTEGER, xs BIGINT[][], "
            + "info STRUCT(label VARCHAR, nums INTEGER[]), lookup MAP(VARCHAR, INTEGER[]))";
        _ = await db.ExecuteSqlAsync(schema, token);
        const string insert = "INSERT INTO nested_data VALUES "
            + "(1,[[1,NULL],[2]],{'label':'hello','nums':[3,NULL]},MAP(['a','b'],[[7,NULL],[]])),"
            + "(2,[],{'label':NULL,'nums':[]},MAP([],[])),(3,NULL,NULL,NULL)";
        _ = await db.ExecuteSqlAsync(insert, token);
        var before = await db.Current.QuerySql("DESCRIBE nested_data", token).ToArrayAsync();
        _ = await db.ExecuteSqlAsync("EXPORT DATABASE 'nested_export' (FORMAT JSON)", token);
        var restored = root.Create();
        _ = await restored.ExecuteSqlAsync("IMPORT DATABASE 'nested_export'", token);
        var after = await restored.Current.QuerySql("DESCRIBE nested_data", token).ToArrayAsync();
        await Assert.That(after.Length).IsEqualTo(before.Length);
        for (var index = 0; index < before.Length; index++)
        {
            await Assert.That(after[index]["column_name"]).IsEqualTo(before[index]["column_name"]);
            await Assert.That(after[index]["column_type"]).IsEqualTo(before[index]["column_type"]);
        }

        const string query = "SELECT id, xs[1][1] AS first, xs[1][2] AS missing, info.label AS label, "
            + "info.nums[1] AS number, map_extract_value(lookup,'a')[1] AS mapped, "
            + "length(xs) AS lists, cardinality(lookup) AS maps FROM nested_data ORDER BY id";
        var rows = await restored.Current.QuerySql(query, token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["first"]).IsEqualTo(1L);
        await Assert.That(rows[0]["missing"]).IsNull();
        await Assert.That(rows[0]["label"]).IsEqualTo("hello");
        await Assert.That(rows[0]["number"]).IsEqualTo(RowCount);
        await Assert.That(rows[0]["mapped"]).IsEqualTo(Seven);
        await Assert.That(rows[1]["lists"]).IsEqualTo(0L);
        await Assert.That(rows[1]["maps"]).IsEqualTo(0L);
        await Assert.That(rows[2]["lists"]).IsNull();
        await Assert.That(rows[2]["maps"]).IsNull();
        var originalRows = await db.Current.QuerySql(query, token).ToArrayAsync();
        for (var index = 0; index < rows.Length; index++)
        {
            foreach (var field in originalRows[index])
            {
                await Assert.That(rows[index][field.Key]).IsEqualTo(field.Value);
            }
        }
    }
}
