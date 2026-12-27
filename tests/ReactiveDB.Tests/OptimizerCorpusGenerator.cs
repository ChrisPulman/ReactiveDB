// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Deterministic xorshift generator, so every seed reproduces the same corpus on every runtime.</summary>
/// <param name="seed">Corpus seed.</param>
internal sealed class OptimizerCorpusGenerator(int seed)
{
    /// <summary>Percent scale for generated probabilities.</summary>
    private const int Percent = 100;

    /// <summary>First xorshift shift.</summary>
    private const int First = 13;

    /// <summary>Second xorshift shift.</summary>
    private const int Second = 7;

    /// <summary>Third xorshift shift.</summary>
    private const int Third = 17;

    /// <summary>Odd multiplier spreading small seeds across the state space.</summary>
    private const ulong Spread = 0x9E3779B97F4A7C15UL;

    /// <summary>Current nonzero state.</summary>
    private ulong _state = ((ulong)seed * Spread) | 1UL;

    /// <summary>Returns a value in [0, bound).</summary>
    /// <param name="bound">Exclusive upper bound.</param>
    /// <returns>Next value.</returns>
    internal int Next(int bound)
    {
        _state ^= _state << First;
        _state ^= _state >> Second;
        _state ^= _state << Third;
        return (int)(_state % (ulong)bound);
    }

    /// <summary>Picks one item.</summary>
    /// <typeparam name="T">Item type.</typeparam>
    /// <param name="items">Choices.</param>
    /// <returns>Chosen item.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal T Pick<T>(T[] items) => items[Next(items.Length)];

    /// <summary>Returns true with the given probability.</summary>
    /// <param name="percent">Probability in percent.</param>
    /// <returns>Outcome.</returns>
    internal bool Chance(int percent) => Next(Percent) < percent;
}
