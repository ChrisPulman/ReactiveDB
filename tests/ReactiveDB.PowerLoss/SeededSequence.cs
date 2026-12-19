// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.PowerLoss;

/// <summary>A SplitMix64 sequence, so crash-state selection is reproducible from a seed on every runtime version.</summary>
/// <param name="seed">Sequence seed.</param>
internal sealed class SeededSequence(int seed)
{
    /// <summary>SplitMix64 increment.</summary>
    private const ulong Increment = 0x9E3779B97F4A7C15;

    /// <summary>First SplitMix64 multiplier.</summary>
    private const ulong FirstMultiplier = 0xBF58476D1CE4E5B9;

    /// <summary>Second SplitMix64 multiplier.</summary>
    private const ulong SecondMultiplier = 0x94D049BB133111EB;

    /// <summary>First shift.</summary>
    private const int FirstShift = 30;

    /// <summary>Second shift.</summary>
    private const int SecondShift = 27;

    /// <summary>Third shift.</summary>
    private const int ThirdShift = 31;

    /// <summary>Current state.</summary>
    private ulong _state = (ulong)seed;

    /// <summary>Returns a value in <c>[minimum, maximum)</c>.</summary>
    /// <param name="minimum">Inclusive lower bound.</param>
    /// <param name="maximum">Exclusive upper bound.</param>
    /// <returns>The value.</returns>
    internal int Next(int minimum, int maximum)
    {
        _state += Increment;
        var value = _state;
        value = (value ^ (value >> FirstShift)) * FirstMultiplier;
        value = (value ^ (value >> SecondShift)) * SecondMultiplier;
        value ^= value >> ThirdShift;
        return minimum + (int)(value % (ulong)(maximum - minimum));
    }
}
