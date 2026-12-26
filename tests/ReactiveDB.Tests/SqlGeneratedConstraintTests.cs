// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks constraints and indexes against generated logical values.</summary>
public sealed class SqlGeneratedConstraintTests
{
    /// <summary>Unique generated values reject inserts and updates atomically.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task UniqueValuesFollowBaseUpdates()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, amount INTEGER, computed INTEGER GENERATED ALWAYS AS (amount + 1) VIRTUAL UNIQUE)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items (id, amount) VALUES (1, 1), (2, 2)", token);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO items (id, amount) VALUES (3, 1)", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE items SET amount = 1 WHERE id = 2", token)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        _ = await db.ExecuteSqlAsync("UPDATE items SET amount = 3 WHERE id = 2", token);
        var rows = await db.Current.QuerySql("SELECT computed FROM items WHERE id = 2", token).ToArrayAsync(token);
        const int expected = 4;
        await Assert.That(rows[0]["computed"]).IsEqualTo(expected);
    }

    /// <summary>Checks and nullability see computed values before a statement publishes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CheckAndNullabilityUseGeneratedValues()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, amount INTEGER, computed INTEGER GENERATED ALWAYS AS (amount + 1) VIRTUAL NOT NULL, CHECK (computed > 0))", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items (id, amount) VALUES (1, 0)", token);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO items (id, amount) VALUES (2, -1)", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO items (id, amount) VALUES (2, NULL)", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE items SET amount = -1", token)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        var rows = await db.Current.QuerySql("SELECT computed FROM items", token).ToArrayAsync(token);
        await Assert.That(rows[0]["computed"]).IsEqualTo(1);
    }

    /// <summary>Standalone generated indexes refresh after updates and reject conflicting builds.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task StandaloneIndexTracksGeneratedKeys()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, amount INTEGER, computed INTEGER GENERATED ALWAYS AS (amount + 1) VIRTUAL)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items (id, amount) VALUES (1, 1), (2, 1)", token);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("CREATE UNIQUE INDEX generated_key ON items (computed)", token)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        _ = await db.ExecuteSqlAsync("UPDATE items SET amount = 2 WHERE id = 2", token);
        _ = await db.ExecuteSqlAsync("CREATE UNIQUE INDEX generated_key ON items (computed)", token);
        _ = await db.ExecuteSqlAsync("UPDATE items SET amount = 3 WHERE id = 2", token);
        var oldRows = await db.Current.QuerySql("SELECT id FROM items WHERE computed = 3", token).ToArrayAsync(token);
        var newRows = await db.Current.QuerySql("SELECT id FROM items WHERE computed = 4", token).ToArrayAsync(token);
        await Assert.That(oldRows.Length).IsEqualTo(0);
        await Assert.That(newRows.Length).IsEqualTo(1);
        const int second = 2;
        await Assert.That(newRows[0]["id"]).IsEqualTo(second);
        before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO items (id, amount) VALUES (3, 3)", token)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
    }
}
