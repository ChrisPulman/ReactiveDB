// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks aggregate and window composition over tagged union members.</summary>
public sealed class TaggedAggregateTests
{
    /// <summary>The numeric payload total.</summary>
    private const long Total = 7;

    /// <summary>The smallest numeric payload.</summary>
    private const int Two = 2;

    /// <summary>The numeric tag count, including an active null payload.</summary>
    private const long NumericTags = 3;

    /// <summary>The final numeric payload.</summary>
    private const int Five = 5;

    /// <summary>Tag filters distinguish inactive members, active null payloads and a null union.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FiltersAndExtractedReductions()
    {
        var db = await CreateAsync();
        const string sql = "SELECT CAST(SUM(UNION_EXTRACT(choice,'n')) AS BIGINT) AS total, "
            + "MIN(UNION_EXTRACT(choice,'n')) AS smallest, COUNT(*) FILTER (WHERE UNION_TAG(choice) = 'n') AS tagged, "
            + "COUNT(UNION_EXTRACT(choice,'n')) FILTER (WHERE UNION_TAG(choice) = 'n') AS payloads FROM choices";
        var row = await db.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["total"]).IsEqualTo(Total);
        await Assert.That(row["smallest"]).IsEqualTo(Two);
        await Assert.That(row["tagged"]).IsEqualTo(NumericTags);
        await Assert.That(row["payloads"]).IsEqualTo((long)Two);
    }

    /// <summary>Running windows retain prior numeric values across inactive and null members.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RunningWindowUsesActivePayloads()
    {
        var db = await CreateAsync();
        const string sql = "SELECT id, CAST(SUM(UNION_EXTRACT(choice,'n')) OVER "
            + "(ORDER BY id ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS BIGINT) AS total, "
            + "MIN(UNION_EXTRACT(choice,'n')) OVER (ORDER BY id ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS smallest "
            + "FROM choices ORDER BY id";
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        long[] totals = [Two, Two, Two, Two, Total];
        object?[] minima = [Two, Two, null, null, Five];
        await Assert.That(rows.Length).IsEqualTo(totals.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["total"]).IsEqualTo(totals[index]);
            await Assert.That(rows[index]["smallest"]).IsEqualTo(minima[index]);
        }
    }

    /// <summary>Creates interleaved numeric, text, active-null and null-union rows.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE choices (id INTEGER, choice UNION(n INTEGER, text VARCHAR))", CancellationToken.None);
        const string insert = "INSERT INTO choices VALUES (1,UNION_VALUE(n := 2)),(2,UNION_VALUE(text := 'ignored')),"
            + "(3,UNION_VALUE(n := NULL)),(4,NULL),(5,UNION_VALUE(n := 5))";
        _ = await db.ExecuteSqlAsync(insert, CancellationToken.None);
        return db;
    }
}
