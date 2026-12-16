// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises persistence of tables created through SQL.</summary>
public sealed class SqlCreateJournalTests
{
    /// <summary>First visible text column.</summary>
    private const string Label = "label";

    /// <summary>Fixed-point column.</summary>
    private const string Price = "price";

    /// <summary>Count of identical rows.</summary>
    private const int Two = 2;

    /// <summary>Third key.</summary>
    private const int Three = 3;

    /// <summary>Initial row count.</summary>
    private const int Four = 4;

    /// <summary>Amount after the initial update.</summary>
    private const decimal InitialPrice = 15.25M;

    /// <summary>Amount after reopening.</summary>
    private const decimal UpdatedPrice = 16.75M;

    /// <summary>Amount applied to duplicate rows.</summary>
    private const decimal RepeatedPrice = 4.75M;

    /// <summary>Replays a SQL-created keyed table and restores it from a checkpoint.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CreatedTableSurvivesReplayAndCheckpoint() => WithPathAsync(static async path =>
    {
        long version;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE sales (id INTEGER PRIMARY KEY, label VARCHAR NOT NULL, price DECIMAL(10,2))", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("INSERT INTO sales VALUES (1, 'first', 12.50), (2, 'second', 20.00), (3, 'third', 30.00)", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("UPDATE sales SET label = 'changed', price = 15.25 WHERE id = 1", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("DELETE FROM sales WHERE id = 2", CancellationToken.None);
            version = database.Current.Version;
        }

        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            await Assert.That(database.Current.Version).IsEqualTo(version);
            await AssertSalesAsync(database);
            await Assert.That(await database.ExecuteSqlAsync("INSERT INTO sales VALUES (1, 'duplicate', 1.00) ON CONFLICT DO NOTHING", CancellationToken.None)).IsEqualTo(0L);
            var returned = await database.ExecuteReturningAsync("UPDATE sales SET price = 16.75 WHERE id = 1 RETURNING id, label, price", CancellationToken.None);
            await Assert.That(returned.Count).IsEqualTo(1);
            await Assert.That(returned[0]["id"]).IsEqualTo(1);
            await Assert.That(returned[0][Label]).IsEqualTo("changed");
            await Assert.That(returned[0][Price]).IsEqualTo(UpdatedPrice);
            await database.CheckpointAsync(CancellationToken.None);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        var rows = await restored.Current.QuerySql("SELECT id, label, price FROM sales WHERE id = 1", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsTypeOf<int>();
        await Assert.That(rows[0][Label]).IsTypeOf<string>();
        await Assert.That(rows[0][Price]).IsTypeOf<decimal>();
        await Assert.That(rows[0][Price]).IsEqualTo(UpdatedPrice);
        await Assert.That(await restored.ExecuteSqlAsync("INSERT INTO sales VALUES (1, 'duplicate', 1.00) ON CONFLICT DO NOTHING", CancellationToken.None)).IsEqualTo(0L);
    });

    /// <summary>Replays replacement of a keyed table with a keyless multiset.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReplacedKeylessTablePreservesDuplicatesAndNulls() => WithPathAsync(static async path =>
    {
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE sales (id INTEGER PRIMARY KEY, label VARCHAR NOT NULL, price DECIMAL(10,2))", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("INSERT INTO sales VALUES (1, 'old', 1.00)", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("CREATE OR REPLACE TABLE sales (label VARCHAR, price DECIMAL(10,2))", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("INSERT INTO sales VALUES ('repeat', 2.50), ('repeat', 2.50), (NULL, 3.00), ('remove', NULL)", CancellationToken.None);
        }

        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            var rows = await database.Current.QuerySql("SELECT label, price FROM sales", CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(Four);
            await Assert.That(Count(rows, static row => Equals(row[Label], "repeat"))).IsEqualTo(Two);
            await Assert.That(Count(rows, static row => row[Label] is null)).IsEqualTo(1);
            await Assert.That(Count(rows, static row => row[Price] is null)).IsEqualTo(1);
            await Assert.That(await database.ExecuteSqlAsync("UPDATE sales SET price = 4.75 WHERE label = 'repeat'", CancellationToken.None)).IsEqualTo((long)Two);
            await Assert.That(await database.ExecuteSqlAsync("DELETE FROM sales WHERE label IS NULL", CancellationToken.None)).IsEqualTo(1L);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        var replayed = await restored.Current.QuerySql("SELECT label, price FROM sales", CancellationToken.None).ToArrayAsync();
        await Assert.That(replayed.Length).IsEqualTo(Three);
        await Assert.That(Count(replayed, static row => Equals(row[Label], "repeat") && Equals(row[Price], RepeatedPrice))).IsEqualTo(Two);
        await Assert.That(Count(replayed, static row => Equals(row[Label], "remove") && row[Price] is null)).IsEqualTo(1);
    });

    /// <summary>Rebuilds unique indexes from checkpoints and reapplies stored constraints across journal deltas.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ConstraintRecovery() => WithPathAsync(static async path =>
    {
        const string duplicate = "INSERT INTO inventory VALUES (4, 'taken', 1)";
        const string invalid = "UPDATE inventory SET qty = 0 WHERE id = 1";
        await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await file.ExecuteSqlAsync("CREATE TABLE inventory (id INT PRIMARY KEY, tag TEXT UNIQUE, qty INT CHECK(qty > 0))", CancellationToken.None);
            _ = await file.ExecuteSqlAsync("INSERT INTO inventory VALUES (1,'before',1), (2,'old',2)", CancellationToken.None);
            await file.CheckpointAsync(CancellationToken.None);
            _ = await file.WriteAsync(
                static async (tx, token) =>
                {
                    _ = await tx.ExecuteSqlAsync("UPDATE inventory SET tag = 'taken' WHERE id = 1", token);
                    await Assert.That(async () => await tx.ExecuteSqlAsync(duplicate, token)).Throws<InvalidOperationException>();
                    _ = await tx.ExecuteSqlAsync("DELETE FROM inventory WHERE id = 2", token);
                    _ = await tx.ExecuteSqlAsync("INSERT INTO inventory VALUES (3, 'before', 1)", token);
                },
                CancellationToken.None);
        }

        await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            await Assert.That(async () => await file.ExecuteSqlAsync(duplicate, CancellationToken.None)).Throws<InvalidOperationException>();
            await Assert.That(async () => await file.ExecuteSqlAsync(invalid, CancellationToken.None)).Throws<InvalidOperationException>();
            _ = await file.ExecuteSqlAsync("INSERT INTO inventory VALUES (2, 'old', 1)", CancellationToken.None);
            await file.CheckpointAsync(CancellationToken.None);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await Assert.That(async () => await restored.ExecuteSqlAsync(duplicate, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await restored.ExecuteSqlAsync(invalid, CancellationToken.None)).Throws<InvalidOperationException>();
        var returned = await restored.ExecuteReturningAsync(
            "INSERT INTO inventory VALUES (5,'taken',2) ON CONFLICT(tag) DO UPDATE SET qty = qty + excluded.qty RETURNING id, qty",
            CancellationToken.None);
        await Assert.That(returned[0]["id"]).IsEqualTo(1);
        await Assert.That(returned[0]["qty"]).IsEqualTo(Three);
    });

    /// <summary>Counts rows without assuming an index order.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="rows">Query results.</param>
    /// <param name="predicate">Condition to test.</param>
    /// <returns>Number of matches.</returns>
    private static int Count<T>(T[] rows, Func<T, bool> predicate)
    {
        var count = 0;
        foreach (var row in rows)
        {
            if (predicate(row))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Checks the original rows and their restored SQL types.</summary>
    /// <param name="database">The open database.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertSalesAsync(DatabaseFile database)
    {
        var rows = await database.Current.QuerySql("SELECT id, label, price FROM sales ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["id"]).IsTypeOf<int>();
        await Assert.That(rows[0][Label]).IsTypeOf<string>();
        await Assert.That(rows[0][Price]).IsTypeOf<decimal>();
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0][Label]).IsEqualTo("changed");
        await Assert.That(rows[0][Price]).IsEqualTo(InitialPrice);
        await Assert.That(rows[1]["id"]).IsEqualTo(Three);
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
