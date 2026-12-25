// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Maintains a max heap whose worst representative can only improve as input arrives.</summary>
/// <typeparam name="TPart">One component of a distinct key.</typeparam>
/// <typeparam name="TWinner">Retained row with its ordering state.</typeparam>
/// <param name="capacity">Total winners needed including the offset.</param>
/// <param name="comparer">Distinct key equality.</param>
/// <param name="winners">Heap storage reused for the final sort.</param>
/// <param name="compare">Order including original position.</param>
internal sealed class SqlWinnerPage<TPart, TWinner>(int capacity, IEqualityComparer<TPart[]> comparer, List<TWinner> winners, Comparison<TWinner> compare)
    where TWinner : struct
{
    /// <summary>Number of children of each binary heap node.</summary>
    private const int Arity = 2;

    /// <summary>Statement budget for retained winners.</summary>
    private readonly SqlStatementLimits _limits = SqlStatementLimits.Active;

    /// <summary>Membership of retained winners only.</summary>
#if NET11_0_OR_GREATER
    private readonly Dictionary<TPart[], Entry> _index = [with(comparer)];
#else
    private readonly Dictionary<TPart[], Entry> _index = new(comparer);
#endif

    /// <summary>Stable handles used to move a winner without hashing its key again.</summary>
    private readonly List<Entry> _entries = [];

    /// <summary>Whether winners still form a circular sequence from worst to best.</summary>
    private bool _ordered = true;

    /// <summary>Worst entry in a circular run, or zero when using the heap.</summary>
    private int _head;

    /// <summary>Inserts, improves or discards one representative, recycling both scratch buffers.</summary>
    /// <param name="key">Key buffer exchanged on insertion.</param>
    /// <param name="candidate">Validated input with original position.</param>
    /// <returns>Discarded representative for reuse, or null when the page grew.</returns>
    internal TWinner? Offer(ref TPart[] key, TWinner candidate)
    {
        if (winners.Count == capacity && compare(candidate, winners[_head]) >= 0)
        {
            return candidate;
        }

        ref var entry = ref CollectionsMarshal.GetValueRefOrAddDefault(_index, key, out var found);
        if (found)
        {
            return compare(candidate, winners[entry!.Slot]) < 0 ? Improve(entry.Slot, candidate) : candidate;
        }

        if (winners.Count < capacity)
        {
            _limits.CheckBuffer(winners.Count + 1L);
            entry = new(key, winners.Count);
            Insert(entry, candidate);
            key = new TPart[key.Length];
            return null;
        }

        // A previously evicted key can re-enter only with a better row than its former winner.
        var root = _entries[_head];
        entry = root;
        _ = _index.Remove(root.Key);
        root.Exchange(ref key);
        return Improve(_head, candidate);
    }

    /// <summary>Raises a new entry until its parent is at least as bad.</summary>
    /// <param name="entry">Owned tuple handle.</param>
    /// <param name="candidate">New representative.</param>
    private void Insert(Entry entry, TWinner candidate)
    {
        var slot = winners.Count;
        if (capacity == int.MaxValue)
        {
            winners.Add(candidate);
            return;
        }

        if (_ordered && slot > 0 && compare(candidate, winners[slot - 1]) > 0)
        {
            _ordered = false;
        }

        _entries.Add(entry);
        winners.Add(candidate);
        while (!_ordered && slot > 0)
        {
            var parent = (slot - 1) / Arity;
            if (compare(winners[parent], candidate) >= 0)
            {
                break;
            }

            Swap(parent, slot);
            slot = parent;
        }
    }

    /// <summary>Sinks an improved winner below any worse children.</summary>
    /// <param name="slot">Heap position being replaced.</param>
    /// <param name="candidate">Better representative.</param>
    /// <returns>Discarded representative.</returns>
    private TWinner Improve(int slot, TWinner candidate)
    {
        var scratch = winners[slot];
        if (capacity == int.MaxValue)
        {
            winners[slot] = candidate;
            return scratch;
        }

        var entry = _entries[slot];
        if (_ordered)
        {
            if (AppendBest(slot, candidate))
            {
                return scratch;
            }

            StartHeap();
            slot = entry.Slot;
        }

        while (slot < winners.Count / Arity)
        {
            var child = (slot * Arity) + 1;
            var right = child + 1;
            if (right < winners.Count && compare(winners[right], winners[child]) > 0)
            {
                child = right;
            }

            if (compare(candidate, winners[child]) >= 0)
            {
                break;
            }

            winners[slot] = winners[child];
            _entries[slot] = _entries[child];
            _entries[slot].Slot = slot;
            slot = child;
        }

        winners[slot] = candidate;
        _entries[slot] = entry;
        entry.Slot = slot;
        return scratch;
    }

    /// <summary>Overwrites the oldest entry when input improves monotonically.</summary>
    /// <param name="slot">Entry being replaced.</param>
    /// <param name="candidate">Incoming representative.</param>
    /// <returns>Whether the circular run remains ordered.</returns>
    private bool AppendBest(int slot, TWinner candidate)
    {
        if (winners.Count != capacity || slot != _head)
        {
            return false;
        }

        var last = _head == 0 ? winners.Count - 1 : _head - 1;
        if (compare(candidate, winners[last]) > 0)
        {
            return false;
        }

        winners[slot] = candidate;
        _head = slot + 1 == winners.Count ? 0 : slot + 1;
        return true;
    }

    /// <summary>Rotates the ordered run into a valid max heap once, preserving all handles.</summary>
    private void StartHeap()
    {
        _ordered = false;
        if (_head == 0)
        {
            return;
        }

        Reverse(0, _head - 1);
        Reverse(_head, winners.Count - 1);
        Reverse(0, winners.Count - 1);
        _head = 0;
    }

    /// <summary>Reverses a segment of representatives together with their key handles.</summary>
    /// <param name="start">First position.</param>
    /// <param name="end">Last position.</param>
    private void Reverse(int start, int end)
    {
        while (start < end)
        {
            Swap(start, end);
            start++;
            end--;
        }
    }

    /// <summary>Moves both representatives and their index handles.</summary>
    /// <param name="first">First heap position.</param>
    /// <param name="second">Second heap position.</param>
    private void Swap(int first, int second)
    {
        (winners[first], winners[second]) = (winners[second], winners[first]);
        (_entries[first], _entries[second]) = (_entries[second], _entries[first]);
        _entries[first].Slot = first;
        _entries[second].Slot = second;
    }

    /// <summary>Maps one retained distinct key to its current heap position.</summary>
    /// <param name="key">Owned tuple.</param>
    /// <param name="slot">Initial heap position.</param>
    private sealed class Entry(TPart[] key, int slot)
    {
        /// <summary>Gets the retained tuple.</summary>
        internal TPart[] Key { get; private set; } = key;

        /// <summary>Gets or sets its heap position.</summary>
        internal int Slot { get; set; } = slot;

        /// <summary>Exchanges a detached tuple with the current probe.</summary>
        /// <param name="probe">Incoming tuple, replaced by the evicted buffer.</param>
        internal void Exchange(ref TPart[] probe) => (probe, Key) = (Key, probe);
    }
}
