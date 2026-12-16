// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks enclosing references in window queries.</summary>
public sealed class WindowOuterTests
{
    /// <summary>Captures outer values in aggregate, partition and order expressions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AggregateAndKeys()
    {
        const string sql = "SELECT (SELECT SUM(i+j) OVER (PARTITION BY i ORDER BY i+j) FROM range(1) b(j)) AS v FROM range(2) a(i)";
        await GroupingAssertions.CheckAsync(sql, [[0M], [1M]]);
    }

    /// <summary>Changes ordering and partition membership between successive outer rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MultipleRows()
    {
        const long last = 3;
        const long all = 4;
        const long half = 2;
        const string sql = "SELECT (SELECT first_value(j) OVER (ORDER BY j * (1 - 2 * i)) FROM range(4) b(j) LIMIT 1) AS endpoint, "
            + "(SELECT count(*) OVER (PARTITION BY j % (i + 1)) FROM range(4) b(j) LIMIT 1) AS size FROM range(2) a(i)";
        await GroupingAssertions.CheckAsync(sql, [[0L, all], [last, half]]);
    }

    /// <summary>Captures projection, value function and offset fallback expressions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScalarAndFallback()
    {
        const string sql = "SELECT (SELECT FIRST_VALUE(j+i) OVER (ORDER BY j) FROM range(1) b(j)) AS v, "
            + "(SELECT LAG(j,1,i) OVER (ORDER BY j) FROM range(1) b(j)) AS fallback FROM range(2) a(i)";
        await GroupingAssertions.CheckAsync(sql, [[0L, 0L], [1L, 1L]]);
    }

    /// <summary>Captures IGNORE NULLS value and fallback bindings.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IgnoreNulls()
    {
        const string sql = "SELECT (SELECT LAG(j+i,1,i IGNORE NULLS) OVER (ORDER BY j) FROM range(1) b(j)) AS v FROM range(2) a(i)";
        await GroupingAssertions.CheckAsync(sql, [[0L], [1L]]);
    }

    /// <summary>Captures references in aggregate filters and local ordering.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FiltersAndLocalOrdering()
    {
        const string sql = "SELECT (SELECT SUM(j+i ORDER BY i+j) FILTER (WHERE i >= 0) OVER () FROM range(1) b(j)) AS v FROM range(2) a(i)";
        await GroupingAssertions.CheckAsync(sql, [[0M], [1M]]);
    }

    /// <summary>Captures names in post-window predicates.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Qualify()
    {
        const string sql = "SELECT (SELECT ROW_NUMBER() OVER () AS n FROM range(1) b(j) QUALIFY n > i) AS v FROM range(2) a(i)";
        await GroupingAssertions.CheckAsync(sql, [[1L], [null]]);
    }

    /// <summary>Resolves a grandparent value in a nested window expression.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Grandparent()
    {
        const string sql = "SELECT (SELECT (SELECT SUM(i+j) OVER () FROM range(1) b(j))) AS v FROM range(2) a(i)";
        await GroupingAssertions.CheckAsync(sql, [[0M], [1M]]);
    }

    /// <summary>Resolves an enclosing value in a non-window projection of a window query.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScalarProjection()
    {
        const string sql = "SELECT (SELECT x FROM (SELECT i AS x, ROW_NUMBER() OVER () AS n FROM range(1) b(j)) q) AS v FROM range(2) a(i)";
        await GroupingAssertions.CheckAsync(sql, [[0L], [1L]]);
    }
}
