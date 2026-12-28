// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;

namespace ReactiveDB.Tests;

/// <summary>Tests catalog errors, projection stability and binding depth for views.</summary>
public sealed class SqlViewBindingTests
{
    /// <summary>Rejects invalid aliases, conflicting creation options and cycles.</summary>
    /// <param name="sql">Statement to reject.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("CREATE VIEW v(a,b) AS SELECT 1 AS x")]
    [Arguments("CREATE VIEW v(x,X) AS SELECT 1 AS a, 2 AS b")]
    [Arguments("CREATE OR REPLACE VIEW IF NOT EXISTS v AS SELECT 1 AS id")]
    [Arguments("CREATE VIEW v AS SELECT * FROM v")]
    [Arguments("CREATE OR REPLACE VIEW source AS SELECT * FROM derived")]
    public async Task InvalidDefinition(string sql)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE VIEW source AS SELECT 1 AS id", token);
        _ = await db.ExecuteSqlAsync("CREATE VIEW derived AS SELECT * FROM source", token);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync(sql, token)).Throws<FormatException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await Assert.That((await db.Current.QuerySql("SELECT * FROM derived", token).SingleAsync(token))["id"]).IsEqualTo(1);
    }

    /// <summary>View operations protect existing tables and vice versa.</summary>
    /// <param name="sql">Invalid operation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("CREATE OR REPLACE VIEW t AS SELECT 1 AS x")]
    [Arguments("DROP VIEW t")]
    [Arguments("ALTER VIEW v RENAME TO t")]
    [Arguments("CREATE OR REPLACE TABLE v (id INT)")]
    [Arguments("DROP TABLE v")]
    [Arguments("INSERT INTO v VALUES (1)")]
    [Arguments("UPDATE v SET id = 1")]
    [Arguments("DELETE FROM v")]
    [Arguments("TRUNCATE v")]
    public async Task WrongObjectKind(string sql)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INT)", token);
        _ = await db.ExecuteSqlAsync("CREATE VIEW v AS SELECT * FROM t", token);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync(sql, token)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
    }

    /// <summary>Renaming keeps output aliases and a changed source width requires replacement.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task StableOutput()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INT)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1)", token);
        _ = await db.ExecuteSqlAsync("CREATE VIEW v (number) AS SELECT * FROM t", token);
        _ = await db.ExecuteSqlAsync("ALTER VIEW IF EXISTS v RENAME TO renamed", token);
        _ = await db.ExecuteSqlAsync("ALTER VIEW IF EXISTS v RENAME TO other", token);
        const string ReadRenamed = "SELECT * FROM renamed";
        var query = db.Current.QuerySql(ReadRenamed, token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE t ADD other INT", token);
        await Assert.That(async () => await db.Current.QuerySql(ReadRenamed, token).CountAsync(token)).Throws<FormatException>();
        await Assert.That((await query.SingleAsync(token))["number"]).IsEqualTo(1);
        _ = await db.ExecuteSqlAsync("CREATE OR REPLACE VIEW renamed AS SELECT id AS number FROM t", token);
        await Assert.That((await db.Current.QuerySql(ReadRenamed, token).SingleAsync(token))["number"]).IsEqualTo(1);
    }

    /// <summary>Cold creation and reads share the same SQL view behavior as direct operations.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ReactiveLookup()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, label VARCHAR)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'pen'), (2, 'book')", token);
        var before = db.Current;
        const string Label = "label";
        var create = db.ExecuteSqlSignal("CREATE VIEW stock AS SELECT * FROM items");
        await Assert.That(db.Current).IsSameReferenceAs(before);
        var affected = await create.CollectArrayAsync();
        await Assert.That(affected[0]).IsEqualTo(0L);
        var query = db.Current.QuerySql("SELECT s.label FROM stock s WHERE s.id = 1", token).ToSignal();
        _ = await db.ExecuteSqlAsync("UPDATE items SET label = 'pencil' WHERE id = 1", token);
        await Assert.That((await query.CollectArrayAsync())[0][Label]).IsEqualTo("pen");
        var current = await db.Current.QuerySql("SELECT * FROM stock WHERE id = 1", token).SingleAsync(token);
        await Assert.That(current[Label]).IsEqualTo("pencil");
        _ = await db.ExecuteSqlAsync("ALTER TABLE items RENAME label TO title", token);
        const string Lookup = "SELECT label FROM stock WHERE id = 1";
        await Assert.That(async () => await db.Current.QuerySql(Lookup, token).SingleAsync(token)).Throws<FormatException>();
        _ = await db.ExecuteSqlAsync("CREATE OR REPLACE VIEW stock AS SELECT id, title AS label FROM items", token);
        var rebound = await db.Current.QuerySql(Lookup, token).SingleAsync(token);
        await Assert.That(rebound[Label]).IsEqualTo("pencil");
    }

    /// <summary>Queries over C# rows use staged data and preserve a previously bound stream.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task TypedSource()
    {
        var db = new Database();
        var source = new TableDefinition<int, int>("source", static value => value).WithColumn("value", static value => value);
        _ = await db.WriteAsync(
            async (tx, token) =>
            {
                var table = tx.Create(source);
                _ = await table.InsertAsync([1], token);
                _ = await tx.ExecuteSqlAsync("CREATE VIEW inputs AS SELECT * FROM source", token);
                var query = tx.QuerySql("SELECT value FROM inputs", token);
                const int second = 2;
                _ = await table.InsertAsync([second], token);
                await Assert.That((await query.SingleAsync(token))["value"]).IsEqualTo(1);
            },
            CancellationToken.None);
        const int expected = 2;
        await Assert.That(await db.Current.QuerySql("SELECT * FROM inputs", CancellationToken.None).CountAsync()).IsEqualTo(expected);
    }

    /// <summary>Definition-local relations take precedence over catalog names.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ScopedDefinition()
    {
        var db = new Database();
        var token = CancellationToken.None;
        const string query = "CREATE VIEW totals (region, amount) AS WITH entries (area, n) AS (VALUES ('east', 1), ('east', 2), ('west', 4)) "
            + "SELECT area, SUM(n) AS total FROM entries GROUP BY area";
        _ = await db.ExecuteSqlAsync(query, token);
        var result = db.Current.QuerySql("SELECT region FROM totals WHERE amount = 3", token);
        await Assert.That((await result.SingleAsync(token))["region"]).IsEqualTo("east");
        await Assert.That((await result.SingleAsync(token))["region"]).IsEqualTo("east");
    }

    /// <summary>Deep expansion fails while binding without overflowing the stack.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ExpansionDepth()
    {
        var db = new Database();
        var token = CancellationToken.None;
        const int limit = 64;
        _ = await db.ExecuteSqlAsync("CREATE VIEW v0 AS SELECT 1 AS id", token);
        for (var index = 1; index < limit; index++)
        {
            _ = await db.ExecuteSqlAsync($"CREATE VIEW v{index} AS SELECT * FROM v{index - 1}", token);
        }

        await Assert.That(async () => await db.ExecuteSqlAsync($"CREATE VIEW next_view AS SELECT * FROM v{limit - 1}", token)).Throws<FormatException>();
        await Assert.That(await db.Current.QuerySql($"SELECT * FROM v{limit - 1}", token).CountAsync(token)).IsEqualTo(1);
    }
}
