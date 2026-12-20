// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Seeded generated batch inputs covering every encoding, validity and selection shape.</summary>
internal static class VectorFixture
{
    /// <summary>Default generator seed, printed by failing assertions.</summary>
    internal const ulong Seed = 0x5EED_0018_2026;

    /// <summary>Bits per validity word.</summary>
    internal const int Bits = 64;

    /// <summary>Entries in the large dictionary, above the per-entry filter limit.</summary>
    internal const int LargeDictionary = 5000;

    /// <summary>Percentage of valid rows in masked columns.</summary>
    private const int ValidPercent = 70;

    /// <summary>Percent scale.</summary>
    private const int Percent = 100;

    /// <summary>Selection repeats per physical row on average.</summary>
    private const int Repeats = 2;

    /// <summary>Entries in the small dictionary.</summary>
    private const int SmallDictionary = 7;

    /// <summary>Largest generated quarter-step double magnitude in quarters.</summary>
    private const int Quarters = 256;

    /// <summary>Quarter divisor.</summary>
    private const double Quarter = 4;

    /// <summary>Multiplier for doubled widths and ranges.</summary>
    private const int Pair = 2;

    /// <summary>Offset centering the sequence step around zero.</summary>
    private const int StepOffset = 3;

    /// <summary>Golden ratio increment of SplitMix64.</summary>
    private const ulong Gamma = 0x9E37_79B9_7F4A_7C15;

    /// <summary>First SplitMix64 multiplier.</summary>
    private const ulong MixA = 0xBF58_476D_1CE4_E5B9;

    /// <summary>Second SplitMix64 multiplier.</summary>
    private const ulong MixB = 0x94D0_49BB_1331_11EB;

    /// <summary>First SplitMix64 shift.</summary>
    private const int ShiftA = 30;

    /// <summary>Second SplitMix64 shift.</summary>
    private const int ShiftB = 27;

    /// <summary>Third SplitMix64 shift.</summary>
    private const int ShiftC = 31;

    /// <summary>Boundary and duplicate-prone integers.</summary>
    private static readonly long[] IntegerPool = [long.MinValue, long.MinValue + 1, -1, 0, 1, 2, 3, 7, long.MaxValue - 1, long.MaxValue];

    /// <summary>Nonfinite, signed zero and boundary doubles.</summary>
    private static readonly double[] DoublePool =
    [
        double.NaN,
        BitConverter.Int64BitsToDouble(0x7FF8_0000_0000_0001),
        double.PositiveInfinity,
        double.NegativeInfinity,
        0.0,
        -0.0,
        1.5,
        -2.25,
        3,
        double.MaxValue,
        -double.MaxValue,
        double.Epsilon,
    ];

    /// <summary>Produces one generated value.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <param name="state">Generator state.</param>
    /// <returns>Value.</returns>
    internal delegate T Generator<T>(ref ulong state);

    /// <summary>Gets lengths around vector widths, validity words, chunks and the default capacity.</summary>
    internal static int[] Sizes
    {
        get
        {
            var width = Vector<long>.Count;
            int[] sizes = [0, 1, Pair, width - 1, width, width + 1, (Pair * width) + 1, Bits - 1, Bits, Bits + 1, 255, 256, 257, 2047, 2048, 2049];
            var unique = new SortedSet<int>(sizes);
            return [.. unique];
        }
    }

    /// <summary>Gets interesting integer constants.</summary>
    internal static long[] IntegerConstants => IntegerPool;

    /// <summary>Gets interesting double constants.</summary>
    internal static double[] DoubleConstants => DoublePool;

    /// <summary>Maps a test argument to an implementation.</summary>
    /// <param name="vector">Whether to use the vector path.</param>
    /// <returns>The implementation.</returns>
    internal static VectorExecution Mode(bool vector) => vector ? VectorExecution.Vector : VectorExecution.Scalar;

    /// <summary>Advances a SplitMix64 generator.</summary>
    /// <param name="state">Generator state.</param>
    /// <returns>Next pseudo-random word.</returns>
    internal static ulong Next(ref ulong state)
    {
        state += Gamma;
        var mixed = state;
        mixed = (mixed ^ (mixed >> ShiftA)) * MixA;
        mixed = (mixed ^ (mixed >> ShiftB)) * MixB;
        return mixed ^ (mixed >> ShiftC);
    }

    /// <summary>Draws an index below a bound.</summary>
    /// <param name="state">Generator state.</param>
    /// <param name="bound">Exclusive positive bound.</param>
    /// <returns>Index.</returns>
    internal static int NextIndex(ref ulong state, int bound) => (int)(Next(ref state) % (ulong)bound);

    /// <summary>Draws a boundary-biased integer.</summary>
    /// <param name="state">Generator state.</param>
    /// <returns>Value.</returns>
    internal static long NextInteger(ref ulong state) => (Next(ref state) & 1) == 0
        ? IntegerPool[NextIndex(ref state, IntegerPool.Length)]
        : (long)Next(ref state);

    /// <summary>Draws a duplicate-prone double including nonfinite values and signed zeros.</summary>
    /// <param name="state">Generator state.</param>
    /// <returns>Value.</returns>
    internal static double NextDouble(ref ulong state) => (Next(ref state) & 1) == 0
        ? DoublePool[NextIndex(ref state, DoublePool.Length)]
        : (NextIndex(ref state, (Pair * Quarters) + 1) - Quarters) / Quarter;

    /// <summary>Creates a random validity mask.</summary>
    /// <param name="state">Generator state.</param>
    /// <param name="length">Rows covered.</param>
    /// <returns>Mask words.</returns>
    internal static ulong[] Mask(ref ulong state, int length)
    {
        var mask = new ulong[(length + Bits - 1) / Bits];
        for (var row = 0; row < length; row++)
        {
            if (NextIndex(ref state, Percent) < ValidPercent)
            {
                mask[row / Bits] |= 1UL << (row % Bits);
            }
        }

        return mask;
    }

    /// <summary>Creates every integer batch shape for one length.</summary>
    /// <param name="length">Physical rows.</param>
    /// <param name="seed">Generator seed.</param>
    /// <returns>Named batches.</returns>
    internal static List<(string Name, VectorBatch<long> Batch)> Integers(int length, ulong seed)
    {
        var state = seed ^ (ulong)length;
        var columns = Columns(ref state, length, NextInteger);
        columns.Add(("sequence", VectorColumns.Sequence(NextIndex(ref state, Percent) - (Percent / Pair), NextIndex(ref state, SmallDictionary) - StepOffset, length)));
        return Select(ref state, columns);
    }

    /// <summary>Creates every double batch shape for one length.</summary>
    /// <param name="length">Physical rows.</param>
    /// <param name="seed">Generator seed.</param>
    /// <returns>Named batches.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static List<(string Name, VectorBatch<double> Batch)> Doubles(int length, ulong seed) =>
        Doubles(length, seed, NextDouble);

    /// <summary>Creates every double batch shape for one length from a value source.</summary>
    /// <param name="length">Physical rows.</param>
    /// <param name="seed">Generator seed.</param>
    /// <param name="next">Value source.</param>
    /// <returns>Named batches.</returns>
    internal static List<(string Name, VectorBatch<double> Batch)> Doubles(int length, ulong seed, Generator<double> next)
    {
        var state = seed ^ (ulong)length;
        var columns = Columns(ref state, length, next);
        return Select(ref state, columns);
    }

    /// <summary>Creates a column of each non-sequence encoding.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <param name="state">Generator state.</param>
    /// <param name="length">Physical rows.</param>
    /// <param name="next">Value source.</param>
    /// <returns>Named columns.</returns>
    private static List<(string Name, VectorColumn<T> Column)> Columns<T>(ref ulong state, int length, Generator<T> next)
        where T : unmanaged, INumber<T>
    {
        var values = new T[length];
        for (var row = 0; row < length; row++)
        {
            values[row] = next(ref state);
        }

        var small = new T[SmallDictionary];
        for (var entry = 0; entry < small.Length; entry++)
        {
            small[entry] = next(ref state);
        }

        var large = new T[LargeDictionary];
        for (var entry = 0; entry < large.Length; entry++)
        {
            large[entry] = next(ref state);
        }

        var mask = Mask(ref state, length);
        var smallCodes = new int[length];
        var largeCodes = new int[length];
        for (var row = 0; row < length; row++)
        {
            var valid = (mask[row / Bits] & (1UL << (row % Bits))) != 0;
            smallCodes[row] = valid ? NextIndex(ref state, small.Length) : -1;
            largeCodes[row] = NextIndex(ref state, large.Length);
        }

        return
        [
            ("flat", VectorColumns.Flat<T>(values, null)),
            ("masked", VectorColumns.Flat<T>(values, mask)),
            ("all-null", VectorColumns.Flat<T>(values, new ulong[mask.Length])),
            ("constant", VectorColumns.Constant(next(ref state), false, length)),
            ("null-constant", VectorColumns.Constant(next(ref state), true, length)),
            ("dictionary", VectorColumns.Dictionary<T>(small, smallCodes, mask)),
            ("large-dictionary", VectorColumns.Dictionary<T>(large, largeCodes, null)),
        ];
    }

    /// <summary>Pairs each column with no selection, a repeating selection and an empty selection.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <param name="state">Generator state.</param>
    /// <param name="columns">Named columns.</param>
    /// <returns>Named batches.</returns>
    private static List<(string Name, VectorBatch<T> Batch)> Select<T>(ref ulong state, List<(string Name, VectorColumn<T> Column)> columns)
        where T : unmanaged, INumber<T>
    {
        var batches = new List<(string Name, VectorBatch<T> Batch)>();
        foreach (var (name, column) in columns)
        {
            batches.Add((name, new(column, null)));
            batches.Add(($"{name}+empty-selection", new(column, ReadOnlyMemory<int>.Empty)));
            if (column.Length == 0)
            {
                continue;
            }

            var selection = new int[column.Length * Repeats];
            for (var lane = 0; lane < selection.Length; lane++)
            {
                selection[lane] = NextIndex(ref state, column.Length);
            }

            batches.Add(($"{name}+selection", new(column, selection)));
        }

        return batches;
    }
}
