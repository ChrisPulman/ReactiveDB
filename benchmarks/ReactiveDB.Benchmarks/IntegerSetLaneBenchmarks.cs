// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares nullable integer lane membership with structural object tuple membership.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Nullable integer lane membership")]
public class IntegerSetLaneBenchmarks
{
    /// <summary>Number of repeated logical keys.</summary>
    private const int DistinctKeys = 97;

    /// <summary>Interval between null components.</summary>
    private const int NullInterval = 7;

    /// <summary>Number of input rows, including the partial final word.</summary>
    private const int InputRows = 4097;

    /// <summary>Equivalent nullable keys consumed by both implementations.</summary>
    private long?[][] _keys = null!;

    /// <summary>Gets or sets the number of components in each key.</summary>
    [Params(1, 2, 4)]
    public int Width { get; set; }

    /// <summary>Gets or sets the number of input rows.</summary>
    [Params(InputRows)]
    public int Size { get; set; }

    /// <summary>Creates repeated keys with independently nullable components.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _keys = new long?[Size][];
        for (var row = 0; row < Size; row++)
        {
            var logicalKey = row % DistinctKeys;
            var key = new long?[Width];
            for (var column = 0; column < Width; column++)
            {
                key[column] = (logicalKey + column) % NullInterval == 0
                    ? null
                    : ((long)logicalKey * Width) + column;
            }

            _keys[row] = key;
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
        foreach (var key in _keys)
        {
            for (var column = 0; column < Width; column++)
            {
                scratch[column] = key[column];
            }

            _ = slots.Locate(ref scratch, out var exists);
            if (!exists)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Counts first occurrences using reusable nullable integer lanes.</summary>
    /// <returns>The number of distinct logical keys.</returns>
    [Benchmark]
    public int Batches()
    {
        var lanes = new SqlIntegerSetLanes(Width);
        var scratch = lanes.Key;
        var count = 0;
        foreach (var key in _keys)
        {
            for (var column = 0; column < Width; column++)
            {
                scratch[column] = (key[column].HasValue, key[column].GetValueOrDefault());
            }

            if (lanes.Accept())
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Compares boxed nullable integer tuples component by component.</summary>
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
