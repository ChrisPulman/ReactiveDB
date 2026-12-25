// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Chooses an even sample of a stream whose length is not known. The same stream always gives the same sample, so that a picture does not change when it is drawn again.</summary>
/// <param name="capacity">Number of kept entries.</param>
internal sealed class EvenChoice(int capacity)
{
    /// <summary>Distance between two states of the number sequence.</summary>
    private const ulong Increment = 0x9E3779B97F4A7C15;

    /// <summary>First factor that spreads the bits of a state.</summary>
    private const ulong FirstFactor = 0xBF58476D1CE4E5B9;

    /// <summary>Second factor that spreads the bits of a state.</summary>
    private const ulong SecondFactor = 0x94D049BB133111EB;

    /// <summary>First distance of the bits that are mixed.</summary>
    private const int FirstShift = 30;

    /// <summary>Second distance of the bits that are mixed.</summary>
    private const int SecondShift = 27;

    /// <summary>Last distance of the bits that are mixed.</summary>
    private const int LastShift = 31;

    /// <summary>State of the number sequence.</summary>
    private ulong _state;

    /// <summary>Gets the number of entries so far.</summary>
    internal long Count { get; private set; }

    /// <summary>Gets a value indicating whether some entries were not kept.</summary>
    internal bool IsSample => Count > capacity;

    /// <summary>Chooses the place of the next entry. Every entry has the same chance to be kept.</summary>
    /// <returns>The place to write, or -1 to leave the entry out.</returns>
    internal int Next()
    {
        Count++;
        if (Count <= capacity)
        {
            return (int)Count - 1;
        }

        _state += Increment;
        var mixed = (_state ^ (_state >> FirstShift)) * FirstFactor;
        mixed = (mixed ^ (mixed >> SecondShift)) * SecondFactor;
        mixed ^= mixed >> LastShift;
        var place = (long)Math.BigMul(mixed, (ulong)Count, out _);
        return place < capacity ? (int)place : -1;
    }
}
