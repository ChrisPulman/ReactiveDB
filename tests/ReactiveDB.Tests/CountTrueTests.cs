// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks conditional counts and their shared aggregate behavior.</summary>
public sealed class CountTrueTests
{
    /// <summary>Counts true inputs as BIGINT, returning zero when no true row is accepted.</summary>
    /// <param name="sql">SQL query.</param>
    /// <param name="expected">Expected count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT countif(v) AS n FROM (VALUES (true),(false),(NULL),(true)) t(v)", 2L)]
    [Arguments("SELECT count_if(v) AS n FROM (VALUES (false),(false),(NULL)) t(v)", 0L)]
    [Arguments("SELECT countif(v) AS n FROM (VALUES (NULL),(NULL)) t(v)", 0L)]
    [Arguments("SELECT count_if(i > 0) AS n FROM range(0) t(i)", 0L)]
    [Arguments("SELECT countif(i > 1 AND i < 4) AS n FROM range(6) t(i)", 2L)]
    [Arguments("SELECT count_if(i > 1) FILTER (WHERE i < 4) AS n FROM range(6) t(i)", 2L)]
    [Arguments("SELECT countif(i > 1) FILTER (WHERE false) AS n FROM range(6) t(i)", 0L)]
    [Arguments("SELECT countif(DISTINCT v) AS n FROM (VALUES (true),(true),(false),(NULL)) t(v)", 1L)]
    [Arguments("SELECT count_if(DISTINCT v) AS n FROM (VALUES (false),(NULL)) t(v)", 0L)]
    [Arguments("SELECT countif(v ORDER BY v) AS n FROM (VALUES (true),(false)) t(v)", 1L)]
    [Arguments("SELECT count_if(v ORDER BY v DESC) FILTER (WHERE v) AS n FROM (VALUES (true),(false),(true)) t(v)", 2L)]
    [Arguments("SELECT count_if(v) AS n FROM (VALUES (1,true),(1,false),(1,NULL)) t(k,v) GROUP BY k", 1L)]
    [Arguments("SELECT countif(v) AS n FROM (VALUES (1,false),(1,NULL)) t(k,v) GROUP BY k", 0L)]
    [Arguments("SELECT countif(i % 2 = 0) AS n FROM range(4) t(i)", 2L)]
    public async Task Counts(string sql, long expected)
    {
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsTypeOf<long>();
        await Assert.That(row["n"]).IsEqualTo(expected);
    }

    /// <summary>Keeps grouping sets, HAVING and other reductions independent of the conditional count.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Groups()
    {
        const string sql = "SELECT k, count_if(v) AS n, sum(i) AS s FROM (VALUES (1,1,true),(1,2,NULL),(2,3,false),(2,4,NULL)) t(k,i,v) "
            + "GROUP BY ROLLUP (k) HAVING countif(v) >= 0 ORDER BY k NULLS LAST";
        const int groups = 3;
        const long total = 7;
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(groups);
        await Assert.That(rows[0]["n"]).IsEqualTo(1L);
        await Assert.That(rows[1]["n"]).IsEqualTo(0L);
        await Assert.That(rows[2]["n"]).IsEqualTo(1L);
        await Assert.That(Convert.ToInt64(rows[1]["s"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(total);
    }

    /// <summary>Declares BIGINT for typed, nested and empty materialized results and recovers them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Declarations()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "counts.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
            {
                var described = await file.Current.QuerySql("DESCRIBE SELECT countif(i > 0) AS n FROM range(0) t(i)", token).SingleAsync();
                await Assert.That(described["column_type"]).IsEqualTo("BIGINT");
                _ = await file.ExecuteSqlAsync("CREATE TABLE totals AS SELECT countif(i > 0) AS n FROM range(0) t(i)", token);
                _ = await file.ExecuteSqlAsync("CREATE TABLE grouped AS SELECT k, count_if(v) AS n FROM (VALUES (1,true)) t(k,v) WHERE k < 0 GROUP BY k", token);
                _ = await file.ExecuteSqlAsync("CREATE TABLE nested AS SELECT n FROM (SELECT count_if(v) AS n FROM (VALUES (NULL::BOOLEAN)) t(v)) s", token);
                _ = await file.ExecuteSqlAsync("CREATE TABLE filtered AS SELECT k, countif(v) FILTER (WHERE k > 0) AS n FROM (VALUES (1,true)) t(k,v) WHERE k < 0 GROUP BY k", token);
                _ = await file.ExecuteSqlAsync("CREATE TABLE framed AS SELECT i, count_if(i > 0) OVER (ORDER BY i) AS n FROM range(0) t(i)", token);
                await file.CheckpointAsync(token);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
            foreach (var table in new[] { "totals", "grouped", "nested", "filtered", "framed" })
            {
                var schema = await reopened.Current.QuerySql($"DESCRIBE {table}", token).SingleAsync(static field => Equals(field["column_name"], "n"));
                await Assert.That(schema["column_type"]).IsEqualTo("BIGINT");
            }

            var total = await reopened.Current.QuerySql("SELECT n FROM totals", token).SingleAsync();
            await Assert.That(total["n"]).IsEqualTo(0L);
            await Assert.That(await reopened.Current.QuerySql("SELECT n FROM grouped", token).CountAsync()).IsEqualTo(0);
            var nested = await reopened.Current.QuerySql("SELECT n FROM nested", token).SingleAsync();
            await Assert.That(nested["n"]).IsEqualTo(0L);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Slides nullable predicates and excludes frame rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Frames()
    {
        const string sql = "SELECT i, count_if(v) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS n, "
            + "countif(v) FILTER (WHERE i > 1) OVER (ORDER BY i ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW EXCLUDE CURRENT ROW) AS f, "
            + "count_if(v) OVER (ORDER BY i ROWS BETWEEN 1 FOLLOWING AND 1 FOLLOWING) AS e "
            + "FROM (VALUES (1,true),(2,false),(3,NULL),(4,true)) t(i,v) ORDER BY i";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["n"]).IsEqualTo(1L);
        await Assert.That(rows[1]["n"]).IsEqualTo(1L);
        await Assert.That(rows[2]["n"]).IsEqualTo(0L);
        await Assert.That(rows[3]["n"]).IsEqualTo(1L);
        await Assert.That(rows[0]["f"]).IsEqualTo(0L);
        await Assert.That(rows[1]["f"]).IsEqualTo(0L);
        await Assert.That(rows[2]["f"]).IsEqualTo(0L);
        await Assert.That(rows[3]["f"]).IsEqualTo(0L);
        await Assert.That(rows[2]["e"]).IsEqualTo(1L);
        await Assert.That(rows[3]["e"]).IsEqualTo(0L);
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
