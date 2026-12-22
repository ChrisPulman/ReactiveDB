// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks projection alias dependencies and clause-specific name precedence.</summary>
public sealed class QueryAliasTests
{
    /// <summary>Rejects unresolved projection dependencies even when the source is empty.</summary>
    /// <param name="projection">Cyclic or forward-dependent select list.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("b AS a, a AS b")]
    [Arguments("a AS a")]
    [Arguments("b + 1 AS a, a + 1 AS b")]
    public async Task CyclicAliasesAreRejectedDuringBinding(string projection)
    {
        var sql = $"SELECT {projection} FROM range(0) t(i)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
    }

    /// <summary>Input names win in projection expressions and WHERE; output names win in ORDER BY.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectionWhereAndOrderPrecedence()
    {
        const int two = 2;
        const int three = 3;
        const string sql = "SELECT -a AS a, a + 1 AS original FROM (VALUES (1),(2)) t(a) WHERE a > 0 ORDER BY a";
        await GroupingAssertions.CheckAsync(sql, [[-two, three], [-1, two]]);
    }

    /// <summary>Input columns take precedence over colliding grouping aliases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupByUsesInputBeforeOutputAlias()
    {
        const long one = 1L;
        await GroupingAssertions.CheckAsync(
            "SELECT a % 2 AS a, count(*) AS n FROM (VALUES (1),(3)) t(a) GROUP BY a ORDER BY a",
            [[1, one], [1, one]]);
    }

    /// <summary>A colliding alias is valid when its expression resolves to a source column.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelfNamedProjectionUsesSource()
    {
        await GroupingAssertions.CheckAsync("SELECT a AS a FROM (VALUES (1)) t(a)", [[1]]);
        var rows = await new Database().Current.QuerySql("SELECT a AS a FROM (VALUES (1)) t(a) WHERE FALSE", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
    }
}
