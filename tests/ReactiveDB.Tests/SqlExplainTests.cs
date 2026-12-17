// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bound plans without executing their source.</summary>
public sealed class SqlExplainTests
{
    /// <summary>Reports real index decisions and leaves data unchanged.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BoundPlans()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE evidence (id INT PRIMARY KEY, code TEXT UNIQUE, qty INT)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO evidence VALUES (1, 'a', 2)", token);
        foreach (var (sql, scan) in new[]
        {
            ("SELECT id FROM evidence", "sequential"),
            ("SELECT id FROM evidence WHERE id = 1 ORDER BY id LIMIT 1 OFFSET 0", "primary index"),
            ("SELECT code FROM evidence WHERE code = 'a'", "unique index"),
            ("SELECT id FROM evidence WHERE qty > 0", "sequential"),
        })
        {
            var rows = await db.Current.QuerySql($"EXPLAIN {sql}", token).ToArrayAsync(token);
            await Assert.That(Array.Exists(rows, row => Equals(row["explain_key"], "scan") && Equals(row["explain_value"], scan))).IsTrue();
            await Assert.That(Array.Exists(rows, static row => Equals(row["explain_key"], "projection"))).IsTrue();
        }

        _ = await db.ExecuteSqlAsync("CREATE INDEX evidence_qty ON evidence(qty)", token);
        var indexed = await db.Current.QuerySql("EXPLAIN SELECT id FROM evidence WHERE qty = 2", token).ToArrayAsync(token);
        await Assert.That(Array.Exists(indexed, static row => Equals(row["explain_value"], "lookup index"))).IsTrue();
        var source = await db.Current.QuerySql("SELECT * FROM evidence", token).ToArrayAsync(token);
        await Assert.That(source.Length).IsEqualTo(1);
        const int quantity = 2;
        await Assert.That(source[0]["qty"]).IsEqualTo(quantity);
        var analyzed = await db.Current.QuerySql("EXPLAIN ANALYZE SELECT * FROM evidence", token).ToArrayAsync(token);
        await Assert.That(analyzed.Length > 0).IsTrue();
        await Assert.That(async () => await db.Current.QuerySql("EXPLAIN", token).ToArrayAsync(token)).Throws<FormatException>();
        await Assert.That(async () => await db.Current.QuerySql("EXPLAINSELECT * FROM evidence", token).ToArrayAsync(token)).Throws<FormatException>();
        await Assert.That(async () => await db.Current.QuerySql("EXPLAIN SELECT missing FROM evidence", token).ToArrayAsync(token)).Throws<ArgumentException>();
        var plan = await db.Current.QuerySql("EXPLAIN SELECT 1 / 0 AS never_evaluated FROM evidence", token).ToArrayAsync(token);
        await Assert.That(plan.Length > 0).IsTrue();
    }

    /// <summary>Rejects invalid direct bindings before resolving any source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidBindings()
    {
        await Assert.That(static () => SqlExplain.Bind(null!, static _ => throw new InvalidOperationException(), 0, null, default, default)).Throws<ArgumentNullException>();
        await Assert.That(static () => SqlExplain.Bind("EXPLAIN SELECT 1", null!, 0, null, default, default)).Throws<ArgumentNullException>();
        await Assert.That(static () =>
            SqlExplain.Bind("EXPLAIN SELECT 1", static _ => throw new InvalidOperationException(), 0, null, default, new(true))).Throws<OperationCanceledException>();
    }
}
