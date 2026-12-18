// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Benchmarks.EndToEnd;

/// <summary>Portable SplitMix64 generator whose sequence does not depend on the runtime version.</summary>
/// <param name="state">Initial state.</param>
internal sealed class SplitMix64(ulong state)
{
    /// <summary>Golden-ratio increment.</summary>
    internal const ulong Increment = 0x9E3779B97F4A7C15UL;

    /// <summary>First finalizer multiplier.</summary>
    private const ulong FirstMultiplier = 0xBF58476D1CE4E5B9UL;

    /// <summary>Second finalizer multiplier.</summary>
    private const ulong SecondMultiplier = 0x94D049BB133111EBUL;

    /// <summary>First shift.</summary>
    private const int FirstShift = 30;

    /// <summary>Second shift.</summary>
    private const int SecondShift = 27;

    /// <summary>Final shift.</summary>
    private const int FinalShift = 31;

    /// <summary>Current state.</summary>
    private ulong _state = state;

    /// <summary>Applies the SplitMix64 output finalizer without allocating.</summary>
    /// <param name="value">Input bits.</param>
    /// <returns>Mixed bits.</returns>
    internal static ulong Finalize(ulong value)
    {
        unchecked
        {
            value = (value ^ (value >> FirstShift)) * FirstMultiplier;
            value = (value ^ (value >> SecondShift)) * SecondMultiplier;
            return value ^ (value >> FinalShift);
        }
    }

    /// <summary>Returns a value in [0, bound).</summary>
    /// <param name="bound">Exclusive positive bound.</param>
    /// <returns>Next bounded value.</returns>
    internal long Next(int bound)
    {
        unchecked
        {
            _state += Increment;
        }

        return (long)(Finalize(_state) % (ulong)bound);
    }
}
