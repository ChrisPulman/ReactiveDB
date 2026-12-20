// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL text aggregates against the independent row executor.</summary>
public sealed class SqlVectorizedTextReductionTests
{
    /// <summary>Distinguishes binary Unicode order from UTF-16 order and null from empty text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TextAggregates()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (k INTEGER, s VARCHAR)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1, '😀'), (1, '一'), (1, ''), (2, NULL), (NULL, 'x'), (NULL, ''), (1, '😀')", CancellationToken.None);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT k, s FROM t ORDER BY s NULLS FIRST LIMIT 5", "scan, top n, projection");
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT k FROM t ORDER BY s DESC NULLS LAST LIMIT 5 OFFSET 1", "scan, top n, projection");
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT k FROM t WHERE s >= 'x' AND s <= '😀' AND s <> 'z'", "scan, filter, projection");
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT k FROM t WHERE k = 1 AND (s >= 'x' AND s <= '😀')", "scan, filter, projection");
        const string terms = "COUNT(s) AS c, MIN(s) AS lo, MAX(s) AS hi";
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT {terms} FROM t", SqlVectorizedFixture.Aggregate);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT k, {terms}, COUNT(DISTINCT s) AS n FROM t GROUP BY k", SqlVectorizedFixture.Grouped);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT k, {terms} FROM t WHERE s IS NULL GROUP BY k", SqlVectorizedFixture.FilteredGrouped);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT {terms} FROM t WHERE s >= '一'", SqlVectorizedFixture.FilteredAggregate);
    }
}
