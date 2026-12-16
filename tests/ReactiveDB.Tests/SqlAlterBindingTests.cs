// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies validation and dependency updates across schema versions.</summary>
public sealed class SqlAlterBindingTests
{
    /// <summary>The migration example distinguishes backfill values from future defaults.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task StockMigration()
    {
        var db = new Database();
        var token = CancellationToken.None;
        const string schema = "CREATE TABLE stock (warehouse INTEGER, product VARCHAR NOT NULL, quantity INTEGER DEFAULT 0 CHECK (quantity >= 0), "
            + "cost DECIMAL(10,2), sku VARCHAR, UNIQUE (warehouse, sku), CHECK (cost >= 0), PRIMARY KEY (warehouse, product))";
        _ = await db.ExecuteSqlAsync(schema, token);
        _ = await db.ExecuteSqlAsync("INSERT INTO stock (warehouse, product, cost) VALUES (1, 'Notebook', 2.50)", token);
        _ = await db.WriteAsync(
            static async (tx, ct) =>
            {
                _ = await tx.ExecuteSqlAsync("ALTER TABLE stock ADD COLUMN IF NOT EXISTS reorder_at INTEGER DEFAULT 5", ct);
                _ = await tx.ExecuteSqlAsync("ALTER TABLE stock ALTER COLUMN reorder_at SET DEFAULT 10", ct);
                _ = await tx.ExecuteSqlAsync("ALTER TABLE stock ALTER COLUMN quantity SET DATA TYPE BIGINT USING quantity", ct);
            },
            token);
        _ = await db.ExecuteSqlAsync("INSERT INTO stock (warehouse, product) VALUES (2,'Pen')", token);
        const int previous = 5;
        const int current = 10;
        var rows = await db.Current.QuerySql("SELECT reorder_at, quantity FROM stock ORDER BY warehouse", token).ToArrayAsync(token);
        await Assert.That(rows[0]["reorder_at"]).IsEqualTo(previous);
        await Assert.That(rows[1]["reorder_at"]).IsEqualTo(current);
        await Assert.That(rows[0]["quantity"]).IsEqualTo(0L);
    }

    /// <summary>Schema rejected without changing the published catalog.</summary>
    /// <param name="action">Invalid clause.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("ADD a INT, b INT")]
    [Arguments("ADD COLUMN id INT")]
    [Arguments("RENAME COLUMN missing TO next")]
    [Arguments("RENAME COLUMN label TO id")]
    [Arguments("ALTER label TYPE INTEGER")]
    [Arguments("DROP label")]
    [Arguments("INVALID ACTION")]
    public async Task InvalidChange(string action)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INT PRIMARY KEY, label TEXT)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1,'value')", token);
        _ = await db.ExecuteSqlAsync("CREATE INDEX labels ON t(label)", token);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync($"ALTER TABLE t {action}", token)).Throws<FormatException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
    }

    /// <summary>Validates optional sources, protected columns and name collisions.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InvalidTarget()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("ALTER TABLE IF EXISTS absent ADD x INT", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE a (id INT)", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE b (id INT PRIMARY KEY, other INT)", token);
        await Assert.That(async () => await db.ExecuteSqlAsync("ALTER TABLE a RENAME TO B", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("ALTER TABLE a DROP id", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("ALTER TABLE b DROP COLUMN id", token)).Throws<InvalidOperationException>();
        _ = await db.ExecuteSqlAsync("ALTER TABLE IF EXISTS a ADD IF NOT EXISTS n INT", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE a DROP COLUMN IF EXISTS n", token);
    }

    /// <summary>Rebinds incoming, outgoing and self references with independent column names.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RelatedTables()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE tree (id INT PRIMARY KEY, parent INT REFERENCES tree(id))", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE tags (id INT PRIMARY KEY, a INT REFERENCES tree(id), b INT REFERENCES tree, CHECK (id > 0))", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO tree VALUES (1,NULL),(2,1)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO tags VALUES (1,1,2)", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE tree RENAME COLUMN id TO node_id", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE tree RENAME TO nodes", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE tags RENAME a TO target", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE tags ADD role TEXT", token);
        await Assert.That(async () => await db.ExecuteSqlAsync("DELETE FROM nodes WHERE node_id = 2", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE tags SET target = 99", token)).Throws<InvalidOperationException>();
        _ = await db.ExecuteSqlAsync("DELETE FROM tags", token);
        _ = await db.ExecuteSqlAsync("DELETE FROM nodes WHERE node_id = 2", token);
        await Assert.That(await db.Current.QuerySql("SELECT node_id FROM nodes", token).CountAsync(token)).IsEqualTo(1);
    }

    /// <summary>Retains literal text, unique checks, hidden identities and named lookup paths.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task IndexedChanges()
    {
        var db = new Database();
        var token = CancellationToken.None;
        const string schema = "CREATE TABLE t (code INT UNIQUE, label TEXT DEFAULT 'label', n INT CHECK (n > 0), CHECK (label <> 'forbidden'))";
        _ = await db.ExecuteSqlAsync(schema, token);
        _ = await db.ExecuteSqlAsync("INSERT INTO t (code,n) VALUES (1,1)", token);
        _ = await db.ExecuteSqlAsync("CREATE UNIQUE INDEX ix_n ON t(n)", token);
        _ = await db.ExecuteSqlAsync("CREATE INDEX ix_label ON t(label)", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE t RENAME COLUMN label TO title", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO t (code,n) VALUES (2,2)", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE t ALTER n SET DATA TYPE BIGINT", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE t ADD UNIQUE (title, n)", token);
        const int pair = 2;
        await Assert.That(await db.Current.QuerySql("SELECT code FROM t WHERE title = 'label'", token).CountAsync(token)).IsEqualTo(pair);
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE t SET title = 'forbidden'", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO t VALUES (3,'value',1)", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("ALTER TABLE t ADD UNIQUE(title)", token)).Throws<InvalidOperationException>();
    }

    /// <summary>New references validate preexisting rows and revert only a failed statement.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AddReference()
    {
        var db = new Database();
        _ = await db.WriteAsync(
            static async (tx, token) =>
            {
                _ = await tx.ExecuteSqlAsync("CREATE TABLE parent (id INT PRIMARY KEY)", token);
                _ = await tx.ExecuteSqlAsync("CREATE TABLE child (id INT)", token);
                _ = await tx.ExecuteSqlAsync("INSERT INTO child VALUES (1)", token);
                const string add = "ALTER TABLE child ADD FOREIGN KEY (id) REFERENCES parent(id)";
                await Assert.That(async () => await tx.ExecuteSqlAsync(add, token)).Throws<InvalidOperationException>();
                _ = await tx.ExecuteSqlAsync("INSERT INTO parent VALUES (1)", token);
                _ = await tx.ExecuteSqlAsync(add, token);
            },
            CancellationToken.None);
        await Assert.That(async () => await db.ExecuteSqlAsync("DELETE FROM parent", CancellationToken.None)).Throws<InvalidOperationException>();
    }
}
