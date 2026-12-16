// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks sequence expression binding, paging and nested query scopes.</summary>
public sealed class SqlSequenceExpressionTests
{
    /// <summary>Named sequence definition.</summary>
    private const string Create = "CREATE SEQUENCE ids";

    /// <summary>Malformed or unbound calls cannot masquerade as writable selections.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidCalls()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        await Assert.That(async () => await db.ExecuteReturningAsync("SELECT 'nextval(''ids'')' AS quoted", token)).Throws<FormatException>();
        await Assert.That(async () => await db.Current.QuerySql("SELECT currval(i) AS id FROM range(1) t(i)", token).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(async () => await db.Current.QuerySql("SELECT currval('ids') + 1 AS n", token).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteReturningAsync("SELECT nextval('missing') AS id FROM range(0)", token)).Throws<KeyNotFoundException>();
    }

    /// <summary>Unrelated sort keys leave volatile expressions until after paging.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrdinarySortKey()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        var rows = await db.ExecuteReturningAsync("SELECT nextval('ids') AS id, i AS value FROM range(5) t(i) ORDER BY value DESC LIMIT 1 OFFSET 1", token);
        const long expected = 3;
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
        await Assert.That(rows[0]["value"]).IsEqualTo(expected);
    }

    /// <summary>Sorts by a generated expression while retaining an unprojected secondary sort key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrderedExpression()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        var rows = await db.ExecuteReturningAsync("SELECT nextval ( 'ids' ) + 1 AS n, currval('ids') AS seen FROM range(4) t(i) ORDER BY 1 DESC, i LIMIT 1 OFFSET 1", token);
        const long value = 4;
        await Assert.That(rows[0]["n"]).IsEqualTo(value);
        await Assert.That(rows[0]["seen"]).IsEqualTo(value - 1);
    }

    /// <summary>Assigns identifiers to a derived VALUES source inside an insert.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DerivedValues()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE SEQUENCE ticket_ids START WITH 10 INCREMENT BY 2", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE tickets (id BIGINT PRIMARY KEY DEFAULT nextval('ticket_ids'), title TEXT)", token);
        const string sql = "INSERT INTO tickets SELECT nextval('ticket_ids') AS id, title FROM (VALUES ('Printer'), ('Network')) AS incoming(title) RETURNING id, title";
        var rows = await db.ExecuteReturningAsync(sql, token);
        const long second = 12;
        await Assert.That(rows[0]["title"]).IsEqualTo("Printer");
        await Assert.That(rows[1]["id"]).IsEqualTo(second);
        var ordered = await db.ExecuteReturningAsync("SELECT nextval('ticket_ids') AS key_id, 'nextval(''ids'')' AS label FROM range(3) ORDER BY label LIMIT 1", token);
        const long third = 14;
        await Assert.That(ordered[0]["key_id"]).IsEqualTo(third);
    }

    /// <summary>Reuses counter results in a materialized CTE without advancing them again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CommonTableExpression()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        const string sql = "WITH numbered AS (SELECT nextval('ids') AS n FROM range(2)) SELECT a.n AS x, b.n AS y FROM numbered a JOIN numbered b ON a.n = b.n ORDER BY x";
        var rows = await db.ExecuteReturningAsync(sql, token);
        const int count = 2;
        await Assert.That(rows.Count).IsEqualTo(count);
        await Assert.That(rows[1]["x"]).IsEqualTo((long)count);
        await Assert.That(rows[1]["y"]).IsEqualTo((long)count);
        var last = await db.Current.QuerySql("SELECT currval('ids') AS last_id", token).ToArrayAsync();
        await Assert.That(last[0]["last_id"]).IsEqualTo((long)count);
    }
}
