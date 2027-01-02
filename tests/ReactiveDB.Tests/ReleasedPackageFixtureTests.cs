// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB.Tests;

/// <summary>Recovers and migrates files written by released ReactiveDB packages.</summary>
/// <param name="version">Published package version.</param>
[System.Diagnostics.DebuggerDisplay("{CheckpointName}")]
[Arguments("0.1.0-alpha.1")]
[Arguments("0.1.0-alpha.2")]
public sealed class ReleasedPackageFixtureTests(string version)
{
    /// <summary>On-disk name of the third segment.</summary>
    private const string JournalFile = "00000000000000000003.wal";

    /// <summary>Version recovered after replaying the captured segment.</summary>
    private const long ReplayedVersion = 3L;

    /// <summary>Paged checkpoint magic length.</summary>
    private const int MagicLength = 8;

    /// <summary>Number of rows written by the released package.</summary>
    private const int RowCount = 2;

    /// <summary>Gets the checkpoint written by the released package.</summary>
    private string CheckpointName => $"{version}.dbrx";

    /// <summary>Gets the segment written by the released package after its checkpoint.</summary>
    private string SegmentName => $"{version}.wal";

    /// <summary>Checks that the captured fixtures are the exact pinned bytes.</summary>
    /// <param name="suffix">Fixture scenario suffix.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("-catalog")]
    public async Task FixtureBytesArePinned(string suffix)
    {
        var prefix = $"{version}{suffix}";
        var hashes = await File.ReadAllLinesAsync(LegacyFixtureTests.Fixture($"{version}.sha256"));
        foreach (var name in new[] { $"{prefix}.dbrx", $"{prefix}.wal" })
        {
            var bytes = await File.ReadAllBytesAsync(LegacyFixtureTests.Fixture(name));
            await Assert.That(hashes).Contains($"{Convert.ToHexString(SHA256.HashData(bytes))}  {name}");
        }
    }

    /// <summary>Reopens real released histories before publication, after replacement and after pruning.</summary>
    /// <param name="format3">Whether the destination uses generation 3 instead of RDBPAGE1.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InterruptedMigrationRecoversReleasedHistory(bool format3)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, CheckpointName);
        try
        {
            var checkpoint = await File.ReadAllBytesAsync(LegacyFixtureTests.Fixture(CheckpointName));
            var segment = await File.ReadAllBytesAsync(LegacyFixtureTests.Fixture(SegmentName));
            var segmentPath = await WritePairAsync(path, checkpoint, segment);
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await AssertRecoveredAsync(database.Current);
                await AssertUnchangedAsync(directory.FullName, path, checkpoint, segmentPath, segment);
                await PublishAsync(database, format3);
            }

            var migrated = await File.ReadAllBytesAsync(path);
            await Assert.That(Directory.GetFiles($"{path}.wal")).IsEmpty();
            await Assert.That(System.Text.Encoding.ASCII.GetString(migrated, 0, MagicLength)).IsEqualTo(format3 ? "RDBRX003" : "RDBPAGE1");

            // Before the atomic replacement the staged image is not authoritative.
            await File.WriteAllBytesAsync(path, checkpoint);
            await File.WriteAllBytesAsync(segmentPath, segment);
            var stagedPath = $"{path}.{Guid.NewGuid():N}.tmp";
            await File.WriteAllBytesAsync(stagedPath, migrated);
            await AssertReopensUnchangedAsync(path, checkpoint);
            await Assert.That(await File.ReadAllBytesAsync(segmentPath)).IsEquivalentTo(segment);
            await Assert.That(File.Exists(stagedPath)).IsFalse();

            // After replacement, the old segment is redundant but must not be changed by opening.
            await File.WriteAllBytesAsync(path, migrated);
            await AssertReopensUnchangedAsync(path, migrated);
            await AssertUnchangedAsync(directory.FullName, path, migrated, segmentPath, segment);

            await using (var resumed = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await PublishAsync(resumed, format3);
            }

            var completed = await File.ReadAllBytesAsync(path);
            await AssertReopensUnchangedAsync(path, completed);

            // A format-3 file with one published slot keeps its WAL until another slot is published.
            if (format3)
            {
                await Assert.That(Directory.GetFiles($"{path}.wal")).IsEquivalentTo([segmentPath]);
            }
            else
            {
                await Assert.That(Directory.GetFiles($"{path}.wal")).IsEmpty();
            }

            await Assert.That(Directory.GetFiles(directory.FullName, "*.tmp")).IsEmpty();
            await AssertCutoverRollbackAsync(path, checkpoint, completed, format3);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// Adds and removes catalog definitions on a released history while new writes retain the current format and time zone version.
    /// </summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CatalogFeaturesGateReleasedHistory()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, CheckpointName);
        try
        {
            var checkpoint = await File.ReadAllBytesAsync(LegacyFixtureTests.Fixture(CheckpointName));
            var segment = await File.ReadAllBytesAsync(LegacyFixtureTests.Fixture(SegmentName));
            var segmentPath = await WritePairAsync(path, checkpoint, segment);
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await database.ExecuteBatchAsync("CREATE MACRO twice(x) AS x * 2; CREATE SCHEMA s", CancellationToken.None);
            }

            await Assert.That(await File.ReadAllBytesAsync(path)).IsEquivalentTo(checkpoint);
            await Assert.That(await File.ReadAllBytesAsync(segmentPath)).IsEquivalentTo(segment);
            await AssertCurrentPayloadAsync(Path.Combine($"{path}.wal", "00000000000000000004.wal"), true);
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await AssertRowsAsync(database.Current);
                await database.CheckpointAsync(CancellationToken.None);
            }

            await AssertCurrentPayloadAsync(path, false);
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await database.ExecuteBatchAsync("DROP MACRO twice; DROP SCHEMA s", CancellationToken.None);
                await database.CheckpointAsync(CancellationToken.None);
            }

            await AssertCurrentPayloadAsync(path, false);
            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await AssertRowsAsync(reopened.Current);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Opens released-package files without rewriting them, then checkpoints and migrates to paged format.</summary>
    /// <param name="paged">Whether to publish the opt-in paged checkpoint.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReleasedPackageFilesRecoverAndMigrate(bool paged)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, CheckpointName);
        try
        {
            var checkpoint = await File.ReadAllBytesAsync(LegacyFixtureTests.Fixture(CheckpointName));
            var segment = await File.ReadAllBytesAsync(LegacyFixtureTests.Fixture(SegmentName));
            var journal = Directory.CreateDirectory($"{path}.wal").FullName;
            var segmentPath = Path.Combine(journal, JournalFile);
            await File.WriteAllBytesAsync(path, checkpoint);
            await File.WriteAllBytesAsync(segmentPath, segment);

            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await AssertRecoveredAsync(database.Current);
            }

            await Assert.That(await File.ReadAllBytesAsync(path)).IsEquivalentTo(checkpoint);
            await Assert.That(await File.ReadAllBytesAsync(segmentPath)).IsEquivalentTo(segment);

            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                if (paged)
                {
                    await database.CheckpointPagedAsync(CancellationToken.None);
                }
                else
                {
                    await database.CheckpointAsync(CancellationToken.None);
                }
            }

            await Assert.That(Directory.GetFiles(journal)).IsEmpty();
            await Assert.That(CheckpointPages.IsPaged((await File.ReadAllBytesAsync(path)).AsSpan(0, MagicLength))).IsEqualTo(paged);
            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await AssertRecoveredAsync(reopened.Current);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Cancelling the paged migration before publication preserves the released evidence for reopen and retry.</summary>
    /// <param name="staged">Whether the paged image is fully staged before cancellation.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancelledPagedMigrationPreservesReleasedEvidence(bool staged)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, CheckpointName);
        var rollback = Path.Combine(directory.FullName, "rollback", CheckpointName);
        try
        {
            var checkpoint = await File.ReadAllBytesAsync(LegacyFixtureTests.Fixture(CheckpointName));
            var segment = await File.ReadAllBytesAsync(LegacyFixtureTests.Fixture(SegmentName));
            var segmentPath = await WritePairAsync(path, checkpoint, segment);
            _ = await WritePairAsync(rollback, checkpoint, segment);
            using var cancellation = new CancellationTokenSource();
            var written = false;
            await using (var database = await DatabaseFile.OpenCoreAsync(
                path,
                new(),
                DatabaseFile.WriteFileAsync,
                async (temporary, payload, token) =>
                {
                    if (!staged)
                    {
                        await cancellation.CancelAsync();
                    }

                    await CheckpointPages.WriteAsync(temporary, payload, token);
                    var image = await File.ReadAllBytesAsync(temporary, CancellationToken.None);
                    written = CheckpointPages.IsPaged(image.AsSpan(0, MagicLength));
                    await cancellation.CancelAsync();
                },
                CancellationToken.None))
            {
                var before = database.Current;
                await Assert.That(async () => await database.CheckpointPagedAsync(cancellation.Token)).Throws<OperationCanceledException>();
                await Assert.That(written).IsEqualTo(staged);
                await Assert.That(ReferenceEquals(before, database.Current)).IsTrue();
                await AssertRecoveredAsync(database.Current);
                await AssertUnchangedAsync(directory.FullName, path, checkpoint, segmentPath, segment);
            }

            await using (var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await AssertRecoveredAsync(reopened.Current);
                await AssertUnchangedAsync(directory.FullName, path, checkpoint, segmentPath, segment);
                await reopened.CheckpointPagedAsync(CancellationToken.None);
            }

            await Assert.That(File.Exists(segmentPath)).IsFalse();
            var paged = await File.ReadAllBytesAsync(path);
            await Assert.That(CheckpointPages.IsPaged(paged.AsSpan(0, MagicLength))).IsTrue();
            await using (var migrated = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await AssertRecoveredAsync(migrated.Current);
            }

            await AssertRollbackAsync(rollback, checkpoint, segment);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Checks the current payload tag and its time zone version after the commit identities.</summary>
    /// <param name="path">Checkpoint or journal path.</param>
    /// <param name="journal">Whether the payload is a journal segment.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertCurrentPayloadAsync(string path, bool journal)
    {
        using var document = await JournalFiles.ReadAsync(path, CancellationToken.None);
        var payload = document.RootElement;
        const int checkpointIdentity = 2;
        const int journalIdentity = 3;
        const int journalZone = 4;
        await Assert.That(payload[0].GetString()).IsEqualTo(journal ? "ReactiveDB/WAL6" : "ReactiveDB/Checkpoint7");
        await Assert.That(Guid.TryParse(payload[checkpointIdentity].GetString(), out _)).IsTrue();
        if (journal)
        {
            await Assert.That(Guid.TryParse(payload[journalIdentity].GetString(), out _)).IsTrue();
        }

        await Assert.That(payload[journal ? journalZone : journalIdentity].GetString()).IsEqualTo("2025b");
    }

    /// <summary>Copies the released checkpoint and segment to an isolated location.</summary>
    /// <param name="path">Destination checkpoint.</param>
    /// <param name="checkpoint">Checkpoint bytes.</param>
    /// <param name="segment">Segment bytes.</param>
    /// <returns>Destination segment path.</returns>
    private static async Task<string> WritePairAsync(string path, byte[] checkpoint, byte[] segment)
    {
        var journal = Directory.CreateDirectory($"{path}.wal").FullName;
        var segmentPath = Path.Combine(journal, JournalFile);
        await File.WriteAllBytesAsync(path, checkpoint);
        await File.WriteAllBytesAsync(segmentPath, segment);
        return segmentPath;
    }

    /// <summary>Checks that the released files are byte-for-byte intact and nothing staged remains.</summary>
    /// <param name="directory">Isolated root.</param>
    /// <param name="path">Checkpoint path.</param>
    /// <param name="checkpoint">Original checkpoint bytes.</param>
    /// <param name="segmentPath">Segment path.</param>
    /// <param name="segment">Original segment bytes.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertUnchangedAsync(string directory, string path, byte[] checkpoint, string segmentPath, byte[] segment)
    {
        await Assert.That(Directory.GetFiles(directory, "*.tmp", SearchOption.AllDirectories)).IsEmpty();
        await Assert.That(Directory.GetFiles($"{path}.wal")).IsEquivalentTo([segmentPath]);
        await Assert.That(await File.ReadAllBytesAsync(path)).IsEquivalentTo(checkpoint);
        await Assert.That(await File.ReadAllBytesAsync(segmentPath)).IsEquivalentTo(segment);
    }

    /// <summary>Checks the full ordered row set written by the released package.</summary>
    /// <param name="snapshot">Recovered snapshot.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertRowsAsync(DatabaseSnapshot snapshot)
    {
        const int journalId = 2;
        var rows = await snapshot.QuerySql("SELECT id, name FROM items ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[1]["id"]).IsEqualTo(journalId);
        await Assert.That(rows[0]["name"]).IsEqualTo("checkpoint");
        await Assert.That(rows[1]["name"]).IsEqualTo("journal");
        var replayed = await snapshot.QuerySql("SELECT name FROM items WHERE id = 2", CancellationToken.None).SingleAsync();
        await Assert.That(replayed["name"]).IsEqualTo("journal");
    }

    /// <summary>Rolls back to the released checkpoint after cutover: rejected once its history is pruned, complete while the WAL retains it.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="original">Released checkpoint.</param>
    /// <param name="migrated">Checkpoint published by the current package.</param>
    /// <param name="historyRetained">Whether the WAL still holds the released segment, so the released checkpoint replays the full history.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertCutoverRollbackAsync(string path, byte[] original, byte[] migrated, bool historyRetained)
    {
        Guid laterCommit;
        const long laterVersion = ReplayedVersion + 1;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (3, 'later')", CancellationToken.None);
            laterCommit = database.Current.CommitId;
        }

        var walPath = Path.Combine($"{path}.wal", $"{laterVersion:D20}.wal");
        var wal = await File.ReadAllBytesAsync(walPath);
        await File.WriteAllBytesAsync(path, original);
        if (historyRetained)
        {
            // The released checkpoint and every retained segment form one complete history.
            await AssertLaterAsync(path, laterVersion, laterCommit);
        }
        else
        {
            await Assert.That(async () =>
            {
                await using var rejected = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            }).Throws<InvalidDataException>().WithMessage("Missing checkpoint or intermediate journal segment.");
        }

        await Assert.That(await File.ReadAllBytesAsync(path)).IsEquivalentTo(original);
        await Assert.That(await File.ReadAllBytesAsync(walPath)).IsEquivalentTo(wal);

        await File.WriteAllBytesAsync(path, migrated);
        await AssertLaterAsync(path, laterVersion, laterCommit);
    }

    /// <summary>Checks that a reopened database contains the later committed row.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="version">Expected version.</param>
    /// <param name="commit">Expected commit identity.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertLaterAsync(string path, long version, Guid commit)
    {
        await using var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await Assert.That(recovered.Current.Version).IsEqualTo(version);
        await Assert.That(recovered.Current.CommitId).IsEqualTo(commit);
        var row = await recovered.Current.QuerySql("SELECT name FROM items WHERE id = 3", CancellationToken.None).SingleAsync();
        await Assert.That(row["name"]).IsEqualTo("later");
    }

    /// <summary>Explicitly publishes the selected destination layout.</summary>
    /// <param name="database">Open database.</param>
    /// <param name="format3">Whether to write generation 3.</param>
    /// <returns>Publication completion.</returns>
    private static ValueTask PublishAsync(DatabaseFile database, bool format3) => format3
        ? database.CheckpointFormat3Async(CancellationToken.None)
        : database.CheckpointPagedAsync(CancellationToken.None);

    /// <summary>Checks that the preserved pre-migration copy remains an intact rollback route.</summary>
    /// <param name="rollback">Preserved checkpoint path.</param>
    /// <param name="checkpoint">Original checkpoint bytes.</param>
    /// <param name="segment">Original segment bytes.</param>
    /// <returns>Verification completion.</returns>
    private async Task AssertRollbackAsync(string rollback, byte[] checkpoint, byte[] segment)
    {
        await using (var restored = await DatabaseFile.OpenAsync(rollback, new(), CancellationToken.None))
        {
            await AssertRecoveredAsync(restored.Current);
        }

        await Assert.That(await File.ReadAllBytesAsync(rollback)).IsEquivalentTo(checkpoint);
        await Assert.That(await File.ReadAllBytesAsync(Path.Combine($"{rollback}.wal", JournalFile))).IsEquivalentTo(segment);
    }

    /// <summary>Checks the released commit and the full ordered row set.</summary>
    /// <param name="snapshot">Recovered snapshot.</param>
    /// <returns>Verification completion.</returns>
    private async Task AssertRecoveredAsync(DatabaseSnapshot snapshot)
    {
        await Assert.That(snapshot.Version).IsEqualTo(ReplayedVersion);
        const int commitIndex = 3;
        using var released = await JournalFiles.ReadAsync(LegacyFixtureTests.Fixture(SegmentName), CancellationToken.None);
        await Assert.That(snapshot.CommitId).IsEqualTo(released.RootElement[commitIndex].GetGuid());
        await AssertRowsAsync(snapshot);
    }

    /// <summary>Verifies recovery without rewriting the authoritative checkpoint.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="checkpoint">Expected checkpoint bytes.</param>
    /// <returns>Verification completion.</returns>
    private async Task AssertReopensUnchangedAsync(string path, byte[] checkpoint)
    {
        await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await AssertRecoveredAsync(reopened.Current);
        await Assert.That(await File.ReadAllBytesAsync(path)).IsEquivalentTo(checkpoint);
    }
}
