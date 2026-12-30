// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text;

namespace ReactiveDB.Sync.Tests;

/// <summary>Checks positions, pages and their convergence.</summary>
public sealed class SyncPagesTests
{
    /// <summary>Temporary directory prefix.</summary>
    private const string DirectoryPrefix = "reactivedb-sync-";

    /// <summary>Base name of the operations.</summary>
    private const string Operation = SyncPeer.Operation;

    /// <summary>Sample opaque value.</summary>
    private const string SampleValue = "value";

    /// <summary>File of the peer.</summary>
    private const string SourceFile = "source.dbrx";

    /// <summary>File of the importing store.</summary>
    private const string CopyFile = "copy.dbrx";

    /// <summary>Column of a position.</summary>
    private const string ReplicaColumn = "replica";

    /// <summary>Third sequence.</summary>
    private const long Third = 3;

    /// <summary>A position ends at the first gap, and changes after a gap remain readable.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PositionsEndAtGaps()
    {
        const long fourth = 4;
        const long fifth = 5;
        const long sixth = 6;
        var origin = new SyncOrigin();
        foreach (var sequence in (long[])[1, 1 + 1, fifth, sixth, fourth])
        {
            origin.Add(sequence);
        }

        await Assert.That(origin.Through).IsEqualTo(1L + 1L);
        await Assert.That(origin.Last).IsEqualTo(sixth);
        await Assert.That(string.Join(',', origin.After(0))).IsEqualTo("1,2,4,5,6");
        await Assert.That(string.Join(',', origin.After(fifth))).IsEqualTo("6");
        await Assert.That(origin.After(sixth)).IsEmpty();
        origin.Add(Third);
        await Assert.That(origin.Through).IsEqualTo(sixth);
        await Assert.That(string.Join(',', origin.After(fourth))).IsEqualTo("5,6");
    }

    /// <summary>Page names carry the position, and the longest one fits into V1.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task NamesCarryPositions()
    {
        const int longestName = 128;
        var replica = Guid.NewGuid();
        var name = SyncPages.PageName(Operation, replica, Third);
        await Assert.That(SyncPages.ParsePage(Operation, name)).IsEqualTo((replica, Third));
        await Assert.That(SyncPages.PageName(new('a', SyncPages.MaximumName), replica, long.MaxValue).Length).IsEqualTo(longestName);
        const int digits = 32;
        string[] invalid =
        [
            Operation,
            "other",
            $"{Operation}.page.1.1",
            $"{name[..^(1 + 1)]}x3",
            $"{Operation}.page.{new string('x', digits)}.1",
            $"{name}x",
            $"{name[..^1]}-1",
        ];
        foreach (var other in invalid)
        {
            await Assert.That(SyncPages.ParsePage(Operation, other)).IsNull();
        }
    }

    /// <summary>A page that does not answer the request is refused.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task UnexpectedPagesAreRefused()
    {
        var replica = Guid.NewGuid();
        var change = new SyncChange(replica, Third, Third, "key", SampleValue, false);
        await Assert.That(SyncPages.Decode(SyncPages.Encode([change]), replica, 1).AsSpan().SequenceEqual([change])).IsTrue();
        byte[][] invalid =
        [
            "null"u8.ToArray(),
            "[]"u8.ToArray(),
            "[null]"u8.ToArray(),
            SyncPages.Encode([change with { Replica = Guid.NewGuid() }]),
            SyncPages.Encode([change with { Sequence = 1 }]),
            SyncPages.Encode([change, change]),
            SyncPages.Encode(CreateHistory(replica, SyncPages.MaximumChanges + 1)),
        ];
        foreach (var payload in invalid)
        {
            await Assert.That(() => SyncPages.Decode(payload, replica, 1)).Throws<InvalidDataException>();
        }

        var row = ImmutableDictionary<string, object?>.Empty.Add(ReplicaColumn, replica.ToString("N")).Add("last", Third);
        await Assert.That(SyncPages.DecodePosition(row)).IsEqualTo((replica, Third));
        await Assert.That(() => SyncPages.DecodePosition(row.Remove(ReplicaColumn))).Throws<InvalidDataException>();
        await Assert.That(() => SyncPages.DecodePosition(row.SetItem(ReplicaColumn, SampleValue))).Throws<InvalidDataException>();
        await Assert.That(() => SyncPages.DecodePosition(row.SetItem("last", null))).Throws<InvalidDataException>();
    }

    /// <summary>Responses never exceed one frame: a page becomes shorter, and other responses are refused.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ResponsesFitIntoFrames()
    {
        const int large = 400_000;
        const int replicas = 20_000;
        var replica = Guid.NewGuid();
        var change = new SyncChange(replica, 1, 1, "key", new('x', large), false);
        var page = SyncPages.Encode([change, change with { Sequence = 1 + 1, Clock = Third }, change with { Sequence = Third, Clock = Third }]);
        await Assert.That(page.Length).IsLessThanOrEqualTo(SyncPages.MaximumBytes);
        await Assert.That(SyncPages.Decode(page, replica, 0).Length).IsEqualTo(1 + 1);
        await Assert.That(() => SyncPages.Encode([change with { Value = new('x', SyncPages.MaximumBytes) }])).Throws<InvalidDataException>();
        await Assert.That(() => SyncPages.EncodeHistory([change with { Value = new('x', SyncPages.MaximumBytes) }])).Throws<InvalidDataException>();
        await Assert.That(() => SyncPages.EncodeHistory(CreateHistory(replica, SyncPages.MaximumChanges + 1))).Throws<InvalidDataException>();
        await Assert.That(Encoding.UTF8.GetString(SyncPages.EncodeHistory([]))).IsEqualTo("[]");
        var origins = new Dictionary<Guid, SyncOrigin>();
        var changes = new SyncChange[replicas];
        for (var index = 0; index < replicas; index++)
        {
            changes[index] = change with { Replica = Guid.NewGuid() };
            origins.Add(changes[index].Replica, new());
        }

        await Assert.That(() => SyncPages.EncodePositions(origins)).Throws<InvalidDataException>();
        await Assert.That(() => SyncPages.EncodePositions(changes, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Both brackets, the comma and any escaping count towards the byte limit.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SeparatorsCountTowardsTheLimit()
    {
        var first = new SyncChange(Guid.Empty, 1, 1, "key", null, true);
        var second = new SyncChange(Guid.Empty, Third, Third, "é", string.Empty, false);
        var pageRoom = SyncPages.MaximumBytes - SyncPages.Encode([first, second]).Length;
        var historyRoom = SyncPages.MaximumBytes - SyncPages.EncodeHistory([first, second]).Length;
        foreach (var offset in (int[])[-1, 0])
        {
            await Assert.That(SyncPages.Encode([first, second with { Value = new('x', pageRoom + offset) }]).Length).IsEqualTo(SyncPages.MaximumBytes + offset);
            await Assert.That(SyncPages.EncodeHistory([first, second with { Value = new('x', historyRoom + offset) }]).Length).IsEqualTo(SyncPages.MaximumBytes + offset);
        }

        await Assert.That(() => SyncPages.EncodeHistory([first, second with { Value = new('x', historyRoom + 1) }])).Throws<InvalidDataException>();
        var page = SyncPages.Encode([first, second with { Value = new('x', pageRoom + 1) }]);
        await Assert.That(SyncPages.Decode(page, first.Replica, 0).AsSpan().SequenceEqual([first])).IsTrue();
    }

    /// <summary>Refusing a history does not allocate space for all its rows.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RefusalUsesBoundedSpace()
    {
        const int length = 64 * 1024;
        const int budget = 12 * SyncPages.MaximumBytes;
        var change = new SyncChange(Guid.Empty, 1, 1, "key", new('x', length), false);
        var history = new SyncChange[SyncPages.MaximumChanges];
        Array.Fill(history, change);
        var start = GC.GetAllocatedBytesForCurrentThread();
        try
        {
            _ = SyncPages.EncodeHistory(history);
        }
        catch (InvalidDataException)
        {
            var allocated = GC.GetAllocatedBytesForCurrentThread() - start;
            await Assert.That(allocated).IsLessThan(budget);
            return;
        }

        Assert.Fail("The history exceeded one response.");
    }

    /// <summary>Names that the links do not support are refused when the endpoint is created.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EndpointValidatesArguments()
    {
        var directory = Directory.CreateTempSubdirectory(DirectoryPrefix);
        try
        {
            await using var store = await SyncStore.OpenAsync(Path.Combine(directory.FullName, "store.dbrx"), Guid.NewGuid());
            await Assert.That(store.CreatePagedServer(new('a', SyncPages.MaximumName), Allow)).IsNotNull();
            await Assert.That(() => store.CreatePagedServer(new('a', SyncPages.MaximumName + 1), Allow)).Throws<ArgumentException>();
            await Assert.That(() => store.CreatePagedServer("not valid", Allow)).Throws<ArgumentException>();
            await Assert.That(() => store.CreatePagedServer(" ", Allow)).Throws<ArgumentException>();
            await Assert.That(() => store.CreatePagedServer(Operation, null!)).Throws<ArgumentNullException>();
            await Assert.That(async () => await store.PullAsync((DatabaseLinkClient)null!, Operation, CancellationToken.None)).Throws<ArgumentNullException>();
            await Assert.That(async () => await store.PullAsync((ReconnectingDatabaseLink)null!, Operation, CancellationToken.None)).Throws<ArgumentNullException>();
            await Assert.That(async () => await store.PullAsync(" ", static (_, _) => null!, static (_, _) => null!, CancellationToken.None)).Throws<ArgumentException>();
            await Assert.That(await store.ReadPageAsync(Guid.NewGuid(), 0, CancellationToken.None)).IsEmpty();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>A long history arrives in bounded pages, continues after an interruption, and is not sent twice.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LongHistoryArrivesInPages()
    {
        const int count = (SyncPages.MaximumChanges * 2) + 1;
        var directory = Directory.CreateTempSubdirectory(DirectoryPrefix);
        try
        {
            await using var source = await SyncStore.OpenAsync(Path.Combine(directory.FullName, SourceFile), Guid.NewGuid());
            await using var copy = await SyncStore.OpenAsync(Path.Combine(directory.FullName, CopyFile), Guid.NewGuid());
            _ = await source.ApplyAsync(CreateHistory(source.Replica, count));
            var failed = false;
            var peer = new SyncPeer(source);
            peer.Respond = (request, page) =>
            {
                if (request != 1 || failed)
                {
                    return page;
                }

                failed = true;
                throw new IOException("Injected disconnect.");
            };
            await peer.PullAsync(copy);
            await Assert.That(copy.Export().Length).IsEqualTo(SyncPages.MaximumChanges);
            peer.Observations = 1 + 1;
            await peer.PullAsync(copy);
            var restored = copy.Export();
            await Assert.That(restored.Length).IsEqualTo(count);
            await Assert.That(new HashSet<SyncChange>(restored).SetEquals(source.Export())).IsTrue();
            await Assert.That(string.Join(',', peer.Pages)).IsEqualTo("1024,1024,1");
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Late changes of a third replica are requested, although a later change of it is already held.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LateChangesOfThirdReplicaArrive()
    {
        var directory = Directory.CreateTempSubdirectory(DirectoryPrefix);
        try
        {
            await using var source = await SyncStore.OpenAsync(Path.Combine(directory.FullName, SourceFile), Guid.NewGuid());
            await using var copy = await SyncStore.OpenAsync(Path.Combine(directory.FullName, CopyFile), Guid.NewGuid());
            var third = CreateHistory(Guid.NewGuid(), (int)Third);
            var peer = new SyncPeer(source);

            // Both know only the last change, so nothing is missing between them.
            _ = await source.ApplyAsync([third[^1]]);
            await peer.PullAsync(copy);
            await Assert.That(copy.Export().AsSpan().SequenceEqual([third[^1]])).IsTrue();

            // The earlier changes reach the source later. The largest sequence is unchanged.
            _ = await source.ApplyAsync(third);
            await peer.PullAsync(copy);
            var received = copy.Export();
            await Assert.That(received.Length).IsEqualTo(third.Length);
            await Assert.That(new HashSet<SyncChange>(received).SetEquals(third)).IsTrue();
            peer.Pages.Clear();
            await peer.PullAsync(copy);
            await Assert.That(peer.Pages).IsEmpty();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>A replica with refused changes does not keep the changes of other replicas away.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RefusedReplicaDoesNotBlockOthers()
    {
        var directory = Directory.CreateTempSubdirectory(DirectoryPrefix);
        try
        {
            await using var source = await SyncStore.OpenAsync(Path.Combine(directory.FullName, SourceFile), Guid.NewGuid());
            await using var copy = await SyncStore.OpenAsync(Path.Combine(directory.FullName, CopyFile), Guid.NewGuid());
            var bad = new SyncChange(Guid.NewGuid(), 1, 1, "bad", "one", false);
            var worse = bad with { Replica = Guid.NewGuid() };
            var good = bad with { Replica = Guid.NewGuid(), Key = "good" };
            _ = await source.ApplyAsync([bad, worse, good]);
            _ = await source.SetAsync("local", SampleValue);

            // The copy holds other content for the later identity of two replicas.
            _ = await copy.ApplyAsync([bad with { Sequence = 1 + 1, Clock = Third }, worse with { Sequence = 1 + 1, Clock = Third }]);
            _ = await source.ApplyAsync([bad with { Sequence = 1 + 1, Clock = 1 + 1 }, worse with { Sequence = 1 + 1, Clock = 1 + 1 }]);
            await Assert.That(async () => await new SyncPeer(source).PullAsync(copy)).Throws<InvalidOperationException>();
            await Assert.That(copy.Snapshot().ContainsKey("good")).IsTrue();
            await Assert.That(copy.Snapshot().ContainsKey("local")).IsTrue();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>A commit between capture and encoding belongs only to the next observation.</summary>
    /// <param name="complete">Whether the response contains the history or its positions.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ObservationPreservesCapturedVersion(bool complete)
    {
        var directory = Directory.CreateTempSubdirectory(DirectoryPrefix);
        try
        {
            using var deadline = new CancellationTokenSource(TestHangGuard.Duration);
            var token = deadline.Token;
            await using var store = await SyncStore.OpenAsync(Path.Combine(directory.FullName, SourceFile), Guid.NewGuid(), token);
            _ = await store.SetAsync("first", SampleValue, token);
            await using var baseline = store.WatchAsync(complete, token).GetAsyncEnumerator(token);
            await Assert.That(await baseline.MoveNextAsync()).IsTrue();
            var captured = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
            var committed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await using var updates = store.WatchAsync(complete, token, version =>
            {
                _ = captured.TrySetResult(version);
                return committed.Task.WaitAsync(token);
            }).GetAsyncEnumerator(token);
            var pending = updates.MoveNextAsync().AsTask();
            var version = await captured.Task.WaitAsync(token);
            _ = await store.SetAsync("second", SampleValue, token);
            committed.SetResult();
            await Assert.That(await pending).IsTrue();
            await Assert.That(updates.Current.Version).IsEqualTo(version);
            await Assert.That(updates.Current.Rows.Span.SequenceEqual(baseline.Current.Rows.Span)).IsTrue();
            await Assert.That(await updates.MoveNextAsync()).IsTrue();
            await Assert.That(await baseline.MoveNextAsync()).IsTrue();
            await Assert.That(updates.Current.Version).IsEqualTo(version + 1);
            await Assert.That(updates.Current.Rows.Span.SequenceEqual(baseline.Current.Rows.Span)).IsTrue();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>The observation of a store ends when the store is closed or the enumeration is canceled.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ObservationEndsWithStore()
    {
        var directory = Directory.CreateTempSubdirectory(DirectoryPrefix);
        try
        {
            var store = await SyncStore.OpenAsync(Path.Combine(directory.FullName, SourceFile), Guid.NewGuid());
            using var call = new CancellationTokenSource();
            using var enumeration = new CancellationTokenSource();
            await using var updates = store.WatchAsync(false, CancellationToken.None).GetAsyncEnumerator();
            await using var linked = store.WatchAsync(false, call.Token).GetAsyncEnumerator(enumeration.Token);
            await using var canceled = store.WatchAsync(false, call.Token).GetAsyncEnumerator(enumeration.Token);
            await Assert.That(await updates.MoveNextAsync()).IsTrue();
            await Assert.That(await linked.MoveNextAsync()).IsTrue();
            await Assert.That(await canceled.MoveNextAsync()).IsTrue();
            await store.DisposeAsync();
            await Assert.That(await updates.MoveNextAsync()).IsFalse();
            await Assert.That(await linked.MoveNextAsync()).IsFalse();
            await enumeration.CancelAsync();
            await Assert.That(async () => await canceled.MoveNextAsync()).Throws<OperationCanceledException>();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Creates consecutive changes of one replica.</summary>
    /// <param name="replica">Origin.</param>
    /// <param name="count">Number of changes.</param>
    /// <returns>Changes in ascending sequence.</returns>
    private static SyncChange[] CreateHistory(Guid replica, int count)
    {
        var history = new SyncChange[count];
        for (var index = 0; index < count; index++)
        {
            history[index] = new(replica, index + 1, index + 1, "key", SampleValue, false);
        }

        return history;
    }

    /// <summary>Allows every request.</summary>
    /// <param name="identity">Client identity.</param>
    /// <param name="operation">Operation name.</param>
    /// <param name="token">Request cancellation.</param>
    /// <returns>True.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ValueTask<bool> Allow(string identity, string operation, CancellationToken token) => ValueTask.FromResult(true);
}
