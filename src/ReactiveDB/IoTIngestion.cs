// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Threading.Channels;

namespace ReactiveDB;

/// <summary>Serializes concurrent typed producers into bounded atomic insert batches.</summary>
/// <typeparam name="TKey">Primary key type.</typeparam>
/// <typeparam name="TRow">Immutable telemetry row type.</typeparam>
/// <remarks>Share one instance among clients. Duplicate keys or external transaction conflicts fail the whole batch;
/// no callback or batch is retried. Dispose ingestion before its database. Admission cancellation never cancels an admitted row.</remarks>
[System.Diagnostics.DebuggerDisplay("Batch size = {_batchSize}")]
public sealed class IoTIngestion<TKey, TRow> : IAsyncDisposable
    where TKey : notnull
{
    /// <summary>Default pending row limit.</summary>
    private const int DefaultCapacity = 4096;

    /// <summary>Default transaction row limit.</summary>
    private const int DefaultBatchSize = 256;

    /// <summary>Default collection interval.</summary>
    private const int DefaultDelayMilliseconds = 10;

    /// <summary>Bounded pending rows.</summary>
    private readonly Channel<Entry> _queue;

    /// <summary>Existing table to insert into.</summary>
    private readonly TableDefinition<TKey, TRow> _definition;

    /// <summary>Database publication operation.</summary>
    private readonly Func<Func<DatabaseTransaction, CancellationToken, ValueTask>, CancellationToken, ValueTask<long>> _write;

    /// <summary>Maximum rows per transaction.</summary>
    private readonly int _batchSize;

    /// <summary>Maximum collection window after the first row is dequeued.</summary>
    private readonly TimeSpan _delay;

    /// <summary>Single queue consumer and graceful drain.</summary>
    private readonly Task _worker;

    /// <summary>Initializes a new instance of the <see cref="IoTIngestion{TKey, TRow}"/> class with default bounds.</summary>
    /// <param name="database">Target database.</param>
    /// <param name="definition">Existing typed table.</param>
    public IoTIngestion(Database database, TableDefinition<TKey, TRow> definition)
        : this(database, definition, DefaultCapacity, DefaultBatchSize, null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="IoTIngestion{TKey, TRow}"/> class with default bounds.</summary>
    /// <param name="database">Target file database.</param>
    /// <param name="definition">Existing typed table.</param>
    public IoTIngestion(DatabaseFile database, TableDefinition<TKey, TRow> definition)
        : this(database, definition, DefaultCapacity, DefaultBatchSize, null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="IoTIngestion{TKey, TRow}"/> class.</summary>
    /// <param name="database">Target database, owned by the caller.</param>
    /// <param name="definition">Existing typed table.</param>
    /// <param name="capacity">Maximum queued rows, excluding the active batch.</param>
    /// <param name="batchSize">Maximum rows per atomic transaction.</param>
    /// <param name="maxDelay">Collection window; defaults to ten milliseconds.</param>
    public IoTIngestion(Database database, TableDefinition<TKey, TRow> definition, int capacity, int batchSize, TimeSpan? maxDelay)
        : this((database ?? throw new ArgumentNullException(nameof(database))).WriteAsync, definition, capacity, batchSize, maxDelay)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="IoTIngestion{TKey, TRow}"/> class for durable ingestion.</summary>
    /// <param name="database">Target file handle, owned by the caller.</param>
    /// <param name="definition">Existing registered typed table.</param>
    /// <param name="capacity">Maximum queued rows, excluding the active batch.</param>
    /// <param name="batchSize">Maximum rows per atomic transaction.</param>
    /// <param name="maxDelay">Collection window; defaults to ten milliseconds.</param>
    public IoTIngestion(DatabaseFile database, TableDefinition<TKey, TRow> definition, int capacity, int batchSize, TimeSpan? maxDelay)
        : this((database ?? throw new ArgumentNullException(nameof(database))).WriteAsync, definition, capacity, batchSize, maxDelay)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="IoTIngestion{TKey, TRow}"/> class.</summary>
    /// <param name="write">Commit operation, invoked exactly once per batch.</param>
    /// <param name="definition">Table identifier.</param>
    /// <param name="capacity">Queue capacity.</param>
    /// <param name="batchSize">Transaction size bound.</param>
    /// <param name="maxDelay">Batch collection deadline.</param>
    /// <exception cref="ArgumentOutOfRangeException">Bounds are outside their supported range.</exception>
    private IoTIngestion(
        Func<Func<DatabaseTransaction, CancellationToken, ValueTask>, CancellationToken, ValueTask<long>> write,
        TableDefinition<TKey, TRow> definition,
        int capacity,
        int batchSize,
        TimeSpan? maxDelay)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        _delay = maxDelay ?? TimeSpan.FromMilliseconds(DefaultDelayMilliseconds);
        if (_delay < TimeSpan.Zero || _delay.TotalMilliseconds > uint.MaxValue - 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxDelay));
        }

        _definition = definition;
        _write = write;
        _batchSize = batchSize;
        _queue = Channel.CreateBounded<Entry>(new BoundedChannelOptions(capacity) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait, AllowSynchronousContinuations = false });
        _worker = RunAsync();
    }

    /// <summary>Waits for queue space, then waits for the row's atomic commit acknowledgement.</summary>
    /// <param name="row">Immutable row retained until commit.</param>
    /// <param name="cancellationToken">Cancels waiting for admission only; after admission the commit outcome is always observed.</param>
    /// <returns>The published catalog version shared by every row in the batch.</returns>
    /// <remarks>Bound producer concurrency as well as capacity: pending callers retain their own rows. Queue closure rejects admission.
    /// For a file database, an I/O failure can mean an indeterminate durable outcome; reopen and reconcile before resubmitting.</remarks>
    public async ValueTask<long> InsertAsync(TRow row, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var entry = new Entry(row);
        await _queue.Writer.WriteAsync(entry, cancellationToken).ConfigureAwait(false);
        return await entry.Completion.Task.ConfigureAwait(false);
    }

    /// <summary>Admits a row and waits for publication without admission cancellation.</summary>
    /// <param name="row">Immutable telemetry row.</param>
    /// <returns>Published catalog version.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> InsertAsync(TRow row) => InsertAsync(row, CancellationToken.None);

    /// <summary>Closes admission and drains all admitted rows without owning or closing the database.</summary>
    /// <returns>Completion of the drain. Individual insert tasks report their batch errors.</returns>
    public async ValueTask DisposeAsync()
    {
        _ = _queue.Writer.TryComplete();
        await _worker.ConfigureAwait(false);
    }

    /// <summary>Collects and publishes one bounded batch at a time.</summary>
    /// <returns>Completion after queue closure and drain.</returns>
    private async Task RunAsync()
    {
        var entries = new List<Entry>(Math.Min(_batchSize, DefaultBatchSize));
        while (await _queue.Reader.WaitToReadAsync().ConfigureAwait(false))
        {
            await CollectAsync(entries).ConfigureAwait(false);
            await PublishAsync(entries).ConfigureAwait(false);
            entries.Clear();
        }
    }

    /// <summary>Collects entries until the size, deadline or closure boundary.</summary>
    /// <param name="entries">Current batch.</param>
    /// <returns>Collection completion.</returns>
    private async Task CollectAsync(List<Entry> entries)
    {
        using var deadline = new CancellationTokenSource(_delay);
        do
        {
            while (entries.Count < _batchSize && _queue.Reader.TryRead(out var entry))
            {
                entries.Add(entry);
            }

            if (entries.Count == _batchSize || _delay == TimeSpan.Zero)
            {
                break;
            }

            try
            {
                if (!await _queue.Reader.WaitToReadAsync(deadline.Token).ConfigureAwait(false))
                {
                    break;
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
        while (!deadline.IsCancellationRequested);
    }

    /// <summary>Publishes once, then acknowledges or fails every batch member.</summary>
    /// <param name="entries">Admitted batch.</param>
    /// <returns>Completion after acknowledgements.</returns>
    private async Task PublishAsync(List<Entry> entries)
    {
        var rows = new List<TRow>(entries.Count);
        foreach (var entry in entries)
        {
            rows.Add(entry.Row);
        }

        try
        {
            var version = await _write(
                async (transaction, token) =>
                {
                    _ = await transaction.Open(_definition).InsertAsync(rows, token).ConfigureAwait(false);
                },
                CancellationToken.None).ConfigureAwait(false);
            foreach (var entry in entries)
            {
                entry.Completion.SetResult(version);
            }
        }
        catch (Exception error)
        {
            foreach (var entry in entries)
            {
                entry.Completion.SetException(error);
            }
        }
    }

    /// <summary>One admitted row and its definitive publication result.</summary>
    /// <param name="Row">Immutable row.</param>
    private sealed record Entry(TRow Row)
    {
        /// <summary>Gets the asynchronous acknowledgement.</summary>
        public TaskCompletionSource<long> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
