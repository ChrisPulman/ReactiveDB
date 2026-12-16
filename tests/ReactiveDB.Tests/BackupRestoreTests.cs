// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises documented backup copies in independent directories.</summary>
public sealed class BackupRestoreTests
{
    /// <summary>Restores checkpoint-only and checkpoint-plus-journal backups.</summary>
    /// <param name="checkpoint">Whether to consolidate before copying.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RestoresIndependentCopy(bool checkpoint)
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        var sourceDirectory = Directory.CreateDirectory(Path.Combine(directory, "source")).FullName;
        var targetDirectory = Directory.CreateDirectory(Path.Combine(directory, "restore")).FullName;
        var source = Path.Combine(sourceDirectory, "database.dbrx");
        var target = Path.Combine(targetDirectory, "database.dbrx");
        try
        {
            long version;
            await using (var database = await DatabaseFile.OpenAsync(source, new(), CancellationToken.None))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, name VARCHAR NOT NULL)", CancellationToken.None);
                _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'original')", CancellationToken.None);
                version = database.Current.Version;
                if (checkpoint)
                {
                    await database.CheckpointAsync(CancellationToken.None);
                }
            }

            File.Copy(source, target);
            if (!checkpoint)
            {
                var destination = Directory.CreateDirectory($"{target}.wal").FullName;
                foreach (var segment in Directory.EnumerateFiles($"{source}.wal"))
                {
                    File.Copy(segment, Path.Combine(destination, Path.GetFileName(segment)));
                }
            }

            long restoredVersion;
            await using (var restored = await DatabaseFile.OpenAsync(target, new(), CancellationToken.None))
            {
                await Assert.That(restored.Current.Version).IsEqualTo(version);
                var row = await restored.Current.QuerySql("SELECT id, name FROM items", CancellationToken.None).SingleAsync();
                await Assert.That(row["id"]).IsEqualTo(1);
                await Assert.That(row["name"]).IsEqualTo("original");
                await Assert.That(await restored.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'duplicate') ON CONFLICT DO NOTHING", CancellationToken.None)).IsEqualTo(0L);
                _ = await restored.ExecuteSqlAsync("UPDATE items SET name = 'restored' WHERE id = 1", CancellationToken.None);
                restoredVersion = restored.Current.Version;
            }

            await using (var original = await DatabaseFile.OpenAsync(source, new(), CancellationToken.None))
            {
                await Assert.That(original.Current.Version).IsEqualTo(version);
                var row = await original.Current.QuerySql("SELECT name FROM items", CancellationToken.None).SingleAsync();
                await Assert.That(row["name"]).IsEqualTo("original");
            }

            await using var reopened = await DatabaseFile.OpenAsync(target, new(), CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo(restoredVersion);
            var updated = await reopened.Current.QuerySql("SELECT name FROM items", CancellationToken.None).SingleAsync();
            await Assert.That(updated["name"]).IsEqualTo("restored");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
