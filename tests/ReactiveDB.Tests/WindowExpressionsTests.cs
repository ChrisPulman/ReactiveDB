// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks scalar projections whose inputs include window results.</summary>
public sealed class WindowExpressionsTests
{
    /// <summary>Checks indexing a moving list, ordinary columns and aliases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MovingList()
    {
        const string sql = "SELECT i, (list(v) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW))[1] AS f, "
            + "row_number() OVER (ORDER BY i) AS rn FROM (VALUES (1,10),(2,20),(3,30)) t(i,v) ORDER BY i";
        const int ten = 10;
        const int twenty = 20;
        const int two = 2;
        const int three = 3;
        await GroupingAssertions.CheckAsync(sql, [[1, ten, 1L], [two, ten, (long)two], [three, twenty, (long)three]]);
    }

    /// <summary>Combines named and inline orderings with source values before qualification.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ComposedRanks()
    {
        const string sql = "SELECT i, i + row_number() OVER w + rank() OVER (ORDER BY i DESC) AS score "
            + "FROM range(4) t(i) WINDOW w AS (ORDER BY i) QUALIFY score > 6 ORDER BY score DESC";
        const long three = 3;
        const long two = 2;
        const long eight = 8;
        const long seven = 7;
        await GroupingAssertions.CheckAsync(sql, [[three, eight], [two, seven]]);
    }

    /// <summary>Checks filtered calls inside scalar functions and literal protection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Filtered()
    {
        const string sql = "SELECT coalesce(sum(i) FILTER (WHERE i > 0) OVER (ORDER BY i), 0) AS total, "
            + "'rank() OVER (ORDER BY i)' AS label FROM range(2) t(i) ORDER BY i";
        const string label = "rank() OVER (ORDER BY i)";
        await GroupingAssertions.CheckAsync(sql, [[Int128.Zero, label], [1M, label]]);
    }

    /// <summary>Scalar expressions consume windows over a completed global aggregate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ComposedGroupRank()
    {
        const string sql = "SELECT count(*), row_number() OVER () + 1 FROM range(3)";
        await Assert.That(await SqlCriterionRows.ReadAsync(new Database().Current, sql)).IsEqualTo("3|2");
    }

    /// <summary>Rejects malformed input and missing windows.</summary>
    /// <param name="sql">Invalid statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT (rank() OVER (ORDER BY i) + 1 FROM range(3) t(i)")]
    [Arguments("SELECT 1 + row_number() OVER missing FROM range(3)")]
    public async Task Invalid(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
