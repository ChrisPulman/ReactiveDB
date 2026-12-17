// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises query boundaries that contain keywords and nested SELECT lists.</summary>
public sealed class FromFirstScopeTests
{
    /// <summary>Resolves scalar and membership subqueries in either clause order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedExpressions()
    {
        const string scalar = "SELECT (FROM range(2) t(n) SELECT max(n)) AS maximum";
        const string membership = "FROM range(4) t(n) SELECT n WHERE n IN (FROM range(2) v(i) SELECT i WHERE i > 0)";
        await GroupingAssertions.CheckAsync(scalar, [[1L]]);
        await GroupingAssertions.CheckAsync(membership, [[1L]]);
    }

    /// <summary>Preserves filters, nested functions, comparisons and unaliased derived inputs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Keywords()
    {
        const string comparison = " FROM (SELECT 1 AS i) SELECT i IS DISTINCT FROM 2 AS different;";
        const string filtered = "fRoM range(3) r(i) SeLeCt count(*) FILTER (WHERE i > 1) AS total;";
        await GroupingAssertions.CheckAsync(comparison, [[true]]);
        await GroupingAssertions.CheckAsync(filtered, [[1L]]);
    }

    /// <summary>Accepts the same query shape in a profile, stored selection and description.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Catalog()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE ids AS FROM range(3) t(n) SELECT n WHERE n > 0", token);
        var snapshot = db.Current;
        var description = await snapshot.QuerySql("DESCRIBE FROM ids SELECT n AS k", token).SingleAsync();
        await Assert.That(description["column_name"]).IsEqualTo("k");
        var summary = await snapshot.QuerySql("SUMMARIZE FROM ids SELECT n WHERE n = 1", token).SingleAsync();
        await Assert.That(summary["count"]).IsEqualTo(1L);
    }

    /// <summary>Advances a sequence on the transactional returning path.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Sequence()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE SEQUENCE s", token);
        var rows = await db.ExecuteReturningAsync("FROM range(1) t(n) SELECT nextval('s') AS id", token);
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
    }
}
