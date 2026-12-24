// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares structural row slots with specialized nullable integer slots.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Nullable integer set slots")]
public class IntegerSetSlotBenchmarks
{
    /// <summary>The number of distinct non-null values in the first column.</summary>
    private const int FirstValueCount = 257;

    /// <summary>The number of distinct non-null values in the second column.</summary>
    private const int SecondValueCount = 17;

    /// <summary>The interval between null first-column values.</summary>
    private const int FirstNullInterval = 7;

    /// <summary>The interval between null second-column values.</summary>
    private const int SecondNullInterval = 5;

    /// <summary>The preboxed first-column input values.</summary>
    private object?[] _firstValues = null!;

    /// <summary>The preboxed second-column input values.</summary>
    private object?[] _secondValues = null!;

    /// <summary>Gets or sets the number of columns in each key.</summary>
    [Params(1, 2)]
    public int Width { get; set; }

    /// <summary>Gets or sets the number of input keys.</summary>
    [Params(4097)]
    public int Size { get; set; }

    /// <summary>Preboxes repeated integer values with independently nullable columns.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _firstValues = new object?[Size];
        _secondValues = new object?[Size];
        for (var index = 0; index < Size; index++)
        {
            _firstValues[index] = index % FirstNullInterval == 0 ? null : index % FirstValueCount;
            _secondValues[index] = index % SecondNullInterval == 0 ? null : (index / FirstValueCount) % SecondValueCount;
        }
    }

    /// <summary>Counts distinct keys with structural row slots.</summary>
    /// <returns>The distinct key count.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Original() => CountDistinct(false);

    /// <summary>Counts distinct keys with specialized integer slots.</summary>
    /// <returns>The distinct key count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Specialized() => CountDistinct(true);

    /// <summary>Processes identical preboxed input using the selected slot representation.</summary>
    /// <param name="enabled">Whether specialized integer slots are enabled.</param>
    /// <returns>The distinct key count.</returns>
    private int CountDistinct(bool enabled)
    {
        var slots = new SqlIntegerSetSlots(Width, RowComparer.Instance, enabled);
        var probe = new object?[Width];
        var count = 0;
        for (var index = 0; index < Size; index++)
        {
            probe[0] = _firstValues[index];
            if (Width > 1)
            {
                probe[1] = _secondValues[index];
            }

            _ = slots.Locate(ref probe, out var exists);
            if (!exists)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Provides structural equality for benchmark row keys.</summary>
    private sealed class RowComparer : IEqualityComparer<object?[]>
    {
        /// <summary>The shared stateless comparer.</summary>
        public static readonly RowComparer Instance = new();

        /// <summary>Compares each component of two row keys.</summary>
        /// <param name="x">The first key.</param>
        /// <param name="y">The second key.</param>
        /// <returns>Whether both keys have equal components.</returns>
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

            for (var index = 0; index < x.Length; index++)
            {
                if (!object.Equals(x[index], y[index]))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Hashes every component of a row key.</summary>
        /// <param name="obj">The key to hash.</param>
        /// <returns>The structural hash code.</returns>
        public int GetHashCode(object?[] obj)
        {
            HashCode hash = default;
            foreach (var value in obj)
            {
                hash.Add(value);
            }

            return hash.ToHashCode();
        }
    }
}
