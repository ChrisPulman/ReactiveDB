// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises SQL ranking functions over partitioned inputs.</summary>
public sealed class SqlWindowRankTests
{
    /// <summary>Column containing the window result.</summary>
    private const string RankColumn = "position";

    /// <summary>Column containing the source identifier.</summary>
    private const string IdColumn = "id";

    /// <summary>Expected row numbers after filtering.</summary>
    private static readonly long[] FilteredPositions = [1L, 2L, 1L, 2L];

    /// <summary>Expected identifiers in the requested page.</summary>
    private static readonly long[] PageIds = [3L, 2L];

    /// <summary>Expected row numbers in the requested page.</summary>
    private static readonly long[] PagePositions = [4L, 3L];

    /// <summary>Expected null partition ranks.</summary>
    private static readonly long[] NullRanks = [1L, 3L, 1L, 1L];

    /// <summary>Expected sequential row numbers.</summary>
    private static readonly long[] Sequential = [1L, 2L, 3L];

    /// <summary>Expected equal peer ranks.</summary>
    private static readonly long[] EqualRanks = [1L, 1L, 1L];

    /// <summary>Checks gaps in ranks, dense ranks, null keys, and independent partitions.</summary>
    /// <param name="function">SQL ranking function.</param>
    /// <param name="expected">Expected results in identifier order.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("RANK", new long[] { 1, 1, 3, 4, 2, 1 })]
    [Arguments("DENSE_RANK", new long[] { 1, 1, 2, 3, 2, 1 })]
    public async Task PartitionedRanksRespectPeers(string function, long[] expected)
    {
        var sql = $"SELECT id, {function}() OVER (PARTITION BY g ORDER BY score DESC NULLS LAST) AS position"
            + " FROM (VALUES (1, 'a', 5), (2, 'a', 5), (3, 'a', 2), (4, 'a', NULL), (5, 'b', NULL), (6, 'b', 1)) t(id, g, score)"
            + " ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await CheckValuesAsync(rows, RankColumn, expected);
    }

    /// <summary>Assigns row numbers after filtering, independently within each partition.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RowNumberUsesFilteredRows()
    {
        const string sql = "SELECT id, ROW_NUMBER() OVER (PARTITION BY g ORDER BY score DESC, id ASC) AS position"
            + " FROM (VALUES (1, 'a', 5), (2, 'a', 5), (3, 'a', 2), (4, 'b', 7), (5, 'b', 6)) t(id, g, score)"
            + " WHERE id <> 2 ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await CheckValuesAsync(rows, RankColumn, FilteredPositions);
    }

    /// <summary>Applies final ordering and pagination after window evaluation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FinalPageKeepsOriginalWindowPositions()
    {
        const string sql = "SELECT i, ROW_NUMBER() OVER (ORDER BY i ASC) AS position FROM range(5) t(i) ORDER BY i DESC LIMIT 2 OFFSET 1";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await CheckValuesAsync(rows, "i", PageIds);
        await CheckValuesAsync(rows, RankColumn, PagePositions);
    }

    /// <summary>Treats null partition keys as equal and honors nulls-first ordering.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NullPartitionsAndNullsFirst()
    {
        const string sql = "SELECT id, RANK() OVER (PARTITION BY g ORDER BY score NULLS FIRST) AS position"
            + " FROM (VALUES (1, NULL, NULL), (2, NULL, 1), (3, NULL, NULL), (4, 'x', 1)) t(id, g, score) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await CheckValuesAsync(rows, RankColumn, NullRanks);
    }

    /// <summary>Without ordering all rows are peers, and row numbers remain distinct.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EmptyWindowHasOnePeerGroup()
    {
        const string sql = "SELECT i, ROW_NUMBER() OVER () AS position, RANK() OVER () AS rank_value, DENSE_RANK() OVER () AS dense_value"
            + " FROM range(3) t(i) ORDER BY position";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await CheckValuesAsync(rows, RankColumn, Sequential);
        await CheckValuesAsync(rows, "rank_value", EqualRanks);
        await CheckValuesAsync(rows, "dense_value", EqualRanks);
    }

    /// <summary>Breaks ties using all ordering keys.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MultipleOrderKeysDefinePeers()
    {
        const string sql = "SELECT id, DENSE_RANK() OVER (ORDER BY score DESC, id ASC) AS position"
            + " FROM (VALUES (1, 5), (2, 5), (3, 2)) t(id, score) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await CheckValuesAsync(rows, RankColumn, Sequential);
        await Assert.That(rows[0][IdColumn]).IsEqualTo(1);
    }

    /// <summary>Checks a result column in output order.</summary>
    /// <param name="rows">Query results.</param>
    /// <param name="column">Selected column name.</param>
    /// <param name="expected">Expected values.</param>
    /// <returns>The test task.</returns>
    private static async Task CheckValuesAsync(IReadOnlyDictionary<string, object?>[] rows, string column, long[] expected)
    {
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index][column]).IsEqualTo(expected[index]);
        }
    }
}
