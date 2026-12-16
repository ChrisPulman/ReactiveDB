// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises durable SQL sequence defaults.</summary>
public sealed class SqlSequenceFileTests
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
    private const long Fifth = 18L;

    /// <summary>Expected key.</summary>
    private const long Restart = 100L;

    /// <summary>Expected key.</summary>
    private const long AfterRestart = 103L;

    /// <summary>Expected key.</summary>
    private const long Recovered = 106L;

    /// <summary>Shared SQL statement.</summary>
    private const string CreateTable = "CREATE TABLE items (id BIGINT PRIMARY KEY DEFAULT nextval('seq'), label TEXT)";

    /// <summary>Sequence state and its default survive journal replay, alterations, and checkpoint recovery.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SequenceDefaultSurvivesRecovery() => WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await db.ExecuteSqlAsync("CREATE SEQUENCE seq START 10 INCREMENT 2", token);
            _ = await db.ExecuteSqlAsync(CreateTable, token);
            await AssertInsertAsync(db, "INSERT INTO items (label) VALUES ('first') RETURNING id, label", First, "first");
            await AssertInsertAsync(db, "INSERT INTO items (label) VALUES ('second') RETURNING id, label", Second, "second");
            _ = await db.ExecuteSqlAsync("DELETE FROM items", token);
        }

        await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await AssertInsertAsync(db, "INSERT INTO items (label) VALUES ('replayed') RETURNING id, label", Third, "replayed");
            _ = await db.ExecuteSqlAsync("ALTER TABLE items ADD COLUMN note TEXT", token);
            _ = await db.ExecuteSqlAsync("ALTER TABLE items RENAME TO products", token);
            await AssertInsertAsync(db, "INSERT INTO products (label) VALUES ('altered') RETURNING id, label", Fourth, "altered");
            await db.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await AssertInsertAsync(restored, "INSERT INTO products (label) VALUES ('checkpoint') RETURNING id, label", Fifth, "checkpoint");
    });

    /// <summary>A dropped sequence can be recreated with the same name and a new starting value.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RecreatedSequenceSurvivesRecovery() => WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await db.ExecuteSqlAsync("CREATE SEQUENCE seq START 10 INCREMENT 2", token);
            _ = await db.ExecuteSqlAsync(CreateTable, token);
            await AssertInsertAsync(db, "INSERT INTO items (label) VALUES ('old') RETURNING id, label", First, "old");
            await db.CheckpointAsync(token);
            _ = await db.ExecuteSqlAsync("DROP TABLE items", token);
            _ = await db.ExecuteSqlAsync("DROP SEQUENCE seq", token);
            _ = await db.ExecuteSqlAsync("CREATE SEQUENCE seq START 100 INCREMENT 3", token);
            _ = await db.ExecuteSqlAsync(CreateTable, token);
            await AssertInsertAsync(db, "INSERT INTO items (label) VALUES ('new') RETURNING id, label", Restart, "new");
        }

        await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await AssertInsertAsync(db, "INSERT INTO items (label) VALUES ('replayed') RETURNING id, label", AfterRestart, "replayed");
            await db.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await AssertInsertAsync(restored, "INSERT INTO items (label) VALUES ('checkpoint') RETURNING id, label", Recovered, "checkpoint");
    });

    /// <summary>Inserts a row and checks its generated identifier and data.</summary>
    /// <param name="db">The open database.</param>
    /// <param name="sql">The insert statement.</param>
    /// <param name="id">The expected identifier.</param>
    /// <param name="label">The expected label.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertInsertAsync(DatabaseFile db, string sql, long id, string label)
    {
        var rows = await db.ExecuteReturningAsync(sql, CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(id);
        await Assert.That(rows[0]["label"]).IsEqualTo(label);
    }

    /// <summary>Runs a test with an isolated database path.</summary>
    /// <param name="action">The test action.</param>
    /// <returns>The test task.</returns>
    private static async Task WithPathAsync(Func<string, Task> action)
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        try
        {
            await action(Path.Combine(directory, "database.dbrx"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
