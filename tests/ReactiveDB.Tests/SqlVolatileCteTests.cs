// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks volatile ordinary definitions through SQL execution.</summary>
public sealed class SqlVolatileCteTests
{
    /// <summary>Explicit replay shares evaluated values while streaming reevaluates each reference.</summary>
    /// <param name="mode">Materialization modifier.</param>
    /// <param name="last">Expected final sequence value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("MATERIALIZED", 1L)]
    [Arguments("NOT MATERIALIZED", 2L)]
    public async Task ExplicitReplay(string mode, long last)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE SEQUENCE ids", token);
        var rows = await db.ExecuteReturningAsync($"WITH t AS {mode} (SELECT nextval('ids') AS n) SELECT n FROM t UNION ALL SELECT n FROM t", token);
        const int count = 2;
        await Assert.That(rows.Count).IsEqualTo(count);
        await Assert.That(rows[0]["n"]).IsEqualTo(1L);
        await Assert.That(rows[1]["n"]).IsEqualTo(last);
    }

    /// <summary>Nested definitions shadow only their own scope.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedShadow()
    {
        var db = new Database();
        const string sql = "WITH t AS (SELECT 1 AS n) SELECT n FROM "
            + "(WITH t AS (SELECT 2 AS n) SELECT n FROM t) inner_rows UNION ALL SELECT n FROM t";
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int count = 2;
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0]["n"]).IsEqualTo(count);
        await Assert.That(rows[1]["n"]).IsEqualTo(1);
    }

    /// <summary>Headings reject mismatched widths.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AliasArity()
    {
        var db = new Database();
        await Assert.That(async () => await db.Current.QuerySql("WITH t(a,b) AS (SELECT 1 AS n) SELECT * FROM t", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
