// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;

namespace ReactiveDB.Tests;

/// <summary>Checks partition-local state, its order, its parallel limit and its disposal.</summary>
public sealed class ApplicationTablePartitionTests
{
    /// <summary>Partitions of the usual scan.</summary>
    private const int Partitions = 5;

    /// <summary>Largest number of open partitions.</summary>
    private const int Workers = 3;

    /// <summary>Reads all rows of the test function.</summary>
    private const string Query = "SELECT id FROM app_parts()";

    /// <summary>The order is stable, empty batches do not end a partition, and each partition is released once.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task OrderDoesNotDependOnTiming()
    {
        const int runs = 5;
        const string expected = "0;10;20;1;11;21;30;40;31;41";
        for (var run = 0; run < runs; run++)
        {
            var scan = new Scan(Partitions) { Delay = true };
            await Assert.That(await ReadAsync(scan, Workers, null)).IsEqualTo(expected);
            await AssertReleasedAsync(scan, Partitions);
            await Assert.That(scan.Peak).IsLessThanOrEqualTo(Workers);
        }
    }

    /// <summary>A small estimate opens one partition at a time.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SmallEstimatesScanSequentially()
    {
        var scan = new Scan(Partitions);
        await Assert.That(await ReadAsync(scan, Workers, ApplicationTableFunction.MaximumBatchSize)).IsEqualTo("0;1;10;11;20;21;30;31;40;41");
        await Assert.That(scan.Peak).IsEqualTo(1);
        var large = new Scan(1);
        await Assert.That(await ReadAsync(large, Workers, ApplicationTableFunction.MaximumBatchSize + 1)).IsEqualTo("0;1");
        var none = new Scan(0);
        await Assert.That(await ReadAsync(none, Workers, null)).IsEmpty();
        await AssertReleasedAsync(none, 0);
    }

    /// <summary>All partitions really run at the same time up to the limit.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PartitionsRunInParallel()
    {
        var scan = new Scan(Workers) { Barrier = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await Assert.That(await ReadAsync(scan, Workers, null)).IsEqualTo("0;10;20;1;11;21");
        await Assert.That(scan.Peak).IsEqualTo(Workers);
    }

    /// <summary>An early stop, a cancellation and a failure release every open partition.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EveryExitReleasesPartitions()
    {
        var stopped = new Scan(Partitions);
        await Assert.That(await ReadAsync(stopped, Workers, null, "SELECT id FROM app_parts() LIMIT 1")).IsEqualTo("0");
        await AssertReleasedAsync(stopped, stopped.Opened);

        using var source = new CancellationTokenSource();
        using var statement = new CancellationTokenSource();
        var hanging = new Scan(Partitions) { Hang = true };
        var reader = ApplicationTablePartitions.CreateReader((_, _) => ValueTask.FromResult<ApplicationTablePartitionedScan>(hanging), Workers);
        await using (var cursor = reader(new([], [0], [], null), statement.Token).GetAsyncEnumerator(source.Token))
        {
            var pending = cursor.MoveNextAsync();
            await source.CancelAsync();
            await Assert.That(async () => await pending).Throws<OperationCanceledException>();
        }

        await AssertReleasedAsync(hanging, hanging.Opened);

        var failing = new Scan(Partitions) { FailRead = true, FailDispose = true };
        await Assert.That(async () => await ReadAsync(failing, Workers, null)).Throws<InvalidOperationException>().WithMessage("read");
        await AssertReleasedAsync(failing, failing.Opened);
    }

    /// <summary>A complete scan can observe two different cancellation tokens.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CompleteScansReleaseLinkedTokens()
    {
        using var source = new CancellationTokenSource();
        using var statement = new CancellationTokenSource();
        var scan = new Scan(Workers);
        var reader = ApplicationTablePartitions.CreateReader((_, _) => ValueTask.FromResult<ApplicationTablePartitionedScan>(scan), Workers);
        var batches = 0;
        await foreach (var batch in reader(new([], [0], [], null), statement.Token).WithCancellation(source.Token))
        {
            batches += batch.Count > 0 ? 1 : 0;
        }

        await Assert.That(batches).IsGreaterThanOrEqualTo(Workers);
        await AssertReleasedAsync(scan, Workers);
    }

    /// <summary>A failed release is reported when the scan itself succeeded.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CleanupFailuresAreReported()
    {
        await Assert.That(static async () => await ReadAsync(new(0) { FailScan = true }, 1, null)).Throws<InvalidOperationException>().WithMessage("scan");
        var both = new Scan(Partitions) { FailDispose = true, FailScan = true };
        await Assert.That(async () => await ReadAsync(both, Workers, null, "SELECT id FROM app_parts() LIMIT 1")).Throws<InvalidOperationException>().WithMessage("partition");
        await AssertReleasedAsync(both, both.Opened);
    }

    /// <summary>Missing state and negative counts are refused.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidScansAreRefused()
    {
        await Assert.That(static async () => await ReadAsync(null, 1, null)).Throws<InvalidOperationException>();
        await Assert.That(static async () => await ReadAsync(new(-1), 1, null)).Throws<InvalidOperationException>();
        await Assert.That(static async () => await ReadAsync(new(1) { Missing = true }, 1, null)).Throws<InvalidOperationException>();
        await Assert.That(static () => ApplicationTablePartitions.CreateReader(static (_, _) => ValueTask.FromResult<ApplicationTablePartitionedScan>(null!), 0)).Throws<ArgumentOutOfRangeException>();
        await using var plain = new PlainScan();
        await using var partition = await plain.OpenPartitionAsync(0, CancellationToken.None);
        await Assert.That(await partition.ReadAsync(CancellationToken.None)).IsNull();
    }

    /// <summary>Runs a query over a partitioned scan.</summary>
    /// <param name="scan">Shared state.</param>
    /// <param name="workers">Parallel limit.</param>
    /// <param name="estimate">Declared estimate.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Rows separated by semicolons.</returns>
    private static async Task<string> ReadAsync(Scan? scan, int workers, long? estimate, string sql = Query)
    {
        var reader = ApplicationTablePartitions.CreateReader((_, _) => ValueTask.FromResult<ApplicationTablePartitionedScan>(scan!), workers);
        var function = new ApplicationTableFunction("app_parts", [], [new("id", typeof(int))], reader) { EstimatedRows = estimate };
        var database = new Database([], [new("tables", ExtensionFixture.Version, [function])]);
        _ = await database.ExecuteSqlAsync("LOAD tables", CancellationToken.None);
        return await ExtensionFixture.TextAsync(database.Current, sql);
    }

    /// <summary>Checks that every opened partition and the shared state were released once, the shared state last.</summary>
    /// <param name="scan">Completed scan.</param>
    /// <param name="opened">Expected number of partitions.</param>
    /// <returns>Completion.</returns>
    private static async Task AssertReleasedAsync(Scan scan, int opened)
    {
        await Assert.That(scan.Opened).IsEqualTo(opened);
        await Assert.That(scan.Events.Count).IsEqualTo(opened + 1);
        var events = scan.Events.ToArray();
        await Assert.That(new HashSet<int>(events).Count).IsEqualTo(opened + 1);
        await Assert.That(events[^1]).IsEqualTo(-1);
        await Assert.That(scan.Overlapped).IsFalse();
    }

    /// <summary>Scan that uses the default releases.</summary>
    private sealed class PlainScan : ApplicationTablePartitionedScan
    {
        /// <inheritdoc/>
        public override int PartitionCount => 1;

        /// <inheritdoc/>
        public override ValueTask<ApplicationTablePartition> OpenPartitionAsync(int index, CancellationToken cancellationToken) =>
            ValueTask.FromResult<ApplicationTablePartition>(new PlainPartition());
    }

    /// <summary>Empty partition that uses the default release.</summary>
    private sealed class PlainPartition : ApplicationTablePartition
    {
        /// <inheritdoc/>
        public override ValueTask<IReadOnlyList<object?[]>?> ReadAsync(CancellationToken cancellationToken) => ValueTask.FromResult<IReadOnlyList<object?[]>?>(null);
    }

    /// <summary>Observable scan.</summary>
    /// <param name="count">Partition count.</param>
    private sealed class Scan(int count) : ApplicationTablePartitionedScan
    {
        /// <summary>Protects the peak.</summary>
        private readonly Lock _gate = new();

        /// <summary>Partitions that are open now.</summary>
        private int _active;

        /// <summary>Partitions opened so far.</summary>
        private int _opened;

        /// <inheritdoc/>
        public override int PartitionCount => count;

        /// <summary>Gets the released partitions in order. The shared state is -1.</summary>
        internal ConcurrentQueue<int> Events { get; } = [];

        /// <summary>Gets the largest number of open partitions.</summary>
        internal int Peak { get; private set; }

        /// <summary>Gets the number of opened partitions.</summary>
        internal int Opened => Volatile.Read(ref _opened);

        /// <summary>Gets or sets a value indicating whether two calls used one partition at the same time.</summary>
        internal bool Overlapped { get; set; }

        /// <summary>Gets a value indicating whether reads finish in a varying order.</summary>
        internal bool Delay { get; init; }

        /// <summary>Gets a value indicating whether reads wait for cancellation.</summary>
        internal bool Hang { get; init; }

        /// <summary>Gets a value indicating whether reads fail.</summary>
        internal bool FailRead { get; init; }

        /// <summary>Gets a value indicating whether partitions fail to release.</summary>
        internal bool FailDispose { get; init; }

        /// <summary>Gets a value indicating whether the shared state fails to release.</summary>
        internal bool FailScan { get; init; }

        /// <summary>Gets a value indicating whether the scan returns no partition.</summary>
        internal bool Missing { get; init; }

        /// <summary>Gets the signal that all partitions are open.</summary>
        internal TaskCompletionSource? Barrier { get; init; }

        /// <inheritdoc/>
        public override async ValueTask<ApplicationTablePartition> OpenPartitionAsync(int index, CancellationToken cancellationToken)
        {
            if (Missing)
            {
                return null!;
            }

            _ = Interlocked.Increment(ref _opened);
            lock (_gate)
            {
                _active++;
                Peak = Math.Max(Peak, _active);
                if (_active == count)
                {
                    _ = Barrier?.TrySetResult();
                }
            }

            if (Barrier is not null)
            {
                await Barrier.Task.WaitAsync(cancellationToken);
            }

            return new Partition(this, index);
        }

        /// <inheritdoc/>
        public override ValueTask DisposeAsync()
        {
            Events.Enqueue(-1);
            return FailScan ? ValueTask.FromException(new InvalidOperationException("scan")) : base.DisposeAsync();
        }

        /// <summary>Records a released partition.</summary>
        /// <param name="index">Partition number.</param>
        internal void Release(int index)
        {
            lock (_gate)
            {
                _active--;
            }

            Events.Enqueue(index);
        }
    }

    /// <summary>Partition with one row, an empty batch and one more row.</summary>
    /// <param name="scan">Shared state.</param>
    /// <param name="index">Partition number.</param>
    private sealed class Partition(Scan scan, int index) : ApplicationTablePartition
    {
        /// <summary>First value distance between partitions.</summary>
        private const int Stride = 10;

        /// <summary>Read that returns an empty batch.</summary>
        private const int EmptyRead = 2;

        /// <summary>Read that returns the last row.</summary>
        private const int LastRead = 3;

        /// <summary>Longest delay in milliseconds.</summary>
        private const int LongestDelay = 4;

        /// <summary>Completed reads.</summary>
        private int _reads;

        /// <summary>Whether a call is running.</summary>
        private int _busy;

        /// <inheritdoc/>
        public override async ValueTask<IReadOnlyList<object?[]>?> ReadAsync(CancellationToken cancellationToken)
        {
            scan.Overlapped |= Interlocked.Exchange(ref _busy, 1) != 0;
            try
            {
                if (scan.Hang)
                {
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                }

                if (scan.Delay)
                {
                    await Task.Delay(LongestDelay - (index % LongestDelay), cancellationToken);
                }

                if (scan.FailRead)
                {
                    throw new InvalidOperationException("read");
                }

                _reads++;
                return _reads switch
                {
                    1 => [[index * Stride]],
                    EmptyRead => [],
                    LastRead => [[(index * Stride) + 1]],
                    _ => null,
                };
            }
            finally
            {
                Volatile.Write(ref _busy, 0);
            }
        }

        /// <inheritdoc/>
        public override ValueTask DisposeAsync()
        {
            scan.Overlapped |= Volatile.Read(ref _busy) != 0;
            scan.Release(index);
            return scan.FailDispose ? ValueTask.FromException(new InvalidOperationException("partition")) : base.DisposeAsync();
        }
    }
}
