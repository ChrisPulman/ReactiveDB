// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies durable SQL storage accounting across commits and checkpointing.</summary>
public sealed class SqlStorageWalTests
{
    /// <summary>Published journals contribute their exact bytes until checkpointed.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LegacyCommitsReportPublishedWalAndCheckpointClearsIt()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "storage.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using var database = await DatabaseFile.OpenAsync(path, new(), token);
            await AssertSizeAsync(database, path, 0L);
            var empty = await database.Current.QuerySql("PRAGMA metadata_info", token).SingleAsync(token);
            await Assert.That(empty["format"]).IsEqualTo("Empty");

            _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INT)", token);
            await AssertSizeAsync(database, path, 1L);
            var legacy = await database.Current.QuerySql("PRAGMA metadata_info", token).SingleAsync(token);
            await Assert.That(legacy["format"]).IsEqualTo("Legacy");

            _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1)", token);
            await AssertSizeAsync(database, path, 1L);
            _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (2)", token);
            await AssertSizeAsync(database, path, 1L);
            await Assert.That(JournalBytes(path)).IsGreaterThan(0L);

            await database.CheckpointAsync(token);
            await AssertSizeAsync(database, path, 1L);
            var checkpointed = await database.Current.QuerySql("SELECT * FROM reactivedb_database_size()", token).SingleAsync(token);
            await Assert.That(checkpointed["wal_size"]).IsEqualTo((object)0L);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Compares SQL counters against the published files.</summary>
    /// <param name="database">Open database.</param>
    /// <param name="path">Checkpoint path.</param>
    /// <param name="blocks">Expected checkpoint blocks.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertSizeAsync(DatabaseFile database, string path, long blocks)
    {
        var row = await database.Current.QuerySql("SELECT * FROM reactivedb_database_size()", CancellationToken.None).SingleAsync(CancellationToken.None);
        var length = File.Exists(path) ? new FileInfo(path).Length : 0L;
        var wal = Directory.Exists($"{path}.wal") ? JournalBytes(path) : 0L;
        await Assert.That(row["database_size"]).IsEqualTo((object)length);
        await Assert.That(row["block_size"]).IsEqualTo((object)length);
        await Assert.That(row["total_blocks"]).IsEqualTo((object)blocks);
        await Assert.That(row["wal_size"]).IsEqualTo((object)wal);
    }

    /// <summary>Measures all published journal files in the test directory.</summary>
    /// <param name="path">Checkpoint file.</param>
    /// <returns>Combined length.</returns>
    private static long JournalBytes(string path)
    {
        var bytes = 0L;
        foreach (var file in Directory.EnumerateFiles($"{path}.wal"))
        {
            bytes += new FileInfo(file).Length;
        }

        return bytes;
    }
}
