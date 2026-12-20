// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks lowered ordered pages whose final row includes all peers.</summary>
public sealed class SqlVectorizedTiesTests
{
    /// <summary>Physical operators for an ordered projection.</summary>
    private const string Ordered = "scan, sort, projection";

    /// <summary>Physical operators for a filtered ordered projection.</summary>
    private const string Filtered = "scan, filter, sort, projection";

    /// <summary>Checks mixed directions, null placement and complete multi-column peer keys.</summary>
    /// <param name="clause">Ordering and page specification.</param>
    /// <param name="operators">Expected physical operators.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ORDER BY k ASC NULLS FIRST, g DESC FETCH FIRST 1 ROW WITH TIES", Ordered)]
    [Arguments("ORDER BY k DESC NULLS LAST, g ASC OFFSET 1 ROW FETCH NEXT 2 ROWS WITH TIES", Ordered)]
    [Arguments("WHERE a > 0 ORDER BY k, g DESC OFFSET 3 ROWS FETCH NEXT 7 ROWS WITH TIES", Filtered)]
    [Arguments("ORDER BY k, b FETCH FIRST 2 ROWS WITH TIES", Ordered)]
    public async Task MultipleKeysMatchRowEngine(string clause, string operators)
    {
        const int batches = 2;
        const int extraRows = 17;
        var db = await SqlVectorizedFixture.CreateAsync((SqlVectorizedScan.Capacity * batches) + extraRows);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT a, b, k, g FROM t {clause}", operators);
    }

    /// <summary>Checks stable peers crossing scan batches, including offsets within a peer group.</summary>
    /// <param name="offset">Rows skipped before fetching.</param>
    /// <param name="fetch">Minimum rows fetched.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, 1)]
    [Arguments(1, 1)]
    [Arguments(2047, 1)]
    [Arguments(2048, 2)]
    [Arguments(4096, 1)]
    [Arguments(0, 0)]
    public async Task CrossBatchPeersRemainStable(int offset, int fetch)
    {
        const int rows = (SqlVectorizedScan.Capacity * 2) + 1;
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id BIGINT, k INTEGER, g INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"INSERT INTO t SELECT i, 1, 2 FROM range({rows}) r(i)", CancellationToken.None);
        var sql = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"SELECT id, k, g FROM t ORDER BY k, g DESC OFFSET {offset} ROWS FETCH NEXT {fetch} ROWS WITH TIES");
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, Ordered);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }

    /// <summary>Checks empty inputs, small peer groups and boundaries between distinct peers.</summary>
    /// <param name="rows">Input size.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(7)]
    public async Task SmallPagesMatchRowEngine(int rows)
    {
        var db = await SqlVectorizedFixture.CreateAsync(rows);
        foreach (var clause in new[]
        {
            "ORDER BY g, k FETCH FIRST 1 ROW WITH TIES",
            "ORDER BY g, k OFFSET 1 ROW FETCH NEXT 2 ROWS WITH TIES",
            "ORDER BY g, k OFFSET 9 ROWS FETCH NEXT 1 ROW WITH TIES",
            "ORDER BY g, k FETCH FIRST 9 ROWS WITH TIES",
        })
        {
            _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT a, b, k, g FROM t {clause}", Ordered);
        }
    }
}
