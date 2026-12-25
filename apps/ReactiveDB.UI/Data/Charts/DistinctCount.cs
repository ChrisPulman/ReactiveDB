// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Counts different values. The count is exact for a few thousand values and an estimate with an error of about two percent beyond that.</summary>
internal sealed class DistinctCount
{
    /// <summary>Largest exact count.</summary>
    internal const int Exact = 20_000;

    /// <summary>Kept hashes for an estimate. Their largest one tells how dense the hashes are.</summary>
    private const int Kept = 4096;

    /// <summary>Start of a text hash.</summary>
    private const ulong Start = 14_695_981_039_346_656_037;

    /// <summary>Factor of a text hash.</summary>
    private const ulong Prime = 1_099_511_628_211;

    /// <summary>First factor that spreads the bits.</summary>
    private const ulong FirstFactor = 0xBF58476D1CE4E5B9;

    /// <summary>Second factor that spreads the bits.</summary>
    private const ulong SecondFactor = 0x94D049BB133111EB;

    /// <summary>First distance of the mixed bits.</summary>
    private const int FirstShift = 30;

    /// <summary>Second distance of the mixed bits.</summary>
    private const int SecondShift = 27;

    /// <summary>Last distance of the mixed bits.</summary>
    private const int LastShift = 31;

    /// <summary>Known hashes, or the smallest ones when there are many.</summary>
    private readonly HashSet<ulong> _hashes = [];

    /// <summary>Smallest hashes with the largest one first. Used only for an estimate.</summary>
    private readonly PriorityQueue<ulong, ulong> _smallest = new(Comparer<ulong>.Create(static (left, right) => right.CompareTo(left)));

    /// <summary>Gets a value indicating whether the count is an estimate.</summary>
    internal bool IsEstimate { get; private set; }

    /// <summary>Gets the number of different values.</summary>
    internal long Count => IsEstimate ? (long)((Kept - 1) * ((double)ulong.MaxValue / _smallest.Peek())) : _hashes.Count;

    /// <summary>Adds a number.</summary>
    /// <param name="value">Bits of the number.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Add(long value) => AddHash(Mix((ulong)value ^ Start));

    /// <summary>Adds a text.</summary>
    /// <param name="text">Text.</param>
    internal void Add(string text)
    {
        var hash = Start;
        foreach (var character in text)
        {
            hash = (hash ^ character) * Prime;
        }

        AddHash(Mix(hash));
    }

    /// <summary>Spreads the bits of a hash.</summary>
    /// <param name="hash">Hash.</param>
    /// <returns>An evenly distributed hash.</returns>
    private static ulong Mix(ulong hash)
    {
        hash = (hash ^ (hash >> FirstShift)) * FirstFactor;
        hash = (hash ^ (hash >> SecondShift)) * SecondFactor;
        return hash ^ (hash >> LastShift);
    }

    /// <summary>Adds a hash.</summary>
    /// <param name="hash">Hash of a value.</param>
    private void AddHash(ulong hash)
    {
        if ((IsEstimate && hash >= _smallest.Peek()) || !_hashes.Add(hash))
        {
            return;
        }

        if (IsEstimate)
        {
            _ = _hashes.Remove(_smallest.EnqueueDequeue(hash, hash));
            return;
        }

        if (_hashes.Count <= Exact)
        {
            return;
        }

        IsEstimate = true;
        ulong[] sorted = [.. _hashes];
        Array.Sort(sorted);
        _hashes.Clear();
        _hashes.TrimExcess();
        foreach (var kept in sorted.AsSpan(0, Kept))
        {
            _ = _hashes.Add(kept);
            _smallest.Enqueue(kept, kept);
        }
    }
}
