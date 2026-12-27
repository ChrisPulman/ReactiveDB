// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies both key rotations with pinned snapshots, active work and interruption at every storage step.</summary>
public sealed class EncryptedRotationTests
{
    /// <summary>First row added after the initial checkpoint.</summary>
    private const int LaterRow = 1000;

    /// <summary>Row added during a rotation.</summary>
    private const int ConcurrentRow = 2000;

    /// <summary>Row added after recovery.</summary>
    private const int RecoveredRow = 3000;

    /// <summary>Number of background readers.</summary>
    private const int Readers = 2;

    /// <summary>Bounds background readers when a test fails.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(1);

    /// <summary>Rotates keys while a snapshot is pinned and readers are active, then requires only the new key.</summary>
    /// <param name="rewrite">Whether to rotate the data key too.</param>
    /// <param name="layout">Checkpoint format, which a rotation keeps.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, (int)CheckpointLayout.Legacy)]
    [Arguments(false, (int)CheckpointLayout.Format3)]
    [Arguments(true, (int)CheckpointLayout.Paged)]
    [Arguments(true, (int)CheckpointLayout.Format3)]
    public async Task RotationKeepsReadersAndRetiresTheOldKey(bool rewrite, int layout)
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        using var old = EncryptedFixture.Ring();
        using var fresh = new DatabaseKeyRing(EncryptedFixture.SecondKey, EncryptedFixture.Key(EncryptedFixture.SecondSeed));
        var backup = Path.Combine(fixture.Root, "backup.dbrx");
        await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, ring))
        {
            await EncryptedFixture.SeedAsync(database);
            await EncryptedFixture.CheckpointAsync(database, layout);
            await EncryptedFixture.InsertAsync(database, LaterRow);
            await DatabaseBackup.WriteAsync(database.Current, backup, new(), ring, CancellationToken.None);
            var pages = await File.ReadAllBytesAsync(fixture.Database);
            var pinned = database.Current;
            ring.Rotate(EncryptedFixture.SecondKey, EncryptedFixture.Key(EncryptedFixture.SecondSeed));
            using var stop = new CancellationTokenSource(Limit);
            var readers = new Task[Readers];
            for (var index = 0; index < readers.Length; index++)
            {
                readers[index] = Task.Run(() => ReadUntilStoppedAsync(database, pinned, stop.Token), CancellationToken.None);
            }

            try
            {
                await RotateAsync(database, rewrite);
            }
            finally
            {
                await stop.CancelAsync();
            }

            await Task.WhenAll(readers);
            await Assert.That(await EncryptedFixture.CountAsync(pinned)).IsEqualTo(EncryptedFixture.SeededRows + 1);
            await Assert.That(database.EncryptionStatus!.Value.KeyId).IsEqualTo(EncryptedFixture.SecondKey);
            await Assert.That(database.EncryptionStatus.Value.RotationPending).IsFalse();
            var rotated = await File.ReadAllBytesAsync(fixture.Database);
            await Assert.That(rotated.AsSpan(CheckpointPageFile.PageSize).SequenceEqual(pages.AsSpan(CheckpointPageFile.PageSize))).IsEqualTo(!rewrite);
            await Assert.That(ProtectedHead.Parse(rotated[..CheckpointPageFile.PageSize], ProtectedRole.Checkpoint).Layout).IsEqualTo((CheckpointLayout)layout);
            await EncryptedFixture.InsertAsync(database, ConcurrentRow);
        }

        const int added = 2;
        await Assert.That(async () => await EncryptedFixture.OpenAsync(fixture.Database, old)).Throws<DatabaseKeyException>();
        await using (var reopened = await EncryptedFixture.OpenAsync(fixture.Database, fresh))
        {
            await Assert.That(await EncryptedFixture.CountAsync(reopened.Current)).IsEqualTo(EncryptedFixture.SeededRows + added);
        }

        await using var saved = await EncryptedFixture.OpenAsync(backup, old);
        await Assert.That(await EncryptedFixture.CountAsync(saved.Current)).IsEqualTo(EncryptedFixture.SeededRows + 1);
    }

    /// <summary>Recovers from a copy of the files taken before every write, flush, rename and directory flush of a rotation.</summary>
    /// <param name="rewrite">Whether to rotate the data key too.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EveryCrashStateRecovers(bool rewrite)
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        var recorder = new EncryptedStepRecorder(fixture.Database);
        await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, ring, recorder))
        {
            await PrepareAsync(database, ring);
            recorder.Copies = Path.Combine(fixture.Root, "states");
            recorder.Enabled = true;
            await RotateAsync(database, rewrite);
            recorder.Enabled = false;
        }

        foreach (var step in new[] { "write", "flush", "rename", "directory" })
        {
            await Assert.That(recorder.Steps).Contains(step);
        }

        var audit = new EncryptedNonceAudit();
        var pending = 0;
        foreach (var state in recorder.States)
        {
            await using (var recovered = await EncryptedFixture.OpenAsync(state, ring))
            {
                await Assert.That(await EncryptedFixture.CountAsync(recovered.Current)).IsEqualTo(EncryptedFixture.SeededRows + 1);
                pending += recovered.EncryptionStatus!.Value.RotationPending ? 1 : 0;
                await EncryptedFixture.InsertAsync(recovered, RecoveredRow);
                await recovered.RotateDataKeyAsync(CancellationToken.None);
                await Assert.That(recovered.EncryptionStatus!.Value.RotationPending).IsFalse();
            }

            audit.Add(state);
            await VerifyAsync(state, ring, 1);
        }

        await Assert.That(pending > 0).IsEqualTo(rewrite);
        await Assert.That(audit.FileKeys).IsEqualTo(recorder.States.Count);
        await Assert.That(audit.Reused).IsFalse();
    }

    /// <summary>Fails each storage step once and checks the open handle and the recovered file.</summary>
    /// <param name="rewrite">Whether to rotate the data key too.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EveryFailedStepCanBeRepeated(bool rewrite)
    {
        var steps = await CountStepsAsync(rewrite);
        await Assert.That(steps).IsGreaterThan(0);
        for (var step = 0; step < steps; step++)
        {
            using var fixture = new EncryptedFixture();
            using var ring = EncryptedFixture.Ring();
            var recorder = new EncryptedStepRecorder(fixture.Database) { FailAt = step };
            var added = 0;
            await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, ring, recorder))
            {
                await PrepareAsync(database, ring);
                var pinned = database.Current;
                recorder.Enabled = true;
                await Assert.That(async () => await RotateAsync(database, rewrite)).Throws<IOException>();
                recorder.Enabled = false;
                await Assert.That(await EncryptedFixture.CountAsync(pinned)).IsEqualTo(EncryptedFixture.SeededRows + 1);
                if (recorder.Steps[step] == "directory")
                {
                    // The rename is visible, but its durability is unknown. The handle refuses writes until the file is opened again.
                    await Assert.That(async () => await EncryptedFixture.InsertAsync(database, ConcurrentRow)).ThrowsException();
                    await Assert.That(async () => await RotateAsync(database, rewrite)).ThrowsException();
                }
                else
                {
                    await EncryptedFixture.InsertAsync(database, ConcurrentRow);
                    added++;
                    await RotateAsync(database, rewrite);
                    await Assert.That(database.EncryptionStatus!.Value.RotationPending).IsFalse();
                }
            }

            await Assert.That(Array.Exists(fixture.Files(), static path => path.EndsWith(".tmp", StringComparison.Ordinal))).IsFalse();
            await VerifyAsync(fixture.Database, ring, added);
            var audit = new EncryptedNonceAudit();
            audit.AddAll(fixture);
            await Assert.That(audit.Reused).IsFalse();
        }
    }

    /// <summary>Stages a commit again when a rotation replaces its keys, for the first commit and for a journal segment.</summary>
    /// <param name="initial">Whether the interrupted commit creates the file.</param>
    /// <param name="rewrite">Whether to rotate the data key too.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task CommitDuringRotationUsesCurrentKeys(bool initial, bool rewrite)
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        using var fresh = new DatabaseKeyRing(EncryptedFixture.SecondKey, EncryptedFixture.Key(EncryptedFixture.SecondSeed));
        var recorder = new EncryptedStepRecorder(fixture.Database);
        await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, ring, recorder))
        {
            if (!initial)
            {
                await EncryptedFixture.SeedAsync(database);
            }

            ring.Rotate(EncryptedFixture.SecondKey, EncryptedFixture.Key(EncryptedFixture.SecondSeed));
            recorder.OnWrite = () => RotateAsync(database, rewrite);
            if (initial)
            {
                await EncryptedFixture.SeedAsync(database);
            }

            await EncryptedFixture.InsertAsync(database, ConcurrentRow);
            await Assert.That(recorder.Waiting).IsFalse();
        }

        await VerifyAsync(fixture.Database, fresh, 0);
    }

    /// <summary>Commits while the rewritten content is staged.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CommitDuringRewriteStaysInJournal()
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        var recorder = new EncryptedStepRecorder(fixture.Database);
        await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, ring, recorder))
        {
            await PrepareAsync(database, ring);
            recorder.OnWrite = () =>
            {
                // The first observed write belongs to the envelope. Commit during the next one, when the new key is active.
                recorder.OnWrite = () => InsertDuringRotationAsync(recorder, database);
                return Task.CompletedTask;
            };
            await database.RotateDataKeyAsync(CancellationToken.None);
            await Assert.That(database.EncryptionStatus!.Value.RotationPending).IsFalse();
        }

        await VerifyAsync(fixture.Database, ring, 1);
    }

    /// <summary>Finishes an interrupted rewrite after reopening and refuses a file that was replaced behind the open handle.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReplacedFileIsNotRewrapped()
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        var other = Path.Combine(fixture.Root, "other.dbrx");
        await using (var foreign = await EncryptedFixture.OpenAsync(other, ring))
        {
            await EncryptedFixture.SeedAsync(foreign);
        }

        await using var database = await EncryptedFixture.OpenAsync(fixture.Database, ring);
        await EncryptedFixture.SeedAsync(database);
        var original = await File.ReadAllBytesAsync(fixture.Database);
        File.Copy(other, fixture.Database, true);
        await Assert.That(async () => await database.RotateWrappingKeyAsync(CancellationToken.None)).Throws<InvalidDataException>();
        await File.WriteAllBytesAsync(fixture.Database, original[..^1]);
        await Assert.That(async () => await database.RotateWrappingKeyAsync(CancellationToken.None)).Throws<InvalidDataException>();
        await File.WriteAllBytesAsync(fixture.Database, original);
        await database.RotateWrappingKeyAsync(CancellationToken.None);
    }

    /// <summary>Leaves the database unchanged when the host cannot supply its new key or cancels.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HostFailureKeepsCurrentKeys()
    {
        using var fixture = new EncryptedFixture();
        var ring = EncryptedFixture.Ring();
        await using var database = await EncryptedFixture.OpenAsync(fixture.Database, ring);
        await EncryptedFixture.SeedAsync(database);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.That(async () => await database.RotateDataKeyAsync(cancelled.Token)).Throws<OperationCanceledException>();
        var before = await File.ReadAllBytesAsync(fixture.Database);
        ring.Dispose();
        await Assert.That(async () => await database.RotateDataKeyAsync(CancellationToken.None)).Throws<DatabaseKeyException>();
        await Assert.That(async () => await database.RotateWrappingKeyAsync(CancellationToken.None)).Throws<DatabaseKeyException>();
        await Assert.That((await File.ReadAllBytesAsync(fixture.Database)).AsSpan().SequenceEqual(before)).IsTrue();
        await EncryptedFixture.InsertAsync(database, LaterRow);
        await Assert.That(await EncryptedFixture.CountAsync(database.Current)).IsEqualTo(EncryptedFixture.SeededRows + 1);
    }

    /// <summary>Continues a restored backup beside its original without repeating a key and nonce pair.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RestoredCopiesNeverRepeatNonces()
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        var backup = Path.Combine(fixture.Root, "backup.dbrx");
        var restored = Path.Combine(fixture.Root, "restored.dbrx");
        var copied = Path.Combine(fixture.Root, "copied.dbrx");
        var audit = new EncryptedNonceAudit();
        await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, ring))
        {
            await EncryptedFixture.SeedAsync(database);
            await DatabaseBackup.WriteAsync(database.Current, backup, new(), ring, CancellationToken.None);
            EncryptedFixture.Copy(fixture.Database, copied);
            await EncryptedFixture.InsertAsync(database, LaterRow);
            audit.AddAll(fixture);
            await database.CheckpointPagedAsync(CancellationToken.None);
        }

        await using (var source = File.OpenRead(backup))
        {
            await DatabaseRestore.RestoreAsync(source, restored, new(), ring, CancellationToken.None);
        }

        var expected = await File.ReadAllBytesAsync(backup);
        var actual = await File.ReadAllBytesAsync(restored);
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
        foreach (var path in new[] { restored, copied })
        {
            await using var database = await EncryptedFixture.OpenAsync(path, ring);
            await EncryptedFixture.InsertAsync(database, LaterRow);
            audit.AddAll(fixture);
            await database.CheckpointFormat3Async(CancellationToken.None);
        }

        audit.AddAll(fixture);

        // Three journals for the original, one for each continued copy, two shared by the raw copy, and all checkpoints.
        const int distinctFiles = 10;
        await Assert.That(audit.Reused).IsFalse();
        await Assert.That(audit.FileKeys).IsEqualTo(distinctFiles);
        await Assert.That(audit.Pairs).IsGreaterThan(audit.FileKeys);
    }

    /// <summary>Seeds a checkpoint plus one journal segment and adds the second host key.</summary>
    /// <param name="database">New database.</param>
    /// <param name="ring">Host keys.</param>
    /// <returns>Completion.</returns>
    private static async Task PrepareAsync(DatabaseFile database, DatabaseKeyRing ring)
    {
        await EncryptedFixture.SeedAsync(database);
        await database.CheckpointPagedAsync(CancellationToken.None);
        await EncryptedFixture.InsertAsync(database, LaterRow);
        ring.Rotate(EncryptedFixture.SecondKey, EncryptedFixture.Key(EncryptedFixture.SecondSeed));
    }

    /// <summary>Counts the storage steps of one rotation.</summary>
    /// <param name="rewrite">Whether to rotate the data key too.</param>
    /// <returns>Number of steps.</returns>
    private static async Task<int> CountStepsAsync(bool rewrite)
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        var recorder = new EncryptedStepRecorder(fixture.Database);
        await using var database = await EncryptedFixture.OpenAsync(fixture.Database, ring, recorder);
        await PrepareAsync(database, ring);
        recorder.Enabled = true;
        await RotateAsync(database, rewrite);
        recorder.Enabled = false;
        return recorder.Steps.Count;
    }

    /// <summary>Commits one row without treating the commit's own write as another trigger.</summary>
    /// <param name="recorder">Observed storage.</param>
    /// <param name="database">Database under rotation.</param>
    /// <returns>Completion of the commit.</returns>
    private static Task InsertDuringRotationAsync(EncryptedStepRecorder recorder, DatabaseFile database)
    {
        recorder.OnWrite = null;
        return EncryptedFixture.InsertAsync(database, ConcurrentRow);
    }

    /// <summary>Runs one of the two rotations.</summary>
    /// <param name="database">Open database.</param>
    /// <param name="rewrite">Whether to rotate the data key too.</param>
    /// <returns>Completion.</returns>
    private static async Task RotateAsync(DatabaseFile database, bool rewrite)
    {
        if (rewrite)
        {
            await database.RotateDataKeyAsync(CancellationToken.None);
            return;
        }

        await database.RotateWrappingKeyAsync(CancellationToken.None);
    }

    /// <summary>Reads the pinned and the current catalog until the rotation ends.</summary>
    /// <param name="database">Open database.</param>
    /// <param name="pinned">Older snapshot.</param>
    /// <param name="token">Ends the reader.</param>
    /// <returns>Completion.</returns>
    private static async Task ReadUntilStoppedAsync(DatabaseFile database, DatabaseSnapshot pinned, CancellationToken token)
    {
        do
        {
            await Assert.That(await EncryptedFixture.CountAsync(pinned)).IsEqualTo(EncryptedFixture.SeededRows + 1);
            await Assert.That(await EncryptedFixture.CountAsync(database.Current)).IsEqualTo(EncryptedFixture.SeededRows + 1);
        }
        while (!token.IsCancellationRequested);
    }

    /// <summary>Opens a database again and checks its rows.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="provider">Host keys.</param>
    /// <param name="added">Rows added after the prepared state.</param>
    /// <returns>Completion.</returns>
    private static async Task VerifyAsync(string path, IDatabaseKeyProvider provider, int added)
    {
        await using var reopened = await EncryptedFixture.OpenAsync(path, provider);
        await Assert.That(await EncryptedFixture.CountAsync(reopened.Current)).IsEqualTo(EncryptedFixture.SeededRows + 1 + added);
        await Assert.That(reopened.EncryptionStatus!.Value.KeyId).IsEqualTo(EncryptedFixture.SecondKey);
    }
}
