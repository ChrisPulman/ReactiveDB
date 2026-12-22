// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks vectorized Boolean ordering and its null and peer policies.</summary>
public sealed class BooleanSortTests
{
    /// <summary>Full sort plan.</summary>
    private const string SortPlan = "scan, sort, projection";

    /// <summary>Bounded ordered page plan.</summary>
    private const string TopPlan = "scan, top n, projection";

    /// <summary>Checks both directions and null placements for full and bounded sorting.</summary>
    /// <param name="direction">Ordering direction.</param>
    /// <param name="nulls">Null placement.</param>
    /// <param name="expected">Expected stable row order.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("ASC", "FIRST", "0,3,6,2,5,7,1,4")]
    [Arguments("ASC", "LAST", "2,5,7,1,4,0,3,6")]
    [Arguments("DESC", "FIRST", "0,3,6,1,4,2,5,7")]
    [Arguments("DESC", "LAST", "1,4,2,5,7,0,3,6")]
    public async Task BooleanPrimaryOrder(string direction, string nulls, string expected)
    {
        const int pageStart = 2;
        const int pageLength = 7;
        var db = await CreateAsync();
        var query = $"SELECT id, flag FROM t ORDER BY flag {direction} NULLS {nulls}";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, query, SortPlan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        var rows = await db.Current.QuerySql(query, CancellationToken.None).ToArrayAsync();
        await Assert.That(Ids(rows)).IsEqualTo(expected);

        var page = $"{query} LIMIT 3 OFFSET 1";
        result = await SqlVectorizedFixture.AssertEquivalentAsync(db, page, TopPlan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        rows = await db.Current.QuerySql(page, CancellationToken.None).ToArrayAsync();
        await Assert.That(Ids(rows)).IsEqualTo(expected[pageStart..pageLength]);
    }

    /// <summary>Compares Boolean secondary keys with mixed directions and explicit null placement.</summary>
    /// <param name="page">Optional page clause.</param>
    /// <param name="plan">Expected vector plan.</param>
    /// <param name="expected">Expected row identities.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("", SortPlan, "1,2,5,7,3,6,4,0")]
    [Arguments(" LIMIT 5 OFFSET 1", TopPlan, "2,5,7,3,6")]
    public async Task BooleanSecondaryOrder(string page, string plan, string expected)
    {
        var db = await CreateAsync();
        var sql = $"SELECT id, flag, k FROM t ORDER BY k ASC, flag DESC NULLS LAST, id ASC{page}";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(Ids(rows)).IsEqualTo(expected);
    }

    /// <summary>Includes all Boolean peers at a WITH TIES boundary.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BooleanPeersWithTies()
    {
        var db = await CreateAsync();
        const string sql = "SELECT id, flag FROM t ORDER BY flag ASC NULLS FIRST FETCH FIRST 1 ROW WITH TIES";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SortPlan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(Ids(rows)).IsEqualTo("0,3,6");
    }

    /// <summary>Checks full sorting and bounded pages across a scan batch boundary.</summary>
    /// <param name="page">Optional page clause.</param>
    /// <param name="plan">Expected vector plan.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("", SortPlan)]
    [Arguments(" LIMIT 17 OFFSET 3", TopPlan)]
    public async Task BooleanSortCrossesBatches(string page, string plan)
    {
        const int count = SqlVectorizedScan.Capacity + 1;
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id BIGINT, flag BOOLEAN, k INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"INSERT INTO t SELECT i, CASE WHEN i % 3 = 0 THEN NULL WHEN i % 3 = 1 THEN FALSE ELSE TRUE END, i % 4 FROM range({count}) r(i)", CancellationToken.None);
        var sql = $"SELECT id, flag, k FROM t ORDER BY flag DESC NULLS LAST, k ASC, id DESC{page}";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN ANALYZE {sql}", "vectorized_batches")).IsEqualTo("2");
    }

    /// <summary>Creates rows with Boolean peers and nulls in each integer group.</summary>
    /// <returns>Database containing the fixture.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, flag BOOLEAN, k INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (0,NULL,2), (1,TRUE,1), (2,FALSE,1), (3,NULL,1), (4,TRUE,2), (5,FALSE,1), (6,NULL,1), (7,FALSE,1)", CancellationToken.None);
        return db;
    }

    /// <summary>Formats integer row identities in their returned order.</summary>
    /// <param name="rows">Query results.</param>
    /// <returns>Comma-separated identities.</returns>
    private static string Ids(IReadOnlyDictionary<string, object?>[] rows)
    {
        var ids = new int[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            ids[index] = (int)rows[index]["id"]!;
        }

        return string.Join(',', ids);
    }
}
