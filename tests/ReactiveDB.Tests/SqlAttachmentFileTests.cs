// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises persistence and write protection of attached file catalogs.</summary>
public sealed class SqlAttachmentFileTests
{
    /// <summary>Alias used by the fixture.</summary>
    private const string Alias = "warehouse";

    /// <summary>Expected count used by the fixture.</summary>
    private const long ExpectedCount = 2L;

    /// <summary>Checks that SQL attachment owns and persists a newly created catalog.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task WritableSqlAttachmentPersistsAfterDetach()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            await using var connection = new DatabaseConnection(new Database(), root.FullName);
            await Assert.That(await connection.ExecuteSqlAsync("ATTACH 'warehouse.dbrx' AS warehouse (READ_WRITE)", CancellationToken.None)).IsEqualTo(0);
            _ = await connection.ExecuteSqlAsync("CREATE TABLE warehouse.items (id INT PRIMARY KEY, name TEXT)", CancellationToken.None);
            _ = await connection.ExecuteSqlAsync("INSERT INTO warehouse.items VALUES (1, 'before')", CancellationToken.None);
            _ = await connection.ExecuteSqlAsync("UPDATE warehouse.items SET name = 'saved' WHERE id = 1", CancellationToken.None);
            await Assert.That(await connection.ExecuteSqlAsync("DETACH warehouse", CancellationToken.None)).IsEqualTo(0);
            await Assert.That(Directory.Exists(Path.Combine(root.FullName, "warehouse.dbrx.wal"))).IsTrue();
            _ = await connection.ExecuteSqlAsync("ATTACH 'warehouse.dbrx' AS restored (READ_ONLY)", CancellationToken.None);
            var row = await connection.QuerySql("SELECT name FROM restored.items WHERE id = 1", CancellationToken.None).SingleAsync();
            await Assert.That(row["name"]).IsEqualTo("saved");
            await Assert.That(async () => await connection.ExecuteSqlAsync("INSERT INTO restored.items VALUES (2, 'denied')", CancellationToken.None)).Throws<InvalidOperationException>();
            await Assert.That(async () => await connection.ExecuteSqlAsync("DROP TABLE restored.items", CancellationToken.None)).Throws<InvalidOperationException>();
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Checks attached writes recover before and after an explicit checkpoint.</summary>
    /// <param name="checkpoint">Whether to compact the file before closing it.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BorrowedFileAttachmentRecoversCommittedWrites(bool checkpoint)
    {
        var root = Directory.CreateTempSubdirectory();
        var path = Path.Combine(root.FullName, "warehouse.dbrx");
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await using (var connection = new DatabaseConnection(new Database()))
                {
                    await connection.AttachAsync(Alias, file, false, CancellationToken.None);
                    _ = await connection.ExecuteSqlAsync("CREATE TABLE warehouse.items (id INT PRIMARY KEY)", CancellationToken.None);
                    _ = await connection.ExecuteSqlAsync("INSERT INTO warehouse.items VALUES (1)", CancellationToken.None);
                    await connection.DetachAsync(Alias, CancellationToken.None);
                }

                _ = await file.ExecuteSqlAsync("INSERT INTO items VALUES (2)", CancellationToken.None);
                if (checkpoint)
                {
                    await file.CheckpointAsync(CancellationToken.None);
                }
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await using var reader = new DatabaseConnection(new Database());
            await reader.AttachAsync(Alias, reopened, true, CancellationToken.None);
            var row = await reader.QuerySql("SELECT COUNT(*) AS n FROM warehouse.items", CancellationToken.None).SingleAsync();
            await Assert.That(row["n"]).IsEqualTo(ExpectedCount);
            await Assert.That(async () => await reader.ExecuteSqlAsync("DELETE FROM warehouse.items", CancellationToken.None)).Throws<InvalidOperationException>();
        }
        finally
        {
            root.Delete(true);
        }
    }
}
