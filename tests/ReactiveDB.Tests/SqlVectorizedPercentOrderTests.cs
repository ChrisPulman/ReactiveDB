// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks percentage pages over completed ordered inputs.</summary>
public sealed class SqlVectorizedPercentOrderTests
{
    /// <summary>Plan label for an ordered scan.</summary>
    private const string Ordered = "scan, sort, projection";

    /// <summary>Plan label for a filtered ordered scan.</summary>
    private const string FilteredOrdered = "scan, filter, sort, projection";

    /// <summary>Checks cardinality, truncation, sorting and offsets against the row engine.</summary>
    /// <param name="clause">Filter, ordering and percentage page.</param>
    /// <param name="operators">Expected physical operators.</param>
    /// <param name="expected">Expected rendered rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ORDER BY id DESC LIMIT 50%", Ordered, "id=Int32:9;\nid=Int32:8;\nid=Int32:7;\nid=Int32:6;\nid=Int32:5;\n")]
    [Arguments("WHERE id >= 5 ORDER BY id DESC LIMIT 50% OFFSET 1", FilteredOrdered, "id=Int32:8;\nid=Int32:7;\n")]
    [Arguments("WHERE id >= 5 ORDER BY id LIMIT 59.5% OFFSET 2", FilteredOrdered, "id=Int32:7;\nid=Int32:8;\n")]
    [Arguments("ORDER BY id LIMIT 100% OFFSET 8", Ordered, "id=Int32:8;\nid=Int32:9;\n")]
    [Arguments("ORDER BY id LIMIT 0%", "scan, top n, projection", "")]
    [Arguments("WHERE id > 9 ORDER BY id LIMIT 100%", FilteredOrdered, "")]
    [Arguments("ORDER BY id LIMIT 50% OFFSET 20", Ordered, "")]
    [Arguments("LIMIT 50%", SqlVectorizedFixture.None, "id=Int32:0;\nid=Int32:1;\nid=Int32:2;\nid=Int32:3;\nid=Int32:4;\n")]
    public async Task OrderedPercentagePages(string clause, string operators, string expected)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (0), (1), (2), (3), (4), (5), (6), (7), (8), (9)", CancellationToken.None);
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT id FROM t {clause}", operators);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Checks that percentage cardinality includes rows beyond the first vector batch.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PercentageUsesAllBatches()
    {
        const int rows = SqlVectorizedScan.Capacity + 1;
        const int expectedRows = rows / 2;
        var db = await SqlVectorizedFixture.CreateAsync(rows);
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT a FROM t ORDER BY a LIMIT 50%", Ordered);
        await Assert.That(actual.AsSpan().Count('\n')).IsEqualTo(expectedRows);
    }
}
