// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests ordering of grouped SQL results.</summary>
public sealed class SqlGroupOrderTests
{
    /// <summary>Grouping column name.</summary>
    private const string Category = "Category";

    /// <summary>The second position or value.</summary>
    private const int Two = 2;

    /// <summary>The third position or value.</summary>
    private const int Three = 3;

    /// <summary>The number of groups.</summary>
    private const int Four = 4;

    /// <summary>A fifth input value.</summary>
    private const int Five = 5;

    /// <summary>A sixth input value.</summary>
    private const int Six = 6;

    /// <summary>Maps input values to grouping keys.</summary>
    private static readonly IReadOnlyDictionary<string, Func<int, object?>> Columns = new Dictionary<string, Func<int, object?>>
    {
        [Category] = static value => value switch
        {
            1 or Two => "a",
            Three or Four => "b",
            Five => "c",
            _ => null,
        },
    };

    /// <summary>Orders groups by aggregate alias and breaks ties with a second key.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AggregateAliasAndGroupKeyOrderGroups()
    {
        const string sql = "SELECT Category, COUNT(*) AS n FROM numbers GROUP BY Category ORDER BY n DESC, Category DESC NULLS FIRST";
        var groups = await Rows().QuerySql(sql, Columns).ToArrayAsync();
        await Assert.That(groups.Length).IsEqualTo(Four);
        await Assert.That(groups[0][Category]).IsEqualTo("b");
        await Assert.That(groups[1][Category]).IsEqualTo("a");
        await Assert.That(groups[Two][Category]).IsNull();
        await Assert.That(groups[Three][Category]).IsEqualTo("c");
    }

    /// <summary>Resolves ordinal sort keys against the projection before applying paging.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OrdinalsOrderBeforePaging()
    {
        const string sql = "SELECT Category, COUNT(*) AS n FROM numbers GROUP BY Category ORDER BY 2 DESC, 1 DESC NULLS FIRST LIMIT 2 OFFSET 1";
        var groups = await Rows().QuerySql(sql, Columns).ToArrayAsync();
        await Assert.That(groups.Length).IsEqualTo(Two);
        await Assert.That(groups[0][Category]).IsEqualTo("a");
        await Assert.That(groups[1][Category]).IsNull();
    }

    /// <summary>Honors explicit null placement for ascending and descending grouped keys.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ExplicitNullPlacementOverridesDirection()
    {
        const string firstSql = "SELECT Category, COUNT(*) AS n FROM numbers GROUP BY Category ORDER BY Category DESC NULLS FIRST";
        const string lastSql = "SELECT Category, COUNT(*) AS n FROM numbers GROUP BY Category ORDER BY Category ASC NULLS LAST";
        var first = await Rows().QuerySql(firstSql, Columns).ToArrayAsync();
        var last = await Rows().QuerySql(lastSql, Columns).ToArrayAsync();
        await Assert.That(first.Length).IsEqualTo(Four);
        await Assert.That(first[0][Category]).IsNull();
        await Assert.That(first[1][Category]).IsEqualTo("c");
        await Assert.That(last.Length).IsEqualTo(Four);
        await Assert.That(last[0][Category]).IsEqualTo("a");
        await Assert.That(last[Three][Category]).IsNull();
    }

    /// <summary>Expands ALL in projection order and applies descending direction.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AllDescendingOrdersProjectedGroups()
    {
        const string sql = "SELECT COUNT(*) AS n, Category FROM numbers GROUP BY Category ORDER BY ALL DESC";
        var groups = await Rows().QuerySql(sql, Columns).ToArrayAsync();
        await Assert.That(groups.Length).IsEqualTo(Four);
        await Assert.That(groups[0][Category]).IsEqualTo("b");
        await Assert.That(groups[1][Category]).IsEqualTo("a");
        await Assert.That(groups[Two][Category]).IsEqualTo("c");
        await Assert.That(groups[Three][Category]).IsNull();
    }

    /// <summary>Equal aggregate keys retain all groups.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task TiedGroups()
    {
        const string sql = "SELECT COUNT(*) AS n FROM numbers GROUP BY Category ORDER BY n";
        var groups = await Rows().QuerySql(sql, Columns).ToArrayAsync();
        await Assert.That(groups.Length).IsEqualTo(Four);
        await Assert.That(groups[0]["n"]).IsEqualTo(1L);
        await Assert.That(groups[Three]["n"]).IsEqualTo((long)Two);
    }

    /// <summary>Rejects invalid projected positions and conflicting or unknown order keys.</summary>
    /// <param name="order">The invalid order clause.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("0")]
    [Arguments("99999999999999999")]
    [Arguments("n NULLS MIDDLE")]
    [Arguments("n,")]
    [Arguments("3")]
    [Arguments("ALL, n")]
    [Arguments("n, ALL DESC")]
    [Arguments("missing")]
    public async Task InvalidGroupedOrderThrows(string order) =>
        await Assert.That(() => Rows().QuerySql($"SELECT Category, COUNT(*) AS n FROM numbers GROUP BY Category ORDER BY {order}", Columns)).Throws<FormatException>();

    /// <summary>Produces rows with repeated and null group keys.</summary>
    /// <returns>The input rows.</returns>
    private static async IAsyncEnumerable<int> Rows()
    {
        await Task.CompletedTask;
        yield return 1;
        yield return Two;
        yield return Three;
        yield return Four;
        yield return Five;
        yield return Six;
    }
}
