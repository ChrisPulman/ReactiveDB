// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks computed DOUBLE sort aliases with peer-aware pagination.</summary>
public sealed class SqlComputedDoubleTiesTests
{
    /// <summary>Expected lowered ordered projection plan.</summary>
    private const string SortPlan = "scan, sort, computed projection";

    /// <summary>Projection of a computed DOUBLE sort key.</summary>
    private const string Projection = "SELECT id, d * 2e0 AS score FROM t ";

    /// <summary>Checks null peers, non-null peers, descending order and offsets.</summary>
    /// <param name="clause">Ordering and pagination.</param>
    /// <param name="expected">Expected stable output.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("ORDER BY score NULLS FIRST FETCH FIRST 1 ROW WITH TIES", "id=Int32:1;score=:;\nid=Int32:4;score=:;\n")]
    [Arguments("ORDER BY score NULLS LAST FETCH FIRST 1 ROW WITH TIES", "id=Int32:3;score=Double:2;\nid=Int32:5;score=Double:2;\n")]
    [Arguments("ORDER BY score DESC NULLS LAST OFFSET 1 ROW FETCH NEXT 1 ROW WITH TIES", "id=Int32:2;score=Double:4;\nid=Int32:6;score=Double:4;\n")]
    [Arguments("ORDER BY score DESC NULLS FIRST OFFSET 1 ROW FETCH NEXT 1 ROW WITH TIES", "id=Int32:4;score=:;\n")]
    public async Task NullAndValuePeers(string clause, string expected)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, d DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1,NULL), (2,2e0), (3,1e0), (4,NULL), (5,1e0), (6,2e0), (7,3e0)", CancellationToken.None);
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(db, Projection + clause, SortPlan);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Retains stable peer order across multiple scan batches when the offset falls within a tie.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CrossBatchPeers()
    {
        const int batches = 2;
        const int count = (SqlVectorizedScan.Capacity * batches) + 1;
        const int offset = SqlVectorizedScan.Capacity - 1;
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id BIGINT, d DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"INSERT INTO t SELECT i, 1e0 FROM range({count}) r(i)", CancellationToken.None);
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"{Projection}ORDER BY score OFFSET 2047 ROWS FETCH NEXT 1 ROW WITH TIES",
            SortPlan);
        await Assert.That(actual.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(count - offset);
        await Assert.That(actual.StartsWith("id=Int64:2047;score=Double:2;\n", StringComparison.Ordinal)).IsTrue();
        await Assert.That(actual.EndsWith("id=Int64:4096;score=Double:2;\n", StringComparison.Ordinal)).IsTrue();
    }
}
