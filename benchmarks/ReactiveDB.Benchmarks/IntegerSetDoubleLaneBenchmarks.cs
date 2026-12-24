// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares nullable double lane membership with structural tuple membership.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Double lane membership")]
public class IntegerSetDoubleLaneBenchmarks
{
    /// <summary>Number of repeated logical keys.</summary>
    private const int DistinctKeys = 97;

    /// <summary>Number of input rows, including a partial final word.</summary>
    private const int InputRows = 4097;

    /// <summary>First quiet NaN representation used in the input.</summary>
    private const long FirstNaNBits = 0x7ff8_0000_0000_0001;

    /// <summary>Nullable double components for each input row.</summary>
    private double?[][] _values = null!;

    /// <summary>Gets or sets the number of components in each key.</summary>
    [Params(1, 2, 4)]
    public int Width { get; set; }

    /// <summary>Gets or sets the number of input rows.</summary>
    [Params(InputRows)]
    public int Size { get; set; }

    /// <summary>Creates equivalent double keys and validates both membership counts.</summary>
    /// <exception cref="InvalidOperationException">Membership counts differ from the expected cardinality.</exception>
    [GlobalSetup]
    public void Setup()
    {
        const int nanKey = 2;
        const double fraction = 0.25;
        _values = new double?[Size][];
        for (var row = 0; row < Size; row++)
        {
            var logicalKey = row % DistinctKeys;
            var repetition = row / DistinctKeys;
            var values = new double?[Width];
            for (var column = 0; column < Width; column++)
            {
                values[column] = logicalKey switch
                {
                    0 => null,
                    1 => BitConverter.Int64BitsToDouble((repetition & 1) == 0 ? 0 : long.MinValue),
                    nanKey => BitConverter.Int64BitsToDouble(FirstNaNBits + (repetition & 1)),
                    _ => logicalKey + (column * DistinctKeys) + fraction,
                };
            }

            _values[row] = values;
        }

        if (Rows() != DistinctKeys || Batches() != DistinctKeys)
        {
            throw new InvalidOperationException("Double-key membership counts differ from the expected distinct count.");
        }
    }

    /// <summary>Counts first occurrences using structural object tuple slots.</summary>
    /// <returns>The number of distinct logical keys.</returns>
    [Benchmark(Baseline = true)]
    public int Rows()
    {
        var slots = new SqlIntegerSetSlots(Width, new StructuralComparer(), false);
        var scratch = new object?[Width];
        var count = 0;
        for (var row = 0; row < Size; row++)
        {
            for (var column = 0; column < Width; column++)
            {
                scratch[column] = _values[row][column];
            }

            _ = slots.Locate(ref scratch, out var exists);
            if (!exists)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Counts first occurrences using reusable double lanes.</summary>
    /// <returns>The number of distinct logical keys.</returns>
    [Benchmark]
    public int Batches()
    {
        var lanes = new SqlIntegerSetLanes(Width);
        var count = 0;
        for (var row = 0; row < Size; row++)
        {
            for (var column = 0; column < Width; column++)
            {
                var value = _values[row][column];
                lanes.SetDouble(column, value.HasValue, BitConverter.DoubleToInt64Bits(value.GetValueOrDefault()));
            }

            if (lanes.Accept())
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Compares nullable double tuples using SQL numeric grouping semantics.</summary>
    private sealed class StructuralComparer : IEqualityComparer<object?[]>
    {
        /// <summary>Determines whether two tuples contain equal components.</summary>
        /// <param name="x">The first tuple.</param>
        /// <param name="y">The second tuple.</param>
        /// <returns>Whether every component belongs to the same group.</returns>
        public bool Equals(object?[]? x, object?[]? y)
        {
            if (ReferenceEquals(x, y))
            {
                return true;
            }

            if (x is null || y is null || x.Length != y.Length)
            {
                return false;
            }

            for (var column = 0; column < x.Length; column++)
            {
                if (!SqlDoubleGroupKey.Equal(ToBits(x[column]), ToBits(y[column])))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Hashes all components of a tuple.</summary>
        /// <param name="obj">The tuple to hash.</param>
        /// <returns>The structural hash code.</returns>
        public int GetHashCode(object?[] obj)
        {
            HashCode hash = default;
            foreach (var component in obj)
            {
                hash.Add(SqlDoubleGroupKey.Hash(ToBits(component)));
            }

            return hash.ToHashCode();
        }

        /// <summary>Converts a boxed nullable double to its nullable IEEE representation.</summary>
        /// <param name="value">The boxed component.</param>
        /// <returns>The raw bits, or null for a null component.</returns>
        private static long? ToBits(object? value) => value is double number ? BitConverter.DoubleToInt64Bits(number) : null;
    }
}
