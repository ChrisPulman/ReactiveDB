// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Partitions integer join keys and spills bounded build blocks without repartitioning skewed keys.</summary>
/// <remarks>Build ordinals must arrive in ascending order. Probes run after completion and spilled probes must not overlap.</remarks>
internal sealed class SqlIntegerJoinIndex : IDisposable
{
    /// <summary>Encoded key and build ordinal size.</summary>
    private const int EntryBytes = sizeof(long) + sizeof(int);

    /// <summary>Largest buffered block, kept small enough for stack encoding.</summary>
    private const int BlockEntries = 1024;

    /// <summary>Cutoff below which partition finalization stays on the caller.</summary>
    private const int ParallelThreshold = 2048;

    /// <summary>Initial unrestricted partition capacity.</summary>
    private const int InitialEntries = 16;

    /// <summary>Charge per allocated entry, including spill and resize workspace.</summary>
    private const int EntryCharge = 48;

    /// <summary>Charge for buffers and collection headers per partition.</summary>
    private const int PartitionCharge = 128;

    /// <summary>Ratio between adjacent capacities and between halves of a search interval.</summary>
    private const int BinaryFactor = 2;

    /// <summary>Query account, absent when query memory is unlimited.</summary>
    private readonly SqlQueryResources? _resources;

    /// <summary>Independent build partitions.</summary>
    private readonly Partition[] _partitions;

    /// <summary>Maximum simultaneous partition workers.</summary>
    private readonly int _workers;

    /// <summary>Number of accepted build keys.</summary>
    private int _count;

    /// <summary>Initializes a new instance of the <see cref="SqlIntegerJoinIndex"/> class.</summary>
    /// <param name="resources">Optional bounded query resource account.</param>
    /// <param name="workers">Maximum partition worker count.</param>
    internal SqlIntegerJoinIndex(SqlQueryResources? resources, int workers)
    {
        _resources = resources;
        _workers = workers;
        _partitions = new Partition[workers];
        for (var index = 0; index < _partitions.Length; index++)
        {
            _partitions[index] = new();
        }
    }

    /// <summary>Releases all arrays, temporary files and query reservations.</summary>
    public void Dispose()
    {
        foreach (var partition in _partitions)
        {
            try
            {
                partition.Spill?.Dispose();
            }
            finally
            {
                _resources?.Release(partition.ReservedBytes);
                partition.ReservedBytes = 0;
                partition.Entries = [];
            }
        }
    }

    /// <summary>Mixes a key hash to choose a spill partition.</summary>
    /// <param name="key">Key hash or integer key.</param>
    /// <param name="count">Number of partitions.</param>
    /// <returns>Partition ordinal.</returns>
    internal static int PartitionOf(long key, int count)
    {
        var mixed = unchecked((ulong)key);
        const int mixShift = 33;
        const ulong multiplier = 0xff51afd7ed558ccdUL;
        mixed ^= mixed >> mixShift;
        mixed = unchecked(mixed * multiplier);
        mixed ^= mixed >> mixShift;
        return (int)(mixed % (uint)count);
    }

    /// <summary>Adds a non-null integer key in ascending build ordinal order.</summary>
    /// <param name="key">Build key.</param>
    /// <param name="rightOrdinal">Original build row identity.</param>
    /// <param name="token">Query cancellation.</param>
    internal void Add(long key, int rightOrdinal, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var partition = GetPartition(key);
        if (partition.Entries.Length == 0)
        {
            Allocate(partition);
        }

        if (partition.Count == partition.Entries.Length)
        {
            if (_resources is null)
            {
                Array.Resize(ref partition.Entries, checked(partition.Entries.Length * BinaryFactor));
            }
            else
            {
                Flush(partition, token);
            }
        }

        partition.Entries[partition.Count] = new(key, rightOrdinal);
        partition.Count++;
        _count++;
    }

    /// <summary>Finalizes independent partitions with bounded parallelism.</summary>
    /// <param name="token">Query cancellation.</param>
    internal void Complete(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (_workers > 1 && _count >= ParallelThreshold)
        {
            _ = Parallel.For(0, _partitions.Length, new ParallelOptions { MaxDegreeOfParallelism = _workers, CancellationToken = token }, index => CompletePartition(_partitions[index], token));
        }
        else
        {
            foreach (var partition in _partitions)
            {
                CompletePartition(partition, token);
            }
        }

        token.ThrowIfCancellationRequested();
    }

    /// <summary>Streams matching ordinals in their original build order.</summary>
    /// <param name="key">Probe key.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Matching build row identities.</returns>
    internal IEnumerable<int> Matches(long key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (TryGetMemoryRange(key, out var start, out var end))
        {
            for (var index = start; index < end; index++)
            {
                token.ThrowIfCancellationRequested();
                yield return GetOrdinal(key, index);
            }

            yield break;
        }

        var spill = GetPartition(key).Spill!;
        spill.Rewind();
        while (spill.ReadBlock(token) is { } block)
        {
            for (var offset = 0; offset < block.Length; offset += EntryBytes)
            {
                token.ThrowIfCancellationRequested();
                if (BinaryPrimitives.ReadInt64LittleEndian(block.AsSpan(offset)) == key)
                {
                    yield return BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(offset + sizeof(long)));
                }
            }
        }
    }

    /// <summary>Finds an allocation-free range in an in-memory partition.</summary>
    /// <param name="key">Probe key.</param>
    /// <param name="start">Inclusive array position.</param>
    /// <param name="end">Exclusive array position.</param>
    /// <returns>Whether the partition is in memory, including empty ranges.</returns>
    private bool TryGetMemoryRange(long key, out int start, out int end)
    {
        var partition = GetPartition(key);
        start = 0;
        end = 0;
        if (partition.Spill is not null)
        {
            return false;
        }

        var low = 0;
        var high = partition.Count;
        while (low < high)
        {
            var middle = low + ((high - low) / BinaryFactor);
            if (partition.Entries[middle].Key < key)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        start = low;
        high = partition.Count;
        while (low < high)
        {
            var middle = low + ((high - low) / BinaryFactor);
            if (partition.Entries[middle].Key <= key)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        end = low;
        return true;
    }

    /// <summary>Reads a build ordinal from a previously found in-memory range.</summary>
    /// <param name="key">Probe key identifying the partition.</param>
    /// <param name="position">Position within the partition.</param>
    /// <returns>Original build ordinal.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private int GetOrdinal(long key, int position) => GetPartition(key).Entries[position].Ordinal;

    /// <summary>Allocates a partition's first buffer after reserving its maximum spill workspace.</summary>
    /// <param name="partition">Partition receiving its first key.</param>
    /// <exception cref="InvalidOperationException">A multirow key block cannot fit under the budget.</exception>
    private void Allocate(Partition partition)
    {
        if (_resources is null)
        {
            partition.Entries = new Entry[InitialEntries];
            return;
        }

        const int budgetDivisor = 3;
        const int minimumEntries = 2;
        var perPartition = _resources.MemoryBudgetBytes / budgetDivisor / _workers;
        var capacity = (int)Math.Clamp((perPartition - PartitionCharge) / EntryCharge, minimumEntries, BlockEntries);
        var charge = (capacity * EntryCharge) + PartitionCharge;
        if (!_resources.TryReserve(charge))
        {
            throw new InvalidOperationException("Integer join exceeded query_memory_bytes before buffering a key partition.");
        }

        partition.ReservedBytes = charge;
        partition.Entries = new Entry[capacity];
    }

    /// <summary>Writes all buffered rows to one checksummed multirow block.</summary>
    /// <param name="partition">Partition to flush.</param>
    /// <param name="token">Query cancellation.</param>
    private void Flush(Partition partition, CancellationToken token)
    {
        var bytes = new byte[partition.Count * EntryBytes];
        for (var index = 0; index < partition.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var entry = partition.Entries[index];
            BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(index * EntryBytes), entry.Key);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan((index * EntryBytes) + sizeof(long)), entry.Ordinal);
        }

        GetSpill(partition).WriteBlock(bytes, token);
        partition.Count = 0;
    }

    /// <summary>Finishes a single partition without creating further workers.</summary>
    /// <param name="partition">Partition to publish.</param>
    /// <param name="token">Query cancellation.</param>
    private void CompletePartition(Partition partition, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (partition.Spill is not null)
        {
            Flush(partition, token);
            partition.Entries = [];
        }
        else
        {
            Array.Sort(partition.Entries, 0, partition.Count, EntryComparer.Instance);
        }

        token.ThrowIfCancellationRequested();
    }

    /// <summary>Finds a partition with a stable integer mixing function.</summary>
    /// <param name="key">Integer key.</param>
    /// <returns>The owned build partition.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Partition GetPartition(long key) => _partitions[PartitionOf(key, _partitions.Length)];

    /// <summary>Creates a query-owned spill stream on the first overflow.</summary>
    /// <param name="partition">Partition requiring storage.</param>
    /// <returns>Owned spill stream.</returns>
    private SqlSpillFile GetSpill(Partition partition) => partition.Spill ??= new SqlSpillFile(_resources!, BlockEntries * EntryBytes);

    /// <summary>A fixed-size integer build entry.</summary>
    /// <param name="Key">Integer equality key.</param>
    /// <param name="Ordinal">Original build row identity.</param>
    private readonly record struct Entry(long Key, int Ordinal);

    /// <summary>Storage belonging to a single independent hash partition.</summary>
    private sealed class Partition
    {
        /// <summary>Resizable array used only by the owning build.</summary>
        private Entry[] _entries = [];

        /// <summary>Gets retained build entries.</summary>
        internal ref Entry[] Entries => ref _entries;

        /// <summary>Gets or sets the valid entry count.</summary>
        internal int Count { get; set; }

        /// <summary>Gets or sets the reservation covering arrays and spill decoding.</summary>
        internal long ReservedBytes { get; set; }

        /// <summary>Gets or sets the append-only build overflow stream.</summary>
        internal SqlSpillFile? Spill { get; set; }
    }

    /// <summary>Sorts key groups and preserves build order within duplicate keys.</summary>
    private sealed class EntryComparer : IComparer<Entry>
    {
        /// <summary>Gets the comparison shared across workers.</summary>
        internal static EntryComparer Instance { get; } = new();

        /// <summary>Compares keys and then original build ordinals.</summary>
        /// <param name="x">First entry.</param>
        /// <param name="y">Second entry.</param>
        /// <returns>The stable key ordering.</returns>
        public int Compare(Entry x, Entry y)
        {
            var comparison = x.Key.CompareTo(y.Key);
            return comparison == 0 ? x.Ordinal.CompareTo(y.Ordinal) : comparison;
        }
    }
}
