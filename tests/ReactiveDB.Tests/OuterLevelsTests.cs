// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks unqualified lexical references across query scopes.</summary>
public sealed class OuterLevelsTests
{
    /// <summary>Resolves scalar references across multiple enclosing levels.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Grandparent()
    {
        const string sql = "SELECT (SELECT (SELECT i)) AS n FROM range(3) a(i)";
        const long two = 2;
        await GroupingAssertions.CheckAsync(sql, [[0L], [1L], [two]]);
    }

    /// <summary>Chooses the nearest matching unqualified column.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Shadowing()
    {
        const string sql = "SELECT (SELECT (SELECT x) FROM (VALUES (7)) b(x)) AS n FROM (VALUES (1),(2)) a(x)";
        const int seven = 7;
        await GroupingAssertions.CheckAsync(sql, [[seven], [seven]]);
    }

    /// <summary>Combines enclosing and local unqualified names.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Predicate()
    {
        const string sql = "SELECT i FROM range(4) a(i) WHERE EXISTS "
            + "(SELECT 1 FROM range(1) b(j) WHERE EXISTS (SELECT 1 FROM range(2) c(k) WHERE k = i + j))";
        await GroupingAssertions.CheckAsync(sql, [[0L], [1L]]);
    }

    /// <summary>Evaluates captured values inside aggregate arguments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Aggregate()
    {
        const decimal three = 3;
        const double twoDouble = 2;
        const double threeDouble = 3;
        const double fiveDouble = 5;
        const string sql = "SELECT (SELECT SUM(i + j) FROM range(2) b(j)) AS n, "
            + "(SELECT SUM(j) FILTER (WHERE i < j) FROM range(2) b(j)) AS f, "
            + "(SELECT wavg(i+j,j+1) FROM range(2) b(j)) AS w, "
            + "(SELECT arg_min(i+j,j) FROM range(2) b(j)) AS a FROM range(2) a(i)";
        await GroupingAssertions.CheckAsync(sql, [[1M, 1M, twoDouble / threeDouble, 0L], [three, null, fiveDouble / threeDouble, 1L]]);
    }

    /// <summary>Interleaves independent subscriptions without sharing parameter values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IndependentReaders()
    {
        var query = new Database().Current.QuerySql("SELECT (SELECT (SELECT i)) AS n FROM range(2) a(i)", CancellationToken.None);
        await using var first = query.GetAsyncEnumerator();
        await using var second = query.GetAsyncEnumerator();
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        await Assert.That(first.Current["n"]).IsEqualTo(1L);
        await Assert.That(second.Current["n"]).IsEqualTo(0L);
    }

    /// <summary>Rejects unresolved names after searching enclosing scopes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Unknown() =>
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT (SELECT (SELECT missing)) FROM range(1) a(i)",
            CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
}
