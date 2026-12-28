// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.Sync;

namespace ReactiveDB.Tests;

/// <summary>Verifies durable import across replacement mutually authenticated V1 sessions.</summary>
public sealed class DatabaseLinkSyncTests
{
    /// <summary>A remote tombstone wins after the subscriber reconnects to a complete change set.</summary>
    /// <returns>Completion after durable recovery.</returns>
    [Test]
    public async Task RestoresChangesAfterDisconnect()
    {
        const int seconds = TestHangGuard.Seconds;
        const string operation = "factory.changes";
        const string key = "shift";
        var folder = Directory.CreateTempSubdirectory();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        var token = deadline.Token;
        var copy = Path.Combine(folder.FullName, "copy.dbrx");
        var replica = Guid.NewGuid();
        try
        {
            await using var source = await SyncStore.OpenAsync(Path.Combine(folder.FullName, "source.dbrx"), Guid.NewGuid(), token);
            _ = await source.SetAsync(key, "morning", token);
            var endpoint = source.CreateServer(operation, static (_, name, _) => ValueTask.FromResult(name == operation));
            await using var host = new DatabaseLinkReactiveTests.Loopback(endpoint);
            var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var attempts = 0;
            await using var link = new ReconnectingDatabaseLink(async stop =>
            {
                attempts++;
                if (attempts > 1)
                {
                    await resume.Task.WaitAsync(stop);
                }

                return await host.ConnectAsync(stop);
            });
            await using (var destination = await SyncStore.OpenAsync(copy, replica, token))
            {
                await using var stream = link.WatchQueryAsync(operation, token).GetAsyncEnumerator(token);
                await destination.PullAsync(NextAsync(stream, token), token);
                await Assert.That(destination.Snapshot()[key].Value).IsEqualTo("morning");
                host.Disconnect();
                _ = await source.SetAsync(key, null, token);
                resume.SetResult();
                await destination.PullAsync(NextAsync(stream, token), token);
            }

            await using var reopened = await SyncStore.OpenAsync(copy, replica, token);
            await Assert.That(reopened.Snapshot()[key].Value).IsNull();
            await Assert.That(reopened.Export().Length).IsEqualTo(1 + 1);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    /// <summary>The snapshot row boundary fails atomically and leaves both durable histories intact.</summary>
    /// <returns>Completion after boundary and reopen checks.</returns>
    [Test]
    public async Task SnapshotLimitPreservesAcknowledgedChanges()
    {
        const int belowLimit = 1023;
        const int atLimit = 1024;
        const int seconds = TestHangGuard.Seconds;
        const string operation = "history.changes";
        var folder = Directory.CreateTempSubdirectory();
        var sourcePath = Path.Combine(folder.FullName, "history-source.dbrx");
        var copyPath = Path.Combine(folder.FullName, "history-copy.dbrx");
        var sourceReplica = Guid.NewGuid();
        var copyReplica = Guid.NewGuid();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        var token = deadline.Token;
        try
        {
            await using (var source = await SyncStore.OpenAsync(sourcePath, sourceReplica, token))
            await using (var destination = await SyncStore.OpenAsync(copyPath, copyReplica, token))
            {
                var history = new SyncChange[belowLimit];
                for (var index = 1; index <= belowLimit; index++)
                {
                    history[index - 1] = new(sourceReplica, index, index, "key", "value", false);
                }

                _ = await source.ApplyAsync(history, token);
                await using var host = new DatabaseLinkReactiveTests.Loopback(source.CreateServer(operation, static (_, _, _) => ValueTask.FromResult(true)));
                await using var link = await host.ConnectAsync(token);
                await using var stream = link.WatchQueryAsync(operation, token).GetAsyncEnumerator(token);
                await destination.PullAsync(NextAsync(stream, token), token);
                await Assert.That(destination.Export().Length).IsEqualTo(belowLimit);
                var tombstone = await source.SetAsync("key", null, token);
                await destination.PullAsync(NextAsync(stream, token), token);
                await Assert.That(destination.Export().Length).IsEqualTo(atLimit);
                await Assert.That(destination.Snapshot()["key"]).IsEqualTo(tombstone);
                _ = await source.SetAsync("key", "after-boundary", token);
                await Assert.That(async () => await destination.PullAsync(NextAsync(stream, token), token)).Throws<InvalidOperationException>();
                await Assert.That(destination.Export().Length).IsEqualTo(atLimit);
                await Assert.That(destination.Snapshot()["key"]).IsEqualTo(tombstone);
                await Assert.That(source.Export().Length).IsEqualTo(atLimit + 1);
            }

            await using var recoveredSource = await SyncStore.OpenAsync(sourcePath, sourceReplica, token);
            await using var recoveredCopy = await SyncStore.OpenAsync(copyPath, copyReplica, token);
            await Assert.That(recoveredSource.Export().Length).IsEqualTo(atLimit + 1);
            await Assert.That(recoveredCopy.Export().Length).IsEqualTo(atLimit);
            await Assert.That(recoveredCopy.Snapshot()["key"].Deleted).IsTrue();

            // An explicit direct exchange can finish reconciliation above the link limit.
            await Assert.That(await recoveredCopy.ApplyAsync(recoveredSource.Export(), token)).IsEqualTo(1);
            await Assert.That(recoveredCopy.Snapshot()["key"].Value).IsEqualTo("after-boundary");
        }
        finally
        {
            folder.Delete(true);
        }
    }

    /// <summary>Bounds the continuous import to the next full observation.</summary>
    /// <param name="stream">Live query.</param>
    /// <param name="token">Deadline.</param>
    /// <returns>One pushed result.</returns>
    private static async IAsyncEnumerable<QueryObservation> NextAsync(IAsyncEnumerator<QueryObservation> stream, [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await Assert.That(await stream.MoveNextAsync()).IsTrue();
        yield return stream.Current;
    }
}
