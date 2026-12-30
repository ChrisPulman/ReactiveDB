// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Sync;

/// <summary>Sequences that a store holds of one replica.</summary>
[System.Diagnostics.DebuggerDisplay("Through = {Through}, Last = {Last}")]
internal sealed class SyncOrigin
{
    /// <summary>Held sequences after the first gap, or null while there was none.</summary>
    private SortedSet<long>? _later;

    /// <summary>Gets the position: the store holds every sequence up to this one.</summary>
    /// <remarks>The largest sequence is not a position, because a gap before it would never be requested.</remarks>
    internal long Through { get; private set; }

    /// <summary>Gets the largest held sequence.</summary>
    internal long Last { get; private set; }

    /// <summary>Records a new sequence and moves the position over a closed gap.</summary>
    /// <param name="sequence">Positive sequence that is not held yet.</param>
    internal void Add(long sequence)
    {
        Last = Math.Max(Last, sequence);
        if (sequence != Through + 1)
        {
            _later ??= [];
            _ = _later.Add(sequence);
            return;
        }

        do
        {
            Through++;
        }
        while (_later?.Remove(Through + 1) == true);
    }

    /// <summary>Lists held sequences without searching through gaps.</summary>
    /// <param name="position">Exclusive lower bound.</param>
    /// <returns>Ascending sequences.</returns>
    internal IEnumerable<long> After(long position)
    {
        for (var sequence = position; sequence < Through;)
        {
            sequence++;
            yield return sequence;
        }

        if (_later is null || position >= Last)
        {
            yield break;
        }

        foreach (var sequence in _later.GetViewBetween(position + 1, long.MaxValue))
        {
            yield return sequence;
        }
    }
}
