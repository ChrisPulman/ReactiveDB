// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Tracks heavy hitters with a bounded minimum heap and a frequency filter.</summary>
/// <typeparam name="T">Observed value type.</typeparam>
/// <param name="k">Maximum returned keys.</param>
/// <param name="comparer">Key equality for the input domain.</param>
internal sealed class TopK<T>(int k, IEqualityComparer<TopK<T>.Key>? comparer)
{
    /// <summary>Tracked candidates per requested result.</summary>
    private const int Ratio = 3;

    /// <summary>Monitored values by key.</summary>
    private readonly Dictionary<Key, Candidate> _lookup =
#if NET11_0_OR_GREATER
        [with(comparer)];
#else
        new(comparer);
#endif

    /// <summary>Least frequent candidate first, breaking ties by latest update.</summary>
    private readonly List<Candidate> _heap = [];

    /// <summary>Approximate counts of unmonitored keys, allocated only at capacity.</summary>
    private long[]? _filter;

    /// <summary>Sequence number of the latest observation.</summary>
    private long _sequence;

    /// <summary>Adds one non-null observation.</summary>
    /// <param name="value">Observed value.</param>
    internal void Add(T value)
    {
        _sequence++;
        var key = new Key(value);
        if (!_lookup.TryGetValue(key, out var entry))
        {
            if (_heap.Count < k * Ratio)
            {
                Insert(key);
                return;
            }

            entry = _heap[0];
            if (!Admit(key, entry))
            {
                return;
            }
        }

        entry.Count++;
        entry.Updated = _sequence;
        Sink(entry);
    }

    /// <summary>Copies ranked results without changing the running state of a window.</summary>
    /// <returns>Most frequent keys in descending frequency order or null for no observations.</returns>
    internal IReadOnlyList<T>? Result()
    {
        if (_heap.Count == 0)
        {
            return null;
        }

        Candidate[] ranked = [.. _heap];
        Array.Sort(ranked, static (a, b) => Compare(b, a));
        var result = new T[Math.Min(k, ranked.Length)];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = ranked[i].Item.Value;
        }

        return Array.AsReadOnly(result);
    }

    /// <summary>Orders candidates for eviction, keeping the earliest to reach a frequency.</summary>
    /// <param name="left">First candidate.</param>
    /// <param name="right">Second candidate.</param>
    /// <returns>Negative if the first candidate should be evicted first.</returns>
    private static int Compare(Candidate left, Candidate right) =>
        left.Count == right.Count ? right.Updated.CompareTo(left.Updated) : left.Count.CompareTo(right.Count);

    /// <summary>Inserts a new minimum, which has frequency one and the most recent update.</summary>
    /// <param name="key">Previously unseen key.</param>
    private void Insert(Key key)
    {
        const int children = 2;
        var entry = new Candidate(key, _sequence);
        _lookup.Add(key, entry);
        var slot = _heap.Count;
        _heap.Add(entry);
        while (slot > 0)
        {
            var parent = (slot - 1) / children;
            Move(_heap[parent], slot);
            slot = parent;
        }

        Move(entry, slot);
    }

    /// <summary>Defers low-frequency misses until their bucket reaches the current minimum.</summary>
    /// <param name="key">Incoming key.</param>
    /// <param name="minimum">Eviction candidate.</param>
    /// <returns>Whether the key now owns the minimum counter.</returns>
    private bool Admit(Key key, Candidate minimum)
    {
        const int buckets = 8;
        _filter ??= new long[BitOperations.RoundUpToPowerOf2((uint)(_heap.Count * buckets))];
        var mask = _filter.Length - 1;
        ref var count = ref _filter[Bucket(key, mask)];
        if (count + 1 < minimum.Count)
        {
            count++;
            return false;
        }

        _filter[Bucket(minimum.Item, mask)] = minimum.Count;
        _ = _lookup.Remove(minimum.Item);
        minimum.Item = key;
        _lookup.Add(key, minimum);
        return true;
    }

    /// <summary>Spreads related key hashes over a power-of-two filter.</summary>
    /// <param name="key">Observed key.</param>
    /// <param name="mask">Filter index mask.</param>
    /// <returns>Filter slot.</returns>
    private int Bucket(Key key, int mask) => unchecked((int)SqlSampleRandom.Mix((uint)_lookup.Comparer.GetHashCode(key))) & mask;

    /// <summary>Restores heap order after increasing a frequency.</summary>
    /// <param name="entry">Updated candidate.</param>
    private void Sink(Candidate entry)
    {
        const int children = 2;
        var slot = entry.Position;
        while (slot < _heap.Count / children)
        {
            var child = (slot * children) + 1;
            if (child + 1 < _heap.Count && Compare(_heap[child + 1], _heap[child]) < 0)
            {
                child++;
            }

            if (Compare(entry, _heap[child]) <= 0)
            {
                break;
            }

            Move(_heap[child], slot);
            slot = child;
        }

        Move(entry, slot);
    }

    /// <summary>Updates the index and heap slot together.</summary>
    /// <param name="entry">Candidate being moved.</param>
    /// <param name="slot">New position.</param>
    private void Move(Candidate entry, int slot)
    {
        entry.Position = slot;
        _heap[slot] = entry;
    }

    /// <summary>Wraps a non-null observation from a possibly nullable stream.</summary>
    /// <param name="Value">Original value.</param>
    internal readonly record struct Key(T Value);

    /// <summary>Mutable counter shared by the heap and lookup.</summary>
    /// <param name="item">First observed key.</param>
    /// <param name="updated">Initial arrival.</param>
    private sealed class Candidate(Key item, long updated)
    {
        /// <summary>Gets or sets the monitored key.</summary>
        internal Key Item { get; set; } = item;

        /// <summary>Gets or sets the estimated frequency.</summary>
        internal long Count { get; set; } = 1;

        /// <summary>Gets or sets the last observation position.</summary>
        internal long Updated { get; set; } = updated;

        /// <summary>Gets or sets the heap slot.</summary>
        internal int Position { get; set; }
    }
}
