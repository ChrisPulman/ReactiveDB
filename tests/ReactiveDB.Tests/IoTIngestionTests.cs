// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies concurrent telemetry admission, atomic errors and durable acknowledgements.</summary>
public sealed class IoTIngestionTests
{
    /// <summary>Small pending row capacity.</summary>
    private const int QueueCapacity = 4;

    /// <summary>Concurrent batch bound.</summary>
    private const int BatchSize = 16;

    /// <summary>Batch used to force atomic failures.</summary>
    private const int AtomicBatchSize = 3;

    /// <summary>Concurrent producer row count.</summary>
    private const int ConcurrentRows = 128;

    /// <summary>Rows spanning full and partial batches.</summary>
    private const int PartialRows = 10;

    /// <summary>Durable workload row count.</summary>
    private const int DurableRows = 32;

    /// <summary>Short timer collection window.</summary>
    private const int CollectionMilliseconds = 5;

    /// <summary>Long window ended by disposal.</summary>
    private const int DrainWindowSeconds = 30;

    /// <summary>Bounded test signal wait.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Second telemetry key.</summary>
    private const int SecondRow = 2;

    /// <summary>Third telemetry key.</summary>
    private const int ThirdRow = 3;

    /// <summary>External writer telemetry key.</summary>
    private const int ExternalRow = 4;

    /// <summary>First ingestion commit version.</summary>
    private const long FirstCommit = 2;

    /// <summary>Second ingestion commit version.</summary>
    private const long SecondCommit = 3;

    /// <summary>Third ingestion commit version.</summary>
    private const long ThirdCommit = 4;

    /// <summary>Catalog version after the size-bound workload.</summary>
    private const long PartialVersion = 5;

    /// <summary>Typed telemetry identifier.</summary>
    private static readonly TableDefinition<int, int> Rows = new("telemetry", static value => value);

    /// <summary>Checks cache visibility at successful and failed acknowledgement boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CacheFollowsPublication()
    {
        var database = await CreateAsync();
        var cache = database.WithLocalCache(Rows);
        await using var ingestion = new IoTIngestion<int, int>(database, Rows, QueueCapacity, 1, TimeSpan.Zero);
        _ = await ingestion.InsertAsync(1);
        var snapshot = database.Current;
        var first = await cache.ReadAllAsync();
        await Assert.That(first.Length).IsEqualTo(1);
        await Assert.That(first[0]).IsEqualTo(1);
        await Assert.That(async () => await ingestion.InsertAsync(1)).Throws<InvalidOperationException>();
        await Assert.That((await cache.ReadAllAsync()).Equals(first)).IsTrue();
        _ = await ingestion.InsertAsync(SecondRow);
        await Assert.That((await cache.ReadAllAsync()).Length).IsEqualTo(SecondRow);
        await Assert.That((await cache.ReadAllAsync(snapshot)).Length).IsEqualTo(1);
    }

    /// <summary>Checks that a pending batch wakes for a later item and stops on closure.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PartialBatchWakeup()
    {
        var queue = System.Threading.Channels.Channel.CreateBounded<int>(QueueCapacity);
        var entries = new List<int>();
        await queue.Writer.WriteAsync(1);
        var delay = TimeSpan.FromSeconds(DrainWindowSeconds);
        var pending = IngestionBatch.CollectAsync(queue.Reader, BatchSize, delay, entries);
        await Assert.That(pending.IsCompleted).IsFalse();
        await queue.Writer.WriteAsync(SecondRow);
        queue.Writer.Complete();
        await pending;
        await Assert.That(entries.Count).IsEqualTo(SecondRow);
        await Assert.That(entries[0]).IsEqualTo(1);
        await Assert.That(entries[1]).IsEqualTo(SecondRow);
    }

    /// <summary>Checks many producers with a queue smaller than a batch.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConcurrentClients()
    {
        var database = await CreateAsync();

        // The producers fill an exact number of batches. Let size trigger publication even on a busy pool.
        await using var ingestion = new IoTIngestion<int, int>(database, Rows, QueueCapacity, BatchSize, TimeSpan.FromSeconds(DrainWindowSeconds));
        var writes = new Task[ConcurrentRows];
        for (var value = 0; value < writes.Length; value++)
        {
            var row = value;
            writes[value] = Task.Run(() => VerifyWriteAsync(database, ingestion, row));
        }

        await Task.WhenAll(writes);
        await Assert.That(database.Current.Open(Rows).Current.Rows.Count).IsEqualTo(ConcurrentRows);
        await Assert.That(database.Current.Version < ConcurrentRows + 1).IsTrue();
    }

    /// <summary>Checks the strict row limit and closure of a partial batch during disposal.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SizeLimit()
    {
        var database = await CreateAsync();
        var ingestion = new IoTIngestion<int, int>(database, Rows, BatchSize, AtomicBatchSize, TimeSpan.FromSeconds(DrainWindowSeconds));
        var writes = SubmitRows(ingestion, PartialRows);
        await ingestion.DisposeAsync();
        var versions = await Task.WhenAll(writes);
        var counts = new Dictionary<long, int>();
        foreach (var version in versions)
        {
            _ = counts.TryGetValue(version, out var count);
            counts[version] = count + 1;
            await Assert.That(counts[version] <= AtomicBatchSize).IsTrue();
        }

        await Assert.That(database.Current.Version).IsEqualTo(PartialVersion);
    }

    /// <summary>Duplicate keys reject every row of a batch and do not poison later batches.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AtomicFailureAndDrain()
    {
        var database = await CreateAsync();
        var ingestion = new IoTIngestion<int, int>(database, Rows, QueueCapacity, AtomicBatchSize, TimeSpan.FromSeconds(DrainWindowSeconds));
        var first = ingestion.InsertAsync(1).AsTask();
        var second = ingestion.InsertAsync(SecondRow).AsTask();
        var duplicate = ingestion.InsertAsync(1).AsTask();
        await Assert.That(async () => await first).Throws<InvalidOperationException>();
        await Assert.That(async () => await second).Throws<InvalidOperationException>();
        await Assert.That(async () => await duplicate).Throws<InvalidOperationException>();
        await Assert.That(database.Current.Version).IsEqualTo(1L);
        await Assert.That(database.Current.Open(Rows).Current.Rows.IsEmpty).IsTrue();
        var last = ingestion.InsertAsync(ThirdRow).AsTask();
        await ingestion.DisposeAsync();
        await Assert.That(await last).IsEqualTo(FirstCommit);
        await ingestion.DisposeAsync();
        await Assert.That(async () => await ingestion.InsertAsync(ExternalRow)).Throws<System.Threading.Channels.ChannelClosedException>();
    }

    /// <summary>Cancellation is an admission decision and does not obscure admitted outcomes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationAndTimer()
    {
        var database = await CreateAsync();
        await using var ingestion = new IoTIngestion<int, int>(database, Rows, 1, PartialRows, TimeSpan.FromMilliseconds(CollectionMilliseconds));
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(async () => await ingestion.InsertAsync(0, canceled.Token)).Throws<OperationCanceledException>();
        using var admitted = new CancellationTokenSource();
        var write = ingestion.InsertAsync(1, admitted.Token).AsTask();
        await admitted.CancelAsync();
        await Assert.That(await write.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds))).IsEqualTo(FirstCommit);
        await using var immediate = new IoTIngestion<int, int>(database, Rows, QueueCapacity, BatchSize, TimeSpan.Zero);
        await Assert.That(await immediate.InsertAsync(SecondRow)).IsEqualTo(SecondCommit);
        await using var defaults = new IoTIngestion<int, int>(database, Rows);
        await Assert.That(await defaults.InsertAsync(ThirdRow)).IsEqualTo(ThirdCommit);
        await using var largeBound = new IoTIngestion<int, int>(database, Rows, 1, int.MaxValue, TimeSpan.Zero);
        await Assert.That(await largeBound.InsertAsync(ExternalRow)).IsEqualTo(PartialVersion);
    }

    /// <summary>Checks validation before starting a background worker.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Arguments()
    {
        var database = new Database();
        await Assert.That(static () => new IoTIngestion<int, int>((Database)null!, Rows)).Throws<ArgumentNullException>();
        await Assert.That(static () => new IoTIngestion<int, int>((DatabaseFile)null!, Rows)).Throws<ArgumentNullException>();
        await Assert.That(() => new IoTIngestion<int, int>(database, null!)).Throws<ArgumentNullException>();
        await Assert.That(() => new IoTIngestion<int, int>(database, Rows, 0, BatchSize, null)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new IoTIngestion<int, int>(database, Rows, QueueCapacity, 0, null)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new IoTIngestion<int, int>(database, Rows, QueueCapacity, BatchSize, TimeSpan.FromSeconds(-1))).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new IoTIngestion<int, int>(database, Rows, QueueCapacity, BatchSize, TimeSpan.MaxValue)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Blocks storage to check bounded admission, acknowledgement ordering and no error replay.</summary>
    /// <param name="conflict">Whether an external transaction wins instead of a storage failure.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BackpressureAndFailure(bool conflict)
    {
        var directory = Directory.CreateTempSubdirectory();
        var gate = new StagingGate(conflict);
        try
        {
            var schema = new DatabaseSchema().Register(Rows, StorageJsonContext.Default.Int32Array);
            await using var database = await DatabaseFile.OpenCoreAsync(
                Path.Combine(directory.FullName, "gated.dbrx"),
                schema,
                gate.WriteAsync,
                CancellationToken.None);
            _ = await database.WriteAsync(CreateTable, CancellationToken.None);
            await using var ingestion = new IoTIngestion<int, int>(database, Rows, 1, 1, null);
            var first = ingestion.InsertAsync(1).AsTask();
            await gate.Started.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
            var second = ingestion.InsertAsync(SecondRow).AsTask();
            using var cancellation = new CancellationTokenSource();
            var blocked = ingestion.InsertAsync(ThirdRow, cancellation.Token).AsTask();
            await Assert.That(first.IsCompleted).IsFalse();
            await Assert.That(second.IsCompleted).IsFalse();
            await Assert.That(blocked.IsCompleted).IsFalse();
            await Assert.That(database.Current.Version).IsEqualTo(1L);
            await cancellation.CancelAsync();
            await Assert.That(async () => await blocked).Throws<OperationCanceledException>();
            if (conflict)
            {
                _ = await database.WriteAsync(
                    static async (transaction, token) =>
                {
                    _ = await transaction.Open(Rows).InsertAsync([ExternalRow], token);
                },
                    CancellationToken.None);
            }

            gate.Release.SetResult();
            if (conflict)
            {
                await Assert.That(async () => await first).Throws<InvalidOperationException>();
            }
            else
            {
                await Assert.That(async () => await first).Throws<IOException>();
            }

            _ = await second;
            await Assert.That(database.Current.Open(Rows).Current.Rows.ContainsKey(1)).IsFalse();
            await Assert.That(database.Current.Open(Rows).Current.Rows.ContainsKey(SecondRow)).IsTrue();
            await Assert.That(database.Current.Open(Rows).Current.Rows.ContainsKey(ThirdRow)).IsFalse();
            await Assert.That(gate.Calls).IsEqualTo(conflict ? ExternalRow : ThirdRow);
        }
        finally
        {
            _ = gate.Release.TrySetResult();
            directory.Delete(true);
        }
    }

    /// <summary>Reopens a database after concurrent acknowledged inserts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Persistence()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "telemetry.dbrx");
        var schema = new DatabaseSchema().Register(Rows, StorageJsonContext.Default.Int32Array);
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                _ = await database.WriteAsync(CreateTable, CancellationToken.None);
                var cache = database.WithLocalCache(Rows);
                await Assert.That((await cache.ReadAllAsync()).IsEmpty).IsTrue();
                await using var ingestion = new IoTIngestion<int, int>(database, Rows);
                var results = await Task.WhenAll(SubmitRows(ingestion, DurableRows));
                await Assert.That((await cache.ReadAllAsync()).Length).IsEqualTo(DurableRows);
                foreach (var version in results)
                {
                    await Assert.That(version <= database.Current.Version).IsTrue();
                }
            }

            await using var recovered = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(recovered.Current.Open(Rows).Current.Rows.Count).IsEqualTo(DurableRows);
            var bounded = recovered.WithLocalCache(Rows, DurableRows);
            await Assert.That((await bounded.ReadAllAsync()).Length).IsEqualTo(DurableRows);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Creates the target table before ingestion starts.</summary>
    /// <returns>Initialized database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.WriteAsync(CreateTable, CancellationToken.None);
        return database;
    }

    /// <summary>Creates the typed table in one transaction.</summary>
    /// <param name="transaction">Staging transaction.</param>
    /// <param name="token">Cancellation before staging.</param>
    /// <returns>Staging completion.</returns>
    private static ValueTask CreateTable(DatabaseTransaction transaction, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        _ = transaction.Create(Rows);
        return ValueTask.CompletedTask;
    }

    /// <summary>Submits a bounded test workload without awaiting individual acknowledgements.</summary>
    /// <param name="ingestion">Shared target.</param>
    /// <param name="count">Rows to submit.</param>
    /// <returns>Outstanding acknowledgements.</returns>
    private static Task<long>[] SubmitRows(IoTIngestion<int, int> ingestion, int count)
    {
        var writes = new Task<long>[count];
        for (var row = 0; row < count; row++)
        {
            writes[row] = ingestion.InsertAsync(row).AsTask();
        }

        return writes;
    }

    /// <summary>Checks the state visible immediately after an acknowledgement.</summary>
    /// <param name="database">Published target.</param>
    /// <param name="ingestion">Shared target.</param>
    /// <param name="row">Telemetry key.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyWriteAsync(Database database, IoTIngestion<int, int> ingestion, int row)
    {
        var version = await ingestion.InsertAsync(row);
        await Assert.That(database.Current.Version >= version).IsTrue();
        await Assert.That(database.Current.Open(Rows).Current.Rows.ContainsKey(row)).IsTrue();
    }

    /// <summary>Pauses the first telemetry commit before publication.</summary>
    /// <param name="conflict">Whether to allow staging after the gate opens.</param>
    private sealed class StagingGate(bool conflict)
    {
        /// <summary>Maximum storage gate wait.</summary>
        private const int StorageTimeoutSeconds = TestHangGuard.Seconds;

        /// <summary>Number of staging attempts.</summary>
        private int _calls;

        /// <summary>Gets the staging arrival signal.</summary>
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets the staging release signal.</summary>
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets the observed staging attempts.</summary>
        public int Calls => Volatile.Read(ref _calls);

        /// <summary>Stages once or injects an error after the gate opens.</summary>
        /// <param name="path">Temporary commit path.</param>
        /// <param name="payload">Serialized batch.</param>
        /// <param name="token">Staging cancellation.</param>
        /// <returns>Staging completion.</returns>
        /// <exception cref="IOException">Injected pre-publication failure.</exception>
        public async ValueTask WriteAsync(string path, ReadOnlyMemory<byte> payload, CancellationToken token)
        {
            if (Interlocked.Increment(ref _calls) == SecondRow)
            {
                Started.SetResult();
                await Release.Task.WaitAsync(TimeSpan.FromSeconds(StorageTimeoutSeconds), token);
                if (!conflict)
                {
                    throw new IOException("Injected staging failure.");
                }
            }

            await DatabaseFile.WriteFileAsync(path, payload, token);
        }
    }
}
