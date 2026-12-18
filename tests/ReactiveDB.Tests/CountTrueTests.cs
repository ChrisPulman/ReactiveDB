// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks conditional counts and their shared aggregate behavior.</summary>
public sealed class CountTrueTests
{
    /// <summary>Counts true inputs while preserving an absent sum.</summary>
    /// <param name="sql">SQL query.</param>
    /// <param name="expected">Expected count, or null.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT countif(v) AS n FROM (VALUES (true),(false),(NULL),(true)) t(v)", 2L)]
    [Arguments("SELECT count_if(v) AS n FROM (VALUES (false),(false),(NULL)) t(v)", 0L)]
    [Arguments("SELECT countif(v) AS n FROM (VALUES (NULL),(NULL)) t(v)", null)]
    [Arguments("SELECT count_if(i > 0) AS n FROM range(0) t(i)", null)]
    [Arguments("SELECT countif(i > 1 AND i < 4) AS n FROM range(6) t(i)", 2L)]
    [Arguments("SELECT count_if(i > 1) FILTER (WHERE i < 4) AS n FROM range(6) t(i)", 2L)]
    [Arguments("SELECT countif(i > 1) FILTER (WHERE false) AS n FROM range(6) t(i)", null)]
    [Arguments("SELECT countif(DISTINCT v) AS n FROM (VALUES (true),(true),(false),(NULL)) t(v)", 1L)]
    [Arguments("SELECT countif(v ORDER BY v) AS n FROM (VALUES (true),(false)) t(v)", 1L)]
    [Arguments("SELECT count_if(v) AS n FROM (VALUES (1,true),(1,false),(1,NULL)) t(k,v) GROUP BY k", 1L)]
    public async Task Counts(string sql, long? expected)
    {
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsEqualTo(expected.HasValue ? (object)(Int128)expected.Value : null);
    }

    /// <summary>Slides nullable predicates and excludes frame rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Frames()
    {
        const string sql = "SELECT i, count_if(v) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS n, "
            + "countif(v) FILTER (WHERE i > 1) OVER (ORDER BY i ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW EXCLUDE CURRENT ROW) AS f "
            + "FROM (VALUES (1,true),(2,false),(3,NULL),(4,true)) t(i,v) ORDER BY i";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["n"]).IsEqualTo((Int128)1);
        await Assert.That(rows[1]["n"]).IsEqualTo((Int128)1);
        await Assert.That(rows[2]["n"]).IsEqualTo((Int128)0);
        await Assert.That(rows[3]["n"]).IsEqualTo((Int128)1);
        await Assert.That(rows[0]["f"]).IsNull();
        await Assert.That(rows[1]["f"]).IsNull();
        await Assert.That(rows[2]["f"]).IsEqualTo((Int128)0);
        await Assert.That(rows[3]["f"]).IsEqualTo((Int128)0);
    }

    /// <summary>Rejects malformed aggregate argument lists.</summary>
    /// <param name="argument">Invalid argument list.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("*")]
    [Arguments("")]
    [Arguments("true, false")]
    public async Task Invalid(string argument) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT countif({argument}) FROM range(2)", CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>();
}
