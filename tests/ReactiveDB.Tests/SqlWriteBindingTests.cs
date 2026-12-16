// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;

namespace ReactiveDB.Tests;

/// <summary>Validates SQL write schemas, conflict handling and rollback.</summary>
public sealed class SqlWriteBindingTests
{
    /// <summary>Second identifier.</summary>
    private const int Second = 2;

    /// <summary>Optional label in the table definition.</summary>
    private const string Label = "label";

    /// <summary>Register the factory before the columns to exercise immutable composition.</summary>
    private static readonly TableDefinition<int, (int Id, string? Label)> Items =
        new TableDefinition<int, (int Id, string? Label)>("items", static row => row.Id)
            .WithRowFactory(static values => ((int)values["ID"]!, (string?)values[Label]))
            .WithColumn("id", static row => row.Id)
            .WithColumn(Label, static row => row.Label);

    /// <summary>Each subscriber runs one command and receives its own result.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SubscriptionRunsWrite()
    {
        var db = await CreateAsync();
        var before = db.Current;
        var signal = db.ExecuteSqlSignal("INSERT OR IGNORE INTO items (id) VALUES (1)");
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await Assert.That((await signal.CollectArrayAsync())[0]).IsEqualTo(1L);
        await Assert.That((await signal.CollectArrayAsync())[0]).IsEqualTo(0L);
        await Assert.That(async () => await db.ExecuteSqlSignal("INSERT INTO items (id) VALUES (1)").CollectArrayAsync()).Throws<InvalidOperationException>();
    }

    /// <summary>Rejects malformed or ambiguous statements before any commit.</summary>
    /// <param name="sql">Statement to reject.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("DELETE FROM items; DROP TABLE items")]
    [Arguments("DELETE FROM items WHERE")]
    [Arguments("UPDATE items SET label")]
    [Arguments("UPDATE items SET nope = 1")]
    [Arguments("UPDATE items SET label = NULL, LABEL = 'oops'")]
    [Arguments("INSERT INTO items VALUES (1)")]
    [Arguments("INSERT INTO items (id, ID) VALUES (1, 2)")]
    [Arguments("INSERT INTO items (invalid) VALUES (1)")]
    [Arguments("INSERT INTO items BY NAME SELECT j FROM range(0) t(j)")]
    [Arguments("INSERT INTO items SELECT i FROM range(0) t(i)")]
    public async Task RejectsMalformedCommands(string sql)
    {
        var db = await CreateAsync();
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
    }

    /// <summary>Inserts partial rows, ignores duplicates and replaces existing rows.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConflictModes()
    {
        var db = await CreateAsync();
        var inserted = await db.ExecuteSqlAsync("INSERT INTO items (id) VALUES (1)", CancellationToken.None);
        await Assert.That(inserted).IsEqualTo(1L);
        await Assert.That(db.Current.Open(Items).Current.Rows[1].Label).IsNull();
        var ignored = await db.ExecuteSqlAsync("INSERT OR IGNORE INTO items VALUES (1, 'ignored'), (2, 'first'), (2, 'second')", CancellationToken.None);
        await Assert.That(ignored).IsEqualTo(1L);
        var prior = db.Current.Open(Items).Current.Rows;
        await Assert.That(prior[1].Label).IsNull();
        await Assert.That(prior[Second].Label).IsEqualTo("first");
        var replaced = await db.ExecuteSqlAsync("INSERT OR REPLACE INTO items BY NAME SELECT 'next' AS label, 2 AS id;", CancellationToken.None);
        await Assert.That(replaced).IsEqualTo(1L);
        await Assert.That(db.Current.Open(Items).Current.Rows[Second].Label).IsEqualTo("next");
        await Assert.That(prior[Second].Label).IsEqualTo("first");
    }

    /// <summary>Uses a snapshot for self-insertion and recognizes quoted clause text.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SelfInsertAndExpressions()
    {
        var db = await CreateAsync();
        _ = await db.ExecuteSqlAsync("INSERT INTO items BY POSITION VALUES (1, 'old')", CancellationToken.None);
        var count = await db.ExecuteSqlAsync("INSERT INTO items SELECT id + 1 AS id, label FROM items", CancellationToken.None);
        await Assert.That(count).IsEqualTo(1L);
        var updated = await db.ExecuteSqlAsync("UPDATE items SET label = COALESCE(items.label, 'x') || ', WHERE it''s; new' WHERE items.id = 2;", CancellationToken.None);
        await Assert.That(updated).IsEqualTo(1L);
        var rows = db.Current.Open(Items).Current.Rows;
        await Assert.That(rows[1].Label).IsEqualTo("old");
        await Assert.That(rows[Second].Label).IsEqualTo("old, WHERE it's; new");
        var dropped = await db.ExecuteSqlAsync("DROP TABLE ITEMS", CancellationToken.None);
        await Assert.That(dropped).IsEqualTo(0L);
        await Assert.That(() => db.Current.Open(Items)).Throws<KeyNotFoundException>();
    }

    /// <summary>Deletion requires no row constructor. Creation does.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FactoryRequiredOnlyForConstruction()
    {
        var db = new Database();
        var ids = new TableDefinition<int, int>("ids", static n => n).WithColumn("id", static n => n);
        _ = await db.WriteAsync(async (tx, token) => { _ = await tx.Create(ids).InsertAsync([1], token); }, CancellationToken.None);
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO ids VALUES (2)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE ids SET id = 2", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(await db.ExecuteSqlAsync("DELETE FROM ids", CancellationToken.None)).IsEqualTo(1L);
    }

    /// <summary>Creates an empty writable catalog.</summary>
    /// <returns>The database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.WriteAsync(
            static (tx, token) =>
            {
                _ = tx.Create(Items);
                return ValueTask.CompletedTask;
            },
            CancellationToken.None);
        return db;
    }
}
