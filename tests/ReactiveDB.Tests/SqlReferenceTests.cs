// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies reference binding, index order and atomic changes to reference counts.</summary>
public sealed class SqlReferenceTests
{
    /// <summary>Invalid declarations cannot install a relationship.</summary>
    /// <param name="definition">Child declaration.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("id INT REFERENCES absent(id)")]
    [Arguments("id INT REFERENCES p(label)")]
    [Arguments("id INT REFERENCES p(id, id)")]
    [Arguments("id INT REFERENCES p(missing)")]
    [Arguments("id INT REFERENCES p(a, b)")]
    [Arguments("id INT REFERENCES p(id) ON DELETE CASCADE")]
    [Arguments("id BIGINT REFERENCES p(id)")]
    [Arguments("id INT, FOREIGN KEY (missing) REFERENCES p(id)")]
    [Arguments("id INT, FOREIGN KEY (id, id) REFERENCES p(a, b)")]
    [Arguments("id INT, FOREIGN KEY (id) REFERENCES p(id) trailing")]
    public async Task RejectInvalidReference(string definition)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE p (id INT PRIMARY KEY, label TEXT, a INT, b INT, UNIQUE(a,b))", CancellationToken.None);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync($"CREATE TABLE c ({definition})", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
    }

    /// <summary>Omitted targets follow primary key declaration order, and explicit targets map by name.</summary>
    /// <param name="target">Target syntax.</param>
    /// <param name="values">Values matching the target order.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("p", "2, 1")]
    [Arguments("P (A, b)", "1, 2")]
    public async Task CompositeOrder(string target, string values)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE p (a INT, b INT, PRIMARY KEY (b,a))", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE c (x INTEGER, y INT, FOREIGN KEY(x,y) REFERENCES {target})", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO p VALUES (1,2)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"INSERT INTO c VALUES ({values}), ({values})", CancellationToken.None);
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE p SET a = 3", CancellationToken.None)).Throws<InvalidOperationException>();
        _ = await db.ExecuteSqlAsync("TRUNCATE c", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("TRUNCATE p", CancellationToken.None);
    }

    /// <summary>A concurrent commit cannot orphan a child staged against a stale snapshot.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task StaleChildWrite()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE p (id INT PRIMARY KEY)", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE c (id INT REFERENCES p)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO p VALUES (1)", token);
        var earlier = db.Current;
        await Assert.That(async () => await db.WriteAsync(
            async (tx, ct) =>
            {
                _ = await tx.ExecuteReturningAsync("INSERT INTO c VALUES (1) RETURNING id", ct);
                _ = await db.ExecuteSqlAsync("DELETE FROM p", ct);
            },
            token)).Throws<InvalidOperationException>();
        await Assert.That(await earlier.QuerySql("SELECT id FROM p", token).CountAsync()).IsEqualTo(1);
        await Assert.That(await db.Current.QuerySql("SELECT id FROM p", token).CountAsync()).IsEqualTo(0);
        await Assert.That(await db.Current.QuerySql("SELECT id FROM c", token).CountAsync()).IsEqualTo(0);
        await Assert.That(async () => await db.ExecuteReturningAsync("INSERT INTO c VALUES (1) RETURNING id", token)).Throws<InvalidOperationException>();
    }

    /// <summary>A self-reference uses the candidate rows for both additions and removals.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SelfReference()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE nodes (id INT PRIMARY KEY, owner INT REFERENCES nodes)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO nodes VALUES (2,1), (1,NULL)", CancellationToken.None);
        await Assert.That(async () => await db.ExecuteSqlAsync("DELETE FROM nodes WHERE id = 1", CancellationToken.None)).Throws<InvalidOperationException>();
        _ = await db.ExecuteSqlAsync("INSERT OR REPLACE INTO nodes VALUES (2, NULL)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("DELETE FROM nodes WHERE id = 1", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("DELETE FROM nodes", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("DROP TABLE nodes", CancellationToken.None);
    }

    /// <summary>Unrelated operations and failed replacements preserve the other dependencies.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MultipleParents()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE p (id INT PRIMARY KEY)", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE q (code TEXT UNIQUE)", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE c (id INT PRIMARY KEY, x INT REFERENCES p NOT NULL, y VARCHAR REFERENCES q(code))", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE d (id INT)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO d VALUES (1)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO p VALUES (1)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO q VALUES ('sku'), (NULL)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO c VALUES (1,1,'sku'), (2,1,'sku')", token);
        _ = await db.ExecuteSqlAsync("DELETE FROM q WHERE code IS NULL", token);
        _ = await db.ExecuteSqlAsync("DELETE FROM c WHERE id = 1", token);
        await Assert.That(async () => await db.ExecuteSqlAsync("DELETE FROM p", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO c VALUES (2,1,'bad') ON CONFLICT(id) DO UPDATE SET y = excluded.y", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("DELETE FROM q", token)).Throws<InvalidOperationException>();
        _ = await db.ExecuteSqlAsync("CREATE OR REPLACE TABLE c (id INT)", token);
        _ = await db.ExecuteSqlAsync("DROP TABLE p", token);
        _ = await db.ExecuteSqlAsync("DROP TABLE q", token);
    }
}
