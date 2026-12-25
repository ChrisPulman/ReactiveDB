// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Charts;
using ReactiveDB.UI.Data.Charts.Plans;
using ReactiveDB.UI.State.Charts;

namespace ReactiveDB.UI.Tests.Data.Charts;

/// <summary>Checks that queries which run without a question never change a server.</summary>
public sealed class SafeQueryTests
{
    /// <summary>Statements that create a table and a function that adds a row to it.</summary>
    private const string Script = """
        CREATE TABLE t (n INTEGER);
        INSERT INTO t VALUES (1), (2);
        CREATE FUNCTION add_row() RETURNS INTEGER LANGUAGE sql AS 'INSERT INTO t VALUES (3); SELECT 3';
        """;

    /// <summary>Number of rows.</summary>
    private const string CountSql = "SELECT count(*) FROM t";

    /// <summary>Neither a tile nor a measured plan runs a query that deletes, stores or adds rows.</summary>
    /// <param name="sql">Query that changes data.</param>
    /// <param name="isKnown">Whether the text shows the change. A function hides it.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("WITH gone AS (DELETE FROM t RETURNING n) SELECT * FROM gone", true)]
    [Arguments("SELECT * INTO copy FROM t", true)]
    [Arguments("SELECT add_row()", false)]
    public async Task RefusesHiddenChanges(string sql, bool isKnown)
    {
        await using var scope = await Servers.TryOpenAsync(Servers.PostgreSql);
        if (scope is null)
        {
            return;
        }

        _ = await scope.Session.ExecuteAsync(Script, default);
        var tile = new DashboardTile("a", "a", TileKind.Table, TileSource.Of(scope.Session), sql);
        await Assert.That(async () => await TileQuery.RunAsync(tile, scope.Session, null, default)).ThrowsException();
        await Assert.That(PlanReader.Applies(scope.Session, sql)).IsEqualTo(!isKnown);
        if (!isKnown)
        {
            await Assert.That(async () => await PlanReader.ReadAsync(scope.Session, sql, true, default)).ThrowsException();
        }

        await foreach (var row in ChartSource.ReadAsync(scope.Session, CountSql, default))
        {
            await Assert.That(ChartValue.Name(row[0])).IsEqualTo("2");
        }
    }

    /// <summary>MySQL writes no file for a tile, and an ordinary query still runs in the protected transaction.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.Remote))]
    public async Task RunsOrdinaryQueries(string adapter)
    {
        await using var scope = await Servers.TryOpenAsync(adapter);
        if (scope is null)
        {
            return;
        }

        _ = await scope.Session.ExecuteAsync("CREATE TABLE t (n INTEGER); INSERT INTO t VALUES (1), (2);", default);
        await Assert.That(PlanReader.Applies(scope.Session, "SELECT * FROM t INTO OUTFILE '/tmp/t.txt'")).IsFalse();
        var tile = new DashboardTile("a", "a", TileKind.Number, TileSource.Of(scope.Session), $"{CountSql}; -- all rows");
        var result = await TileQuery.RunAsync(tile, scope.Session, null, default);
        await Assert.That(result.Number).IsEqualTo("2");
        var plan = await PlanReader.ReadAsync(scope.Session, tile.Sql, true, default);
        await Assert.That(plan.Nodes.Count).IsGreaterThan(0);
    }
}
