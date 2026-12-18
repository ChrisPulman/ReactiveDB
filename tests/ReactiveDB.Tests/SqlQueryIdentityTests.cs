// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Statement identifiers remain consistent within an execution.</summary>
public sealed class SqlQueryIdentityTests
{
    /// <summary>Repeated projections and nested queries share an unsigned identifier.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Statements()
    {
        var db = new Database();
        var query = db.Current.QuerySql("SELECT current_query_id() AS a, (SELECT current_query_id()) AS b", CancellationToken.None);
        var row = await query.SingleAsync();
        await Assert.That(row["a"] is ulong).IsTrue();
        await Assert.That(row["b"]).IsEqualTo(row["a"]);
        await Assert.That((await query.SingleAsync())["a"]).IsNotEqualTo(row["a"]);
    }

    /// <summary>Every row and nested current_query use the same original command.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RowsAndText()
    {
        const string sql = "SELECT current_query_id() AS id, (SELECT current_query()) AS text FROM range(3)";
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in new Database().Current.QuerySql(sql, CancellationToken.None))
        {
            rows.Add(row);
        }

        foreach (var row in rows)
        {
            await Assert.That(row["id"]).IsEqualTo(rows[0]["id"]);
            await Assert.That(row["text"]).IsEqualTo(sql);
        }
    }

    /// <summary>Deferred discovery stays reusable through statement renewal.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Deferred()
    {
        var query = new Database().Current.QuerySql("PIVOT (VALUES ('a',1)) t(k,n) ON k USING SUM(n)", CancellationToken.None);
        var first = await query.SingleAsync();
        var next = await query.SingleAsync();
        await Assert.That(next["a"]).IsEqualTo(first["a"]);
    }

    /// <summary>Standalone clock binding preserves query text without a transaction.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task StandaloneClock()
    {
        const string sql = "SELECT current_query()";
        var bindings = new Dictionary<string, Func<int, object?>>();
        SqlClock.Bind(sql, null)!.Map(bindings);
        await Assert.That(bindings[SqlClock.Function("CURRENT_QUERY")!](0)).IsEqualTo(sql);
    }

    /// <summary>Internal reusable deferred scopes retain independent discovery buffers.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DeferredScope()
    {
        var query = SqlScope.Execute("PIVOT (VALUES ('a',1)) t(k,n) ON k USING SUM(n)", static _ => throw new InvalidOperationException(), CancellationToken.None).Rows;
        var first = await query.SingleAsync();
        var next = await query.SingleAsync();
        await Assert.That(next["a"]).IsEqualTo(first["a"]);
    }

    /// <summary>Views inherit the caller statement and renew on reevaluation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Views()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE VIEW query_identity_view AS SELECT current_query_id() AS id", CancellationToken.None);
        var query = db.Current.QuerySql("SELECT id, current_query_id() AS outer_id FROM query_identity_view", CancellationToken.None);
        var first = await query.SingleAsync();
        await Assert.That(first["id"]).IsEqualTo(first["outer_id"]);
        var next = await query.SingleAsync();
        await Assert.That(next["id"]).IsEqualTo(next["outer_id"]);
        await Assert.That(next["id"]).IsNotEqualTo(first["id"]);
    }

    /// <summary>Mutation values and returning projections share the statement identity.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Writes() =>
        _ = await new Database().WriteAsync(
            static async (tx, token) =>
        {
            _ = await tx.ExecuteSqlAsync("CREATE TABLE query_identity (id UBIGINT)", token);
            var first = await tx.QuerySql("SELECT current_query_id() AS id, txid_current() AS tx", token).SingleAsync(token);
            var output = await tx.ExecuteReturningAsync("INSERT INTO query_identity VALUES (current_query_id()) RETURNING id, current_query_id() AS current_id, txid_current() AS tx", token);
            await Assert.That(output[0]["id"]).IsEqualTo(output[0]["current_id"]);
            await Assert.That(output[0]["id"]).IsNotEqualTo(first["id"]);
            await Assert.That(output[0]["tx"]).IsEqualTo(first["tx"]);
        }, CancellationToken.None);
}
