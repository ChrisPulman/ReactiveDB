// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordering of narrow signed and unsigned integer columns.</summary>
public sealed class SqlVectorizedSmallOrderTests
{
    /// <summary>Full sorts and bounded pages preserve extremes, ties and explicit null placement.</summary>
    /// <param name="type">SQL column type.</param>
    /// <param name="low">Lowest value in the type.</param>
    /// <param name="high">Highest value in the type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TINYINT", "-128", "127")]
    [Arguments("SMALLINT", "-32768", "32767")]
    [Arguments("UTINYINT", "0", "255")]
    [Arguments("USMALLINT", "0", "65535")]
    [Arguments("UINTEGER", "0", "4294967295")]
    public async Task ExtremesAndNullsMatchOrderedPages(string type, string low, string high)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"CREATE TABLE t (id INTEGER, k {type})", default);
        _ = await db.ExecuteSqlAsync($"INSERT INTO t VALUES (0, NULL), (1, {high}), (2, {low}), (3, 1), (4, NULL), (5, {high}), (6, {low})", default);

        const int PageStart = 4;
        const int PageEnd = 9;
        foreach (var (direction, nulls, expected) in new[]
        {
            ("ASC", "FIRST", "0,4,2,6,3,1,5"),
            ("ASC", "LAST", "2,6,3,1,5,0,4"),
            ("DESC", "FIRST", "0,4,1,5,3,2,6"),
            ("DESC", "LAST", "1,5,3,2,6,0,4"),
        })
        {
            var query = $"SELECT id, k FROM t ORDER BY k {direction} NULLS {nulls}";
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, query, "scan, sort, projection");
            await Assert.That(result.StartsWith('!')).IsFalse();
            var rows = await db.Current.QuerySql(query, default).ToArrayAsync();
            await Assert.That(Ids(rows)).IsEqualTo(expected);

            var page = $"{query} LIMIT 3 OFFSET 2";
            result = await SqlVectorizedFixture.AssertEquivalentAsync(db, page, "scan, top n, projection");
            await Assert.That(result.StartsWith('!')).IsFalse();
            rows = await db.Current.QuerySql(page, default).ToArrayAsync();
            await Assert.That(Ids(rows)).IsEqualTo(expected[PageStart..PageEnd]);
        }
    }

    /// <summary>Both ordering operators scan and select batches across a boundary.</summary>
    /// <param name="type">SQL column type.</param>
    /// <param name="low">Lowest value in the type.</param>
    /// <param name="high">Highest value in the type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TINYINT", "-128", "127")]
    [Arguments("SMALLINT", "-32768", "32767")]
    [Arguments("UTINYINT", "0", "255")]
    [Arguments("USMALLINT", "0", "65535")]
    [Arguments("UINTEGER", "0", "4294967295")]
    public async Task SortAndTopNScanMultipleBatches(string type, string low, string high)
    {
        const int records = SqlVectorizedScan.Capacity + 1;
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"CREATE TABLE t (id INTEGER, k {type})", default);
        var insert = string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"INSERT INTO t SELECT i, CASE WHEN i % 5 = 0 THEN NULL WHEN i % 5 = 1 THEN {low} WHEN i % 5 = 2 THEN {high} ELSE 1 END FROM range({records}) r(i)");
        _ = await db.ExecuteSqlAsync(insert, default);

        foreach (var (page, plan) in new[] { (string.Empty, "scan, sort, projection"), (" LIMIT 17 OFFSET 3", "scan, top n, projection") })
        {
            var query = $"SELECT id, k FROM t ORDER BY k DESC NULLS FIRST{page}";
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, query, plan);
            await Assert.That(result.StartsWith('!')).IsFalse();
            await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN ANALYZE {query}", "vectorized_batches")).IsEqualTo("2");
        }
    }

    /// <summary>Formats row identities in query order.</summary>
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
