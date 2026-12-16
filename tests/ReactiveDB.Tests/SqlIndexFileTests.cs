// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises recovery of standalone SQL indexes.</summary>
public sealed class SqlIndexFileTests
{
    /// <summary>Expected pair size.</summary>
    private const int Pair = 2;

    /// <summary>New identity after an indexed insert.</summary>
    private const int Third = 3;

    /// <summary>New identity after dropping indexes.</summary>
    private const int Fourth = 4;

    /// <summary>Restores indexes through journal replay and checkpoints, including mutations and drops.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public async Task IndexesSurviveReplayCheckpointMutationsAndDrops()
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "database.dbrx");
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, code INT, category INT)", CancellationToken.None);
                _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1, 10, 10)", CancellationToken.None);
                _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (2, 20, 20)", CancellationToken.None);
                _ = await database.ExecuteSqlAsync("CREATE UNIQUE INDEX ix_code ON items (code)", CancellationToken.None);
                _ = await database.ExecuteSqlAsync("CREATE INDEX ix_category ON items (category)", CancellationToken.None);
            }

            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO items VALUES (3, 10, 30)", CancellationToken.None)).Throws<InvalidOperationException>();
                var rows = await database.Current.QuerySql("SELECT id FROM items WHERE category = 10", CancellationToken.None).ToArrayAsync();
                await Assert.That(rows.Length).IsEqualTo(1);
                await Assert.That(rows[0]["id"]).IsEqualTo(1);
                await database.CheckpointAsync(CancellationToken.None);
            }

            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await Assert.That(async () => await database.ExecuteSqlAsync("UPDATE items SET code = 10 WHERE id = 2", CancellationToken.None)).Throws<InvalidOperationException>();
                _ = await database.ExecuteSqlAsync("UPDATE items SET code = 11, category = 20 WHERE id = 1", CancellationToken.None);
                _ = await database.ExecuteSqlAsync("DELETE FROM items WHERE id = 2", CancellationToken.None);
                _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (3, 30, 20)", CancellationToken.None);
            }

            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO items VALUES (4, 11, 30)", CancellationToken.None)).Throws<InvalidOperationException>();
                var oldCategory = await database.Current.QuerySql("SELECT id FROM items WHERE category = 10", CancellationToken.None).ToArrayAsync();
                await Assert.That(oldCategory.Length).IsEqualTo(0);
                var rows = await database.Current.QuerySql("SELECT id FROM items WHERE category = 20 ORDER BY id", CancellationToken.None).ToArrayAsync();
                await Assert.That(rows.Length).IsEqualTo(Pair);
                await Assert.That(rows[0]["id"]).IsEqualTo(1);
                await Assert.That(rows[1]["id"]).IsEqualTo(Third);
                var code = await database.Current.QuerySql("SELECT id FROM items WHERE code = 11", CancellationToken.None).ToArrayAsync();
                await Assert.That(code.Length).IsEqualTo(1);
                await Assert.That(code[0]["id"]).IsEqualTo(1);
                _ = await database.ExecuteSqlAsync("DROP INDEX ix_code", CancellationToken.None);
                _ = await database.ExecuteSqlAsync("DROP INDEX ix_category", CancellationToken.None);
            }

            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await Assert.That(await database.ExecuteSqlAsync("INSERT INTO items VALUES (4, 11, 20)", CancellationToken.None)).IsEqualTo(1L);
                await database.CheckpointAsync(CancellationToken.None);
            }

            await VerifyDropAsync(path);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Verifies duplicate keys after a checkpoint without indexes.</summary>
    /// <param name="path">Stored file.</param>
    /// <returns>The test task.</returns>
    private static async Task VerifyDropAsync(string path)
    {
        await using var restored = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        var rows = await restored.Current.QuerySql("SELECT id FROM items WHERE code = 11 ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Pair);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[1]["id"]).IsEqualTo(Fourth);
    }
}
