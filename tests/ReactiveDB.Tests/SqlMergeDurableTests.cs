// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises MERGE persistence and statement atomicity.</summary>
public sealed class SqlMergeDurableTests
{
    /// <summary>Source table definition.</summary>
    private const string CreateChanges = "CREATE TABLE changes (id INT, qty INT)";

    /// <summary>Updates matching targets and inserts unmatched source rows.</summary>
    private const string Merge = "MERGE INTO items t USING changes s ON t.id = s.id "
        + "WHEN MATCHED THEN UPDATE SET qty = s.qty "
        + "WHEN NOT MATCHED THEN INSERT (id, qty) VALUES (s.id, s.qty)";

    /// <summary>Expected row count and second key.</summary>
    private const int Two = 2;

    /// <summary>Original quantity.</summary>
    private const int Ten = 10;

    /// <summary>Updated quantity.</summary>
    private const int Twenty = 20;

    /// <summary>Inserted quantity.</summary>
    private const int Thirty = 30;

    /// <summary>Returns changed rows and restores them from both the journal and checkpoint.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MergeReturningSurvivesReopen() => WithPathAsync(static async path =>
    {
        await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await file.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, qty INT UNIQUE)", CancellationToken.None);
            _ = await file.ExecuteSqlAsync(CreateChanges, CancellationToken.None);
            _ = await file.ExecuteSqlAsync("INSERT INTO items VALUES (1, 10)", CancellationToken.None);
            _ = await file.ExecuteSqlAsync("INSERT INTO changes VALUES (1, 20), (2, 30)", CancellationToken.None);
            var returned = await file.ExecuteReturningAsync($"{Merge} RETURNING id, qty", CancellationToken.None);
            await Assert.That(returned.Count).IsEqualTo(Two);
            var updated = false;
            var inserted = false;
            foreach (var row in returned)
            {
                updated |= Equals(row["id"], 1) && Equals(row["qty"], Twenty);
                inserted |= Equals(row["id"], Two) && Equals(row["qty"], Thirty);
            }

            await Assert.That(updated).IsTrue();
            await Assert.That(inserted).IsTrue();
        }

        await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            await AssertRowsAsync(file, Twenty, Two, Thirty);
            await Assert.That(async () => await file.ExecuteSqlAsync("INSERT INTO items VALUES (3, 30)", CancellationToken.None))
                .Throws<InvalidOperationException>();
            await file.CheckpointAsync(CancellationToken.None);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await AssertRowsAsync(restored, Twenty, Two, Thirty);
    });

    /// <summary>A failed merge rolls back its own updates and inserts while the surrounding transaction continues.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DuplicateInsertsRollBackStatementInTransaction() => WithPathAsync(static async path =>
    {
        await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await file.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, qty INT)", CancellationToken.None);
            _ = await file.ExecuteSqlAsync(CreateChanges, CancellationToken.None);
            _ = await file.ExecuteSqlAsync("INSERT INTO items VALUES (1, 10)", CancellationToken.None);
            _ = await file.ExecuteSqlAsync("INSERT INTO changes VALUES (1, 20), (2, 30), (2, 40)", CancellationToken.None);
            _ = await file.WriteAsync(
                static async (tx, token) =>
                {
                    _ = await tx.ExecuteSqlAsync("INSERT INTO items VALUES (3, 30)", token);
                    await Assert.That(async () => await tx.ExecuteSqlAsync(Merge, token)).Throws<InvalidOperationException>();
                    _ = await tx.ExecuteSqlAsync("UPDATE items SET qty = 40 WHERE id = 3", token);
                },
                CancellationToken.None);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        const int three = 3;
        const int forty = 40;
        await AssertRowsAsync(restored, Ten, three, forty);
    });

    /// <summary>A unique conflict in a matched update leaves every target row unchanged.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UniqueConflictRollsBackMerge() => WithPathAsync(static async path =>
    {
        await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await file.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, qty INT UNIQUE)", CancellationToken.None);
            _ = await file.ExecuteSqlAsync(CreateChanges, CancellationToken.None);
            _ = await file.ExecuteSqlAsync("INSERT INTO items VALUES (1, 10), (2, 20)", CancellationToken.None);
            _ = await file.ExecuteSqlAsync("INSERT INTO changes VALUES (1, 20), (3, 30)", CancellationToken.None);
            await Assert.That(async () => await file.ExecuteSqlAsync(Merge, CancellationToken.None)).Throws<InvalidOperationException>();
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await AssertRowsAsync(restored, Ten, Two, Twenty);
    });

    /// <summary>Checks both rows after reopening.</summary>
    /// <param name="file">The reopened file.</param>
    /// <param name="firstQty">Quantity of the first row.</param>
    /// <param name="secondId">Identifier of the second row.</param>
    /// <param name="secondQty">Quantity of the second row.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertRowsAsync(DatabaseFile file, int firstQty, int secondId, int secondQty)
    {
        var rows = await file.Current.QuerySql("SELECT id, qty FROM items ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0]["qty"]).IsEqualTo(firstQty);
        await Assert.That(rows[1]["id"]).IsEqualTo(secondId);
        await Assert.That(rows[1]["qty"]).IsEqualTo(secondQty);
    }

    /// <summary>Runs an action with an isolated file path.</summary>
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
