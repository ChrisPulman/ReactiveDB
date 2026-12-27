// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Win32.SafeHandles;

namespace ReactiveDB.Tests;

/// <summary>Checks rename retry limits and recovery when publication cannot rename a staged file.</summary>
public sealed class StorageReplacementTests
{
    /// <summary>HRESULT for a sharing violation.</summary>
    private const int SharingViolation = unchecked((int)0x80070020);

    /// <summary>HRESULT for a disk-full error.</summary>
    private const int DiskFull = unchecked((int)0x80070070);

    /// <summary>Placeholder source passed to the simulated rename.</summary>
    private const string StagedPath = "staged";

    /// <summary>Placeholder destination passed to the simulated rename.</summary>
    private const string DestinationPath = "destination";

    /// <summary>Pattern for published journal segments.</summary>
    private const string JournalPattern = "*.wal";

    /// <summary>Exception data key holding an unpublished staging cleanup failure.</summary>
    private const string StagingCleanupFailure = "ReactiveDB.StagingCleanupFailure";

    /// <summary>Number of attempts when the first retry resolves a denial.</summary>
    private const int FirstRetry = 2;

    /// <summary>Committed value expected after replay.</summary>
    private const int ItemId = 42;

    /// <summary>Retries either transient code and preserves the first exception on exhaustion.</summary>
    /// <param name="accessDenied">Use access denied instead of a sharing violation.</param>
    /// <param name="permanent">Keep failing after the initial attempt.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(false, false)]
    [Arguments(true, true)]
    [Arguments(false, true)]
    public async Task WindowsDenial(bool accessDenied, bool permanent)
    {
        Exception first = accessDenied ? new UnauthorizedAccessException() : new IOException(null, SharingViolation);
        var attempts = 0;
        Action run = () => FileReplacement.Move(StagedPath, DestinationPath, true, true, Move, CancellationToken.None);
        if (permanent)
        {
            var thrown = await Assert.That(run).Throws<Exception>();
            await Assert.That(thrown).IsSameReferenceAs(first);
            await Assert.That(attempts).IsGreaterThan(FirstRetry);
        }
        else
        {
            run();
            await Assert.That(attempts).IsEqualTo(FirstRetry);
        }

        void Move(string staged, string destination, bool overwrite)
        {
            _ = staged;
            _ = destination;
            _ = overwrite;
            attempts++;
            if (attempts == 1)
            {
                throw first;
            }

            if (permanent)
            {
                throw new IOException("Still denied.", SharingViolation);
            }
        }
    }

    /// <summary>Propagates other I/O failures or denials from a non-Windows policy.</summary>
    /// <param name="windows">Whether to use the Windows policy.</param>
    /// <param name="failOnRetry">Whether the first failure is a sharing violation.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task OtherFailure(bool windows, bool failOnRetry)
    {
        var failure = new IOException(null, windows ? DiskFull : SharingViolation);
        var attempts = 0;
        var thrown = await Assert.That(() => FileReplacement.Move(StagedPath, DestinationPath, false, windows, Move, CancellationToken.None)).Throws<IOException>();
        await Assert.That(thrown).IsSameReferenceAs(failure);
        await Assert.That(attempts).IsEqualTo(failOnRetry ? FirstRetry : 1);

        void Move(string staged, string destination, bool overwrite)
        {
            _ = staged;
            _ = destination;
            _ = overwrite;
            attempts++;
            if (attempts == 1 && failOnRetry)
            {
                throw new IOException(null, SharingViolation);
            }

            throw failure;
        }
    }

    /// <summary>Observes cancellation before a first rename or before retrying a denial.</summary>
    /// <param name="beforeRename">Whether the token is already cancelled at entry.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancelsPendingRetry(bool beforeRename)
    {
        using var cancellation = new CancellationTokenSource();
        if (beforeRename)
        {
            await cancellation.CancelAsync();
        }

        var attempts = 0;
        var thrown = await Assert.That(() => FileReplacement.Move(StagedPath, DestinationPath, true, true, Move, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(thrown!.CancellationToken).IsEqualTo(cancellation.Token);
        await Assert.That(attempts).IsEqualTo(beforeRename ? 0 : 1);

        void Move(string staged, string destination, bool overwrite)
        {
            _ = staged;
            _ = destination;
            _ = overwrite;
            attempts++;
            cancellation.Cancel();
            throw new UnauthorizedAccessException();
        }
    }

    /// <summary>Preserves the rename error when a foreign handle also prevents deleting staging.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DirectoryCleanupPreservesPublicationError()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var root = new TransferRoot();
        var staging = Directory.CreateDirectory(root.Combine("staging")).FullName;
        await using var handle = File.Create(Path.Combine(staging, "held"));
        var original = new UnauthorizedAccessException();
        FileReplacement.DeleteStagedDirectory(staging, original);
        await Assert.That(original.Data[StagingCleanupFailure]).IsNotNull();
        await Assert.That(() => FileReplacement.DeleteStagedDirectory(staging, null)).Throws<IOException>();
    }

    /// <summary>Keeps the first failure when Windows refuses to delete a read-only staged entry.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReadOnlyDirectoryCleanupPreservesPublicationError()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var root = new TransferRoot();
        var staging = Directory.CreateDirectory(root.Combine("staging")).FullName;
        var item = Path.Combine(staging, "read-only");
        await File.WriteAllTextAsync(item, "retained");
        var attributes = File.GetAttributes(item);
        File.SetAttributes(item, attributes | FileAttributes.ReadOnly);
        try
        {
            var original = new IOException();
            FileReplacement.DeleteStagedDirectory(staging, original);
            await Assert.That(original.Data[StagingCleanupFailure]).IsTypeOf<UnauthorizedAccessException>();
        }
        finally
        {
            File.SetAttributes(item, attributes);
        }
    }

    /// <summary>Attaches each filesystem cleanup error to the publication failure on every platform.</summary>
    /// <param name="denied">Whether cleanup is denied instead of failing with an input or output error.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CleanupErrorJoinsPublicationFailure(bool denied)
    {
        Exception cleanup = denied ? new UnauthorizedAccessException() : new IOException();
        var original = new IOException();
        FileReplacement.Discard(StagedPath, original, _ => throw cleanup);
        await Assert.That(original.Data[StagingCleanupFailure]).IsSameReferenceAs(cleanup);
        var thrown = await Assert.That(() => FileReplacement.Discard(StagedPath, null, _ => throw cleanup)).Throws<Exception>();
        await Assert.That(thrown).IsSameReferenceAs(cleanup);
    }

    /// <summary>Retains cleanup access denied and lets invalid cleanup arguments propagate.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CleanupFailurePreservesPublicationError()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var original = new IOException();
            FileReplacement.DeleteStaged(directory.FullName, original);
            await Assert.That(original.Data[StagingCleanupFailure]).IsTypeOf<UnauthorizedAccessException>();
            await Assert.That(() => FileReplacement.DeleteStaged(string.Empty, original)).Throws<ArgumentException>();
        }
        finally
        {
            directory.Delete();
        }
    }

    /// <summary>Preserves the checkpoint and its journal when Windows refuses to replace the checkpoint.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReopensAfterCheckpointDenial()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "locked.dbrx");
        try
        {
            long version;
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY)", CancellationToken.None);
                _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (42)", CancellationToken.None);
                version = database.Current.Version;
                var checkpoint = await File.ReadAllBytesAsync(path, CancellationToken.None);
                var journals = Directory.GetFiles(directory.FullName, JournalPattern, SearchOption.AllDirectories);
                await Assert.That(journals).IsNotEmpty();
                await using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    await Assert.That(() => database.CheckpointAsync(CancellationToken.None).AsTask()).Throws<UnauthorizedAccessException>();
                }

                await Assert.That(database.Current.Version).IsEqualTo(version);
                var retained = await File.ReadAllBytesAsync(path, CancellationToken.None);
                await Assert.That(retained.AsSpan().SequenceEqual(checkpoint)).IsTrue();
                await Assert.That(Directory.GetFiles(directory.FullName, JournalPattern, SearchOption.AllDirectories)).IsEquivalentTo(journals);
                await Assert.That(Directory.GetFiles(directory.FullName, "*.tmp", SearchOption.AllDirectories)).IsEmpty();
            }

            await using (var replayed = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await Assert.That(replayed.Current.Version).IsEqualTo(version);
                var row = await replayed.Current.QuerySql("SELECT id FROM items", CancellationToken.None).SingleAsync();
                await Assert.That(row["id"]).IsEqualTo(ItemId);
                await replayed.CheckpointAsync(CancellationToken.None);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo(version);
            await Assert.That(Directory.GetFiles(directory.FullName, JournalPattern, SearchOption.AllDirectories)).IsEmpty();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Leaves a staged but denied journal unpublished and retains both filesystem errors.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReopensAfterJournalDenial()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "locked.dbrx");
        SafeFileHandle? blocker = null;
        try
        {
            long version;
            await using (var seed = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await seed.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY)", CancellationToken.None);
                version = seed.Current.Version;
            }

            await using (var database = await DatabaseFile.OpenCoreAsync(path, new(), StageAndLockAsync, CancellationToken.None))
            {
                var failure = await Assert.That(() => database.ExecuteSqlAsync("INSERT INTO items VALUES (42)", CancellationToken.None).AsTask()).Throws<IOException>();
                await Assert.That(failure!.HResult).IsEqualTo(SharingViolation);
                await Assert.That(failure.Data[StagingCleanupFailure]).IsTypeOf<IOException>();
                await Assert.That(database.Current.Version).IsEqualTo(version);
            }

            blocker!.Dispose();
            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo(version);
            var rows = await reopened.Current.QuerySql("SELECT id FROM items", CancellationToken.None).ToArrayAsync();
            await Assert.That(rows).IsEmpty();

            async ValueTask StageAndLockAsync(string staged, ReadOnlyMemory<byte> payload, CancellationToken token)
            {
                await DatabaseFile.WriteFileAsync(staged, payload, token);
                blocker = File.OpenHandle(staged, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                await Assert.That(() => FileReplacement.DeleteStaged(staged, null)).Throws<IOException>();
            }
        }
        finally
        {
            blocker?.Dispose();
            directory.Delete(true);
        }
    }
}
