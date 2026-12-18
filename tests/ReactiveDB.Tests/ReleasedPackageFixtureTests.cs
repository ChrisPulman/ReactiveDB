// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB.Tests;

/// <summary>Recovers and migrates files written by the released ReactiveDB 0.0.1-alpha.1 package.</summary>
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
    public async Task FixtureBytesArePinned(string name, string sha256)
    {
        var bytes = await File.ReadAllBytesAsync(LegacyFixtureTests.Fixture(name));
        await Assert.That(Convert.ToHexString(SHA256.HashData(bytes))).IsEqualTo(sha256);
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

    /// <summary>Checks the complete logical state written by the released package.</summary>
    /// <param name="snapshot">Recovered snapshot.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertRecoveredAsync(DatabaseSnapshot snapshot)
    {
        await Assert.That(snapshot.Version).IsEqualTo(ReplayedVersion);
        await Assert.That(snapshot.CommitId).IsEqualTo(ReplayedCommit);
        var rows = await snapshot.QuerySql("SELECT id, name FROM items ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["name"]).IsEqualTo("checkpoint");
        await Assert.That(rows[1]["name"]).IsEqualTo("journal");
        var replayed = await snapshot.QuerySql("SELECT name FROM items WHERE id = 2", CancellationToken.None).SingleAsync();
        await Assert.That(replayed["name"]).IsEqualTo("journal");
    }
}
