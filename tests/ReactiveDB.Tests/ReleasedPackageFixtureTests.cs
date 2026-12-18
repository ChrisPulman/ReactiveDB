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
