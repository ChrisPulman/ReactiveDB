// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises persistence and rollback of SQL mutations.</summary>
public sealed class SqlMutationJournalTests
{
    /// <summary>Original second key.</summary>
    private const int Two = 2;

    /// <summary>Original third key.</summary>
    private const int Three = 3;

    /// <summary>Key inserted after reopening.</summary>
    private const int Four = 4;

    /// <summary>Replacement key.</summary>
    private const int Ten = 10;

    /// <summary>Keys retained by savepoint rollback and journal replay.</summary>
    private static readonly int[] RetainedKeys = [1, Three];

    /// <summary>Persisted table with SQL column and row mappings.</summary>
    private static readonly TableDefinition<int, int> Items = new TableDefinition<int, int>("items", static row => row)
        .WithColumn("id", static row => row)
        .WithRowFactory(static values => (int)values["id"]!);

    /// <summary>Keeps typed-table changes made before the savepoint in the journal delta.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SavepointPreservesTypedDelta() => WithPathAsync(static async path =>
    {
        var schema = new DatabaseSchema().Register(Items, StorageJsonContext.Default.Int32Array);
        await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
        {
            _ = await database.WriteAsync(
                static (transaction, token) =>
                {
                    _ = transaction.Create(Items);
                    return ValueTask.CompletedTask;
                },
                CancellationToken.None);
            _ = await database.ExecuteBatchAsync(
                "BEGIN; INSERT INTO items VALUES (1); SAVEPOINT s; INSERT INTO items VALUES (2); ROLLBACK TO s; INSERT INTO items VALUES (3); COMMIT",
                CancellationToken.None);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
        await Assert.That(reopened.Current.Open(Items).Current.Rows.Keys).IsEquivalentTo(RetainedKeys);
    });

    /// <summary>Restores typed-table changes without requiring journal tracking.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SavepointPreservesTypedRows()
    {
        var db = new Database();
        _ = await db.WriteAsync(
            static (transaction, token) =>
            {
                _ = transaction.Create(Items);
                return ValueTask.CompletedTask;
            },
            CancellationToken.None);
        _ = await db.ExecuteBatchAsync(
            "BEGIN; INSERT INTO items VALUES (1); SAVEPOINT s; DELETE FROM items; ROLLBACK TO s; COMMIT",
            CancellationToken.None);
        var rows = db.Current.Open(Items).Current.Rows;
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows.ContainsKey(1)).IsTrue();
    }

    /// <summary>Replays SQL inserts, updates including a primary key move, and deletes.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MutationsSurviveJournalReplay() => WithPathAsync(static async path =>
    {
        var schema = new DatabaseSchema().Register(Items, StorageJsonContext.Default.Int32Array);
        long version;
        await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
        {
            _ = await database.WriteAsync(
                static (transaction, token) =>
                {
                    _ = transaction.Create(Items);
                    return ValueTask.CompletedTask;
                },
                CancellationToken.None);
            await Assert.That(await database.ExecuteSqlAsync("INSERT INTO items (id) VALUES (1), (2), (3)", CancellationToken.None)).IsEqualTo((long)Three);
            await Assert.That(await database.ExecuteSqlAsync("UPDATE items SET id = 10 WHERE id = 1", CancellationToken.None)).IsEqualTo(1L);
            await Assert.That(await database.ExecuteSqlAsync("DELETE FROM items WHERE id = 2", CancellationToken.None)).IsEqualTo(1L);
            version = database.Current.Version;
            await Assert.That(File.Exists(Path.Combine($"{path}.wal", $"{version:D20}.wal"))).IsTrue();
        }

        await using var restored = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
        var rows = restored.Current.Open(Items).Current.Rows;
        await Assert.That(restored.Current.Version).IsEqualTo(version);
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(rows.ContainsKey(1)).IsFalse();
        await Assert.That(rows.ContainsKey(Two)).IsFalse();
        await Assert.That(rows[Three]).IsEqualTo(Three);
        await Assert.That(rows[Ten]).IsEqualTo(Ten);
    });

    /// <summary>Persists returning mutations executed directly and inside a transaction.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReturningMutationsSurviveJournalReplay() => WithPathAsync(static async path =>
    {
        var schema = new DatabaseSchema().Register(Items, StorageJsonContext.Default.Int32Array);
        long version;
        await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
        {
            _ = await database.WriteAsync(
                static (transaction, token) =>
                {
                    _ = transaction.Create(Items);
                    return ValueTask.CompletedTask;
                },
                CancellationToken.None);

            await AssertReturnedIdAsync(await database.ExecuteReturningAsync("INSERT INTO items (id) VALUES (1) RETURNING id", CancellationToken.None), 1);
            await AssertReturnedIdAsync(await database.ExecuteReturningAsync("INSERT INTO items (id) VALUES (2) RETURNING id", CancellationToken.None), Two);
            await AssertReturnedIdAsync(await database.ExecuteReturningAsync("UPDATE items SET id = 10 WHERE id = 1 RETURNING id", CancellationToken.None), Ten);
            await AssertReturnedIdAsync(await database.ExecuteReturningAsync("DELETE FROM items WHERE id = 2 RETURNING id", CancellationToken.None), Two);

            _ = await database.WriteAsync(
                static async (transaction, token) =>
                {
                    await AssertReturnedIdAsync(await transaction.ExecuteReturningAsync("INSERT INTO items (id) VALUES (2) RETURNING id", token), Two);
                    await AssertReturnedIdAsync(await transaction.ExecuteReturningAsync("UPDATE items SET id = 3 WHERE id = 2 RETURNING id", token), Three);
                    await AssertReturnedIdAsync(await transaction.ExecuteReturningAsync("DELETE FROM items WHERE id = 3 RETURNING id", token), Three);
                    await AssertReturnedIdAsync(await transaction.ExecuteReturningAsync("INSERT INTO items (id) VALUES (4) RETURNING id", token), Four);
                },
                CancellationToken.None);
            version = database.Current.Version;
            await Assert.That(File.Exists(Path.Combine($"{path}.wal", $"{version:D20}.wal"))).IsTrue();
        }

        await using var restored = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
        var rows = restored.Current.Open(Items).Current.Rows;
        await Assert.That(restored.Current.Version).IsEqualTo(version);
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(rows[Four]).IsEqualTo(Four);
        await Assert.That(rows[Ten]).IsEqualTo(Ten);
        await Assert.That(rows.ContainsKey(1)).IsFalse();
        await Assert.That(rows.ContainsKey(Two)).IsFalse();
        await Assert.That(rows.ContainsKey(Three)).IsFalse();
    });

    /// <summary>Replays conflict updates and ignored inserts from the journal.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ConflictActionsSurviveJournalReplay() => WithPathAsync(static async path =>
    {
        var schema = new DatabaseSchema().Register(Items, StorageJsonContext.Default.Int32Array);
        long version;
        await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
        {
            _ = await database.WriteAsync(
                static (transaction, token) =>
                {
                    _ = transaction.Create(Items);
                    return ValueTask.CompletedTask;
                },
                CancellationToken.None);
            _ = await database.ExecuteSqlAsync("INSERT INTO items (id) VALUES (1)", CancellationToken.None);
            await Assert.That(await database.ExecuteSqlAsync("INSERT INTO items (id) VALUES (1) ON CONFLICT DO UPDATE SET id = excluded.id + 9", CancellationToken.None)).IsEqualTo(1L);
            await Assert.That(await database.ExecuteSqlAsync("INSERT INTO items (id) VALUES (10), (2) ON CONFLICT DO NOTHING", CancellationToken.None)).IsEqualTo(1L);
            version = database.Current.Version;
        }

        await using var restored = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
        var rows = restored.Current.Open(Items).Current.Rows;
        await Assert.That(restored.Current.Version).IsEqualTo(version);
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(rows.ContainsKey(1)).IsFalse();
        await Assert.That(rows[Two]).IsEqualTo(Two);
        await Assert.That(rows[Ten]).IsEqualTo(Ten);
    });

    /// <summary>Rolls back staged SQL mutations and permits subsequent writes after reopening.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RolledBackMutationsStayAbsentAfterReopen() => WithPathAsync(static async path =>
    {
        var schema = new DatabaseSchema().Register(Items, StorageJsonContext.Default.Int32Array);
        long version;
        await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
        {
            _ = await database.WriteAsync(
                static (transaction, token) =>
                {
                    _ = transaction.Create(Items);
                    return ValueTask.CompletedTask;
                },
                CancellationToken.None);
            _ = await database.ExecuteSqlAsync("INSERT INTO items (id) VALUES (1), (2)", CancellationToken.None);
            version = database.Current.Version;
            await Assert.That(async () => await database.WriteAsync(
                static async (transaction, token) =>
                {
                    _ = await transaction.ExecuteSqlAsync("UPDATE items SET id = 10 WHERE id = 1", token);
                    _ = await transaction.ExecuteSqlAsync("DELETE FROM items WHERE id = 2", token);
                    _ = await transaction.ExecuteSqlAsync("INSERT INTO items (id) VALUES (3)", token);
                    throw new InvalidOperationException("Rollback test");
                },
                CancellationToken.None)).Throws<InvalidOperationException>();
            await Assert.That(database.Current.Version).IsEqualTo(version);
        }

        await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
        {
            var rows = database.Current.Open(Items).Current.Rows;
            await Assert.That(database.Current.Version).IsEqualTo(version);
            await Assert.That(rows.Count).IsEqualTo(Two);
            await Assert.That(rows[1]).IsEqualTo(1);
            await Assert.That(rows[Two]).IsEqualTo(Two);
            await Assert.That(rows.ContainsKey(Three)).IsFalse();
            await Assert.That(rows.ContainsKey(Ten)).IsFalse();
            _ = await database.WriteAsync(
                static async (transaction, token) =>
                {
                    await Assert.That(await transaction.ExecuteSqlAsync("INSERT INTO items (id) VALUES (4)", token)).IsEqualTo(1L);
                },
                CancellationToken.None);
            version = database.Current.Version;
        }

        await using var restored = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
        await Assert.That(restored.Current.Version).IsEqualTo(version);
        await Assert.That(restored.Current.Open(Items).Current.Rows.Count).IsEqualTo(Three);
        await Assert.That(restored.Current.Open(Items).Current.Rows[Four]).IsEqualTo(Four);
    });

    /// <summary>Checks the single row returned by a mutation.</summary>
    /// <param name="rows">The returned rows.</param>
    /// <param name="expected">The expected identifier.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertReturnedIdAsync(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, int expected)
    {
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(Convert.ToInt32(rows[0]["id"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(expected);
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
