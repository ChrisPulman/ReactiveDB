// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies captured checkpoint cleanup and bounded ownership.</summary>
public sealed class CheckpointPruningTests
{
    /// <summary>Checkpoint basename.</summary>
    private const string DatabaseName = "data.dbrx";

    /// <summary>Initial table definition.</summary>
    private const string CreateSql = "CREATE TABLE items (id INTEGER)";

    /// <summary>Journal mutation.</summary>
    private const string InsertSql = "INSERT INTO items VALUES (1)";

    /// <summary>Covered-boundary and uncaptured files retained by cleanup.</summary>
    private const int RetainedFiles = 2;

    /// <summary>Maximum deletions in one ownership interval.</summary>
    private const int BatchSize = 64;

    /// <summary>Pruning stops at batch and checkpoint boundaries, preserving later and uncaptured paths.</summary>
    /// <param name="count">Covered paths.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(BatchSize - 1)]
    [Arguments(BatchSize)]
    [Arguments(BatchSize + 1)]
    public async Task BatchBoundary(int count)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var segments = new SortedDictionary<long, string>();
            for (var index = 1; index <= count + 1; index++)
            {
                var path = Path.Combine(directory.FullName, $"{index}.wal");
                await File.WriteAllTextAsync(path, string.Empty);
                segments.Add(index, path);
            }

            var uncaptured = Path.Combine(directory.FullName, "uncaptured.wal");
            await File.WriteAllTextAsync(uncaptured, string.Empty);
            using IEnumerator<KeyValuePair<long, string>> iterator = segments.GetEnumerator();
            var more = JournalFiles.Prune(iterator, count);
            await Assert.That(more).IsEqualTo(count >= BatchSize);
            await Assert.That(Directory.GetFiles(directory.FullName).Length).IsEqualTo(count + RetainedFiles - Math.Min(count, BatchSize));
            if (more)
            {
                await Assert.That(JournalFiles.Prune(iterator, count)).IsFalse();
            }

            await Assert.That(File.Exists(segments[count + 1])).IsTrue();
            await Assert.That(File.Exists(uncaptured)).IsTrue();
            await Assert.That(Directory.GetFiles(directory.FullName).Length).IsEqualTo(RetainedFiles);
            using IEnumerator<KeyValuePair<long, string>> empty = new SortedDictionary<long, string>().GetEnumerator();
            await Assert.That(JournalFiles.Prune(empty, 0)).IsFalse();
            await Assert.That(static () => JournalFiles.Prune(null!, 0)).Throws<ArgumentNullException>();
            await Assert.That(() => JournalFiles.Prune(empty, -1)).Throws<ArgumentOutOfRangeException>();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Closing the old owner prevents cleanup from touching files owned by a replacement lease.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReleasedOwnerCannotDeleteCapturedPaths()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, DatabaseName);
        try
        {
            var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await database.DisposeAsync();
            await using var successor = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            _ = await successor.ExecuteSqlAsync(CreateSql, CancellationToken.None);
            _ = await successor.ExecuteSqlAsync(InsertSql, CancellationToken.None);
            var segments = await JournalRecoveryWork.DiscoverAsync(path, CancellationToken.None);
            await database.PruneCheckpointAsync(segments, successor.Current.Version);
            foreach (var segment in segments.Values)
            {
                await Assert.That(File.Exists(segment)).IsTrue();
            }

            await Assert.That(async () => await database.PruneCheckpointAsync(null!, 0)).Throws<ArgumentNullException>();
            await Assert.That(async () => await database.PruneCheckpointAsync(segments, -1)).Throws<ArgumentOutOfRangeException>();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Malformed discovery fails before replacing the checkpoint or deleting any journal.</summary>
    /// <param name="paged">Whether to use page framing.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MalformedDiscoveryPreservesCheckpoint(bool paged)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, DatabaseName);
        try
        {
            await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            _ = await database.ExecuteSqlAsync(CreateSql, CancellationToken.None);
            var checkpoint = await File.ReadAllBytesAsync(path);
            _ = await database.ExecuteSqlAsync(InsertSql, CancellationToken.None);
            var segments = await JournalRecoveryWork.DiscoverAsync(path, CancellationToken.None);
            await File.WriteAllTextAsync(Path.Combine($"{path}.wal", "bad.wal"), string.Empty);
            await Assert.That(async () =>
            {
                if (paged)
                {
                    await database.CheckpointPagedAsync(CancellationToken.None);
                }
                else
                {
                    await database.CheckpointAsync(CancellationToken.None);
                }
            }).Throws<InvalidDataException>();
            await Assert.That((await File.ReadAllBytesAsync(path)).SequenceEqual(checkpoint)).IsTrue();
            foreach (var segment in segments.Values)
            {
                await Assert.That(File.Exists(segment)).IsTrue();
            }

            File.Delete(Path.Combine($"{path}.wal", "bad.wal"));
            await database.DisposeAsync();
            await using var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(recovered.Current.Version).IsEqualTo(database.Current.Version);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Multiple pruning batches leave a complete checkpoint that accepts later commits on restart.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MultipleBatchesRestart()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, DatabaseName);
        try
        {
            long version;
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await database.ExecuteSqlAsync(CreateSql, CancellationToken.None);
                for (var index = 0; index <= BatchSize; index++)
                {
                    _ = await database.ExecuteSqlAsync(InsertSql, CancellationToken.None);
                }

                await database.CheckpointAsync(CancellationToken.None);
                await Assert.That(Directory.GetFiles($"{path}.wal", "*.wal")).IsEmpty();
                _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (2)", CancellationToken.None);
                version = database.Current.Version;
            }

            await using var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(recovered.Current.Version).IsEqualTo(version);
            var row = await recovered.Current.QuerySql("SELECT COUNT(*) AS n FROM items", CancellationToken.None).SingleAsync();
            await Assert.That(row["n"]).IsEqualTo((long)BatchSize + RetainedFiles);
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
