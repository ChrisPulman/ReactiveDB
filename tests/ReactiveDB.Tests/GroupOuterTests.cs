// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks enclosing references in grouped results.</summary>
public sealed class GroupOuterTests
{
    /// <summary>Combines an outer value with a grouped aggregate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectionAndHaving()
    {
        const decimal two = 2;
        const string sql = "SELECT (SELECT SUM(j)+i FROM range(2) b(j) HAVING SUM(j) > i) AS v FROM range(3) a(i)";
        await GroupingAssertions.CheckAsync(sql, [[1M], [null], [null]]);
        const string projection = "SELECT (SELECT SUM(j)+i FROM range(2) b(j)) AS v FROM range(2) a(i)";
        await GroupingAssertions.CheckAsync(projection, [[1M], [two]]);
    }

    /// <summary>Resolves qualified and multi-level enclosing names.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QualifiedAndNested()
    {
        const decimal two = 2;
        const string sql = "SELECT (SELECT (SELECT SUM(j)+a.i FROM range(2) b(j))) AS v FROM range(2) a(i)";
        await GroupingAssertions.CheckAsync(sql, [[1M], [two]]);
    }

    /// <summary>Combines two enclosing values with an aggregate in the same expression.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MultipleOuterValues()
    {
        const decimal six = 6;
        const decimal eight = 8;
        const string sql = "SELECT (SELECT SUM(j)+x+y FROM range(2) b(j)) FROM (VALUES (2,3),(3,4)) a(x,y)";
        await GroupingAssertions.CheckAsync(sql, [[six], [eight]]);
    }

    /// <summary>Rejects a local ungrouped column even when an outer column has the same name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LocalShadow()
    {
        const string sql = "SELECT (SELECT SUM(j)+i FROM (VALUES (1,2)) b(i,j)) FROM (VALUES (9)) a(i)";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Rejects missing names without leaking local aliases into outer scopes.</summary>
    /// <param name="sql">Invalid grouped expression.</param>
    /// <param name="error">Expected error type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT (SELECT SUM(j)+missing FROM (VALUES (1,2)) b(i,j)) FROM (VALUES (9)) a(i)", typeof(ArgumentException))]
    [Arguments("SELECT (SELECT SUM(j)+q.missing FROM (VALUES (1,2)) b(i,j)) FROM (VALUES (9)) a(i)", typeof(ArgumentException))]
    [Arguments("SELECT (SELECT SUM(j)+b.missing FROM (VALUES (1,2)) b(i,j)) FROM (VALUES (9)) a(i)", typeof(FormatException))]
    [Arguments("SELECT (SELECT SUM(j)+b.i FROM (VALUES (1,2)) b(i,j)) FROM (VALUES (9)) a(i)", typeof(FormatException))]
    [Arguments("SELECT (SELECT SUM(j) FROM (VALUES (1,2)) b(i,j) HAVING i > 0) FROM (VALUES (9)) a(i)", typeof(FormatException))]
    [Arguments("SELECT (SELECT SUM(j)+s.x FROM (SELECT struct_pack(x := 1) AS s, 2 AS j) b) FROM (VALUES (9)) a(i)", typeof(FormatException))]
    public async Task Missing(string sql, Type error)
    {
        if (error == typeof(FormatException))
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
        else
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
        }
    }

    /// <summary>Resolves a group key before an enclosing name with the same spelling.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupKeyShadow()
    {
        const string sql = "SELECT (SELECT i + SUM(j) FROM (VALUES (2,3)) b(i,j) GROUP BY i) FROM (VALUES (9)) a(i)";
        const decimal five = 5;
        await GroupingAssertions.CheckAsync(sql, [[five]]);
    }
}
