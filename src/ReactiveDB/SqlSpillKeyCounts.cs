// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Stores recent key counts in memory and older counts in packed hash partitions.</summary>
/// <param name="resources">Statement resource account.</param>
/// <param name="comparer">SQL key equality.</param>
/// <param name="token">Statement cancellation.</param>
internal sealed class SqlSpillKeyCounts(SqlQueryResources resources, SqlKeyComparer comparer, CancellationToken token) : IDisposable
{
    /// <summary>Indicates a previously unseen key, distinct from a consumed count of zero.</summary>
    internal const long Missing = -1;

    /// <summary>Limits the number of open files while splitting probe I/O.</summary>
    private const int PartitionCount = 8;

    /// <summary>Budget divisor allowing room for other operators and spill workspace.</summary>
    private const int RetentionDivisor = 4;

    /// <summary>Budget divisor for each packed block.</summary>
    private const int BlockDivisor = 32;

    /// <summary>Maximum payload of one block.</summary>
    private const int MaximumBlock = 16 * 1024;

    /// <summary>Recent assignments, containing only the latest count for each key.</summary>
    private readonly Dictionary<object?[], long> _pending =
#if NET11_0_OR_GREATER
        [with(comparer)];
#else
        new(comparer);
#endif

    /// <summary>Append-only older assignments by key hash.</summary>
    private readonly SqlPackedSpill?[] _partitions = new SqlPackedSpill?[PartitionCount];

    /// <summary>Statement limit for retained logical keys.</summary>
    private readonly SqlStatementLimits _limits = SqlStatementLimits.Active;

    /// <summary>Block capacity, bounded by the statement memory limit.</summary>
    private readonly int _blockBytes = (int)Math.Min(MaximumBlock, resources.MemoryBudgetBytes / BlockDivisor);

    /// <summary>Memory currently reserved for pending assignments.</summary>
    private long _retained;

    /// <summary>Memory currently reserved for write buffers and one probe workspace.</summary>
    private long _workspace;

    /// <summary>Largest decoded memory charge in the pending batch.</summary>
    private long _largestPending;

    /// <summary>Reservation for one packed input block and its current decoded key.</summary>
    private long _probe;

    /// <summary>Number of distinct keys indexed.</summary>
    private long _keys;

    /// <summary>Gets the cancellation token shared by the key tracker and its consumer.</summary>
    internal CancellationToken Token => token;

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var partition in _partitions)
        {
            partition?.Dispose();
        }

        resources.Release(_retained + _workspace + _probe);
    }

    /// <summary>Reads the latest count for the key.</summary>
    /// <param name="key">Probe tuple.</param>
    /// <returns>Remaining count or the missing sentinel.</returns>
    internal long Get(object?[] key)
    {
        if (_pending.TryGetValue(key, out var count))
        {
            return count;
        }

        count = Missing;
        if (_partitions[Partition(key)] is { } partition)
        {
            foreach (var entry in partition.Read(token))
            {
                if (comparer.Equals(entry.Keys, key))
                {
                    count = entry.Position;
                }
            }
        }

        return count;
    }

    /// <summary>Assigns a count, spilling recent assignments when retention fills.</summary>
    /// <param name="key">Owned key tuple.</param>
    /// <param name="previous">Count returned by the last probe.</param>
    /// <param name="value">New count, including zero for consumed occurrences.</param>
    internal void Set(object?[] key, long previous, long value)
    {
        if (previous == Missing)
        {
            _keys++;
            _limits.CheckBuffer(_keys);
        }

        if (_pending.TryGetValue(key, out _))
        {
            _pending[key] = value;
            return;
        }

        var size = SqlSortEntryCodec.GetEncodedSize(new(value, key, null));
        var charge = SqlSortEntryCodec.EstimateCharge(size);
        if (size + sizeof(int) > _blockBytes || charge > resources.MemoryBudgetBytes / RetentionDivisor)
        {
            throw MemoryLimit();
        }

        if (charge > (resources.MemoryBudgetBytes / RetentionDivisor) - _retained)
        {
            Flush();
        }

        Reserve(charge);
        _retained += charge;
        _largestPending = Math.Max(_largestPending, charge);
        _pending.Add(key, value);
    }

    /// <summary>Describes the retained key or workspace limit.</summary>
    /// <returns>Exception naming the configured limit.</returns>
    private static InvalidOperationException MemoryLimit() =>
        new("DISTINCT or set operation exceeded query_memory_bytes while buffering spill keys.");

    /// <summary>Writes one batch of assignments, then releases its in-memory keys.</summary>
    private void Flush()
    {
        var probe = Math.Max(_probe, _blockBytes + _largestPending);
        Reserve(probe - _probe);
        _probe = probe;
        foreach (var pair in _pending)
        {
            var index = Partition(pair.Key);
            var spill = _partitions[index] ??= OpenPartition();
            spill.Append(new(pair.Value, pair.Key, null), token);
        }

        _pending.Clear();
        _pending.TrimExcess();
        resources.Release(_retained);
        _retained = 0;
        _largestPending = 0;
    }

    /// <summary>Reserves a partition writer.</summary>
    /// <returns>New spill partition.</returns>
    private SqlPackedSpill OpenPartition()
    {
        Reserve(_blockBytes);
        _workspace += _blockBytes;
        return new(resources, _blockBytes);
    }

    /// <summary>Maps a SQL key hash to its disk partition.</summary>
    /// <param name="key">Comparison tuple.</param>
    /// <returns>Partition ordinal.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int Partition(object?[] key) => SqlIntegerJoinIndex.PartitionOf(comparer.GetHashCode(key), PartitionCount);

    /// <summary>Reserves memory before allocating retained storage or spill workspace.</summary>
    /// <param name="charge">Requested byte count.</param>
    private void Reserve(long charge)
    {
        if (!resources.TryReserve(charge))
        {
            throw MemoryLimit();
        }
    }
}
