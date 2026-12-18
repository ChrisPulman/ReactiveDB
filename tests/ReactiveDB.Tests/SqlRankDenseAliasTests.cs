// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests the dense rank alias across partitions and frames.</summary>
public sealed class SqlRankDenseAliasTests
{
    /// <summary>Checks peers, null keys, independent partitions and frame independence.</summary>
    /// <param name="ordering">Null ordering.</param>
    /// <param name="frame">Window frame.</param>
    /// <param name="expected">Expected ranks in identifier order.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("NULLS FIRST", "ROWS BETWEEN CURRENT ROW AND CURRENT ROW", new long[] { 2, 2, 3, 1, 1, 2 })]
    [Arguments("NULLS LAST", "ROWS BETWEEN 1 PRECEDING AND CURRENT ROW", new long[] { 1, 1, 2, 3, 2, 1 })]
    public async Task RanksPeersWithinPartitions(string ordering, string frame, long[] expected)
    {
        var window = $"PARTITION BY g ORDER BY score DESC {ordering} {frame}";
        var sql = $"SELECT id, rank_dense() OVER ({window}) AS actual, DENSE_RANK() OVER ({window}) AS reference"
            + " FROM (VALUES (1, 'a', 5), (2, 'a', 5), (3, 'a', 2), (4, 'a', NULL), (5, 'b', NULL), (6, 'b', 1)) t(id, g, score) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["actual"]).IsEqualTo(expected[index]);
            await Assert.That(rows[index]["actual"]).IsEqualTo(rows[index]["reference"]);
        }
    }

    /// <summary>Without ordering every row is a peer.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EmptyWindowHasOnePeerGroup()
    {
        const int rowCount = 3;
        var rows = await new Database().Current.QuerySql("SELECT RANK_DENSE() OVER () AS rank_value FROM range(3)", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        foreach (var row in rows)
        {
            await Assert.That(row["rank_value"]).IsEqualTo(1L);
        }
    }

    /// <summary>Rejects arguments and null treatment for a zero-argument ranking function.</summary>
    /// <param name="arguments">Invalid arguments.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("1")]
    [Arguments("NULL")]
    [Arguments("1, 2")]
    [Arguments("1 IGNORE NULLS")]
    public async Task RejectsArguments(string arguments)
    {
        var sql = $"SELECT RANK_DENSE({arguments}) OVER () AS rank_value FROM range(1)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
