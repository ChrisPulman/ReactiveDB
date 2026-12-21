// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using TUnit.Assertions.Enums;

namespace ReactiveDB.Tests;

/// <summary>Checks the durable acknowledgement protocol of file-backed commits, checkpoints, and journal pruning.</summary>
public sealed class DurableCommitTests
{
    /// <summary>Creates the test table.</summary>
    private const string Create = "CREATE TABLE items (id INTEGER PRIMARY KEY)";

    /// <summary>Inserts the first row.</summary>
    private const string InsertFirst = "INSERT INTO items VALUES (1)";

    /// <summary>Inserts the second row.</summary>
    private const string InsertSecond = "INSERT INTO items VALUES (2)";

    /// <summary>Journal segment pattern.</summary>
    private const string Segments = "*.wal";

    /// <summary>Version after the initial checkpoint.</summary>
    private const long Initial = 1;

    /// <summary>Version after one journal segment.</summary>
    private const long FirstSegment = 2;

    /// <summary>Version after two journal segments.</summary>
    private const long SecondSegment = 3;

    /// <summary>Directory flushes in the first journal commit before its rename barrier.</summary>
    private const int JournalPreparation = 2;

    /// <summary>Opens the journal directory, its parent, and then the published segment's directory.</summary>
    private const int JournalCommitBarrier = JournalPreparation + 1;

    /// <summary>Segments present after two journal commits.</summary>
    private const int SeededSegments = 2;

    /// <summary>Flushes staged data before publication and the containing directory before acknowledgement.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task OrdersBarriers()
    {
        var directory = Directory.CreateTempSubdirectory();
        var calls = new ScriptedBarrierCalls();
        try
        {
            var path = Path.Combine(directory.FullName, "durable.dbrx");
            var journal = $"{path}.wal";
            await using (var database = await OpenAsync(path, calls))
            {
                _ = await database.ExecuteSqlAsync(Create, CancellationToken.None);
                await Assert.That(calls.Files).IsEqualTo(1);
                await Assert.That(calls.Flushed).IsEquivalentTo([directory.FullName], CollectionOrdering.Matching);
                _ = await database.ExecuteSqlAsync(InsertFirst, CancellationToken.None);
                _ = await database.ExecuteSqlAsync(InsertSecond, CancellationToken.None);
                await Assert.That(calls.Files).IsEqualTo((int)SecondSegment);
                string[] commits = [directory.FullName, journal, directory.FullName, journal, journal];
                await Assert.That(calls.Flushed).IsEquivalentTo(commits, CollectionOrdering.Matching);
                await database.CheckpointAsync(CancellationToken.None);
                string[] checkpoint = [.. commits, directory.FullName, journal];
                await Assert.That(calls.Flushed).IsEquivalentTo(checkpoint, CollectionOrdering.Matching);
                await Assert.That(Directory.GetFiles(journal)).IsEmpty();
                await database.CheckpointAsync(CancellationToken.None);
                await Assert.That(calls.Flushed.Count).IsEqualTo(checkpoint.Length + 1);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo(SecondSegment);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Publishes nothing when a barrier fails before the rename, and recovers once the barrier succeeds.</summary>
    /// <param name="journalFailure">Whether the journal directory barrier fails rather than the staged file flush.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FailsBeforePublication(bool journalFailure)
    {
        var directory = Directory.CreateTempSubdirectory();
        var calls = new ScriptedBarrierCalls();
        try
        {
            var path = Path.Combine(directory.FullName, "staged.dbrx");
            await using (var database = await OpenAsync(path, calls))
            {
                _ = await database.ExecuteSqlAsync(Create, CancellationToken.None);
                calls.FailFiles = !journalFailure;
                calls.FailDirectory = journalFailure ? IsJournal : static _ => false;
                await Assert.That(async () => await database.ExecuteSqlAsync(InsertFirst, CancellationToken.None)).Throws<IOException>();
                await Assert.That(database.Current.Version).IsEqualTo(Initial);
                await Assert.That(Directory.GetFiles(directory.FullName, "*.tmp", SearchOption.AllDirectories)).IsEmpty();
                await Assert.That(Directory.GetFiles(directory.FullName, Segments, SearchOption.AllDirectories)).IsEmpty();
                calls.FailFiles = false;
                calls.FailDirectory = static _ => false;
                await Assert.That(await database.ExecuteSqlAsync(InsertFirst, CancellationToken.None)).IsEqualTo(1L);
                await Assert.That(database.Current.Version).IsEqualTo(FirstSegment);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo(FirstSegment);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Reports a failed post-rename barrier as indeterminate, never as success, and refuses further writes until reopen.</summary>
    /// <param name="initial">Whether the failing commit is the initial checkpoint rather than a journal segment.</param>
    /// <param name="retry">Whether to enable optimistic conflict replay.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(false, false)]
    [Arguments(true, true)]
    [Arguments(false, true)]
    public async Task ReportsIndeterminateCommit(bool initial, bool retry)
    {
        var directory = Directory.CreateTempSubdirectory();
        var calls = new ScriptedBarrierCalls();
        try
        {
            var path = Path.Combine(directory.FullName, "indeterminate.dbrx");
            var published = initial ? Initial : FirstSegment;
            await using (var database = await OpenAsync(path, calls))
            {
                if (!initial)
                {
                    _ = await database.ExecuteSqlAsync(Create, CancellationToken.None);
                }

                var flushes = 0;
                var failing = initial ? 1 : JournalCommitBarrier;
                calls.FailDirectory = _ =>
                {
                    flushes++;
                    return flushes == failing;
                };
                var failure = await AssertIndeterminateAsync(database, initial ? Create : InsertFirst, retry);
                await Assert.That(failure!.Message).Contains("indeterminate");
                await Assert.That(failure.InnerException).IsTypeOf<IOException>();
                await Assert.That(database.Current.Version).IsEqualTo(published - 1);
                calls.FailDirectory = static _ => false;
                var refused = await Assert.That(async () => await database.ExecuteSqlAsync("CREATE TABLE other (id INTEGER PRIMARY KEY)", CancellationToken.None)).Throws<IOException>();
                await Assert.That(refused!.Message).IsEqualTo(failure.Message);
                await Assert.That(async () => await database.CheckpointAsync(CancellationToken.None)).Throws<IOException>();
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo(published);
            await Assert.That(await reopened.ExecuteSqlAsync(InsertSecond, CancellationToken.None)).IsEqualTo(1L);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Keeps every covered journal segment when the replacement checkpoint's directory barrier fails.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task KeepsJournalWhenCheckpointIsIndeterminate()
    {
        var directory = Directory.CreateTempSubdirectory();
        var calls = new ScriptedBarrierCalls();
        try
        {
            var path = Path.Combine(directory.FullName, "checkpoint.dbrx");
            await using (var database = await OpenAsync(path, calls))
            {
                await SeedAsync(database);
                calls.FailDirectory = candidate => string.Equals(candidate, directory.FullName, StringComparison.Ordinal);
                var failure = await Assert.That(async () => await database.CheckpointAsync(CancellationToken.None)).Throws<IOException>();
                await Assert.That(failure!.Message).Contains($"checkpoint version {SecondSegment}");
                await Assert.That(Directory.GetFiles($"{path}.wal", Segments).Length).IsEqualTo(SeededSegments);
                await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO items VALUES (9)", CancellationToken.None)).Throws<IOException>();
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo(SecondSegment);
            await Assert.That(await reopened.Current.QuerySql("SELECT id FROM items", CancellationToken.None).CountAsync()).IsEqualTo(SeededSegments);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Reports a failed file barrier after an in-place allocated checkpoint as indeterminate and keeps the journal.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReportsIndeterminateInPlaceCheckpoint()
    {
        var directory = Directory.CreateTempSubdirectory();
        var calls = new ScriptedBarrierCalls();
        try
        {
            var path = Path.Combine(directory.FullName, "allocated.dbrx");
            const long latest = SecondSegment + 1;
            await using (var database = await OpenAsync(path, calls))
            {
                await SeedAsync(database);
                await database.CheckpointFormat3Async(CancellationToken.None);
                _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (3)", CancellationToken.None);
                var files = calls.Files;
                var flushed = calls.Flushed.Count;
                calls.FailFiles = true;
                var failure = await Assert.That(async () => await database.CheckpointFormat3Async(CancellationToken.None)).Throws<IOException>();
                await Assert.That(failure!.Message).Contains("indeterminate");
                await Assert.That(failure.Message).Contains($"checkpoint version {latest}");
                await Assert.That(failure.InnerException).IsTypeOf<IOException>();
                await Assert.That(calls.Files).IsEqualTo(files);
                await Assert.That(calls.Flushed.Count).IsEqualTo(flushed);
                await Assert.That(Directory.GetFiles($"{path}.wal", Segments)).IsNotEmpty();
                calls.FailFiles = false;
                var refused = await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO items VALUES (9)", CancellationToken.None)).Throws<IOException>();
                await Assert.That(refused!.Message).IsEqualTo(failure.Message);
                await Assert.That(async () => await database.CheckpointFormat3Async(CancellationToken.None)).Throws<IOException>();
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo(latest);
            await Assert.That(await reopened.Current.QuerySql("SELECT id FROM items", CancellationToken.None).CountAsync()).IsEqualTo(SeededSegments + 1);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Reports a failed journal barrier after pruning as indeterminate.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReportsIndeterminatePrune()
    {
        var directory = Directory.CreateTempSubdirectory();
        var calls = new ScriptedBarrierCalls();
        try
        {
            var path = Path.Combine(directory.FullName, "prune.dbrx");
            await using (var database = await OpenAsync(path, calls))
            {
                await SeedAsync(database);
                calls.FailDirectory = IsJournal;
                var failure = await Assert.That(async () => await database.CheckpointAsync(CancellationToken.None)).Throws<IOException>();
                await Assert.That(failure!.Message).Contains($"journal pruning through version {SecondSegment}");
                await Assert.That(Directory.GetFiles($"{path}.wal", Segments)).IsEmpty();
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo(SecondSegment);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Selects journal directories.</summary>
    /// <param name="directory">Flushed directory.</param>
    /// <returns>Whether the directory is a journal.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsJournal(string directory) => directory.EndsWith(".wal", StringComparison.Ordinal);

    /// <summary>Opens a database with scripted barriers.</summary>
    /// <param name="path">Checkpoint path.</param>
    /// <param name="calls">Scripted calls.</param>
    /// <returns>Open database.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ValueTask<DatabaseFile> OpenAsync(string path, ScriptedBarrierCalls calls) =>
        DatabaseFile.OpenCoreAsync(path, new(), DatabaseFile.WriteFileAsync, CheckpointPages.WriteAsync, new(calls), CancellationToken.None);

    /// <summary>Commits a table and two rows, leaving two journal segments.</summary>
    /// <param name="database">Open database.</param>
    /// <returns>Completion.</returns>
    private static async Task SeedAsync(DatabaseFile database)
    {
        _ = await database.ExecuteSqlAsync(Create, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(InsertFirst, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(InsertSecond, CancellationToken.None);
    }

    /// <summary>Checks that a failed durability barrier never replays the callback.</summary>
    /// <param name="database">Handle with an injected directory flush failure.</param>
    /// <param name="sql">Statement to publish.</param>
    /// <param name="retry">Whether to enable optimistic retries.</param>
    /// <returns>The publication failure.</returns>
    private static async Task<IOException> AssertIndeterminateAsync(DatabaseFile database, string sql, bool retry)
    {
        if (!retry)
        {
            return (await Assert.That(async () => await database.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<IOException>())!;
        }

        const int attempts = 3;
        var options = new DatabaseWriteRetryOptions(attempts, TimeSpan.Zero, TimeSpan.FromMinutes(1));
        var calls = 0;
        var error = await Assert.That(async () => await database.WriteWithRetryAsync(
            async (transaction, attempt, token) =>
            {
                calls++;
                _ = await transaction.ExecuteSqlAsync(sql, token);
            },
            options,
            CancellationToken.None)).Throws<IOException>();
        await Assert.That(calls).IsEqualTo(1);
        return error!;
    }
}
