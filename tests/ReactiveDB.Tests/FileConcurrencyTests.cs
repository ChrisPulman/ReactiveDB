// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises file-backed transaction isolation and notification.</summary>
public sealed class FileConcurrencyTests
{
    /// <summary>Name of the persisted checkpoint.</summary>
    private const string DatabaseFileName = "database.json";

    /// <summary>Winning primary key.</summary>
    private const int Winner = 2;

    /// <summary>Cancelled primary key.</summary>
    private const int Cancelled = 3;

    /// <summary>Bound on waiting for notifications.</summary>
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    /// <summary>Table used by the transaction tests.</summary>
    private static readonly TableDefinition<int, int> Source = new("source", static id => id);

    /// <summary>Checks that both watchers receive the committed snapshot and stale writes cannot overwrite it.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConcurrentCommitPublishesOnlyWinningSnapshot()
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, DatabaseFileName);
        try
        {
            var schema = new DatabaseSchema().Register(Source, StorageJsonContext.Default.Int32Array);
            await using var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            using var writeCancellation = new CancellationTokenSource(WaitLimit);
            using var producer = new CancellationTokenSource(WaitLimit);
            using var consumer = new CancellationTokenSource();
            await using var normal = database.WatchAsync(writeCancellation.Token).GetAsyncEnumerator();
            await using var linked = database.WatchAsync(producer.Token).GetAsyncEnumerator(consumer.Token);
            await Assert.That(await normal.MoveNextAsync()).IsTrue();
            await Assert.That(await linked.MoveNextAsync()).IsTrue();
            var initial = database.Current;
            var normalUpdate = normal.MoveNextAsync().AsTask();
            var linkedUpdate = linked.MoveNextAsync().AsTask();
            var callbackCount = 0;
            await Assert.That(async () => await database.WriteAsync(
                async (outer, token) =>
                {
                    callbackCount++;
                    _ = await outer.Create(Source).InsertAsync([1], token);
                    _ = await database.WriteAsync(
                        static async (inner, innerToken) =>
                        {
                            _ = await inner.Create(Source).InsertAsync([Winner], innerToken);
                        },
                        token);
                },
                writeCancellation.Token)).Throws<InvalidOperationException>();
            await Assert.That(callbackCount).IsEqualTo(1);
            await Assert.That(await normalUpdate.WaitAsync(WaitLimit)).IsTrue();
            await Assert.That(await linkedUpdate.WaitAsync(WaitLimit)).IsTrue();
            await Assert.That(initial.Version).IsEqualTo(0L);
            await Assert.That(initial.Names).DoesNotContain(Source.Name);
            await Assert.That(normal.Current.Version).IsEqualTo(database.Current.Version);
            await Assert.That(linked.Current.Version).IsEqualTo(database.Current.Version);
            await Assert.That(normal.Current.Open(Source).Current.Rows.ContainsKey(Winner)).IsTrue();
            await Assert.That(linked.Current.Open(Source).Current.Rows.ContainsKey(1)).IsFalse();
            await Assert.That(database.Current.Open(Source).Current.Rows.ContainsKey(Winner)).IsTrue();
            await Assert.That(database.Current.Open(Source).Current.Rows.ContainsKey(1)).IsFalse();
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Checks that cancellation joins a pending callback before file cleanup.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CancelledPendingWriteCompletesBeforeCleanup()
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, DatabaseFileName);
        var exited = false;
        try
        {
            var schema = new DatabaseSchema().Register(Source, StorageJsonContext.Default.Int32Array);
            await using var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            using var cancellation = new CancellationTokenSource(WaitLimit);
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var pending = database.WriteAsync(
                async (transaction, token) =>
                {
                    try
                    {
                        _ = await transaction.Create(Source).InsertAsync([Cancelled], token);
                        entered.SetResult();
                        await Task.Delay(Timeout.InfiniteTimeSpan, token);
                    }
                    finally
                    {
                        exited = true;
                    }
                },
                cancellation.Token).AsTask();
            try
            {
                await entered.Task.WaitAsync(cancellation.Token);
            }
            finally
            {
                await cancellation.CancelAsync();
                await Assert.That(async () => await pending).Throws<OperationCanceledException>();
            }

            await Assert.That(exited).IsTrue();
            await Assert.That(pending.IsCompleted).IsTrue();
            await Assert.That(database.Current.Version).IsEqualTo(0L);
            await Assert.That(database.Current.Names).DoesNotContain(Source.Name);
        }
        finally
        {
            Directory.Delete(directory, true);
        }

        await Assert.That(Directory.Exists(directory)).IsFalse();
    }

    /// <summary>Checks that callback failure and cancellation leave the checkpoint intact.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FailedWritesPreserveCheckpointAndDisposedWritesFail()
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, DatabaseFileName);
        try
        {
            var schema = new DatabaseSchema().Register(Source, StorageJsonContext.Default.Int32Array);
            var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            try
            {
                _ = await database.WriteAsync(
                    static async (transaction, token) =>
                    {
                        _ = await transaction.Create(Source).InsertAsync([1], token);
                    },
                    CancellationToken.None);
                var before = database.Current;
                var checkpoint = await File.ReadAllBytesAsync(path);
                await Assert.That(async () => await database.WriteAsync(
                    static async (transaction, token) =>
                    {
                        _ = await transaction.Open(Source).InsertAsync([Winner], token);
                        throw new InvalidOperationException("Callback failed.");
                    },
                    CancellationToken.None)).Throws<InvalidOperationException>();
                using var cancellation = new CancellationTokenSource();
                await Assert.That(async () => await database.WriteAsync(
                    async (transaction, token) =>
                    {
                        _ = await transaction.Open(Source).InsertAsync([Cancelled], token);
                        await cancellation.CancelAsync();
                    },
                    cancellation.Token)).Throws<OperationCanceledException>();
                await Assert.That(database.Current.Version).IsEqualTo(before.Version);
                await Assert.That(database.Current.Open(Source).Current.Rows.Count).IsEqualTo(1);
                await Assert.That((await File.ReadAllBytesAsync(path)).SequenceEqual(checkpoint)).IsTrue();
            }
            finally
            {
                await database.DisposeAsync();
            }

            await database.DisposeAsync();
            await Assert.That(async () => await database.WriteAsync(static (_, _) => ValueTask.CompletedTask, CancellationToken.None)).Throws<ObjectDisposedException>();
            await using var reopened = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(reopened.Current.Open(Source).Current.Rows.Count).IsEqualTo(1);
            await Assert.That(reopened.Current.Open(Source).Current.Rows.ContainsKey(1)).IsTrue();
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
