// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies the reported commits that no checkpoint contains.</summary>
public sealed class PendingJournalTests
{
    /// <summary>First row added after the seed.</summary>
    private const int LaterRow = 100;

    /// <summary>Second row added after the seed.</summary>
    private const int LastRow = 101;

    /// <summary>Segments after a new table, an index and the rows. The first commit is the checkpoint itself.</summary>
    private const int SeedSegments = 2;

    /// <summary>The value follows commits, checkpoints of every layout and recovery, and matches the files.</summary>
    /// <param name="layout">Checkpoint format.</param>
    /// <param name="encrypted">Whether the database is encrypted.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [MatrixDataSource]
    public async Task FollowsCommitsCheckpointsAndRecovery([Matrix(0, 1, 2)] int layout, [Matrix(false, true)] bool encrypted)
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        var provider = encrypted ? ring : null;
        DatabaseJournalStatus last;
        await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, provider))
        {
            await Assert.That(database.PendingJournal).IsEqualTo(default(DatabaseJournalStatus));
            await EncryptedFixture.SeedAsync(database);
            await Assert.That(database.PendingJournal).IsEqualTo(new(SeedSegments, Measure(fixture.Database, 1)));

            await EncryptedFixture.CheckpointAsync(database, layout);
            await Assert.That(database.PendingJournal).IsEqualTo(default(DatabaseJournalStatus));

            await EncryptedFixture.InsertAsync(database, LaterRow);
            await EncryptedFixture.CheckpointAsync(database, layout);
            await Assert.That(database.PendingJournal).IsEqualTo(default(DatabaseJournalStatus));

            var covered = database.Current.Version;
            await EncryptedFixture.InsertAsync(database, LastRow);
            last = database.PendingJournal;
            await Assert.That(last).IsEqualTo(new(1, Measure(fixture.Database, covered)));
        }

        await using var reopened = await EncryptedFixture.OpenAsync(fixture.Database, provider);
        await Assert.That(reopened.PendingJournal).IsEqualTo(last);
    }

    /// <summary>A transaction that fails or conflicts adds nothing.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task IgnoresUnpublishedTransactions()
    {
        using var fixture = new EncryptedFixture();
        await using var database = await EncryptedFixture.OpenAsync(fixture.Database, null);
        await EncryptedFixture.SeedAsync(database);
        var before = database.PendingJournal;

        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO secrets VALUES (0, 'duplicate')", CancellationToken.None)).Throws<Exception>();

        await Assert.That(database.PendingJournal).IsEqualTo(before);
    }

    /// <summary>A checkpoint removes only the segments up to its own version.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task KeepsCommitsAfterTheCheckpoint()
    {
        const long covered = 3;
        const long later = 4;
        const long bytes = 10;
        const long laterBytes = 7;
        var pending = new PendingSegments();
        pending.Add(covered, bytes);
        pending.Add(later, laterBytes);

        pending.Cover(covered);

        await Assert.That(pending.Status).IsEqualTo(new(1, laterBytes));
    }

    /// <summary>Adds the lengths of the published segments after a version.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="version">Version of the checkpoint.</param>
    /// <returns>File bytes.</returns>
    private static long Measure(string path, long version)
    {
        var bytes = 0L;
        foreach (var file in Directory.GetFiles($"{path}.wal", "*.wal"))
        {
            if (long.Parse(Path.GetFileNameWithoutExtension(file), System.Globalization.CultureInfo.InvariantCulture) > version)
            {
                bytes += new FileInfo(file).Length;
            }
        }

        return bytes;
    }
}
