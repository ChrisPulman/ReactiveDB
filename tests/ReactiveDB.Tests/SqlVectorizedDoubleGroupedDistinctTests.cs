// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks grouped distinct DOUBLE counts across vectorized execution paths.</summary>
public sealed class SqlVectorizedDoubleGroupedDistinctTests
{
    /// <summary>Separates null and zero keys and ignores null values in each group.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullableAndCompositeKeys()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (k INTEGER, label VARCHAR, g DOUBLE, d DOUBLE, selected INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (NULL, NULL, NULL, NULL, 1), (NULL, NULL, NULL, 1, 1), (NULL, NULL, NULL, 1, 1), "
            + "(0, '', 0, 2, 1), (0, '', 0, 3, 1), (0, '', 0, 3, 1), "
            + "(0, 'x', 1, NULL, 1), (0, 'x', 1, NULL, 1), (1, 'x', 1, 2, 1), (1, 'x', 1, 4, 1), "
            + "(NULL, NULL, NULL, 99, 0)", CancellationToken.None);

        var integers = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT k, COUNT(DISTINCT d) AS c FROM t WHERE selected = 1 GROUP BY k", SqlVectorizedFixture.FilteredGrouped);
        string[] integerGroups = ["k=:;c=Int64:1;", "k=Int32:0;c=Int64:2;", "k=Int32:1;c=Int64:2;"];
        await Assert.That(integers.Split('\n', StringSplitOptions.RemoveEmptyEntries)).IsEquivalentTo(integerGroups);

        var tuples = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT k, label, COUNT(DISTINCT d) AS c FROM t WHERE selected = 1 GROUP BY k, label", SqlVectorizedFixture.FilteredGrouped);
        string[] tupleGroups =
        [
            "k=:;label=:;c=Int64:1;", "k=Int32:0;label=String:;c=Int64:2;",
            "k=Int32:0;label=String:x;c=Int64:0;", "k=Int32:1;label=String:x;c=Int64:2;",
        ];
        await Assert.That(tuples.Split('\n', StringSplitOptions.RemoveEmptyEntries)).IsEquivalentTo(tupleGroups);

        var doubles = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT g, COUNT(DISTINCT d) AS c FROM t WHERE selected = 1 GROUP BY g", SqlVectorizedFixture.FilteredGrouped);
        string[] doubleGroups = ["g=:;c=Int64:1;", "g=Double:0;c=Int64:2;", "g=Double:1;c=Int64:2;"];
        await Assert.That(doubles.Split('\n', StringSplitOptions.RemoveEmptyEntries)).IsEquivalentTo(doubleGroups);
    }

    /// <summary>Accumulates duplicate and null values for selected groups spanning several batches.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SparseSelectionAcrossBatches()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (k INTEGER, label VARCHAR, g DOUBLE, d DOUBLE, selected INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 2 = 0 THEN NULL ELSE 0 END AS k, CASE WHEN i % 2 = 0 THEN NULL ELSE 'x' END AS label, "
            + "CASE WHEN i % 2 = 0 THEN NULL ELSE 0 END AS g, CASE WHEN i % 3 = 0 THEN NULL ELSE i % 3 END AS d, "
            + "CASE WHEN i % 997 = 0 THEN 1 ELSE 0 END AS selected FROM range(8000) r(i)", CancellationToken.None);

        string[] queries =
        [
            "SELECT COUNT(DISTINCT d) AS c, COUNT(*) AS n FROM t WHERE selected = 1 GROUP BY k",
            "SELECT COUNT(DISTINCT d) AS c, COUNT(*) AS n FROM t WHERE selected = 1 GROUP BY k, label",
            "SELECT COUNT(DISTINCT d) AS c, COUNT(*) AS n FROM t WHERE selected = 1 GROUP BY g",
        ];
        string[] expected = ["c=Int64:2;n=Int64:5;", "c=Int64:2;n=Int64:4;"];
        foreach (var query in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, query, SqlVectorizedFixture.FilteredGrouped);
            await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries)).IsEquivalentTo(expected);
        }
    }
}
