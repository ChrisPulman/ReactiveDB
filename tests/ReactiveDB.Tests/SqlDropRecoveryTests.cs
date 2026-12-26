// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>DDL-10 dependency removal, snapshot isolation and durable recovery.</summary>
public sealed class SqlDropRecoveryTests
{
    /// <summary>Memory budget for snapshot reads.</summary>
    private const string SetBudget = "SET query_memory_bytes = 65536";

    /// <summary>A base relation, nested views, dependent table macro and independent table.</summary>
    private const string Setup = "CREATE TABLE source (id INTEGER); INSERT INTO source VALUES (7); "
        + "CREATE VIEW vbase AS SELECT * FROM source; CREATE VIEW nested AS SELECT * FROM vbase; "
        + "CREATE MACRO dependent() AS TABLE SELECT * FROM vbase; "
        + "CREATE TABLE kept (id INTEGER); INSERT INTO kept VALUES (9)";

    /// <summary>Default and explicit restrictions preserve the entire dependency graph and version.</summary>
    /// <param name="drop">Restricted drop statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DROP TABLE source")]
    [Arguments("DROP TABLE source RESTRICT")]
    [Arguments("DROP VIEW vbase")]
    [Arguments("DROP VIEW vbase RESTRICT")]
    public async Task RestrictPreservesDependenciesAndVersion(string drop)
    {
        var database = new Database();
        _ = await database.ExecuteBatchAsync(Setup, CancellationToken.None);
        var version = database.Current.Version;
        await Assert.That(async () => await database.ExecuteSqlAsync(drop, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(database.Current.Version).IsEqualTo(version);
        await VerifyPresentAsync(database.Current);
    }

    /// <summary>Cascade publishes one version while an earlier snapshot retains all definitions and rows.</summary>
    /// <param name="drop">Cascading drop statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DROP TABLE source CASCADE")]
    [Arguments("DROP VIEW vbase CASCADE")]
    public async Task CascadePublishesOnceAndRetainedSnapshotRemainsReadable(string drop)
    {
        var database = new Database();
        _ = await database.ExecuteBatchAsync(Setup, CancellationToken.None);
        var retained = database.Current;
        _ = await database.ExecuteSqlAsync(drop, CancellationToken.None);
        await Assert.That(database.Current.Version).IsEqualTo(retained.Version + 1);
        await VerifyRemovedAsync(database.Current);
        await VerifyPresentAsync(retained);
    }

    /// <summary>Cascaded views and table macros stay removed after journal replay and checkpoint recovery.</summary>
    /// <param name="checkpoint">Whether to write a checkpoint.</param>
    /// <param name="drop">Cascading drop statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, "DROP TABLE source CASCADE")]
    [Arguments(true, "DROP TABLE source CASCADE")]
    [Arguments(false, "DROP VIEW vbase CASCADE")]
    [Arguments(true, "DROP VIEW vbase CASCADE")]
    public async Task CascadeSurvivesJournalAndCheckpoint(bool checkpoint, string drop)
    {
        using var root = new TransferRoot();
        var path = root.Combine("drop.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteBatchAsync(Setup, token);
            _ = await database.ExecuteSqlAsync(drop, token);
            await VerifyRemovedAsync(database.Current);
            if (checkpoint)
            {
                await database.CheckpointAsync(token);
            }
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyRemovedAsync(restored.Current);
        if (drop.StartsWith("DROP VIEW", StringComparison.Ordinal))
        {
            await Assert.That(await ReadAsync(restored.Current, "SELECT id FROM source")).IsEqualTo("7");
        }
        else
        {
            await Assert.That(async () => await ReadAsync(restored.Current, "SELECT id FROM source")).Throws<KeyNotFoundException>();
        }
    }

    /// <summary>Cross-call connection rollback restores a cascaded graph without publishing a version.</summary>
    /// <param name="drop">Cascading drop statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DROP TABLE source CASCADE")]
    [Arguments("DROP VIEW vbase CASCADE")]
    public async Task ConnectionRollbackRestoresCascadeAcrossCalls(string drop)
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteBatchAsync(Setup, token);
        var version = database.Current.Version;
        await using var connection = new DatabaseConnection(database);
        _ = await connection.ExecuteSqlAsync("BEGIN", token);
        _ = await connection.ExecuteSqlAsync(drop, token);
        const int original = 7;
        var counts = connection.QuerySql("SELECT count(*) AS n FROM information_schema.tables WHERE table_name IN ('vbase', 'nested')", token);
        await Assert.That((await counts.SingleAsync())["n"]).IsEqualTo(0L);
        await VerifyPresentAsync(database.Current);
        _ = await connection.ExecuteSqlAsync("ROLLBACK", token);
        await Assert.That(connection.InTransaction).IsFalse();
        await Assert.That(database.Current.Version).IsEqualTo(version);
        await VerifyPresentAsync(database.Current);
        await Assert.That((await connection.QuerySql("SELECT id FROM dependent()", token).SingleAsync())["id"]).IsEqualTo(original);
    }

    /// <summary>A partially consumed ordered view remains readable across publication and disposal.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrderedReaderRetainsDroppedView()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("RESET query_spill_directory", token);
        _ = await database.ExecuteBatchAsync(
            """
            CREATE TABLE items (id INTEGER);
            INSERT INTO items VALUES (1), (2), (3);
            CREATE VIEW ordered_items AS SELECT * FROM items
            """, token);
        _ = await database.ExecuteSqlAsync(SetBudget, token);
        const string query = "SELECT random() AS value FROM ordered_items ORDER BY value, id";
        var before = database.Current;
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        await using (var rows = before.QuerySql(query, statement.Token).GetAsyncEnumerator(consumer.Token))
        {
            await Assert.That(await rows.MoveNextAsync()).IsTrue();
            var first = (double)rows.Current["value"]!;
            _ = await database.ExecuteSqlAsync("DROP TABLE items CASCADE", token);
            await Assert.That(await rows.MoveNextAsync()).IsTrue();
            await Assert.That((double)rows.Current["value"]! >= first).IsTrue();
        }

        await Assert.That(async () => await ReadAsync(database.Current, query)).Throws<KeyNotFoundException>();
        _ = await database.ExecuteSqlAsync("SET query_memory_bytes = 1", token);
        await Assert.That(async () => await ReadAsync(before, query)).Throws<InvalidOperationException>();
        _ = await database.ExecuteSqlAsync(SetBudget, token);
        await Assert.That(await ReadAsync(before, "SELECT id FROM ordered_items ORDER BY id")).IsEqualTo("1,2,3");
    }

    /// <summary>Failed restricted drops preserve a view's setting lookups and their diagnostics.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RestrictPreservesSettingLookups()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteBatchAsync(
            """
            CREATE TABLE names (setting TEXT);
            CREATE VIEW effective AS SELECT * FROM names
            """, token);
        _ = await db.ExecuteSqlAsync(SetBudget, token);
        await Assert.That(async () => await db.ExecuteSqlAsync("DROP TABLE names RESTRICT", token)).Throws<InvalidOperationException>();
        const string query = "SELECT current_setting(setting) AS value FROM effective";
        foreach (var name in new[] { "query_memory_bytex", "query_spill_bytex", "query_spill_directorx", "other_memory_bytes", "other_spill_bytes" })
        {
            _ = await db.ExecuteSqlAsync($"INSERT INTO names VALUES ('{name}')", token);
            await Assert.That(async () => await ReadAsync(db.Current, query)).Throws<KeyNotFoundException>();
            _ = await db.ExecuteSqlAsync("DELETE FROM names", token);
        }

        _ = await db.ExecuteSqlAsync("INSERT INTO names VALUES ('query_memory_bytes')", token);
        await Assert.That(await ReadAsync(db.Current, query)).IsEqualTo("65536");
    }

    /// <summary>Checks the intact graph.</summary>
    /// <param name="snapshot">Snapshot to inspect.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyPresentAsync(DatabaseSnapshot snapshot)
    {
        await Assert.That(await ReadAsync(snapshot, "SELECT id FROM nested")).IsEqualTo("7");
        await Assert.That(await ReadAsync(snapshot, "SELECT id FROM dependent()")).IsEqualTo("7");
        await Assert.That(await ReadAsync(snapshot, "SELECT id FROM kept")).IsEqualTo("9");
    }

    /// <summary>Checks transitive removal and preservation of an unrelated table.</summary>
    /// <param name="snapshot">Snapshot to inspect.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyRemovedAsync(DatabaseSnapshot snapshot)
    {
        await Assert.That(await ReadAsync(snapshot, "SELECT count(*) FROM information_schema.tables WHERE table_name IN ('vbase', 'nested')")).IsEqualTo("0");
        await Assert.That(snapshot.Definitions.Macros.ContainsKey(SqlSchemaNames.Key("main", "dependent"))).IsFalse();
        await Assert.That(async () => await ReadAsync(snapshot, "SELECT id FROM nested")).Throws<KeyNotFoundException>();
        await Assert.That(await ReadAsync(snapshot, "SELECT id FROM kept")).IsEqualTo("9");
    }
}
