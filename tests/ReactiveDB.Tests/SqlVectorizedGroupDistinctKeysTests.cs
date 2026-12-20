// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks distinct aggregates over filtered composite grouping keys.</summary>
public sealed class SqlVectorizedGroupDistinctKeysTests
{
    /// <summary>Null keys and values, duplicate values, and empty text remain distinct where appropriate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilteredCompositeGroupsCountDistinctValues()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (label VARCHAR, k INTEGER, s VARCHAR, a INTEGER, selected INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (NULL, NULL, NULL, NULL, 1), (NULL, NULL, '', 0, 1), (NULL, NULL, '', 0, 1), "
            + "(NULL, NULL, 'x', 1, 1), ('', NULL, NULL, NULL, 1), ('', NULL, NULL, NULL, 1), "
            + "('', 0, 'x', NULL, 1), ('', 0, 'X', 2, 1), ('', 0, 'ignored', 9, 0)",
            CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT COUNT(DISTINCT s) AS texts, COUNT(DISTINCT a) AS ints, COUNT(*) AS rows FROM t WHERE selected = 1 GROUP BY label, k",
            SqlVectorizedFixture.FilteredGrouped);
        const int expectedGroups = 3;
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(expectedGroups);
        await Assert.That(result.Contains("texts=Int64:2;ints=Int64:2;rows=Int64:4;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("texts=Int64:0;ints=Int64:0;rows=Int64:2;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("texts=Int64:2;ints=Int64:1;rows=Int64:2;", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Selected rows across batches accumulate distinct values within the correct composite group.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SparseSelectionAcrossBatches()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (label TEXT, k BIGINT, s TEXT, a INTEGER, n INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 2 = 0 THEN NULL ELSE 'x' END, CASE WHEN i % 2 = 0 THEN NULL ELSE 1 END, "
            + "CASE WHEN i % 3 = 0 THEN NULL WHEN i % 3 = 1 THEN 'a' ELSE 'b' END, "
            + "CASE WHEN i % 3 = 0 THEN NULL ELSE i % 3 END, CASE WHEN i % 997 = 0 THEN 1 ELSE 0 END FROM range(8000) r(i)",
            CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT COUNT(DISTINCT s) AS texts, COUNT(DISTINCT a) AS ints, COUNT(*) AS rows FROM t WHERE n = 1 GROUP BY label, k",
            SqlVectorizedFixture.FilteredGrouped);
        const int expectedGroups = 2;
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(expectedGroups);
        await Assert.That(result.Contains("texts=Int64:2;ints=Int64:2;rows=Int64:5;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("texts=Int64:2;ints=Int64:2;rows=Int64:4;", StringComparison.Ordinal)).IsTrue();
    }
}
