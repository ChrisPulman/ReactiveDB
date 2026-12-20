// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies explicit aggregate quantifiers with ordering and filters.</summary>
public sealed class SqlAggregateAllTests
{
    /// <summary>Retains duplicates with explicit ALL while ordering filtered values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrderedFilteredList()
    {
        const int allCount = 3;
        const int distinctCount = 2;
        const string sql = "SELECT list(ALL v ORDER BY k DESC) FILTER (WHERE v IS NOT NULL) AS a,"
            + " list(DISTINCT v ORDER BY v DESC) FILTER (WHERE v IS NOT NULL) AS d"
            + " FROM (VALUES ('b',1),('a',3),('b',2),(NULL,4)) t(v,k)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var all = (IReadOnlyList<object?>)row["a"]!;
        var distinct = (IReadOnlyList<object?>)row["d"]!;
        await Assert.That(all.Count).IsEqualTo(allCount);
        await Assert.That(all[0]).IsEqualTo("a");
        await Assert.That(all[1]).IsEqualTo("b");
        await Assert.That(all[2]).IsEqualTo("b");
        await Assert.That(distinct.Count).IsEqualTo(distinctCount);
        await Assert.That(distinct[0]).IsEqualTo("b");
        await Assert.That(distinct[1]).IsEqualTo("a");
    }

    /// <summary>Applies ALL independently for numeric, count and text aggregates.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NumericAndText()
    {
        const decimal total = 4M;
        const long count = 2;
        const string sql = "SELECT sum(ALL v) AS s, count(ALL v) AS c,"
            + " string_agg(ALL n, ':' ORDER BY k DESC) FILTER (WHERE v IS NOT NULL) AS t"
            + " FROM (VALUES (2,'b',1),(2,'a',2),(NULL,'x',3)) t(v,n,k)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["s"]).IsEqualTo(total);
        await Assert.That(row["c"]).IsEqualTo(count);
        await Assert.That(row["t"]).IsEqualTo("a:b");
    }

    /// <summary>Retains null list elements and returns null for empty filtered input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullAndEmpty()
    {
        const int allCount = 3;
        const string sql = "SELECT list(ALL v ORDER BY v NULLS FIRST) AS a,"
            + " list(ALL v ORDER BY v) FILTER (WHERE FALSE) AS e FROM (VALUES (1::BIGINT),(NULL),(1::BIGINT)) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var all = (IReadOnlyList<object?>)row["a"]!;
        await Assert.That(all.Count).IsEqualTo(allCount);
        await Assert.That(all[0]).IsNull();
        await Assert.That(all[1]).IsEqualTo(1L);
        await Assert.That(all[2]).IsEqualTo(1L);
        await Assert.That(row["e"]).IsNull();
    }

    /// <summary>Rejects incompatible or incomplete aggregate quantifiers.</summary>
    /// <param name="expression">Invalid aggregate syntax.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("count(ALL *)")]
    [Arguments("sum(ALL DISTINCT v)")]
    [Arguments("sum(DISTINCT ALL v)")]
    [Arguments("sum(ALL ALL v)")]
    [Arguments("sum(DISTINCT DISTINCT v)")]
    public async Task InvalidQuantifier(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql(
            $"SELECT {expression} FROM (VALUES (1)) t(v)",
            CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
