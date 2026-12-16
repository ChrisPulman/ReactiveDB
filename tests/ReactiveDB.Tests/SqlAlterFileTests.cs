// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises persistence of SQL table alterations.</summary>
public sealed class SqlAlterFileTests
{
    /// <summary>Second product identifier.</summary>
    private const int Second = 2;

    /// <summary>Expected row count.</summary>
    private const int Count = 3;

    /// <summary>Quantity field.</summary>
    private const string Quantity = "quantity";

    /// <summary>Declared default.</summary>
    private const int Backfill = 7;

    /// <summary>Explicit quantity.</summary>
    private const int Explicit = 9;

    /// <summary>Updated product code.</summary>
    private const int Updated = 11;

    /// <summary>Named keys remain addressable after a column rename and checkpoint.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NamedKeys() => WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INT, code TEXT)", token);
            _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1,'a')", token);
            _ = await db.ExecuteSqlAsync("ALTER TABLE t ADD CONSTRAINT by_id PRIMARY KEY(id)", token);
            _ = await db.ExecuteSqlAsync("ALTER TABLE t ADD CONSTRAINT by_code UNIQUE(code)", token);
            _ = await db.ExecuteSqlAsync("ALTER TABLE t RENAME COLUMN code TO sku", token);
            await db.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(async () => await restored.ExecuteSqlAsync("ALTER TABLE t ADD CONSTRAINT BY_CODE UNIQUE(id)", token)).Throws<FormatException>();
        await Assert.That(async () => await restored.ExecuteSqlAsync("ALTER TABLE t DROP CONSTRAINT absent", token)).Throws<FormatException>();
        _ = await restored.ExecuteSqlAsync("ALTER TABLE t DROP CONSTRAINT IF EXISTS absent", token);
        const string duplicate = "INSERT INTO t VALUES (2,'a')";
        await Assert.That(async () => await restored.ExecuteSqlAsync(duplicate, token)).Throws<InvalidOperationException>();
        _ = await restored.ExecuteSqlAsync("ALTER TABLE t DROP CONSTRAINT BY_CODE", token);
        _ = await restored.ExecuteSqlAsync(duplicate, token);
        await Assert.That(async () => await restored.ExecuteSqlAsync(duplicate, token)).Throws<InvalidOperationException>();
        _ = await restored.ExecuteSqlAsync("ALTER TABLE t DROP CONSTRAINT by_id", token);
        await Assert.That(await restored.ExecuteSqlAsync(duplicate, token)).IsEqualTo(1L);
    });

    /// <summary>Renames preserve indexed data and constraints through replay and checkpoint.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RenamesSurviveReplayAndCheckpoint() => WithPathAsync(static async path =>
    {
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, code INT UNIQUE, category INT)", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("CREATE UNIQUE INDEX ix_category ON items (category)", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1, 10, 100)", CancellationToken.None);
            await database.CheckpointAsync(CancellationToken.None);
            _ = await database.WriteAsync(
                static async (transaction, token) =>
                {
                    _ = await transaction.ExecuteSqlAsync("ALTER TABLE items RENAME TO products", token);
                    _ = await transaction.ExecuteSqlAsync("ALTER TABLE products RENAME COLUMN code TO sku", token);
                    _ = await transaction.ExecuteSqlAsync("ALTER TABLE products RENAME COLUMN category TO kind", token);
                    _ = await transaction.ExecuteSqlAsync("INSERT INTO products VALUES (2, 20, 200)", token);
                    _ = await transaction.ExecuteSqlAsync("UPDATE products SET sku = 11 WHERE id = 1", token);
                },
                CancellationToken.None);
        }

        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            await AssertRenamedAsync(database);
            await database.CheckpointAsync(CancellationToken.None);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await AssertRenamedAsync(restored);
        _ = await restored.ExecuteSqlAsync("DROP INDEX ix_category", CancellationToken.None);
        await Assert.That(await restored.ExecuteSqlAsync("INSERT INTO products VALUES (3, 30, 100)", CancellationToken.None)).IsEqualTo(1L);
    });

    /// <summary>Added defaults and dropped columns survive same-transaction writes and recovery.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AddAndDropColumnsSurviveReplayAndCheckpoint() => WithPathAsync(static async path =>
    {
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, obsolete INT)", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1, 99)", CancellationToken.None);
            await database.CheckpointAsync(CancellationToken.None);
            _ = await database.WriteAsync(
                static async (transaction, token) =>
                {
                    _ = await transaction.ExecuteSqlAsync("ALTER TABLE items ADD COLUMN quantity INT DEFAULT 7", token);
                    _ = await transaction.ExecuteSqlAsync("ALTER TABLE items DROP COLUMN obsolete", token);
                    _ = await transaction.ExecuteSqlAsync("INSERT INTO items (id) VALUES (2)", token);
                    _ = await transaction.ExecuteSqlAsync("INSERT INTO items VALUES (3, 9)", token);
                },
                CancellationToken.None);
        }

        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            await AssertColumnsAsync(database);
            await database.CheckpointAsync(CancellationToken.None);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await AssertColumnsAsync(restored);
    });

    /// <summary>Checks renamed rows, indexes and constraints.</summary>
    /// <param name="database">The open database.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertRenamedAsync(DatabaseFile database)
    {
        var snapshot = database.Current;
        await Assert.That(snapshot.Names).Contains("products");
        await Assert.That(snapshot.Names).DoesNotContain("items");
        var rows = await snapshot.QuerySql("SELECT id, sku, kind FROM products WHERE kind = 100", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0]["sku"]).IsEqualTo(Updated);
        var all = await snapshot.QuerySql("SELECT * FROM products WHERE id = 1", CancellationToken.None).ToArrayAsync();
        await Assert.That(all[0].Keys).DoesNotContain("code");
        await Assert.That(all[0].Keys).DoesNotContain("category");
        var second = await snapshot.QuerySql("SELECT id FROM products WHERE sku = 20", CancellationToken.None).ToArrayAsync();
        await Assert.That(second.Length).IsEqualTo(1);
        await Assert.That(second[0]["id"]).IsEqualTo(Second);
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO products VALUES (3, 11, 300)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO products VALUES (3, 30, 100)", CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Checks defaults on existing and inserted rows after recovery.</summary>
    /// <param name="database">The open database.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertColumnsAsync(DatabaseFile database)
    {
        var rows = await database.Current.QuerySql("SELECT id, quantity FROM items ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Count);
        await Assert.That(rows[0][Quantity]).IsEqualTo(Backfill);
        await Assert.That(rows[1][Quantity]).IsEqualTo(Backfill);
        await Assert.That(rows[2][Quantity]).IsEqualTo(Explicit);
        var all = await database.Current.QuerySql("SELECT * FROM items WHERE id = 1", CancellationToken.None).ToArrayAsync();
        await Assert.That(all[0].Keys).DoesNotContain("obsolete");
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
