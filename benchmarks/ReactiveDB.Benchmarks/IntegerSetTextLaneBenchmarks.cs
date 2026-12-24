// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares mixed nullable text and integer lane membership with structural tuple membership.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Mixed text and integer lane membership")]
public class IntegerSetTextLaneBenchmarks
{
    /// <summary>Number of repeated logical keys.</summary>
    private const int DistinctKeys = 97;

    /// <summary>Interval between null components.</summary>
    private const int NullInterval = 7;

    /// <summary>Number of input rows, including a partial final word.</summary>
    private const int InputRows = 4097;

    /// <summary>Text components at even column positions.</summary>
    private string?[][] _texts = null!;

    /// <summary>Integer components at odd column positions.</summary>
    private long?[][] _integers = null!;

    /// <summary>Gets or sets the number of components in each key.</summary>
    [Params(2, 4)]
    public int Width { get; set; }

    /// <summary>Gets or sets the number of input rows.</summary>
    [Params(InputRows)]
    public int Size { get; set; }

    /// <summary>Creates equivalent mixed keys and validates both membership counts.</summary>
    /// <exception cref="InvalidOperationException">Membership counts differ from the expected cardinality.</exception>
    [GlobalSetup]
    public void Setup()
    {
        _texts = new string?[Size][];
        _integers = new long?[Size][];
        for (var row = 0; row < Size; row++)
        {
            var logicalKey = row % DistinctKeys;
            var texts = new string?[Width];
            var integers = new long?[Width];
            for (var column = 0; column < Width; column++)
            {
                if ((logicalKey + column) % NullInterval == 0)
                {
                    continue;
                }

                if ((column & 1) == 0)
                {
                    texts[column] = $"key-{logicalKey}-{column}";
                }
                else
                {
                    integers[column] = ((long)logicalKey * Width) + column;
                }
            }

            _texts[row] = texts;
            _integers[row] = integers;
        }

        if (Rows() != DistinctKeys || Batches() != DistinctKeys)
        {
            throw new InvalidOperationException("Mixed-key membership counts differ from the expected distinct count.");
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
                scratch[column] = (column & 1) == 0 ? _texts[row][column] : _integers[row][column];
            }

            _ = slots.Locate(ref scratch, out var exists);
            if (!exists)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Counts first occurrences using reusable text and integer lanes.</summary>
    /// <returns>The number of distinct logical keys.</returns>
    [Benchmark]
    public int Batches()
    {
        var lanes = new SqlIntegerSetLanes(Width);
        var scratch = lanes.Key;
        var count = 0;
        for (var row = 0; row < Size; row++)
        {
            for (var column = 0; column < Width; column++)
            {
                if ((column & 1) == 0)
                {
                    lanes.SetText(column, _texts[row][column]);
                }
                else
                {
                    var value = _integers[row][column];
                    scratch[column] = (value.HasValue, value.GetValueOrDefault());
                }
            }

            if (lanes.Accept())
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Compares mixed object tuples component by component.</summary>
    private sealed class StructuralComparer : IEqualityComparer<object?[]>
    {
        /// <summary>Determines whether two tuples contain equal components.</summary>
        /// <param name="x">The first tuple.</param>
        /// <param name="y">The second tuple.</param>
        /// <returns>Whether every component is equal.</returns>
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
                if (!object.Equals(x[column], y[column]))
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
                hash.Add(component);
            }

            return hash.ToHashCode();
        }
    }
}
