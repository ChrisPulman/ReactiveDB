// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace ReactiveDB.Sync.Tests;

/// <summary>Exercises durable offline reconciliation and snapshot stream integration.</summary>
public sealed class SyncStoreTests
{
    /// <summary>Temporary directory prefix.</summary>
    private const string DirectoryPrefix = "reactivedb-sync-";

    /// <summary>Conflicting entity key.</summary>
    private const string SharedKey = "shared";

    /// <summary>Sample opaque value.</summary>
    private const string SampleValue = "value";

    /// <summary>Expected next local sequence after recovery.</summary>
    private const long RecoveredSequence = 3;

    /// <summary>Retained change count.</summary>
    private const int ChangeCount = 2;

    /// <summary>Snapshot payload column.</summary>
    private const string PayloadColumn = "payload";

    /// <summary>Original remote transport version.</summary>
    private const int InitialVersion = 100;

    /// <summary>Peers converge after offline edits, deletion, repeated import, and reopen.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OfflinePeersConvergeAndRecover()
    {
        var directory = Directory.CreateTempSubdirectory(DirectoryPrefix);
        var first = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var second = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var path = Path.Combine(directory.FullName, "first.dbrx");
        try
        {
            await using (var left = await SyncStore.OpenAsync(path, first))
            await using (var right = await SyncStore.OpenAsync(Path.Combine(directory.FullName, "second.dbrx"), second))
            {
                _ = await left.SetAsync(SharedKey, "left");
                var winner = await right.SetAsync(SharedKey, "right");
                await Assert.That(await left.ApplyAsync(right.Export())).IsEqualTo(1);
                await Assert.That(await right.ApplyAsync(left.Export())).IsEqualTo(1);
                await Assert.That(left.Snapshot()[SharedKey]).IsEqualTo(winner);
                await Assert.That(right.Snapshot()[SharedKey]).IsEqualTo(winner);
                await Assert.That(await left.ApplyAsync(right.Export())).IsEqualTo(0);
                var deleted = await left.SetAsync(SharedKey, null);
                _ = await right.ApplyAsync(left.Export());
                await Assert.That(right.Snapshot()[SharedKey].Deleted).IsTrue();
                await Assert.That(right.Snapshot()[SharedKey]).IsEqualTo(deleted);
                _ = await right.SetAsync("another", "offline");
                _ = await left.ApplyAsync(right.Export());
            }

            await using var recovered = await SyncStore.OpenAsync(path, first);
            await Assert.That(recovered.Replica).IsEqualTo(first);
            await Assert.That(recovered.Snapshot()[SharedKey].Deleted).IsTrue();
            await Assert.That(recovered.Snapshot()["another"].Value).IsEqualTo("offline");
            var next = await recovered.SetAsync(SharedKey, "restored");
            await Assert.That(next.Sequence).IsEqualTo(RecoveredSequence);
            await Assert.That(recovered.Snapshot()[SharedKey].Value).IsEqualTo("restored");
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Invalid input and colliding retries never partially commit a batch.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RejectsInvalidAndConflictingBatches()
    {
        var directory = Directory.CreateTempSubdirectory(DirectoryPrefix);
        var path = Path.Combine(directory.FullName, "store.dbrx");
        var replica = Guid.NewGuid();
        try
        {
            await Assert.That(async () => await SyncStore.OpenAsync(path, Guid.Empty)).Throws<ArgumentException>();
            await using (var store = await SyncStore.OpenAsync(path, replica))
            {
                await Assert.That(async () => await store.ApplyAsync(null!)).Throws<ArgumentNullException>();
                await Assert.That(async () => await store.ApplyAsync([null!])).Throws<ArgumentNullException>();
                await Assert.That(async () => await store.PullAsync(null!)).Throws<ArgumentNullException>();
                var original = await store.SetAsync("key", SampleValue);
                await Assert.That(async () => await store.ApplyAsync([original with { Value = "different" }])).Throws<InvalidOperationException>();
                var valid = new SyncChange(Guid.NewGuid(), 1, 1, "new", "new", false);
                await Assert.That(async () => await store.ApplyAsync([valid, valid with { Clock = 0 }])).Throws<ArgumentException>();
                await Assert.That(store.Export().Length).IsEqualTo(1);
                await Assert.That(async () => await store.ApplyAsync([valid with { Replica = Guid.Empty }])).Throws<ArgumentException>();
                await Assert.That(async () => await store.ApplyAsync([valid with { Sequence = 0 }])).Throws<ArgumentException>();
                await Assert.That(async () => await store.ApplyAsync([valid with { Deleted = true }])).Throws<ArgumentException>();
                await Assert.That(async () => await store.ApplyAsync([valid with { Key = " " }])).Throws<ArgumentException>();
                await Assert.That(await store.ApplyAsync([valid, valid])).IsEqualTo(1);
                using var canceled = new CancellationTokenSource();
                await canceled.CancelAsync();
                await Assert.That(async () => await store.SetAsync("canceled", SampleValue, canceled.Token)).Throws<OperationCanceledException>();
                await Assert.That(async () => await store.ApplyAsync([valid], canceled.Token)).Throws<OperationCanceledException>();
                await Assert.That(async () => await store.SetAsync(" ", SampleValue)).Throws<ArgumentException>();
                await Assert.That(store.CreateServer("sync", static (_, _, _) => ValueTask.FromResult(true))).IsNotNull();
                await Assert.That(SyncStore.SnapshotSql).IsEqualTo("SELECT payload FROM sync_changes");
            }

            await Assert.That(async () => await SyncStore.OpenAsync(path, Guid.NewGuid())).Throws<InvalidOperationException>();
            await using var reopened = await SyncStore.OpenAsync(path, replica);
            await Assert.That(reopened.Export().Length).IsEqualTo(ChangeCount);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Reconnect snapshots can restart versions and repeat old changes without losing newer ones.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task PullReconcilesCoalescedAndRestartedSnapshots()
    {
        var directory = Directory.CreateTempSubdirectory(DirectoryPrefix);
        try
        {
            await using var store = await SyncStore.OpenAsync(Path.Combine(directory.FullName, "store.dbrx"), Guid.NewGuid());
            var origin = Guid.NewGuid();
            var changes = new[] { new SyncChange(origin, 1, 1, "key", "old", false), new SyncChange(origin, ChangeCount, ChangeCount, "key", null, true) };
            await store.PullAsync(Observe(changes, CancellationToken.None));
            await Assert.That(store.Export().Length).IsEqualTo(ChangeCount);
            await Assert.That(store.Snapshot()["key"].Deleted).IsTrue();
            var sameClock = new SyncChange(origin, 1, ChangeCount, "tie", "first", false);
            var laterSequence = sameClock with { Sequence = ChangeCount, Value = "second" };
            var separateOrigin = Guid.NewGuid();
            sameClock = sameClock with { Replica = separateOrigin };
            laterSequence = laterSequence with { Replica = separateOrigin };
            _ = await store.ApplyAsync([sameClock, laterSequence]);
            await Assert.That(store.Snapshot()["tie"]).IsEqualTo(laterSequence);
            await Assert.That(async () => await store.PullAsync(NullPayload())).Throws<InvalidDataException>();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Sustained partition histories retain duplicates, losing writes and tombstones across recovery.</summary>
    /// <param name="count">History size below, at or above the snapshot transport bound.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments(1023)]
    [Arguments(1024)]
    [Arguments(1025)]
    public async Task SustainedHistoriesConvergeAfterRestart(int count)
    {
        var directory = Directory.CreateTempSubdirectory(DirectoryPrefix);
        var first = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var second = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var local = Guid.NewGuid();
        var path = Path.Combine(directory.FullName, "history.dbrx");
        const int replicaCount = 2;
        const int batchSize = 127;
        var history = new SyncChange[count];
        for (var index = 1; index <= count; index++)
        {
            history[index - 1] = new(index % replicaCount == 0 ? first : second, index, index, SharedKey, index == count ? null : "retained", index == count);
        }

        try
        {
            await using (var store = await SyncStore.OpenAsync(path, local))
            {
                // Deliver the tombstone first, then fill the partition gap in reversed batches.
                await Assert.That(await store.ApplyAsync([history[^1]])).IsEqualTo(1);
                for (var end = count - 1; end > 0;)
                {
                    var batch = new SyncChange[Math.Min(batchSize, end)];
                    for (var index = 0; index < batch.Length; index++)
                    {
                        end--;
                        batch[index] = history[end];
                    }

                    await Assert.That(await store.ApplyAsync(batch)).IsEqualTo(batch.Length);
                    await Assert.That(await store.ApplyAsync(batch)).IsEqualTo(0);
                    await Assert.That(store.Snapshot()[SharedKey]).IsEqualTo(history[^1]);
                }

                await Assert.That(store.Export().Length).IsEqualTo(count);
            }

            await using var recovered = await SyncStore.OpenAsync(path, local);
            await Assert.That(await recovered.ApplyAsync(history)).IsEqualTo(0);
            await Assert.That(recovered.Export().Length).IsEqualTo(count);
            await Assert.That(recovered.Snapshot()[SharedKey]).IsEqualTo(history[^1]);
            var next = await recovered.SetAsync(SharedKey, SampleValue);
            await Assert.That(next.Clock).IsEqualTo((long)count + 1);
            await Assert.That(next.Sequence).IsEqualTo(1L);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Identity conflicts and refused clocks cannot partially publish, and a restored change continues its sequence.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ConflictingIdentityAndRefusedClockPreserveHistory()
    {
        var directory = Directory.CreateTempSubdirectory(DirectoryPrefix);
        var replica = Guid.NewGuid();
        var path = Path.Combine(directory.FullName, "clock.dbrx");
        const long importedSequence = 7;
        var change = new SyncChange(replica, importedSequence, importedSequence, SharedKey, SampleValue, false);
        try
        {
            await using (var store = await SyncStore.OpenAsync(path, replica))
            {
                await Assert.That(async () => await store.ApplyAsync([change, change with { Value = "collision" }])).Throws<InvalidOperationException>();
                await Assert.That(store.Export().Length).IsEqualTo(0);
                await Assert.That(await store.ApplyAsync([change, change])).IsEqualTo(1);
                await Assert.That(async () => await store.ApplyAsync([change, change with { Sequence = importedSequence + 1, Clock = long.MaxValue }])).Throws<ArgumentException>();
                await Assert.That(store.Export().Length).IsEqualTo(1);
                await Assert.That(store.Snapshot()[SharedKey]).IsEqualTo(change);
            }

            await using var recovered = await SyncStore.OpenAsync(path, replica);
            await Assert.That(recovered.Snapshot()[SharedKey]).IsEqualTo(change);
            var next = await recovered.SetAsync(SharedKey, SampleValue);
            await Assert.That((next.Sequence, next.Clock)).IsEqualTo((importedSequence + 1, importedSequence + 1));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Malformed snapshots, cancellation and failed enumeration preserve acknowledged imports.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task PullFailuresPreserveAcknowledgedHistory()
    {
        var directory = Directory.CreateTempSubdirectory(DirectoryPrefix);
        var replica = Guid.NewGuid();
        var path = Path.Combine(directory.FullName, "pull.dbrx");
        var remote = new SyncChange(Guid.NewGuid(), 1, 1, SharedKey, SampleValue, false);
        try
        {
            await using (var store = await SyncStore.OpenAsync(path, replica))
            {
                await Assert.That(await store.ApplyAsync([])).IsEqualTo(0);
                await Assert.That(async () => await store.PullAsync(FailAfterSnapshot(remote))).Throws<InvalidDataException>();
                await Assert.That(store.Export().Length).IsEqualTo(1);
                var pending = remote with { Sequence = ChangeCount, Clock = ChangeCount, Value = "pending" };
                await Assert.That(async () => await store.PullAsync(MalformedSnapshot(pending))).Throws<JsonException>();
                await Assert.That(store.Snapshot()[SharedKey]).IsEqualTo(remote);
                await Assert.That(store.Export().Length).IsEqualTo(1);
                using var canceled = new CancellationTokenSource();
                await canceled.CancelAsync();
                await Assert.That(async () => await store.PullAsync(Observe([pending], canceled.Token), canceled.Token)).Throws<OperationCanceledException>();
                await Assert.That(store.Export().Length).IsEqualTo(1);
                await Assert.That(await store.ApplyAsync([pending])).IsEqualTo(1);
                await Assert.That(store.Snapshot()[SharedKey]).IsEqualTo(pending);
            }

            await using var recovered = await SyncStore.OpenAsync(path, replica);
            await Assert.That(recovered.Export().Length).IsEqualTo(ChangeCount);
            await Assert.That(recovered.Snapshot()[SharedKey].Value).IsEqualTo("pending");
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Fails the remote stream after one complete acknowledged snapshot.</summary>
    /// <param name="change">The acknowledged change.</param>
    /// <returns>A stream that fails after its first item.</returns>
    /// <exception cref="InvalidDataException">Simulated remote stream failure.</exception>
    private static async IAsyncEnumerable<QueryObservation> FailAfterSnapshot(SyncChange change)
    {
        await Task.Yield();
        yield return new(0, [ImmutableDictionary<string, object?>.Empty.Add(PayloadColumn, JsonSerializer.Serialize(change, SyncJson.Default.SyncChange))]);
        throw new InvalidDataException("Remote stream failed.");
    }

    /// <summary>Includes a valid row before malformed JSON to prove snapshot atomicity.</summary>
    /// <param name="change">Unacknowledged valid row.</param>
    /// <returns>A snapshot containing an invalid second row.</returns>
    private static async IAsyncEnumerable<QueryObservation> MalformedSnapshot(SyncChange change)
    {
        await Task.Yield();
        yield return new(0, [
            ImmutableDictionary<string, object?>.Empty.Add(PayloadColumn, JsonSerializer.Serialize(change, SyncJson.Default.SyncChange)),
            ImmutableDictionary<string, object?>.Empty.Add(PayloadColumn, "{invalid}")]);
    }

    /// <summary>Simulates coalesced initial and reconnect snapshots.</summary>
    /// <param name="changes">Remote retained history.</param>
    /// <param name="cancellationToken">Observation cancellation.</param>
    /// <returns>Restarted snapshots.</returns>
    private static async IAsyncEnumerable<QueryObservation> Observe(SyncChange[] changes, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
        var builder = ImmutableArray.CreateBuilder<ImmutableDictionary<string, object?>>();
        foreach (var change in changes)
        {
            builder.Add(ImmutableDictionary<string, object?>.Empty.Add(PayloadColumn, JsonSerializer.Serialize(change, SyncJson.Default.SyncChange)));
        }

        var rows = builder.ToImmutable();
        yield return new(InitialVersion, rows);
        yield return new(0, rows);
        yield return new(1, [rows[0]]);
    }

    /// <summary>Supplies a malformed remote null payload.</summary>
    /// <returns>The invalid snapshot stream.</returns>
    private static async IAsyncEnumerable<QueryObservation> NullPayload()
    {
        await Task.Yield();
        yield return new(0, [ImmutableDictionary<string, object?>.Empty.Add(PayloadColumn, "null")]);
    }
}
