// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB;

/// <summary>Per-enumeration SplitMix64 stream for reproducible statistical sampling.</summary>
internal record struct SqlSampleRandom
{
    /// <summary>State advanced once per draw.</summary>
    private ulong _state;

    /// <summary>Initializes a new instance of the <see cref="SqlSampleRandom"/> struct.</summary>
    /// <param name="seed">User seed, or null for independent entropy.</param>
    internal SqlSampleRandom(long? seed)
    {
        if (seed.HasValue)
        {
            _state = (ulong)seed.Value;
            return;
        }

        Span<byte> bytes = stackalloc byte[sizeof(ulong)];
        RandomNumberGenerator.Fill(bytes);
        _state = BitConverter.ToUInt64(bytes);
    }

    /// <summary>Spreads adjacent keys over the full word for statistical sampling and estimation.</summary>
    /// <param name="value">Input word.</param>
    /// <returns>Mixed word.</returns>
    internal static ulong Mix(ulong value)
    {
        const ulong first = 0xBF58476D1CE4E5B9UL;
        const ulong second = 0x94D049BB133111EBUL;
        const int firstShift = 30;
        const int secondShift = 27;
        const int finalShift = 31;
        unchecked
        {
            value = (value ^ (value >> firstShift)) * first;
            value = (value ^ (value >> secondShift)) * second;
            return value ^ (value >> finalShift);
        }
    }

    /// <summary>Offers one observation to a full uniform reservoir.</summary>
    /// <typeparam name="T">Observation type.</typeparam>
    /// <param name="rows">Full sample buffer.</param>
    /// <param name="value">New observation.</param>
    /// <param name="seen">Stream length including this observation.</param>
    internal void Replace<T>(List<T> rows, T value, long seen)
    {
        var index = Below(seen);
        if (index < rows.Count)
        {
            rows[(int)index] = value;
        }
    }

    /// <summary>Decides inclusion with one word unless the boundary requires a second word.</summary>
    /// <param name="threshold">Unsigned binary fraction scaled by two to the power 128.</param>
    /// <returns>Whether the draw is below the threshold.</returns>
    internal bool Include(UInt128 threshold)
    {
        const int wordBits = 64;
        var high = (ulong)(threshold >> wordBits);
        var draw = Next();
        if (draw != high)
        {
            return draw < high;
        }

        var low = unchecked((ulong)threshold);
        return low != 0 && Next() < low;
    }

    /// <summary>Draws a probability from the high 53 bits.</summary>
    /// <returns>A value in the half-open unit interval.</returns>
    internal double NextDouble()
    {
        const int discarded = 11;
        const double scale = 1D / (1UL << (64 - discarded));
        return (Next() >> discarded) * scale;
    }

    /// <summary>Maps a draw to a bounded index, rejecting the incomplete interval to avoid modulo bias.</summary>
    /// <param name="limit">Positive exclusive bound.</param>
    /// <returns>An index less than the bound.</returns>
    internal long Below(long limit)
    {
        var bound = (ulong)limit;
        var high = Math.BigMul(Next(), bound, out var low);
        if (low < bound)
        {
            var threshold = unchecked(0UL - bound) % bound;
            while (low < threshold)
            {
                high = Math.BigMul(Next(), bound, out low);
            }
        }

        return (long)high;
    }

    /// <summary>Advances and mixes one word using the SplitMix64 constants.</summary>
    /// <returns>A pseudorandom word.</returns>
    private ulong Next()
    {
        const ulong step = 0x9E3779B97F4A7C15UL;
        return Mix(unchecked(_state += step));
    }
}
