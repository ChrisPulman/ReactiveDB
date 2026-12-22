// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks CTE replay and safe inlining across observable operations.</summary>
public sealed class QueryCteTests
{
    /// <summary>Expected ThirdValue in query results.</summary>
    private const long ThirdValue = 3L;

    /// <summary>Expected SecondValue in query results.</summary>
    private const long SecondValue = 2L;

    /// <summary>Application extension version.</summary>
    private const string BundleVersion = "1.0.0";

    /// <summary>Two references to a one-row definition.</summary>
    private const int ReferenceCount = 2;

    /// <summary>A volatile callback runs once per execution even under a non-materialized hint.</summary>
    /// <param name="mode">CTE materialization directive.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("MATERIALIZED")]
    [Arguments("NOT MATERIALIZED")]
    public async Task VolatileCallback_IsSharedPerEnumeration(string mode)
    {
        var calls = 0;
        var callback = ApplicationScalarFunction.Create<int, int>("app_tick", _ => ++calls);
        var db = new Database([new("ticks", BundleVersion, [callback])]);
        _ = await db.ExecuteSqlAsync("LOAD ticks", CancellationToken.None);
        var query = db.Current.QuerySql($"WITH q AS {mode} (SELECT app_tick(1) AS n) SELECT n FROM q UNION ALL SELECT n FROM q", CancellationToken.None);
        await Assert.That(calls).IsEqualTo(0);
        var first = await query.ToArrayAsync();
        await Assert.That(first.Length).IsEqualTo(ReferenceCount);
        await Assert.That(first[0]["n"]).IsEqualTo(1);
        await Assert.That(first[1]["n"]).IsEqualTo(1);
        await Assert.That(calls).IsEqualTo(1);
        var second = await query.ToArrayAsync();
        await Assert.That(second.Length).IsEqualTo(ReferenceCount);
        await Assert.That(second[0]["n"]).IsEqualTo(ReferenceCount);
        await Assert.That(second[1]["n"]).IsEqualTo(ReferenceCount);
        await Assert.That(calls).IsEqualTo(ReferenceCount);
    }

    /// <summary>Shares a volatile dependency when a later definition is referenced twice.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task VolatileDependency_IsSharedThroughInlineDefinition()
    {
        var calls = 0;
        var callback = ApplicationScalarFunction.Create<int, int>("app_tick", _ => ++calls);
        var db = new Database([new("ticks", BundleVersion, [callback])]);
        _ = await db.ExecuteSqlAsync("LOAD ticks", CancellationToken.None);
        const string sql = "WITH q AS NOT MATERIALIZED (SELECT app_tick(1) AS n), "
            + "r AS NOT MATERIALIZED (SELECT n FROM q) SELECT n FROM r UNION ALL SELECT n FROM r";
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ReferenceCount);
        await Assert.That(rows[0]["n"]).IsEqualTo(1);
        await Assert.That(rows[1]["n"]).IsEqualTo(1);
        await Assert.That(calls).IsEqualTo(1);
    }

    /// <summary>Pure inline and materialized definitions preserve row multiplicity through joins and filters.</summary>
    /// <param name="mode">CTE materialization directive.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("MATERIALIZED")]
    [Arguments("NOT MATERIALIZED")]
    public async Task PureDefinition_JoinAndFilterPreserveResults(string mode)
    {
        var db = new Database();
        var sql = $"WITH q AS {mode} (SELECT i AS n FROM range(4) t(i) WHERE i >= 1) "
            + "SELECT a.n AS left_value, b.n AS right_value FROM q a JOIN q b ON a.n = b.n WHERE a.n > 1 ORDER BY left_value";
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ReferenceCount);
        await Assert.That(rows[0]["left_value"]).IsEqualTo(SecondValue);
        await Assert.That(rows[0]["right_value"]).IsEqualTo(SecondValue);
        await Assert.That(rows[1]["left_value"]).IsEqualTo(ThirdValue);
        await Assert.That(rows[1]["right_value"]).IsEqualTo(ThirdValue);
    }
}
