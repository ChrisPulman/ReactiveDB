// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Sync.Tests;

/// <summary>Checks the limit of remote clocks and the reads of the history.</summary>
public sealed class SyncClockTests
{
    /// <summary>Temporary directory prefix.</summary>
    private const string DirectoryPrefix = "reactivedb-sync-";

    /// <summary>Edited key.</summary>
    private const string Key = "key";

    /// <summary>The documented limit: 2^52 plus 2^20 for each second.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LimitGrowsWithWallClock()
    {
        const long start = 4_503_599_627_370_496;
        const long rate = 1_048_576;
        const long margin = 4_294_967_296;
        await Assert.That(SyncClock.Limit(new Wall { Now = DateTimeOffset.UnixEpoch.AddYears(-1) })).IsEqualTo(start);
        await Assert.That(SyncClock.Limit(new Wall { Now = DateTimeOffset.UnixEpoch.AddSeconds(1) })).IsEqualTo(start + rate);
        var wall = new Wall { Now = DateTimeOffset.MaxValue };
        var last = SyncClock.Limit(wall) + margin;
        await Assert.That(SyncClock.Next(last, wall)).IsEqualTo(last + 1);
        await Assert.That(() => SyncClock.Next(last + 1, wall)).Throws<OverflowException>();
    }

    /// <summary>One change with the largest clock is refused as a whole batch, and later edits stay possible.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LargestClockIsRefused()
    {
        var directory = Directory.CreateTempSubdirectory(DirectoryPrefix);
        try
        {
            await using var store = await SyncStore.OpenAsync(Path.Combine(directory.FullName, "store.dbrx"), Guid.NewGuid());
            var change = new SyncChange(Guid.NewGuid(), 1, 1, Key, "remote", false);
            await Assert.That(async () => await store.ApplyAsync([change, change with { Sequence = 1 + 1, Clock = long.MaxValue }])).Throws<ArgumentException>();
            await Assert.That(store.Export()).IsEmpty();
            await Assert.That((await store.SetAsync(Key, "local")).Clock).IsEqualTo(1L);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>A change at the limit is accepted, and edits after it reach a replica with a slower wall clock when that clock has advanced.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CorrectReplicasConvergeAtLimit()
    {
        var directory = Directory.CreateTempSubdirectory(DirectoryPrefix);
        var fast = new Wall { Now = DateTimeOffset.UnixEpoch.AddHours(1) };
        var slow = new Wall { Now = DateTimeOffset.UnixEpoch };
        try
        {
            await using var left = await SyncStore.OpenAsync(Path.Combine(directory.FullName, "left.dbrx"), Guid.NewGuid(), fast, CancellationToken.None);
            await using var right = await SyncStore.OpenAsync(Path.Combine(directory.FullName, "right.dbrx"), Guid.NewGuid(), slow, CancellationToken.None);
            var change = new SyncChange(Guid.NewGuid(), 1, SyncClock.Limit(fast), Key, "limit", false);
            await Assert.That(async () => await left.ApplyAsync([change with { Clock = change.Clock + 1 }])).Throws<ArgumentException>();
            await Assert.That(await left.ApplyAsync([change])).IsEqualTo(1);
            var edit = await left.SetAsync(Key, "after");
            await Assert.That(edit.Clock).IsEqualTo(change.Clock + 1);
            await Assert.That(async () => await right.ApplyAsync(left.Export())).Throws<ArgumentException>();
            await Assert.That(right.Export()).IsEmpty();
            slow.Now = fast.Now.AddSeconds(1);
            await Assert.That(await right.ApplyAsync(left.Export())).IsEqualTo(1 + 1);
            await Assert.That(right.Snapshot()[Key]).IsEqualTo(edit);

            // Held changes stay valid when the wall clock is set back.
            slow.Now = DateTimeOffset.UnixEpoch;
            await Assert.That(await right.ApplyAsync(left.Export())).IsEqualTo(0);
            await Assert.That((await right.SetAsync(Key, "back")).Clock).IsEqualTo(edit.Clock + 1);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>A file of an earlier version that contains the largest clock opens unchanged. Its edits are refused, because no peer could accept them.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EarlierFileWithLargestClockOpens()
    {
        var directory = Directory.CreateTempSubdirectory(DirectoryPrefix);
        var path = Path.Combine(directory.FullName, "old.dbrx");
        var replica = Guid.NewGuid();
        var change = new SyncChange(Guid.NewGuid(), 1, long.MaxValue, Key, "old", false);
        try
        {
            var schema = new DatabaseSchema().Register(SyncStore.Changes, SyncJson.Default.SyncChangeArray).Register(SyncStore.Replicas, SyncJson.Default.SyncReplicaArray);
            await using (var file = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                _ = await file.WriteAsync(
                    async (transaction, token) =>
                    {
                        _ = await transaction.Create(SyncStore.Changes).InsertAsync([change], token);
                        _ = await transaction.Create(SyncStore.Replicas).InsertAsync([new(replica)], token);
                    },
                    CancellationToken.None);
            }

            await using var store = await SyncStore.OpenAsync(path, replica);
            await Assert.That(store.Export().AsSpan().SequenceEqual([change])).IsTrue();
            await Assert.That(async () => await store.SetAsync(Key, "new")).Throws<OverflowException>();
            await Assert.That(await store.ApplyAsync([change])).IsEqualTo(0);
            await Assert.That(store.Export().AsSpan().SequenceEqual([change])).IsTrue();

            // The changes of other replicas still reach a peer, which refuses only the old change.
            await using var copy = await SyncStore.OpenAsync(Path.Combine(directory.FullName, "copy.dbrx"), Guid.NewGuid());
            _ = await store.ApplyAsync([change with { Replica = Guid.NewGuid(), Clock = 1, Value = "good" }]);
            await Assert.That(async () => await new SyncPeer(store).PullAsync(copy)).Throws<ArgumentException>();
            await Assert.That(copy.Snapshot()[Key].Value).IsEqualTo("good");
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>The complete history is read once, however many edits follow, and once more after a commit with an unknown result.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EditsDoNotReadHistory()
    {
        const int edits = 40;
        const long sequenceAfterRemote = 6;
        var directory = Directory.CreateTempSubdirectory(DirectoryPrefix);
        var path = Path.Combine(directory.FullName, "store.dbrx");
        var replica = Guid.NewGuid();
        try
        {
            await using (var first = await SyncStore.OpenAsync(path, replica))
            {
                _ = await first.SetAsync(Key, "first");
            }

            await using var store = await SyncStore.OpenAsync(path, replica);
            await Assert.That(store.HistoryReads).IsEqualTo(0);
            var remote = new SyncChange(Guid.NewGuid(), 1, 1, Key, "remote", false);
            for (var index = 1; index <= edits; index++)
            {
                var edit = await store.SetAsync(Key, $"{index}");
                await Assert.That((edit.Sequence, edit.Clock)).IsEqualTo((index + 1L, index + 1L));
                _ = await store.ApplyAsync([remote with { Sequence = index, Clock = index }]);
            }

            await Assert.That(store.HistoryReads).IsEqualTo(1);
            using var canceled = new CancellationTokenSource();
            var late = remote with { Replica = Guid.NewGuid(), Sequence = sequenceAfterRemote, Clock = edits * edits };
            await Assert.That(async () => await store.ApplyAsync(CancelAfter(late, canceled), canceled.Token)).Throws<OperationCanceledException>();
            var next = await store.SetAsync(Key, "next");
            await Assert.That((next.Sequence, next.Clock)).IsEqualTo((edits + 1L + 1L, edits + 1L + 1L));
            await Assert.That(store.HistoryReads).IsEqualTo(1 + 1);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Cancels the import after the batch was read and before it is committed.</summary>
    /// <param name="change">Only change.</param>
    /// <param name="source">Cancellation of the import.</param>
    /// <returns>The batch.</returns>
    private static IEnumerable<SyncChange> CancelAfter(SyncChange change, CancellationTokenSource source)
    {
        yield return change;
        source.Cancel();
    }

    /// <summary>A wall clock that the test sets.</summary>
    private sealed class Wall : TimeProvider
    {
        /// <summary>Gets or sets the current time.</summary>
        internal DateTimeOffset Now { get; set; }

        /// <inheritdoc/>
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
