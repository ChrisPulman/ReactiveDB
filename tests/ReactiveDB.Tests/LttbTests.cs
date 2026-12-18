// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises largest triangle sampling through public SQL.</summary>
public sealed class LttbTests
{
    /// <summary>Expected pair count.</summary>
    private const int Two = 2;

    /// <summary>Expected interior coordinate.</summary>
    private const int Three = 3;

    /// <summary>Expected coordinate.</summary>
    private const int Four = 4;

    /// <summary>Expected final coordinate.</summary>
    private const int Five = 5;

    /// <summary>Expected peak.</summary>
    private const int Ten = 10;

    /// <summary>Checks endpoints, a dominant peak, and stable flat-line ties.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Samples()
    {
        await CheckAsync("SELECT lttb(x,y,3 ORDER BY x) FROM (VALUES (4,0),(1,0),(3,10),(2,0),(5,0)) t(x,y)", [1, Three, Five], [0, Ten, 0]);
        await CheckAsync("SELECT lttb(x,y,3) FROM (VALUES (1,0),(2,0),(3,0),(4,0),(5,0)) t(x,y)", [1, Two, Five], [0, 0, 0]);
        await CheckAsync("SELECT lttb(x,y,8) FROM (VALUES (2,4),(NULL,9),(1,NULL),(1,3),(2,5)) t(x,y)", [1, Two, Two], [Three, Four, Five]);
        await CheckAsync("SELECT lttb(x,y,3) FROM (VALUES (NULL,NULL)) t(x,y)", [], []);
        await CheckAsync("SELECT lttb(i,i,3) FROM range(0) t(i)", [], []);
    }

    /// <summary>Checks invalid counts and unsupported ordering modifiers.</summary>
    /// <param name="sql">Invalid statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT lttb(i,i,2) FROM range(5) t(i)")]
    [Arguments("SELECT lttb(i,i,NULL) FROM range(5) t(i)")]
    [Arguments("SELECT lttb(i,i,3.5) FROM range(5) t(i)")]
    [Arguments("SELECT lttb(i,i,3 ORDER BY i DESC) FROM range(5) t(i)")]
    [Arguments("SELECT lttb(DISTINCT i,i,3) FROM range(5) t(i)")]
    [Arguments("SELECT lttb(i,i) FROM range(5) t(i)")]
    [Arguments("SELECT lttb(i,CAST('Infinity' AS DOUBLE),3) FROM range(5) t(i)")]
    [Arguments("SELECT lttb(CAST('NaN' AS DOUBLE),i,3) FROM range(5) t(i)")]
    [Arguments("SELECT lttb('text',i,3) FROM range(5) t(i)")]
    [Arguments("SELECT lttb(i,'text',3) FROM range(5) t(i)")]
    public async Task Invalid(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Checks scaled coordinates avoid overflowing triangle areas.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LargeMagnitudes()
    {
        var rows = await new Database().Current.QuerySql(
            "SELECT lttb(x,y,3) FROM (VALUES (-1e308,0e0),(-5e307,0e0),(0e0,1e308),(5e307,0e0),(1e308,0e0)) t(x,y)",
            CancellationToken.None).ToArrayAsync();
        var points = (List<Dictionary<string, object?>>)new List<object?>(rows[0].Values)[0]!;
        await Assert.That(points.Count).IsEqualTo(SqlLttb.Minimum);
        await Assert.That(points[1]["x"]).IsEqualTo(0D);
    }

    /// <summary>Checks grouped and filtered sampling with several interior buckets.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Groups()
    {
        var rows = await new Database().Current.QuerySql(
            "SELECT i%2 AS g,lttb(i,i*i,5) FILTER (WHERE i>0) AS points FROM range(30) t(i) GROUP BY i%2 ORDER BY g",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        foreach (var row in rows)
        {
            await Assert.That(((List<Dictionary<string, object?>>)row["points"]!).Count).IsEqualTo(Five);
        }

        await CheckAsync("SELECT lttb(x,y,3) FROM (VALUES (0,0),(0,0),(0,0),(0,0)) t(x,y)", [0, 0, 0], [0, 0, 0]);
    }

    /// <summary>Checks cancellation before finishing a sample.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Cancelled()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        await Assert.That(() => new SqlLttb().Result(SqlLttb.Minimum, source.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Checks complete and empty window frames and grouping alternatives.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WindowsAndSets()
    {
        var database = new Database();
        var rows = await database.Current.QuerySql(
            "SELECT lttb(i,i,3) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND 1 PRECEDING) AS p FROM range(3) t(i)",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(((List<Dictionary<string, object?>>)rows[0]["p"]!).Count).IsEqualTo(0);
        await Assert.That(((List<Dictionary<string, object?>>)rows[1]["p"]!).Count).IsEqualTo(1);
        var groups = await database.Current.QuerySql(
            "SELECT i%2 AS g,lttb(i,i,3) AS p FROM range(8) t(i) GROUP BY GROUPING SETS ((i%2),())",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(groups.Length).IsEqualTo(SqlLttb.Minimum);
    }

    /// <summary>Checks coordinate values from one global aggregate.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="x">Expected horizontal values.</param>
    /// <param name="y">Expected vertical values.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(string sql, int[] x, int[] y)
    {
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var points = (List<Dictionary<string, object?>>)new List<object?>(rows[0].Values)[0]!;
        await Assert.That(points.Count).IsEqualTo(x.Length);
        for (var index = 0; index < x.Length; index++)
        {
            await Assert.That(points[index]["x"]).IsEqualTo(x[index]);
            await Assert.That(points[index]["y"]).IsEqualTo(y[index]);
        }
    }
}
