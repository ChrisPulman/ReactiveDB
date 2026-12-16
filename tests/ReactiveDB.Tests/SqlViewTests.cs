// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises SQL views in queries and writes.</summary>
public sealed class SqlViewTests
{
    /// <summary>Reusable view query.</summary>
    private const string ReadSelected = "SELECT id FROM selected";

    /// <summary>Highest score in the join.</summary>
    private const int Highest = 20;

    /// <summary>Expected number of rows in a two-row result.</summary>
    private const int Two = 2;

    /// <summary>Checks creation modes and dropping views.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CreateReplaceAndDrop()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT, label TEXT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'first'), (2, 'second')", CancellationToken.None);
        const string create = "CREATE VIEW selected AS SELECT id FROM items WHERE id = 1";
        await Assert.That(await db.ExecuteSqlAsync(create, CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(async () => await db.ExecuteSqlAsync(create, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(await db.ExecuteSqlAsync("CREATE VIEW IF NOT EXISTS selected AS SELECT id FROM items WHERE id = 2", CancellationToken.None)).IsEqualTo(0L);
        var original = await db.Current.QuerySql(ReadSelected, CancellationToken.None).ToArrayAsync();
        await Assert.That(original.Length).IsEqualTo(1);
        await Assert.That(original[0]["id"]).IsEqualTo(1);
        await Assert.That(await db.ExecuteSqlAsync("CREATE OR REPLACE VIEW selected AS SELECT label FROM items WHERE id = 2", CancellationToken.None)).IsEqualTo(0L);
        var replaced = await db.Current.QuerySql("SELECT label FROM selected", CancellationToken.None).ToArrayAsync();
        await Assert.That(replaced.Length).IsEqualTo(1);
        await Assert.That(replaced[0]["label"]).IsEqualTo("second");
        await Assert.That(await db.ExecuteSqlAsync("DROP VIEW selected", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(await db.ExecuteSqlAsync("DROP VIEW IF EXISTS selected", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(async () => await db.ExecuteSqlAsync("DROP VIEW selected", CancellationToken.None)).Throws<KeyNotFoundException>();
    }

    /// <summary>Combines projected names, joins and nested view references.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NestedViewsAndJoins()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE people (id INT, name TEXT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE TABLE scores (person_id INT, score INT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO people VALUES (1, 'Ada'), (2, 'Grace')", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO scores VALUES (1, 10), (2, 20)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE VIEW named AS SELECT id AS person_id, name AS person_name FROM people", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE VIEW results AS SELECT n.person_name, s.score AS points FROM named n JOIN scores s ON n.person_id = s.person_id", CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT person_name, points FROM results WHERE points > 10", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["person_name"]).IsEqualTo("Grace");
        await Assert.That(rows[0]["points"]).IsEqualTo(Highest);
    }

    /// <summary>Snapshots retain both view definitions and underlying table rows.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SnapshotRetainsDefinitionAndRows()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE VIEW selected AS SELECT id FROM items", CancellationToken.None);
        var snapshot = db.Current;
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (2)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE OR REPLACE VIEW selected AS SELECT id FROM items WHERE id = 2", CancellationToken.None);
        var oldRows = await snapshot.QuerySql(ReadSelected, CancellationToken.None).ToArrayAsync();
        var newRows = await db.Current.QuerySql(ReadSelected, CancellationToken.None).ToArrayAsync();
        await Assert.That(oldRows.Length).IsEqualTo(1);
        await Assert.That(oldRows[0]["id"]).IsEqualTo(1);
        await Assert.That(newRows.Length).IsEqualTo(1);
        await Assert.That(newRows[0]["id"]).IsEqualTo(Two);
    }

    /// <summary>Reads staged rows through views for table creation and insertion.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task StagedWritesAndQueryDrivenWrites()
    {
        var db = new Database();
        _ = await db.WriteAsync(
            static async (tx, token) =>
            {
                _ = await tx.ExecuteSqlAsync("CREATE TABLE source (id INT)", token);
                _ = await tx.ExecuteSqlAsync("CREATE TABLE destination (id INT)", token);
                _ = await tx.ExecuteSqlAsync("CREATE VIEW source_view AS SELECT id FROM source", token);
                _ = await tx.ExecuteSqlAsync("INSERT INTO source VALUES (1), (2)", token);
                await Assert.That(await tx.ExecuteSqlAsync("CREATE TABLE copied AS SELECT id FROM source_view", token)).IsEqualTo((long)Two);
                await Assert.That(await tx.ExecuteSqlAsync("INSERT INTO destination SELECT id FROM source_view", token)).IsEqualTo((long)Two);
            },
            CancellationToken.None);

        var copied = await db.Current.QuerySql("SELECT id FROM copied ORDER BY id", CancellationToken.None).ToArrayAsync();
        var inserted = await db.Current.QuerySql("SELECT id FROM destination ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(copied.Length).IsEqualTo(Two);
        await Assert.That(copied[0]["id"]).IsEqualTo(1);
        await Assert.That(copied[1]["id"]).IsEqualTo(Two);
        await Assert.That(inserted.Length).IsEqualTo(Two);
        await Assert.That(inserted[0]["id"]).IsEqualTo(1);
        await Assert.That(inserted[1]["id"]).IsEqualTo(Two);
    }
}
