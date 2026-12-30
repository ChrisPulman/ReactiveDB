// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Migrates the pinned legacy fixture to paged checkpoints across interruption and rollback states.</summary>
public sealed class LegacyMigrationTests
{
    /// <summary>Version recovered from the pinned checkpoint and segment.</summary>
    private const long ReplayedVersion = 2L;

    /// <summary>Checkpoint name pinned by the fixture.</summary>
    private const string CheckpointName = "legacy.dbrx";

    /// <summary>Segment name pinned by the fixture.</summary>
    private const string SegmentName = "00000000000000000002.wal";

    /// <summary>Paged checkpoint magic length.</summary>
    private const int MagicLength = 8;

    /// <summary>Last migration state that retains the covered segment.</summary>
    private const int Published = 1;

    /// <summary>Commit identity recorded by the pinned segment.</summary>
    private static readonly Guid ReplayedCommit = Guid.Parse("11111111-2222-3333-4444-555555555555");

    /// <summary>Restarts before migration publication, after publication before pruning, and after completion.</summary>
    /// <param name="state">Migration state to reconstruct.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task InterruptedMigrationRecovers(int state)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, CheckpointName);
        try
        {
            var legacy = await File.ReadAllBytesAsync(LegacyFixtureTests.Fixture(CheckpointName));
            var segment = await File.ReadAllBytesAsync(LegacyFixtureTests.Fixture(SegmentName));
            var journal = Directory.CreateDirectory($"{path}.wal").FullName;
            var segmentPath = Path.Combine(journal, SegmentName);
            await File.WriteAllBytesAsync(path, legacy);
            await File.WriteAllBytesAsync(segmentPath, segment);
            var paged = await MigrateAsync(path);
            await Assert.That(CheckpointPages.IsPaged(paged.AsSpan(0, MagicLength))).IsTrue();
            await Assert.That(Directory.GetFiles(journal)).IsEmpty();

            await File.WriteAllBytesAsync(path, state == 0 ? legacy : paged);
            var staged = $"{path}.{Guid.NewGuid():N}.tmp";
            if (state == 0)
            {
                await File.WriteAllBytesAsync(staged, paged);
            }

            if (state <= Published)
            {
                await File.WriteAllBytesAsync(segmentPath, segment);
            }

            var before = await File.ReadAllBytesAsync(path);

            // A staged image held by another handle cannot be discarded during recovery.
            using (var held = state == 0 ? File.OpenHandle(staged, FileMode.Open, FileAccess.Read, FileShare.None) : null)
            {
                await using var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
                await AssertRecoveredAsync(recovered.Current);
                await Assert.That(File.Exists(staged)).IsEqualTo(state == 0);
            }

            await Assert.That(await File.ReadAllBytesAsync(path)).IsEquivalentTo(before);
            await Assert.That(File.Exists(segmentPath)).IsEqualTo(state <= Published);
            if (state <= Published)
            {
                await Assert.That(await File.ReadAllBytesAsync(segmentPath)).IsEquivalentTo(segment);
            }

            await using (var resumed = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await StagedFileAssertions.AssertDiscardedAsync(staged);
                await resumed.CheckpointPagedAsync(CancellationToken.None);
            }

            await Assert.That(Directory.GetFiles(journal)).IsEmpty();
            await using var migrated = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await AssertRecoveredAsync(migrated.Current);
            await Assert.That(CheckpointPages.IsPaged((await File.ReadAllBytesAsync(path)).AsSpan(0, MagicLength))).IsTrue();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Restoring the pre-migration checkpoint after a later commit fails without modifying any file.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RollbackToLegacyCheckpointIsRejected()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, CheckpointName);
        try
        {
            var legacy = await File.ReadAllBytesAsync(LegacyFixtureTests.Fixture(CheckpointName));
            var journal = Directory.CreateDirectory($"{path}.wal").FullName;
            await File.WriteAllBytesAsync(path, legacy);
            File.Copy(LegacyFixtureTests.Fixture(SegmentName), Path.Combine(journal, SegmentName));
            var paged = await MigrateAsync(path);
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (3, 'migrated')", CancellationToken.None);
            }

            var later = Directory.GetFiles(journal);
            await Assert.That(later.Length).IsEqualTo(1);
            var laterBytes = await File.ReadAllBytesAsync(later[0]);
            await File.WriteAllBytesAsync(path, legacy);

            await Assert.That(async () =>
            {
                await using var ignored = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            }).Throws<InvalidDataException>();
            await Assert.That(await File.ReadAllBytesAsync(path)).IsEquivalentTo(legacy);
            await Assert.That(await File.ReadAllBytesAsync(later[0])).IsEquivalentTo(laterBytes);

            await File.WriteAllBytesAsync(path, paged);
            await using var restored = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(restored.Current.Version).IsEqualTo(ReplayedVersion + 1);
            var row = await restored.Current.QuerySql("SELECT name FROM items WHERE id = 3", CancellationToken.None).SingleAsync();
            await Assert.That(row["name"]).IsEqualTo("migrated");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Recovers the legacy files and publishes a paged checkpoint.</summary>
    /// <param name="path">Database path.</param>
    /// <returns>Published paged checkpoint bytes.</returns>
    private static async Task<byte[]> MigrateAsync(string path)
    {
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            await AssertRecoveredAsync(database.Current);
            await database.CheckpointPagedAsync(CancellationToken.None);
        }

        return await File.ReadAllBytesAsync(path);
    }

    /// <summary>Checks the complete logical state recovered from the fixture.</summary>
    /// <param name="snapshot">Recovered snapshot.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertRecoveredAsync(DatabaseSnapshot snapshot)
    {
        await Assert.That(snapshot.Version).IsEqualTo(ReplayedVersion);
        await Assert.That(snapshot.CommitId).IsEqualTo(ReplayedCommit);
        var rows = await snapshot.QuerySql("SELECT id, name FROM items ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo((int)ReplayedVersion);
        await Assert.That(rows[0]["name"]).IsEqualTo("original");
        await Assert.That(rows[1]["name"]).IsEqualTo("journal");
    }
}
