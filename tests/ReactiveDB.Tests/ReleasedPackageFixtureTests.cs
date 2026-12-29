// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB.Tests;

/// <summary>Recovers and migrates files written by released ReactiveDB packages.</summary>
public sealed class ReleasedPackageFixtureTests
{
    /// <summary>Checkpoint written by the released package.</summary>
    private const string CheckpointName = "alpha1.dbrx";

    /// <summary>Segment written by the released package after its checkpoint.</summary>
    private const string SegmentName = "00000000000000000003.wal";

    /// <summary>Pinned SHA-256 of the captured checkpoint.</summary>
    private const string CheckpointSha256 = "219B6528DF1832282411D9B7C2B6A0FD890E4CC16D9B8A60AB329B117C2CD7FD";

    /// <summary>Pinned SHA-256 of the captured segment.</summary>
    private const string SegmentSha256 = "10C7B55CC9FC4E58FBDAFB2045A676AC4F71671627B070A5BB1ABC9219954188";

    /// <summary>Version recovered after replaying the captured segment.</summary>
    private const long ReplayedVersion = 3L;

    /// <summary>Paged checkpoint magic length.</summary>
    private const int MagicLength = 8;

    /// <summary>Number of rows written by the released package.</summary>
    private const int RowCount = 2;

    /// <summary>Commit identity recorded by the captured segment.</summary>
    private static readonly Guid ReplayedCommit = Guid.Parse("94c7d0bb-90ed-432c-8965-0c34e8d29d13");

    /// <summary>Checks that the captured fixtures are the exact pinned bytes.</summary>
    /// <param name="name">Fixture name.</param>
    /// <param name="sha256">Expected upper-case hexadecimal SHA-256.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(CheckpointName, CheckpointSha256)]
    [Arguments(SegmentName, SegmentSha256)]
    [Arguments("alpha2.dbrx", "07A27141F8C002533A1C99D407192D267F59699122A6309255FFCC08C049C30F")]
    [Arguments("alpha2.wal", "AEE04510192631709ABD51F21571E777675C15C3454799DEAAF8CD3019F41322")]
    [Arguments("alpha3.dbrx", "E59C4C9A4ADAA08C22B9659264EFA3046806D6AD5F67E38E067A0B21DDAF3ADB")]
    [Arguments("alpha3.wal", "33F7881F19FDF4D194EE572B96C9345225ED8E068C82892101E17E2654425DAD")]
    [Arguments("alpha4.dbrx", "FA98C4FC712BEB71100A4458E3B58A77270F0A8B1489DBD3EF72424B1B4AB7CE")]
    [Arguments("alpha4.wal", "2EC441E97F53A8AE3CCE65FE16C80E5426387ECB8D4B5E23D9BE063EF5EAFB72")]
    [Arguments("alpha4-catalog.dbrx", "7140BF16DC9714E9C167EFB1586A1427D756BB63360F3AFCCDD299F1AD0777C5")]
    [Arguments("alpha4-catalog.wal", "D4D994E53EECD96EC0547A7E986F60B5F5EB5D4318FBA8F8530EACA32C7EB837")]
    [Arguments("alpha5.dbrx", "F9190C2980E9ABE72EAA05716E502C562DD5A530AC18B90216FD02BFA8E33BEF")]
    [Arguments("alpha5.wal", "4895406B6AB6F170E2E167E51481A1A1DD605D324FF2E9F4F3EA65964B8A23F1")]
    [Arguments("alpha5-catalog.dbrx", "C7C278844B23AFD84109BD5062EF51063C04D4F03457298E7C3FDF17F357D00B")]
    [Arguments("alpha5-catalog.wal", "6F718DC076E24DFA7B3B8D94A58F121FA0590BF11D7315B42140120438B9F6BD")]
    public async Task FixtureBytesArePinned(string name, string sha256)
    {
        var bytes = await File.ReadAllBytesAsync(LegacyFixtureTests.Fixture(name));
        await Assert.That(Convert.ToHexString(SHA256.HashData(bytes))).IsEqualTo(sha256);
    }

    /// <summary>Reopens real released histories before publication, after replacement and after pruning.</summary>
    /// <param name="checkpointName">Released checkpoint.</param>
    /// <param name="segmentName">Released WAL fixture.</param>
    /// <param name="commitId">Commit identity after replay.</param>
    /// <param name="format3">Whether the destination uses generation 3 instead of RDBPAGE1.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(CheckpointName, SegmentName, "94c7d0bb-90ed-432c-8965-0c34e8d29d13", false)]
    [Arguments(CheckpointName, SegmentName, "94c7d0bb-90ed-432c-8965-0c34e8d29d13", true)]
    [Arguments("alpha2.dbrx", "alpha2.wal", "57653244-2d82-445c-9c6f-20593916abc6", false)]
    [Arguments("alpha2.dbrx", "alpha2.wal", "57653244-2d82-445c-9c6f-20593916abc6", true)]
    [Arguments("alpha3.dbrx", "alpha3.wal", "fe908a14-0263-4177-ab5d-d3268200cff6", true)]
    [Arguments("alpha4.dbrx", "alpha4.wal", "9c32173a-4115-4fba-a404-f62d7e23fbad", true)]
    [Arguments("alpha5.dbrx", "alpha5.wal", "351b3fe5-5a5d-4cbc-8ec9-538b61388dec", false)]
    public async Task InterruptedMigrationRecoversReleasedHistory(string checkpointName, string segmentName, string commitId, bool format3)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, checkpointName);
        var commit = Guid.Parse(commitId);
        try
        {
            var checkpoint = await File.ReadAllBytesAsync(LegacyFixtureTests.Fixture(checkpointName));
            var segment = await File.ReadAllBytesAsync(LegacyFixtureTests.Fixture(segmentName));
            var segmentPath = await WritePairAsync(path, checkpoint, segment);
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await AssertRecoveredAsync(database.Current, commit);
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
            await AssertReopensUnchangedAsync(path, checkpoint, commit);
            await Assert.That(await File.ReadAllBytesAsync(segmentPath)).IsEquivalentTo(segment);
            await Assert.That(File.Exists(stagedPath)).IsFalse();

            // After replacement, the old segment is redundant but must not be changed by opening.
            await File.WriteAllBytesAsync(path, migrated);
            await AssertReopensUnchangedAsync(path, migrated, commit);
            await AssertUnchangedAsync(directory.FullName, path, migrated, segmentPath, segment);

            await using (var resumed = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await PublishAsync(resumed, format3);
            }

            var completed = await File.ReadAllBytesAsync(path);
            await AssertReopensUnchangedAsync(path, completed, commit);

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
    /// <param name="checkpointName">Released checkpoint.</param>
    /// <param name="segmentName">Released WAL fixture.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(CheckpointName, SegmentName)]
    [Arguments("alpha2.dbrx", "alpha2.wal")]
    [Arguments("alpha3.dbrx", "alpha3.wal")]
    [Arguments("alpha4.dbrx", "alpha4.wal")]
    [Arguments("alpha5.dbrx", "alpha5.wal")]
    public async Task CatalogFeaturesGateReleasedHistory(string checkpointName, string segmentName)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, checkpointName);
        try
        {
            var checkpoint = await File.ReadAllBytesAsync(LegacyFixtureTests.Fixture(checkpointName));
            var segment = await File.ReadAllBytesAsync(LegacyFixtureTests.Fixture(segmentName));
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
            var segmentPath = Path.Combine(journal, SegmentName);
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
        await Assert.That(payload[0].GetString()).IsEqualTo(journal ? "ReactiveDB/WAL3" : "ReactiveDB/Checkpoint4");
        await Assert.That(Guid.TryParse(payload[checkpointIdentity].GetString(), out _)).IsTrue();
        if (journal)
        {
            await Assert.That(Guid.TryParse(payload[journalIdentity].GetString(), out _)).IsTrue();
        }

        await Assert.That(payload[journal ? journalZone : journalIdentity].GetString()).IsEqualTo("2025b");
    }

    /// <summary>Checks that the preserved pre-migration copy remains an intact rollback route.</summary>
    /// <param name="rollback">Preserved checkpoint path.</param>
    /// <param name="checkpoint">Original checkpoint bytes.</param>
    /// <param name="segment">Original segment bytes.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertRollbackAsync(string rollback, byte[] checkpoint, byte[] segment)
    {
        await using (var restored = await DatabaseFile.OpenAsync(rollback, new(), CancellationToken.None))
        {
            await AssertRecoveredAsync(restored.Current);
        }

        await Assert.That(await File.ReadAllBytesAsync(rollback)).IsEquivalentTo(checkpoint);
        await Assert.That(await File.ReadAllBytesAsync(Path.Combine($"{rollback}.wal", SegmentName))).IsEquivalentTo(segment);
    }

    /// <summary>Copies the released checkpoint and segment to an isolated location.</summary>
    /// <param name="path">Destination checkpoint.</param>
    /// <param name="checkpoint">Checkpoint bytes.</param>
    /// <param name="segment">Segment bytes.</param>
    /// <returns>Destination segment path.</returns>
    private static async Task<string> WritePairAsync(string path, byte[] checkpoint, byte[] segment)
    {
        var journal = Directory.CreateDirectory($"{path}.wal").FullName;
        var segmentPath = Path.Combine(journal, SegmentName);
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

    /// <summary>Checks the released commit and the full ordered row set.</summary>
    /// <param name="snapshot">Recovered snapshot.</param>
    /// <param name="commit">Expected commit identity, or null for the alpha.1 fixture.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertRecoveredAsync(DatabaseSnapshot snapshot, Guid? commit = null)
    {
        await Assert.That(snapshot.Version).IsEqualTo(ReplayedVersion);
        await Assert.That(snapshot.CommitId).IsEqualTo(commit ?? ReplayedCommit);
        await AssertRowsAsync(snapshot);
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

    /// <summary>Verifies recovery without rewriting the authoritative checkpoint.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="checkpoint">Expected checkpoint bytes.</param>
    /// <param name="commit">Expected commit identity.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertReopensUnchangedAsync(string path, byte[] checkpoint, Guid commit)
    {
        await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await AssertRecoveredAsync(reopened.Current, commit);
        await Assert.That(await File.ReadAllBytesAsync(path)).IsEquivalentTo(checkpoint);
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
}
