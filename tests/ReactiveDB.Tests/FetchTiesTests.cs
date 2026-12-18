// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks standard fetch pagination.</summary>
public sealed class FetchTiesTests
{
    /// <summary>Checks boundary peers, offsets, aliases and groups.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Pages()
    {
        await GroupingAssertions.CheckAsync("SELECT unnest([1,1,2]) AS n ORDER BY n FETCH FIRST 1 ROW WITH TIES", [[1], [1]]);
        await GroupingAssertions.CheckAsync("SELECT unnest([1,1,2]) AS n FETCH FIRST 1 ROW ONLY", [[1]]);
        const long three = 3;
        const long two = 2;
        const long four = 4;
        const long five = 5;
        await GroupingAssertions.CheckAsync("SELECT i%2 AS k FROM range(6) t(i) ORDER BY k FETCH FIRST 1 ROW WITH TIES", [[0L], [0L], [0L]]);
        await GroupingAssertions.CheckAsync("SELECT i%2 AS k FROM range(6) t(i) ORDER BY k OFFSET 1 ROW FETCH NEXT 1 ROWS WITH TIES", [[0L], [0L]]);
        await GroupingAssertions.CheckAsync("SELECT i FROM range(3) t(i) FETCH FIRST 1 ROW ONLY", [[0L]]);
        await GroupingAssertions.CheckAsync("SELECT i FROM range(3) t(i) ORDER BY i FETCH FIRST 0 ROWS WITH TIES", []);
        await GroupingAssertions.CheckAsync("SELECT i FROM range(3) t(i) ORDER BY i OFFSET 9 ROWS FETCH FIRST 1 ROW WITH TIES", []);
        await GroupingAssertions.CheckAsync("SELECT i%2 AS k,count(*) AS n FROM range(6) t(i) GROUP BY i%2 ORDER BY n FETCH FIRST 1 ROW WITH TIES", [[0L, three], [1L, three]]);
        await GroupingAssertions.CheckAsync("SELECT DISTINCT i AS n,i%2 AS k FROM range(6) t(i) ORDER BY k FETCH FIRST 1 ROW WITH TIES", [[0L, 0L], [two, 0L], [four, 0L]]);
        await GroupingAssertions.CheckAsync("SELECT i AS n,i%2 AS k FROM range(6) t(i) ORDER BY k,n FETCH FIRST 1 ROW WITH TIES", [[0L, 0L]]);
        await GroupingAssertions.CheckAsync("SELECT i AS n,i%2 AS k FROM range(6) t(i) ORDER BY k DESC FETCH FIRST 1 ROW WITH TIES", [[1L, 1L], [three, 1L], [five, 1L]]);
        await GroupingAssertions.CheckAsync("SELECT i FROM range(0) t(i) ORDER BY i FETCH FIRST 1 ROW WITH TIES", []);
        await GroupingAssertions.CheckAsync("SELECT i FROM range(1) t(i) ORDER BY i FETCH FIRST 9 ROW WITH TIES", [[0L]]);
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT i FROM range(3) t(i) FETCH FIRST 1 ROW WITH TIES",
            CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT i FROM range(3) t(i) LIMIT 1 FETCH FIRST 1 ROW ONLY",
            CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Checks null peers and complete composite keys.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NullAndGroupedPeers()
    {
        const string source = " FROM (VALUES (1,NULL),(2,NULL),(3,1),(4,2)) t(id,k)";
        const int two = 2;
        const int three = 3;
        const int four = 4;
        await GroupingAssertions.CheckAsync($"SELECT id,k{source} ORDER BY k NULLS FIRST FETCH FIRST 1 ROW WITH TIES", [[1, null], [two, null]]);
        await GroupingAssertions.CheckAsync($"SELECT id,k{source} ORDER BY k DESC NULLS LAST FETCH NEXT 3 ROWS WITH TIES", [[four, two], [three, 1], [1, null], [two, null]]);
        await GroupingAssertions.CheckAsync($"SELECT id,k{source} ORDER BY k NULLS FIRST,id DESC FETCH FIRST 1 ROW WITH TIES", [[two, null]]);
        await GroupingAssertions.CheckAsync($"SELECT k,count(*) AS n{source} GROUP BY k ORDER BY n DESC FETCH FIRST 1 ROW WITH TIES", [[null, (long)two]]);
        await GroupingAssertions.CheckAsync($"SELECT DISTINCT id,k{source} ORDER BY k NULLS FIRST FETCH FIRST 1 ROW WITH TIES", [[1, null], [two, null]]);
        await GroupingAssertions.CheckAsync($"SELECT DISTINCT id,k{source} ORDER BY k,id FETCH FIRST 1 ROW WITH TIES", [[three, 1]]);
        await GroupingAssertions.CheckAsync($"SELECT DISTINCT id{source} ORDER BY id OFFSET 9 FETCH FIRST 1 ROW WITH TIES", []);
    }

    /// <summary>Retains every grouped boundary peer beyond the bounded prefix capacity.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task GroupedBoundary()
    {
        const int groups = 20;
        const long groupSize = 2;
        var expected = new object?[groups - 1][];
        for (var index = 0; index < expected.Length; index++)
        {
            expected[index] = [(long)index + 1, groupSize];
        }

        await GroupingAssertions.CheckAsync(
            "SELECT i%20 AS k,count(*) AS n FROM range(40) t(i) GROUP BY i%20 ORDER BY n OFFSET 1 ROW FETCH FIRST 1 ROW WITH TIES",
            expected);
    }
}
