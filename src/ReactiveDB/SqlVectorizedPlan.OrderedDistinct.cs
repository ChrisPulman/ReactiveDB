// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Retains the best ordered row for each distinct tuple across batches.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Creates per-enumeration state for ordered distinct scans.</summary>
    /// <param name="capacity">Requested prefix or the full sort sentinel.</param>
    /// <param name="rows">Retained representatives.</param>
    /// <param name="keys">Stored secondary ordering keys.</param>
    /// <returns>Distinct state or null for ordinary ordered scans.</returns>
    private OrderedDistinct? CreateOrderedDistinct(long capacity, List<OrderedEntry>? rows, SqlRetainedKeys? keys) =>
        _distinctSlots is null ? null : new(_distinctSlots, (int)Math.Min(capacity, int.MaxValue), rows!, (left, right) => Compare(in left, in right, keys));

    /// <summary>Unboxed numeric lane or borrowed text. Null is represented by two absent fields.</summary>
    /// <param name="Bits">Fixed-width value when present.</param>
    /// <param name="Text">Ordinal string when present.</param>
    private readonly record struct Part(long? Bits, string? Text);

    /// <summary>Coordinates winner selection, SQL key equality and secondary sort storage.</summary>
    private sealed class OrderedDistinct
    {
        /// <summary>Typed input locations in key order.</summary>
        private readonly (int Slot, SqlVectorizedKind Kind, bool Calculated)[] _slots;

        /// <summary>Shared winner index and heap.</summary>
        private readonly SqlWinnerPage<Part, OrderedEntry> _page;

        /// <summary>Retained rows in heap order.</summary>
        private readonly List<OrderedEntry> _rows;

        /// <summary>One reusable candidate tuple.</summary>
        private Part[] _probe;

        /// <summary>Initializes a new instance of the <see cref="OrderedDistinct"/> class.</summary>
        /// <param name="slots">Bound key lanes.</param>
        /// <param name="capacity">Maximum retained rows.</param>
        /// <param name="rows">Final sort input.</param>
        /// <param name="compare">Stable row ordering.</param>
        internal OrderedDistinct((int Slot, SqlVectorizedKind Kind, bool Calculated)[] slots, int capacity, List<OrderedEntry> rows, Comparison<OrderedEntry> compare)
        {
            _slots = slots;
            _rows = rows;
            _probe = new Part[slots.Length];
            _page = new(capacity, new PartComparer(slots), rows, compare);
        }

        /// <summary>Submits a candidate and recycles any displaced row's secondary storage.</summary>
        /// <param name="scan">Current typed input.</param>
        /// <param name="computed">Computed lanes.</param>
        /// <param name="physical">Physical row index.</param>
        /// <param name="item">Candidate with stored ordering values.</param>
        /// <param name="keys">Computed secondary keys, if present.</param>
        internal void Offer(SqlVectorizedScan scan, SqlComputedBatch? computed, int physical, in OrderedEntry item, SqlRetainedKeys? keys)
        {
            for (var index = 0; index < _slots.Length; index++)
            {
                var (slot, kind, calculated) = _slots[index];
                if (kind == SqlVectorizedKind.Text)
                {
                    _probe[index] = new(null, scan.Texts(slot)[physical]);
                    continue;
                }

                var lane = calculated ? computed!.OrderKey(slot, physical) : scan.OrderKey(slot, physical);
                _probe[index] = new(lane.Valid ? lane.Bits : null, null);
            }

            var recycled = _page.Offer(ref _probe, item);
            keys?.Advance(recycled?.Slot ?? _rows.Count);
        }
    }

    /// <summary>Compares distinct keys using the grouping rules for each lane.</summary>
    /// <param name="slots">Bound distinct key columns.</param>
    private sealed class PartComparer((int Slot, SqlVectorizedKind Kind, bool Calculated)[] slots) : IEqualityComparer<Part[]>
    {
        /// <inheritdoc/>
        bool IEqualityComparer<Part[]>.Equals(Part[]? x, Part[]? y)
        {
            for (var index = 0; index < slots.Length; index++)
            {
                if (slots[index].Kind == SqlVectorizedKind.Double
                    ? !SqlDoubleGroupKey.Equal(x![index].Bits, y![index].Bits)
                    : x![index] != y![index])
                {
                    return false;
                }
            }

            return true;
        }

        /// <inheritdoc/>
        int IEqualityComparer<Part[]>.GetHashCode(Part[] obj)
        {
            var hash = default(HashCode);
            for (var index = 0; index < slots.Length; index++)
            {
                hash.Add(slots[index].Kind == SqlVectorizedKind.Double ? SqlDoubleGroupKey.Hash(obj[index].Bits) : obj[index].GetHashCode());
            }

            return hash.ToHashCode();
        }
    }
}
