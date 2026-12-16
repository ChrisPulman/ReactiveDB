// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks distinctness after aggregate and window projections.</summary>
public sealed class DistinctResultTests
{
    /// <summary>Expected number of distinct counts.</summary>
    private const int Two = 2;

    /// <summary>Last input identifier.</summary>
    private const int Four = 4;

    /// <summary>Window column.</summary>
    private const string Position = "position";

    /// <summary>Compares list contents, including equal and unequal null peers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListKeys()
    {
        const string sql = "SELECT DISTINCT LIST(v) AS items FROM (VALUES (1,0),(2,NULL),(3,0)) t(g,v) GROUP BY g";
        var count = await new Database().Current.QuerySql(sql, CancellationToken.None).CountAsync();
        await Assert.That(count).IsEqualTo(Two);
    }

    /// <summary>Rejects a cycle in a mapped list without overflowing the stack.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CyclicList()
    {
        var items = new List<object?>();
        items.Add(items.AsReadOnly());
        var columns = new Dictionary<string, Func<object?, object?>> { ["v"] = static value => value };
        var query = items.ToAsyncEnumerable().QuerySql("SELECT DISTINCT v FROM numbers", columns);
        await Assert.That(async () => await query.CountAsync()).Throws<InvalidOperationException>();
    }

    /// <summary>Compares numeric keys across mapped CLR representations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NumericKeys()
    {
        object?[] input = [1, 1L, 1M, 0, null];
        var columns = new Dictionary<string, Func<object?, object?>> { ["v"] = static value => value };
        var count = await input.ToAsyncEnumerable().QuerySql("SELECT DISTINCT v FROM numbers", columns).CountAsync();
        const int groups = 3;
        await Assert.That(count).IsEqualTo(groups);
    }

    /// <summary>Removes equal counts produced by different groups before paging.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupCountsAreDistinctBeforePaging()
    {
        const string sql = "SELECT DISTINCT COUNT(*) AS n FROM (VALUES ('a'), ('a'), ('b'), ('b'), ('c')) t(g) "
            + "GROUP BY g ORDER BY n DESC LIMIT 1 OFFSET 1";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["n"]).IsEqualTo(1L);
    }

    /// <summary>Retains the single global aggregate row even for empty input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GlobalAggregateOnEmptyInput()
    {
        const string sql = "SELECT DISTINCT COUNT(*) AS n, SUM(i) AS total FROM range(0) t(i)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["n"]).IsEqualTo(0L);
        await Assert.That(rows[0]["total"]).IsNull();
    }

    /// <summary>Applies qualification before deduplicating projected window values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QualifiedWindowResultsAreDistinct()
    {
        const string sql = "SELECT DISTINCT ROW_NUMBER() OVER (PARTITION BY g ORDER BY id) AS position "
            + "FROM (VALUES (1, 'a'), (2, 'a'), (3, 'b'), (4, 'b')) t(id, g) "
            + "QUALIFY position <= 2 ORDER BY position";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0][Position]).IsEqualTo(1L);
        await Assert.That(rows[1][Position]).IsEqualTo((long)Two);
    }

    /// <summary>Collapses identical outputs from separate grouping sets.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupingSetResultsAreDistinct()
    {
        const string sql = "SELECT DISTINCT COUNT(*) AS n FROM range(2) t(i) "
            + "GROUP BY GROUPING SETS ((i), (), ()) ORDER BY n";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["n"]).IsEqualTo(1L);
        await Assert.That(rows[1]["n"]).IsEqualTo((long)Two);
    }

    /// <summary>Chooses ordered representatives of equal projected group counts before paging.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinctOnGroupedResultsUsesOrderingBeforePaging()
    {
        const string sql = "SELECT DISTINCT ON (n) g, COUNT(*) AS n "
            + "FROM (VALUES ('a'), ('a'), ('b'), ('b'), ('c')) t(g) "
            + "GROUP BY g ORDER BY n DESC, g DESC LIMIT 1 OFFSET 1";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["g"]).IsEqualTo("c");
        await Assert.That(rows[0]["n"]).IsEqualTo(1L);
    }

    /// <summary>Selects ordered representatives from qualified window output.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinctOnWindowResultsUsesOrderingBeforePaging()
    {
        const string sql = "SELECT DISTINCT ON (position) id, ROW_NUMBER() OVER (PARTITION BY g ORDER BY id) AS position "
            + "FROM (VALUES (1, 'a'), (2, 'a'), (3, 'b'), (4, 'b')) t(id, g) "
            + "QUALIFY position <= 2 ORDER BY position, id DESC LIMIT 1 OFFSET 1";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(Four);
        await Assert.That(rows[0][Position]).IsEqualTo((long)Two);
    }
}
