// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.ExceptionServices;

namespace ReactiveDB;

/// <summary>Owns the shared state and the open partitions of one scan.</summary>
/// <param name="workers">Largest number of open partitions.</param>
/// <param name="token">Scan cancellation.</param>
internal sealed class ApplicationTablePartitionRun(int workers, CancellationToken token) : IAsyncDisposable
{
    /// <summary>Stops all partitions when the scan ends for any reason.</summary>
    private readonly CancellationTokenSource _stop = CancellationTokenSource.CreateLinkedTokenSource(token);

    /// <summary>Open partitions in reading order.</summary>
    private readonly List<Slot> _slots = [];

    /// <summary>Shared state after a successful open.</summary>
    private ApplicationTablePartitionedScan? _scan;

    /// <summary>Number of partitions.</summary>
    private int _count;

    /// <summary>Next partition to open.</summary>
    private int _next;

    /// <summary>Position of the partition that is read next.</summary>
    private int _cursor;

    /// <summary>Partition whose last batch the caller is still reading.</summary>
    private Slot? _borrowed;

    /// <summary>Whether a callback failed, so that its error takes precedence over cleanup errors.</summary>
    private bool _failed;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        Exception? failure = null;
        foreach (var slot in _slots)
        {
            failure = await CloseAsync(slot, failure).ConfigureAwait(false);
        }

        if (_scan is not null)
        {
            failure = await CloseAsync(_scan, failure).ConfigureAwait(false);
        }

        _stop.Dispose();
        if (failure is not null && !_failed)
        {
            ExceptionDispatchInfo.Throw(failure);
        }
    }

    /// <summary>Creates the shared state and starts the first partitions.</summary>
    /// <param name="open">Creates the shared state.</param>
    /// <param name="request">Scan request.</param>
    /// <returns>Completion after the first partitions started.</returns>
    /// <exception cref="InvalidOperationException">The callback returned no state or a negative partition count.</exception>
    internal async ValueTask OpenAsync(Func<ApplicationTableScan, CancellationToken, ValueTask<ApplicationTablePartitionedScan>> open, ApplicationTableScan request)
    {
        _scan = await open(request, _stop.Token).ConfigureAwait(false) ?? throw new InvalidOperationException("The partitioned scan has no shared state.");
        _count = _scan.PartitionCount;
        if (_count < 0)
        {
            throw new InvalidOperationException("The partition count is negative.");
        }

        while (_next < Math.Min(workers, _count))
        {
            _slots.Add(Start());
        }
    }

    /// <summary>Reads the next batch. The previous batch is no longer used after this call.</summary>
    /// <returns>Next batch, or null after the last partition.</returns>
    internal async ValueTask<IReadOnlyList<object?[]>?> ReadAsync()
    {
        _borrowed?.Read();
        _borrowed = null;
        while (_slots.Count != 0)
        {
            _cursor %= _slots.Count;
            var slot = _slots[_cursor];
            if (await WaitAsync(slot).ConfigureAwait(false) is { } batch)
            {
                _borrowed = slot;
                _cursor++;
                return batch;
            }

            _slots.RemoveAt(_cursor);
            await slot.DisposeAsync().ConfigureAwait(false);
            if (_next == _count)
            {
                continue;
            }

            _slots.Insert(_cursor, Start());
            _cursor++;
        }

        return null;
    }

    /// <summary>Releases one state and keeps the first failure.</summary>
    /// <param name="state">Partition or shared state.</param>
    /// <param name="failure">Earlier failure.</param>
    /// <returns>First failure, or null.</returns>
    private static async ValueTask<Exception?> CloseAsync(IAsyncDisposable state, Exception? failure)
    {
        try
        {
            await state.DisposeAsync().ConfigureAwait(false);
            return failure;
        }
        catch (Exception error)
        {
            return failure ?? error;
        }
    }

    /// <summary>Waits for the pending batch of a partition.</summary>
    /// <param name="slot">Open partition.</param>
    /// <returns>Batch, or null at the end of the partition.</returns>
    private async ValueTask<IReadOnlyList<object?[]>?> WaitAsync(Slot slot)
    {
        try
        {
            return await slot.Pending.ConfigureAwait(false);
        }
        catch
        {
            _failed = true;
            throw;
        }
    }

    /// <summary>Opens the next partition and reads its first batch in the background.</summary>
    /// <returns>Open partition.</returns>
    private Slot Start()
    {
        var slot = new Slot(_scan!, _next, _stop.Token);
        _next++;
        slot.Read();
        return slot;
    }

    /// <summary>Owns one partition and its only pending read.</summary>
    /// <param name="scan">Shared state.</param>
    /// <param name="index">Partition number.</param>
    /// <param name="stop">Ends the partition with the scan.</param>
    private sealed class Slot(ApplicationTablePartitionedScan scan, int index, CancellationToken stop) : IAsyncDisposable
    {
        /// <summary>Local state after a successful open.</summary>
        private ApplicationTablePartition? _partition;

        /// <summary>Gets the pending batch.</summary>
        internal Task<IReadOnlyList<object?[]>?> Pending { get; private set; } = Task.FromResult<IReadOnlyList<object?[]>?>(null);

        /// <inheritdoc/>
        public async ValueTask DisposeAsync()
        {
            // The local state must not be disposed while its last read is still running.
            await ((Task)Pending).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (_partition is { } partition)
            {
                await partition.DisposeAsync().ConfigureAwait(false);
            }
        }

        /// <summary>Starts the next read.</summary>
        internal void Read() => Pending = Task.Run(ReadAsync, CancellationToken.None);

        /// <summary>Opens the partition on first use and reads one batch.</summary>
        /// <returns>Batch, or null at the end of the partition.</returns>
        /// <exception cref="InvalidOperationException">The callback returned no partition.</exception>
        private async Task<IReadOnlyList<object?[]>?> ReadAsync()
        {
            stop.ThrowIfCancellationRequested();
            _partition ??= await scan.OpenPartitionAsync(index, stop).ConfigureAwait(false) ?? throw new InvalidOperationException("The scan returned no partition.");
            return await _partition.ReadAsync(stop).ConfigureAwait(false);
        }
    }
}
