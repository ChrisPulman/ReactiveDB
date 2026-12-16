// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises checkpoint cancellation and recovery of journaled databases.</summary>
public sealed class JournalCancellationTests
{
    /// <summary>Test value for SecondKey.</summary>
    private const int SecondKey = 2;

    /// <summary>Test value for ThirdKey.</summary>
    private const int ThirdKey = 3;

    /// <summary>Rows stored by the tests.</summary>
    private static readonly TableDefinition<int, int> Items = new TableDefinition<int, int>("items", static row => row).WithColumn("id", static row => row);

    /// <summary>Checks a cancelled checkpoint preserves the committed journal and state.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CancelledCheckpointPreservesJournal() =>
        WithPathAsync(static async path =>
        {
            var schema = CreateSchema();
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                await CreateAndAppendAsync(database);
                var segment = Path.Combine($"{path}.wal", $"{database.Current.Version:D20}.wal");
                var bytes = await File.ReadAllBytesAsync(segment);
                using var cancellation = new CancellationTokenSource();
                await cancellation.CancelAsync();
                await Assert.That(async () => await database.CheckpointAsync(cancellation.Token)).Throws<OperationCanceledException>();
                await Assert.That((await File.ReadAllBytesAsync(segment)).SequenceEqual(bytes)).IsTrue();
                await Assert.That(database.Current.Version).IsEqualTo(SecondKey);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo(SecondKey);
            await Assert.That(reopened.Current.Open(Items).Current.Rows.Count).IsEqualTo(SecondKey);
        });

    /// <summary>Checks checkpointing an untouched database is a no-op.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CheckpointBeforeFirstCommitDoesNothing() =>
        WithPathAsync(static async path =>
        {
            await using (var database = await DatabaseFile.OpenAsync(path, CreateSchema(), CancellationToken.None))
            {
                await database.CheckpointAsync(CancellationToken.None);
                await Assert.That(database.Current.Version).IsEqualTo(0L);
                await Assert.That(File.Exists(path)).IsFalse();
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, CreateSchema(), CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo(0L);
        });

    /// <summary>Checks a disposed database rejects checkpoint requests.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CheckpointAfterDisposalIsRejected() =>
        WithPathAsync(static async path =>
        {
            var database = await DatabaseFile.OpenAsync(path, CreateSchema(), CancellationToken.None);
            await database.DisposeAsync();
            await Assert.That(async () => await database.CheckpointAsync(CancellationToken.None)).Throws<ObjectDisposedException>();
        });

    /// <summary>Checks that obsolete segments left after compaction are ignored when reopening.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ObsoleteSegmentAfterCheckpointIsIgnored() =>
        WithPathAsync(static async path =>
        {
            var schema = CreateSchema();
            string segment;
            byte[] bytes;
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                await CreateAndAppendAsync(database);
                segment = Path.Combine($"{path}.wal", $"{database.Current.Version:D20}.wal");
                bytes = await File.ReadAllBytesAsync(segment);
                await database.CheckpointAsync(CancellationToken.None);
                await Assert.That(File.Exists(segment)).IsFalse();
            }

            _ = Directory.CreateDirectory($"{path}.wal");
            await File.WriteAllBytesAsync(segment, bytes);
            await using var reopened = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo(SecondKey);
            await Assert.That(reopened.Current.Open(Items).Current.Rows.Count).IsEqualTo(SecondKey);
            await Assert.That(reopened.Current.Open(Items).Current.Rows[SecondKey]).IsEqualTo(SecondKey);
        });

    /// <summary>Checks a cancelled write leaves existing journal data intact.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CancelledWritePreservesExistingJournal() =>
        WithPathAsync(static async path =>
        {
            var schema = CreateSchema();
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                await CreateAndAppendAsync(database);
                var segment = Path.Combine($"{path}.wal", $"{database.Current.Version:D20}.wal");
                var bytes = await File.ReadAllBytesAsync(segment);
                using var cancellation = new CancellationTokenSource();
                await cancellation.CancelAsync();
                await Assert.That(async () => await database.WriteAsync(
                    static async (transaction, token) =>
                    {
                        _ = await transaction.Open(Items).InsertAsync([ThirdKey], token);
                    },
                    cancellation.Token)).Throws<OperationCanceledException>();
                await Assert.That(database.Current.Version).IsEqualTo(SecondKey);
                await Assert.That((await File.ReadAllBytesAsync(segment)).SequenceEqual(bytes)).IsTrue();
                await Assert.That(File.Exists(Path.Combine($"{path}.wal", $"{ThirdKey:D20}.wal"))).IsFalse();
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo(SecondKey);
            await Assert.That(reopened.Current.Open(Items).Current.Rows.Count).IsEqualTo(SecondKey);
        });

    /// <summary>A slow checkpoint cannot prune a later commit or replace a newer checkpoint.</summary>
    /// <param name="compactAgain">Whether a second checkpoint overtakes the first.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ConcurrentCheckpoint(bool compactAgain) =>
        WithPathAsync(async path =>
        {
            const int participants = 2;
            using var barrier = new Barrier(participants);
            var converter = new JournalBarrierConverter(barrier);
            var options = new System.Text.Json.JsonSerializerOptions { Converters = { converter } };
            var schema = new DatabaseSchema().Register(Items, new StorageJsonContext(options).Int32Array);
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                await CreateAndAppendAsync(database);
                converter.Arm();
                var checkpoint = Task.Run(async () => await database.CheckpointAsync(CancellationToken.None));
                converter.Meet();
                try
                {
                    _ = await database.WriteAsync(
                        static async (transaction, token) =>
                        {
                            _ = await transaction.Open(Items).InsertAsync([ThirdKey], token);
                        },
                        CancellationToken.None);
                    if (compactAgain)
                    {
                        await database.CheckpointAsync(CancellationToken.None);
                    }
                }
                finally
                {
                    converter.Meet();
                    await checkpoint;
                }

                var segment = Path.Combine($"{path}.wal", $"{ThirdKey:D20}.wal");
                await Assert.That(File.Exists(segment)).IsEqualTo(!compactAgain);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(restored.Current.Open(Items).Current.Rows.Count).IsEqualTo(ThirdKey);
        });

    /// <summary>Creates a checkpoint followed by one journal segment.</summary>
    /// <param name="database">The database.</param>
    /// <returns>The operation task.</returns>
    private static async Task CreateAndAppendAsync(DatabaseFile database)
    {
        _ = await database.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.Create(Items).InsertAsync([1], token);
            },
            CancellationToken.None);
        _ = await database.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.Open(Items).InsertAsync([SecondKey], token);
            },
            CancellationToken.None);
    }

    /// <summary>Creates the schema used by the tests.</summary>
    /// <returns>The schema.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static DatabaseSchema CreateSchema() => new DatabaseSchema().Register(Items, StorageJsonContext.Default.Int32Array);

    /// <summary>Runs an action with an isolated temporary database path.</summary>
    /// <param name="action">The test action.</param>
    /// <returns>The test task.</returns>
    private static async Task WithPathAsync(Func<string, Task> action)
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        try
        {
            await action(Path.Combine(directory, "database.dbrx"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
