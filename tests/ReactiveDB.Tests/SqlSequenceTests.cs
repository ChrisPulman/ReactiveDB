// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;

namespace ReactiveDB.Tests;

/// <summary>Exercises sequences used as SQL column defaults.</summary>
public sealed class SqlSequenceTests
{
    /// <summary>Expected key.</summary>
    private const long First = 10L;

    /// <summary>Expected key.</summary>
    private const long Second = 12L;

    /// <summary>Expected key.</summary>
    private const long Third = 14L;

    /// <summary>Expected key.</summary>
    private const long Fourth = 16L;

    /// <summary>Expected key.</summary>
    private const long ExplicitKey = 99L;

    /// <summary>Shared SQL statement.</summary>
    private const string CreateSequence = "CREATE SEQUENCE seq START WITH 10 INCREMENT BY 2";

    /// <summary>Shared SQL statement.</summary>
    private const string DropSequence = "DROP SEQUENCE seq";

    /// <summary>Generates one value for each omitted key and preserves explicitly supplied keys.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task GeneratedDefaultsAndReturning()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(CreateSequence, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE SEQUENCE IF NOT EXISTS seq START 100 INCREMENT 5", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id BIGINT PRIMARY KEY DEFAULT nextval('seq'), name TEXT)", CancellationToken.None);

        var rows = await db.ExecuteReturningAsync("INSERT INTO items (name) VALUES ('first'), ('second') RETURNING id, name", CancellationToken.None);
        const int count = 2;
        await Assert.That(rows.Count).IsEqualTo(count);
        await Assert.That(rows[0]["id"]).IsEqualTo(First);
        await Assert.That(rows[1]["id"]).IsEqualTo(Second);
        var explicitRow = await db.ExecuteReturningAsync("INSERT INTO items (id, name) VALUES (99, 'explicit') RETURNING id", CancellationToken.None);
        await Assert.That(explicitRow[0]["id"]).IsEqualTo(ExplicitKey);
        var selected = await db.ExecuteReturningAsync("INSERT INTO items (name) SELECT 'selected' FROM range(1) RETURNING id", CancellationToken.None);
        await Assert.That(selected[0]["id"]).IsEqualTo(Third);
        var defaults = await db.ExecuteReturningAsync("INSERT INTO items DEFAULT VALUES RETURNING id, name", CancellationToken.None);
        await Assert.That(defaults[0]["id"]).IsEqualTo(Fourth);
        await Assert.That(defaults[0]["name"]).IsNull();
    }

    /// <summary>Protects dependent defaults when dropping a sequence.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DropSequenceProtectsDependencies()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE SEQUENCE seq START 10 INCREMENT 2", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id BIGINT PRIMARY KEY DEFAULT nextval('seq'))", CancellationToken.None);
        await Assert.That(async () => await db.ExecuteSqlAsync(DropSequence, CancellationToken.None)).Throws<InvalidOperationException>();
        var rows = await db.ExecuteReturningAsync("INSERT INTO items DEFAULT VALUES RETURNING id", CancellationToken.None);
        await Assert.That(rows[0]["id"]).IsEqualTo(First);
        _ = await db.ExecuteSqlAsync("DROP TABLE items", CancellationToken.None);
        await Assert.That(await db.ExecuteSqlAsync(DropSequence, CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(await db.ExecuteSqlAsync("DROP SEQUENCE IF EXISTS seq", CancellationToken.None)).IsEqualTo(0L);
    }

    /// <summary>Changes sequence dependencies when a column default is set or dropped.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AlterColumnDefault()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(CreateSequence, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id BIGINT PRIMARY KEY, generated BIGINT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("ALTER TABLE items ALTER COLUMN generated SET DEFAULT nextval('seq')", CancellationToken.None);
        await Assert.That(async () => await db.ExecuteSqlAsync(DropSequence, CancellationToken.None)).Throws<InvalidOperationException>();
        var first = await db.ExecuteReturningAsync("INSERT INTO items (id) VALUES (1) RETURNING generated", CancellationToken.None);
        await Assert.That(first[0]["generated"]).IsEqualTo(First);
        _ = await db.ExecuteSqlAsync("ALTER TABLE items ALTER COLUMN generated DROP DEFAULT", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(DropSequence, CancellationToken.None);
        var second = await db.ExecuteReturningAsync("INSERT INTO items (id) VALUES (2) RETURNING generated", CancellationToken.None);
        await Assert.That(second[0]["generated"]).IsNull();
    }

    /// <summary>Does not consume sequence values when a database write aborts.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AbortedWriteRollsBackSequence()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(CreateSequence, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id BIGINT PRIMARY KEY DEFAULT nextval('seq'))", CancellationToken.None);
        await Assert.That(async () => await db.WriteAsync(
            static async (tx, token) =>
            {
                _ = await tx.ExecuteSqlAsync("INSERT INTO items DEFAULT VALUES", token);
                throw new InvalidOperationException("abort");
            },
            CancellationToken.None)).Throws<InvalidOperationException>();
        var rows = await db.ExecuteReturningAsync("INSERT INTO items DEFAULT VALUES RETURNING id", CancellationToken.None);
        await Assert.That(rows[0]["id"]).IsEqualTo(First);
        var stored = await db.Current.QuerySql("SELECT id FROM items", CancellationToken.None).ToSignal().CollectArrayAsync();
        await Assert.That(stored.Length).IsEqualTo(1);
    }
}
