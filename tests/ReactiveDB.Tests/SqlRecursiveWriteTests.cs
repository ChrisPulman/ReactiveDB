// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises recursive common table expressions in write statements.</summary>
public sealed class SqlRecursiveWriteTests
{
    /// <summary>Number of generated rows.</summary>
    private const int Three = 3;

    /// <summary>Amount field.</summary>
    private const string Amount = "amount";

    /// <summary>Second key.</summary>
    private const int Two = 2;

    /// <summary>Fourth key.</summary>
    private const int Four = 4;

    /// <summary>First updated amount.</summary>
    private const int Eleven = 11;

    /// <summary>Second updated amount.</summary>
    private const int TwentyTwo = 22;

    /// <summary>Last amount.</summary>
    private const int Thirty = 30;

    /// <summary>Generates rows from a transaction-local seed and persists both inserts and updates.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task TransactionWritesSurviveReopen()
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "database.dbrx");
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await file.ExecuteSqlAsync("CREATE TABLE seeds (id INT PRIMARY KEY)", CancellationToken.None);
                _ = await file.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, amount INT)", CancellationToken.None);
                var before = file.Current;
                _ = await file.WriteAsync(
                    static async (tx, token) =>
                    {
                        _ = await tx.ExecuteSqlAsync("INSERT INTO seeds VALUES (1)", token);
                        const string insert = "WITH RECURSIVE numbers(n) AS (SELECT id FROM seeds UNION ALL SELECT n + 1 FROM numbers WHERE n < 3) "
                            + "INSERT INTO items SELECT n, n * 10 FROM numbers";
                        await Assert.That(await tx.ExecuteSqlAsync(insert, token)).IsEqualTo((long)Three);
                        const string update = "WITH RECURSIVE numbers(n) AS (SELECT id FROM seeds UNION ALL SELECT n + 1 FROM numbers WHERE n < 2) "
                            + "UPDATE items AS t SET amount = t.amount + n.n FROM numbers AS n WHERE t.id = n.n";
                        await Assert.That(await tx.ExecuteSqlAsync(update, token)).IsEqualTo((long)Two);
                        var local = await tx.QuerySql("SELECT id, amount FROM items ORDER BY id", token).ToArrayAsync(token);
                        await Assert.That(local.Length).IsEqualTo(Three);
                        await Assert.That(local[0][Amount]).IsEqualTo(Eleven);
                        await Assert.That(local[1][Amount]).IsEqualTo(TwentyTwo);
                        await Assert.That(local[2][Amount]).IsEqualTo(Thirty);
                    },
                    CancellationToken.None);
                var oldRows = await before.QuerySql("SELECT id FROM items", CancellationToken.None).ToArrayAsync();
                await Assert.That(oldRows.Length).IsEqualTo(0);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            var rows = await reopened.Current.QuerySql("SELECT id, amount FROM items ORDER BY id", CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(Three);
            await Assert.That(rows[0]["id"]).IsEqualTo(1);
            await Assert.That(rows[0][Amount]).IsEqualTo(Eleven);
            await Assert.That(rows[1]["id"]).IsEqualTo(Two);
            await Assert.That(rows[1][Amount]).IsEqualTo(TwentyTwo);
            await Assert.That(rows[2]["id"]).IsEqualTo(Three);
            await Assert.That(rows[2][Amount]).IsEqualTo(Thirty);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Leaves the transaction unchanged when a generated insert encounters a duplicate key.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DuplicateInsertRollsBackStatement()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY)", CancellationToken.None);
        _ = await db.WriteAsync(
            static async (tx, token) =>
            {
                _ = await tx.ExecuteSqlAsync("INSERT INTO items VALUES (3)", token);
                const string insert = "WITH RECURSIVE numbers(n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM numbers WHERE n < 3) "
                    + "INSERT INTO items SELECT n FROM numbers";
                await Assert.That(async () => await tx.ExecuteSqlAsync(insert, token)).Throws<InvalidOperationException>();
                var local = await tx.QuerySql("SELECT id FROM items ORDER BY id", token).ToArrayAsync(token);
                await Assert.That(local.Length).IsEqualTo(1);
                await Assert.That(local[0]["id"]).IsEqualTo(Three);
                _ = await tx.ExecuteSqlAsync("INSERT INTO items VALUES (4)", token);
            },
            CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT id FROM items ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["id"]).IsEqualTo(Three);
        await Assert.That(rows[1]["id"]).IsEqualTo(Four);
    }
}
